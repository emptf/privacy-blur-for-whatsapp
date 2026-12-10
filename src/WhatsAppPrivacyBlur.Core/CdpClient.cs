using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WhatsAppPrivacyBlur.Core;

/// <summary>Erro retornado pelo CDP. Contém apenas código e mensagem do protocolo, nunca o payload.</summary>
public sealed class CdpException(int code, string message) : Exception($"CDP {code}: {message}")
{
    public int Code { get; } = code;
}

/// <summary>
/// Cliente CDP mínimo sobre ClientWebSocket: ids incrementais, correlação de respostas,
/// eventos sem id, timeout por comando e fechamento limpo. Não registra payloads.
/// </summary>
public sealed class CdpClient : IAsyncDisposable
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
    private const int MaxMessageBytes = 32 * 1024 * 1024;

    private readonly WebSocket _ws;
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> _pending = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _receiveLoop;
    private int _nextId;
    private int _disposed;

    /// <summary>Evento CDP (método, params). Os handlers não devem registrar o conteúdo.</summary>
    public event Action<string, JsonElement>? EventReceived;

    /// <summary>Disparado uma vez quando a conexão cai (exceção nula = fechamento normal).</summary>
    public event Action<Exception?>? Disconnected;

    public bool IsConnected => _ws.State == WebSocketState.Open && !_receiveLoop.IsCompleted;

    internal CdpClient(WebSocket ws)
    {
        _ws = ws;
        _receiveLoop = Task.Run(ReceiveLoopAsync);
    }

    /// <summary>Conecta somente a ws:// em loopback.</summary>
    public static async Task<CdpClient> ConnectAsync(Uri webSocketUrl, CancellationToken ct = default)
    {
        EnsureLoopback(webSocketUrl);
        var ws = new ClientWebSocket();
        ws.Options.Proxy = null;
        ws.Options.KeepAliveInterval = TimeSpan.FromSeconds(15);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            await ws.ConnectAsync(webSocketUrl, timeout.Token);
        }
        catch
        {
            ws.Dispose();
            throw;
        }
        return new CdpClient(ws);
    }

    public static void EnsureLoopback(Uri url)
    {
        if (url.Scheme != "ws" || !(url.Host == "127.0.0.1" || url.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Somente endpoints ws:// em loopback (127.0.0.1) são permitidos.", nameof(url));
    }

    /// <summary>Envia um comando e aguarda o "result" correspondente.</summary>
    public async Task<JsonElement> SendAsync(string method, JsonObject? parameters = null, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        if (!IsConnected) throw new WebSocketException(WebSocketError.InvalidState, "Conexão CDP não está aberta.");

        var id = Interlocked.Increment(ref _nextId);
        var tcs = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = tcs;

        var message = new JsonObject { ["id"] = id, ["method"] = method };
        if (parameters is not null) message["params"] = parameters;
        var bytes = Encoding.UTF8.GetBytes(message.ToJsonString());

        try
        {
            await _sendLock.WaitAsync(ct);
            try
            {
                await _ws.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct);
            }
            finally
            {
                _sendLock.Release();
            }

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);
            return await tcs.Task.WaitAsync(timeout ?? DefaultTimeout, linked.Token);
        }
        catch (TimeoutException)
        {
            throw new TimeoutException($"Timeout aguardando resposta de {method}.");
        }
        finally
        {
            _pending.TryRemove(id, out _);
        }
    }

    /// <summary>Runtime.evaluate com returnByValue; lança CdpException se a expressão lançar.</summary>
    public async Task<JsonElement> EvaluateAsync(string expression, TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var result = await SendAsync("Runtime.evaluate", new JsonObject
        {
            ["expression"] = expression,
            ["returnByValue"] = true,
            ["awaitPromise"] = false,
            ["silent"] = true,
        }, timeout, ct);

        if (result.TryGetProperty("exceptionDetails", out _))
            throw new CdpException(-1, "A expressão lançou uma exceção na página.");
        return result.TryGetProperty("result", out var r) && r.TryGetProperty("value", out var v) ? v.Clone() : default;
    }

    private async Task ReceiveLoopAsync()
    {
        Exception? error = null;
        var buffer = new byte[64 * 1024];
        using var ms = new MemoryStream();
        try
        {
            while (!_cts.IsCancellationRequested && _ws.State == WebSocketState.Open)
            {
                ms.SetLength(0);
                WebSocketReceiveResult r;
                do
                {
                    r = await _ws.ReceiveAsync(buffer, _cts.Token);
                    if (r.MessageType == WebSocketMessageType.Close) return;
                    if (ms.Length + r.Count > MaxMessageBytes)
                        throw new InvalidDataException("Mensagem CDP acima do limite.");
                    ms.Write(buffer, 0, r.Count);
                } while (!r.EndOfMessage);

                Dispatch(ms.GetBuffer().AsMemory(0, (int)ms.Length));
            }
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested) { }
        catch (Exception ex)
        {
            error = ex;
        }
        finally
        {
            var failure = error ?? new WebSocketException(WebSocketError.ConnectionClosedPrematurely, "Conexão CDP encerrada.");
            foreach (var (_, tcs) in _pending) tcs.TrySetException(failure);
            Disconnected?.Invoke(error);
        }
    }

    private void Dispatch(ReadOnlyMemory<byte> json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out var id))
        {
            if (!_pending.TryGetValue(id, out var tcs)) return;
            if (root.TryGetProperty("error", out var err))
            {
                var code = err.TryGetProperty("code", out var c) && c.TryGetInt32(out var ci) ? ci : 0;
                var msg = err.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "";
                tcs.TrySetException(new CdpException(code, msg));
            }
            else
            {
                tcs.TrySetResult(root.TryGetProperty("result", out var res) ? res.Clone() : default);
            }
            return;
        }

        if (root.TryGetProperty("method", out var method) && EventReceived is { } handler)
        {
            var p = root.TryGetProperty("params", out var pe) ? pe.Clone() : default;
            try { handler(method.GetString() ?? "", p); } catch { /* handler de evento não derruba o loop */ }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        try
        {
            if (_ws.State == WebSocketState.Open)
            {
                using var t = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await _ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", t.Token);
            }
        }
        catch { /* conexão já caiu */ }
        _cts.Cancel();
        try { await _receiveLoop.WaitAsync(TimeSpan.FromSeconds(2)); } catch { }
        _ws.Dispose();
        _cts.Dispose();
        _sendLock.Dispose();
    }
}

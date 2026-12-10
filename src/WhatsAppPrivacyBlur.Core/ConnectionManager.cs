using System.Diagnostics;

namespace WhatsAppPrivacyBlur.Core;

public enum ConnectionState
{
    Starting,
    WhatsAppNotFound,
    DebugNotConfigured,
    AwaitingRestart,
    WaitingForWebView2,
    PortConflict,
    IncompatiblePage,
    EndpointError,
    Connecting,
    ProtectionOff,
    Protected,
    Reconnecting,
    Error,
}

public sealed record ConnectionStatus(ConnectionState State, string Message, IReadOnlyList<CategoryCount>? Counts = null)
{
    public bool IsProtected => State == ConnectionState.Protected;
    public bool IsConnected => State is ConnectionState.Protected or ConnectionState.ProtectionOff;
}

/// <summary>
/// Mantém a conexão CDP com o WhatsApp e o CSS aplicado: detecta, conecta, aplica, verifica periodicamente
/// e reconecta após fechamento/reinício. Só reporta "Protegido" quando o &lt;style&gt; está de fato na página.
/// </summary>
public sealed class ConnectionManager : IAsyncDisposable
{
    private static readonly TimeSpan IdleInterval = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan HealthInterval = TimeSpan.FromSeconds(5);

    private readonly SelectorMap _map;
    private readonly IRegistryAccess _registry;
    private readonly SemaphoreSlim _wake = new(0, int.MaxValue);
    private readonly CancellationTokenSource _cts = new();
    private readonly Lock _gate = new();
    private Task? _loop;

    private AppSettings _settings;
    private bool _dirty = true;
    private bool _forceReconnect;
    private CdpClient? _client;
    private PrivacyStyleInjector? _injector;
    private ConnectionStatus _status = new(ConnectionState.Starting, "Iniciando…");

    public event Action<ConnectionStatus>? StatusChanged;
    public ConnectionStatus Status => _status;

    public ConnectionManager(SelectorMap map, AppSettings settings, IRegistryAccess registry)
    {
        _map = map;
        _settings = settings.Normalize();
        _registry = registry;
    }

    public void Start() => _loop ??= Task.Run(() => RunAsync(_cts.Token));

    public void UpdateSettings(AppSettings settings)
    {
        lock (_gate)
        {
            var portChanged = settings.CdpPort != _settings.CdpPort;
            _settings = settings.Normalize();
            _dirty = true;
            if (portChanged) _forceReconnect = true;
        }
        _wake.Release();
    }

    /// <summary>Reconectar / reinjetar a pedido do usuário.</summary>
    public void RequestReconnect()
    {
        lock (_gate) { _forceReconnect = true; _dirty = true; }
        _wake.Release();
    }

    /// <summary>Para o loop. Com removeCss, remove o estilo da página se a conexão ainda existir.</summary>
    public async Task<bool> StopAsync(bool removeCss)
    {
        _cts.Cancel();
        if (_loop is not null) { try { await _loop; } catch { } }
        var removed = false;
        if (removeCss && _injector is not null && _client is { IsConnected: true })
        {
            try
            {
                await _injector.RemoveAsync();
                removed = true;
                Log.Info("CSS removido da página ao encerrar.");
            }
            catch (Exception ex) { Log.Error("Falha ao remover CSS ao encerrar", ex); }
        }
        await DropClientAsync();
        return removed;
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync(removeCss: false);
        _cts.Dispose();
        _wake.Dispose();
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await TickAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                Log.Error("Erro no ciclo de conexão", ex);
                await DropClientAsync();
                SetStatus(new(ConnectionState.Error, "Erro de conexão; tentando novamente…"));
            }

            var delay = _client is { IsConnected: true } ? HealthInterval : IdleInterval;
            try { await _wake.WaitAsync(delay, ct); } catch (OperationCanceledException) { break; }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        AppSettings settings;
        bool dirty, reconnect;
        lock (_gate)
        {
            settings = _settings;
            dirty = _dirty;
            reconnect = _forceReconnect;
            _forceReconnect = false;
        }

        if (reconnect && _client is not null)
        {
            Log.Info("Reconexão solicitada.");
            await RemoveCssQuietlyAsync();
            await DropClientAsync();
        }

        if (_client is not { IsConnected: true })
        {
            if (_client is not null)
            {
                await DropClientAsync();
                SetStatus(new(ConnectionState.Reconnecting, "WhatsApp fechado ou reiniciado; reconectando…"));
            }
            if (!await TryConnectAsync(settings.CdpPort, ct)) return;
            dirty = true;
        }

        var css = settings.ProtectionEnabled ? BlurCssBuilder.Build(_map, settings.ToBlurOptions()) : "";
        var injector = _injector!;

        if (css.Length == 0)
        {
            if (dirty || await injector.IsAppliedAsync(ct))
            {
                await injector.RemoveAsync(ct);
                Log.Info("Proteção desativada; CSS removido.");
            }
            lock (_gate) _dirty = false;
            SetStatus(new(ConnectionState.ProtectionOff, "Conectado; proteção desativada."));
            return;
        }

        var applied = !dirty && await injector.IsAppliedAsync(ct);
        if (!applied)
        {
            await injector.ApplyAsync(css, ct);
            Log.Info(dirty ? "CSS injetado/atualizado." : "CSS ausente na página; reaplicado.");
        }
        lock (_gate) _dirty = false;

        if (!await injector.IsAppliedAsync(ct))
        {
            SetStatus(new(ConnectionState.Error, "Conectado, mas o CSS não pôde ser aplicado."));
            return;
        }

        var counts = _status.State == ConnectionState.Protected && applied
            ? _status.Counts
            : await SelectorDiagnostics.RunAsync(_client!, _map, ct);
        if (!applied && counts is not null)
            Log.Info("Elementos por categoria: " + string.Join(", ", counts.Select(c => $"{c.Category}={c.Matched}")));

        SetStatus(new(ConnectionState.Protected, settings.LockAll ? "Protegido (bloqueio total)." : "Protegido.", counts));
    }

    private async Task<bool> TryConnectAsync(int port, CancellationToken ct)
    {
        var det = ProcessMonitor.Detect();
        var listeners = PortProbe.GetListeners(port);
        var configured = IsDebugConfigured(det, port);
        var idle = Classify(det, listeners, configured, port, DateTime.Now);
        if (idle is not null) { SetStatus(idle); return false; }

        var s = await BridgeStatus.CheckAsync(det, port, ct);
        if (!s.EndpointUp)
        {
            SetStatus(new(ConnectionState.EndpointError, "Erro de conexão com o endpoint local de depuração."));
            if (s.Error is not null) Log.Warn($"Endpoint CDP indisponível: {s.Error}");
            return false;
        }

        var pages = s.WhatsAppPages.Where(t => t.HasLoopbackWebSocket(port)).ToList();
        if (pages.Count != 1)
        {
            SetStatus(new(ConnectionState.IncompatiblePage, $"Alvo CDP encontrado, mas página incompatível ({pages.Count} páginas do WhatsApp)."));
            return false;
        }

        SetStatus(new(ConnectionState.Connecting, "Conectando ao WhatsApp…"));
        var client = await CdpClient.ConnectAsync(new Uri(pages[0].WebSocketDebuggerUrl!), ct);
        client.Disconnected += ex =>
        {
            Log.Info(ex is null ? "Conexão CDP encerrada." : $"Conexão CDP perdida ({ex.GetType().Name}).");
            try { _wake.Release(); } catch (ObjectDisposedException) { }
        };
        _client = client;
        _injector = new PrivacyStyleInjector(client);
        Log.Info($"Conectado ao WhatsApp ({s.Version?.Browser}; {s.Targets.Count} targets).");
        return true;
    }

    /// <summary>Estado quando ainda não há como conectar; null = pode tentar conectar.</summary>
    public static ConnectionStatus? Classify(WhatsAppDetection det, IReadOnlyList<TcpListener> listeners, bool configured, int port, DateTime now)
    {
        if (!det.Found)
            return new(ConnectionState.WhatsAppNotFound, "WhatsApp não encontrado.");

        if (listeners.Count == 0)
        {
            if (!configured)
                return new(ConnectionState.DebugNotConfigured, "WhatsApp encontrado; depuração local não configurada.");
            var startedRecently = det.AppProcesses.Any(p => StartedWithin(p.Pid, now, TimeSpan.FromSeconds(20)));
            return startedRecently
                ? new(ConnectionState.WaitingForWebView2, "Depuração local habilitada; aguardando WebView2…")
                : new(ConnectionState.AwaitingRestart, "WhatsApp encontrado; aguardando reinicialização para habilitar a depuração.");
        }

        var wvPids = det.WebView2Processes.Select(p => p.Pid).ToHashSet();
        if (listeners.Any(l => !wvPids.Contains(l.OwnerPid)))
            return new(ConnectionState.PortConflict, $"Porta {port} ocupada por outro programa.");
        if (listeners.Any(l => !l.IsLoopback))
            return new(ConnectionState.PortConflict, $"Porta {port} exposta fora do loopback; conexão recusada.");
        return null;
    }

    private static bool StartedWithin(int pid, DateTime now, TimeSpan window)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return now - p.StartTime < window;
        }
        catch { return false; }
    }

    public bool IsDebugConfigured(WhatsAppDetection det, int port)
    {
        var expected = WebView2DebugBridge.BuildArguments(port);
        foreach (var hive in new[] { RegHive.CurrentUser, RegHive.LocalMachine })
            foreach (var exe in det.HostExecutableNames)
                if (_registry.GetValue(hive, WebView2DebugBridge.PolicyKeyPath, exe)?.Data.Contains(expected, StringComparison.Ordinal) == true)
                    return true;
        return false;
    }

    private async Task RemoveCssQuietlyAsync()
    {
        try { if (_injector is not null && _client is { IsConnected: true }) await _injector.RemoveAsync(); }
        catch (Exception ex) { Log.Warn($"Falha ao remover CSS antes de reconectar ({ex.GetType().Name})."); }
    }

    private async Task DropClientAsync()
    {
        var c = _client;
        _client = null;
        _injector = null;
        if (c is not null) await c.DisposeAsync();
    }

    private void SetStatus(ConnectionStatus status)
    {
        var changed = status.State != _status.State || status.Message != _status.Message;
        _status = status;
        if (changed)
        {
            Log.Info($"Estado: {status.State} — {status.Message}");
            StatusChanged?.Invoke(status);
        }
    }
}

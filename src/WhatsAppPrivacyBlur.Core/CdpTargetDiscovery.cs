using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace WhatsAppPrivacyBlur.Core;

public sealed record CdpVersionInfo(
    [property: JsonPropertyName("Browser")] string? Browser,
    [property: JsonPropertyName("Protocol-Version")] string? ProtocolVersion);

/// <summary>Target CDP. ToString não expõe a URL (pode conter identificadores pessoais).</summary>
public sealed record CdpTarget(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("webSocketDebuggerUrl")] string? WebSocketDebuggerUrl)
{
    public string Host => Uri.TryCreate(Url, UriKind.Absolute, out var u) ? u.Host : "";

    public bool IsWhatsAppPage =>
        Type == "page" && Host.Equals("web.whatsapp.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>WebSocket deve apontar para loopback na mesma porta.</summary>
    public bool HasLoopbackWebSocket(int port) =>
        Uri.TryCreate(WebSocketDebuggerUrl, UriKind.Absolute, out var u)
        && u.Scheme == "ws" && u.Port == port
        && (u.Host == "127.0.0.1" || u.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase));

    public override string ToString() => $"{Type} @ {(Host.Length > 0 ? Host : "(sem host)")}";
}

/// <summary>Consulta /json/version e /json/list somente em 127.0.0.1.</summary>
public sealed class CdpTargetDiscovery : IDisposable
{
    private readonly HttpClient _http;
    public int Port { get; }

    public CdpTargetDiscovery(int port, TimeSpan? timeout = null)
    {
        WebView2DebugBridge.ValidatePort(port);
        Port = port;
        _http = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}/"),
            Timeout = timeout ?? TimeSpan.FromSeconds(3),
        };
    }

    public Task<CdpVersionInfo?> GetVersionAsync(CancellationToken ct = default) =>
        _http.GetFromJsonAsync<CdpVersionInfo>("json/version", ct);

    public async Task<IReadOnlyList<CdpTarget>> ListAsync(CancellationToken ct = default) =>
        await _http.GetFromJsonAsync<List<CdpTarget>>("json/list", ct) ?? [];

    public void Dispose() => _http.Dispose();
}

public sealed record BridgeStatus(
    IReadOnlyList<TcpListener> Listeners,
    bool AllLoopback,
    bool OwnedByWhatsAppWebView,
    CdpVersionInfo? Version,
    IReadOnlyList<CdpTarget> Targets,
    string? Error)
{
    public bool EndpointUp => Version is not null;
    public IReadOnlyList<CdpTarget> WhatsAppPages => Targets.Where(t => t.IsWhatsAppPage).ToList();

    /// <summary>Verifica listener (loopback + dono = WebView2 do WhatsApp) e consulta os endpoints JSON.</summary>
    public static async Task<BridgeStatus> CheckAsync(WhatsAppDetection detection, int port, CancellationToken ct = default)
    {
        var listeners = PortProbe.GetListeners(port);
        var wvPids = detection.WebView2Processes.Select(p => p.Pid).ToHashSet();
        var allLoopback = listeners.All(l => l.IsLoopback);
        var owned = listeners.Count > 0 && listeners.All(l => wvPids.Contains(l.OwnerPid));

        // Só consulta o endpoint se o dono da porta for o WebView2 do WhatsApp.
        if (!owned || !allLoopback)
            return new BridgeStatus(listeners, allLoopback, owned, null, [], null);

        try
        {
            using var d = new CdpTargetDiscovery(port);
            var version = await d.GetVersionAsync(ct);
            var targets = await d.ListAsync(ct);
            return new BridgeStatus(listeners, allLoopback, owned, version, targets, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            return new BridgeStatus(listeners, allLoopback, owned, null, [], ex.GetType().Name + ": " + ex.Message);
        }
    }
}

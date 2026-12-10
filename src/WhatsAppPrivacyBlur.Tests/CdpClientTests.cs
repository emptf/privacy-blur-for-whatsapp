using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WhatsAppPrivacyBlur.Core;

namespace WhatsAppPrivacyBlur.Tests;

/// <summary>Par de WebSockets conectados por um socket TCP em loopback (sem HTTP).</summary>
internal sealed class WsPair : IAsyncDisposable
{
    public required WebSocket Server { get; init; }
    public required CdpClient Client { get; init; }

    public static async Task<WsPair> CreateAsync()
    {
        using var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var clientSock = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        var accept = listener.AcceptSocketAsync();
        await clientSock.ConnectAsync((IPEndPoint)listener.LocalEndpoint);
        var serverSock = await accept;

        var server = WebSocket.CreateFromStream(new NetworkStream(serverSock, ownsSocket: true), isServer: true, subProtocol: null, keepAliveInterval: Timeout.InfiniteTimeSpan);
        var client = WebSocket.CreateFromStream(new NetworkStream(clientSock, ownsSocket: true), isServer: false, subProtocol: null, keepAliveInterval: Timeout.InfiniteTimeSpan);
        return new WsPair { Server = server, Client = new CdpClient(client) };
    }

    public async Task<JsonObject> ReceiveAsync()
    {
        var buf = new byte[64 * 1024];
        var r = await Server.ReceiveAsync(buf, CancellationToken.None);
        return JsonNode.Parse(Encoding.UTF8.GetString(buf, 0, r.Count))!.AsObject();
    }

    public Task SendAsync(string json) =>
        Server.SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, true, CancellationToken.None);

    public async ValueTask DisposeAsync()
    {
        await Client.DisposeAsync();
        Server.Dispose();
    }
}

public class CdpClientTests
{
    [Fact]
    public async Task CorrelatesOutOfOrderResponses()
    {
        await using var p = await WsPair.CreateAsync();

        var a = p.Client.SendAsync("A.one");
        var reqA = await p.ReceiveAsync();
        var b = p.Client.SendAsync("B.two");
        var reqB = await p.ReceiveAsync();

        Assert.Equal("A.one", (string?)reqA["method"]);
        Assert.Equal((int)reqA["id"]! + 1, (int)reqB["id"]!);

        await p.SendAsync($$$"""{"id":{{{reqB["id"]}}},"result":{"v":"b"}}""");
        await p.SendAsync($$$"""{"id":{{{reqA["id"]}}},"result":{"v":"a"}}""");

        Assert.Equal("a", (await a).GetProperty("v").GetString());
        Assert.Equal("b", (await b).GetProperty("v").GetString());
    }

    [Fact]
    public async Task RaisesEventsWithoutId()
    {
        await using var p = await WsPair.CreateAsync();
        var got = new TaskCompletionSource<string>();
        p.Client.EventReceived += (m, _) => got.TrySetResult(m);

        await p.SendAsync("""{"method":"Page.loadEventFired","params":{"timestamp":1}}""");
        Assert.Equal("Page.loadEventFired", await got.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task ProtocolErrorBecomesCdpException()
    {
        await using var p = await WsPair.CreateAsync();
        var t = p.Client.SendAsync("Nope.method");
        var req = await p.ReceiveAsync();
        await p.SendAsync($$$"""{"id":{{{req["id"]}}},"error":{"code":-32601,"message":"'Nope.method' wasn't found"}}""");

        var ex = await Assert.ThrowsAsync<CdpException>(() => t);
        Assert.Equal(-32601, ex.Code);
    }

    [Fact]
    public async Task TimesOutWhenNoResponse()
    {
        await using var p = await WsPair.CreateAsync();
        await Assert.ThrowsAsync<TimeoutException>(() => p.Client.SendAsync("Slow.method", timeout: TimeSpan.FromMilliseconds(200)));
        Assert.True(p.Client.IsConnected);
    }

    [Fact]
    public async Task ServerCloseFailsPendingAndRaisesDisconnected()
    {
        await using var p = await WsPair.CreateAsync();
        var disconnected = new TaskCompletionSource();
        p.Client.Disconnected += _ => disconnected.TrySetResult();

        var t = p.Client.SendAsync("Will.neverAnswer");
        await p.ReceiveAsync();
        await p.Server.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);

        await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<WebSocketException>(() => t);
        Assert.False(p.Client.IsConnected);
    }

    [Fact]
    public async Task EvaluateReturnsValueAndSurfacesPageExceptions()
    {
        await using var p = await WsPair.CreateAsync();

        var ok = p.Client.EvaluateAsync("document.readyState");
        var req = await p.ReceiveAsync();
        Assert.Equal("Runtime.evaluate", (string?)req["method"]);
        Assert.True((bool)req["params"]!["returnByValue"]!);
        await p.SendAsync($$$$"""{"id":{{{{req["id"]}}}},"result":{"result":{"type":"string","value":"complete"}}}""");
        Assert.Equal("complete", (await ok).GetString());

        var bad = p.Client.EvaluateAsync("throw 1");
        req = await p.ReceiveAsync();
        await p.SendAsync($$$$"""{"id":{{{{req["id"]}}}},"result":{"result":{"type":"object"},"exceptionDetails":{"text":"Uncaught"}}}""");
        await Assert.ThrowsAsync<CdpException>(() => bad);
    }

    [Theory]
    [InlineData("ws://192.168.0.10:9222/devtools/page/1")]
    [InlineData("ws://0.0.0.0:9222/devtools/page/1")]
    [InlineData("wss://127.0.0.1:9222/devtools/page/1")]
    [InlineData("ws://example.com:9222/devtools/page/1")]
    public async Task RejectsNonLoopbackEndpoints(string url) =>
        await Assert.ThrowsAsync<ArgumentException>(() => CdpClient.ConnectAsync(new Uri(url)));
}

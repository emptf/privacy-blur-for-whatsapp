using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using WhatsAppPrivacyBlur.Core;

namespace WhatsAppPrivacyBlur.Tests;

public class PrivacyStyleInjectorTests
{
    /// <summary>Servidor CDP falso: responde a cada comando e registra método + params.</summary>
    private static async Task<List<JsonObject>> RunFakeServerAsync(WebSocket server, CancellationToken ct)
    {
        var log = new List<JsonObject>();
        var buf = new byte[256 * 1024];
        var nextScriptId = 1;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var r = await server.ReceiveAsync(buf, ct);
                if (r.MessageType == WebSocketMessageType.Close) break;
                var msg = JsonNode.Parse(Encoding.UTF8.GetString(buf, 0, r.Count))!.AsObject();
                lock (log) log.Add(msg);

                var result = (string?)msg["method"] switch
                {
                    "Page.addScriptToEvaluateOnNewDocument" => new JsonObject { ["identifier"] = $"s{nextScriptId++}" },
                    "Runtime.evaluate" => new JsonObject { ["result"] = new JsonObject { ["type"] = "boolean", ["value"] = true } },
                    _ => new JsonObject(),
                };
                var reply = new JsonObject { ["id"] = (int)msg["id"]!, ["result"] = result };
                await server.SendAsync(Encoding.UTF8.GetBytes(reply.ToJsonString()), WebSocketMessageType.Text, true, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        return log;
    }

    [Fact]
    public async Task ApplyTwice_ReplacesNewDocumentScript_AndRemoveCleansUp()
    {
        await using var p = await WsPair.CreateAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var serverTask = RunFakeServerAsync(p.Server, cts.Token);

        var injector = new PrivacyStyleInjector(p.Client);
        await injector.ApplyAsync("a{color:red}");
        await injector.ApplyAsync("a{color:blue}");
        Assert.True(injector.HasNewDocumentScript);
        await injector.RemoveAsync();
        Assert.False(injector.HasNewDocumentScript);

        cts.Cancel();
        var log = await serverTask;
        var methods = log.Select(m => (string?)m["method"]).ToList();

        Assert.Equal(
        [
            "Page.enable", "Page.addScriptToEvaluateOnNewDocument", "Runtime.evaluate",
            "Page.enable", "Page.removeScriptToEvaluateOnNewDocument", "Page.addScriptToEvaluateOnNewDocument", "Runtime.evaluate",
            "Page.removeScriptToEvaluateOnNewDocument", "Runtime.evaluate",
        ], methods);

        var removed = log.Where(m => (string?)m["method"] == "Page.removeScriptToEvaluateOnNewDocument")
                         .Select(m => (string?)m["params"]!["identifier"]).ToList();
        Assert.Equal(["s1", "s2"], removed);
    }

    [Fact]
    public void InstallScript_EmbedsCssAsJsonLiteral()
    {
        var css = "a::after{content:\"x`${alert(1)}</style>\"}\n";
        var script = PrivacyStyleInjector.BuildInstallScript(css);

        // O CSS só aparece como literal de string JSON (aspas escapadas), nunca solto no código.
        Assert.Contains(System.Text.Json.JsonSerializer.Serialize(css), script);
        Assert.DoesNotContain("</style>", script);
        Assert.Contains(PrivacyStyleInjector.StyleId, script);
        Assert.Contains("getElementById", script);
    }

    [Fact]
    public void ProbeCss_DoesNotTargetWhatsAppElements()
    {
        Assert.StartsWith("html::after{", PrivacyStyleInjector.ProbeCss);
        Assert.Contains("pointer-events:none", PrivacyStyleInjector.ProbeCss);
        Assert.DoesNotContain("filter", PrivacyStyleInjector.ProbeCss);
    }
}

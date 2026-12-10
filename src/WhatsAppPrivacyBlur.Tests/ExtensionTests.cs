using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using WhatsAppPrivacyBlur.Core;

namespace WhatsAppPrivacyBlur.Tests;

/// <summary>Garante que a extensão do Chrome usa os mesmos seletores e gera o mesmo CSS que o app de Desktop.</summary>
public class ExtensionTests
{
    private static readonly string Root = FindRoot();
    private static readonly string Ext = Path.Combine(Root, "extension");

    private static string FindRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "WhatsAppPrivacyBlur.slnx"))) return d.FullName;
        throw new DirectoryNotFoundException("Raiz do repositório não encontrada.");
    }

    [Fact]
    public void SelectorsJs_IsInSyncWithConfig()
    {
        var js = File.ReadAllText(Path.Combine(Ext, "selectors.js"));
        const string marker = "globalThis.WPB_SELECTORS = ";
        var start = js.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var json = js[start..js.LastIndexOf(';')];

        var fromJs = JsonNode.Parse(json);
        var fromConfig = JsonNode.Parse(File.ReadAllText(Path.Combine(Root, "config", "selectors.json")));
        Assert.True(JsonNode.DeepEquals(fromConfig, fromJs),
            "extension/selectors.js está desatualizado: rode scripts\\sync-extension-selectors.ps1");
    }

    [Fact]
    public void Manifest_HasMinimalPermissionsAndScope()
    {
        var m = JsonNode.Parse(File.ReadAllText(Path.Combine(Ext, "manifest.json")))!;
        Assert.Equal(3, (int)m["manifest_version"]!);
        Assert.Equal(["storage"], m["permissions"]!.AsArray().Select(x => (string)x!).ToArray());
        Assert.Null(m["host_permissions"]);
        Assert.Null(m["optional_permissions"]);
        Assert.Null(m["web_accessible_resources"]);
        var cs = Assert.Single(m["content_scripts"]!.AsArray())!;
        Assert.Equal(["https://web.whatsapp.com/*"], cs["matches"]!.AsArray().Select(x => (string)x!).ToArray());
    }

    [Fact]
    public void ExtensionCode_DoesNotReadContentOrUseNetwork()
    {
        foreach (var f in Directory.GetFiles(Ext, "*.js"))
        {
            var code = File.ReadAllText(f);
            foreach (var banned in new[] { "innerText", "innerHTML", "outerHTML", "fetch(", "XMLHttpRequest", "WebSocket", "sendBeacon",
                                           "indexedDB", "localStorage", "addEventListener('key", "addEventListener(\"key", "new MutationObserver" })
                Assert.False(code.Contains(banned, StringComparison.Ordinal), $"{Path.GetFileName(f)} contém '{banned}'");

            // Na página, textContent só é usado no <style> próprio (el = nosso elemento de estilo).
            if (f.EndsWith("content.js"))
                Assert.All(System.Text.RegularExpressions.Regex.Matches(code, @"(\w+)\.textContent").Select(m => m.Groups[1].Value),
                    v => Assert.Equal("el", v));
        }
    }

    public static TheoryData<string> OptionCases() =>
    [
        "{}",
        """{"lockAll":true}""",
        """{"blurChatPreviews":false,"blurImages":false}""",
        """{"blurPx":99}""",
        """{"blurPx":0}""",
        """{"protectionEnabled":false}""",
        """{"blurMessages":false,"blurChatPreviews":false,"blurContactNames":false,"blurImages":false,"blurAvatars":false}""",
    ];

    [Theory]
    [MemberData(nameof(OptionCases))]
    public void JsCss_MatchesDesktopCss(string optionsJson)
    {
        var node = FindNode();
        if (node is null) return; // Node.js ausente: paridade verificada apenas onde houver Node.

        var psi = new ProcessStartInfo(node) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        psi.ArgumentList.Add(Path.Combine(Ext, "tests", "build-css.js"));
        psi.ArgumentList.Add(optionsJson);
        using var p = Process.Start(psi)!;
        var jsCss = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.True(p.ExitCode == 0, p.StandardError.ReadToEnd());

        var o = JsonNode.Parse(optionsJson)!.AsObject();
        bool B(string k, bool d = true) => o[k] is { } v ? (bool)v! : d;
        var settings = new AppSettings
        {
            ProtectionEnabled = B("protectionEnabled"),
            BlurMessages = B("blurMessages"),
            BlurChatPreviews = B("blurChatPreviews"),
            BlurContactNames = B("blurContactNames"),
            BlurImages = B("blurImages"),
            BlurAvatars = B("blurAvatars"),
            LockAll = B("lockAll", false),
            BlurPx = o["blurPx"] is { } px ? (int)px : 5,
        };
        var desktopCss = settings.ProtectionEnabled
            ? BlurCssBuilder.Build(SelectorMap.LoadDefault(), settings.ToBlurOptions())
            : "";

        // Só o comentário de cabeçalho difere.
        static string Body(string css) => string.Join('\n', css.Split('\n').Where(l => !l.StartsWith("/*")));
        Assert.Equal(Body(desktopCss), Body(jsCss));
    }

    private static string? FindNode()
    {
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            var candidate = Path.Combine(dir.Trim(), "node.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }
}

using System.Net;
using WhatsAppPrivacyBlur.Core;

namespace WhatsAppPrivacyBlur.Tests;

public sealed class Step6Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wpb-tests-" + Guid.NewGuid().ToString("N"));

    public Step6Tests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void Settings_RoundTripAndDefaults()
    {
        var store = new SettingsStore(Path.Combine(_dir, "settings.json"));
        Assert.Equal(new AppSettings(), store.Load());

        var s = new AppSettings { BlurMessages = false, LockAll = true, BlurPx = 9, CdpPort = 9333, StartWithWindows = true };
        store.Save(s);
        Assert.Equal(s, store.Load());
    }

    [Fact]
    public void Settings_CorruptFileFallsBackToDefaultsAndKeepsCopy()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ not json");
        Assert.Equal(new AppSettings(), new SettingsStore(path).Load());
        Assert.True(File.Exists(path + ".bad"));
    }

    [Fact]
    public void Settings_NormalizeClampsValues()
    {
        var n = new AppSettings { BlurPx = 999, CdpPort = 80 }.Normalize();
        Assert.Equal(30, n.BlurPx);
        Assert.Equal(9222, n.CdpPort);
    }

    [Fact]
    public void Settings_FileContainsOnlyPreferences()
    {
        var path = Path.Combine(_dir, "settings.json");
        new SettingsStore(path).Save(new AppSettings());
        var keys = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path)).RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();
        Assert.Equal(
            new HashSet<string> { "SchemaVersion", "ProtectionEnabled", "BlurMessages", "BlurChatPreviews", "BlurContactNames",
                                  "BlurImages", "BlurAvatars", "LockAll", "BlurPx", "CdpPort", "StartWithWindows", "HotkeyEnabled" },
            keys);
    }

    [Fact]
    public void Log_RotatesAndKeepsBoundedFiles()
    {
        var logDir = Path.Combine(_dir, "logs");
        var (oldMax, oldKeep) = (Log.MaxBytes, Log.KeepFiles);
        try
        {
            Log.MaxBytes = 2_000;
            Log.KeepFiles = 3;
            Log.Init(logDir);
            for (int i = 0; i < 400; i++) Log.Info($"evento técnico {i}");
            var files = Directory.GetFiles(logDir).Select(f => Path.GetFileName(f)!).Order().ToArray();
            Assert.Equal(["app.log", "app.log.1", "app.log.2"], files);
            Assert.All(Directory.GetFiles(logDir), f => Assert.True(new FileInfo(f).Length < 2_500));
        }
        finally
        {
            (Log.MaxBytes, Log.KeepFiles) = (oldMax, oldKeep);
        }
    }

    [Fact]
    public void Log_DescribeIncludesTypeChain()
    {
        var d = Log.Describe(new InvalidOperationException("externa", new TimeoutException("interna")));
        Assert.Contains("System.InvalidOperationException: externa", d);
        Assert.Contains("System.TimeoutException: interna", d);
    }

    private static readonly string Pkg = @"C:\Program Files\WindowsApps\5319275A.WhatsAppDesktop_2.2647.101.0_x64__cv1g1gvanyjgm";
    private static WhatsAppDetection Running() => ProcessMonitor.Analyze(
    [
        new(-100, 1, "WhatsApp.Root.exe", $@"{Pkg}\WhatsApp.Root.exe"),
        new(-200, -100, "msedgewebview2.exe", @"C:\x\msedgewebview2.exe"),
    ]);

    [Fact]
    public void Classify_NotFound()
    {
        var s = ConnectionManager.Classify(ProcessMonitor.Analyze([]), [], false, 9222, DateTime.Now);
        Assert.Equal(ConnectionState.WhatsAppNotFound, s!.State);
    }

    [Fact]
    public void Classify_NotConfigured_AndAwaitingRestart()
    {
        Assert.Equal(ConnectionState.DebugNotConfigured, ConnectionManager.Classify(Running(), [], false, 9222, DateTime.Now)!.State);
        // PIDs fictícios: StartTime não pode ser lido → tratado como processo antigo → aguardando reinício.
        Assert.Equal(ConnectionState.AwaitingRestart, ConnectionManager.Classify(Running(), [], true, 9222, DateTime.Now)!.State);
    }

    [Fact]
    public void Classify_PortOwnedByOtherProcess_IsConflict()
    {
        var s = ConnectionManager.Classify(Running(), [new TcpListener(IPAddress.Loopback, 9222, 4242)], true, 9222, DateTime.Now);
        Assert.Equal(ConnectionState.PortConflict, s!.State);
    }

    [Fact]
    public void Classify_NonLoopbackListener_IsRefused()
    {
        var s = ConnectionManager.Classify(Running(), [new TcpListener(IPAddress.Any, 9222, -200)], true, 9222, DateTime.Now);
        Assert.Equal(ConnectionState.PortConflict, s!.State);
    }

    [Fact]
    public void Classify_LoopbackOwnedByWhatsApp_CanConnect() =>
        Assert.Null(ConnectionManager.Classify(Running(), [new TcpListener(IPAddress.Loopback, 9222, -200)], true, 9222, DateTime.Now));
}

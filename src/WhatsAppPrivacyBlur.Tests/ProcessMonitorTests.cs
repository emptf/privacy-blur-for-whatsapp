using WhatsAppPrivacyBlur.Core;

namespace WhatsAppPrivacyBlur.Tests;

public class ProcessMonitorTests
{
    private const string Pkg = @"C:\Program Files\WindowsApps\5319275A.WhatsAppDesktop_2.2647.101.0_x64__cv1g1gvanyjgm";
    private const string Wv = @"C:\Program Files (x86)\Microsoft\EdgeWebView\Application\158.0.4370.61\msedgewebview2.exe";

    [Fact]
    public void ParsesStorePackageFromPath()
    {
        var pkg = StorePackageInfo.TryParseFromPath($@"{Pkg}\WhatsApp.Root.exe");
        Assert.NotNull(pkg);
        Assert.Equal("5319275A.WhatsAppDesktop", pkg.Name);
        Assert.Equal("2.2647.101.0", pkg.Version);
        Assert.Equal("x64", pkg.Architecture);
        Assert.Equal("5319275A.WhatsAppDesktop_cv1g1gvanyjgm", pkg.FamilyName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome.exe")]
    [InlineData(@"C:\Program Files\WindowsApps\Other.App_1.0.0.0_x64__abc\WhatsApp.exe")]
    public void RejectsNonStoreWhatsAppPaths(string? path)
    {
        Assert.False(ProcessMonitor.IsStoreWhatsAppProcess(new ProcessInfo(1, 0, "WhatsApp.exe", path)));
    }

    [Fact]
    public void FindsWebView2HostAndIgnoresChromePwa()
    {
        var procs = new List<ProcessInfo>
        {
            new(100, 1, "WhatsApp.Root.exe", $@"{Pkg}\WhatsApp.Root.exe"),
            new(200, 100, "msedgewebview2.exe", Wv),
            new(201, 200, "msedgewebview2.exe", Wv),
            // Chrome com PWA do WhatsApp: não deve ser detectado.
            new(300, 1, "chrome.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe"),
            new(301, 300, "chrome.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe"),
            // WebView2 de outro aplicativo: não deve ser associado.
            new(400, 1, "Teams.exe", @"C:\Teams\Teams.exe"),
            new(401, 400, "msedgewebview2.exe", Wv),
        };

        var d = ProcessMonitor.Analyze(procs);

        Assert.True(d.Found);
        Assert.Equal(["WhatsApp.Root.exe"], d.HostExecutableNames);
        Assert.Equal([200, 201], d.WebView2Processes.Select(p => p.Pid).Order());
    }

    [Fact]
    public void ToleratesParentPidCycles()
    {
        var procs = new List<ProcessInfo>
        {
            new(10, 11, "msedgewebview2.exe", Wv),
            new(11, 10, "msedgewebview2.exe", Wv),
        };
        var d = ProcessMonitor.Analyze(procs);
        Assert.False(d.Found);
        Assert.Empty(d.WebView2Processes);
    }
}

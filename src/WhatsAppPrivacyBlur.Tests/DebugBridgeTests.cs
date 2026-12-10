using Microsoft.Win32;
using WhatsAppPrivacyBlur.Core;

namespace WhatsAppPrivacyBlur.Tests;

internal sealed class FakeRegistry : IRegistryAccess
{
    public readonly HashSet<(RegHive, string)> Keys = [];
    public readonly Dictionary<(RegHive, string, string), RegValue> Values = [];
    public bool FailWrites;

    private static string N(string s) => s.ToLowerInvariant();

    public bool KeyExists(RegHive hive, string path) => Keys.Contains((hive, N(path)));

    public RegValue? GetValue(RegHive hive, string path, string name) =>
        Values.TryGetValue((hive, N(path), N(name)), out var v) ? v : null;

    public void SetValue(RegHive hive, string path, string name, RegValue value)
    {
        if (FailWrites) throw new UnauthorizedAccessException("negado");
        var parts = path.Split('\\');
        for (int i = 1; i <= parts.Length; i++) Keys.Add((hive, N(string.Join('\\', parts[..i]))));
        Values[(hive, N(path), N(name))] = value;
    }

    public void DeleteValue(RegHive hive, string path, string name) => Values.Remove((hive, N(path), N(name)));

    public bool DeleteKeyIfEmpty(RegHive hive, string path)
    {
        var p = N(path);
        if (!Keys.Contains((hive, p))) return false;
        if (Values.Keys.Any(k => k.Item1 == hive && k.Item2 == p)) return false;
        if (Keys.Any(k => k.Item1 == hive && k.Item2.StartsWith(p + "\\"))) return false;
        Keys.Remove((hive, p));
        return true;
    }
}

internal sealed class MemoryStore : IBackupStore
{
    private string _json = System.Text.Json.JsonSerializer.Serialize(new RegistryBackupFile());
    public RegistryBackupFile Load() => System.Text.Json.JsonSerializer.Deserialize<RegistryBackupFile>(_json)!;
    public void Save(RegistryBackupFile file) => _json = System.Text.Json.JsonSerializer.Serialize(file);
}

public class DebugBridgeTests
{
    private const RegHive CU = RegHive.CurrentUser;
    private static readonly string Key = WebView2DebugBridge.PolicyKeyPath;

    private readonly FakeRegistry _reg = new();
    private readonly MemoryStore _store = new();
    private readonly WebView2DebugBridge _bridge;

    public DebugBridgeTests()
    {
        _reg.Keys.Add((CU, "software"));
        _reg.Keys.Add((CU, "software\\policies"));
        _bridge = new WebView2DebugBridge(_reg, new RegistryBackupManager(_reg, _store));
    }

    [Fact]
    public void EnableThenDisable_LeavesRegistryExactlyAsBefore()
    {
        var keysBefore = _reg.Keys.ToHashSet();

        var r = _bridge.Enable(CU, ["WhatsApp.Root.exe"], 9222);
        Assert.Equal(EnableOutcome.Enabled, Assert.Single(r).Outcome);
        Assert.Equal("--remote-debugging-port=9222", _reg.GetValue(CU, Key, "WhatsApp.Root.exe")!.Data);

        var d = Assert.Single(_bridge.Disable());
        Assert.Equal(RestoreOutcome.Deleted, d.Outcome);
        Assert.Null(_reg.GetValue(CU, Key, "WhatsApp.Root.exe"));
        Assert.Equal(keysBefore, _reg.Keys);
    }

    [Fact]
    public void PreexistingValue_IsPreservedAndRestoredExactly()
    {
        _reg.SetValue(CU, Key, "WhatsApp.Root.exe", new RegValue(RegistryValueKind.ExpandString, "--lang=pt-BR"));
        _reg.SetValue(CU, Key, "Other.exe", new RegValue(RegistryValueKind.String, "--foo"));

        _bridge.Enable(CU, ["WhatsApp.Root.exe"], 9222);
        Assert.Equal("--lang=pt-BR --remote-debugging-port=9222", _reg.GetValue(CU, Key, "WhatsApp.Root.exe")!.Data);

        Assert.Equal(RestoreOutcome.Restored, Assert.Single(_bridge.Disable()).Outcome);
        Assert.Equal(new RegValue(RegistryValueKind.ExpandString, "--lang=pt-BR"), _reg.GetValue(CU, Key, "WhatsApp.Root.exe"));
        Assert.Equal(new RegValue(RegistryValueKind.String, "--foo"), _reg.GetValue(CU, Key, "Other.exe"));
        Assert.True(_reg.KeyExists(CU, Key));
    }

    [Fact]
    public void Enable_IsIdempotent()
    {
        _bridge.Enable(CU, ["WhatsApp.Root.exe"], 9222);
        var second = _bridge.Enable(CU, ["WhatsApp.Root.exe"], 9222);
        Assert.Equal(EnableOutcome.AlreadyEnabled, Assert.Single(second).Outcome);
        Assert.Single(_bridge.Disable());
    }

    [Fact]
    public void ThirdPartyDebugConfig_IsNotTouched()
    {
        _reg.SetValue(CU, Key, "WhatsApp.Root.exe", new RegValue(RegistryValueKind.String, "--remote-debugging-port=9333"));
        var r = _bridge.Enable(CU, ["WhatsApp.Root.exe"], 9222);
        Assert.Equal(EnableOutcome.ThirdPartyDebugConfig, Assert.Single(r).Outcome);
        Assert.Empty(_bridge.Disable());
        Assert.Equal("--remote-debugging-port=9333", _reg.GetValue(CU, Key, "WhatsApp.Root.exe")!.Data);
    }

    [Fact]
    public void ExternalModificationAfterEnable_IsNotOverwrittenOnDisable()
    {
        _bridge.Enable(CU, ["WhatsApp.Root.exe"], 9222);
        _reg.SetValue(CU, Key, "WhatsApp.Root.exe", new RegValue(RegistryValueKind.String, "--changed-by-user"));

        Assert.Equal(RestoreOutcome.ModifiedExternally, Assert.Single(_bridge.Disable()).Outcome);
        Assert.Equal("--changed-by-user", _reg.GetValue(CU, Key, "WhatsApp.Root.exe")!.Data);
    }

    [Fact]
    public void FailedWrite_LeavesNoBackupAndNoKeys()
    {
        var keysBefore = _reg.Keys.ToHashSet();
        _reg.FailWrites = true;
        Assert.Throws<UnauthorizedAccessException>(() => _bridge.Enable(CU, ["WhatsApp.Root.exe"], 9222));
        Assert.Empty(_bridge.Disable());
        Assert.Equal(keysBefore, _reg.Keys);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("WhatsApp*.exe")]
    [InlineData("msedge.exe")]
    [InlineData("..\\WhatsApp.exe")]
    [InlineData("WhatsApp.Root")]
    public void RejectsInvalidExeNames(string name)
    {
        Assert.Throws<ArgumentException>(() => _bridge.Enable(CU, [name], 9222));
        Assert.Empty(_reg.Values);
    }

    [Theory]
    [InlineData(80)]
    [InlineData(70000)]
    public void RejectsInvalidPorts(int port) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => _bridge.Enable(CU, ["WhatsApp.Root.exe"], port));

    [Fact]
    public void ArgumentsAreLoopbackOnlyAndMinimal()
    {
        var a = WebView2DebugBridge.BuildArguments(9222);
        Assert.DoesNotContain("0.0.0.0", a);
        Assert.DoesNotContain("remote-debugging-address", a);
        Assert.DoesNotContain("allow-origins", a);
    }

    [Fact]
    public void CdpTarget_ToStringHidesUrl()
    {
        var t = new CdpTarget("1", "page", "https://web.whatsapp.com/some/private/path?x=5511999", "ws://127.0.0.1:9222/devtools/page/1");
        Assert.True(t.IsWhatsAppPage);
        Assert.True(t.HasLoopbackWebSocket(9222));
        Assert.DoesNotContain("5511", t.ToString());
        Assert.False(new CdpTarget("2", "page", "https://evil.example/web.whatsapp.com", null).IsWhatsAppPage);
    }
}

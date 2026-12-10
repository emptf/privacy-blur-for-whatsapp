using System.Runtime.InteropServices;
using System.Text;
using WhatsAppPrivacyBlur.Core.Native;

namespace WhatsAppPrivacyBlur.Core;

public sealed record ProcessInfo(int Pid, int ParentPid, string Name, string? Path);

/// <summary>Pacote MSIX deduzido da pasta de instalação (…\WindowsApps\&lt;PackageFullName&gt;\…).</summary>
public sealed record StorePackageInfo(string Name, string Version, string Architecture, string PublisherId, string InstallDir)
{
    public string FamilyName => $"{Name}_{PublisherId}";

    /// <summary>Interpreta "Nome_Versão_Arq_Recurso_PublisherId".</summary>
    public static StorePackageInfo? TryParseFromPath(string? exePath)
    {
        if (string.IsNullOrEmpty(exePath)) return null;
        var dir = System.IO.Path.GetDirectoryName(exePath);
        if (dir is null) return null;
        var parent = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(dir) ?? "");
        if (!parent.Equals("WindowsApps", StringComparison.OrdinalIgnoreCase)) return null;

        var parts = System.IO.Path.GetFileName(dir).Split('_');
        if (parts.Length != 5) return null;
        return new StorePackageInfo(parts[0], parts[1], parts[2], parts[4], dir);
    }
}

public sealed record WhatsAppDetection(
    IReadOnlyList<ProcessInfo> AppProcesses,
    IReadOnlyList<ProcessInfo> WebView2HostProcesses,
    IReadOnlyList<ProcessInfo> WebView2Processes,
    StorePackageInfo? Package)
{
    public bool Found => AppProcesses.Count > 0;

    /// <summary>Nomes de executável que hospedam o WebView2 (candidatos ao valor de Registro).</summary>
    public IReadOnlyList<string> HostExecutableNames =>
        WebView2HostProcesses.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}

/// <summary>Detecta o WhatsApp Desktop da Microsoft Store e a árvore de processos WebView2 associada.</summary>
public static class ProcessMonitor
{
    public const string StorePackageName = "5319275A.WhatsAppDesktop";
    private const string WebView2ExeName = "msedgewebview2.exe";

    public static WhatsAppDetection Detect() => Analyze(SnapshotProcesses());

    /// <summary>Lógica pura (testável): identifica processos do app e o(s) host(s) do WebView2.</summary>
    public static WhatsAppDetection Analyze(IReadOnlyList<ProcessInfo> processes)
    {
        // Somente executáveis dentro do pacote MSIX do WhatsApp Desktop.
        // Isso exclui automaticamente o WhatsApp Web/PWA do Chrome (chrome.exe fora do pacote).
        var app = processes.Where(IsStoreWhatsAppProcess).ToList();
        var appPids = app.Select(p => p.Pid).ToHashSet();

        var byPid = processes.GroupBy(p => p.Pid).ToDictionary(g => g.Key, g => g.First());

        // Processos msedgewebview2 cuja cadeia de ancestrais chega a um processo do app.
        var webviews = new List<ProcessInfo>();
        var hosts = new Dictionary<int, ProcessInfo>();
        foreach (var p in processes.Where(p => p.Name.Equals(WebView2ExeName, StringComparison.OrdinalIgnoreCase)))
        {
            var host = FindAppAncestor(p, byPid, appPids);
            if (host is null) continue;
            webviews.Add(p);
            hosts.TryAdd(host.Pid, host);
        }

        var package = app.Select(p => StorePackageInfo.TryParseFromPath(p.Path)).FirstOrDefault(x => x is not null);
        return new WhatsAppDetection(app, hosts.Values.ToList(), webviews, package);
    }

    public static bool IsStoreWhatsAppProcess(ProcessInfo p)
    {
        var pkg = StorePackageInfo.TryParseFromPath(p.Path);
        return pkg is not null
            && pkg.Name.Equals(StorePackageName, StringComparison.OrdinalIgnoreCase)
            && p.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
    }

    private static ProcessInfo? FindAppAncestor(ProcessInfo p, Dictionary<int, ProcessInfo> byPid, HashSet<int> appPids)
    {
        var seen = new HashSet<int>();
        var cur = p;
        while (seen.Add(cur.Pid) && byPid.TryGetValue(cur.ParentPid, out var parent))
        {
            if (appPids.Contains(parent.Pid)) return parent;
            cur = parent;
        }
        return null;
    }

    public static List<ProcessInfo> SnapshotProcesses()
    {
        var result = new List<ProcessInfo>();
        var snap = NativeMethods.CreateToolhelp32Snapshot(NativeMethods.TH32CS_SNAPPROCESS, 0);
        if (snap == NativeMethods.INVALID_HANDLE_VALUE)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var entry = new NativeMethods.PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<NativeMethods.PROCESSENTRY32W>() };
            if (!NativeMethods.Process32FirstW(snap, ref entry)) return result;
            do
            {
                var pid = (int)entry.th32ProcessID;
                result.Add(new ProcessInfo(pid, (int)entry.th32ParentProcessID, entry.szExeFile, TryGetImagePath(pid)));
            } while (NativeMethods.Process32NextW(snap, ref entry));
        }
        finally
        {
            NativeMethods.CloseHandle(snap);
        }
        return result;
    }

    private static string? TryGetImagePath(int pid)
    {
        if (pid <= 4) return null;
        var h = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            uint size = (uint)sb.Capacity;
            return NativeMethods.QueryFullProcessImageNameW(h, 0, sb, ref size) ? sb.ToString(0, (int)size) : null;
        }
        finally
        {
            NativeMethods.CloseHandle(h);
        }
    }
}

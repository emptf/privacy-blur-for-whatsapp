using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace WhatsAppPrivacyBlur.Core;

/// <summary>Reinicia/abre o WhatsApp Desktop. Só deve ser chamado após confirmação explícita do usuário.</summary>
public static partial class WhatsAppLauncher
{
    [GeneratedRegex(@"^[A-Za-z0-9.\-]+_[a-z0-9]{13}$")]
    private static partial Regex FamilyNamePattern();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9.]{0,63}$")]
    private static partial Regex AppIdPattern();

    public static string ReadAppId(StorePackageInfo pkg)
    {
        var manifest = XDocument.Load(Path.Combine(pkg.InstallDir, "AppxManifest.xml"));
        var id = manifest.Descendants().FirstOrDefault(e => e.Name.LocalName == "Application")?.Attribute("Id")?.Value;
        return id is not null && AppIdPattern().IsMatch(id) ? id : throw new InvalidDataException("Id de aplicativo inválido no manifesto.");
    }

    public static void Launch(StorePackageInfo pkg)
    {
        if (!FamilyNamePattern().IsMatch(pkg.FamilyName)) throw new InvalidDataException("Nome de família do pacote inválido.");
        var aumid = $"{pkg.FamilyName}!{ReadAppId(pkg)}";
        Process.Start(new ProcessStartInfo($@"shell:AppsFolder\{aumid}") { UseShellExecute = true })?.Dispose();
        Log.Info($"WhatsApp iniciado ({pkg.Name} {pkg.Version}).");
    }

    /// <summary>Encerra os processos do app detectados (e seus WebView2) e abre o WhatsApp novamente.</summary>
    public static async Task RestartAsync(WhatsAppDetection det, CancellationToken ct = default)
    {
        var pkg = det.Package ?? throw new InvalidOperationException("Pacote do WhatsApp não identificado.");
        foreach (var p in det.AppProcesses)
        {
            try
            {
                using var proc = Process.GetProcessById(p.Pid);
                if (!proc.ProcessName.StartsWith("WhatsApp", StringComparison.OrdinalIgnoreCase)) continue;
                proc.Kill(entireProcessTree: true);
            }
            catch (ArgumentException) { /* já encerrado */ }
            catch (InvalidOperationException) { }
        }
        Log.Info($"WhatsApp encerrado para reinício ({det.AppProcesses.Count} processo(s)).");

        var webviewPids = det.WebView2Processes.Select(p => p.Pid).ToHashSet();
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline && ProcessMonitor.SnapshotProcesses().Any(p => webviewPids.Contains(p.Pid) || det.AppProcesses.Any(a => a.Pid == p.Pid)))
            await Task.Delay(300, ct);

        Launch(pkg);
    }
}

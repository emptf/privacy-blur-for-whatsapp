using System.ComponentModel;
using System.Diagnostics;
using WhatsAppPrivacyBlur.Core;

namespace WhatsAppPrivacyBlur.App;

/// <summary>
/// Operações que exigem administrador (HKCU\Software\Policies só é gravável por administradores).
/// O processo principal se relança com "runas" e um destes argumentos; nada além disso roda elevado.
/// </summary>
internal static class ElevatedOperations
{
    public const int Ok = 0, Failed = 1, NotFound = 2, Cancelled = 3, AccessDenied = 5, ExternallyModified = 6;

    private const string EnableArg = "--elevated-enable-bridge";
    private const string RestoreArg = "--elevated-restore-bridge";

    public static int RequestEnable(int port) => RunElevated($"{EnableArg} {port}");
    public static int RequestRestore() => RunElevated(RestoreArg);

    private static int RunElevated(string arguments)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, arguments)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (p is null) return Failed;
            p.WaitForExit();
            return p.ExitCode;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED (UAC recusado)
        {
            Log.Info("Elevação recusada pelo usuário.");
            return Cancelled;
        }
    }

    public static int Run(string[] args)
    {
        var registry = new WindowsRegistryAccess();
        var bridge = new WebView2DebugBridge(registry, new RegistryBackupManager(registry, new JsonFileBackupStore(AppPaths.RegistryBackupFile)));
        try
        {
            switch (args[0])
            {
                case EnableArg when args.Length == 2 && int.TryParse(args[1], out var port):
                {
                    var det = ProcessMonitor.Detect();
                    if (det.HostExecutableNames.Count == 0) { Log.Warn("Elevado: WhatsApp não encontrado."); return NotFound; }
                    var changes = bridge.Enable(RegHive.CurrentUser, det.HostExecutableNames, port);
                    foreach (var c in changes) Log.Info($"Elevado: {c.Hive} {c.ExeName} → {c.Outcome}");
                    return changes.All(c => c.Outcome is EnableOutcome.Enabled or EnableOutcome.AlreadyEnabled) ? Ok : ExternallyModified;
                }
                case RestoreArg:
                {
                    var results = bridge.Disable();
                    foreach (var r in results) Log.Info($"Elevado: restauração {r.Entry.Hive} {r.Entry.ValueName} → {r.Outcome}");
                    return results.Any(r => r.Outcome == RestoreOutcome.ModifiedExternally) ? ExternallyModified : Ok;
                }
                default:
                    Log.Warn("Elevado: argumento inválido.");
                    return Failed;
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            Log.Error("Elevado: acesso negado ao Registro", ex);
            return AccessDenied;
        }
        catch (Exception ex)
        {
            Log.Error("Elevado: falha", ex);
            return Failed;
        }
    }
}

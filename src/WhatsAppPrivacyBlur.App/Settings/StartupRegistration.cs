using Microsoft.Win32;
using WhatsAppPrivacyBlur.Core;

namespace WhatsAppPrivacyBlur.App.Settings;

/// <summary>Iniciar com o Windows via HKCU\...\Run. Só remove o valor se ele apontar para este executável.</summary>
internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "WhatsAppPrivacyBlur";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
            var current = key.GetValue(ValueName) as string;
            if (enabled && current != Command)
            {
                key.SetValue(ValueName, Command, RegistryValueKind.String);
                Log.Info("Inicialização com o Windows habilitada.");
            }
            else if (!enabled && current is not null && string.Equals(current, Command, StringComparison.OrdinalIgnoreCase))
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                Log.Info("Inicialização com o Windows desabilitada.");
            }
        }
        catch (Exception ex)
        {
            Log.Error("Falha ao ajustar inicialização com o Windows", ex);
        }
    }
}

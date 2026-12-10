using Microsoft.Win32;

namespace WhatsAppPrivacyBlur.Core;

public sealed record RegistryValueSnapshot(string Hive, string Name, RegistryValueKind Kind, string? Data);

/// <summary>Leitura (somente leitura) do runtime WebView2 e das políticas existentes.</summary>
public static class WebView2Environment
{
    public const string RuntimeClientGuid = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
    public const string PolicyKeyPath = @"Software\Policies\Microsoft\Edge\WebView2\AdditionalBrowserArguments";
    public const string EnvVarName = "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS";

    /// <summary>Versão do Evergreen Runtime registrada no EdgeUpdate (máquina ou usuário).</summary>
    public static string? GetRuntimeVersion()
    {
        string[] machineKeys =
        [
            $@"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{RuntimeClientGuid}",
            $@"SOFTWARE\Microsoft\EdgeUpdate\Clients\{RuntimeClientGuid}",
        ];
        foreach (var k in machineKeys)
        {
            using var key = Registry.LocalMachine.OpenSubKey(k);
            if (key?.GetValue("pv") is string v && v != "0.0.0.0") return v;
        }
        using var user = Registry.CurrentUser.OpenSubKey($@"Software\Microsoft\EdgeUpdate\Clients\{RuntimeClientGuid}");
        return user?.GetValue("pv") as string;
    }

    /// <summary>Todos os valores existentes na chave de política, em HKCU e HKLM.</summary>
    public static IReadOnlyList<RegistryValueSnapshot> ReadExistingPolicies()
    {
        var result = new List<RegistryValueSnapshot>();
        foreach (var (hiveName, hive) in new[] { ("HKCU", Registry.CurrentUser), ("HKLM", Registry.LocalMachine) })
        {
            using var key = hive.OpenSubKey(PolicyKeyPath);
            if (key is null) continue;
            foreach (var name in key.GetValueNames())
            {
                var kind = key.GetValueKind(name);
                result.Add(new RegistryValueSnapshot(hiveName, name, kind, key.GetValue(name)?.ToString()));
            }
        }
        return result;
    }

    public static (string? User, string? Machine) ReadGlobalEnvVar() =>
        (Environment.GetEnvironmentVariable(EnvVarName, EnvironmentVariableTarget.User),
         Environment.GetEnvironmentVariable(EnvVarName, EnvironmentVariableTarget.Machine));
}

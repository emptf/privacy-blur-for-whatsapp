using System.Text.RegularExpressions;

namespace WhatsAppPrivacyBlur.Core;

public enum EnableOutcome { Enabled, AlreadyEnabled, ExternallyModified, ThirdPartyDebugConfig }

public sealed record BridgeChange(RegHive Hive, string ExeName, EnableOutcome Outcome, string? Detail = null);

/// <summary>
/// Gerencia a política AdditionalBrowserArguments do WebView2 somente para executáveis do WhatsApp
/// explicitamente informados. Nunca usa curinga, nunca usa variável de ambiente global.
/// </summary>
public sealed partial class WebView2DebugBridge(IRegistryAccess registry, RegistryBackupManager backups)
{
    public const int DefaultPort = 9222;
    public static string PolicyKeyPath => WebView2Environment.PolicyKeyPath;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}\.exe$")]
    private static partial Regex ExeNamePattern();

    /// <summary>
    /// Argumento mínimo. Não incluímos --remote-allow-origins: o cliente .NET não envia Origin,
    /// e sem essa flag o Chromium recusa WebSockets vindos de páginas web (que sempre enviam Origin).
    /// O Chromium escuta em 127.0.0.1 por padrão; a escuta é verificada após o reinício.
    /// </summary>
    public static string BuildArguments(int port)
    {
        ValidatePort(port);
        return $"--remote-debugging-port={port}";
    }

    public static void ValidatePort(int port)
    {
        if (port is < 1024 or > 65535) throw new ArgumentOutOfRangeException(nameof(port), "Porta deve estar entre 1024 e 65535.");
    }

    public static void ValidateExeName(string exeName)
    {
        if (exeName.Contains('*') || exeName.Contains('?') || !ExeNamePattern().IsMatch(exeName))
            throw new ArgumentException($"Nome de executável inválido: '{exeName}'.", nameof(exeName));
        if (!exeName.StartsWith("WhatsApp", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"'{exeName}' não é um executável do WhatsApp.", nameof(exeName));
    }

    public IReadOnlyList<BridgeChange> Enable(RegHive hive, IEnumerable<string> exeNames, int port)
    {
        var args = BuildArguments(port);
        var names = exeNames.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (names.Count == 0) throw new ArgumentException("Nenhum executável do WhatsApp informado.", nameof(exeNames));
        names.ForEach(ValidateExeName);

        var changes = new List<BridgeChange>();
        foreach (var exe in names)
        {
            var existing = backups.Find(hive, PolicyKeyPath, exe);
            var current = registry.GetValue(hive, PolicyKeyPath, exe);

            if (existing is not null)
            {
                changes.Add(current?.Data == existing.WrittenData
                    ? new BridgeChange(hive, exe, EnableOutcome.AlreadyEnabled)
                    : new BridgeChange(hive, exe, EnableOutcome.ExternallyModified,
                        "O valor foi alterado por outro programa depois da nossa gravação; nada foi feito."));
                continue;
            }

            if (current is not null && current.Data.Contains("--remote-debugging", StringComparison.OrdinalIgnoreCase))
            {
                changes.Add(new BridgeChange(hive, exe, EnableOutcome.ThirdPartyDebugConfig,
                    "Já existe configuração de depuração criada por outro programa; não será alterada."));
                continue;
            }

            // Preserva argumentos preexistentes de terceiros e acrescenta o nosso.
            var newData = string.IsNullOrWhiteSpace(current?.Data) ? args : $"{current!.Data.Trim()} {args}";
            backups.WriteWithBackup(hive, PolicyKeyPath, exe, newData);
            changes.Add(new BridgeChange(hive, exe, EnableOutcome.Enabled));
        }
        return changes;
    }

    /// <summary>Restaura somente as entradas de política criadas/alteradas por este utilitário.</summary>
    public IReadOnlyList<RestoreResult> Disable(RegHive? hive = null) =>
        backups.Entries
            .Where(e => e.KeyPath.Equals(PolicyKeyPath, StringComparison.OrdinalIgnoreCase) && (hive is null || e.Hive == hive))
            .Select(backups.Restore)
            .ToList();
}

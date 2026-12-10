using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace WhatsAppPrivacyBlur.Core;

/// <summary>Registro de uma alteração feita pelo utilitário, com o estado anterior exato.</summary>
public sealed record RegistryBackupEntry(
    RegHive Hive,
    string KeyPath,
    string ValueName,
    bool ValueExisted,
    RegistryValueKind? OriginalKind,
    string? OriginalData,
    string WrittenData,
    RegistryValueKind WrittenKind,
    IReadOnlyList<string> CreatedKeys,
    DateTime TimestampUtc)
{
    public bool Matches(RegHive hive, string keyPath, string valueName) =>
        Hive == hive
        && KeyPath.Equals(keyPath, StringComparison.OrdinalIgnoreCase)
        && ValueName.Equals(valueName, StringComparison.OrdinalIgnoreCase);
}

public sealed class RegistryBackupFile
{
    public int SchemaVersion { get; set; } = 1;
    public List<RegistryBackupEntry> Entries { get; set; } = [];
}

public interface IBackupStore
{
    RegistryBackupFile Load();
    void Save(RegistryBackupFile file);
}

public sealed class JsonFileBackupStore(string path) : IBackupStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string Path { get; } = path;

    public RegistryBackupFile Load() =>
        File.Exists(Path)
            ? JsonSerializer.Deserialize<RegistryBackupFile>(File.ReadAllText(Path), Options) ?? new()
            : new();

    public void Save(RegistryBackupFile file)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var tmp = Path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(file, Options));
        File.Move(tmp, Path, overwrite: true);
    }
}

public enum RestoreOutcome { Restored, Deleted, AlreadyGone, ModifiedExternally }

public sealed record RestoreResult(RegistryBackupEntry Entry, RestoreOutcome Outcome, IReadOnlyList<string> RemovedKeys);

/// <summary>
/// Grava valores REG_SZ salvando antes o estado anterior, e restaura exatamente esse estado.
/// Nunca toca em valores que não foram criados/alterados por ele.
/// </summary>
public sealed class RegistryBackupManager(IRegistryAccess registry, IBackupStore store)
{
    public IReadOnlyList<RegistryBackupEntry> Entries => store.Load().Entries;

    public RegistryBackupEntry? Find(RegHive hive, string keyPath, string valueName) =>
        store.Load().Entries.FirstOrDefault(e => e.Matches(hive, keyPath, valueName));

    /// <summary>Faz backup do estado atual (se ainda não houver) e grava o novo valor.</summary>
    public RegistryBackupEntry WriteWithBackup(RegHive hive, string keyPath, string valueName, string newData)
    {
        var file = store.Load();
        if (file.Entries.Any(e => e.Matches(hive, keyPath, valueName)))
            throw new InvalidOperationException("Já existe backup para este valor; restaure antes de gravar novamente.");

        var current = registry.GetValue(hive, keyPath, valueName);
        if (current is not null && current.Kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString))
            throw new InvalidOperationException($"O valor existente é do tipo {current.Kind}; não será alterado.");

        var entry = new RegistryBackupEntry(
            hive, keyPath, valueName,
            ValueExisted: current is not null,
            OriginalKind: current?.Kind,
            OriginalData: current?.Data,
            WrittenData: newData,
            WrittenKind: current?.Kind ?? RegistryValueKind.String,
            CreatedKeys: MissingKeys(hive, keyPath),
            TimestampUtc: DateTime.UtcNow);

        // Backup persistido ANTES da alteração.
        file.Entries.Add(entry);
        store.Save(file);

        try
        {
            registry.SetValue(hive, keyPath, valueName, new RegValue(entry.WrittenKind, newData));
        }
        catch
        {
            // Desfaz o que for possível e remove o backup que não chegou a ser usado.
            if (registry.GetValue(hive, keyPath, valueName) is null)
                foreach (var k in entry.CreatedKeys) registry.DeleteKeyIfEmpty(hive, k);
            file.Entries.Remove(entry);
            store.Save(file);
            throw;
        }
        return entry;
    }

    public RestoreResult Restore(RegistryBackupEntry entry)
    {
        var current = registry.GetValue(entry.Hive, entry.KeyPath, entry.ValueName);
        RestoreOutcome outcome;

        if (current is null)
        {
            outcome = RestoreOutcome.AlreadyGone;
        }
        else if (current.Data != entry.WrittenData)
        {
            // Alguém alterou depois de nós: não sobrescrever, manter o backup para análise.
            return new RestoreResult(entry, RestoreOutcome.ModifiedExternally, []);
        }
        else if (entry.ValueExisted)
        {
            registry.SetValue(entry.Hive, entry.KeyPath, entry.ValueName,
                new RegValue(entry.OriginalKind ?? RegistryValueKind.String, entry.OriginalData ?? ""));
            outcome = RestoreOutcome.Restored;
        }
        else
        {
            registry.DeleteValue(entry.Hive, entry.KeyPath, entry.ValueName);
            outcome = RestoreOutcome.Deleted;
        }

        var removed = new List<string>();
        foreach (var k in entry.CreatedKeys) // do mais profundo ao mais raso
            if (registry.DeleteKeyIfEmpty(entry.Hive, k)) removed.Add(k);
            else break;

        var file = store.Load();
        file.Entries.RemoveAll(e => e.Matches(entry.Hive, entry.KeyPath, entry.ValueName));
        store.Save(file);
        return new RestoreResult(entry, outcome, removed);
    }

    /// <summary>Chaves do caminho que ainda não existem, da mais profunda para a mais rasa.</summary>
    private List<string> MissingKeys(RegHive hive, string keyPath)
    {
        var missing = new List<string>();
        var path = keyPath.TrimEnd('\\');
        while (!string.IsNullOrEmpty(path) && !registry.KeyExists(hive, path))
        {
            missing.Add(path);
            var idx = path.LastIndexOf('\\');
            path = idx < 0 ? "" : path[..idx];
        }
        return missing;
    }
}

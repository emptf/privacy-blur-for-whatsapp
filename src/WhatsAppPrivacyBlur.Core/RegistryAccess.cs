using Microsoft.Win32;

namespace WhatsAppPrivacyBlur.Core;

public enum RegHive { CurrentUser, LocalMachine }

public sealed record RegValue(RegistryValueKind Kind, string Data);

/// <summary>Abstração mínima do Registro (permite testes com implementação em memória).</summary>
public interface IRegistryAccess
{
    bool KeyExists(RegHive hive, string path);
    /// <summary>Retorna null se o valor não existir. Valores não-string retornam Data = "" e o Kind real.</summary>
    RegValue? GetValue(RegHive hive, string path, string name);
    /// <summary>Cria a chave se necessário e grava o valor.</summary>
    void SetValue(RegHive hive, string path, string name, RegValue value);
    void DeleteValue(RegHive hive, string path, string name);
    /// <summary>Apaga a chave somente se não tiver valores nem subchaves.</summary>
    bool DeleteKeyIfEmpty(RegHive hive, string path);
}

public sealed class WindowsRegistryAccess : IRegistryAccess
{
    private static RegistryKey Root(RegHive hive) => hive switch
    {
        RegHive.CurrentUser => Registry.CurrentUser,
        RegHive.LocalMachine => Registry.LocalMachine,
        _ => throw new ArgumentOutOfRangeException(nameof(hive)),
    };

    public bool KeyExists(RegHive hive, string path)
    {
        using var k = Root(hive).OpenSubKey(path);
        return k is not null;
    }

    public RegValue? GetValue(RegHive hive, string path, string name)
    {
        using var k = Root(hive).OpenSubKey(path);
        if (k is null || !k.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase)) return null;
        var kind = k.GetValueKind(name);
        var data = kind is RegistryValueKind.String or RegistryValueKind.ExpandString
            ? (string?)k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) ?? ""
            : "";
        return new RegValue(kind, data);
    }

    public void SetValue(RegHive hive, string path, string name, RegValue value)
    {
        if (value.Kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString))
            throw new NotSupportedException("Somente valores REG_SZ/REG_EXPAND_SZ são gravados por este utilitário.");
        using var k = Root(hive).CreateSubKey(path, writable: true);
        k.SetValue(name, value.Data, value.Kind);
    }

    public void DeleteValue(RegHive hive, string path, string name)
    {
        using var k = Root(hive).OpenSubKey(path, writable: true);
        k?.DeleteValue(name, throwOnMissingValue: false);
    }

    public bool DeleteKeyIfEmpty(RegHive hive, string path)
    {
        using (var k = Root(hive).OpenSubKey(path))
        {
            if (k is null) return false;
            if (k.ValueCount > 0 || k.SubKeyCount > 0) return false;
        }
        Root(hive).DeleteSubKey(path, throwOnMissingSubKey: false);
        return true;
    }
}

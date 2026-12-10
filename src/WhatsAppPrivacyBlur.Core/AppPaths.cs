namespace WhatsAppPrivacyBlur.Core;

public static class AppPaths
{
    public static string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WhatsAppPrivacyBlur");

    public static string RegistryBackupFile => Path.Combine(DataDir, "registry-backup.json");
    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string LogDir => Path.Combine(DataDir, "logs");
}

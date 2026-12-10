using System.Text.Json;

namespace WhatsAppPrivacyBlur.Core;

/// <summary>Somente preferências do utilitário. Nada de conteúdo do WhatsApp.</summary>
public sealed record AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public bool ProtectionEnabled { get; init; } = true;
    public bool BlurMessages { get; init; } = true;
    public bool BlurChatPreviews { get; init; } = true;
    public bool BlurContactNames { get; init; } = true;
    public bool BlurImages { get; init; } = true;
    public bool BlurAvatars { get; init; } = true;
    public bool LockAll { get; init; }
    public int BlurPx { get; init; } = 5;
    public int CdpPort { get; init; } = WebView2DebugBridge.DefaultPort;
    public bool StartWithWindows { get; init; }
    public bool HotkeyEnabled { get; init; } = true;

    public BlurOptions ToBlurOptions() => new()
    {
        Messages = BlurMessages,
        ChatPreviews = BlurChatPreviews,
        ContactNames = BlurContactNames,
        Images = BlurImages,
        Avatars = BlurAvatars,
        LockAll = LockAll,
        BlurPx = BlurPx,
    };

    public AppSettings Normalize() => this with
    {
        SchemaVersion = CurrentSchemaVersion,
        BlurPx = Math.Clamp(BlurPx, 1, 30),
        CdpPort = CdpPort is >= 1024 and <= 65535 ? CdpPort : WebView2DebugBridge.DefaultPort,
    };
}

public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public string Path { get; } = path;

    /// <summary>Arquivo ausente ou corrompido → padrões (o arquivo corrompido é preservado como .bad).</summary>
    public AppSettings Load()
    {
        if (!File.Exists(Path)) return new AppSettings();
        try
        {
            return (JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path), Options) ?? new()).Normalize();
        }
        catch (JsonException ex)
        {
            Log.Warn($"settings.json inválido ({ex.GetType().Name}); usando padrões.");
            try { File.Copy(Path, Path + ".bad", overwrite: true); } catch (IOException) { }
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var tmp = Path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings.Normalize(), Options));
        File.Move(tmp, Path, overwrite: true);
    }
}

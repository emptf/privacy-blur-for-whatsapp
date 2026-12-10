using System.Text;

namespace WhatsAppPrivacyBlur.Core;

/// <summary>
/// Log técnico com rotação por tamanho. Somente eventos técnicos: nunca passar conteúdo de mensagens,
/// nomes, números, URLs de targets ou payloads CDP. Exceções são registradas por tipo, mensagem e stack.
/// </summary>
public static class Log
{
    private static readonly Lock Gate = new();
    private static string? _file;

    public static long MaxBytes { get; set; } = 512 * 1024;
    public static int KeepFiles { get; set; } = 3;
    public static string? FilePath => _file;

    public static void Init(string directory)
    {
        Directory.CreateDirectory(directory);
        _file = Path.Combine(directory, "app.log");
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warn(string message) => Write("WARN", message);

    public static void Error(string message, Exception? ex = null) =>
        Write("ERRO", ex is null ? message : $"{message} | {Describe(ex)}");

    /// <summary>Tipo + mensagem + stack. Mensagens de exceção vêm de código próprio/.NET, não da página.</summary>
    public static string Describe(Exception ex)
    {
        var sb = new StringBuilder();
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (sb.Length > 0) sb.Append(" --> ");
            sb.Append(e.GetType().FullName).Append(": ").Append(e.Message);
        }
        if (ex.StackTrace is { } st) sb.Append('\n').Append(st);
        return sb.ToString();
    }

    private static void Write(string level, string message)
    {
        var file = _file;
        if (file is null) return;
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{level}] [pid {Environment.ProcessId}] {message.Replace("\r", "")}{Environment.NewLine}";
        lock (Gate)
        {
            try
            {
                Rotate(file);
                using var fs = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                var bytes = Encoding.UTF8.GetBytes(line);
                fs.Write(bytes);
            }
            catch (IOException) { /* log nunca derruba o app */ }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void Rotate(string file)
    {
        var info = new FileInfo(file);
        if (!info.Exists || info.Length < MaxBytes) return;
        for (int i = KeepFiles - 1; i >= 1; i--)
        {
            var src = i == 1 ? file : $"{file}.{i - 1}";
            var dst = $"{file}.{i}";
            if (File.Exists(src)) File.Move(src, dst, overwrite: true);
        }
    }
}

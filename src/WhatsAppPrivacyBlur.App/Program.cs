using WhatsAppPrivacyBlur.App.Tray;
using WhatsAppPrivacyBlur.Core;

namespace WhatsAppPrivacyBlur.App;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        Log.Init(AppPaths.LogDir);

        // Modo elevado: executa uma única operação de Registro e sai (sem interface).
        if (args.Length > 0 && args[0].StartsWith("--elevated-", StringComparison.Ordinal))
            return ElevatedOperations.Run(args);

        using var mutex = new Mutex(initiallyOwned: true, @"Local\WhatsAppPrivacyBlur.Tray", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("O WhatsApp Privacy Blur já está em execução (veja o ícone na bandeja).",
                "WhatsApp Privacy Blur", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Log.Error("Exceção não tratada na interface", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Error("Exceção não tratada", e.ExceptionObject as Exception);

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApplicationContext());
        return 0;
    }
}

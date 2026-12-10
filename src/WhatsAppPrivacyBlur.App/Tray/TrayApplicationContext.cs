using System.Diagnostics;
using WhatsAppPrivacyBlur.App.Settings;
using WhatsAppPrivacyBlur.App.UI;
using WhatsAppPrivacyBlur.Core;

namespace WhatsAppPrivacyBlur.App.Tray;

/// <summary>Ícone na bandeja, menu de controles e orquestração das ações do usuário.</summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private const string AppName = "WhatsApp Privacy Blur";

    private readonly SynchronizationContext _ui;
    private readonly SettingsStore _store = new(AppPaths.SettingsFile);
    private readonly WindowsRegistryAccess _registry = new();
    private readonly TrayIcons _icons = new();
    private readonly NotifyIcon _tray;
    private readonly HotkeyWindow _hotkey = new();
    private readonly ConnectionManager _manager;
    private AppSettings _settings;
    private bool _exiting;
    private bool _notConfiguredHintShown;

    private readonly ToolStripMenuItem _status = new() { Enabled = false };
    private readonly ToolStripMenuItem _protection = new("Proteção ativada") { CheckOnClick = true };
    private readonly ToolStripMenuItem _messages = new("Desfocar mensagens") { CheckOnClick = true };
    private readonly ToolStripMenuItem _previews = new("Desfocar prévias da lista") { CheckOnClick = true };
    private readonly ToolStripMenuItem _names = new("Desfocar nomes") { CheckOnClick = true };
    private readonly ToolStripMenuItem _images = new("Desfocar imagens") { CheckOnClick = true };
    private readonly ToolStripMenuItem _avatars = new("Desfocar fotos de perfil") { CheckOnClick = true };
    private readonly ToolStripMenuItem _lockAll = new("Bloqueio total (ignorar mouse)") { CheckOnClick = true };
    private readonly ToolStripMenuItem _configure = new("Configurar depuração do WhatsApp…");
    private readonly ToolStripMenuItem _reconnect = new("Reconectar / reinjetar CSS");
    private readonly ToolStripMenuItem _openSettings = new("Abrir configurações…");
    private readonly ToolStripMenuItem _openLog = new("Abrir log técnico");
    private readonly ToolStripMenuItem _restore = new("Desabilitar depuração e restaurar Registro…");
    private readonly ToolStripMenuItem _exit = new("Sair");

    public TrayApplicationContext()
    {
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _settings = _store.Load();
        Log.Info($"{AppName} {Application.ProductVersion} iniciado.");

        var menu = new ContextMenuStrip();
        menu.Items.AddRange(
        [
            _status, new ToolStripSeparator(),
            _protection, _messages, _previews, _names, _images, _avatars, _lockAll, new ToolStripSeparator(),
            _configure, _reconnect, _openSettings, _openLog, _restore, new ToolStripSeparator(),
            _exit,
        ]);

        _protection.Click += (_, _) => Update(s => s with { ProtectionEnabled = _protection.Checked });
        _messages.Click += (_, _) => Update(s => s with { BlurMessages = _messages.Checked });
        _previews.Click += (_, _) => Update(s => s with { BlurChatPreviews = _previews.Checked });
        _names.Click += (_, _) => Update(s => s with { BlurContactNames = _names.Checked });
        _images.Click += (_, _) => Update(s => s with { BlurImages = _images.Checked });
        _avatars.Click += (_, _) => Update(s => s with { BlurAvatars = _avatars.Checked });
        _lockAll.Click += (_, _) => Update(s => s with { LockAll = _lockAll.Checked });
        _configure.Click += async (_, _) => await ConfigureDebugAsync();
        _reconnect.Click += (_, _) => _manager!.RequestReconnect();
        _openSettings.Click += (_, _) => OpenSettings();
        _openLog.Click += (_, _) => OpenLog();
        _restore.Click += async (_, _) => await RestoreRegistryAsync();
        _exit.Click += async (_, _) => await ExitAsync();

        _tray = new NotifyIcon { ContextMenuStrip = menu, Icon = _icons.Pending, Text = AppName, Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowMenu(); };

        _hotkey.Pressed += () => Update(s => s with { LockAll = !s.LockAll }, announce: true);
        ApplyHotkey();
        StartupRegistration.Apply(_settings.StartWithWindows);

        _manager = new ConnectionManager(SelectorMap.LoadDefault(), _settings, _registry);
        _manager.StatusChanged += s => _ui.Post(_ => OnStatus(s), null);
        RefreshChecks();
        OnStatus(_manager.Status);
        _manager.Start();
    }

    private void ShowMenu() =>
        typeof(NotifyIcon).GetMethod("ShowContextMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?.Invoke(_tray, null);

    private void Update(Func<AppSettings, AppSettings> change, bool announce = false)
    {
        _settings = change(_settings).Normalize();
        try { _store.Save(_settings); }
        catch (Exception ex) { Log.Error("Falha ao salvar configurações", ex); }
        _manager.UpdateSettings(_settings);
        RefreshChecks();
        if (announce)
            _tray.ShowBalloonTip(1500, AppName, _settings.LockAll ? "Bloqueio total ativado." : "Bloqueio total desativado.", ToolTipIcon.Info);
    }

    private void RefreshChecks()
    {
        _protection.Checked = _settings.ProtectionEnabled;
        _messages.Checked = _settings.BlurMessages;
        _previews.Checked = _settings.BlurChatPreviews;
        _names.Checked = _settings.BlurContactNames;
        _images.Checked = _settings.BlurImages;
        _avatars.Checked = _settings.BlurAvatars;
        _lockAll.Checked = _settings.LockAll;
        _lockAll.ShortcutKeyDisplayString = _settings.HotkeyEnabled ? "Ctrl+Alt+B" : null;
        foreach (var item in new[] { _messages, _previews, _names, _images, _avatars, _lockAll })
            item.Enabled = _settings.ProtectionEnabled;
    }

    private void ApplyHotkey()
    {
        if (!_settings.HotkeyEnabled) { _hotkey.Unregister(); return; }
        if (!_hotkey.Register())
        {
            Log.Warn("Atalho Ctrl+Alt+B já está em uso por outro programa; não registrado.");
            _tray.ShowBalloonTip(3000, AppName, "O atalho Ctrl+Alt+B já está em uso por outro programa. Desative-o nas configurações.", ToolTipIcon.Warning);
        }
    }

    private void OnStatus(ConnectionStatus s)
    {
        if (_exiting) return;
        _status.Text = $"{AppName} — {s.Message}";
        _tray.Icon = _icons.For(s.State);
        var tip = $"{AppName}\n{s.Message}";
        _tray.Text = tip.Length > 127 ? tip[..127] : tip;

        var needsSetup = s.State is ConnectionState.DebugNotConfigured;
        _configure.Visible = needsSetup || s.State is ConnectionState.AwaitingRestart;
        _configure.Text = needsSetup ? "Configurar depuração do WhatsApp…" : "Reiniciar o WhatsApp para ativar a proteção…";

        if (needsSetup && !_notConfiguredHintShown)
        {
            _notConfiguredHintShown = true;
            _tray.ShowBalloonTip(5000, AppName, "A depuração local do WhatsApp não está configurada. Clique no ícone e escolha \"Configurar depuração\".", ToolTipIcon.Info);
        }
    }

    private async Task ConfigureDebugAsync()
    {
        var det = ProcessMonitor.Detect();
        if (!det.Found || det.Package is null)
        {
            MessageBox.Show("Abra o WhatsApp Desktop (Microsoft Store) para que o executável seja identificado.", AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var port = _settings.CdpPort;
        if (!_manager.IsDebugConfigured(det, port))
        {
            var exes = string.Join(", ", det.HostExecutableNames);
            var text =
                $"Aplicativo detectado: {det.Package.Name} {det.Package.Version}\nExecutável hospedeiro do WebView2: {exes}\n\n" +
                $"Será gravado em HKCU\\{WebView2DebugBridge.PolicyKeyPath}:\n" +
                string.Join("\n", det.HostExecutableNames.Select(e => $"    {e} = {WebView2DebugBridge.BuildArguments(port)}")) +
                "\n\nO valor anterior (se existir) é salvo e pode ser restaurado pelo menu.\n\n" +
                "AVISO DE SEGURANÇA: enquanto a porta de depuração estiver ativa, qualquer programa executado na sua conta do " +
                "Windows poderá controlar o WhatsApp por ela. O acesso pela rede é bloqueado (somente 127.0.0.1), mas programas " +
                "locais não são autenticados.\n\nO Windows exigirá permissão de administrador para gravar a política. Continuar?";
            if (MessageBox.Show(text, AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            var code = await Task.Run(() => ElevatedOperations.RequestEnable(port));
            if (code != ElevatedOperations.Ok)
            {
                MessageBox.Show(code switch
                {
                    ElevatedOperations.Cancelled => "Permissão de administrador recusada. Nada foi alterado.",
                    ElevatedOperations.ExternallyModified => "Já existe uma configuração de depuração criada por outro programa; ela não foi alterada. Veja o log técnico.",
                    _ => "Não foi possível gravar a configuração. Veja o log técnico.",
                }, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }

        if (MessageBox.Show("Para ativar a depuração local é preciso reiniciar o WhatsApp.\n\n" +
                            "Chamadas ou gravações de áudio em andamento serão interrompidas. Reiniciar o WhatsApp agora?",
                AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
        {
            await RestartWhatsAppAsync();
        }
        _manager.RequestReconnect();
    }

    private async Task RestoreRegistryAsync()
    {
        if (MessageBox.Show(
                "Isto remove somente as entradas de Registro criadas por este utilitário e restaura os valores anteriores.\n\n" +
                "A porta de depuração que já está aberta só será fechada quando o WhatsApp for reiniciado. " +
                "O Windows exigirá permissão de administrador. Continuar?",
                AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;

        var code = await Task.Run(ElevatedOperations.RequestRestore);
        if (code is not (ElevatedOperations.Ok or ElevatedOperations.ExternallyModified))
        {
            MessageBox.Show(code == ElevatedOperations.Cancelled ? "Permissão recusada. Nada foi alterado." : "Falha ao restaurar. Veja o log técnico.",
                AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        var extra = code == ElevatedOperations.ExternallyModified
            ? "\n\nAtenção: um valor foi alterado por outro programa depois da nossa gravação e foi mantido como está."
            : "";

        if (MessageBox.Show($"Registro restaurado.{extra}\n\nReiniciar o WhatsApp agora para fechar a porta de depuração? " +
                            "Chamadas em andamento serão interrompidas.",
                AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            MessageBox.Show("A porta de depuração continua aberta até o WhatsApp ser reiniciado.", AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        await RestartWhatsAppAsync();
        var closed = await WaitForPortClosedAsync(_settings.CdpPort, TimeSpan.FromSeconds(30));
        MessageBox.Show(closed
                ? "WhatsApp reiniciado e porta de depuração fechada (verificado)."
                : "WhatsApp reiniciado, mas a porta ainda aparece aberta. Verifique se outra configuração de depuração existe.",
            AppName, MessageBoxButtons.OK, closed ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private static async Task<bool> WaitForPortClosedAsync(int port, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        await Task.Delay(3000);
        while (DateTime.UtcNow < deadline)
        {
            // Fechada = WhatsApp em execução de novo e nenhum listener na porta.
            if (ProcessMonitor.Detect().WebView2Processes.Count > 0 && PortProbe.GetListeners(port).Count == 0) return true;
            await Task.Delay(1000);
        }
        return false;
    }

    private async Task RestartWhatsAppAsync()
    {
        try
        {
            await WhatsAppLauncher.RestartAsync(ProcessMonitor.Detect());
        }
        catch (Exception ex)
        {
            Log.Error("Falha ao reiniciar o WhatsApp", ex);
            MessageBox.Show("Não foi possível reiniciar o WhatsApp automaticamente. Feche e abra o WhatsApp manualmente.", AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void OpenSettings()
    {
        using var form = new SettingsForm(_settings);
        if (form.ShowDialog() != DialogResult.OK) return;
        var before = _settings;
        Update(_ => form.Result);
        if (before.StartWithWindows != _settings.StartWithWindows) StartupRegistration.Apply(_settings.StartWithWindows);
        if (before.HotkeyEnabled != _settings.HotkeyEnabled) ApplyHotkey();
        if (before.CdpPort != _settings.CdpPort)
            MessageBox.Show("Porta alterada. Use \"Configurar depuração\" no menu para gravar a nova porta e reiniciar o WhatsApp. " +
                            "A configuração antiga pode ser removida com \"Desabilitar depuração e restaurar Registro\".",
                AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static void OpenLog()
    {
        if (Log.FilePath is { } path && File.Exists(path))
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true })?.Dispose();
        else
            MessageBox.Show("Ainda não há log.", AppName);
    }

    private async Task ExitAsync()
    {
        if (_exiting) return;
        _exiting = true;
        _tray.Text = $"{AppName} — encerrando…";
        var wasConnected = _manager.Status.IsConnected;
        var removed = await _manager.StopAsync(removeCss: true);
        if (wasConnected && !removed)
            MessageBox.Show("Não foi possível remover o desfoque da página agora. Ele será removido quando o WhatsApp for reiniciado.",
                AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
        Log.Info("Encerrado pelo usuário.");
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tray.Visible = false;
            _tray.Dispose();
            _hotkey.Dispose();
            _icons.Dispose();
        }
        base.Dispose(disposing);
    }
}

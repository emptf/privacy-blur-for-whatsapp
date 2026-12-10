using WhatsAppPrivacyBlur.Core;

namespace WhatsAppPrivacyBlur.App.UI;

/// <summary>Configurações que não cabem no menu: intensidade, porta, inicialização e atalho.</summary>
internal sealed class SettingsForm : Form
{
    private readonly NumericUpDown _blur = new() { Minimum = 1, Maximum = 30, Width = 80 };
    private readonly NumericUpDown _port = new() { Minimum = 1024, Maximum = 65535, Width = 80 };
    private readonly CheckBox _startup = new() { Text = "Iniciar com o Windows", AutoSize = true };
    private readonly CheckBox _hotkey = new() { Text = "Atalho global Ctrl+Alt+B (alternar bloqueio total)", AutoSize = true };

    public AppSettings Result { get; private set; }

    public SettingsForm(AppSettings current)
    {
        Result = current;
        Text = "WhatsApp Privacy Blur — Configurações";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12);

        _blur.Value = current.BlurPx;
        _port.Value = current.CdpPort;
        _startup.Checked = current.StartWithWindows;
        _hotkey.Checked = current.HotkeyEnabled;

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        grid.Controls.Add(new Label { Text = "Intensidade do desfoque (px):", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        grid.Controls.Add(_blur, 1, 0);
        grid.Controls.Add(new Label { Text = "Porta de depuração local (127.0.0.1):", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        grid.Controls.Add(_port, 1, 1);
        grid.Controls.Add(_startup, 0, 2);
        grid.SetColumnSpan(_startup, 2);
        grid.Controls.Add(_hotkey, 0, 3);
        grid.SetColumnSpan(_hotkey, 2);

        var note = new Label
        {
            AutoSize = true,
            MaximumSize = new Size(420, 0),
            ForeColor = SystemColors.GrayText,
            Text = "Mudar a porta exige configurar a depuração novamente pelo menu da bandeja e reiniciar o WhatsApp.\n\n" +
                   "Segurança: enquanto a porta de depuração estiver ativa, qualquer programa executado na sua conta do " +
                   "Windows pode controlar o WhatsApp por ela. O acesso pela rede é bloqueado (somente 127.0.0.1).",
        };
        grid.Controls.Add(note, 0, 4);
        grid.SetColumnSpan(note, 2);

        var ok = new Button { Text = "Salvar", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, AutoSize = true };
        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill };
        buttons.Controls.AddRange([cancel, ok]);
        grid.Controls.Add(buttons, 0, 5);
        grid.SetColumnSpan(buttons, 2);

        Controls.Add(grid);
        AcceptButton = ok;
        CancelButton = cancel;

        ok.Click += (_, _) => Result = current with
        {
            BlurPx = (int)_blur.Value,
            CdpPort = (int)_port.Value,
            StartWithWindows = _startup.Checked,
            HotkeyEnabled = _hotkey.Checked,
        };
    }
}

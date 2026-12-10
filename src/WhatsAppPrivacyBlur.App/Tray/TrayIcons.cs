using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using WhatsAppPrivacyBlur.Core;

namespace WhatsAppPrivacyBlur.App.Tray;

/// <summary>Ícones desenhados em tempo de execução (sem arquivos de asset): cor indica o estado.</summary>
internal sealed class TrayIcons : IDisposable
{
    public Icon Protected { get; } = Make(Color.FromArgb(0x1F, 0xA8, 0x55));
    public Icon Pending { get; } = Make(Color.FromArgb(0xE0, 0xA0, 0x10));
    public Icon Off { get; } = Make(Color.FromArgb(0x80, 0x80, 0x80));
    public Icon Problem { get; } = Make(Color.FromArgb(0xD0, 0x3A, 0x2F));

    public Icon For(ConnectionState s) => s switch
    {
        ConnectionState.Protected => Protected,
        ConnectionState.ProtectionOff or ConnectionState.WhatsAppNotFound => Off,
        ConnectionState.Starting or ConnectionState.Connecting or ConnectionState.Reconnecting
            or ConnectionState.WaitingForWebView2 or ConnectionState.AwaitingRestart => Pending,
        _ => Problem,
    };

    private static Icon Make(Color color)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var fill = new SolidBrush(color);
            g.FillEllipse(fill, 1, 1, 30, 30);
            // "olho" estilizado com um traço
            using var white = new SolidBrush(Color.White);
            g.FillEllipse(white, 6, 10, 20, 12);
            g.FillEllipse(fill, 12, 12, 8, 8);
            using var pen = new Pen(Color.White, 3);
            g.DrawLine(pen, 7, 25, 25, 7);
        }
        var h = bmp.GetHicon();
        try { return (Icon)Icon.FromHandle(h).Clone(); }
        finally { DestroyIcon(h); }
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public void Dispose()
    {
        Protected.Dispose(); Pending.Dispose(); Off.Dispose(); Problem.Dispose();
    }
}

using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using EDBrowser.Services;

namespace EDBrowser.UI;

/// <summary>
/// Offline "Telefona Gönder" QR Code modal popup — generates scannable QR locally with zero network calls.
/// </summary>
public sealed class QrCodePopup : Form
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly ThemePalette _p;
    private readonly Bitmap _qrBitmap;

    public QrCodePopup(string title, string url, ThemePalette palette)
    {
        _p = palette;
        _qrBitmap = QrCodeGenerator.RenderBitmap(url, pixelsPerModule: 6, quietZoneModules: 3);

        Text = "Telefona Gönder — QR Kod";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = _p.SurfaceBg;
        ForeColor = _p.TextPrimary;
        ClientSize = new Size(340, 420);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };

        var header = new Label
        {
            Text = "Telefon kamerasıyla okutarak bu sayfayı aç:",
            Location = new Point(16, 14),
            Size = new Size(308, 22),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = _p.TextPrimary,
            TextAlign = ContentAlignment.MiddleCenter,
            UseMnemonic = false
        };

        var qrBox = new PictureBox
        {
            Location = new Point(50, 44),
            Size = new Size(240, 240),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = Color.White,
            Image = _qrBitmap
        };

        var urlBox = new TextBox
        {
            Location = new Point(16, 298),
            Size = new Size(308, 26),
            ReadOnly = true,
            Text = url,
            BackColor = _p.ElevatedBg,
            ForeColor = _p.TextSecondary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 8.5f)
        };

        var copyBtn = new ModernButton
        {
            Text = "Linki Kopyala",
            Location = new Point(16, 336),
            Size = new Size(148, 34),
            Primary = true
        };
        copyBtn.ApplyTheme(_p);
        copyBtn.Click += (_, _) =>
        {
            try { Clipboard.SetText(url); } catch { }
            copyBtn.Text = "Kopyalandı ✓";
        };

        var saveBtn = new ModernButton
        {
            Text = "QR Kaydet (.png)",
            Location = new Point(176, 336),
            Size = new Size(148, 34)
        };
        saveBtn.ApplyTheme(_p);
        saveBtn.Click += (_, _) =>
        {
            using var sfd = new SaveFileDialog
            {
                Title = "QR Kodunu Kaydet",
                Filter = "PNG Resmi (*.png)|*.png",
                FileName = "edbrowser-qr.png"
            };
            if (sfd.ShowDialog(this) == DialogResult.OK)
            {
                _qrBitmap.Save(sfd.FileName, ImageFormat.Png);
                saveBtn.Text = "Kaydedildi ✓";
            }
        };

        var note = new Label
        {
            Text = "%100 çevrimdışı üretildi — adresiniz dış sunucuya gönderilmez.",
            Location = new Point(12, 382),
            Size = new Size(316, 24),
            Font = new Font("Segoe UI", 7.75f),
            ForeColor = _p.TextMuted,
            TextAlign = ContentAlignment.MiddleCenter,
            UseMnemonic = false
        };

        Controls.AddRange(new Control[] { header, qrBox, urlBox, copyBtn, saveBtn, note });
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int dark = _p.BaseBg.GetBrightness() < 0.5f ? 1 : 0;
            _ = DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
        }
        catch { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _qrBitmap.Dispose();
        base.Dispose(disposing);
    }
}

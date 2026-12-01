using System.Runtime.InteropServices;
using EDBrowser.Services;

namespace EDBrowser.UI;

/// <summary>
/// Extension-free Video Speed (0.5x–3.0x) & Audio Volume Booster (100%–300%) control dialog.
/// </summary>
public sealed class MediaBoostPopup : Form
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly ThemePalette _p;
    private readonly Action<double, int> _onApply;
    private double _speed;
    private int _volumePct;
    private readonly Label _statusLbl;
    private readonly List<(double Val, IconButton Btn)> _speedBtns = new();
    private readonly List<(int Val, IconButton Btn)> _volBtns = new();

    public MediaBoostPopup(double currentSpeed, int currentVolumePct, ThemePalette palette, Action<double, int> onApply)
    {
        _p = palette;
        _onApply = onApply;
        _speed = Math.Clamp(currentSpeed, 0.5, 3.0);
        _volumePct = Math.Clamp(currentVolumePct, 100, 300);

        Text = "Video Hız & Ses Yükseltici";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = _p.SurfaceBg;
        ForeColor = _p.TextPrimary;
        ClientSize = new Size(376, 238);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };

        var speedTitle = new Label
        {
            Text = "Oynatma Hızı (Video / Ses)",
            Location = new Point(16, 14),
            Size = new Size(344, 20),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = _p.Accent,
            UseMnemonic = false
        };
        Controls.Add(speedTitle);

        double[] speeds = { 0.5, 1.0, 1.25, 1.5, 2.0, 2.5, 3.0 };
        int sx = 16;
        foreach (var sp in speeds)
        {
            var captured = sp;
            var btn = MakePill($"{sp:0.##}x", new Point(sx, 40), 46, 30, () =>
            {
                _speed = captured;
                ApplyAndRefresh();
            });
            _speedBtns.Add((sp, btn));
            Controls.Add(btn);
            sx += 50;
        }

        var volTitle = new Label
        {
            Text = "Ses Yükseltici (Volume Booster — %300'e kadar)",
            Location = new Point(16, 86),
            Size = new Size(344, 20),
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = _p.Accent,
            UseMnemonic = false
        };
        Controls.Add(volTitle);

        int[] vols = { 100, 150, 200, 250, 300 };
        int vx = 16;
        foreach (var v in vols)
        {
            var captured = v;
            var btn = MakePill($"%{v}", new Point(vx, 112), 64, 32, () =>
            {
                _volumePct = captured;
                ApplyAndRefresh();
            });
            _volBtns.Add((v, btn));
            Controls.Add(btn);
            vx += 70;
        }

        _statusLbl = new Label
        {
            Location = new Point(16, 158),
            Size = new Size(344, 22),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = _p.Green,
            UseMnemonic = false
        };
        Controls.Add(_statusLbl);

        var resetBtn = new ModernButton
        {
            Text = "Varsayılana Sıfırla (1x / %100)",
            Location = new Point(16, 190),
            Size = new Size(216, 32)
        };
        resetBtn.ApplyTheme(_p);
        resetBtn.Click += (_, _) =>
        {
            _speed = 1.0;
            _volumePct = 100;
            ApplyAndRefresh();
        };

        var closeBtn = new ModernButton
        {
            Text = "Tamam",
            Location = new Point(244, 190),
            Size = new Size(116, 32),
            Primary = true
        };
        closeBtn.ApplyTheme(_p);
        closeBtn.Click += (_, _) => Close();

        Controls.AddRange(new Control[] { resetBtn, closeBtn });
        RefreshSelection();
    }

    private IconButton MakePill(string text, Point loc, int w, int h, Action onClick)
    {
        var b = new IconButton
        {
            IconType = VectorIcon.None,
            LabelText = text,
            Location = loc,
            Size = new Size(w, h),
            CornerRadius = 7,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            NormalBg = _p.ElevatedBg,
            HoverBg = _p.HoverBg,
            IconColor = _p.TextPrimary,
            BorderColor = _p.Border
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    private void ApplyAndRefresh()
    {
        RefreshSelection();
        _onApply(_speed, _volumePct);
    }

    private void RefreshSelection()
    {
        foreach (var (v, btn) in _speedBtns)
        {
            bool sel = Math.Abs(v - _speed) < 0.01;
            btn.NormalBg = sel ? Color.FromArgb(45, _p.Accent) : _p.ElevatedBg;
            btn.BorderColor = sel ? _p.Accent : _p.Border;
            btn.IconColor = sel ? _p.Accent : _p.TextPrimary;
            btn.Invalidate();
        }
        foreach (var (v, btn) in _volBtns)
        {
            bool sel = v == _volumePct;
            btn.NormalBg = sel ? Color.FromArgb(45, _p.Green) : _p.ElevatedBg;
            btn.BorderColor = sel ? _p.Green : _p.Border;
            btn.IconColor = sel ? _p.Green : _p.TextPrimary;
            btn.Invalidate();
        }
        _statusLbl.Text = $"Aktif Sekme Ayarı: Hız {_speed:0.##}x  •  Ses %{_volumePct}";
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
}

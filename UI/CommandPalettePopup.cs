using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using EDBrowser.Services;

namespace EDBrowser.UI;

public sealed record CommandPaletteEntry(
    string Category,
    string Title,
    string Subtitle,
    string Shortcut,
    Action Execute);

/// <summary>
/// Arc/Vivaldi/VS Code-style Command Palette (Ctrl+K):
/// Instant fuzzy search across open tabs, bookmarks, history, and all browser commands.
/// </summary>
public sealed class CommandPalettePopup : Form
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private const int CS_DROPSHADOW = 0x00020000;

    private readonly Form? _ownerForm;
    private readonly ThemePalette _p;
    private readonly List<CommandPaletteEntry> _allEntries;
    private List<CommandPaletteEntry> _filtered = new();
    private readonly TextBox _searchBox;
    private readonly Panel _listPanel;
    private int _selectedIndex;
    private bool _closing;

    public int VisibleResultCount => _filtered.Count;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= CS_DROPSHADOW;
            return cp;
        }
    }

    public CommandPalettePopup(Form? ownerForm, ThemePalette palette, List<CommandPaletteEntry> entries, bool enableAutoDismiss = true)
    {
        _ownerForm = ownerForm;
        _p = palette;
        _allEntries = entries;

        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = _p.SurfaceBg;
        ForeColor = _p.TextPrimary;
        KeyPreview = true;

        float sc = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        int S(int px) => (int)Math.Round(px * sc);

        int w = S(560);
        int h = S(420);
        Size = new Size(w, h);

        if (ownerForm is { IsDisposed: false, Visible: true })
        {
            Location = new Point(
                ownerForm.Left + Math.Max(16, (ownerForm.Width - w) / 2),
                ownerForm.Top + S(74));
        }
        else
        {
            var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 720);
            Location = new Point(wa.Left + (wa.Width - w) / 2, wa.Top + S(90));
        }

        var searchWrap = new Panel
        {
            Dock = DockStyle.Top,
            Height = S(48),
            BackColor = _p.ElevatedBg,
            Padding = new Padding(S(14), S(12), S(14), S(10))
        };
        searchWrap.Paint += (_, e) =>
        {
            using var pen = new Pen(_p.Border, 1f);
            e.Graphics.DrawLine(pen, 0, searchWrap.Height - 1, searchWrap.Width, searchWrap.Height - 1);
        };

        _searchBox = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = _p.ElevatedBg,
            ForeColor = _p.TextPrimary,
            Font = new Font("Segoe UI", 10.5f),
            PlaceholderText = "Komut, açık sekme, yer imi veya geçmiş ara… (↑↓ seç, Enter çalıştır, Esc kapat)"
        };
        _searchBox.TextChanged += (_, _) => ApplyFilter(_searchBox.Text);
        _searchBox.KeyDown += OnSearchKeyDown;
        searchWrap.Controls.Add(_searchBox);

        _listPanel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _p.SurfaceBg,
            Padding = new Padding(S(6))
        };
        _listPanel.Paint += PaintList;
        _listPanel.MouseMove += OnListMouseMove;
        _listPanel.MouseUp += OnListMouseUp;

        Controls.Add(_listPanel);
        Controls.Add(searchWrap);

        Paint += (_, e) =>
        {
            using var pen = new Pen(_p.Accent, 1.3f);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        };

        ApplyFilter("");

        if (enableAutoDismiss)
            Deactivate += (_, _) => SafeClose();

        Shown += (_, _) => _searchBox.Focus();
    }

    public void ApplyFilter(string query)
    {
        var q = (query ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(q))
        {
            _filtered = _allEntries.Take(10).ToList();
        }
        else
        {
            _filtered = _allEntries
                .Select(e =>
                {
                    int score = 0;
                    if (e.Title.StartsWith(q, StringComparison.OrdinalIgnoreCase)) score += 100;
                    else if (e.Title.Contains(q, StringComparison.OrdinalIgnoreCase)) score += 60;
                    if (e.Category.Contains(q, StringComparison.OrdinalIgnoreCase)) score += 30;
                    if (e.Subtitle.Contains(q, StringComparison.OrdinalIgnoreCase)) score += 20;
                    return (Entry: e, Score: score);
                })
                .Where(x => x.Score > 0)
                .OrderByDescending(x => x.Score)
                .Take(10)
                .Select(x => x.Entry)
                .ToList();
        }
        _selectedIndex = 0;
        _listPanel.Invalidate();
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Down)
        {
            e.SuppressKeyPress = true;
            if (_filtered.Count > 0)
            {
                _selectedIndex = (_selectedIndex + 1) % _filtered.Count;
                _listPanel.Invalidate();
            }
        }
        else if (e.KeyCode == Keys.Up)
        {
            e.SuppressKeyPress = true;
            if (_filtered.Count > 0)
            {
                _selectedIndex = (_selectedIndex - 1 + _filtered.Count) % _filtered.Count;
                _listPanel.Invalidate();
            }
        }
        else if (e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            ExecuteSelected();
        }
        else if (e.KeyCode == Keys.Escape)
        {
            e.SuppressKeyPress = true;
            SafeClose();
        }
    }

    private int RowHeightPx => (int)Math.Round(34 * (DeviceDpi > 0 ? DeviceDpi / 96f : 1f));

    private void OnListMouseMove(object? sender, MouseEventArgs e)
    {
        int idx = (e.Y - 6) / RowHeightPx;
        if (idx >= 0 && idx < _filtered.Count && idx != _selectedIndex)
        {
            _selectedIndex = idx;
            _listPanel.Invalidate();
        }
    }

    private void OnListMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        int idx = (e.Y - 6) / RowHeightPx;
        if (idx >= 0 && idx < _filtered.Count)
        {
            _selectedIndex = idx;
            ExecuteSelected();
        }
    }

    private void PaintList(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (_filtered.Count == 0)
        {
            TextRenderer.DrawText(g, "Eşleşen komut, sekme veya yer imi bulunamadı.",
                new Font("Segoe UI", 9f), _listPanel.ClientRectangle, _p.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            return;
        }

        int rh = RowHeightPx;
        int pad = 6;
        using var titleFont = new Font("Segoe UI", 9f, FontStyle.Bold);
        using var subFont = new Font("Segoe UI", 8f);
        using var catFont = new Font("Segoe UI", 7.25f, FontStyle.Bold);

        for (int i = 0; i < _filtered.Count; i++)
        {
            var item = _filtered[i];
            var rect = new Rectangle(pad, pad + i * rh, _listPanel.Width - pad * 2, rh - 2);
            bool sel = i == _selectedIndex;

            if (sel)
            {
                using var gp = GraphicsExt.CreateRoundedRect(rect, 7);
                using var br = new SolidBrush(_p.HoverBg);
                g.FillPath(br, gp);
                using var pen = new Pen(Color.FromArgb(120, _p.Accent), 1f);
                g.DrawPath(pen, gp);
            }

            // Category pill
            int catW = 72;
            var catRect = new Rectangle(rect.X + 8, rect.Y + (rect.Height - 18) / 2, catW, 18);
            using (var cgp = GraphicsExt.CreateRoundedRect(catRect, 5))
            using (var cbr = new SolidBrush(sel ? Color.FromArgb(45, _p.Accent) : _p.ElevatedBg))
                g.FillPath(cbr, cgp);
            TextRenderer.DrawText(g, item.Category, catFont, catRect, sel ? _p.Accent : _p.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            int scW = string.IsNullOrEmpty(item.Shortcut) ? 0 : 88;
            if (scW > 0)
            {
                var scRect = new Rectangle(rect.Right - scW - 8, rect.Y, scW, rect.Height);
                TextRenderer.DrawText(g, item.Shortcut, subFont, scRect, _p.TextMuted,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }

            int textX = catRect.Right + 10;
            int textW = Math.Max(80, rect.Right - textX - scW - 12);
            if (string.IsNullOrEmpty(item.Subtitle))
            {
                TextRenderer.DrawText(g, item.Title, titleFont, new Rectangle(textX, rect.Y, textW, rect.Height),
                    _p.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
            else
            {
                TextRenderer.DrawText(g, item.Title, titleFont, new Rectangle(textX, rect.Y + 2, textW, rect.Height / 2),
                    _p.TextPrimary, TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                TextRenderer.DrawText(g, item.Subtitle, subFont, new Rectangle(textX, rect.Y + rect.Height / 2, textW, rect.Height / 2 - 2),
                    _p.TextMuted, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }

    private void ExecuteSelected()
    {
        if (_selectedIndex < 0 || _selectedIndex >= _filtered.Count) return;
        var act = _filtered[_selectedIndex].Execute;
        SafeClose();
        if (_ownerForm is { IsDisposed: false, IsHandleCreated: true })
            _ownerForm.BeginInvoke(act);
        else
            act();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int pref = 2;
            _ = DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int));
        }
        catch { }
    }

    public void SafeClose()
    {
        if (_closing || IsDisposed) return;
        _closing = true;
        Close();
    }
}

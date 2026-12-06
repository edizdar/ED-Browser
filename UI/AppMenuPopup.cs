using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using EDBrowser.Services;

namespace EDBrowser.UI;

public sealed class AppMenuState
{
    public string Version { get; init; } = "5.4.0";
    public long TotalRamMb { get; init; }
    public bool IsDarkTheme { get; init; } = true;
    public bool AdBlockEnabled { get; init; } = true;
    public bool ShowBookmarkBar { get; init; } = true;
    public bool ShowLeftSidebar { get; init; }
    public bool UseVerticalTabs { get; init; }
    public bool IsSplitViewActive { get; init; }
    public bool IsActiveTabPinned { get; init; }
    public bool IsActiveTabMuted { get; init; }
    public bool CanReopenClosedTab { get; init; }
    public bool HasNavigatedTab { get; init; }
    public bool IsPageTranslated { get; init; }
    public bool IsCurrentSiteForceDark { get; init; }
    public bool IsMobileModeActive { get; init; }
    public int ZoomPercent { get; init; } = 100;
    public bool IsFullscreen { get; init; }

    public Action? NewTab { get; init; }
    public Action? NewWindow { get; init; }
    public Action? NewIncognito { get; init; }
    public Action? ReopenClosedTab { get; init; }

    public Action? TogglePinTab { get; init; }
    public Action? ToggleMuteTab { get; init; }
    public Action? DuplicateTab { get; init; }

    public Action? OpenBookmarks { get; init; }
    public Action? OpenBookmarkManager { get; init; }
    public Action? ShowBookmarkBarAction { get; init; }
    public Action? ToggleBookmarkBar { get; init; }
    public Action? ToggleLeftSidebar { get; init; }
    public Action? ToggleVerticalTabs { get; init; }
    public Action? ToggleSplitView { get; init; }
    public Action? ToggleReaderMode { get; init; }
    public Action? TranslatePage { get; init; }
    public Action? OpenTaskManager { get; init; }
    public Action? OpenProfiles { get; init; }
    public Action? OpenHistory { get; init; }
    public Action? OpenDownloads { get; init; }
    public Action? OpenExtensions { get; init; }
    public Action? OpenPasswords { get; init; }

    public Action? ZoomOut { get; init; }
    public Action? ZoomReset { get; init; }
    public Action? ZoomIn { get; init; }
    public Action? ToggleFullscreen { get; init; }

    public Action? FindInPage { get; init; }
    public Action? SavePageAs { get; init; }
    public Action? PrintPage { get; init; }
    public Action? PrintToPdf { get; init; }
    public Action? ExportMarkdown { get; init; }
    public Action? ShowQrCode { get; init; }
    public Action? OpenCastToTv { get; init; }
    public Action? OpenDirectPlayer { get; init; }
    public Action? OpenMediaBoost { get; init; }
    public Action? ToggleForceDarkSite { get; init; }
    public Action? ToggleMobileMode { get; init; }
    public Action? OpenCommandPalette { get; init; }
    public Action? OpenPageWatcher { get; init; }
    public Action? ViewPageSource { get; init; }
    public Action? TakeScreenshot { get; init; }

    public Action? ClearBrowsingData { get; init; }
    public Action? OpenVpnPopup { get; init; }
    public Action? OptimizeRam { get; init; }
    public Action? ImportData { get; init; }
    public Action? ToggleDevTools { get; init; }

    public Action? ToggleTheme { get; init; }
    public Action? ToggleAdBlock { get; init; }
    public Action? OpenSettings { get; init; }
    public Action? CheckUpdates { get; init; }
    public Action? ExitApp { get; init; }
}

internal sealed record AppSubMenuItem(
    VectorIcon Icon,
    string Text,
    string Shortcut,
    bool Enabled,
    Action? Action,
    bool IsSeparator = false,
    bool DangerTint = false)
{
    public static AppSubMenuItem Separator => new(VectorIcon.None, "", "", false, null, IsSeparator: true);
}

/// <summary>
/// Modern, sleek borderless Chrome/Arc-style application menu popup with categorized cascading submenus,
/// DWM rounded corners, vector icons, right-aligned shortcut badges, inline quick toggles, and triple auto-dismiss
/// (Deactivate + Escape + global mouse outside-click monitor so clicking inside WebView2 always closes it).
/// </summary>
public sealed class AppMenuPopup : Form
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private const int CS_DROPSHADOW = 0x00020000;
    private const int VK_LBUTTON = 0x01;
    private const int VK_RBUTTON = 0x02;

    private readonly Form? _ownerForm;
    private readonly ThemePalette _p;
    private readonly AppMenuState _state;
    private readonly System.Windows.Forms.Timer _outsideClickTimer;
    private readonly System.Windows.Forms.Timer _hoverOpenTimer;
    private readonly System.Windows.Forms.Timer _hoverCloseTimer;
    private readonly Panel _scrollHost;
    private readonly int _menuWidth;
    private readonly List<(Panel Row, string Title, IReadOnlyList<AppSubMenuItem> Items)> _categories = new();
    private AppSubMenuPopup? _activeSubMenu;
    private Panel? _activeCategoryRow;
    private (Panel Row, string Title, IReadOnlyList<AppSubMenuItem> Items)? _pendingCategory;
    private bool _closing;

    public int MenuItemCount { get; private set; }
    public int TopLevelRowCount { get; private set; }
    public int CategoryCount => _categories.Count;
    public int MaxItemRightEdge { get; private set; }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= CS_DROPSHADOW;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation => false;

    public AppMenuPopup(Form? ownerForm, AppMenuState state, ThemePalette palette, Point anchorBottomRightScreen, bool enableOutsideDismiss = true)
    {
        _ownerForm = ownerForm;
        _state = state;
        _p = palette;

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
        _menuWidth = (int)Math.Round(312 * sc);

        _scrollHost = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = _p.SurfaceBg,
            Padding = new Padding(6)
        };
        Controls.Add(_scrollHost);

        _hoverOpenTimer = new System.Windows.Forms.Timer { Interval = 95 };
        _hoverOpenTimer.Tick += (_, _) =>
        {
            _hoverOpenTimer.Stop();
            if (_pendingCategory is { } pending && !IsDisposed && Visible)
                OpenSubMenu(pending.Row, pending.Title, pending.Items);
        };

        _hoverCloseTimer = new System.Windows.Forms.Timer { Interval = 160 };
        _hoverCloseTimer.Tick += (_, _) =>
        {
            _hoverCloseTimer.Stop();
            if (_activeSubMenu is { IsDisposed: false, Visible: true })
            {
                var pt = Cursor.Position;
                if (!_activeSubMenu.Bounds.Contains(pt) &&
                    (_activeCategoryRow is null || !_activeCategoryRow.RectangleToScreen(_activeCategoryRow.ClientRectangle).Contains(pt)))
                {
                    CloseSubMenu();
                }
            }
        };

        int y = 6;
        y = BuildQuickHeader(y);
        y = AddSeparator(y);

        // 1. Core New Window / Tab actions
        y = AddActionRow(y, VectorIcon.Plus, "Yeni Sekme", "Ctrl+T", true, _state.NewTab);
        y = AddActionRow(y, VectorIcon.NewWindow, "Yeni Pencere", "Ctrl+N", true, _state.NewWindow);
        y = AddActionRow(y, VectorIcon.Incognito, "Yeni Gizli Pencere", "Ctrl+Shift+P", true, _state.NewIncognito);
        y = AddSeparator(y);

        // 2. Frequent Library & Extensions
        y = AddCategoryRow(y, VectorIcon.Bookmark, "Yer İmleri ve Listeler", new[]
        {
            new AppSubMenuItem(VectorIcon.Bookmark, "Yer İmleri Yöneticisi", "Ctrl+Shift+O", true, _state.OpenBookmarkManager ?? _state.OpenBookmarks),
            new AppSubMenuItem(VectorIcon.Sliders, _state.ShowBookmarkBar ? "Yer İmi Çubuğunu Gizle" : "Yer İmi Çubuğunu Göster", "Ctrl+Shift+B", true, _state.ToggleBookmarkBar),
            new AppSubMenuItem(VectorIcon.Sidebar, "Yer İmleri Yan Paneli", "", true, _state.OpenBookmarks),
            AppSubMenuItem.Separator,
            new AppSubMenuItem(VectorIcon.Import, "Yer İmleri & Şifre İçe Aktar", "", true, _state.ImportData)
        });
        y = AddActionRow(y, VectorIcon.History, "Geçmiş", "Ctrl+H", true, _state.OpenHistory);
        y = AddActionRow(y, VectorIcon.Download, "İndirilenler", "Ctrl+Shift+J", true, _state.OpenDownloads);
        y = AddActionRow(y, VectorIcon.Puzzle, "Eklentiler ve Mağaza", "Ctrl+Shift+E", true, _state.OpenExtensions);
        y = AddActionRow(y, VectorIcon.Cast, "TV'ye / Android'e Yayınla", "Ctrl+Shift+U", true, _state.OpenCastToTv);
        y = AddActionRow(y, VectorIcon.Globe, "Doğrudan Video Oynatıcı (M3U8 / MP4)", "", true, _state.OpenDirectPlayer);
        y = AddSeparator(y);

        // 3. Inline Zoom + Fullscreen
        y = BuildZoomRow(y);
        y = AddSeparator(y);

        // 4. Categorized Cascading Submenus
        y = AddCategoryRow(y, VectorIcon.VerticalTabs, "Sekme ve Görünüm", new[]
        {
            new AppSubMenuItem(VectorIcon.Undo, "Kapalı Sekmeyi Yeniden Aç", "Ctrl+Shift+T", _state.CanReopenClosedTab, _state.ReopenClosedTab),
            new AppSubMenuItem(VectorIcon.Pin, _state.IsActiveTabPinned ? "Sekme Sabitlemesini Kaldır" : "Sekmeyi Sabitle", "", true, _state.TogglePinTab),
            new AppSubMenuItem(_state.IsActiveTabMuted ? VectorIcon.VolumeOn : VectorIcon.VolumeOff,
                _state.IsActiveTabMuted ? "Sekme Sesini Aç" : "Sekme Sesini Kapat", "", _state.HasNavigatedTab, _state.ToggleMuteTab),
            new AppSubMenuItem(VectorIcon.NewWindow, "Sekmeyi Çoğalt", "", true, _state.DuplicateTab),
            AppSubMenuItem.Separator,
            new AppSubMenuItem(VectorIcon.Sidebar, _state.ShowLeftSidebar ? "Sol Kenar Çubuğunu Gizle" : "Sol Kenar Çubuğunu Göster", "Ctrl+Shift+L", true, _state.ToggleLeftSidebar),
            new AppSubMenuItem(VectorIcon.VerticalTabs, _state.UseVerticalTabs ? "Yatay Sekmelere Dön" : "Dikey Sekmeler", "Ctrl+Shift+V", true, _state.ToggleVerticalTabs),
            new AppSubMenuItem(VectorIcon.SplitView, _state.IsSplitViewActive ? "Bölünmüş Ekranı Kapat" : "Bölünmüş Ekran (Split View)", "Ctrl+Shift+X", true, _state.ToggleSplitView),
            new AppSubMenuItem(VectorIcon.Fullscreen, _state.IsFullscreen ? "Tam Ekrandan Çık" : "Tam Ekran", "F11", true, _state.ToggleFullscreen)
        });

        y = AddCategoryRow(y, VectorIcon.Book, "Sayfa ve Çeviri", new[]
        {
            new AppSubMenuItem(VectorIcon.Translate, _state.IsPageTranslated ? "Orijinal Dile Dön" : "Sayfayı Türkçeye Çevir", "", _state.HasNavigatedTab, _state.TranslatePage),
            new AppSubMenuItem(VectorIcon.Book, "Okuyucu Modu", "Ctrl+Alt+R", _state.HasNavigatedTab, _state.ToggleReaderMode),
            new AppSubMenuItem(VectorIcon.Moon, _state.IsCurrentSiteForceDark ? "Zorunlu Koyu Modu Kapat" : "Bu Sitede Zorunlu Koyu Mod", "", _state.HasNavigatedTab, _state.ToggleForceDarkSite),
            new AppSubMenuItem(VectorIcon.Globe, _state.IsMobileModeActive ? "Masaüstü Görünümüne Dön" : "Telefon Modu (Mobil Görünüm)", "Ctrl+Shift+M", _state.HasNavigatedTab, _state.ToggleMobileMode),
            new AppSubMenuItem(VectorIcon.VolumeOn, "Video Hız & Ses Yükseltici (%300)", "", _state.HasNavigatedTab, _state.OpenMediaBoost),
            new AppSubMenuItem(VectorIcon.Cast, "TV'ye / Android'e Yayınla", "Ctrl+Shift+U", true, _state.OpenCastToTv),
            new AppSubMenuItem(VectorIcon.Search, "Sayfada Ara", "Ctrl+F", true, _state.FindInPage),
            AppSubMenuItem.Separator,
            new AppSubMenuItem(VectorIcon.Save, "Makaleyi Markdown / Metin Kaydet", "", _state.HasNavigatedTab, _state.ExportMarkdown),
            new AppSubMenuItem(VectorIcon.Globe, "Telefona Gönder (QR Kod)", "", _state.HasNavigatedTab, _state.ShowQrCode),
            new AppSubMenuItem(VectorIcon.Save, "Sayfayı Farklı Kaydet", "Ctrl+S", _state.HasNavigatedTab, _state.SavePageAs),
            new AppSubMenuItem(VectorIcon.Printer, "Yazdır", "Ctrl+P", _state.HasNavigatedTab, _state.PrintPage),
            new AppSubMenuItem(VectorIcon.FilePdf, "PDF Olarak Kaydet", "", _state.HasNavigatedTab, _state.PrintToPdf),
            new AppSubMenuItem(VectorIcon.Camera, "Ekran Görüntüsü Al", "Ctrl+Shift+S", _state.HasNavigatedTab, _state.TakeScreenshot)
        });

        y = AddCategoryRow(y, VectorIcon.Shield, "Gizlilik ve Güvenlik", new[]
        {
            new AppSubMenuItem(VectorIcon.Shield, "VPN & Gizlilik Kalkanı", "", true, _state.OpenVpnPopup),
            new AppSubMenuItem(VectorIcon.Key, "Şifre Yöneticisi", "", true, _state.OpenPasswords),
            new AppSubMenuItem(VectorIcon.Trash, "Tarama Verilerini Temizle", "Ctrl+Shift+Del", true, _state.ClearBrowsingData),
            AppSubMenuItem.Separator,
            new AppSubMenuItem(VectorIcon.Users, "Kullanıcı Profilleri", "", true, _state.OpenProfiles)
        });

        y = AddCategoryRow(y, VectorIcon.Terminal, "Diğer Araçlar", new[]
        {
            new AppSubMenuItem(VectorIcon.Search, "Hızlı Komut Paleti", "Ctrl+K", true, _state.OpenCommandPalette),
            new AppSubMenuItem(VectorIcon.RefreshUpdate, "Sayfa Değişiklik Takipçisi", "", true, _state.OpenPageWatcher),
            AppSubMenuItem.Separator,
            new AppSubMenuItem(VectorIcon.Bolt, "RAM Optimize Et", "", true, _state.OptimizeRam),
            new AppSubMenuItem(VectorIcon.Activity, "Görev Yöneticisi", "Shift+Esc", true, _state.OpenTaskManager),
            AppSubMenuItem.Separator,
            new AppSubMenuItem(VectorIcon.Code, "Sayfa Kaynağını Görüntüle", "Ctrl+U", _state.HasNavigatedTab, _state.ViewPageSource),
            new AppSubMenuItem(VectorIcon.Terminal, "Geliştirici Araçları", "F12", true, _state.ToggleDevTools)
        });
        y = AddSeparator(y);

        // 5. Settings & Exit
        y = AddActionRow(y, VectorIcon.Settings, "Ayarlar", "Ctrl+,", true, _state.OpenSettings);
        y = AddActionRow(y, VectorIcon.RefreshUpdate, "Güncellemeleri Denetle", "", true, _state.CheckUpdates);
        y = AddActionRow(y, VectorIcon.Exit, "Çıkış", "Alt+F4", true, _state.ExitApp, dangerTint: true);

        int desiredH = y + 8;
        var wa = Screen.FromPoint(anchorBottomRightScreen).WorkingArea;
        int maxH = Math.Max(320, wa.Height - 24);
        int finalH = Math.Min(desiredH, maxH);
        int finalW = _menuWidth + (desiredH > maxH ? SystemInformation.VerticalScrollBarWidth : 0);

        int posX = Math.Clamp(anchorBottomRightScreen.X - finalW, wa.Left + 8, wa.Right - finalW - 8);
        int posY = anchorBottomRightScreen.Y + finalH <= wa.Bottom - 6
            ? anchorBottomRightScreen.Y
            : Math.Max(wa.Top + 6, wa.Bottom - finalH - 8);

        Size = new Size(finalW, finalH);
        Location = new Point(posX, posY);

        Paint += (_, e) =>
        {
            using var pen = new Pen(_p.Border, 1.2f);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        };

        _outsideClickTimer = new System.Windows.Forms.Timer { Interval = 75 };
        if (enableOutsideDismiss)
        {
            Deactivate += (_, _) =>
            {
                if (_closing || IsDisposed) return;
                BeginInvoke(() =>
                {
                    if (_closing || IsDisposed) return;
                    if (_activeSubMenu is { IsDisposed: false, Visible: true } &&
                        (Form.ActiveForm == _activeSubMenu || _activeSubMenu.ContainsFocus))
                        return;
                    if (Form.ActiveForm == this || ContainsFocus)
                        return;
                    SafeClose();
                });
            };
            _outsideClickTimer.Tick += (_, _) =>
            {
                if (_closing || IsDisposed || !Visible) return;
                bool lDown = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
                bool rDown = (GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0;
                if (lDown || rDown)
                {
                    var pt = Cursor.Position;
                    bool inSelf = Bounds.Contains(pt);
                    bool inSub = _activeSubMenu is { IsDisposed: false, Visible: true } && _activeSubMenu.Bounds.Contains(pt);
                    if (!inSelf && !inSub)
                        SafeClose();
                }
            };
            Shown += (_, _) => _outsideClickTimer.Start();
        }
    }

    public bool OpenSubMenuForTest(int categoryIndex)
    {
        if (categoryIndex < 0 || categoryIndex >= _categories.Count) return false;
        var cat = _categories[categoryIndex];
        OpenSubMenu(cat.Row, cat.Title, cat.Items);
        Application.DoEvents();
        return _activeSubMenu is { IsDisposed: false, Visible: true } && _activeSubMenu.ItemCount > 0;
    }

    private void OpenSubMenu(Panel categoryRow, string title, IReadOnlyList<AppSubMenuItem> items)
    {
        if (_closing || IsDisposed) return;
        _hoverCloseTimer.Stop();

        if (_activeCategoryRow == categoryRow && _activeSubMenu is { IsDisposed: false, Visible: true })
            return;

        CloseSubMenu();
        _activeCategoryRow = categoryRow;
        categoryRow.Invalidate();

        var rowScreen = categoryRow.RectangleToScreen(categoryRow.ClientRectangle);
        var sub = new AppSubMenuPopup(
            _p,
            title,
            items,
            rowScreen,
            Bounds,
            onItemAction: InvokeAction,
            onMouseEntered: () => _hoverCloseTimer.Stop(),
            onMouseLeft: () =>
            {
                if (!_closing && !IsDisposed)
                    _hoverCloseTimer.Start();
            },
            onEscapePressed: () =>
            {
                CloseSubMenu();
                if (!IsDisposed && Visible) Focus();
            });

        _activeSubMenu = sub;
        sub.Show(this);
    }

    private void CloseSubMenu()
    {
        _hoverOpenTimer.Stop();
        _hoverCloseTimer.Stop();
        var prevRow = _activeCategoryRow;
        _activeCategoryRow = null;
        if (_activeSubMenu is { IsDisposed: false } sub)
        {
            _activeSubMenu = null;
            try { sub.Close(); } catch { }
            try { sub.Dispose(); } catch { }
        }
        if (prevRow is { IsDisposed: false })
            prevRow.Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int pref = 2; // DWMWCP_ROUND
            _ = DwmSetWindowAttribute(Handle, 33, ref pref, sizeof(int));
        }
        catch { }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            if (_activeSubMenu is { IsDisposed: false, Visible: true })
                CloseSubMenu();
            else
                SafeClose();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    public void SafeClose()
    {
        if (_closing || IsDisposed) return;
        _closing = true;
        _outsideClickTimer.Stop();
        CloseSubMenu();
        Close();
    }

    private void InvokeAction(Action? act)
    {
        SafeClose();
        if (act is null) return;
        if (_ownerForm is { IsDisposed: false, IsHandleCreated: true })
            _ownerForm.BeginInvoke(act);
        else
            act();
    }

    private int BuildQuickHeader(int y)
    {
        int rowW = _menuWidth - 14;
        var card = new Panel
        {
            Location = new Point(7, y),
            Size = new Size(rowW, 40),
            BackColor = _p.ElevatedBg
        };
        card.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, card.Width - 1f, card.Height - 1f);
            using var path = GraphicsExt.CreateRoundedRect(r, 8);
            using var pen = new Pen(_p.Border, 1f);
            e.Graphics.DrawPath(pen, path);
        };

        var brand = new Label
        {
            Text = $"ED Browser v{_state.Version}  •  {_state.TotalRamMb} MB",
            Location = new Point(10, 0),
            Size = new Size(rowW - 108, 40),
            ForeColor = _p.Accent,
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };

        IconButton MakeQuick(VectorIcon ic, string tip, int rightOffset, Color color, Action? act)
        {
            var b = new IconButton
            {
                IconType = ic,
                Size = new Size(28, 28),
                Location = new Point(rowW - rightOffset, 6),
                IconSizePx = 14,
                CornerRadius = 7,
                NormalBg = _p.SurfaceBg,
                HoverBg = _p.HoverBg,
                IconColor = color
            };
            b.SetTooltip(tip);
            b.Click += (_, _) => InvokeAction(act);
            return b;
        }

        var themeBtn = MakeQuick(_state.IsDarkTheme ? VectorIcon.Sun : VectorIcon.Moon,
            _state.IsDarkTheme ? "Açık Temaya Geç" : "Koyu Temaya Geç", 98, _p.TextSecondary, _state.ToggleTheme);
        var shieldBtn = MakeQuick(VectorIcon.Shield,
            _state.AdBlockEnabled ? "Reklam Engelleyici: Açık" : "Reklam Engelleyici: Kapalı", 66,
            _state.AdBlockEnabled ? _p.Green : _p.TextMuted, _state.ToggleAdBlock);
        var updBtn = MakeQuick(VectorIcon.RefreshUpdate, "Güncellemeleri Denetle", 34, _p.Accent, _state.CheckUpdates);

        card.Controls.AddRange(new Control[] { brand, themeBtn, shieldBtn, updBtn });
        _scrollHost.Controls.Add(card);
        MaxItemRightEdge = Math.Max(MaxItemRightEdge, card.Right);
        return y + card.Height + 4;
    }

    private int BuildZoomRow(int y)
    {
        int rowW = _menuWidth - 14;
        var row = new Panel
        {
            Location = new Point(7, y),
            Size = new Size(rowW, 34),
            BackColor = _p.SurfaceBg
        };
        row.MouseEnter += (_, _) =>
        {
            _hoverOpenTimer.Stop();
            if (_activeSubMenu is not null) _hoverCloseTimer.Start();
        };

        row.Paint += (_, e) =>
        {
            IconPainter.Draw(e.Graphics, VectorIcon.ZoomIn, new RectangleF(10, 9, 15, 15), _p.TextSecondary, 1.5f);
            TextRenderer.DrawText(e.Graphics, "Yakınlaştırma", new Font("Segoe UI", 9f),
                new Rectangle(32, 0, 102, 34), _p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };

        IconButton MakeZBtn(VectorIcon ic, string tip, int x, Action? act)
        {
            var b = new IconButton
            {
                IconType = ic,
                Size = new Size(28, 26),
                Location = new Point(x, 4),
                IconSizePx = 13,
                CornerRadius = 6,
                NormalBg = _p.ElevatedBg,
                HoverBg = _p.HoverBg,
                IconColor = _p.TextPrimary,
                BorderColor = _p.Border
            };
            b.SetTooltip(tip);
            b.Click += (_, _) => InvokeAction(act);
            return b;
        }

        var outBtn = MakeZBtn(VectorIcon.Minus, "Uzaklaştır (Ctrl+-)", rowW - 168, _state.ZoomOut);
        var pctBtn = new IconButton
        {
            IconType = VectorIcon.None,
            LabelText = $"%{_state.ZoomPercent}",
            CornerRadius = 6,
            Location = new Point(rowW - 136, 4),
            Size = new Size(64, 26),
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            NormalBg = _p.ElevatedBg,
            HoverBg = _p.HoverBg,
            IconColor = _p.Accent,
            BorderColor = _p.Border
        };
        pctBtn.Click += (_, _) => InvokeAction(_state.ZoomReset);

        var inBtn = MakeZBtn(VectorIcon.Plus, "Yakınlaştır (Ctrl++)", rowW - 68, _state.ZoomIn);
        var fsBtn = MakeZBtn(VectorIcon.Fullscreen, _state.IsFullscreen ? "Tam Ekrandan Çık (F11)" : "Tam Ekran (F11)", rowW - 36, _state.ToggleFullscreen);
        if (_state.IsFullscreen) fsBtn.IconColor = _p.Accent;

        row.Controls.AddRange(new Control[] { outBtn, pctBtn, inBtn, fsBtn });
        _scrollHost.Controls.Add(row);
        TopLevelRowCount++;
        MenuItemCount++;
        MaxItemRightEdge = Math.Max(MaxItemRightEdge, row.Right);
        return y + 35;
    }

    private int AddActionRow(int y, VectorIcon icon, string text, string shortcut, bool enabled, Action? action, bool dangerTint = false)
    {
        int rowW = _menuWidth - 14;
        var row = new Panel
        {
            Location = new Point(7, y),
            Size = new Size(rowW, 28),
            BackColor = _p.SurfaceBg,
            Cursor = enabled ? Cursors.Hand : Cursors.Default
        };

        bool hovered = false;
        row.MouseEnter += (_, _) =>
        {
            _hoverOpenTimer.Stop();
            _pendingCategory = null;
            if (_activeSubMenu is not null)
                _hoverCloseTimer.Start();
            if (enabled) { hovered = true; row.Invalidate(); }
        };
        row.MouseLeave += (_, _) => { if (hovered) { hovered = false; row.Invalidate(); } };
        row.MouseUp += (_, e) =>
        {
            if (enabled && e.Button == MouseButtons.Left)
                InvokeAction(action);
        };
        row.Paint += (_, e) => PaintMenuRow(_p, e.Graphics, row.ClientRectangle, hovered, icon, text, shortcut, enabled, dangerTint, hasSubMenu: false);

        _scrollHost.Controls.Add(row);
        TopLevelRowCount++;
        MenuItemCount++;
        MaxItemRightEdge = Math.Max(MaxItemRightEdge, row.Right);
        return y + 29;
    }

    private int AddCategoryRow(int y, VectorIcon icon, string title, IReadOnlyList<AppSubMenuItem> items)
    {
        int rowW = _menuWidth - 14;
        var row = new Panel
        {
            Location = new Point(7, y),
            Size = new Size(rowW, 29),
            BackColor = _p.SurfaceBg,
            Cursor = Cursors.Hand
        };

        bool hovered = false;
        row.MouseEnter += (_, _) =>
        {
            hovered = true;
            row.Invalidate();
            _hoverCloseTimer.Stop();
            _pendingCategory = (row, title, items);
            _hoverOpenTimer.Stop();
            _hoverOpenTimer.Start();
        };
        row.MouseLeave += (_, _) =>
        {
            hovered = false;
            row.Invalidate();
            if (_activeCategoryRow == row)
                _hoverCloseTimer.Start();
        };
        row.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                _hoverOpenTimer.Stop();
                OpenSubMenu(row, title, items);
            }
        };
        row.Paint += (_, e) =>
        {
            bool active = hovered || _activeCategoryRow == row;
            PaintMenuRow(_p, e.Graphics, row.ClientRectangle, active, icon, title, "", enabled: true, dangerTint: false, hasSubMenu: true);
        };

        _scrollHost.Controls.Add(row);
        _categories.Add((row, title, items));
        TopLevelRowCount++;
        MenuItemCount += items.Count(i => !i.IsSeparator);
        MaxItemRightEdge = Math.Max(MaxItemRightEdge, row.Right);
        return y + 30;
    }

    internal static void PaintMenuRow(
        ThemePalette p,
        Graphics g,
        Rectangle bounds,
        bool hovered,
        VectorIcon icon,
        string text,
        string shortcut,
        bool enabled,
        bool dangerTint,
        bool hasSubMenu)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        if (hovered)
        {
            var r = new RectangleF(1, 1, bounds.Width - 2, bounds.Height - 2);
            using var gp = GraphicsExt.CreateRoundedRect(r, 6);
            using var br = new SolidBrush(dangerTint ? Color.FromArgb(45, p.Red) : p.HoverBg);
            g.FillPath(br, gp);
        }

        Color iconClr = !enabled ? p.TextMuted : dangerTint ? p.Red : (hovered ? p.Accent : p.TextSecondary);
        Color textClr = !enabled ? p.TextMuted : dangerTint ? p.Red : p.TextPrimary;

        IconPainter.Draw(g, icon, new RectangleF(10, (bounds.Height - 14) / 2f, 14, 14), iconClr, 1.5f);

        int rightReserve = 8;
        if (hasSubMenu)
        {
            rightReserve = 24;
            float cx = bounds.Width - 13f;
            float cy = bounds.Height / 2f;
            using var pen = new Pen(hovered ? p.Accent : p.TextMuted, 1.6f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            g.DrawLines(pen, new[]
            {
                new PointF(cx - 2.5f, cy - 4f),
                new PointF(cx + 2f, cy),
                new PointF(cx - 2.5f, cy + 4f)
            });
        }
        else if (!string.IsNullOrEmpty(shortcut))
        {
            const int shortcutW = 94;
            rightReserve = shortcutW + 12;
            var scRect = new Rectangle(bounds.Width - shortcutW - 8, 0, shortcutW, bounds.Height);
            TextRenderer.DrawText(g, shortcut, new Font("Segoe UI", 8f), scRect, p.TextMuted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        int txtWidth = Math.Max(40, bounds.Width - 34 - rightReserve);
        var txtRect = new Rectangle(32, 0, txtWidth, bounds.Height);
        TextRenderer.DrawText(g, text, new Font("Segoe UI", 9f), txtRect, textClr,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private int AddSeparator(int y)
    {
        int rowW = _menuWidth - 22;
        var sep = new Panel
        {
            Location = new Point(11, y + 3),
            Size = new Size(rowW, 1),
            BackColor = _p.Border
        };
        _scrollHost.Controls.Add(sep);
        return y + 7;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CloseSubMenu();
            _outsideClickTimer.Dispose();
            _hoverOpenTimer.Dispose();
            _hoverCloseTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>
/// Cascading submenu popup owned by <see cref="AppMenuPopup"/>.
/// </summary>
internal sealed class AppSubMenuPopup : Form
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private const int CS_DROPSHADOW = 0x00020000;

    private readonly ThemePalette _p;
    private readonly Action _onEscapePressed;

    public int ItemCount { get; }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= CS_DROPSHADOW;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation => true;

    public AppSubMenuPopup(
        ThemePalette palette,
        string headerTitle,
        IReadOnlyList<AppSubMenuItem> items,
        Rectangle categoryRowScreen,
        Rectangle parentBoundsScreen,
        Action<Action?> onItemAction,
        Action onMouseEntered,
        Action onMouseLeft,
        Action onEscapePressed)
    {
        _p = palette;
        _onEscapePressed = onEscapePressed;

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
        int subW = (int)Math.Round(304 * sc);

        var host = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _p.SurfaceBg,
            Padding = new Padding(0)
        };
        host.MouseEnter += (_, _) => onMouseEntered();
        host.MouseLeave += (_, _) => onMouseLeft();
        Controls.Add(host);

        int y = 6;
        var titleLbl = new Label
        {
            Text = headerTitle.ToUpperInvariant(),
            Location = new Point(12, y),
            Size = new Size(subW - 24, 18),
            Font = new Font("Segoe UI", 7.25f, FontStyle.Bold),
            ForeColor = _p.Accent,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };
        titleLbl.MouseEnter += (_, _) => onMouseEntered();
        host.Controls.Add(titleLbl);
        y += 22;

        int rowW = subW - 14;
        int count = 0;
        foreach (var item in items)
        {
            if (item.IsSeparator)
            {
                var sep = new Panel
                {
                    Location = new Point(11, y + 3),
                    Size = new Size(subW - 22, 1),
                    BackColor = _p.Border
                };
                host.Controls.Add(sep);
                y += 7;
                continue;
            }

            var captured = item;
            var row = new Panel
            {
                Location = new Point(7, y),
                Size = new Size(rowW, 28),
                BackColor = _p.SurfaceBg,
                Cursor = captured.Enabled ? Cursors.Hand : Cursors.Default
            };
            bool hovered = false;
            row.MouseEnter += (_, _) =>
            {
                onMouseEntered();
                if (captured.Enabled) { hovered = true; row.Invalidate(); }
            };
            row.MouseLeave += (_, _) =>
            {
                if (hovered) { hovered = false; row.Invalidate(); }
                onMouseLeft();
            };
            row.MouseUp += (_, e) =>
            {
                if (captured.Enabled && e.Button == MouseButtons.Left)
                    onItemAction(captured.Action);
            };
            row.Paint += (_, e) => AppMenuPopup.PaintMenuRow(
                _p, e.Graphics, row.ClientRectangle, hovered,
                captured.Icon, captured.Text, captured.Shortcut,
                captured.Enabled, captured.DangerTint, hasSubMenu: false);

            host.Controls.Add(row);
            count++;
            y += 29;
        }
        ItemCount = count;

        int subH = y + 7;
        var wa = Screen.FromPoint(categoryRowScreen.Location).WorkingArea;

        // Prefer opening to the left of the parent menu (since ⋮ is on the right edge)
        int leftX = parentBoundsScreen.Left - subW - 4;
        int rightX = parentBoundsScreen.Right + 4;
        int posX = leftX >= wa.Left + 6 ? leftX : Math.Min(rightX, wa.Right - subW - 6);
        int posY = Math.Clamp(categoryRowScreen.Top - 26, wa.Top + 6, Math.Max(wa.Top + 6, wa.Bottom - subH - 6));

        Size = new Size(subW, subH);
        Location = new Point(posX, posY);

        Paint += (_, e) =>
        {
            using var pen = new Pen(_p.Border, 1.2f);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        };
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

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            _onEscapePressed();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

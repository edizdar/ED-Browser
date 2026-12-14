using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using EDBrowser.Models;
using EDBrowser.Services;
using Microsoft.Web.WebView2.Core;

namespace EDBrowser.UI;

public sealed class MainForm : Form
{
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private readonly BrowserContext _ctx;
    private readonly bool _incognito;
    private readonly string? _incognitoDir;
    private readonly List<BrowserTab> _tabs = new();
    private readonly Stack<string> _closedTabUrls = new();
    private BrowserTab? _activeTab;
    private ThemePalette _palette;

    // Layout chrome
    private readonly ModernTabBar _tabBar;
    private readonly VerticalTabBarControl _verticalTabBar;
    private readonly Panel _toolbarPanel;
    private readonly IconButton _btnBack;
    private readonly IconButton _btnFwd;
    private readonly IconButton _btnReload;
    private readonly IconButton _btnHome;

    private readonly Panel _omnibox;
    private readonly IconButton _secBtn;
    private readonly IconButton _vpnBtn;
    private readonly TextBox _urlBox;
    private readonly IconButton _translateBtn;
    private readonly IconButton _readerBtn;
    private readonly IconButton _adShieldBtn;
    private readonly IconButton _bmStarBtn;
    private readonly OmniboxAutocompletePopup _autocompletePopup;
    private bool _omniboxFocused;
    private bool _suppressAutocomplete;

    private readonly Panel _zoomPill;
    private readonly IconButton _zoomOutBtn;
    private readonly IconButton _zoomResetBtn;
    private readonly IconButton _zoomInBtn;
    private readonly IconButton _ramBtn;
    private readonly IconButton _mediaBtn;
    private readonly IconButton _splitBtn;
    private readonly IconButton _shotBtn;
    private readonly IconButton _fsBtn;
    private readonly FlowLayoutPanel _extIconsHost;
    private readonly IconButton _extBtn;
    private readonly IconButton _pwBtn;
    private readonly IconButton _dlBtn;
    private readonly IconButton _bmBtn;
    private readonly IconButton _histBtn;
    private readonly IconButton _incBtn;
    private readonly IconButton _castBtn;
    private readonly IconButton _cfgBtn;
    private readonly IconButton _moreBtn;

    private readonly Panel _splitPane;
    private readonly Splitter _splitSplitter;
    private readonly Panel _splitHeader;
    private readonly TextBox _splitUrlBox;
    private readonly Panel _splitWebHost;
    private BrowserTab? _splitTab;

    private readonly Panel _leftSidebar;
    private readonly List<IconButton> _sidebarButtons = new();
    private readonly BookmarkBarControl _bookmarkBar;
    private readonly Panel _contentHost;
    private readonly DevToolsPanel _devToolsPanel;
    private readonly Splitter _devToolsSplitter;
    private readonly NewTabPanel _newTabPanel;
    private readonly SidePanelHost _sidePanel;

    private readonly Panel _extInstallBanner;
    private readonly Label _extBannerText;
    private readonly ModernButton _extInstallBtn;
    private readonly IconButton _extDismissBtn;
    private string? _detectedExtUrl;
    private string? _dismissedExtId;

    private readonly Panel _translateBanner;
    private readonly Label _translateBannerText;
    private readonly ModernButton _translateRestoreBtn;
    private readonly ModernButton _translateLangBtn;
    private readonly IconButton _translateDismissBtn;
    private bool _translateBannerDismissed;
    private readonly Panel _mobileBanner;
    private readonly Label _mobileBannerText;
    private readonly ModernButton _mobileDeviceBtn;
    private readonly ModernButton _mobileExitBtn;
    private readonly Panel _castBanner;
    private readonly Label _castBannerText;
    private readonly ModernButton _castManageBtn;
    private readonly ModernButton _castStopBtn;
    private CastToTvDialog? _activeCastDialog;
    private readonly Panel _streamDrawer;
    private readonly Label _streamDrawerTitle;
    private readonly CheckBox _streamHideShortAdsChk;
    private readonly FlowLayoutPanel _streamDrawerList;
    private readonly TextBox _streamManualUrlBox;
    private readonly LocalLanCastServer _directPlayerServer = new(loopbackOnly: true);
    private Action<string>? _faviconUpdatedHandler;
    private string _dismissedStreamBannerUrl = string.Empty;
    private bool _streamDrawerPinnedByUser;

    private readonly ModernCardPanel _findBar;
    private readonly RoundedTextBox _findInput;

    private readonly Panel _pwBanner;
    private readonly Label _pwBannerText;
    private readonly ModernButton _pwBannerActionBtn;
    private readonly IconButton _pwDismissBtn;
    private Action? _pwBannerAction;

    private readonly Panel _updateBanner;
    private readonly Label _updateBannerText;
    private readonly ModernButton _updateDlBtn;
    private readonly ModernButton _updateNotesBtn;
    private readonly IconButton _updateDismissBtn;
    private string? _updateDownloadUrl;
    private string? _updateReleaseUrl;

    private NotifyIcon? _notifyIcon;
    private readonly System.Windows.Forms.Timer _memoryTimer;
    private System.Windows.Forms.Timer? _bmHoverTimer;
    private BookmarkFolderPopup? _activeBookmarkFolderPopup;
    private Rectangle _activeBookmarkAnchorRect;
    private AppMenuPopup? _activeAppMenu;
    private VpnPrivacyPopup? _activeVpnPopup;

    private bool _isFullscreen;
    private FormWindowState _preFsState;
    private FormBorderStyle _preFsBorder;
    private readonly List<IconButton> _toolbarButtons = new();

    public MainForm(BrowserContext ctx, bool incognito = false, string? initialUrl = null, bool skipInitialNavigate = false)
    {
        _ctx = ctx;
        _incognito = incognito;
        _incognitoDir = incognito
            ? Path.Combine(Path.GetTempPath(), $"edbrowser4_incog_{Guid.NewGuid():N}")
            : null;
        if (_incognitoDir is not null)
            Directory.CreateDirectory(_incognitoDir);

        _palette = ThemeService.GetPalette(_ctx.Settings.Theme, _incognito);

        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        Text = _incognito ? "ED Browser — Gizli Mod" : "ED Browser";
        Size = new Size(1360, 860);
        MinimumSize = new Size(900, 560);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        DoubleBuffered = true;
        Icon = LoadEmbeddedIcon();

        // 1. Modern Tab Bar + Collapsible Vertical Tab Bar
        _tabBar = new ModernTabBar
        {
            IsIncognito = _incognito,
            Height = 40,
            Visible = !_ctx.Settings.UseVerticalTabs
        };
        _tabBar.TabSelected += id =>
        {
            var t = _tabs.FirstOrDefault(x => x.Id == id);
            if (t is not null) _ = SwitchToTabAsync(t);
        };
        _tabBar.TabClosed += id =>
        {
            var t = _tabs.FirstOrDefault(x => x.Id == id);
            if (t is not null) _ = CloseTabAsync(t);
        };
        _tabBar.TabRightClicked += (id, pt) =>
        {
            var t = _tabs.FirstOrDefault(x => x.Id == id);
            if (t is not null) ShowTabContextMenu(t, pt);
        };
        _tabBar.NewTabClicked += () => _ = AddTabAsync();

        _verticalTabBar = new VerticalTabBarControl
        {
            Visible = _ctx.Settings.UseVerticalTabs
        };
        _verticalTabBar.TabSelected += id =>
        {
            var t = _tabs.FirstOrDefault(x => x.Id == id);
            if (t is not null) _ = SwitchToTabAsync(t);
        };
        _verticalTabBar.TabClosed += id =>
        {
            var t = _tabs.FirstOrDefault(x => x.Id == id);
            if (t is not null) _ = CloseTabAsync(t);
        };
        _verticalTabBar.TabRightClicked += (id, pt) =>
        {
            var t = _tabs.FirstOrDefault(x => x.Id == id);
            if (t is not null) ShowTabContextMenu(t, pt);
        };
        _verticalTabBar.NewTabClicked += () => _ = AddTabAsync();
        _verticalTabBar.HorizontalTabsRequested += ToggleVerticalTabs;

        // 2. Navigation Toolbar
        _toolbarPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 48,
            Padding = new Padding(10, 7, 10, 7)
        };
        _toolbarPanel.Paint += (_, e) =>
        {
            using var pen = new Pen(_palette.Border, 1f);
            e.Graphics.DrawLine(pen, 0, _toolbarPanel.Height - 1, _toolbarPanel.Width, _toolbarPanel.Height - 1);
        };

        var leftNav = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0),
            Padding = new Padding(0, 1, 6, 0)
        };
        _btnBack = MakeNavBtn(VectorIcon.Back, "Geri (Alt+Sol)", (_, _) => _activeTab?.GoBack());
        _btnFwd = MakeNavBtn(VectorIcon.Forward, "İleri (Alt+Sağ)", (_, _) => _activeTab?.GoForward());
        _btnReload = MakeNavBtn(VectorIcon.Reload, "Yenile (F5)", (_, _) => _activeTab?.ReloadOrStop());
        _btnHome = MakeNavBtn(VectorIcon.Home, "Ana Sayfa", (_, _) => _ = NavigateActiveAsync(_ctx.Settings.HomePage));
        leftNav.Controls.AddRange(new Control[] { _btnBack, _btnFwd, _btnReload, _btnHome });

        // Center Pill Omnibox
        _omnibox = new Panel
        {
            Dock = DockStyle.Fill,
            Height = 34,
            Padding = new Padding(8, 2, 8, 2),
            Margin = new Padding(6, 0, 8, 0)
        };
        _omnibox.Paint += (_, e) =>
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(1f, 1f, _omnibox.Width - 2f, _omnibox.Height - 2f);
            using var gp = GraphicsExt.CreateRoundedRect(r, r.Height / 2f);
            using (var bg = new SolidBrush(_palette.BaseBg))
                g.FillPath(bg, gp);
            if (_omniboxFocused)
            {
                using var glow = new Pen(Color.FromArgb(65, _palette.Accent), 3f);
                g.DrawPath(glow, gp);
            }
            using var pen = new Pen(_omniboxFocused ? _palette.Accent : _palette.Border, 1.2f);
            g.DrawPath(pen, gp);
        };

        _secBtn = new IconButton
        {
            IconType = VectorIcon.Globe,
            Dock = DockStyle.Left,
            Size = new Size(28, 30),
            IconSizePx = 14,
            CornerRadius = 14
        };
        _secBtn.SetTooltip("Site Güvenliği, Reklam & HTTPS İstisnaları");
        _secBtn.Click += (_, _) => ShowSiteSecurityMenu();

        _vpnBtn = new IconButton
        {
            IconType = VectorIcon.None,
            LabelText = "VPN",
            Dock = DockStyle.Left,
            Size = new Size(74, 30),
            CornerRadius = 12,
            Font = new Font("Segoe UI", 7.75f, FontStyle.Bold),
            Margin = new Padding(2, 0, 2, 0)
        };
        _vpnBtn.SetTooltip("Özel DNS (1.1.1.1 DoH) & Gizlilik Kalkanı");
        _vpnBtn.Click += (_, _) => ShowVpnPrivacyPopup();

        _urlBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 9.75f),
            PlaceholderText = "Web'de ara veya adres yaz…",
            Anchor = AnchorStyles.Left | AnchorStyles.Right
        };
        _autocompletePopup = new OmniboxAutocompletePopup(_palette);
        _autocompletePopup.SuggestionChosen += chosenUrl =>
        {
            _autocompletePopup.Hide();
            _ = NavigateActiveAsync(chosenUrl);
            _contentHost.Focus();
        };

        _urlBox.GotFocus += (_, _) => { _omniboxFocused = true; _omnibox.Invalidate(); _urlBox.SelectAll(); };
        _urlBox.LostFocus += (_, _) =>
        {
            _omniboxFocused = false;
            _omnibox.Invalidate();
            BeginInvoke(() =>
            {
                if (!IsDisposed && !_urlBox.Focused && !_autocompletePopup.Bounds.Contains(Cursor.Position))
                    _autocompletePopup.Hide();
            });
        };
        _urlBox.TextChanged += (_, _) =>
        {
            if (_suppressAutocomplete || !_urlBox.Focused) return;
            var txt = _urlBox.Text;
            if (string.IsNullOrWhiteSpace(txt))
            {
                _autocompletePopup.Hide();
                return;
            }
            var screenPt = _omnibox.PointToScreen(new Point(0, _omnibox.Height + 3));
            _autocompletePopup.UpdateSuggestions(txt, _ctx, screenPt, _omnibox.Width);
        };
        _urlBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Down && _autocompletePopup.Visible)
            {
                e.SuppressKeyPress = true;
                _autocompletePopup.MoveSelection(+1);
                return;
            }
            if (e.KeyCode == Keys.Up && _autocompletePopup.Visible)
            {
                e.SuppressKeyPress = true;
                _autocompletePopup.MoveSelection(-1);
                return;
            }
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                var target = _autocompletePopup.Visible && !string.IsNullOrEmpty(_autocompletePopup.SelectedUrl)
                    ? _autocompletePopup.SelectedUrl
                    : _urlBox.Text;
                _autocompletePopup.Hide();
                _ = NavigateActiveAsync(target);
                _contentHost.Focus();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                _autocompletePopup.Hide();
                SyncAddressBar();
                _contentHost.Focus();
            }
        };
        BuildAddressBarContextMenu();

        _translateBtn = new IconButton
        {
            IconType = VectorIcon.Translate,
            Dock = DockStyle.Right,
            Size = new Size(28, 30),
            IconSizePx = 14,
            CornerRadius = 14
        };
        _translateBtn.SetTooltip("Sayfayı Çevir (Sol tık: Türkçe • Sağ tık: Dil seç)");
        _translateBtn.MouseUp += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                ShowTranslateLanguageMenu(_translateBtn);
            }
            else if (e.Button == MouseButtons.Left)
            {
                if (_activeTab?.IsTranslated == true)
                    ShowTranslateLanguageMenu(_translateBtn);
                else
                    _ = TranslateActiveTabAsync("tr");
            }
        };

        _readerBtn = new IconButton
        {
            IconType = VectorIcon.Book,
            Dock = DockStyle.Right,
            Size = new Size(28, 30),
            IconSizePx = 14,
            CornerRadius = 14
        };
        _readerBtn.SetTooltip("Okuyucu Modu (Ctrl+Alt+R)");
        _readerBtn.Click += async (_, _) =>
        {
            if (_activeTab is not null)
                await _activeTab.ToggleReaderModeAsync();
        };

        _adShieldBtn = new IconButton
        {
            IconType = VectorIcon.Shield,
            Dock = DockStyle.Right,
            Size = new Size(30, 30),
            IconSizePx = 14,
            CornerRadius = 14
        };
        _adShieldBtn.Click += (_, _) =>
        {
            _ctx.Settings.AdBlockEnabled = !_ctx.Settings.AdBlockEnabled;
            _ctx.Storage.SaveSettings(_ctx.Settings);
            UpdateAdShieldBadge();
        };

        _bmStarBtn = new IconButton
        {
            IconType = VectorIcon.Star,
            Dock = DockStyle.Right,
            Size = new Size(30, 30),
            IconSizePx = 14,
            CornerRadius = 14
        };
        _bmStarBtn.SetTooltip("Yer İmi Ekle / Kaldır (Ctrl+D)");
        _bmStarBtn.Click += (_, _) => ToggleCurrentBookmark();

        _omnibox.Controls.Add(_urlBox);
        _omnibox.Controls.Add(_vpnBtn);
        _omnibox.Controls.Add(_secBtn);
        _omnibox.Controls.Add(_readerBtn);
        _omnibox.Controls.Add(_translateBtn);
        _omnibox.Controls.Add(_adShieldBtn);
        _omnibox.Controls.Add(_bmStarBtn);

        _omnibox.Resize += (_, _) => LayoutOmniboxText();
        _urlBox.FontChanged += (_, _) => LayoutOmniboxText();

        // Right Toolbar: Zoom Pill (- 100% +) + RAM + Screenshot + Fullscreen + Utility Buttons + App Menu
        var rightTools = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(8, 1, 0, 0)
        };

        _zoomPill = new Panel
        {
            Size = new Size(116, 30),
            Margin = new Padding(0, 1, 6, 0),
            Padding = new Padding(2)
        };
        _zoomPill.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(1f, 1f, _zoomPill.Width - 2f, _zoomPill.Height - 2f);
            using var gp = GraphicsExt.CreateRoundedRect(r, r.Height / 2f);
            using (var bg = new SolidBrush(_palette.ElevatedBg))
                e.Graphics.FillPath(bg, gp);
            using var pen = new Pen(_palette.Border, 1f);
            e.Graphics.DrawPath(pen, gp);
        };

        _zoomOutBtn = new IconButton
        {
            IconType = VectorIcon.Minus,
            Location = new Point(4, 3),
            Size = new Size(24, 24),
            IconSizePx = 11,
            CornerRadius = 12
        };
        _zoomOutBtn.SetTooltip("Uzaklaştır (Ctrl+-)");
        _zoomOutBtn.Click += (_, _) => ChangeZoom(-0.10);

        _zoomResetBtn = new IconButton
        {
            IconType = VectorIcon.None,
            LabelText = "%100",
            Location = new Point(30, 3),
            Size = new Size(56, 24),
            CornerRadius = 10,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold)
        };
        _zoomResetBtn.SetTooltip("Yakınlaştırmayı Sıfırla (%100)");
        _zoomResetBtn.Click += (_, _) => ResetZoom();

        _zoomInBtn = new IconButton
        {
            IconType = VectorIcon.Plus,
            Location = new Point(88, 3),
            Size = new Size(24, 24),
            IconSizePx = 11,
            CornerRadius = 12
        };
        _zoomInBtn.SetTooltip("Yakınlaştır (Ctrl++)");
        _zoomInBtn.Click += (_, _) => ChangeZoom(0.10);

        _zoomPill.Controls.AddRange(new Control[] { _zoomOutBtn, _zoomResetBtn, _zoomInBtn });

        _ramBtn = new IconButton
        {
            IconType = VectorIcon.Bolt,
            LabelText = "-- MB",
            AutoWidthFromText = true,
            PillBorder = true,
            Height = 30,
            IconSizePx = 13,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Margin = new Padding(0, 1, 4, 0)
        };
        _ramBtn.Click += async (_, _) => await OptimizeRamNowAsync();

        _mediaBtn = MakeToolBtn(VectorIcon.MediaPlay, "Medya Merkezi & Resim İçinde Resim (PiP)", (_, _) => ShowMediaHubPopup());
        _splitBtn = MakeToolBtn(VectorIcon.SplitView, "Bölünmüş Ekran — Yan Yana İki Sayfa (Ctrl+Shift+X)", (_, _) => _ = ToggleSplitViewAsync());
        _shotBtn = MakeToolBtn(VectorIcon.Camera, "Ekran Görüntüsü Al (Ctrl+Shift+S)", (_, _) => ShowScreenshotMenu());
        _fsBtn = MakeToolBtn(VectorIcon.Fullscreen, "Tam Ekran (F11)", (_, _) => ToggleFullscreen());

        _extIconsHost = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = new Padding(0, 1, 0, 0),
            BackColor = Color.Transparent,
            Visible = false
        };

        _extBtn = MakeToolBtn(VectorIcon.Puzzle, "Eklentiler ve Uzantı Mağazası (Ctrl+Shift+E)", (_, _) => OpenExtensionsDialog());
        _dlBtn = MakeToolBtn(VectorIcon.Download, "İndirilenler (Ctrl+Shift+J)", (_, _) => _sidePanel.Toggle("dl"));
        _bmBtn = MakeToolBtn(VectorIcon.Bookmark, "Yer İmleri Paneli (Yönetici: Ctrl+Shift+O)", (_, _) => _sidePanel.Toggle("bm"));
        _histBtn = MakeToolBtn(VectorIcon.History, "Geçmiş (Ctrl+H)", (_, _) => _sidePanel.Toggle("hist"));
        _pwBtn = MakeToolBtn(VectorIcon.Key, "Şifre Yöneticisi", (_, _) => OpenPasswordManager());
        _incBtn = MakeToolBtn(VectorIcon.Incognito, "Gizli Pencere (Ctrl+Shift+P)", (_, _) => OpenIncognitoWindow());
        _castBtn = MakeToolBtn(VectorIcon.Cast, "TV'ye / Android'e Yayınla — Kalite Kayıpsız (Ctrl+Shift+U)", (_, _) => _ = ShowCastToTvDialogAsync());
        _cfgBtn = MakeToolBtn(VectorIcon.Settings, "Ayarlar (Ctrl+,)", (_, _) => OpenSettings());
        _moreBtn = MakeToolBtn(VectorIcon.MoreDots, "Menü ve Araçlar", (_, _) => ShowMoreMenu());

        rightTools.Controls.AddRange(new Control[]
        {
            _zoomPill, _ramBtn, _mediaBtn, _splitBtn, _shotBtn, _fsBtn, _extIconsHost, _extBtn, _dlBtn, _bmBtn, _histBtn, _pwBtn, _incBtn, _castBtn, _cfgBtn, _moreBtn
        });

        _toolbarPanel.Controls.Add(_omnibox);
        _toolbarPanel.Controls.Add(leftNav);
        _toolbarPanel.Controls.Add(rightTools);

        // 3. Bookmarks Bar (Direct mouse-capture drag-and-drop)
        _bookmarkBar = new BookmarkBarControl
        {
            Visible = _ctx.Settings.ShowBookmarkBar,
            FaviconResolver = url => _ctx.Favicons.GetCached(url)
        };
        _faviconUpdatedHandler = _ => SafeUiInvoke(() =>
        {
            RenderTabs();
            _bookmarkBar.Invalidate();
            _newTabPanel.Invalidate(true);
        });
        _ctx.Favicons.FaviconUpdated += _faviconUpdatedHandler;
        _bookmarkBar.BookmarkClicked += item => _ = NavigateActiveAsync(item.Url);
        _bookmarkBar.BookmarkMiddleClicked += item => _ = AddTabAsync(item.Url);
        _bookmarkBar.FolderClicked += (folder, rect) => OpenBookmarkFolderDropdown(rect, folder);
        _bookmarkBar.FolderHovered += (folder, rect) =>
        {
            if (_activeBookmarkFolderPopup is { Visible: true, IsDragging: false } && _activeBookmarkAnchorRect != rect)
                OpenBookmarkFolderDropdown(rect, folder);
        };
        _bookmarkBar.DragStarted += CloseBookmarkFolderDropdown;
        _bookmarkBar.BookmarksReordered += () =>
        {
            _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
            _sidePanel.RefreshIfOpen("bm");
        };
        _bookmarkBar.ItemRightClicked += ShowBookmarkBarItemContextMenu;
        _bookmarkBar.EmptyAreaRightClicked += pt =>
        {
            var menu = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_palette), ShowImageMargin = false, Padding = new Padding(4) };
            menu.Items.Add("Bu Sayfayı Yer İmine Ekle", null, (_, _) => ToggleCurrentBookmark());
            menu.Items.Add("Yeni Klasör Ekle", null, (_, _) =>
            {
                var n = PromptDialog.Show(this, "Yeni Klasör", "Klasör adı:", "", _palette);
                if (!string.IsNullOrWhiteSpace(n))
                {
                    _ctx.Bookmarks.Add(new BookmarkItem { Type = "folder", Name = n.Trim() });
                    _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
                    RenderBookmarksBar();
                    _sidePanel.RefreshIfOpen("bm");
                }
            });
            menu.Items.Add("Yer İmleri Yöneticisi…", null, (_, _) => OpenBookmarkManager());
            menu.Items.Add("Yer İmleri Panelini Aç", null, (_, _) => _sidePanel.ShowMode("bm"));
            menu.Show(pt);
        };
        _bookmarkBar.OverflowClicked += (hidden, rect) => OpenOverflowBookmarksDropdown(rect, hidden);

        // 4. Content Host + Docked DevTools + SidePanel + FindBar + Password Banner
        _contentHost = new Panel { Dock = DockStyle.Fill };
        _newTabPanel = new NewTabPanel
        {
            FaviconResolver = url => _ctx.Favicons.GetCached(url)
        };
        _newTabPanel.BindShortcuts(_ctx.Shortcuts);
        _newTabPanel.NavigateRequested += q => _ = NavigateActiveAsync(q);
        _newTabPanel.OpenNewTabRequested += u => _ = AddTabAsync(u);
        _newTabPanel.ShortcutsChanged += () => _ctx.Storage.SaveShortcuts(_ctx.Shortcuts);
        _contentHost.Controls.Add(_newTabPanel);

        // Right Split-View Pane (Edge/Vivaldi-style side-by-side browsing)
        _splitPane = new Panel
        {
            Dock = DockStyle.Right,
            Width = 540,
            Visible = false
        };
        _splitSplitter = new Splitter
        {
            Dock = DockStyle.Right,
            Width = 5,
            MinExtra = 260,
            MinSize = 260,
            Visible = false
        };
        _splitHeader = new Panel
        {
            Dock = DockStyle.Top,
            Height = 36,
            Padding = new Padding(8, 4, 8, 4)
        };
        var spClose = new IconButton { IconType = VectorIcon.Close, Dock = DockStyle.Right, Size = new Size(26, 26), IconSizePx = 11 };
        spClose.SetTooltip("Bölünmüş Ekranı Kapat (Ctrl+Shift+X)");
        spClose.Click += (_, _) => _ = ToggleSplitViewAsync();
        var spSwap = new IconButton { IconType = VectorIcon.SplitView, Dock = DockStyle.Right, Size = new Size(26, 26), IconSizePx = 13 };
        spSwap.SetTooltip("Sol ve Sağ Sayfayı Değiştir");
        spSwap.Click += async (_, _) => await SwapSplitViewsAsync();
        var spGo = new IconButton { IconType = VectorIcon.ArrowRight, Dock = DockStyle.Right, Size = new Size(26, 26), IconSizePx = 12 };
        spGo.Click += (_, _) => _ = NavigateSplitAsync(_splitUrlBox.Text);
        var spReload = new IconButton { IconType = VectorIcon.Reload, Dock = DockStyle.Left, Size = new Size(26, 26), IconSizePx = 12 };
        spReload.Click += (_, _) => _splitTab?.ReloadOrStop();
        _splitUrlBox = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 8.75f),
            PlaceholderText = "İkinci pencere için adres veya arama…"
        };
        _splitUrlBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                _ = NavigateSplitAsync(_splitUrlBox.Text);
            }
        };
        _splitHeader.Controls.AddRange(new Control[] { _splitUrlBox, spGo, spSwap, spClose, spReload });
        _splitWebHost = new Panel { Dock = DockStyle.Fill };
        _splitPane.Controls.Add(_splitWebHost);
        _splitPane.Controls.Add(_splitHeader);

        _devToolsPanel = new DevToolsPanel
        {
            Dock = DockStyle.Right,
            Width = 540,
            Visible = false
        };
        _devToolsPanel.DockModeChanged += mode => ApplyDevToolsDockMode(mode);
        _devToolsPanel.OpenExternalDevToolsRequested += () => _activeTab?.OpenDevTools();
        _devToolsPanel.CloseRequested += CloseDevToolsPanel;

        _devToolsSplitter = new Splitter
        {
            Dock = DockStyle.Right,
            Width = 5,
            MinExtra = 300,
            MinSize = 240,
            Visible = false
        };

        _sidePanel = new SidePanelHost(_ctx);
        _sidePanel.NavigateRequested += url => _ = NavigateActiveAsync(url);
        _sidePanel.OpenNewTabRequested += url => _ = AddTabAsync(url);
        _sidePanel.BookmarksChanged += () => { RenderBookmarksBar(); SyncBookmarkStar(); };
        _sidePanel.OpenBookmarkManagerRequested += OpenBookmarkManager;
        _sidePanel.ImportRequested += OpenImportDialog;

        // Bottom Find Bar
        _findBar = new ModernCardPanel
        {
            Size = new Size(370, 48),
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
            Visible = false,
            Padding = new Padding(8, 6, 8, 6)
        };
        _findInput = new RoundedTextBox
        {
            Location = new Point(10, 7),
            Size = new Size(236, 34),
            PlaceholderText = "Sayfada ara…"
        };
        _findInput.Inner.TextChanged += (_, _) => _ = _activeTab?.FindInPageAsync(_findInput.Text, true);
        _findInput.Inner.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                _ = _activeTab?.FindInPageAsync(_findInput.Text, !e.Shift);
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                CloseFindBar();
            }
        };
        var findPrev = new IconButton { IconType = VectorIcon.Back, Location = new Point(254, 8), Size = new Size(32, 32), IconSizePx = 13 };
        findPrev.SetTooltip("Önceki");
        findPrev.Click += (_, _) => _ = _activeTab?.FindInPageAsync(_findInput.Text, false);
        var findNext = new IconButton { IconType = VectorIcon.Forward, Location = new Point(288, 8), Size = new Size(32, 32), IconSizePx = 13 };
        findNext.SetTooltip("Sonraki");
        findNext.Click += (_, _) => _ = _activeTab?.FindInPageAsync(_findInput.Text, true);
        var findClose = new IconButton { IconType = VectorIcon.Close, Location = new Point(324, 8), Size = new Size(32, 32), IconSizePx = 12 };
        findClose.SetTooltip("Kapat (ESC)");
        findClose.Click += (_, _) => CloseFindBar();
        _findBar.Controls.AddRange(new Control[] { _findInput, findPrev, findNext, findClose });

        // Bottom Password Autofill / Save Banner
        _pwBanner = new Panel
        {
            Height = 46,
            Dock = DockStyle.Bottom,
            Visible = false,
            Padding = new Padding(14, 7, 14, 7)
        };
        _pwBannerText = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9.25f)
        };
        _pwBannerActionBtn = new ModernButton
        {
            Primary = true,
            Dock = DockStyle.Right,
            Width = 96,
            Height = 32
        };
        _pwBannerActionBtn.Click += (_, _) =>
        {
            _pwBanner.Visible = false;
            _pwBannerAction?.Invoke();
        };
        _pwDismissBtn = new IconButton
        {
            IconType = VectorIcon.Close,
            Dock = DockStyle.Right,
            Size = new Size(32, 32),
            IconSizePx = 12,
            Margin = new Padding(6, 0, 0, 0)
        };
        _pwDismissBtn.Click += (_, _) => _pwBanner.Visible = false;
        _pwBanner.Controls.Add(_pwBannerText);
        _pwBanner.Controls.Add(_pwBannerActionBtn);
        _pwBanner.Controls.Add(_pwDismissBtn);

        // Top Update Notification Banner
        _updateBanner = new Panel
        {
            Height = 42,
            Dock = DockStyle.Top,
            Visible = false,
            Padding = new Padding(14, 5, 14, 5)
        };
        _updateBannerText = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9.25f, FontStyle.Bold)
        };
        _updateDlBtn = new ModernButton
        {
            Text = "Otomatik Güncelle",
            Primary = true,
            Dock = DockStyle.Right,
            Width = 148,
            Height = 30
        };
        _updateDlBtn.Click += async (_, _) =>
        {
            var target = _updateDownloadUrl ?? _updateReleaseUrl;
            if (string.IsNullOrEmpty(target)) return;
            _updateDlBtn.Enabled = false;
            var prog = new Progress<int>(pct => _updateDlBtn.Text = $"İndiriliyor %{pct}");
            var res = await UpdateService.DownloadAndApplyUpdateAsync(target, _ctx.Storage.IsInstalledMode, prog);
            if (!res.Ok)
            {
                _updateDlBtn.Enabled = true;
                _updateDlBtn.Text = "Otomatik Güncelle";
                _ = AddTabAsync(target);
                _updateBanner.Visible = false;
            }
            else
            {
                Close();
            }
        };
        _updateNotesBtn = new ModernButton
        {
            Text = "Sürüm Notları",
            Dock = DockStyle.Right,
            Width = 114,
            Height = 30,
            Margin = new Padding(6, 0, 0, 0)
        };
        _updateNotesBtn.Click += (_, _) =>
        {
            if (!string.IsNullOrEmpty(_updateReleaseUrl))
                _ = AddTabAsync(_updateReleaseUrl);
        };
        _updateDismissBtn = new IconButton
        {
            IconType = VectorIcon.Close,
            Dock = DockStyle.Right,
            Size = new Size(30, 30),
            IconSizePx = 12,
            Margin = new Padding(6, 0, 0, 0)
        };
        _updateDismissBtn.Click += (_, _) => _updateBanner.Visible = false;

        _updateBanner.Controls.Add(_updateBannerText);
        _updateBanner.Controls.Add(_updateNotesBtn);
        _updateBanner.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 6 });
        _updateBanner.Controls.Add(_updateDlBtn);
        _updateBanner.Controls.Add(_updateDismissBtn);

        // Top 1-Click Extension Store Install Banner
        _extInstallBanner = new Panel
        {
            Height = 40,
            Dock = DockStyle.Top,
            Visible = false,
            Padding = new Padding(14, 5, 14, 5)
        };
        _extBannerText = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9.25f, FontStyle.Bold),
            UseMnemonic = false
        };
        _extInstallBtn = new ModernButton
        {
            Text = "ED Browser'a Ekle",
            Primary = true,
            Dock = DockStyle.Right,
            Width = 148,
            Height = 28
        };
        _extInstallBtn.FitWidthToText(136, 24);
        _extInstallBtn.Click += async (_, _) => await InstallDetectedStoreExtensionAsync();
        _extDismissBtn = new IconButton
        {
            IconType = VectorIcon.Close,
            Dock = DockStyle.Right,
            Size = new Size(28, 28),
            IconSizePx = 12,
            Margin = new Padding(6, 0, 0, 0)
        };
        _extDismissBtn.Click += (_, _) =>
        {
            if (ExtensionService.TryExtractStoreExtension(_detectedExtUrl, out _, out var extId))
                _dismissedExtId = extId;
            _extInstallBanner.Visible = false;
        };
        _extInstallBanner.Controls.Add(_extBannerText);
        _extInstallBanner.Controls.Add(_extInstallBtn);
        _extInstallBanner.Controls.Add(_extDismissBtn);

        // Top Page Translation Banner
        _translateBanner = new Panel
        {
            Height = 40,
            Dock = DockStyle.Top,
            Visible = false,
            Padding = new Padding(14, 5, 14, 5)
        };
        _translateBannerText = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9.25f, FontStyle.Bold),
            UseMnemonic = false
        };
        _translateRestoreBtn = new ModernButton
        {
            Text = "Orijinali Göster",
            Primary = true,
            Dock = DockStyle.Right,
            Width = 132,
            Height = 28
        };
        _translateRestoreBtn.FitWidthToText(120, 22);
        _translateRestoreBtn.Click += async (_, _) => await RestoreActiveTabTranslationAsync();

        _translateLangBtn = new ModernButton
        {
            Text = "Dil Değiştir ▾",
            Dock = DockStyle.Right,
            Width = 114,
            Height = 28,
            Margin = new Padding(0, 0, 6, 0)
        };
        _translateLangBtn.FitWidthToText(104, 22);
        _translateLangBtn.Click += (_, _) => ShowTranslateLanguageMenu(_translateLangBtn);

        _translateDismissBtn = new IconButton
        {
            IconType = VectorIcon.Close,
            Dock = DockStyle.Right,
            Size = new Size(28, 28),
            IconSizePx = 12,
            Margin = new Padding(6, 0, 0, 0)
        };
        _translateDismissBtn.Click += (_, _) =>
        {
            _translateBannerDismissed = true;
            _translateBanner.Visible = false;
        };

        _translateBanner.Controls.Add(_translateBannerText);
        _translateBanner.Controls.Add(_translateLangBtn);
        _translateBanner.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 6 });
        _translateBanner.Controls.Add(_translateRestoreBtn);
        _translateBanner.Controls.Add(_translateDismissBtn);

        // Mobile Emulation Top Banner (1-click device switch & exit to Desktop)
        _mobileBanner = new Panel
        {
            Dock = DockStyle.Top,
            Height = 38,
            Visible = false,
            Padding = new Padding(14, 5, 14, 5)
        };
        _mobileBannerText = new Label
        {
            Dock = DockStyle.Fill,
            Text = "Telefon Modu Aktif",
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };
        _mobileExitBtn = new ModernButton
        {
            Text = "Masaüstüne Dön",
            Primary = true,
            Dock = DockStyle.Right,
            Width = 136,
            Height = 28
        };
        _mobileExitBtn.FitWidthToText(124, 22);
        _mobileExitBtn.Click += async (_, _) => await ApplyMobileProfileAsync(null);

        _mobileDeviceBtn = new ModernButton
        {
            Text = "Cihaz Değiştir ▾",
            Dock = DockStyle.Right,
            Width = 122,
            Height = 28
        };
        _mobileDeviceBtn.FitWidthToText(110, 22);
        _mobileDeviceBtn.Click += (_, _) =>
        {
            var m = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_palette), ShowImageMargin = false, Padding = new Padding(4) };
            foreach (var pr in MobileDeviceProfile.AllPresets)
            {
                var p = pr;
                bool cur = _activeTab?.ActiveMobileProfile?.Id == p.Id;
                m.Items.Add(cur ? $"✓ {p.DisplayName}" : p.DisplayName, null, (_, _) => _ = ApplyMobileProfileAsync(p));
            }
            var r = _mobileDeviceBtn.RectangleToScreen(_mobileDeviceBtn.ClientRectangle);
            m.Show(new Point(r.Left, r.Bottom + 4));
        };

        _mobileBanner.Controls.Add(_mobileBannerText);
        _mobileBanner.Controls.Add(_mobileDeviceBtn);
        _mobileBanner.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 6 });
        _mobileBanner.Controls.Add(_mobileExitBtn);

        // Non-blocking Active TV Cast Top Banner
        _castBanner = new Panel
        {
            Dock = DockStyle.Top,
            Height = 36,
            Visible = false,
            Padding = new Padding(14, 4, 14, 4)
        };
        _castBannerText = new Label
        {
            Dock = DockStyle.Fill,
            Text = "TV Yayını Aktif",
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };
        _castStopBtn = new ModernButton
        {
            Text = "⏹ Yayını Durdur",
            Primary = true,
            Dock = DockStyle.Right,
            Width = 132,
            Height = 28
        };
        _castStopBtn.FitWidthToText(120, 22);
        _castStopBtn.Click += async (_, _) =>
        {
            if (_activeCastDialog is { IsDisposed: false })
                await _activeCastDialog.StopActiveCastAsync();
        };
        _castManageBtn = new ModernButton
        {
            Text = "Yayın Kontrolleri",
            Dock = DockStyle.Right,
            Width = 124,
            Height = 28
        };
        _castManageBtn.FitWidthToText(114, 22);
        _castManageBtn.Click += (_, _) => _ = ShowCastToTvDialogAsync();

        _castBanner.Controls.Add(_castBannerText);
        _castBanner.Controls.Add(_castManageBtn);
        _castBanner.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 6 });
        _castBanner.Controls.Add(_castStopBtn);

        // BrowseHere-Style Right-Side Detected Video Drawer (Same-Window Inline Player)
        _streamDrawer = new Panel
        {
            Dock = DockStyle.Right,
            Width = 290,
            Visible = false,
            Padding = new Padding(10, 10, 10, 10)
        };
        var sdHeader = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Color.Transparent };
        _streamDrawerTitle = new Label
        {
            Dock = DockStyle.Fill,
            Text = "🎬 Yakalanan Videolar",
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };
        var sdScanBtn = new ModernButton { Text = "🔄", Dock = DockStyle.Right, Width = 30, Height = 28 };
        sdScanBtn.Click += async (_, _) =>
        {
            if (_activeTab is not null)
            {
                await _activeTab.DetectPageVideoUrlsAsync();
                await RefreshStreamDrawerCardsAsync();
            }
        };
        var sdCloseBtn = new ModernButton { Text = "✕", Dock = DockStyle.Right, Width = 30, Height = 28 };
        sdCloseBtn.Click += (_, _) =>
        {
            _streamDrawerPinnedByUser = false;
            _dismissedStreamBannerUrl = _activeTab?.Url ?? string.Empty;
            _streamDrawer.Visible = false;
        };
        sdHeader.Controls.Add(_streamDrawerTitle);
        sdHeader.Controls.Add(sdScanBtn);
        sdHeader.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 4 });
        sdHeader.Controls.Add(sdCloseBtn);

        _streamDrawerList = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(0, 6, 0, 6)
        };

        var sdFooter = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Color.Transparent, Padding = new Padding(0, 6, 0, 0) };
        var sdManualLbl = new Label
        {
            Dock = DockStyle.Top,
            Height = 18,
            Text = "Manuel M3U8 / MP4 adresi:",
            Font = new Font("Segoe UI", 7.75f),
            ForeColor = _palette.TextMuted,
            UseMnemonic = false
        };
        var sdManualRow = new Panel { Dock = DockStyle.Bottom, Height = 32, BackColor = Color.Transparent };
        _streamManualUrlBox = new TextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 8.5f),
            PlaceholderText = "https://.../video.m3u8 veya .mp4"
        };
        var sdManualPlay = new ModernButton { Text = "▶", Primary = true, Dock = DockStyle.Right, Width = 36, Height = 28 };
        sdManualPlay.Click += (_, _) =>
        {
            var u = _streamManualUrlBox.Text.Trim();
            if (u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                _ = PlayStreamDirectAsync(u, inNewTab: false);
        };
        _streamManualUrlBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                var u = _streamManualUrlBox.Text.Trim();
                if (u.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                    _ = PlayStreamDirectAsync(u, inNewTab: false);
            }
        };
        sdManualRow.Controls.Add(_streamManualUrlBox);
        sdManualRow.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 4 });
        sdManualRow.Controls.Add(sdManualPlay);
        sdFooter.Controls.Add(sdManualLbl);
        sdFooter.Controls.Add(sdManualRow);

        _streamHideShortAdsChk = new CheckBox
        {
            Dock = DockStyle.Top,
            Height = 24,
            Checked = true,
            Text = "Reklam videolarını gizle (< 2 dk)",
            Font = new Font("Segoe UI", 8f),
            BackColor = Color.Transparent,
            UseMnemonic = false
        };
        _streamHideShortAdsChk.CheckedChanged += (_, _) => _ = RefreshStreamDrawerCardsAsync();

        _streamDrawer.Controls.Add(_streamDrawerList);
        _streamDrawer.Controls.Add(sdFooter);
        _streamDrawer.Controls.Add(_streamHideShortAdsChk);
        _streamDrawer.Controls.Add(sdHeader);

        // Optional Opera/Yandex-Style Left Quick-Access Sidebar
        _leftSidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 42,
            Visible = _ctx.Settings.ShowLeftSidebar,
            Padding = new Padding(5, 8, 5, 8)
        };
        _leftSidebar.Paint += (_, e) =>
        {
            using var pen = new Pen(_palette.Border, 1f);
            e.Graphics.DrawLine(pen, _leftSidebar.Width - 1, 0, _leftSidebar.Width - 1, _leftSidebar.Height);
        };
        var sideStack = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = new Padding(0)
        };
        IconButton MakeSideBtn(VectorIcon ic, string tip, EventHandler onClick)
        {
            var sb = new IconButton { IconType = ic, Size = new Size(32, 32), IconSizePx = 15, CornerRadius = 8, Margin = new Padding(0, 0, 0, 6) };
            sb.SetTooltip(tip);
            sb.Click += onClick;
            _sidebarButtons.Add(sb);
            return sb;
        }
        sideStack.Controls.AddRange(new Control[]
        {
            MakeSideBtn(VectorIcon.Bookmark, "Yer İmleri (Ctrl+Shift+O)", (_, _) => _sidePanel.Toggle("bm")),
            MakeSideBtn(VectorIcon.History, "Geçmiş (Ctrl+H)", (_, _) => _sidePanel.Toggle("hist")),
            MakeSideBtn(VectorIcon.Download, "İndirilenler (Ctrl+Shift+J)", (_, _) => _sidePanel.Toggle("dl")),
            MakeSideBtn(VectorIcon.Puzzle, "Eklentiler ve Mağaza (Ctrl+Shift+E)", (_, _) => OpenExtensionsDialog()),
            MakeSideBtn(VectorIcon.Key, "Şifre Yöneticisi", (_, _) => OpenPasswordManager()),
            MakeSideBtn(VectorIcon.Camera, "Ekran Görüntüsü Al (Ctrl+Shift+S)", (_, _) => ShowScreenshotMenu()),
            MakeSideBtn(VectorIcon.Terminal, "Geliştirici Araçları (F12)", (_, _) => _ = ToggleDevToolsAsync()),
            MakeSideBtn(VectorIcon.Settings, "Ayarlar (Ctrl+,)", (_, _) => OpenSettings())
        });
        _leftSidebar.Controls.Add(sideStack);

        Controls.Add(_contentHost);
        Controls.Add(_splitSplitter);
        Controls.Add(_splitPane);
        Controls.Add(_verticalTabBar);
        Controls.Add(_leftSidebar);
        Controls.Add(_devToolsSplitter);
        Controls.Add(_devToolsPanel);
        Controls.Add(_sidePanel);
        Controls.Add(_pwBanner);
        Controls.Add(_streamDrawer);
        Controls.Add(_castBanner);
        Controls.Add(_mobileBanner);
        Controls.Add(_translateBanner);
        Controls.Add(_extInstallBanner);
        Controls.Add(_updateBanner);
        Controls.Add(_bookmarkBar);
        Controls.Add(_toolbarPanel);
        Controls.Add(_tabBar);

        _contentHost.Controls.Add(_findBar);
        _contentHost.Resize += (_, _) =>
        {
            _findBar.Location = new Point(
                Math.Max(8, _contentHost.ClientSize.Width - _findBar.Width - 14),
                Math.Max(8, _contentHost.ClientSize.Height - _findBar.Height - 10));
        };

        ApplyTheme();
        RenderBookmarksBar();
        RefreshPinnedExtensionsStrip();
        LayoutOmniboxText();

        _memoryTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        _memoryTimer.Tick += async (_, _) => await OnMemoryTimerTickAsync();
        _memoryTimer.Start();

        _ctx.VpnRouter.FailoverServerPromoted += OnVpnFailoverPromoted;
        _ctx.VpnRouter.PoolExhausted += OnVpnPoolExhausted;

        Shown += async (_, _) =>
        {
            RenderBookmarksBar();
            if (skipInitialNavigate)
            {
                await AddTabAsync(null);
            }
            else if (!_incognito && string.IsNullOrWhiteSpace(initialUrl) && _ctx.Settings.RestoreSessionOnStartup)
            {
                bool restored = await RestorePreviousSessionAsync();
                if (!restored)
                    await AddTabAsync(_ctx.Settings.HomePage);
            }
            else
            {
                var startUrl = !string.IsNullOrWhiteSpace(initialUrl)
                    ? initialUrl
                    : _ctx.Settings.HomePage;
                await AddTabAsync(startUrl);
            }
            RefreshMemoryBadge();
            if (!_incognito && !skipInitialNavigate && _ctx.Settings.CheckUpdatesOnStartup)
                _ = CheckUpdatesSilentlyAsync();
        };

        FormClosing += (_, _) => CleanupOnExit();
    }

    private void LayoutOmniboxText()
    {
        int left = _vpnBtn.Right + 6;
        int right = Math.Min(_translateBtn.Left, _readerBtn.Left) - 4;
        int h = _urlBox.PreferredHeight;
        _urlBox.Location = new Point(left, Math.Max(2, (_omnibox.Height - h) / 2));
        _urlBox.Width = Math.Max(60, right - left);
    }

    private IconButton MakeNavBtn(VectorIcon icon, string tip, EventHandler onClick)
    {
        var b = new IconButton
        {
            IconType = icon,
            Size = new Size(32, 32),
            IconSizePx = 15,
            Margin = new Padding(1, 0, 1, 0)
        };
        b.SetTooltip(tip);
        b.Click += onClick;
        _toolbarButtons.Add(b);
        return b;
    }

    private IconButton MakeToolBtn(VectorIcon icon, string tip, EventHandler onClick)
    {
        var b = new IconButton
        {
            IconType = icon,
            Size = new Size(32, 32),
            IconSizePx = 15,
            Margin = new Padding(2, 0, 2, 0)
        };
        b.SetTooltip(tip);
        b.Click += onClick;
        _toolbarButtons.Add(b);
        return b;
    }

    private void BuildAddressBarContextMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_palette), ShowImageMargin = false, Padding = new Padding(4) };
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            bool hasSel = _urlBox.SelectionLength > 0;
            if (hasSel)
            {
                menu.Items.Add("Kes", null, (_, _) => _urlBox.Cut());
                menu.Items.Add("Kopyala", null, (_, _) => _urlBox.Copy());
                menu.Items.Add(new ToolStripSeparator());
            }
            menu.Items.Add("Yapıştır", null, (_, _) => _urlBox.Paste());
            menu.Items.Add("Yapıştır ve Git", null, (_, _) =>
            {
                var txt = Clipboard.GetText().Trim();
                if (!string.IsNullOrEmpty(txt))
                    _ = NavigateActiveAsync(txt);
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Tümünü Seç", null, (_, _) => { _urlBox.Focus(); _urlBox.SelectAll(); });
            menu.Items.Add("Temizle", null, (_, _) => { _urlBox.Clear(); _urlBox.Focus(); });
        };
        _urlBox.ContextMenuStrip = menu;
    }

    private void ShowMoreMenu()
    {
        if (_activeAppMenu is { IsDisposed: false, Visible: true })
        {
            _activeAppMenu.SafeClose();
            _activeAppMenu = null;
            return;
        }

        var btnScreen = _moreBtn.RectangleToScreen(_moreBtn.ClientRectangle);
        var anchor = new Point(btnScreen.Right, btnScreen.Bottom + 6);
        var snap = MemoryManagerService.CaptureProcessTreeSnapshot();
        var state = BuildAppMenuState(snap.TotalWorkingSetBytes / (1024 * 1024));

        var popup = new AppMenuPopup(this, state, _palette, anchor);
        popup.FormClosed += (_, _) =>
        {
            if (_activeAppMenu == popup)
                _activeAppMenu = null;
        };
        _activeAppMenu = popup;
        popup.Show(this);
    }

    private AppMenuState BuildAppMenuState(long totalRamMb) => new()
    {
        Version = _ctx.Settings.Version,
        TotalRamMb = totalRamMb,
        IsDarkTheme = _incognito || _ctx.Settings.Theme == BrowserTheme.Dark,
        AdBlockEnabled = _ctx.Settings.AdBlockEnabled,
        ShowBookmarkBar = _ctx.Settings.ShowBookmarkBar,
        ShowLeftSidebar = _ctx.Settings.ShowLeftSidebar,
        UseVerticalTabs = _ctx.Settings.UseVerticalTabs,
        IsSplitViewActive = _splitPane.Visible,
        IsActiveTabPinned = _activeTab?.IsPinned ?? false,
        IsActiveTabMuted = _activeTab?.IsMuted ?? false,
        CanReopenClosedTab = _closedTabUrls.Count > 0,
        HasNavigatedTab = _activeTab?.HasNavigated ?? false,
        IsPageTranslated = _activeTab?.IsTranslated ?? false,
        IsCurrentSiteForceDark = IsHostForceDark(TryGetHost(_activeTab?.Url)),
        IsMobileModeActive = _activeTab?.IsMobileEmulationActive ?? false,
        ZoomPercent = (int)Math.Round((_activeTab?.ZoomFactor ?? 1.0) * 100),
        IsFullscreen = _isFullscreen,
        NewTab = () => _ = AddTabAsync(),
        NewWindow = () => OpenNewWindow(),
        NewIncognito = () => OpenIncognitoWindow(),
        ReopenClosedTab = () => _ = ReopenClosedTabAsync(),
        TogglePinTab = TogglePinActiveTab,
        ToggleMuteTab = () => _activeTab?.ToggleMute(),
        DuplicateTab = () => _ = AddTabAsync(_activeTab?.Url),
        OpenBookmarks = () => _sidePanel.Toggle("bm"),
        OpenBookmarkManager = OpenBookmarkManager,
        ToggleBookmarkBar = ToggleBookmarkBarVisibility,
        ToggleLeftSidebar = ToggleLeftSidebarVisibility,
        ToggleVerticalTabs = ToggleVerticalTabs,
        ToggleSplitView = () => _ = ToggleSplitViewAsync(),
        ToggleReaderMode = () => { if (_activeTab is not null) _ = _activeTab.ToggleReaderModeAsync(); },
        TranslatePage = () =>
        {
            if (_activeTab is null) return;
            if (_activeTab.IsTranslated) _ = RestoreActiveTabTranslationAsync();
            else _ = TranslateActiveTabAsync("tr");
        },
        OpenTaskManager = OpenTaskManager,
        OpenProfiles = ShowProfileMenu,
        OpenHistory = () => _sidePanel.Toggle("hist"),
        OpenDownloads = () => _sidePanel.Toggle("dl"),
        OpenExtensions = OpenExtensionsDialog,
        OpenPasswords = OpenPasswordManager,
        ZoomOut = () => ChangeZoom(-0.10),
        ZoomReset = ResetZoom,
        ZoomIn = () => ChangeZoom(0.10),
        ToggleFullscreen = ToggleFullscreen,
        FindInPage = ToggleFindBar,
        SavePageAs = () => _ = SaveActivePageAsAsync(),
        PrintPage = () => _activeTab?.PrintPage(),
        PrintToPdf = () => _ = SaveActivePageAsPdfAsync(),
        ExportMarkdown = () => _ = ExportActiveArticleMarkdownAsync(),
        ShowQrCode = ShowQrCodeDialog,
        OpenCastToTv = () => _ = ShowCastToTvDialogAsync(),
        OpenDirectPlayer = () => _ = ShowDirectStreamPlayerAsync(),
        OpenMediaBoost = ShowMediaBoostDialog,
        ToggleForceDarkSite = () => _ = ToggleForceDarkCurrentSiteAsync(),
        ToggleMobileMode = () => _ = ToggleMobileModeQuickAsync(),
        OpenCommandPalette = ShowCommandPalette,
        OpenPageWatcher = OpenPageWatcherDialog,
        ViewPageSource = () => _ = ViewPageSourceAsync(),
        TakeScreenshot = ShowScreenshotMenu,
        ClearBrowsingData = OpenClearBrowsingDataDialog,
        OpenVpnPopup = ShowVpnPrivacyPopup,
        OptimizeRam = () => _ = OptimizeRamNowAsync(),
        ImportData = OpenImportDialog,
        ToggleDevTools = () => _ = ToggleDevToolsAsync(),
        ToggleTheme = ToggleThemeQuick,
        ToggleAdBlock = ToggleAdBlockQuick,
        OpenSettings = OpenSettings,
        CheckUpdates = () => _ = CheckUpdatesInteractiveAsync(),
        ExitApp = Close
    };

    private void SafeUiInvoke(Action action)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        try
        {
            if (InvokeRequired)
                BeginInvoke(() => { if (!IsDisposed && !Disposing) action(); });
            else
                action();
        }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException) { }
    }

    private void WireBrowserTabEvents(BrowserTab tab)
    {
        tab.StateChanged += t => SafeUiInvoke(() => OnTabStateChanged(t));
        tab.FullscreenRequested += (t, enterFs) => SafeUiInvoke(() =>
        {
            if (t == _activeTab)
                SetVideoFullscreen(enterFs);
        });
        tab.MediaStreamDetected += (t, streamUrl) => SafeUiInvoke(() => OnTabMediaStreamDetected(t, streamUrl));
        tab.OpenNewTabRequested += (_t, u) => SafeUiInvoke(() => { _ = AddTabAsync(u); });
        tab.UrlNavigated += (t, u) => SafeUiInvoke(() => { _ = CheckPasswordFillAsync(t, u); });
        tab.DownloadStarted += (_, _) => SafeUiInvoke(() => _sidePanel.RefreshIfOpen("dl"));
        tab.DownloadUpdated += (_, _) => SafeUiInvoke(() => _sidePanel.RefreshIfOpen("dl"));
        tab.DownloadCompleted += (_, rec) => SafeUiInvoke(() => OnDownloadCompleted(rec));
        tab.PasswordOfferRequested += (_, payload) => SafeUiInvoke(() => ShowPasswordSaveOffer(payload));
        tab.StoreInstallRequested += storeUrl => SafeUiInvoke(() => { _ = HandleStorePageInstallClickAsync(storeUrl); });
        tab.OpenInNewWindowRequested += u => SafeUiInvoke(() => OpenNewWindow(u));
        tab.OpenInIncognitoRequested += u => SafeUiInvoke(() => OpenIncognitoWindow(u));
        tab.BookmarkUrlRequested += (title, u) => SafeUiInvoke(() => BookmarkExplicitUrl(title, u));
        tab.SavePageRequested += () => SafeUiInvoke(() => { _ = SaveActivePageAsAsync(); });
        tab.PrintRequested += () => SafeUiInvoke(() => _activeTab?.PrintPage());
        tab.PrintToPdfRequested += () => SafeUiInvoke(() => { _ = SaveActivePageAsPdfAsync(); });
        tab.ScreenshotRequested += () => SafeUiInvoke(ShowScreenshotMenu);
        tab.ReaderModeRequested += () => SafeUiInvoke(() => { if (_activeTab is not null) _ = _activeTab.ToggleReaderModeAsync(); });
        tab.QrCodeRequested += () => SafeUiInvoke(ShowQrCodeDialog);
        tab.ExportMarkdownRequested += () => SafeUiInvoke(() => { _ = ExportActiveArticleMarkdownAsync(); });
        tab.ToggleMobileModeRequested += () => SafeUiInvoke(() => { _ = ToggleMobileModeQuickAsync(); });
        tab.CastToTvRequested += () => SafeUiInvoke(() => { _ = ShowCastToTvDialogAsync(); });
        tab.TranslatePageRequested += lang => SafeUiInvoke(() => { _ = TranslateActiveTabAsync(lang); });
        tab.RestoreOriginalLanguageRequested += () => SafeUiInvoke(() => { _ = RestoreActiveTabTranslationAsync(); });
        tab.TranslateSelectionRequested += (txt, lang) => SafeUiInvoke(() => { if (_activeTab is not null) _ = _activeTab.ShowSelectionTranslationPopupAsync(txt, lang); });
        tab.AcceleratorForwarded += combo => SafeUiInvoke(() => HandleShortcut(combo));
        tab.FindRequested += () => SafeUiInvoke(ToggleFindBar);
        tab.BookmarkRequested += () => SafeUiInvoke(ToggleCurrentBookmark);
        tab.ZoomChanged += (t, _) => SafeUiInvoke(() => { if (t == _activeTab) SyncZoomBadge(); });
        tab.InspectRequested += (x, y) => SafeUiInvoke(() => { _ = InspectElementInDevToolsAsync(x, y); });
        tab.ViewSourceRequested += () => SafeUiInvoke(() => { _ = ViewPageSourceAsync(); });
        tab.DevToolsElementPicked += json => SafeUiInvoke(() => { _ = HandleDevToolsElementPickedAsync(json); });
    }

    // ── TAB MANAGEMENT ──────────────────────────────────────────────────────────
    public async Task AddTabAsync(string? url = null)
    {
        var tab = new BrowserTab(_ctx, _contentHost, _incognito, _incognitoDir);
        WireBrowserTabEvents(tab);

        _tabs.Add(tab);
        await SwitchToTabAsync(tab);

        if (!string.IsNullOrWhiteSpace(url))
        {
            _newTabPanel.Visible = false;
            await tab.NavigateAsync(_ctx.NormalizeUrlOrSearch(url));
        }
        else
        {
            _newTabPanel.FocusSearch();
        }
    }

    private async Task SwitchToTabAsync(BrowserTab tab)
    {
        if (_activeTab is not null && _activeTab != tab)
            _activeTab.Deactivate();

        _activeTab = tab;
        _pwBanner.Visible = false;

        if (tab.HasNavigated)
        {
            _newTabPanel.Visible = false;
            await tab.ActivateAsync();
        }
        else
        {
            _newTabPanel.Visible = true;
            _newTabPanel.BringToFront();
            _newTabPanel.FocusSearch();
        }

        _findBar.BringToFront();
        RenderTabs();
        SyncAddressBar();
        SyncNavButtons();
        SyncBookmarkStar();
        SyncZoomBadge();
        UpdateAdShieldBadge();
        UpdateExtensionStoreBanner();
        UpdateTranslateUi();
        if (_devToolsPanel.Visible)
            await _devToolsPanel.AttachToTabAsync(tab);
    }

    private async Task CloseTabAsync(BrowserTab tab)
    {
        int idx = _tabs.IndexOf(tab);
        if (idx < 0) return;

        if (!_incognito && tab.HasNavigated && !string.IsNullOrWhiteSpace(tab.Url))
            _closedTabUrls.Push(tab.Url);

        _tabs.RemoveAt(idx);
        tab.Dispose();

        if (_tabs.Count == 0)
        {
            await AddTabAsync();
            return;
        }

        if (_activeTab == tab)
        {
            var next = _tabs[Math.Min(idx, _tabs.Count - 1)];
            await SwitchToTabAsync(next);
        }
        else
        {
            RenderTabs();
        }
    }

    private void OnTabStateChanged(BrowserTab tab)
    {
        RenderTabs();
        if (tab == _activeTab)
        {
            SyncAddressBar();
            SyncNavButtons();
            SyncBookmarkStar();
            UpdateAdShieldBadge();
            UpdateExtensionStoreBanner();
            UpdateTranslateUi();
            UpdateStreamBannerForActiveTab();
        }
    }

    private void RenderTabs()
    {
        var items = _tabs.Select(t => new ModernTabItem
        {
            Id = t.Id,
            Title = string.IsNullOrWhiteSpace(t.Title) ? "Yeni Sekme" : t.Title,
            Active = t == _activeTab,
            Loading = t.IsLoading,
            Sleeping = t.IsSleeping,
            DeepUnloaded = t.IsDeepUnloaded,
            Pinned = t.IsPinned,
            PlayingAudio = t.IsPlayingAudio,
            Muted = t.IsMuted,
            GroupName = t.GroupName,
            GroupColor = t.GroupColor,
            Favicon = string.IsNullOrEmpty(t.Url) ? null : _ctx.Favicons.GetCached(t.Url)
        }).ToList();

        _tabBar.SetTabs(items);
        _verticalTabBar.SetTabs(items);
        UpdateMediaBadge();
    }

    private void ShowTabContextMenu(BrowserTab tab, Point screenPos)
    {
        var menu = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_palette), ShowImageMargin = false, Padding = new Padding(4) };
        menu.Items.Add("Yeni Sekme", null, (_, _) => _ = AddTabAsync());
        menu.Items.Add(tab.IsPinned ? "Sabitlemeyi Kaldır" : "Sekmeyi Sabitle", null, (_, _) =>
        {
            tab.IsPinned = !tab.IsPinned;
            ReorderPinnedTabs();
        });

        var grpSub = new ToolStripMenuItem("Sekme Grubu");
        var presetGroups = new (string Name, Color Color)[]
        {
            ("İş", Color.FromArgb(56, 189, 248)),
            ("Araştırma", Color.FromArgb(168, 85, 247)),
            ("Alışveriş", Color.FromArgb(16, 185, 129)),
            ("Eğlence", Color.FromArgb(245, 158, 11)),
            ("Önemli", Color.FromArgb(239, 68, 68))
        };
        foreach (var pg in presetGroups)
        {
            var gItem = pg;
            grpSub.DropDownItems.Add(gItem.Name, null, (_, _) =>
            {
                tab.GroupName = gItem.Name;
                tab.GroupColor = gItem.Color;
                RenderTabs();
            });
        }
        grpSub.DropDownItems.Add("Özel Grup Adı…", null, (_, _) =>
        {
            var name = PromptDialog.Show(this, "Sekme Grubu", "Grup adı:", tab.GroupName, _palette);
            if (!string.IsNullOrWhiteSpace(name))
            {
                tab.GroupName = name.Trim();
                if (tab.GroupColor.IsEmpty) tab.GroupColor = _palette.Accent;
                RenderTabs();
            }
        });
        if (!string.IsNullOrEmpty(tab.GroupName))
        {
            grpSub.DropDownItems.Add(new ToolStripSeparator());
            grpSub.DropDownItems.Add("Gruptan Çıkar", null, (_, _) =>
            {
                tab.GroupName = "";
                tab.GroupColor = Color.Empty;
                RenderTabs();
            });
        }
        menu.Items.Add(grpSub);

        if (tab.HasNavigated)
        {
            menu.Items.Add(tab.IsMuted ? "Sekme Sesini Aç" : "Sekme Sesini Kapat", null, (_, _) => tab.ToggleMute());
        }
        if (tab != _activeTab && tab.HasNavigated)
        {
            menu.Items.Add(tab.IsSleeping ? "Sekmeyi Uyandır" : "Sekmeyi Uyut (RAM Tasarrufu)", null, async (_, _) =>
            {
                if (tab.IsSleeping) await SwitchToTabAsync(tab);
                else { await tab.TrySleepAsync(); RefreshMemoryBadge(); }
            });
        }
        menu.Items.Add("Sekmeyi Çoğalt", null, (_, _) => _ = AddTabAsync(tab.Url));
        menu.Items.Add("Diğer Sekmeleri Kapat", null, async (_, _) =>
        {
            foreach (var other in _tabs.Where(t => t != tab && !t.IsPinned).ToList())
                await CloseTabAsync(other);
        });
        if (!tab.IsPinned)
            menu.Items.Add("Sekmeyi Kapat", null, (_, _) => _ = CloseTabAsync(tab));
        menu.Show(screenPos);
    }

    private void ReorderPinnedTabs()
    {
        var pinned = _tabs.Where(t => t.IsPinned).ToList();
        var normal = _tabs.Where(t => !t.IsPinned).ToList();
        _tabs.Clear();
        _tabs.AddRange(pinned);
        _tabs.AddRange(normal);
        RenderTabs();
    }

    // ── NAVIGATION & TOOLBAR SYNC ───────────────────────────────────────────────
    private async Task NavigateActiveAsync(string input)
    {
        if (_activeTab is null) return;
        var target = _ctx.NormalizeUrlOrSearch(input);
        if (string.IsNullOrEmpty(target)) return;

        _newTabPanel.Visible = false;
        _pwBanner.Visible = false;
        await _activeTab.NavigateAsync(target);
        SyncAddressBar();
    }

    private void SyncAddressBar()
    {
        if (_activeTab is null) return;
        var displayUrl = !string.IsNullOrEmpty(_activeTab.DisplayUrlOverride)
            ? _activeTab.DisplayUrlOverride
            : _activeTab.Url;
        if (!_urlBox.Focused)
        {
            _suppressAutocomplete = true;
            _urlBox.Text = displayUrl;
            _suppressAutocomplete = false;
        }

        var u = displayUrl;
        if (u.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            _secBtn.IconType = VectorIcon.Lock;
            _secBtn.IconColor = _palette.Green;
        }
        else if (u.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            _secBtn.IconType = VectorIcon.Warning;
            _secBtn.IconColor = Color.FromArgb(245, 158, 11);
        }
        else
        {
            _secBtn.IconType = VectorIcon.Globe;
            _secBtn.IconColor = _palette.TextMuted;
        }
    }

    private void SyncNavButtons()
    {
        _btnBack.Enabled = _activeTab?.CanGoBack ?? false;
        _btnFwd.Enabled = _activeTab?.CanGoForward ?? false;
        _btnReload.IconType = (_activeTab?.IsLoading ?? false) ? VectorIcon.Stop : VectorIcon.Reload;
    }

    private void UpdateAdShieldBadge()
    {
        var curHost = TryGetHost(_activeTab?.Url);
        bool sitePaused = !string.IsNullOrEmpty(curHost) &&
                          _ctx.Settings.AdBlockWhitelistHosts.Contains(curHost, StringComparer.OrdinalIgnoreCase);
        bool enabled = _ctx.Settings.AdBlockEnabled && !sitePaused;
        _adShieldBtn.IconColor = sitePaused
            ? Color.FromArgb(245, 158, 11)
            : (enabled ? _palette.Green : _palette.TextMuted);
        _adShieldBtn.SetTooltip(sitePaused
            ? $"Reklam Engelleyici bu sitede duraklatıldı ({curHost})"
            : enabled
                ? $"Reklam Engelleyici Aktif ({_ctx.AdBlocker.TotalRuleCount:N0} kural • Bu sekme: {_activeTab?.BlockedOnTab ?? 0}) — Tıkla kapat"
                : "Reklam Engelleyici Kapalı — Tıkla aç");
        UpdateVpnBadge();
    }

    private void UpdateVpnBadge()
    {
        var s = _ctx.Settings;
        if (s.VpnEnabled)
        {
            _vpnBtn.LabelText = s.ProxyMode switch
            {
                ProxyMode.CloudflareWarp => "WARP ✓",
                ProxyMode.Tor => "TOR ✓",
                ProxyMode.Custom => "PROXY ✓",
                _ => "VPN ✓"
            };
            _vpnBtn.NormalBg = Color.FromArgb(38, _palette.Green);
            _vpnBtn.HoverBg = _palette.HoverBg;
            _vpnBtn.IconColor = _palette.Green;
            _vpnBtn.BorderColor = _palette.Green;
            _vpnBtn.SetTooltip($"Aktif Tünel: {s.ProxyMode} • DoH: {s.DohProvider}\nYönetmek için tıkla");
            return;
        }

        if (s.DohProvider != DohProvider.Off)
        {
            _vpnBtn.LabelText = s.DohProvider switch
            {
                DohProvider.Cloudflare => "1.1.1.1",
                DohProvider.AdGuard => "AdGuard",
                DohProvider.Quad9 => "Quad9",
                DohProvider.Google => "8.8.8.8",
                _ => "DNS"
            };
            _vpnBtn.NormalBg = Color.FromArgb(32, _palette.Accent);
            _vpnBtn.HoverBg = _palette.HoverBg;
            _vpnBtn.IconColor = _palette.Accent;
            _vpnBtn.BorderColor = _palette.Accent;
            _vpnBtn.SetTooltip($"Özel DNS Aktif ({_vpnBtn.LabelText} • Şifreli DoH)\nDoğrudan hızlı bağlantı • Değiştirmek için tıkla");
            return;
        }

        _vpnBtn.LabelText = "DNS";
        _vpnBtn.NormalBg = _palette.ElevatedBg;
        _vpnBtn.HoverBg = _palette.HoverBg;
        _vpnBtn.IconColor = _palette.TextMuted;
        _vpnBtn.BorderColor = _palette.Border;
        _vpnBtn.SetTooltip("Özel DNS Kapalı (Sistem DNS)\n1.1.1.1 Özel DNS açmak için tıkla");
    }

    private void ShowVpnPrivacyPopup()
    {
        if (_activeVpnPopup is { IsDisposed: false, Visible: true })
        {
            _activeVpnPopup.SafeClose();
            _activeVpnPopup = null;
            return;
        }

        var btnRect = _vpnBtn.RectangleToScreen(_vpnBtn.ClientRectangle);
        var anchor = new Point(btnRect.Left, btnRect.Bottom + 6);
        var popup = new VpnPrivacyPopup(
            this,
            _ctx,
            _palette,
            anchor,
            () => UpdateAdShieldBadge(),
            RestartBrowserForNetworkChange,
            url => _ = AddTabAsync(url));
        popup.FormClosed += (_, _) =>
        {
            if (_activeVpnPopup == popup)
                _activeVpnPopup = null;
            UpdateVpnBadge();
        };
        _activeVpnPopup = popup;
        popup.Show(this);
    }

    private void RestartBrowserForNetworkChange()
    {
        try
        {
            _ctx.SaveAll();
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe)
                {
                    Arguments = $"--wait-pid {Environment.ProcessId}",
                    WorkingDirectory = AppContext.BaseDirectory,
                    UseShellExecute = true
                });
            }
            Close();
        }
        catch { }
    }

    // ── BOOKMARKS ───────────────────────────────────────────────────────────────
    private void SyncBookmarkStar()
    {
        var url = _activeTab?.Url ?? "";
        bool has = !string.IsNullOrEmpty(url) && ContainsBookmarkUrl(_ctx.Bookmarks, url);
        _bmStarBtn.IconType = has ? VectorIcon.StarFilled : VectorIcon.Star;
        _bmStarBtn.IconColor = has ? Color.FromArgb(250, 204, 21) : _palette.TextMuted;
    }

    private static bool ContainsBookmarkUrl(List<BookmarkItem> items, string url) =>
        items.Any(i => i.IsFolder
            ? ContainsBookmarkUrl(i.Children, url)
            : i.Url.Equals(url, StringComparison.OrdinalIgnoreCase));

    private static bool RemoveBookmarkByUrl(List<BookmarkItem> items, string url)
    {
        int idx = items.FindIndex(i => !i.IsFolder && i.Url.Equals(url, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) { items.RemoveAt(idx); return true; }
        foreach (var item in items)
        {
            if (item.IsFolder && RemoveBookmarkByUrl(item.Children, url))
                return true;
        }
        return false;
    }

    private static BookmarkItem? FindBookmarkByUrl(List<BookmarkItem> items, string url)
    {
        foreach (var item in items)
        {
            if (!item.IsFolder && item.Url.Equals(url, StringComparison.OrdinalIgnoreCase))
                return item;
            if (item.IsFolder)
            {
                var found = FindBookmarkByUrl(item.Children, url);
                if (found is not null) return found;
            }
        }
        return null;
    }

    private void ToggleCurrentBookmark()
    {
        var url = _activeTab?.Url ?? "";
        if (string.IsNullOrWhiteSpace(url)) return;

        var existing = FindBookmarkByUrl(_ctx.Bookmarks, url);
        using var dlg = new BookmarkEditDialog(
            _ctx.Bookmarks,
            existing,
            existing?.Name ?? _activeTab?.Title ?? url,
            existing?.Url ?? url,
            _palette,
            () =>
            {
                _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
                RenderBookmarksBar();
                _sidePanel.RefreshIfOpen("bm");
            });

        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
            SyncBookmarkStar();
            RenderBookmarksBar();
            _sidePanel.RefreshIfOpen("bm");
        }
    }

    private void RenderBookmarksBar()
    {
        bool show = _ctx.Settings.ShowBookmarkBar;
        _bookmarkBar.Visible = show;
        if (show)
            _bookmarkBar.SetBookmarks(_ctx.Bookmarks);
    }

    private void ShowBookmarkBarItemContextMenu(BookmarkItem item, Point screenPt)
    {
        var ctx = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_palette), ShowImageMargin = false, Padding = new Padding(4) };
        if (!item.IsFolder)
        {
            ctx.Items.Add("Aç", null, (_, _) => _ = NavigateActiveAsync(item.Url));
            ctx.Items.Add("Yeni Sekmede Aç", null, (_, _) => _ = AddTabAsync(item.Url));
            ctx.Items.Add("URL Kopyala", null, (_, _) => Clipboard.SetText(item.Url));
            ctx.Items.Add("Düzenle", null, (_, _) =>
            {
                using var dlg = new BookmarkEditDialog(_ctx.Bookmarks, item, palette: _palette);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
                    RenderBookmarksBar();
                    _sidePanel.RefreshIfOpen("bm");
                }
            });
        }
        else
        {
            ctx.Items.Add("Yeniden Adlandır", null, (_, _) =>
            {
                var n = PromptDialog.Show(this, "Yeniden Adlandır", "Yeni klasör adı:", item.Name, _palette);
                if (!string.IsNullOrWhiteSpace(n))
                {
                    item.Name = n.Trim();
                    _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
                    RenderBookmarksBar();
                    _sidePanel.RefreshIfOpen("bm");
                }
            });
            if (item.Children.Count > 0)
            {
                ctx.Items.Add("İçeriği Çubuğa Çıkar", null, (_, _) => UnpackBookmarkFolder(item));
            }
        }

        int curIdx = _ctx.Bookmarks.IndexOf(item);
        if (curIdx > 0)
        {
            ctx.Items.Add("Sola Taşı", null, (_, _) =>
            {
                _ctx.Bookmarks.RemoveAt(curIdx);
                _ctx.Bookmarks.Insert(curIdx - 1, item);
                _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
                RenderBookmarksBar();
                _sidePanel.RefreshIfOpen("bm");
            });
        }
        if (curIdx >= 0 && curIdx < _ctx.Bookmarks.Count - 1)
        {
            ctx.Items.Add("Sağa Taşı", null, (_, _) =>
            {
                _ctx.Bookmarks.RemoveAt(curIdx);
                _ctx.Bookmarks.Insert(curIdx + 1, item);
                _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
                RenderBookmarksBar();
                _sidePanel.RefreshIfOpen("bm");
            });
        }

        var folders = _ctx.Bookmarks.Where(f => f.IsFolder && f.Id != item.Id && !(item.IsFolder && SidePanelHost.IsDescendant(item, f.Id))).ToList();
        if (folders.Count > 0)
        {
            var moveSub = new ToolStripMenuItem("Klasöre Taşı");
            foreach (var f in folders)
            {
                var targetFolder = f;
                moveSub.DropDownItems.Add($"📁 {targetFolder.Name}", null, (_, _) =>
                {
                    SidePanelHost.RemoveBookmarkById(_ctx.Bookmarks, item.Id);
                    targetFolder.Children.Add(item);
                    _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
                    RenderBookmarksBar();
                    _sidePanel.RefreshIfOpen("bm");
                });
            }
            ctx.Items.Add(moveSub);
        }

        ctx.Items.Add(new ToolStripSeparator());
        ctx.Items.Add("Yer İmleri Yöneticisi…", null, (_, _) => OpenBookmarkManager());
        ctx.Items.Add("Sil", null, (_, _) =>
        {
            SidePanelHost.RemoveBookmarkById(_ctx.Bookmarks, item.Id);
            _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
            RenderBookmarksBar();
            SyncBookmarkStar();
            _sidePanel.RefreshIfOpen("bm");
        });
        ctx.Show(screenPt);
    }

    private void UnpackBookmarkFolder(BookmarkItem folder)
    {
        if (!folder.IsFolder) return;
        int rootIdx = _ctx.Bookmarks.IndexOf(folder);
        if (rootIdx >= 0)
        {
            _ctx.Bookmarks.RemoveAt(rootIdx);
            _ctx.Bookmarks.InsertRange(rootIdx, folder.Children);
        }
        else
        {
            SidePanelHost.RemoveBookmarkById(_ctx.Bookmarks, folder.Id);
            _ctx.Bookmarks.AddRange(folder.Children);
        }
        _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
        RenderBookmarksBar();
        _sidePanel.RefreshIfOpen("bm");
        SyncBookmarkStar();
    }

    private BookmarkFolderPopup CreateBookmarkPopup(List<BookmarkItem> items, string title, Point spawnScreenPt, Rectangle anchorRect)
    {
        return new BookmarkFolderPopup(
            this,
            items,
            title,
            _palette,
            spawnScreenPt,
            anchorRect,
            _bookmarkBar,
            url => _ctx.Favicons.GetCached(url),
            url => _ = NavigateActiveAsync(url),
            url => _ = AddTabAsync(url),
            item =>
            {
                using var dlg = new BookmarkEditDialog(_ctx.Bookmarks, item, palette: _palette);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
                    RenderBookmarksBar();
                    _sidePanel.RefreshIfOpen("bm");
                    SyncBookmarkStar();
                }
            },
            item =>
            {
                SidePanelHost.RemoveBookmarkById(_ctx.Bookmarks, item.Id);
                _ctx.Bookmarks.Add(item);
                _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
                RenderBookmarksBar();
                _sidePanel.RefreshIfOpen("bm");
                SyncBookmarkStar();
            },
            UnpackBookmarkFolder,
            () =>
            {
                _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
                RenderBookmarksBar();
                _sidePanel.RefreshIfOpen("bm");
                SyncBookmarkStar();
            });
    }

    private void OpenBookmarkFolderDropdown(Rectangle anchorScreenRect, BookmarkItem folder)
    {
        if (_activeBookmarkFolderPopup is { IsDisposed: false, Visible: true } && _activeBookmarkAnchorRect == anchorScreenRect)
        {
            CloseBookmarkFolderDropdown();
            return;
        }

        CloseBookmarkFolderDropdown();
        var pop = CreateBookmarkPopup(folder.Children, folder.Name, new Point(anchorScreenRect.Left, anchorScreenRect.Bottom + 2), anchorScreenRect);
        _activeBookmarkFolderPopup = pop;
        _activeBookmarkAnchorRect = anchorScreenRect;

        pop.FormClosed += (_, _) =>
        {
            if (_activeBookmarkFolderPopup == pop)
            {
                _activeBookmarkFolderPopup = null;
                _activeBookmarkAnchorRect = Rectangle.Empty;
                _bmHoverTimer?.Stop();
            }
        };

        pop.Show(this);

        _bmHoverTimer ??= new System.Windows.Forms.Timer { Interval = 80 };
        _bmHoverTimer.Tick -= OnBookmarkHoverTick;
        _bmHoverTimer.Tick += OnBookmarkHoverTick;
        _bmHoverTimer.Start();
    }

    private void OpenOverflowBookmarksDropdown(Rectangle anchorScreenRect, List<BookmarkItem> hiddenItems)
    {
        CloseBookmarkFolderDropdown();
        var pop = CreateBookmarkPopup(hiddenItems, "Diğer Yer İmleri", new Point(Math.Max(8, anchorScreenRect.Right - 268), anchorScreenRect.Bottom + 2), anchorScreenRect);
        _activeBookmarkFolderPopup = pop;
        _activeBookmarkAnchorRect = anchorScreenRect;

        pop.FormClosed += (_, _) =>
        {
            if (_activeBookmarkFolderPopup == pop)
            {
                _activeBookmarkFolderPopup = null;
                _activeBookmarkAnchorRect = Rectangle.Empty;
                _bmHoverTimer?.Stop();
            }
        };
        pop.Show(this);

        _bmHoverTimer ??= new System.Windows.Forms.Timer { Interval = 80 };
        _bmHoverTimer.Tick -= OnBookmarkHoverTick;
        _bmHoverTimer.Tick += OnBookmarkHoverTick;
        _bmHoverTimer.Start();
    }

    private void OnBookmarkHoverTick(object? sender, EventArgs e)
    {
        if (_activeBookmarkFolderPopup is null || _activeBookmarkFolderPopup.IsDisposed || !_activeBookmarkFolderPopup.Visible || _activeBookmarkAnchorRect.IsEmpty)
        {
            _bmHoverTimer?.Stop();
            return;
        }

        if (_activeBookmarkFolderPopup.IsDragging)
            return;

        var pt = Cursor.Position;
        var anchorRect = _activeBookmarkAnchorRect;
        anchorRect.Inflate(4, 6);
        if (anchorRect.Contains(pt) || _activeBookmarkFolderPopup.ContainsScreenPointRecursive(pt))
            return;

        // While hovering elsewhere on the bookmark bar, let BookmarkBarControl switch or keep clear
        if (_bookmarkBar.Visible && !_bookmarkBar.IsDisposed)
        {
            var barScreen = _bookmarkBar.RectangleToScreen(_bookmarkBar.ClientRectangle);
            if (barScreen.Contains(pt))
                return;
        }
    }

    private void CloseBookmarkFolderDropdown()
    {
        _bmHoverTimer?.Stop();
        if (_activeBookmarkFolderPopup is { IsDisposed: false })
            _activeBookmarkFolderPopup.CloseTree();
        _activeBookmarkFolderPopup = null;
        _activeBookmarkAnchorRect = Rectangle.Empty;
        _bookmarkBar.ClearExternalDropPreview();
    }

    // ── PASSWORDS & AUTOFILL ────────────────────────────────────────────────────
    private async Task CheckPasswordFillAsync(BrowserTab tab, string url)
    {
        if (tab != _activeTab || string.IsNullOrWhiteSpace(url)) return;
        var suggestions = _ctx.Vault.GetSuggestionsForUrl(url);
        if (suggestions.Count == 0) return;
        if (!await tab.HasPasswordInputAsync()) return;

        var entry = suggestions[0];
        ShowPasswordBanner(
            $"🔐 {entry.Domain} için kayıtlı şifre: {entry.Username}",
            "Doldur",
            () => _ = tab.FillPasswordAsync(entry.Username, entry.Password));
    }

    private void ShowPasswordSaveOffer(string json)
    {
        if (_incognito) return;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var url = doc.RootElement.GetProperty("url").GetString() ?? "";
            var user = doc.RootElement.GetProperty("user").GetString() ?? "";
            var pass = doc.RootElement.GetProperty("pass").GetString() ?? "";
            var domain = PasswordVaultService.NormalizeDomain(url);
            if (string.IsNullOrEmpty(domain)) return;

            ShowPasswordBanner(
                $"💾 {domain} ({user}) şifresi yerel kasaya kaydedilsin mi?",
                "Kaydet",
                () => _ctx.Vault.SaveOrUpdate(null, domain, user, pass));
        }
        catch { }
    }

    private void ShowPasswordBanner(string text, string buttonText, Action onAction)
    {
        _pwBannerText.Text = text;
        _pwBannerActionBtn.Text = buttonText;
        _pwBannerAction = onAction;
        _pwBanner.Visible = true;
    }

    // ── SCREENSHOT ──────────────────────────────────────────────────────────────
    private void ShowScreenshotMenu()
    {
        if (_activeTab is null || !_activeTab.HasNavigated)
        {
            MessageBox.Show(this, "Ekran görüntüsü almak için önce bir web sayfası açın.", "Ekran Görüntüsü", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var menu = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_palette), ShowImageMargin = false, Padding = new Padding(4) };
        menu.Items.Add("Tüm Sayfayı Kaydet", null, async (_, _) => await CaptureScreenshotAsync(areaSelect: false));
        menu.Items.Add("Alan Seçerek Kaydet", null, async (_, _) => await CaptureScreenshotAsync(areaSelect: true));

        var dismissTimer = new System.Windows.Forms.Timer { Interval = 75 };
        dismissTimer.Tick += (_, _) =>
        {
            if (menu.IsDisposed || !menu.Visible) { dismissTimer.Stop(); dismissTimer.Dispose(); return; }
            bool click = ((GetAsyncKeyState(0x01) & 0x8000) != 0) || ((GetAsyncKeyState(0x02) & 0x8000) != 0);
            if (click && !menu.Bounds.Contains(Cursor.Position))
                menu.Close();
        };
        menu.Closed += (_, _) => { dismissTimer.Stop(); dismissTimer.Dispose(); };
        dismissTimer.Start();

        var btnRect = _shotBtn.RectangleToScreen(_shotBtn.ClientRectangle);
        menu.Show(new Point(btnRect.Left, btnRect.Bottom + 4));
    }

    private async Task CaptureScreenshotAsync(bool areaSelect)
    {
        if (_activeTab is null) return;
        var pngBytes = await _activeTab.CapturePreviewPngAsync();
        if (pngBytes is null || pngBytes.Length == 0) return;

        using var ms = new MemoryStream(pngBytes);
        using var fullBmp = new Bitmap(ms);
        Bitmap toSave = fullBmp;
        Bitmap? cropped = null;

        try
        {
            if (areaSelect && _activeTab.WebView is not null)
            {
                var screenBounds = _activeTab.WebView.RectangleToScreen(_activeTab.WebView.ClientRectangle);
                using var overlay = new ScreenshotOverlayForm(fullBmp, screenBounds);
                if (overlay.ShowDialog(this) != DialogResult.OK)
                    return;

                if (overlay.SelectedArea is Rectangle sel && !overlay.FullPageSelected)
                {
                    var scaleX = (double)fullBmp.Width / Math.Max(1, screenBounds.Width);
                    var scaleY = (double)fullBmp.Height / Math.Max(1, screenBounds.Height);
                    var srcRect = new Rectangle(
                        Math.Max(0, (int)(sel.X * scaleX)),
                        Math.Max(0, (int)(sel.Y * scaleY)),
                        Math.Max(1, (int)(sel.Width * scaleX)),
                        Math.Max(1, (int)(sel.Height * scaleY)));
                    srcRect.Intersect(new Rectangle(0, 0, fullBmp.Width, fullBmp.Height));
                    cropped = fullBmp.Clone(srcRect, fullBmp.PixelFormat);
                    toSave = cropped;
                }
            }

            using var sfd = new SaveFileDialog
            {
                Title = "Ekran Görüntüsünü Kaydet",
                InitialDirectory = _ctx.Storage.DownloadsDirectory,
                FileName = $"screenshot_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png",
                Filter = "PNG Görüntüsü|*.png"
            };
            if (sfd.ShowDialog(this) == DialogResult.OK)
            {
                toSave.Save(sfd.FileName, ImageFormat.Png);
                ShowToast("Ekran Görüntüsü Kaydedildi", Path.GetFileName(sfd.FileName));
            }
        }
        finally
        {
            cropped?.Dispose();
        }
    }

    // ── RAM OPTIMIZER & MEMORY MONITOR ──────────────────────────────────────────
    private int _watcherTickCounter;

    private async Task OnMemoryTimerTickAsync()
    {
        var now = DateTime.UtcNow;
        var sleepThreshold = TimeSpan.FromMinutes(_ctx.Settings.AutoSleepMinutes);
        var deepThreshold = TimeSpan.FromMinutes(_ctx.Settings.DeepUnloadMinutes);

        foreach (var tab in _tabs.ToList())
        {
            if (tab == _activeTab || !tab.HasNavigated || tab.IsLoading)
                continue;

            var idle = now - tab.LastActiveUtc;
            if (idle >= deepThreshold && !tab.IsDeepUnloaded)
                tab.DeepUnload();
            else if (idle >= sleepThreshold && !tab.IsSleeping && !tab.IsDeepUnloaded)
                await tab.TrySleepAsync();
        }

        RefreshMemoryBadge();

        // Check due PageWatcher items every ~2 minutes (24 x 5s)
        if (!_incognito && ++_watcherTickCounter >= 24)
        {
            _watcherTickCounter = 0;
            _ = Task.Run(async () =>
            {
                try
                {
                    var changed = await _ctx.PageWatcher.CheckDueItemsAsync();
                    if (changed.Count > 0 && !IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke(() =>
                        {
                            if (IsDisposed) return;
                            ShowToast("Sayfa Değişikliği Tespit Edildi!", $"{changed[0].Title} güncellendi.");
                        });
                    }
                }
                catch { }
            });
        }
    }

    private async Task OptimizeRamNowAsync()
    {
        int slept = 0;
        foreach (var tab in _tabs.ToList())
        {
            if (tab == _activeTab || !tab.HasNavigated || tab.IsSleeping || tab.IsDeepUnloaded)
                continue;
            if (await tab.TrySleepAsync())
                slept++;
        }
        MemoryManagerService.TrimHostWorkingSet();
        RefreshMemoryBadge();
        ShowToast("RAM Optimize Edildi", slept > 0
            ? $"{slept} pasif sekme uyutuldu ve bellek sıkıştırıldı."
            : "Bellek çalışma kümesi sıkıştırıldı.");
    }

    private void RefreshMemoryBadge()
    {
        var snap = MemoryManagerService.CaptureProcessTreeSnapshot();
        long totalMb = snap.TotalWorkingSetBytes / (1024 * 1024);
        _ramBtn.LabelText = $"{totalMb} MB";
        _ramBtn.SetTooltip($"Toplam RAM: {totalMb} MB ({snap.ProcessCount} işlem) | Host: {snap.HostWorkingSetBytes / (1024 * 1024)} MB\nTıkla: pasif sekmeleri uyut ve RAM temizle");
        _newTabPanel.UpdateStats(_ctx.AdBlocker.TotalBlockedCount, totalMb);
    }

    // ── ZOOM / FIND / FULLSCREEN / DIALOGS ──────────────────────────────────────
    private void ChangeZoom(double delta)
    {
        if (_activeTab is null) return;
        _activeTab.ApplyZoom(_activeTab.ZoomFactor + delta);
        SyncZoomBadge();
    }

    private void ResetZoom()
    {
        if (_activeTab is null) return;
        _activeTab.ApplyZoom(1.0);
        SyncZoomBadge();
    }

    private void SyncZoomBadge()
    {
        int pct = (int)Math.Round((_activeTab?.ZoomFactor ?? 1.0) * 100);
        _zoomResetBtn.LabelText = $"%{pct}";
        _zoomResetBtn.IconColor = pct == 100 ? _palette.TextPrimary : _palette.Accent;
    }

    private void OpenNewWindow(string? startUrl = null)
    {
        var win = new MainForm(_ctx, _incognito, string.IsNullOrWhiteSpace(startUrl) ? _ctx.Settings.HomePage : startUrl);
        win.Show();
    }

    private void BookmarkExplicitUrl(string title, string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        using var dlg = new BookmarkEditDialog(_ctx.Bookmarks, null, title, url, _palette, () =>
        {
            _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
            RenderBookmarksBar();
            _sidePanel.RefreshIfOpen("bm");
        });
        if (dlg.ShowDialog(this) == DialogResult.OK)
        {
            _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
            RenderBookmarksBar();
            _sidePanel.RefreshIfOpen("bm");
            SyncBookmarkStar();
        }
    }

    private void UpdateTranslateUi()
    {
        bool isTr = _activeTab?.IsTranslated ?? false;
        _translateBtn.IconColor = isTr ? _palette.Accent : _palette.TextSecondary;
        _translateBtn.SetTooltip(isTr
            ? $"Sayfa çevrildi ({TranslationService.GetLanguageDisplayName(_activeTab?.TranslatedLangCode)}) — Tıkla: Seçenekler"
            : "Sayfayı Çevir (Sol tık: Türkçe • Sağ tık: Dil seç)");

        if (isTr && !_translateBannerDismissed && _activeTab is not null)
        {
            var langName = TranslationService.GetLanguageDisplayName(_activeTab.TranslatedLangCode);
            _translateBannerText.Text = $"🌐 Bu sayfa {langName} diline çevrildi.";
            _translateBanner.Visible = true;
        }
        else
        {
            _translateBanner.Visible = false;
        }
        SyncMobileBanner();
    }

    private void ShowTranslateLanguageMenu(Control anchor)
    {
        var menu = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_palette), ShowImageMargin = false, Padding = new Padding(4) };
        if (_activeTab?.IsTranslated == true)
        {
            menu.Items.Add("Orijinal Dile Dön", null, async (_, _) => await RestoreActiveTabTranslationAsync());
            menu.Items.Add(new ToolStripSeparator());
        }
        foreach (var (code, name) in TranslationService.SupportedLanguages)
        {
            var targetCode = code;
            bool cur = _activeTab?.IsTranslated == true && string.Equals(_activeTab.TranslatedLangCode, targetCode, StringComparison.OrdinalIgnoreCase);
            menu.Items.Add((cur ? "✓ " : "   ") + name + " Diline Çevir", null, async (_, _) => await TranslateActiveTabAsync(targetCode));
        }
        menu.Show(anchor, new Point(0, anchor.Height + 2));
    }

    private async Task TranslateActiveTabAsync(string targetLang)
    {
        if (_activeTab is null || !_activeTab.HasNavigated) return;
        _translateBannerDismissed = false;
        _translateBannerText.Text = $"🌐 Sayfa {TranslationService.GetLanguageDisplayName(targetLang)} diline çevriliyor…";
        _translateBanner.Visible = true;
        _translateBtn.IconColor = _palette.Accent;

        var res = await _activeTab.TranslatePageInPlaceAsync(targetLang);
        if (!res.Ok)
        {
            _translateBanner.Visible = false;
            UpdateTranslateUi();
            UpdateStreamBannerForActiveTab();
            MessageBox.Show(this, "Sayfa çevrilemedi:\n" + res.Error, "Sayfa Çevirisi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        UpdateTranslateUi();
    }

    private async Task RestoreActiveTabTranslationAsync()
    {
        if (_activeTab is null) return;
        _translateBannerDismissed = false;
        await _activeTab.RestoreOriginalPageLanguageAsync();
        UpdateTranslateUi();
    }

    private async Task ReopenClosedTabAsync()
    {
        if (_closedTabUrls.Count == 0) return;
        var url = _closedTabUrls.Pop();
        await AddTabAsync(url);
    }

    private void TogglePinActiveTab()
    {
        if (_activeTab is null) return;
        _activeTab.IsPinned = !_activeTab.IsPinned;
        ReorderPinnedTabs();
    }

    private void ToggleBookmarkBarVisibility()
    {
        _ctx.Settings.ShowBookmarkBar = !_ctx.Settings.ShowBookmarkBar;
        _ctx.Storage.SaveSettings(_ctx.Settings);
        RenderBookmarksBar();
    }

    private void ToggleLeftSidebarVisibility()
    {
        _ctx.Settings.ShowLeftSidebar = !_ctx.Settings.ShowLeftSidebar;
        _ctx.Storage.SaveSettings(_ctx.Settings);
        _leftSidebar.Visible = _ctx.Settings.ShowLeftSidebar;
        _contentHost.BringToFront();
    }

    private void OpenExtensionsDialog()
    {
        using var dlg = new ExtensionsDialog(
            _ctx,
            _activeTab?.WebView?.CoreWebView2?.Profile,
            url => _ = AddTabAsync(url),
            _palette);
        dlg.ShowDialog(this);
        RefreshPinnedExtensionsStrip();
    }

    private void UpdateExtensionStoreBanner()
    {
        var url = _activeTab?.Url ?? "";
        if (!_incognito && ExtensionService.TryExtractStoreExtension(url, out var storeName, out var extId))
        {
            bool alreadyInstalled = _ctx.Extensions.Items.Any(x => x.StoreId.Equals(extId, StringComparison.OrdinalIgnoreCase));
            if (alreadyInstalled || string.Equals(_dismissedExtId, extId, StringComparison.OrdinalIgnoreCase))
            {
                _extInstallBanner.Visible = false;
                return;
            }
            _detectedExtUrl = url;
            _extBannerText.Text = $"{storeName} eklentisi tespit edildi — tek tıkla ED Browser'a kurabilirsin.";
            _extInstallBtn.Enabled = true;
            _extInstallBtn.Text = "ED Browser'a Ekle";
            _extInstallBanner.Visible = true;
        }
        else
        {
            _detectedExtUrl = null;
            _extInstallBanner.Visible = false;
        }
    }

    private async Task HandleStorePageInstallClickAsync(string url)
    {
        if (_incognito || !ExtensionService.TryExtractStoreExtension(url, out var storeName, out var extId))
            return;

        if (_ctx.Extensions.Items.Any(x => x.StoreId.Equals(extId, StringComparison.OrdinalIgnoreCase)))
        {
            ShowToast("Eklenti Zaten Kurulu", "Bu eklenti ED Browser'da zaten yüklü.");
            return;
        }

        if (_extInstallBanner.Visible && !_extInstallBtn.Enabled)
            return;

        _detectedExtUrl = url;
        _extBannerText.Text = $"{storeName} eklentisi kuruluyor…";
        _extInstallBanner.Visible = true;
        await InstallDetectedStoreExtensionAsync();
    }

    private async Task InstallDetectedStoreExtensionAsync()
    {
        if (string.IsNullOrEmpty(_detectedExtUrl)) return;
        _extInstallBtn.Enabled = false;
        _extInstallBtn.Text = "Kuruluyor…";
        try
        {
            var ext = await _ctx.Extensions.InstallFromStoreUrlOrIdAsync(_detectedExtUrl, _activeTab?.WebView?.CoreWebView2?.Profile);
            _extInstallBanner.Visible = false;
            RefreshPinnedExtensionsStrip();
            ShowToast("Eklenti Kuruldu", $"{ext.Name} (v{ext.Version}) eklendi.");
        }
        catch (Exception ex)
        {
            _extInstallBtn.Enabled = true;
            _extInstallBtn.Text = "ED Browser'a Ekle";
            MessageBox.Show(this, "Eklenti indirilemedi:\n" + ex.Message, "Eklenti Kurulumu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ToggleThemeQuick()
    {
        if (_incognito) return;
        _ctx.Settings.Theme = _ctx.Settings.Theme == BrowserTheme.Dark ? BrowserTheme.Light : BrowserTheme.Dark;
        _ctx.Storage.SaveSettings(_ctx.Settings);
        _palette = ThemeService.GetPalette(_ctx.Settings.Theme, _incognito);
        ApplyTheme();
        RenderBookmarksBar();
    }

    private void ToggleAdBlockQuick()
    {
        _ctx.Settings.AdBlockEnabled = !_ctx.Settings.AdBlockEnabled;
        _ctx.Storage.SaveSettings(_ctx.Settings);
        UpdateAdShieldBadge();
    }

    private async Task SaveActivePageAsAsync()
    {
        if (_activeTab is not null)
            await _activeTab.SavePageAsAsync();
    }

    private async Task SaveActivePageAsPdfAsync()
    {
        if (_activeTab is null || !_activeTab.HasNavigated) return;
        using var sfd = new SaveFileDialog
        {
            Title = "Sayfayı PDF Olarak Kaydet",
            InitialDirectory = _ctx.Storage.DownloadsDirectory,
            FileName = $"sayfa_{DateTime.Now:yyyy-MM-dd_HH-mm}.pdf",
            Filter = "PDF Dosyası|*.pdf"
        };
        if (sfd.ShowDialog(this) == DialogResult.OK)
        {
            bool ok = await _activeTab.PrintToPdfAsync(sfd.FileName);
            ShowToast(ok ? "PDF Kaydedildi" : "PDF Hatası", Path.GetFileName(sfd.FileName));
        }
    }

    private void OpenClearBrowsingDataDialog()
    {
        using var dlg = new ClearBrowsingDataDialog(_palette);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        if (dlg.ClearHistory)
        {
            _ctx.History.Clear();
            _ctx.Storage.SaveHistory(_ctx.History);
            _sidePanel.RefreshIfOpen("hist");
        }
        if (dlg.ClearDownloads)
        {
            _ctx.Downloads.Clear();
            _ctx.Storage.SaveDownloads(_ctx.Downloads);
            _sidePanel.RefreshIfOpen("dl");
        }

        CoreWebView2BrowsingDataKinds kinds = 0;
        if (dlg.ClearCache) kinds |= CoreWebView2BrowsingDataKinds.DiskCache;
        if (dlg.ClearCookies) kinds |= CoreWebView2BrowsingDataKinds.Cookies;
        if (dlg.ClearSiteStorage)
        {
            kinds |= CoreWebView2BrowsingDataKinds.LocalStorage |
                     CoreWebView2BrowsingDataKinds.IndexedDb |
                     CoreWebView2BrowsingDataKinds.WebSql |
                     CoreWebView2BrowsingDataKinds.CacheStorage;
        }
        if (kinds != 0 && _activeTab is not null)
            _ = _activeTab.ClearBrowsingDataAsync(kinds);

        ShowToast("Veriler Temizlendi", "Seçili tarama verileri başarıyla temizlendi.");
    }

    private async Task CheckUpdatesInteractiveAsync()
    {
        var res = await UpdateService.CheckForUpdatesAsync(_ctx.Settings.Version, _ctx.Storage.IsInstalledMode);
        if (!string.IsNullOrEmpty(res.Error))
        {
            MessageBox.Show(this, "Güncelleme sunucusuna şu anda ulaşılamadı.\n" + res.Error, "Güncelleme Denetimi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (res.UpdateAvailable)
        {
            _updateDownloadUrl = res.DirectDownloadUrl;
            _updateReleaseUrl = res.ReleaseUrl;
            _updateBannerText.Text = $"Yeni ED Browser sürümü yayınlandı: v{res.LatestVersion} (Mevcut: v{res.CurrentVersion})";
            _updateBanner.Visible = true;
        }
        else
        {
            MessageBox.Show(this, $"ED Browser güncel! (v{res.CurrentVersion})", "Güncelleme Denetimi", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private void ToggleFindBar()
    {
        _findBar.Visible = !_findBar.Visible;
        if (_findBar.Visible)
        {
            _findBar.BringToFront();
            _findInput.Inner.Focus();
            _findInput.Inner.SelectAll();
        }
        else
        {
            _ = _activeTab?.ClearFindSelectionAsync();
        }
    }

    private void CloseFindBar()
    {
        _findBar.Visible = false;
        _ = _activeTab?.ClearFindSelectionAsync();
    }

    private void SetVideoFullscreen(bool enter)
    {
        if (enter && !_isFullscreen)
            ToggleFullscreen();
        else if (!enter && _isFullscreen)
            ExitFullscreen();
    }

    private void ToggleFullscreen()
    {
        _isFullscreen = !_isFullscreen;
        if (_isFullscreen)
        {
            _preFsState = WindowState;
            _preFsBorder = FormBorderStyle;
            _tabBar.Visible = false;
            _verticalTabBar.Visible = false;
            _toolbarPanel.Visible = false;
            _bookmarkBar.Visible = false;
            if (_leftSidebar.Visible) _leftSidebar.Visible = false;
            if (_mobileBanner.Visible) _mobileBanner.Visible = false;
            if (_castBanner.Visible) _castBanner.Visible = false;
            if (_streamDrawer.Visible) _streamDrawer.Visible = false;
            FormBorderStyle = FormBorderStyle.None;
            // Reset to Normal before Maximized so borderless fullscreen covers the Windows taskbar
            WindowState = FormWindowState.Normal;
            WindowState = FormWindowState.Maximized;
        }
        else
        {
            ExitFullscreen();
        }
    }

    private void ExitFullscreen()
    {
        if (!_isFullscreen) return;
        _isFullscreen = false;
        FormBorderStyle = _preFsBorder;
        WindowState = _preFsState;
        _tabBar.Visible = !_ctx.Settings.UseVerticalTabs;
        _verticalTabBar.Visible = _ctx.Settings.UseVerticalTabs;
        _toolbarPanel.Visible = true;
        _bookmarkBar.Visible = _ctx.Settings.ShowBookmarkBar;
        _leftSidebar.Visible = _ctx.Settings.ShowLeftSidebar;
        if (_activeTab?.IsMobileEmulationActive == true)
            _mobileBanner.Visible = true;
        if (_ctx.LanCastServer.IsRunning)
            _castBanner.Visible = true;
        UpdateStreamBannerForActiveTab();
        try
        {
            if (_activeTab?.WebView?.CoreWebView2?.ContainsFullScreenElement == true)
                _ = _activeTab.WebView.CoreWebView2.ExecuteScriptAsync("if (document.fullscreenElement) document.exitFullscreen().catch(()=>{});");
        }
        catch { }
    }

    private void OpenPasswordManager()
    {
        using var dlg = new PasswordManagerDialog(_ctx, _palette);
        dlg.ShowDialog(this);
    }

    private void OpenImportDialog()
    {
        using var dlg = new ImportDialog(_ctx, () =>
        {
            RenderBookmarksBar();
            _sidePanel.RefreshIfOpen("bm");
            SyncBookmarkStar();
        }, _palette);
        dlg.ShowDialog(this);
    }

    private void OpenBookmarkManager()
    {
        using var dlg = new BookmarkManagerDialog(
            _ctx,
            _palette,
            url => _ = NavigateActiveAsync(url),
            url => _ = AddTabAsync(url),
            () =>
            {
                RenderBookmarksBar();
                _sidePanel.RefreshIfOpen("bm");
                SyncBookmarkStar();
            });
        dlg.ShowDialog(this);
    }

    private void OpenSettings()
    {
        using var dlg = new SettingsDialog(_ctx, _palette, OpenImportDialog, OpenBookmarkManager);
        if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Saved)
        {
            _ctx.VpnRouter.ApplySettings(_ctx.Settings);
            _palette = ThemeService.GetPalette(_ctx.Settings.Theme, _incognito);
            ApplyTheme();
            RenderBookmarksBar();
            UpdateAdShieldBadge();
        }
    }

    private void OpenIncognitoWindow(string? startUrl = null)
    {
        var incog = new MainForm(_ctx, incognito: true, initialUrl: string.IsNullOrWhiteSpace(startUrl) ? _ctx.Settings.HomePage : startUrl);
        incog.Show();
    }

    private void OnDownloadCompleted(DownloadRecord rec)
    {
        _sidePanel.RefreshIfOpen("dl");
        if (rec.State == "Completed" && !_incognito)
            ShowToast("İndirme Tamamlandı", rec.FileName);
    }

    private void ShowToast(string title, string body)
    {
        try
        {
            _notifyIcon ??= new NotifyIcon
            {
                Icon = Icon,
                Text = "ED Browser",
                Visible = false
            };
            _notifyIcon.Visible = true;
            _notifyIcon.ShowBalloonTip(3500, title, body, ToolTipIcon.Info);
        }
        catch { }
    }

    // ── KEYBOARD SHORTCUTS ──────────────────────────────────────────────────────
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (HandleShortcut(keyData))
            return true;
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private bool HandleShortcut(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        var mods = keyData & Keys.Modifiers;

        if (mods == Keys.Control && key == Keys.T) { _ = AddTabAsync(); return true; }
        if (mods == Keys.Control && key == Keys.N) { OpenNewWindow(); return true; }
        if (mods == Keys.Control && key == Keys.W) { if (_activeTab is not null && !_activeTab.IsPinned) _ = CloseTabAsync(_activeTab); return true; }
        if (mods == Keys.Control && key == Keys.L) { _urlBox.Focus(); _urlBox.SelectAll(); return true; }
        if (mods == Keys.Control && key == Keys.K) { ShowCommandPalette(); return true; }
        if ((mods == Keys.Control && key == Keys.R) || keyData == Keys.F5) { _activeTab?.ReloadOrStop(); return true; }
        if (mods == Keys.Alt && key == Keys.Left) { _activeTab?.GoBack(); return true; }
        if (mods == Keys.Alt && key == Keys.Right) { _activeTab?.GoForward(); return true; }
        if (mods == Keys.Control && key == Keys.D) { ToggleCurrentBookmark(); return true; }
        if (mods == Keys.Control && key == Keys.F) { ToggleFindBar(); return true; }
        if (mods == Keys.Control && key == Keys.H) { _sidePanel.Toggle("hist"); return true; }
        if (mods == Keys.Control && key == Keys.S) { _ = SaveActivePageAsAsync(); return true; }
        if (mods == Keys.Control && key == Keys.U) { _ = ViewPageSourceAsync(); return true; }
        if (mods == Keys.Control && key == Keys.Oemcomma) { OpenSettings(); return true; }
        if (mods == Keys.Control && key == Keys.P) { _activeTab?.PrintPage(); return true; }
        if (mods == Keys.Control && (key == Keys.Oemplus || key == Keys.Add)) { ChangeZoom(0.10); return true; }
        if (mods == Keys.Control && (key == Keys.OemMinus || key == Keys.Subtract)) { ChangeZoom(-0.10); return true; }
        if (mods == Keys.Control && (key == Keys.D0 || key == Keys.NumPad0)) { ResetZoom(); return true; }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.P) { OpenIncognitoWindow(); return true; }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.T) { _ = ReopenClosedTabAsync(); return true; }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.O) { OpenBookmarkManager(); return true; }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.B)
        {
            ToggleBookmarkBarVisibility();
            return true;
        }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.L) { ToggleLeftSidebarVisibility(); return true; }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.V) { ToggleVerticalTabs(); return true; }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.M) { _ = ToggleMobileModeQuickAsync(); return true; }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.U) { _ = ShowCastToTvDialogAsync(); return true; }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.X) { _ = ToggleSplitViewAsync(); return true; }
        if (mods == (Keys.Control | Keys.Alt) && key == Keys.R) { if (_activeTab is not null) _ = _activeTab.ToggleReaderModeAsync(); return true; }
        if (mods == Keys.Shift && key == Keys.Escape) { OpenTaskManager(); return true; }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.E) { OpenExtensionsDialog(); return true; }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.J) { _sidePanel.Toggle("dl"); return true; }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.S) { ShowScreenshotMenu(); return true; }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.Delete) { OpenClearBrowsingDataDialog(); return true; }
        if (mods == (Keys.Control | Keys.Shift) && key == Keys.C) { _ = StartElementPickerAsync(); return true; }
        if (keyData == Keys.F11) { ToggleFullscreen(); return true; }
        if (keyData == Keys.F12 || (mods == (Keys.Control | Keys.Shift) && key == Keys.I))
        {
            _ = ToggleDevToolsAsync();
            return true;
        }
        if (keyData == Keys.Escape)
        {
            if (_isFullscreen) { ExitFullscreen(); return true; }
            if (_findBar.Visible) { CloseFindBar(); return true; }
            if (_sidePanel.Visible) { _sidePanel.HidePanel(); return true; }
            if (_devToolsPanel.Visible) { CloseDevToolsPanel(); return true; }
        }
        if (mods == Keys.Control && key >= Keys.D1 && key <= Keys.D9)
        {
            int idx = key - Keys.D1;
            if (idx < _tabs.Count) _ = SwitchToTabAsync(_tabs[idx]);
            return true;
        }
        return false;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        bool isDark = _incognito || _ctx.Settings.Theme == BrowserTheme.Dark;
        ThemeService.ApplyNativeTitleBarTheme(Handle, isDark);
    }

    // ── THEME & CLEANUP ─────────────────────────────────────────────────────────
    private void ApplyTheme()
    {
        bool isDark = _incognito || _ctx.Settings.Theme == BrowserTheme.Dark;
        if (IsHandleCreated)
            ThemeService.ApplyNativeTitleBarTheme(Handle, isDark);

        BackColor = _palette.BaseBg;
        ForeColor = _palette.TextPrimary;
        HoverTooltipManager.ApplyTheme(_palette);

        _tabBar.ApplyTheme(_palette);
        _verticalTabBar.ApplyTheme(_palette);
        _toolbarPanel.BackColor = _palette.SurfaceBg;
        _omnibox.BackColor = _palette.SurfaceBg;
        _urlBox.BackColor = _palette.BaseBg;
        _urlBox.ForeColor = _palette.TextPrimary;

        foreach (var b in _toolbarButtons)
        {
            b.NormalBg = _palette.SurfaceBg;
            b.HoverBg = _palette.HoverBg;
            b.IconColor = _palette.TextSecondary;
        }

        _secBtn.NormalBg = _palette.BaseBg;
        _secBtn.HoverBg = _palette.ElevatedBg;
        UpdateVpnBadge();
        _translateBtn.NormalBg = _palette.BaseBg;
        _translateBtn.HoverBg = _palette.ElevatedBg;
        _translateBtn.IconColor = (_activeTab?.IsTranslated ?? false) ? _palette.Accent : _palette.TextSecondary;
        _readerBtn.NormalBg = _palette.BaseBg;
        _readerBtn.HoverBg = _palette.ElevatedBg;
        _readerBtn.IconColor = (_activeTab?.IsReaderMode ?? false) ? _palette.Accent : _palette.TextSecondary;
        _adShieldBtn.NormalBg = _palette.BaseBg;
        _adShieldBtn.HoverBg = _palette.ElevatedBg;
        _bmStarBtn.NormalBg = _palette.BaseBg;
        _bmStarBtn.HoverBg = _palette.ElevatedBg;

        _castBtn.NormalBg = Color.Transparent;
        _castBtn.HoverBg = _palette.HoverBg;
        _castBtn.IconColor = _palette.Accent;

        _splitPane.BackColor = _palette.BaseBg;
        _splitHeader.BackColor = _palette.SurfaceBg;
        _splitSplitter.BackColor = _palette.Border;
        _splitUrlBox.BackColor = _palette.BaseBg;
        _splitUrlBox.ForeColor = _palette.TextPrimary;

        _ramBtn.NormalBg = _palette.ElevatedBg;
        _ramBtn.HoverBg = _palette.HoverBg;
        _ramBtn.IconColor = _palette.Green;
        _ramBtn.BorderColor = _palette.Border;

        _zoomPill.BackColor = _palette.SurfaceBg;
        _zoomOutBtn.NormalBg = _palette.ElevatedBg;
        _zoomOutBtn.HoverBg = _palette.HoverBg;
        _zoomOutBtn.IconColor = _palette.TextSecondary;
        _zoomInBtn.NormalBg = _palette.ElevatedBg;
        _zoomInBtn.HoverBg = _palette.HoverBg;
        _zoomInBtn.IconColor = _palette.TextSecondary;
        _zoomResetBtn.NormalBg = _palette.ElevatedBg;
        _zoomResetBtn.HoverBg = _palette.HoverBg;
        _zoomResetBtn.IconColor = _palette.TextPrimary;
        _zoomPill.Invalidate();

        _bookmarkBar.BackColor = _palette.SurfaceBg;
        _bookmarkBar.ApplyTheme(_palette);
        _contentHost.BackColor = _palette.BaseBg;
        _findBar.FillColor = _palette.SurfaceBg;
        _findBar.BorderColor = _palette.Border;
        _findInput.ApplyTheme(_palette, elevated: true);

        _pwBanner.BackColor = _palette.ElevatedBg;
        _pwBannerText.ForeColor = _palette.TextPrimary;
        _pwBannerActionBtn.ApplyTheme(_palette);
        _pwDismissBtn.NormalBg = _palette.ElevatedBg;
        _pwDismissBtn.HoverBg = _palette.HoverBg;
        _pwDismissBtn.IconColor = _palette.TextMuted;

        _updateBanner.BackColor = _palette.ElevatedBg;
        _updateBannerText.ForeColor = _palette.Accent;
        _updateDlBtn.ApplyTheme(_palette);
        _updateNotesBtn.ApplyTheme(_palette);
        _updateDismissBtn.NormalBg = _palette.ElevatedBg;
        _updateDismissBtn.HoverBg = _palette.HoverBg;
        _updateDismissBtn.IconColor = _palette.TextMuted;

        _extInstallBanner.BackColor = _palette.ElevatedBg;
        _extBannerText.ForeColor = _palette.Accent;
        _extInstallBtn.ApplyTheme(_palette);
        _extDismissBtn.NormalBg = _palette.ElevatedBg;
        _extDismissBtn.HoverBg = _palette.HoverBg;
        _extDismissBtn.IconColor = _palette.TextMuted;

        _translateBanner.BackColor = _palette.ElevatedBg;
        _translateBannerText.ForeColor = _palette.Accent;
        _translateRestoreBtn.ApplyTheme(_palette);
        _translateLangBtn.ApplyTheme(_palette);
        _translateDismissBtn.NormalBg = _palette.ElevatedBg;
        _translateDismissBtn.HoverBg = _palette.HoverBg;
        _translateDismissBtn.IconColor = _palette.TextMuted;

        _mobileBanner.BackColor = _palette.ElevatedBg;
        _mobileBannerText.ForeColor = _palette.Green;
        _mobileDeviceBtn.ApplyTheme(_palette);
        _mobileExitBtn.ApplyTheme(_palette);

        _castBanner.BackColor = _palette.ElevatedBg;
        _castBannerText.ForeColor = _palette.Green;
        _streamDrawer.BackColor = _palette.SurfaceBg;
        _streamDrawerTitle.ForeColor = _palette.Accent;
        _streamHideShortAdsChk.ForeColor = _palette.TextSecondary;
        _streamManualUrlBox.BackColor = _palette.ElevatedBg;
        _streamManualUrlBox.ForeColor = _palette.TextPrimary;
        _castManageBtn.ApplyTheme(_palette);
        _castStopBtn.ApplyTheme(_palette);

        _leftSidebar.BackColor = _palette.SurfaceBg;
        foreach (var sb in _sidebarButtons)
        {
            sb.NormalBg = _palette.SurfaceBg;
            sb.HoverBg = _palette.HoverBg;
            sb.IconColor = _palette.TextSecondary;
        }

        _newTabPanel.ApplyTheme(_palette);
        _sidePanel.ApplyTheme(_palette);
        _devToolsPanel.ApplyTheme(_palette);
        _devToolsSplitter.BackColor = _palette.Border;
        RenderTabs();
        SyncAddressBar();
        SyncBookmarkStar();
        SyncZoomBadge();
        UpdateAdShieldBadge();
    }

    // ── CHROME-LIKE DOCKED DEVTOOLS (CDP) ───────────────────────────────────────
    private async Task ToggleDevToolsAsync()
    {
        if (_devToolsPanel.Visible)
        {
            CloseDevToolsPanel();
            return;
        }

        await OpenDevToolsPanelAsync();
    }

    private async Task OpenDevToolsPanelAsync()
    {
        _devToolsPanel.Visible = true;
        _devToolsSplitter.Visible = true;
        ApplyDevToolsDockMode(_devToolsPanel.DockMode);
        await _devToolsPanel.AttachToTabAsync(_activeTab);
    }

    private async Task InspectElementInDevToolsAsync(int clientX, int clientY)
    {
        await OpenDevToolsPanelAsync();
        await _devToolsPanel.InspectAtPointAsync(clientX, clientY);
    }

    private async Task StartElementPickerAsync()
    {
        await OpenDevToolsPanelAsync();
        await _devToolsPanel.ToggleElementPickerAsync();
    }

    private async Task ViewPageSourceAsync()
    {
        await OpenDevToolsPanelAsync();
        _devToolsPanel.SelectTab(4);
        await _devToolsPanel.RefreshSourcesListAsync();
    }

    private async Task HandleDevToolsElementPickedAsync(string json)
    {
        if (!_devToolsPanel.Visible)
            await OpenDevToolsPanelAsync();
        await _devToolsPanel.HandlePickedElementJsonAsync(json);
    }

    private void ApplyDevToolsDockMode(DevToolsDockMode mode)
    {
        _devToolsPanel.DockMode = mode;
        if (mode == DevToolsDockMode.Bottom)
        {
            _devToolsPanel.Dock = DockStyle.Bottom;
            _devToolsPanel.Height = 300;
            _devToolsSplitter.Dock = DockStyle.Bottom;
            _devToolsSplitter.Height = 5;
        }
        else
        {
            _devToolsPanel.Dock = DockStyle.Right;
            _devToolsPanel.Width = 540;
            _devToolsSplitter.Dock = DockStyle.Right;
            _devToolsSplitter.Width = 5;
        }
        _contentHost.BringToFront();
        PerformLayout();
    }

    private void CloseDevToolsPanel()
    {
        _devToolsPanel.Visible = false;
        _devToolsSplitter.Visible = false;
    }

    private async Task CheckUpdatesSilentlyAsync()
    {
        try
        {
            await Task.Delay(3500);
            if (IsDisposed) return;
            var res = await UpdateService.CheckForUpdatesAsync(_ctx.Settings.Version, _ctx.Storage.IsInstalledMode);
            if (IsDisposed || !res.UpdateAvailable) return;

            BeginInvoke(() =>
            {
                if (IsDisposed) return;
                _updateDownloadUrl = res.DirectDownloadUrl;
                _updateReleaseUrl = res.ReleaseUrl;
                _updateBannerText.Text = $"Yeni ED Browser sürümü yayınlandı: v{res.LatestVersion} (Mevcut: v{res.CurrentVersion})";
                _updateBanner.Visible = true;
                ShowToast("ED Browser Güncellemesi", $"Yeni sürüm hazır: v{res.LatestVersion}");
            });
        }
        catch { }
    }

    private void OnVpnFailoverPromoted(FreeVpnServer srv)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(() =>
            {
                if (IsDisposed) return;
                _ctx.Settings.ActiveFreeServerUrl = srv.ProxyUrl;
                _ctx.Settings.ActiveFreeServerLabel = srv.DisplayText;
                _ctx.Settings.ActiveFreeServerCountry = srv.CountryCode;
                _ctx.Storage.SaveSettings(_ctx.Settings);
                UpdateVpnBadge();
            });
        }
        catch { }
    }

    private readonly SemaphoreSlim _vpnRefreshLock = new(1, 1);

    private void OnVpnPoolExhausted()
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (!_ctx.Settings.VpnEnabled || _ctx.Settings.ProxyMode != ProxyMode.FreeCommunity) return;
        _ = EnsureHealthyFreeServerOnStartupAsync(forceRescan: true);
    }

    private async Task PrewarmFreeVpnPoolSilentlyAsync()
    {
        try
        {
            await Task.Delay(3000);
            if (IsDisposed) return;
            if (_ctx.CachedFreeVpnServers.Count > 0 &&
                (DateTime.UtcNow - _ctx.CachedFreeVpnServersUtc).TotalMinutes < 4)
                return;

            if (!await _vpnRefreshLock.WaitAsync(0)) return;
            try
            {
                var found = await ProxyService.DiscoverVerifiedFreeRelaysAsync(8, "ALL");
                if (IsDisposed || found.Count == 0) return;
                _ctx.CachedFreeVpnServers = found;
                _ctx.CachedFreeVpnServersUtc = DateTime.UtcNow;
                _ctx.VpnRouter.SetFreeFailoverPool(found);
            }
            finally
            {
                _vpnRefreshLock.Release();
            }
        }
        catch { }
    }

    private async Task EnsureHealthyFreeServerOnStartupAsync(bool forceRescan = false)
    {
        if (!await _vpnRefreshLock.WaitAsync(0)) return;
        try
        {
            var curUrl = _ctx.Settings.ActiveFreeServerUrl;
            bool ok = !forceRescan && !string.IsNullOrWhiteSpace(curUrl) && await ProxyService.VerifyRelayMultiSiteAsync(curUrl, 3500);
            if (!ok || !_ctx.VpnRouter.HasFailoverRoutes)
            {
                if (!IsDisposed && IsHandleCreated)
                {
                    try { BeginInvoke(() => { if (!IsDisposed) { _vpnBtn.LabelText = "VPN ⟳"; _vpnBtn.Invalidate(); } }); } catch { }
                }

                var found = await ProxyService.DiscoverVerifiedFreeRelaysAsync(8, _ctx.Settings.VpnPreferredRegion);
                if (IsDisposed) return;

                if (found.Count == 0)
                {
                    if (!ok && !_ctx.Settings.VpnKillSwitch && IsHandleCreated)
                    {
                        BeginInvoke(() =>
                        {
                            if (IsDisposed) return;
                            _ctx.Settings.VpnEnabled = false;
                            _ctx.VpnRouter.ApplySettings(_ctx.Settings);
                            _ctx.Storage.SaveSettings(_ctx.Settings);
                            UpdateVpnBadge();
                        });
                    }
                    else if (IsHandleCreated)
                    {
                        BeginInvoke(UpdateVpnBadge);
                    }
                    return;
                }

                _ctx.CachedFreeVpnServers = found;
                _ctx.CachedFreeVpnServersUtc = DateTime.UtcNow;
                _ctx.VpnRouter.SetFreeFailoverPool(found);
                if (!ok)
                {
                    var best = found[0];
                    SafeUiInvoke(() =>
                    {
                        _ctx.Settings.ActiveFreeServerUrl = best.ProxyUrl;
                        _ctx.Settings.ActiveFreeServerLabel = best.DisplayText;
                        _ctx.Settings.ActiveFreeServerCountry = best.CountryCode;
                        _ctx.VpnRouter.ApplySettings(_ctx.Settings);
                        _ctx.Storage.SaveSettings(_ctx.Settings);
                        UpdateVpnBadge();
                    });
                }
                else if (IsHandleCreated)
                {
                    BeginInvoke(UpdateVpnBadge);
                }
            }
        }
        catch { }
        finally
        {
            _vpnRefreshLock.Release();
        }
    }

    // ── v5 ADVANCED FEATURES (SITE EXCEPTIONS, SPLIT VIEW, PROFILES, MEDIA, SESSION, TASK MGR) ──
    private static string TryGetHost(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return string.Empty;
        return Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : string.Empty;
    }

    private void ShowSiteSecurityMenu()
    {
        var host = TryGetHost(_activeTab?.Url);
        var menu = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_palette), ShowImageMargin = false, Padding = new Padding(4) };
        var titleItem = new ToolStripMenuItem(string.IsNullOrEmpty(host) ? "Yeni Sekme (Yerel)" : $"Site: {host}") { Enabled = false };
        menu.Items.Add(titleItem);

        if (!string.IsNullOrEmpty(host))
        {
            bool adPaused = _ctx.Settings.AdBlockWhitelistHosts.Contains(host, StringComparer.OrdinalIgnoreCase);
            menu.Items.Add(adPaused ? $"Bu Sitede Reklam Engelleyiciyi Aç ({host})" : $"Bu Sitede Reklam Engelleyiciyi Duraklat ({host})", null, (_, _) =>
            {
                if (adPaused)
                    _ctx.Settings.AdBlockWhitelistHosts.RemoveAll(x => x.Equals(host, StringComparison.OrdinalIgnoreCase));
                else
                    _ctx.Settings.AdBlockWhitelistHosts.Add(host);
                _ctx.Storage.SaveSettings(_ctx.Settings);
                UpdateAdShieldBadge();
                _activeTab?.ReloadOrStop();
            });

            bool httpsBypass = _ctx.Settings.HttpsOnlyBypassHosts.Contains(host, StringComparer.OrdinalIgnoreCase);
            menu.Items.Add(httpsBypass ? "HTTPS-Only Zorlamasını Aç" : "Bu Sitede HTTP Bağlantısına İzin Ver", null, (_, _) =>
            {
                if (httpsBypass)
                    _ctx.Settings.HttpsOnlyBypassHosts.RemoveAll(x => x.Equals(host, StringComparison.OrdinalIgnoreCase));
                else
                    _ctx.Settings.HttpsOnlyBypassHosts.Add(host);
                _ctx.Storage.SaveSettings(_ctx.Settings);
            });

            bool fDark = IsHostForceDark(host);
            menu.Items.Add(fDark ? $"Bu Sitede Zorunlu Koyu Modu Kapat ({host})" : $"Bu Sitede Zorunlu Koyu Modu Aç ({host})", null, (_, _) =>
            {
                _ = ToggleForceDarkCurrentSiteAsync();
            });
        }

        menu.Items.Add(new ToolStripSeparator());
        if (_activeTab?.IsMobileEmulationActive == true)
        {
            menu.Items.Add("Masaüstü Görünümüne Dön (Telefon Modundan Çık)", null, (_, _) => _ = ApplyMobileProfileAsync(null));
        }
        var mobileSub = new ToolStripMenuItem(_activeTab?.IsMobileEmulationActive == true
            ? $"Telefon Modu: {_activeTab.ActiveMobileProfile!.ModelName} ✓"
            : "Telefon Modu — Mobil Görünüm (Ctrl+Shift+M)");
        foreach (var preset in MobileDeviceProfile.AllPresets)
        {
            var pr = preset;
            bool isCur = _activeTab?.ActiveMobileProfile?.Id == pr.Id;
            mobileSub.DropDownItems.Add(isCur ? $"✓ {pr.DisplayName}" : pr.DisplayName, null, (_, _) => _ = ApplyMobileProfileAsync(pr));
        }
        mobileSub.DropDownItems.Add(new ToolStripSeparator());
        mobileSub.DropDownItems.Add("Masaüstü Görünümüne Dön", null, (_, _) => _ = ApplyMobileProfileAsync(null));
        menu.Items.Add(mobileSub);

        menu.Items.Add("Telefona Gönder (QR Kod)", null, (_, _) => ShowQrCodeDialog());
        menu.Items.Add("TV'ye / Android'e Yayınla (Kalite Kayıpsız)", null, (_, _) => _ = ShowCastToTvDialogAsync());
        menu.Items.Add("Video Hız & Ses Yükseltici (%300)", null, (_, _) => ShowMediaBoostDialog());
        menu.Items.Add("Sayfa Değişiklik Takipçisi", null, (_, _) => OpenPageWatcherDialog());
        menu.Items.Add("Özel DNS (1.1.1.1) & Gizlilik Kalkanı", null, (_, _) => ShowVpnPrivacyPopup());
        menu.Items.Add("Okuyucu Modu (Ctrl+Alt+R)", null, async (_, _) =>
        {
            if (_activeTab is not null) await _activeTab.ToggleReaderModeAsync();
        });

        var r = _secBtn.RectangleToScreen(_secBtn.ClientRectangle);
        menu.Show(new Point(r.Left, r.Bottom + 4));
    }

    // ── v5.1 PRODUCTIVITY SUITE (COMMAND PALETTE, FORCE DARK, QR, MEDIA BOOST, WATCHER, MARKDOWN) ──
    private async Task ToggleMobileModeQuickAsync()
    {
        if (_activeTab is null || !_activeTab.HasNavigated) return;
        await ApplyMobileProfileAsync(_activeTab.IsMobileEmulationActive ? null : MobileDeviceProfile.AndroidPixel8);
    }

    private async Task ApplyMobileProfileAsync(MobileDeviceProfile? profile)
    {
        if (_activeTab is null || !_activeTab.HasNavigated) return;
        await _activeTab.SetMobileEmulationAsync(profile, reloadAfter: true);
        SyncMobileBanner();
        RenderTabs();
        if (profile is not null)
            ShowToast("Telefon Modu Aktif", $"{profile.DisplayName} (Gerçek CDP + Touch + Client Hints)");
        else
            ShowToast("Masaüstü Modu", "Sekme masaüstü görünümüne döndürüldü.");
    }

    private void SyncMobileBanner()
    {
        if (_activeTab is { IsMobileEmulationActive: true, ActiveMobileProfile: { } prof })
        {
            _mobileBannerText.Text = $"Telefon Modu Aktif: {prof.DisplayName}  (Ctrl+Shift+M)";
            _mobileBanner.Visible = true;
        }
        else
        {
            _mobileBanner.Visible = false;
        }
    }

    private bool IsHostForceDark(string host) =>
        _ctx.Settings.ForceDarkAllSites ||
        (!string.IsNullOrEmpty(host) && _ctx.Settings.ForceDarkHosts.Contains(host, StringComparer.OrdinalIgnoreCase));

    private async Task ToggleForceDarkCurrentSiteAsync()
    {
        if (_activeTab is null || !_activeTab.HasNavigated) return;
        var host = TryGetHost(_activeTab.Url);
        if (string.IsNullOrEmpty(host)) return;

        bool currentlyDark = _ctx.Settings.ForceDarkHosts.Contains(host, StringComparer.OrdinalIgnoreCase);
        if (currentlyDark)
            _ctx.Settings.ForceDarkHosts.RemoveAll(x => x.Equals(host, StringComparison.OrdinalIgnoreCase));
        else
            _ctx.Settings.ForceDarkHosts.Add(host);

        _ctx.Storage.SaveSettings(_ctx.Settings);
        await _activeTab.ApplyForceDarkModeAsync(!currentlyDark);
    }

    private void ShowQrCodeDialog()
    {
        if (_activeTab is null || string.IsNullOrWhiteSpace(_activeTab.Url))
        {
            MessageBox.Show(this, "QR kod oluşturmak için önce bir web sayfası açın.", "Telefona Gönder", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var dlg = new QrCodePopup(_activeTab.Title, _activeTab.Url, _palette);
        dlg.ShowDialog(this);
    }

    private void OnTabMediaStreamDetected(BrowserTab tab, string streamUrl)
    {
        if (tab != _activeTab) return;
        UpdateStreamBannerForActiveTab();
    }

    private void UpdateStreamBannerForActiveTab()
    {
        bool isDirectTab = _activeTab?.Url?.StartsWith("http://127.0.0.1:", StringComparison.OrdinalIgnoreCase) ?? false;
        if (_isFullscreen || _activeTab is null || isDirectTab)
        {
            _streamDrawer.Visible = false;
            return;
        }
        if (!_streamDrawerPinnedByUser && _activeTab.DetectedMediaCount == 0)
        {
            _streamDrawer.Visible = false;
            return;
        }
        if (!_streamDrawerPinnedByUser &&
            !string.IsNullOrEmpty(_dismissedStreamBannerUrl) &&
            string.Equals(_dismissedStreamBannerUrl, _activeTab.Url, StringComparison.OrdinalIgnoreCase))
        {
            _streamDrawer.Visible = false;
            return;
        }

        _streamDrawer.Visible = true;
        _ = RefreshStreamDrawerCardsAsync();
    }

    private async Task RefreshStreamDrawerCardsAsync()
    {
        if (_activeTab is null || IsDisposed) return;
        var pageUrl = _activeTab.Url ?? string.Empty;
        var streams = await _activeTab.DetectPageVideoUrlsAsync();
        if (IsDisposed) return;

        var probed = streams.Count > 0
            ? await Task.WhenAll(streams.Take(12).Select(u => StreamSnifferHelper.ProbeStreamInfoAsync(u, pageUrl)))
            : Array.Empty<StreamProbeInfo>();
        if (IsDisposed) return;

        bool hideShort = _streamHideShortAdsChk.Checked;
        int hiddenCount = 0;
        var visible = new List<StreamProbeInfo>();
        foreach (var info in probed)
        {
            if (hideShort && info.IsShortAdClip)
            {
                hiddenCount++;
                continue;
            }
            visible.Add(info);
        }

        if (visible.Count == 0 && !_streamDrawerPinnedByUser)
        {
            _streamDrawer.Visible = false;
            return;
        }

        _streamDrawerTitle.Text = visible.Count > 0
            ? $"🎬 Yakalanan Videolar ({visible.Count})"
            : "🎬 Yakalanan Videolar";

        _streamDrawerList.SuspendLayout();
        try
        {
            foreach (Control old in _streamDrawerList.Controls.Cast<Control>().ToArray()) old.Dispose();
            _streamDrawerList.Controls.Clear();

            if (visible.Count == 0)
            {
                var emptyText = hiddenCount > 0
                    ? $"{hiddenCount} kısa reklam videosu (< 2 dk) gizlendi.\nAna video başlayınca burada görünecek (veya üstteki kutuyu kaldır)."
                    : "Henüz video akışı yakalanmadı.\nSayfada videoyu oynatıp 🔄 tıkla veya aşağıya .m3u8/.mp4 adresi yapıştır.";
                _streamDrawerList.Controls.Add(new Label
                {
                    Text = emptyText,
                    Width = 254,
                    Height = 68,
                    Font = new Font("Segoe UI", 8.25f),
                    ForeColor = _palette.TextMuted,
                    UseMnemonic = false
                });
                return;
            }

            foreach (var info in visible.Take(10))
            {
                var sUrl = info.Url;
                var host = Uri.TryCreate(sUrl, UriKind.Absolute, out var u) ? u.Host : "";
                var file = Uri.TryCreate(sUrl, UriKind.Absolute, out var u2) ? Path.GetFileName(u2.AbsolutePath) : sUrl;
                if (string.IsNullOrWhiteSpace(file)) file = host;
                if (file.Length > 34) file = file[..34] + "…";

                var metaParts = new List<string> { info.Kind };
                if (!string.IsNullOrWhiteSpace(info.QualityLabel)) metaParts.Add(info.QualityLabel);
                var durText = info.FormatDuration();
                if (!string.IsNullOrWhiteSpace(durText)) metaParts.Add(durText);
                else if (!string.IsNullOrWhiteSpace(host)) metaParts.Add(host);

                var card = new ModernCardPanel
                {
                    Width = 256,
                    Height = 84,
                    Margin = new Padding(0, 0, 0, 8),
                    Padding = new Padding(8),
                    FillColor = _palette.ElevatedBg,
                    BorderColor = _palette.Border
                };

                var badgeLbl = new Label
                {
                    Text = string.Join("  •  ", metaParts),
                    Location = new Point(8, 6),
                    Size = new Size(240, 17),
                    Font = new Font("Segoe UI", 7.75f, FontStyle.Bold),
                    ForeColor = _palette.Accent,
                    BackColor = Color.Transparent,
                    AutoEllipsis = true,
                    UseMnemonic = false
                };
                var nameLbl = new Label
                {
                    Text = file,
                    Location = new Point(8, 24),
                    Size = new Size(240, 18),
                    Font = new Font("Segoe UI", 8f),
                    ForeColor = _palette.TextPrimary,
                    BackColor = Color.Transparent,
                    AutoEllipsis = true,
                    UseMnemonic = false
                };

                var targetUrl = sUrl;
                var playSameBtn = new ModernButton
                {
                    Text = "▶ Aynı Pencerede",
                    Primary = true,
                    Location = new Point(8, 48),
                    Size = new Size(124, 28)
                };
                playSameBtn.Click += (_, _) => _ = PlayStreamDirectAsync(targetUrl, inNewTab: false);

                var playTabBtn = new ModernButton
                {
                    Text = "+Sekme",
                    Location = new Point(136, 48),
                    Size = new Size(56, 28)
                };
                playTabBtn.Click += (_, _) => _ = PlayStreamDirectAsync(targetUrl, inNewTab: true);

                var copyBtn = new ModernButton
                {
                    Text = "📋",
                    Location = new Point(196, 48),
                    Size = new Size(26, 28)
                };
                copyBtn.Click += (_, _) => { try { Clipboard.SetText(targetUrl); } catch { } };

                var castBtn = new ModernButton
                {
                    Text = "📺",
                    Location = new Point(224, 48),
                    Size = new Size(26, 28)
                };
                castBtn.Click += (_, _) => _ = ShowCastToTvDialogAsync();

                card.Controls.AddRange(new Control[] { badgeLbl, nameLbl, playSameBtn, playTabBtn, copyBtn, castBtn });
                _streamDrawerList.Controls.Add(card);
            }

            if (hiddenCount > 0)
            {
                _streamDrawerList.Controls.Add(new Label
                {
                    Text = $"🛡 {hiddenCount} kısa reklam videosu (< 2 dk) filtrelendi.",
                    Width = 254,
                    Height = 20,
                    Font = new Font("Segoe UI", 7.75f),
                    ForeColor = _palette.Green,
                    UseMnemonic = false
                });
            }
        }
        finally
        {
            _streamDrawerList.ResumeLayout();
        }
    }

    private async Task PlayStreamDirectAsync(string streamUrl, bool inNewTab)
    {
        try
        {
            var streams = _activeTab is not null
                ? await _activeTab.DetectPageVideoUrlsAsync()
                : new List<string>();
            if (!string.IsNullOrWhiteSpace(streamUrl) && !streams.Contains(streamUrl, StringComparer.OrdinalIgnoreCase))
                streams.Insert(0, streamUrl);

            var pageUrl = _activeTab?.Url ?? string.Empty;
            var pageTitle = _activeTab?.Title ?? "Doğrudan Video Oynatıcı";

            var (capturedRef, isHlsFromMeta) = _activeTab is not null
                ? _activeTab.GetStreamMetadata(streamUrl)
                : (string.Empty, false);
            var effectiveReferer = !string.IsNullOrWhiteSpace(capturedRef) ? capturedRef : pageUrl;

            var cookieHeader = _activeTab is not null ? await _activeTab.GetCookieHeaderForUrlAsync(streamUrl) : string.Empty;

            // Prepare Referer + Cookie + 1.1.1.1 DoH relay silently in background (NEVER shown in address bar!)
            _directPlayerServer.SetCookieHeader(cookieHeader);
            _directPlayerServer.SetCandidateStreams(streams);
            _directPlayerServer.StartOrUpdate(streamUrl, effectiveReferer, pageTitle);
            var relayStreamUrl = _directPlayerServer.LocalStreamUrl;

            _streamDrawerPinnedByUser = false;
            _streamDrawer.Visible = false;

            bool isHls = isHlsFromMeta ||
                         streamUrl.Contains(".m3u8", StringComparison.OrdinalIgnoreCase) ||
                         streamUrl.Contains(".m3u", StringComparison.OrdinalIgnoreCase);
            bool preferRelay = !string.IsNullOrWhiteSpace(effectiveReferer) &&
                               effectiveReferer.StartsWith("http", StringComparison.OrdinalIgnoreCase);

            var html = LocalLanCastServer.BuildDirectPlayerHtml(
                streamUrl,
                pageTitle,
                streams,
                relayStreamUrl,
                forceHls: isHls,
                preferRelayFirst: preferRelay);

            if (!inNewTab && _activeTab is not null)
            {
                await _activeTab.OpenDirectPlayerHtmlInTabAsync(html, streamUrl, returnPageUrl: pageUrl);
                return;
            }

            await AddTabAsync(null);
            if (_activeTab is not null)
                await _activeTab.OpenDirectPlayerHtmlInTabAsync(html, streamUrl, returnPageUrl: pageUrl);
        }
        catch { }
    }

    private async Task ShowDirectStreamPlayerAsync(string? explicitUrl = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitUrl))
        {
            await PlayStreamDirectAsync(explicitUrl, inNewTab: false);
            return;
        }
        _streamDrawerPinnedByUser = true;
        _dismissedStreamBannerUrl = string.Empty;
        _streamDrawer.Visible = true;
        await RefreshStreamDrawerCardsAsync();
    }

    private async Task ShowCastToTvDialogAsync()
    {
        if (_activeCastDialog is { IsDisposed: false })
        {
            if (!_activeCastDialog.Visible) _activeCastDialog.Show(this);
            if (_activeCastDialog.WindowState == FormWindowState.Minimized)
                _activeCastDialog.WindowState = FormWindowState.Normal;
            _activeCastDialog.BringToFront();
            _activeCastDialog.Activate();
            return;
        }

        var detected = _activeTab is { HasNavigated: true }
            ? await _activeTab.DetectPageVideoUrlsAsync()
            : new List<string>();
        if (IsDisposed) return;

        var dlg = new CastToTvDialog(
            _palette,
            _activeTab?.Title ?? "ED Browser Yayını",
            _activeTab?.Url ?? "",
            detected,
            _ctx.LanCastServer,
            autoScanOnShow: true,
            captureTabJpegAsync: _activeTab is not null ? _activeTab.CaptureVisibleViewportJpegAsync : null);

        dlg.CastStateChanged += (active, devName) =>
        {
            if (IsDisposed || !IsHandleCreated) return;
            BeginInvoke(() =>
            {
                if (IsDisposed) return;
                _castBanner.Visible = active;
                _castBannerText.Text = active
                    ? $"TV Yayını Aktif → {devName}  (Tarayıcıyı normal şekilde kullanmaya devam edebilirsin)"
                    : "TV Yayını Aktif";
                _castBtn.IconColor = active ? _palette.Green : _palette.Accent;
                _castBtn.SetTooltip(active
                    ? $"TV Yayını Aktif: {devName} (Yönetmek / Durdurmak için tıkla)"
                    : "TV'ye / Android'e Yayınla — Kalite Kayıpsız (Ctrl+Shift+U)");
                _castBtn.Invalidate();
            });
        };
        dlg.FormClosed += (_, _) =>
        {
            if (_activeCastDialog == dlg) _activeCastDialog = null;
            if (!IsDisposed)
            {
                _castBanner.Visible = false;
                _castBtn.IconColor = _palette.Accent;
                _castBtn.Invalidate();
            }
        };

        _activeCastDialog = dlg;
        // Modeless Show(this) so the browser stays 100% interactive while casting!
        dlg.Show(this);
    }

    private void ShowMediaBoostDialog()
    {
        if (_activeTab is null || !_activeTab.HasNavigated)
        {
            MessageBox.Show(this, "Video/ses ayarı için önce bir sayfa açın.", "Video Hız & Ses Yükseltici", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var dlg = new MediaBoostPopup(_activeTab.PlaybackSpeed, _activeTab.VolumeBoostPercent, _palette, (spd, vol) =>
        {
            if (_activeTab is not null)
                _ = _activeTab.ApplyMediaBoostAsync(spd, vol);
        });
        dlg.ShowDialog(this);
    }

    private void OpenPageWatcherDialog()
    {
        using var dlg = new PageWatcherDialog(
            _ctx.PageWatcher,
            _palette,
            _activeTab?.Title ?? "",
            _activeTab?.Url ?? "",
            url => _ = AddTabAsync(url));
        dlg.ShowDialog(this);
    }

    private async Task ExportActiveArticleMarkdownAsync()
    {
        if (_activeTab is null || !_activeTab.HasNavigated) return;
        using var sfd = new SaveFileDialog
        {
            Title = "Makaleyi Temiz Markdown / Metin Olarak Kaydet",
            Filter = "Markdown Belgesi (*.md)|*.md|Düz Metin (*.txt)|*.txt",
            FileName = SanitizeFileName(_activeTab.Title) + ".md"
        };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;

        bool asMd = !sfd.FileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
        var content = await _activeTab.ExtractCleanArticleAsync(asMd);
        if (string.IsNullOrWhiteSpace(content))
        {
            MessageBox.Show(this, "Bu sayfadan çıkarılabilir metin bulunamadı.", "Makale Kaydet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await File.WriteAllTextAsync(sfd.FileName, content, new System.Text.UTF8Encoding(false));
        ShowToast("Makale Kaydedildi", Path.GetFileName(sfd.FileName));
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string((name ?? "makale").Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        if (cleaned.Length > 60) cleaned = cleaned[..60].Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "makale" : cleaned;
    }

    private void ShowCommandPalette()
    {
        var entries = new List<CommandPaletteEntry>();

        // 1. Browser Commands
        entries.Add(new("Komut", "Yeni Sekme Aç", "Boş yeni sekme", "Ctrl+T", () => _ = AddTabAsync()));
        entries.Add(new("Komut", "Özel DNS (1.1.1.1) & Gizlilik Kalkanı", "one.one.one.one DoH, AdGuard, Quad9 & Proxy", "", ShowVpnPrivacyPopup));
        entries.Add(new("Komut", "Bu Sitede Zorunlu Koyu Mod", "Açık siteyi göz dostu koyu moda çevir", "", () => _ = ToggleForceDarkCurrentSiteAsync()));
        entries.Add(new("Komut", "Telefon Modu — Android Pixel 8", "Gerçek mobil UA + Client Hints + Touch", "Ctrl+Shift+M", () => _ = ApplyMobileProfileAsync(MobileDeviceProfile.AndroidPixel8)));
        entries.Add(new("Komut", "Telefon Modu — iPhone 15 Pro", "iOS 17 Safari mobil görünüm + Touch", "", () => _ = ApplyMobileProfileAsync(MobileDeviceProfile.IPhone15Pro)));
        entries.Add(new("Komut", "Tablet Modu — iPad Air", "820×1180 tablet görünümü", "", () => _ = ApplyMobileProfileAsync(MobileDeviceProfile.IPadAir)));
        entries.Add(new("Komut", "Masaüstü Görünümüne Dön", "Aktif sekmede telefon modunu kapat", "", () => _ = ApplyMobileProfileAsync(null)));
        entries.Add(new("Komut", "Telefona Gönder (QR Kod)", "Açık sayfanın çevrimdışı QR kodunu göster", "", ShowQrCodeDialog));
        entries.Add(new("Komut", "TV'ye / Android'e Yayınla (Kalite Kayıpsız)", "DLNA / UPnP Smart TV + Yerel Ağ QR yayını", "Ctrl+Shift+U", () => _ = ShowCastToTvDialogAsync()));
        entries.Add(new("Komut", "Doğrudan Video Oynatıcı (M3U8 / MP4)", "Yakalanan videoyu reklamsız doğrudan oynat", "", () => _ = ShowDirectStreamPlayerAsync()));
        entries.Add(new("Komut", "Video Hız & Ses Yükseltici (%300)", "Oynatma hızı (0.5x–3x) & ses artırma", "", ShowMediaBoostDialog));
        entries.Add(new("Komut", "Sayfa Değişiklik Takipçisi", "Fiyat / duyuru / içerik izleyici", "", OpenPageWatcherDialog));
        entries.Add(new("Komut", "Makaleyi Markdown / Metin Kaydet", "Temiz .md veya .txt dışa aktar", "", () => _ = ExportActiveArticleMarkdownAsync()));
        entries.Add(new("Komut", "Sayfayı Türkçeye Çevir", "Chrome tarzı yerinde çeviri", "", () => _ = TranslateActiveTabAsync("tr")));
        entries.Add(new("Komut", "Okuyucu Modu", "Reklamsız temiz okuma görünümü", "Ctrl+Alt+R", () => { if (_activeTab is not null) _ = _activeTab.ToggleReaderModeAsync(); }));
        entries.Add(new("Komut", "Bölünmüş Ekran (Split View)", "İki siteyi yan yana aç", "Ctrl+Shift+X", () => _ = ToggleSplitViewAsync()));
        entries.Add(new("Komut", "Dikey Sekmeler", "Sekme çubuğunu sola al / üste al", "Ctrl+Shift+V", ToggleVerticalTabs));
        entries.Add(new("Komut", "Temayı Değiştir (Koyu / Aydınlık)", "Tarayıcı arayüz teması", "", ToggleThemeQuick));
        entries.Add(new("Komut", "Yer İmleri Yöneticisi", "Klasörler ve sürükle-bırak düzenleyici", "Ctrl+Shift+O", OpenBookmarkManager));
        entries.Add(new("Komut", "Eklentiler ve Mağaza", "Chrome Web Store / Edge Add-ons", "Ctrl+Shift+E", OpenExtensionsDialog));
        entries.Add(new("Komut", "RAM Optimize Et", "Arka plan sekmelerini uyut ve bellek boşalt", "", () => _ = OptimizeRamNowAsync()));
        entries.Add(new("Komut", "Görev Yöneticisi", "Sekme bellek kullanımları", "Shift+Esc", OpenTaskManager));
        entries.Add(new("Komut", "Ekran Görüntüsü Al", "Görünür alan veya tam sayfa", "Ctrl+Shift+S", ShowScreenshotMenu));
        entries.Add(new("Komut", "Tarama Verilerini Temizle", "Geçmiş, önbellek ve çerezler", "Ctrl+Shift+Del", OpenClearBrowsingDataDialog));
        entries.Add(new("Komut", "Ayarlar", "Tüm tarayıcı ayarları", "Ctrl+,", OpenSettings));

        // 2. Open Tabs
        foreach (var t in _tabs)
        {
            var tab = t;
            entries.Add(new("Sekme", string.IsNullOrWhiteSpace(tab.Title) ? "Yeni Sekme" : tab.Title, tab.Url, "", () => _ = SwitchToTabAsync(tab)));
        }

        // 3. Bookmarks (flattened recursively)
        void CollectBookmarks(IEnumerable<BookmarkItem> list)
        {
            foreach (var b in list)
            {
                if (b.IsFolder) CollectBookmarks(b.Children);
                else if (!string.IsNullOrWhiteSpace(b.Url))
                {
                    var u = b.Url;
                    entries.Add(new("Yer İmi", b.Name, u, "", () => _ = NavigateActiveAsync(u)));
                }
            }
        }
        CollectBookmarks(_ctx.Bookmarks);

        // 4. Recent History
        foreach (var h in _ctx.History.Take(25))
        {
            var u = h.Url;
            entries.Add(new("Geçmiş", string.IsNullOrWhiteSpace(h.Title) ? u : h.Title, u, "", () => _ = NavigateActiveAsync(u)));
        }

        var palette = new CommandPalettePopup(this, _palette, entries);
        palette.Show(this);
    }

    private void UpdateMediaBadge()
    {
        bool anyAudio = _tabs.Any(t => t.IsPlayingAudio);
        _mediaBtn.IconColor = anyAudio ? _palette.Accent : _palette.TextSecondary;
    }

    private void ShowMediaHubPopup()
    {
        var menu = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_palette), ShowImageMargin = false, Padding = new Padding(4) };
        var audioTabs = _tabs.Where(t => t.IsPlayingAudio || t.IsMuted || t.HasNavigated).Take(8).ToList();
        if (audioTabs.Count == 0)
        {
            menu.Items.Add("Oynatılan medya yok").Enabled = false;
        }
        else
        {
            foreach (var tab in audioTabs)
            {
                var t = tab;
                var label = string.IsNullOrWhiteSpace(t.Title) ? t.Url : t.Title;
                if (label.Length > 34) label = label[..34] + "…";
                var sub = new ToolStripMenuItem($"{(t.IsMuted ? "Sessiz" : t.IsPlayingAudio ? "Çalıyor" : "Sekme")} • {label}");
                sub.DropDownItems.Add("Oynat / Duraklat", null, async (_, _) => await t.ToggleMediaPlayPauseAsync());
                sub.DropDownItems.Add(t.IsMuted ? "Sesi Aç" : "Sesi Kapat", null, (_, _) => t.ToggleMute());
                sub.DropDownItems.Add("Resim İçinde Resim (PiP)", null, async (_, _) => await t.TogglePictureInPictureAsync());
                sub.DropDownItems.Add("Sekmeye Git", null, async (_, _) => await SwitchToTabAsync(t));
                menu.Items.Add(sub);
            }
        }
        var r = _mediaBtn.RectangleToScreen(_mediaBtn.ClientRectangle);
        menu.Show(new Point(r.Left, r.Bottom + 4));
    }

    private void RefreshPinnedExtensionsStrip()
    {
        foreach (Control old in _extIconsHost.Controls.Cast<Control>().ToArray()) old.Dispose();
        _extIconsHost.Controls.Clear();
        var pinned = _ctx.Extensions.Items.Where(e => e.Enabled && !string.IsNullOrEmpty(e.PopupPath)).Take(3).ToList();
        _extIconsHost.Visible = pinned.Count > 0;
        foreach (var ext in pinned)
        {
            var eItem = ext;
            var btn = new IconButton
            {
                IconType = VectorIcon.Puzzle,
                Size = new Size(28, 30),
                IconSizePx = 14,
                CornerRadius = 7,
                NormalBg = _palette.SurfaceBg,
                HoverBg = _palette.HoverBg,
                IconColor = _palette.Accent,
                Margin = new Padding(1, 0, 1, 0)
            };
            btn.SetTooltip($"{eItem.Name} (Aç)");
            btn.Click += (_, _) =>
            {
                var pt = btn.RectangleToScreen(btn.ClientRectangle);
                var pop = new ExtensionPopupForm(_ctx, eItem, _palette, new Point(pt.Right, pt.Bottom + 6));
                pop.Show(this);
            };
            _extIconsHost.Controls.Add(btn);
        }
    }

    private void ShowProfileMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_palette), ShowImageMargin = false, Padding = new Padding(4) };
        var profiles = _ctx.Profiles.LoadProfiles();
        var curId = _ctx.Storage.ActiveProfileId;

        foreach (var prof in profiles)
        {
            var p = prof;
            bool isCur = p.Id.Equals(curId, StringComparison.OrdinalIgnoreCase);
            var mi = new ToolStripMenuItem($"{(isCur ? "✓ " : "")}{p.Name}") { Enabled = !isCur };
            mi.Click += (_, _) => ProfileManagerService.LaunchProfileWindow(p.Id);
            menu.Items.Add(mi);
        }

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("+ Yeni Profil Oluştur…", null, (_, _) =>
        {
            var name = PromptDialog.Show(this, "Yeni Kullanıcı Profili", "Profil adı (ör: İş, Kişisel, Test):", "", _palette);
            if (!string.IsNullOrWhiteSpace(name))
            {
                var created = _ctx.Profiles.CreateProfile(name.Trim());
                ProfileManagerService.LaunchProfileWindow(created.Id);
            }
        });
        if (!curId.Equals("default", StringComparison.OrdinalIgnoreCase))
        {
            menu.Items.Add("Bu Profili Sil", null, (_, _) =>
            {
                if (_ctx.Profiles.DeleteProfile(curId))
                    ShowToast("Profil Silindi", "Bu pencere kapatılabilir.");
            });
        }

        var r = _moreBtn.RectangleToScreen(_moreBtn.ClientRectangle);
        menu.Show(new Point(r.Right - 180, r.Bottom + 4));
    }

    private void OpenTaskManager()
    {
        using var dlg = new TaskManagerDialog(
            _palette,
            () => _tabs.AsReadOnly(),
            CloseTabAsync,
            RefreshMemoryBadge);
        dlg.ShowDialog(this);
    }

    private void ToggleVerticalTabs()
    {
        _ctx.Settings.UseVerticalTabs = !_ctx.Settings.UseVerticalTabs;
        _ctx.Storage.SaveSettings(_ctx.Settings);
        _verticalTabBar.Visible = _ctx.Settings.UseVerticalTabs;
        _tabBar.Visible = !_ctx.Settings.UseVerticalTabs;
        RenderTabs();
    }

    private async Task ToggleSplitViewAsync()
    {
        if (_splitPane.Visible)
        {
            _splitPane.Visible = false;
            _splitSplitter.Visible = false;
            _splitBtn.IsActive = false;
            return;
        }

        _splitPane.Width = Math.Max(340, Width / 2 - 40);
        _splitSplitter.Visible = true;
        _splitPane.Visible = true;
        _splitBtn.IsActive = true;
        _contentHost.BringToFront();

        if (_splitTab is null)
        {
            _splitTab = new BrowserTab(_ctx, _splitWebHost, _incognito, _incognitoDir);
            _splitTab.StateChanged += t => SafeUiInvoke(() =>
            {
                if (!_splitUrlBox.Focused && !string.IsNullOrWhiteSpace(t.Url))
                    _splitUrlBox.Text = t.Url;
            });
            _splitTab.OpenNewTabRequested += (_t, u) => SafeUiInvoke(() => { _ = AddTabAsync(u); });
            var startUrl = !string.IsNullOrWhiteSpace(_activeTab?.Url) ? _activeTab.Url : _ctx.Settings.HomePage;
            _splitUrlBox.Text = startUrl;
            await _splitTab.NavigateAsync(startUrl);
        }
        else
        {
            await _splitTab.ActivateAsync();
        }
    }

    private async Task NavigateSplitAsync(string input)
    {
        if (_splitTab is null) return;
        var target = _ctx.NormalizeUrlOrSearch(input);
        if (string.IsNullOrWhiteSpace(target)) return;
        await _splitTab.NavigateAsync(target);
    }

    private async Task SwapSplitViewsAsync()
    {
        if (_activeTab is null || _splitTab is null) return;
        var leftUrl = _activeTab.Url;
        var rightUrl = _splitTab.Url;
        if (!string.IsNullOrWhiteSpace(rightUrl))
            await NavigateActiveAsync(rightUrl);
        if (!string.IsNullOrWhiteSpace(leftUrl))
            await NavigateSplitAsync(leftUrl);
    }

    private void SaveCurrentSession()
    {
        if (_incognito) return;
        try
        {
            var sess = new SavedSession
            {
                ActiveIndex = _activeTab is null ? 0 : Math.Max(0, _tabs.IndexOf(_activeTab))
            };
            foreach (var t in _tabs)
            {
                sess.Tabs.Add(new SessionTabState
                {
                    Url = t.Url,
                    Title = t.Title,
                    IsPinned = t.IsPinned,
                    GroupName = t.GroupName,
                    GroupColorHex = t.GroupColor.IsEmpty ? "" : ColorTranslator.ToHtml(t.GroupColor)
                });
            }
            _ctx.Storage.SaveSession(sess);
        }
        catch { }
    }

    private async Task<bool> RestorePreviousSessionAsync()
    {
        var sess = _ctx.Storage.LoadSession();
        if (sess.Tabs.Count == 0 || !sess.Tabs.Any(x => !string.IsNullOrWhiteSpace(x.Url)))
            return false;

        int activeIdx = Math.Clamp(sess.ActiveIndex, 0, sess.Tabs.Count - 1);
        for (int i = 0; i < sess.Tabs.Count; i++)
        {
            var st = sess.Tabs[i];
            var tab = new BrowserTab(_ctx, _contentHost, _incognito, _incognitoDir)
            {
                IsPinned = st.IsPinned,
                GroupName = st.GroupName
            };
            if (!string.IsNullOrWhiteSpace(st.GroupColorHex))
            {
                try { tab.GroupColor = ColorTranslator.FromHtml(st.GroupColorHex); } catch { }
            }
            WireBrowserTabEvents(tab);

            _tabs.Add(tab);
            if (i == activeIdx && !string.IsNullOrWhiteSpace(st.Url))
                await tab.NavigateAsync(st.Url);
            else if (!string.IsNullOrWhiteSpace(st.Url))
                tab.SetRestoredStub(st.Title, st.Url);
        }

        if (_tabs.Count > 0)
        {
            await SwitchToTabAsync(_tabs[Math.Clamp(activeIdx, 0, _tabs.Count - 1)]);
            return true;
        }
        return false;
    }

    private void CleanupOnExit()
    {
        SaveCurrentSession();
        if (_faviconUpdatedHandler is not null)
            _ctx.Favicons.FaviconUpdated -= _faviconUpdatedHandler;
        _ctx.VpnRouter.FailoverServerPromoted -= OnVpnFailoverPromoted;
        _ctx.VpnRouter.PoolExhausted -= OnVpnPoolExhausted;
        try { _activeCastDialog?.ForceCloseAndDispose(); } catch { }
        try { _directPlayerServer.Dispose(); } catch { }
        _memoryTimer.Stop();
        _memoryTimer.Dispose();
        _vpnRefreshLock.Dispose();
        _autocompletePopup.Dispose();
        _activeAppMenu?.SafeClose();
        _activeVpnPopup?.SafeClose();
        _bmHoverTimer?.Stop();
        _bmHoverTimer?.Dispose();
        _splitTab?.Dispose();
        if (_notifyIcon is not null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }

        if (_ctx.Settings.ClearDataOnExit && !_incognito)
            _ctx.History.Clear();

        foreach (var tab in _tabs.ToList())
            tab.Dispose();
        _tabs.Clear();

        if (!_incognito)
            _ctx.SaveAll();
        else if (_incognitoDir is not null)
        {
            try
            {
                if (Directory.Exists(_incognitoDir))
                    Directory.Delete(_incognitoDir, recursive: true);
            }
            catch { }
        }
    }

    private static Icon LoadEmbeddedIcon()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            var resName = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("edbrowser.ico", StringComparison.OrdinalIgnoreCase));
            if (resName is not null)
            {
                using var s = asm.GetManifestResourceStream(resName);
                if (s is not null) return new Icon(s);
            }
        }
        catch { }
        return SystemIcons.Application;
    }

    public static int RunSelfTests(string? logPath = null)
    {
        int failed = 0;
        var logLines = new List<string>();
        void Log(string line)
        {
            Console.WriteLine(line);
            logLines.Add(line);
        }
        void Assert(bool cond, string name)
        {
            Log($"{(cond ? "[PASS]" : "[FAIL]")} {name}");
            if (!cond) failed++;
        }

        try
        {
            // 1. Test BookmarkBarControl direct mouse-capture drag-and-drop (reorder + folder drop)
            using (var host = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000), Size = new Size(1000, 100), ShowInTaskbar = false })
            using (var bar = new BookmarkBarControl { Width = 960 })
            {
                var bms = new List<BookmarkItem>
                {
                    new() { Type = "bookmark", Name = "Google", Url = "https://google.com" },
                    new() { Type = "bookmark", Name = "GitHub", Url = "https://github.com" },
                    new() { Type = "bookmark", Name = "YouTube", Url = "https://youtube.com" },
                    new() { Type = "folder", Name = "Araçlar", Children = new List<BookmarkItem>() }
                };
                bar.SetBookmarks(bms);
                host.Controls.Add(bar);
                host.Show();
                Application.DoEvents();

                Assert(bar.VisibleCount == 4, "BookmarkBarControl renders all 4 sample items");

                var rect2 = bar.GetItemClientRect(2);
                var dropRight = new Point(rect2.Right + 6, rect2.Top + rect2.Height / 2);
                bool moved1 = bar.PerformDragDropSimulation(0, dropRight);
                Assert(moved1 && bms[0].Name == "GitHub" && bms[1].Name == "YouTube" && bms[2].Name == "Google",
                    $"Drag forward reorder [Google -> after YouTube] => [{string.Join(", ", bms.Select(x => x.Name))}]");

                var rect0 = bar.GetItemClientRect(0);
                var dropLeft = new Point(rect0.Left - 2, rect0.Top + rect0.Height / 2);
                bool moved2 = bar.PerformDragDropSimulation(2, dropLeft);
                Assert(moved2 && bms[0].Name == "Google" && bms[1].Name == "GitHub" && bms[2].Name == "YouTube",
                    $"Drag backward reorder [Google -> before GitHub] => [{string.Join(", ", bms.Select(x => x.Name))}]");

                var folderRect = bar.GetItemClientRect(3);
                var folderCenter = new Point(folderRect.Left + folderRect.Width / 2, folderRect.Top + folderRect.Height / 2);
                bool moved3 = bar.PerformDragDropSimulation(0, folderCenter);
                Assert(moved3 && bms.Count == 3 && bms[2].Children.Count == 1 && bms[2].Children[0].Name == "Google",
                    "Drag bookmark onto folder moves item into Folder.Children");

                // Test draggable BookmarkFolderPopup reorder & external drag out onto BookmarkBarControl
                var folderList = new List<BookmarkItem>
                {
                    new() { Type = "bookmark", Name = "A", Url = "https://a.example" },
                    new() { Type = "bookmark", Name = "B", Url = "https://b.example" },
                    new() { Type = "bookmark", Name = "C", Url = "https://c.example" }
                };
                bms.Add(new BookmarkItem { Type = "folder", Name = "TestKlasör", Children = folderList });
                bar.SetBookmarks(bms);
                using (var fpop = new BookmarkFolderPopup(
                    host, folderList, "TestKlasör", ThemeService.Dark, new Point(-32000, -32000), Rectangle.Empty,
                    bar, null, _ => { }, _ => { }, _ => { }, _ => { }, _ => { }, () => { }, enableOutsideDismiss: false))
                {
                    fpop.Show(host);
                    Application.DoEvents();
                    bool popMoved = fpop.PerformDragDropSimulation(0, 3);
                    Assert(popMoved && folderList[0].Name == "B" && folderList[1].Name == "C" && folderList[2].Name == "A",
                        "BookmarkFolderPopup drag-and-drop reorders items inside folder");
                    fpop.CloseTree();
                }

                var extScreenPt = bar.PointToScreen(new Point(bar.GetItemClientRect(0).Left + 2, 17));
                var pulledItem = folderList[0];
                bool extOk = bar.CommitExternalDrop(pulledItem, extScreenPt);
                Assert(extOk && bms[0].Id == pulledItem.Id && folderList.All(x => x.Id != pulledItem.Id),
                    "BookmarkBarControl CommitExternalDrop pulls item from folder onto bar");

                host.Close();
            }

            // 2. Test DevToolsPanel tabs, dock mode, and theme switch
            using (var dt = new DevToolsPanel { Size = new Size(500, 700) })
            {
                dt.PopulatePreviewSampleData();
                for (int t = 0; t <= 4; t++) dt.SelectTab(t);
                dt.SelectTab(0);
                dt.DockMode = DevToolsDockMode.Bottom;
                dt.ApplyTheme(ThemeService.Light);
                dt.ApplyTheme(ThemeService.Dark);
                Assert(dt.ActiveTabIndex == 0 && dt.DockMode == DevToolsDockMode.Bottom, "DevToolsPanel tabs, dock toggle & theme switch");
            }

            // 3. Test AppMenuPopup bounds and item count
            using (var owner = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000), Size = new Size(400, 400), ShowInTaskbar = false })
            {
                owner.Show();
                using var popup = new AppMenuPopup(owner, new AppMenuState { Version = "5.0.4", TotalRamMb = 49, CanReopenClosedTab = true, HasNavigatedTab = true },
                    ThemeService.Dark, new Point(1200, 120), enableOutsideDismiss: false);
                popup.Show();
                Application.DoEvents();
                bool subOk = popup.OpenSubMenuForTest(0);
                Assert(popup.TopLevelRowCount <= 18 && popup.CategoryCount == 5 && popup.MenuItemCount >= 30 && subOk && popup.MaxItemRightEdge <= popup.Width,
                    $"AppMenuPopup renders {popup.TopLevelRowCount} compact rows + {popup.CategoryCount} submenus ({popup.MenuItemCount} actions) cleanly inside {popup.Width}px width");
                popup.SafeClose();

                var testIcon = new IconButton { Size = new Size(32, 32), Location = new Point(20, 20) };
                testIcon.SetTooltip("Eklentiler ve Uzantı Mağazası (Ctrl+Shift+E)");
                owner.Controls.Add(testIcon);
                HoverTooltipManager.ShowImmediateForTest(testIcon, testIcon.TooltipText);
                Application.DoEvents();
                Assert(HoverTooltipManager.IsShowing && HoverTooltipManager.ActiveText == "Eklentiler ve Uzantı Mağazası (Ctrl+Shift+E)",
                    "HoverTooltipManager displays themed non-activating toolbar tooltip cleanly");
                HoverTooltipManager.Hide();

                owner.Close();
            }

            // 4. Test ClearBrowsingDataDialog
            using (var clr = new ClearBrowsingDataDialog(ThemeService.Dark))
            {
                clr.StartPosition = FormStartPosition.Manual;
                clr.Location = new Point(-32000, -32000);
                clr.Show();
                Application.DoEvents();
                Assert(clr.Visible, "ClearBrowsingDataDialog renders cleanly");
                clr.Close();
            }

            // 5. Test ExtensionService URL detection & CRX3 unpacking + ExtensionsDialog
            bool cwsOk = ExtensionService.TryExtractStoreExtension("https://chromewebstore.google.com/detail/ublock-origin/cjpalhdlnbpafiamejdnhcphjbkeiagm", out var s1, out var id1);
            bool edgeOk = ExtensionService.TryExtractStoreExtension("https://microsoftedge.microsoft.com/addons/detail/ublock-origin/odfafepnkmbhccpbejgmiehpchacaeak", out var s2, out var id2);
            bool rawOk = ExtensionService.TryExtractStoreExtension("cjpalhdlnbpafiamejdnhcphjbkeiagm", out var s3, out var id3);
            Assert(cwsOk && s1 == "Chrome Web Store" && id1 == "cjpalhdlnbpafiamejdnhcphjbkeiagm" &&
                   edgeOk && s2 == "Edge Add-ons" && id2 == "odfafepnkmbhccpbejgmiehpchacaeak" &&
                   rawOk && s3 == "Chrome Web Store" && id3 == "cjpalhdlnbpafiamejdnhcphjbkeiagm",
                "ExtensionService parses Chrome Web Store, Edge Add-ons & raw IDs");

            var tmpExtDir = Path.Combine(Path.GetTempPath(), $"ed_crx3_test_{Guid.NewGuid():N}");
            try
            {
                using var zipMs = new MemoryStream();
                using (var za = new System.IO.Compression.ZipArchive(zipMs, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
                {
                    var entry = za.CreateEntry("manifest.json");
                    using var sw = new StreamWriter(entry.Open());
                    sw.Write("{\"manifest_version\":3,\"name\":\"Test Ext\",\"version\":\"1.0.0\"}");
                }
                var zipBytes = zipMs.ToArray();
                var crxBytes = new byte[12 + 4 + zipBytes.Length];
                crxBytes[0] = (byte)'C'; crxBytes[1] = (byte)'r'; crxBytes[2] = (byte)'2'; crxBytes[3] = (byte)'4';
                BitConverter.GetBytes((uint)3).CopyTo(crxBytes, 4);
                BitConverter.GetBytes((uint)4).CopyTo(crxBytes, 8);
                Buffer.BlockCopy(zipBytes, 0, crxBytes, 16, zipBytes.Length);
                ExtensionService.UnpackCrxOrZipBytes(crxBytes, tmpExtDir);
                Assert(File.Exists(Path.Combine(tmpExtDir, "manifest.json")), "ExtensionService unpacks CRX3 payload safely");
            }
            finally
            {
                try { if (Directory.Exists(tmpExtDir)) Directory.Delete(tmpExtDir, true); } catch { }
            }

            var dummyCtx = new BrowserContext();

            // Verify MainForm populates BookmarkBarControl immediately on startup before any dialog is opened
            var prevDummyBms = dummyCtx.Bookmarks.ToList();
            bool prevShowBar = dummyCtx.Settings.ShowBookmarkBar;
            dummyCtx.Settings.ShowBookmarkBar = true;
            dummyCtx.Bookmarks = new List<BookmarkItem>
            {
                new() { Type = "bookmark", Name = "Google", Url = "https://google.com" },
                new() { Type = "bookmark", Name = "GitHub", Url = "https://github.com" }
            };
            using (var startupMain = new MainForm(dummyCtx, incognito: true, skipInitialNavigate: true))
            {
                startupMain.StartPosition = FormStartPosition.Manual;
                startupMain.Location = new Point(-32000, -32000);
                startupMain.Show();
                Application.DoEvents();
                Assert(startupMain._bookmarkBar.Visible && startupMain._bookmarkBar.VisibleCount == 2,
                    "MainForm renders persisted bookmarks immediately on startup without opening manager");
                startupMain.Close();
            }
            dummyCtx.Bookmarks = prevDummyBms;
            dummyCtx.Settings.ShowBookmarkBar = prevShowBar;
            using (var extDlg = new ExtensionsDialog(dummyCtx, null, _ => { }, ThemeService.Dark))
            {
                extDlg.StartPosition = FormStartPosition.Manual;
                extDlg.Location = new Point(-32000, -32000);
                extDlg.Show();
                Application.DoEvents();
                Assert(extDlg.Visible, "ExtensionsDialog renders cleanly");
                extDlg.Close();
            }

            // 6. Test Privacy, HTTPS-Only, Tracking Stripper, Proxy/DoH Args & VpnPrivacyPopup
            var dirtyUrl = "https://example.com/path?utm_source=x&fbclid=abc123&id=42&gclid=999&tab=2#sec";
            var cleanUrl = ProxyService.CleanTrackingParameters(dirtyUrl);
            Assert(cleanUrl == "https://example.com/path?id=42&tab=2#sec",
                $"Tracking param stripper => {cleanUrl}");

            bool upPub = ProxyService.TryUpgradeToHttps("http://example.com/page", out var upRes);
            bool upLoc = ProxyService.TryUpgradeToHttps("http://localhost:8080/api", out _);
            Assert(upPub && upRes == "https://example.com/page" && !upLoc,
                "HTTPS-Only upgrades public HTTP URLs and skips localhost");

            var popAb = new AdBlockerService();
            Assert(popAb.ShouldBlockPopup("https://random-bet-ad.xyz/click?zoneid=99", "fullxcinema.com", true, false, ""),
                "AdBlockerService blocks cross-origin streaming popunder ad popup");
            Assert(popAb.ShouldBlockPopup("https://unknown-new-sponsor.com/landing", "fullxcinema.com", true, false, ""),
                "AdBlockerService blocks cross-origin iframe/script popup without legit link click");
            Assert(!popAb.ShouldBlockPopup("https://fullxcinema.com/film/matrix", "fullxcinema.com", true, false, ""),
                "AdBlockerService allows same-site navigation popup");
            Assert(!popAb.ShouldBlockPopup("https://github.com/edizdar/ED-Browser", "google.com", true, true, "https://github.com/edizdar/ED-Browser"),
                "AdBlockerService allows genuine user-clicked target=_blank links");
            Assert(!popAb.ShouldBlockPopup("https://accounts.google.com/o/oauth2/auth", "example.com", true, false, ""),
                "AdBlockerService allows trusted OAuth login popups");

            var defaultDnsArgs = ProxyService.BuildChromiumProxyArgs(new BrowserSettings(), localRouterPort: 18745);
            var defaultDohTpl = ProxyService.GetDohTemplate(new BrowserSettings()) ?? "";
            Assert(!defaultDnsArgs.Contains("--proxy-server") && defaultDnsArgs.Contains("--enable-features=DnsOverHttps") && defaultDohTpl.Contains("1.1.1.1/dns-query{?dns}"),
                "Default settings use direct native networking + Private DNS (1.1.1.1) with zero forced proxy");

            var tmpDohDir = Path.Combine(Path.GetTempPath(), $"ed_doh_test_{Guid.NewGuid():N}");
            try
            {
                var ebDir = Path.Combine(tmpDohDir, "EBWebView");
                Directory.CreateDirectory(ebDir);
                File.WriteAllText(Path.Combine(ebDir, "Local State"), "{\"existing_key\":\"keep\"}");
                BrowserContext.ApplyDoHToLocalState(tmpDohDir, new BrowserSettings());
                var lsNode = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(ebDir, "Local State")))?.AsObject();
                bool lsOk = lsNode?["existing_key"]?.GetValue<string>() == "keep"
                    && lsNode?["dns_over_https"]?["mode"]?.GetValue<string>() == "secure"
                    && (lsNode?["dns_over_https"]?["templates"]?.GetValue<string>()?.Contains("https://1.1.1.1/dns-query{?dns}") ?? false)
                    && (lsNode?["async_dns"]?["enabled"]?.GetValue<bool>() ?? false);
                Assert(lsOk, "BrowserContext.ApplyDoHToLocalState writes real secure DoH (1.1.1.1) & preserves existing Local State keys");
            }
            finally
            {
                try { Directory.Delete(tmpDohDir, true); } catch { }
            }

            var warpSettings = new BrowserSettings { VpnEnabled = true, ProxyMode = ProxyMode.CloudflareWarp, DohProvider = DohProvider.Quad9, WebRtcLeakProtection = true };
            var warpArgs = ProxyService.BuildChromiumProxyArgs(warpSettings);
            var browserArgs = BrowserContext.BuildBrowserArguments(warpSettings);
            var quad9Tpl = ProxyService.GetDohTemplate(warpSettings) ?? "";
            Assert(warpArgs.Contains("127.0.0.1:40000") && quad9Tpl.Contains("dns.quad9.net") && browserArgs.Contains("disable_non_proxied_udp") && browserArgs.Contains("--disable-quic"),
                "ProxyService & BrowserContext emit WARP, Quad9 DoH, --disable-quic & WebRTC leak flags");

            using (var vpnPop = new VpnPrivacyPopup(null, dummyCtx, ThemeService.Dark, new Point(-31800, -31800), () => { }, () => { }, _ => { }, enableOutsideDismiss: false))
            {
                vpnPop.Location = new Point(-32000, -32000);
                vpnPop.Show();
                Application.DoEvents();
                Assert(vpnPop.Visible, "VpnPrivacyPopup renders cleanly");

                bool initialVpn = dummyCtx.Settings.VpnEnabled;
                vpnPop.SimulateVpnToggleForTest(true);
                bool enabledOk = dummyCtx.Settings.VpnEnabled && vpnPop.Visible;
                vpnPop.SimulateVpnToggleForTest(false);
                bool disabledOk = !dummyCtx.Settings.VpnEnabled && vpnPop.Visible;
                dummyCtx.Settings.VpnEnabled = initialVpn;
                Assert(enabledOk && disabledOk, "VpnPrivacyPopup instant ON/OFF toggle works without closing popup or restarting");

                vpnPop.SafeClose();
            }

            // 7. Test LocalVpnRouterService zero-restart HTTP loopback proxy & live tunnel switching
            using (var echoListener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0))
            using (var router = new LocalVpnRouterService())
            {
                echoListener.Start();
                int echoPort = ((System.Net.IPEndPoint)echoListener.LocalEndpoint).Port;
                using var echoCts = new CancellationTokenSource();
                _ = Task.Run(async () =>
                {
                    while (!echoCts.IsCancellationRequested)
                    {
                        try
                        {
                            using var c = await echoListener.AcceptTcpClientAsync(echoCts.Token);
                            using var st = c.GetStream();
                            var buf = new byte[1024];
                            _ = await st.ReadAsync(buf, echoCts.Token);
                            var resp = System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 7\r\nConnection: close\r\n\r\nPONG_OK");
                            await st.WriteAsync(resp, echoCts.Token);
                        }
                        catch { break; }
                    }
                });

                router.Start();
                router.ApplySettings(new BrowserSettings { VpnEnabled = false, ProxyMode = ProxyMode.Direct });

                using var handler = new System.Net.Http.SocketsHttpHandler
                {
                    Proxy = new System.Net.WebProxy($"http://127.0.0.1:{router.ListenPort}"),
                    UseProxy = true
                };
                using var http = new System.Net.Http.HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
                var body1 = http.GetStringAsync($"http://127.0.0.1:{echoPort}/ping1").GetAwaiter().GetResult();

                router.ApplySettings(new BrowserSettings { VpnEnabled = true, ProxyMode = ProxyMode.Custom, CustomProxy = "socks5://127.0.0.1:40000" });
                bool switchedSummaryOk = router.CurrentRouteSummary.Contains("SOCKS5", StringComparison.OrdinalIgnoreCase);

                router.ApplySettings(new BrowserSettings { VpnEnabled = false, ProxyMode = ProxyMode.Direct });
                var body2 = http.GetStringAsync($"http://127.0.0.1:{echoPort}/ping2").GetAwaiter().GetResult();

                echoCts.Cancel();
                Assert(router.IsRunning && router.ListenPort > 0 && body1 == "PONG_OK" && switchedSummaryOk && body2 == "PONG_OK",
                    $"LocalVpnRouterService loopback proxy & live tunnel switching verified (port={router.ListenPort})");

                // 8. Test LocalVpnRouterService automatic failover promotion on dead primary FreeCommunity relay
                using var backupProxy = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                using var targetEcho = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                backupProxy.Start();
                targetEcho.Start();
                int backupPort = ((System.Net.IPEndPoint)backupProxy.LocalEndpoint).Port;
                int targetPort = ((System.Net.IPEndPoint)targetEcho.LocalEndpoint).Port;
                using var foCts = new CancellationTokenSource();

                _ = Task.Run(async () =>
                {
                    try
                    {
                        using var c = await targetEcho.AcceptTcpClientAsync(foCts.Token);
                        using var st = c.GetStream();
                        var b = new byte[64];
                        _ = await st.ReadAsync(b, foCts.Token);
                        await st.WriteAsync(System.Text.Encoding.ASCII.GetBytes("TUNNEL_FAILOVER_OK"), foCts.Token);
                    }
                    catch { }
                });
                _ = Task.Run(async () =>
                {
                    try
                    {
                        using var c = await backupProxy.AcceptTcpClientAsync(foCts.Token);
                        using var st = c.GetStream();
                        var b = new byte[1024];
                        _ = await st.ReadAsync(b, foCts.Token);
                        await st.WriteAsync(System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n"), foCts.Token);
                        using var up = new System.Net.Sockets.TcpClient();
                        await up.ConnectAsync(System.Net.IPAddress.Loopback, targetPort, foCts.Token);
                        using var ups = up.GetStream();
                        var t1 = st.CopyToAsync(ups, foCts.Token);
                        var t2 = ups.CopyToAsync(st, foCts.Token);
                        await Task.WhenAny(t1, t2);
                    }
                    catch { }
                });

                FreeVpnServer? promoted = null;
                router.FailoverServerPromoted += s => promoted = s;
                var deadSrv = new FreeVpnServer("http://127.0.0.1:1", "http", "XX", "Dead", 999, "127.0.0.1");
                var goodSrv = new FreeVpnServer($"http://127.0.0.1:{backupPort}", "http", "DE", "Almanya", 12, "127.0.0.1");
                router.SetFreeFailoverPool(new[] { deadSrv, goodSrv });
                router.ApplySettings(new BrowserSettings
                {
                    VpnEnabled = true,
                    ProxyMode = ProxyMode.FreeCommunity,
                    ActiveFreeServerUrl = deadSrv.ProxyUrl,
                    ActiveFreeServerCountry = "XX",
                    ActiveFreeServerLabel = "Dead"
                });

                using var clientViaRouter = new System.Net.Sockets.TcpClient();
                clientViaRouter.Connect(System.Net.IPAddress.Loopback, router.ListenPort);
                using var rStream = clientViaRouter.GetStream();
                var connectReq = System.Text.Encoding.ASCII.GetBytes($"CONNECT 127.0.0.1:{targetPort} HTTP/1.1\r\nHost: 127.0.0.1:{targetPort}\r\n\r\n");
                rStream.Write(connectReq, 0, connectReq.Length);
                var respBuf = new byte[512];
                int n = rStream.Read(respBuf, 0, respBuf.Length);
                var respHead = System.Text.Encoding.ASCII.GetString(respBuf, 0, n);
                rStream.Write(System.Text.Encoding.ASCII.GetBytes("HI"), 0, 2);
                int n2 = rStream.Read(respBuf, 0, respBuf.Length);
                var tunnelPayload = System.Text.Encoding.ASCII.GetString(respBuf, 0, n2);
                foCts.Cancel();

                Assert(respHead.Contains("200") && tunnelPayload == "TUNNEL_FAILOVER_OK" && promoted?.CountryCode == "DE",
                    "LocalVpnRouterService automatically fails over dead FreeCommunity relay and promotes healthy backup");

                // 9. Test Kill Switch (503 leak prevention) & Live Bandwidth Counter
                router.ApplySettings(new BrowserSettings { VpnEnabled = true, VpnKillSwitch = true, ProxyMode = ProxyMode.FreeCommunity, ActiveFreeServerUrl = "" });
                bool ksFlag = router.IsKillSwitchBlocking;
                using var ksClient = new System.Net.Sockets.TcpClient();
                ksClient.Connect(System.Net.IPAddress.Loopback, router.ListenPort);
                using var ksStream = ksClient.GetStream();
                var ksReq = System.Text.Encoding.ASCII.GetBytes("CONNECT example.com:443 HTTP/1.1\r\nHost: example.com:443\r\n\r\n");
                ksStream.Write(ksReq, 0, ksReq.Length);
                var ksRespBuf = new byte[256];
                int ksLen = ksStream.Read(ksRespBuf, 0, ksRespBuf.Length);
                var ksResp = System.Text.Encoding.ASCII.GetString(ksRespBuf, 0, ksLen);
                router.RecordTrafficForTest(4096, 1024);
                var bw = router.SampleBandwidth();
                Assert(ksFlag && ksResp.Contains("503") && bw.TotalDown >= 4096 && bw.TotalUp >= 1024,
                    "LocalVpnRouterService Kill Switch blocks direct leak (503) & bandwidth meter counts bytes");
            }

            // 10. Test Session Restore roundtrip + Multi-Profile Isolation + AdBlock Whitelist & EasyList parser
            var testProfId = "testprof_" + Guid.NewGuid().ToString("N")[..6];
            var profStorage = new StorageService(testProfId);
            profStorage.SaveSession(new SavedSession
            {
                ActiveIndex = 1,
                Tabs = new()
                {
                    new() { Url = "https://github.com", Title = "GitHub", GroupName = "İş", GroupColorHex = "#38BDF8" },
                    new() { Url = "https://google.com", Title = "Google", IsPinned = true }
                }
            });
            var loadedSess = profStorage.LoadSession();
            Assert(profStorage.ActiveProfileId == StorageService.SanitizeProfileId(testProfId) &&
                   loadedSess.Tabs.Count == 2 && loadedSess.ActiveIndex == 1 && loadedSess.Tabs[0].GroupName == "İş",
                "Multi-profile isolated StorageService & Session Restore roundtrip verified");
            try { if (Directory.Exists(profStorage.DataDirectory)) Directory.Delete(profStorage.DataDirectory, true); } catch { }

            var ab = new AdBlockerService();
            var parsedRules = AdBlockerService.ParseDomainFilterLines(new[] { "||ads.testdomain.org^", "0.0.0.0 tracker.badsite.net", "# comment" });
            bool wlSkip = ab.ShouldBlock("https://doubleclick.net/ad.js", "example.com", new[] { "example.com" });
            bool wlBlock = ab.ShouldBlock("https://doubleclick.net/ad.js", "other.com", new[] { "example.com" });
            Assert(parsedRules.Contains("ads.testdomain.org") && parsedRules.Contains("tracker.badsite.net") && !wlSkip && wlBlock &&
                   AdBlockerService.CosmeticHideCss.Contains("adsbygoogle"),
                "AdBlockerService EasyList parser, per-site whitelist & cosmetic CSS verified");

            // 11. Test v5 UI controls (VerticalTabBarControl, OmniboxAutocompletePopup, TaskManagerDialog)
            using (var vHost = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000), Size = new Size(400, 500), ShowInTaskbar = false })
            using (var vBar = new VerticalTabBarControl())
            {
                vBar.SetTabs(new[] { new ModernTabItem { Id = "1", Title = "Test", Active = true, GroupName = "İş", GroupColor = ThemeService.Dark.Accent } });
                vHost.Controls.Add(vBar);
                vHost.Show();
                vBar.ToggleCollapsed();
                vBar.ToggleCollapsed();
                Assert(vBar.Width >= 200, "VerticalTabBarControl renders, supports groups & toggles collapsed state");
                vHost.Close();
            }

            var acList = OmniboxAutocompletePopup.BuildLocalSuggestions("git", dummyCtx);
            Assert(acList.Count >= 1, "OmniboxAutocompletePopup builds merged local + search suggestions");

            using (var tm = new TaskManagerDialog(ThemeService.Dark, () => Array.Empty<BrowserTab>(), _ => Task.CompletedTask, () => { }))
            {
                tm.StartPosition = FormStartPosition.Manual;
                tm.Location = new Point(-32000, -32000);
                tm.Show();
                Application.DoEvents();
                Assert(tm.Visible, "TaskManagerDialog renders cleanly");
                tm.Close();
            }

            // 12. Test Hierarchical Bookmark HTML Export/Import, Chromium JSON Import & BookmarkManagerDialog
            var bmExportTmp = Path.Combine(Path.GetTempPath(), $"ed_bm_test_{Guid.NewGuid():N}.html");
            try
            {
                var nestedSample = new List<BookmarkItem>
                {
                    new()
                    {
                        Type = "folder",
                        Name = "Geliştirme",
                        Children = new List<BookmarkItem>
                        {
                            new() { Type = "bookmark", Name = "GitHub", Url = "https://github.com" },
                            new()
                            {
                                Type = "folder",
                                Name = "Belgeler",
                                Children = new List<BookmarkItem>
                                {
                                    new() { Type = "bookmark", Name = ".NET Docs", Url = "https://learn.microsoft.com" }
                                }
                            }
                        }
                    },
                    new() { Type = "bookmark", Name = "ED Web", Url = "https://www.eroldizdar.tr" }
                };
                ImportService.ExportBookmarksToHtml(nestedSample, bmExportTmp);
                var reimported = new List<BookmarkItem>();
                int htmlCount = ImportService.ImportBookmarksFromFile(bmExportTmp, reimported, wrapInFolder: false);
                bool nestedHtmlOk = htmlCount == 3 &&
                    reimported.Count == 2 &&
                    reimported[0].IsFolder &&
                    reimported[0].Name == "Geliştirme" &&
                    reimported[0].Children.Count == 2 &&
                    reimported[0].Children[1].IsFolder &&
                    reimported[0].Children[1].Children[0].Url == "https://learn.microsoft.com";
                Assert(nestedHtmlOk, "Hierarchical Netscape HTML export & import preserves nested folders");

                const string chromeJsonSample = """
                {
                  "roots": {
                    "bookmark_bar": {
                      "type": "folder",
                      "name": "Bookmarks bar",
                      "children": [
                        { "type": "url", "name": "Google", "url": "https://www.google.com" },
                        {
                          "type": "folder",
                          "name": "İş Araçları",
                          "children": [
                            { "type": "url", "name": "Cloudflare", "url": "https://dash.cloudflare.com" }
                          ]
                        }
                      ]
                    }
                  }
                }
                """;
                var jsonImported = new List<BookmarkItem>();
                int jsonCount = ImportService.ImportBookmarksFromContent(chromeJsonSample, isJson: true, jsonImported, wrapInFolder: true, folderLabel: "Chrome");
                Assert(jsonCount == 2 && jsonImported.Count == 1 && jsonImported[0].Children.Count == 2 && jsonImported[0].Children[1].IsFolder,
                    "Chromium JSON parser preserves folders & URLs");
            }
            finally
            {
                try { if (File.Exists(bmExportTmp)) File.Delete(bmExportTmp); } catch { }
            }

            using (var bmMgr = new BookmarkManagerDialog(dummyCtx, ThemeService.Dark, _ => { }, _ => { }, () => { }))
            {
                bmMgr.StartPosition = FormStartPosition.Manual;
                bmMgr.Location = new Point(-32000, -32000);
                bmMgr.Show();
                Application.DoEvents();
                Assert(bmMgr.Visible, "BookmarkManagerDialog renders cleanly");
                bmMgr.Close();
            }

            // 13. Test TranslationService parsers & ContextMenu empty-submenu/duplicate pruning
            var gtParsed = TranslationService.ParseGoogleTranslateResponse("[[[\"Merhaba dünya\",\"Hello world\",null,null,1]],null,\"en\"]");
            var batchSplit = TranslationService.SplitTranslatedBatch("Birinci\n[[EDTR_9F42]]\nİkinci", 2);
            bool ctxPruneOk =
                !BrowserTab.ShouldKeepNativeContextMenuItem("moreTools", Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuItemKind.Submenu, 0, false, false) &&
                !BrowserTab.ShouldKeepNativeContextMenuItem("inspectElement", Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuItemKind.Command, 0, false, false) &&
                BrowserTab.ShouldKeepNativeContextMenuItem("paste", Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuItemKind.Command, 0, true, false) &&
                BrowserTab.ShouldKeepNativeContextMenuItem("copy", Microsoft.Web.WebView2.Core.CoreWebView2ContextMenuItemKind.Command, 0, false, true);
            Assert(gtParsed.Ok && gtParsed.Translated == "Merhaba dünya" && gtParsed.DetectedSourceLang == "en" &&
                   batchSplit is { Length: 2 } && batchSplit[0] == "Birinci" && batchSplit[1] == "İkinci" && ctxPruneOk,
                "TranslationService parser/batcher & ContextMenu empty-submenu filter verified");

            // 14. Test v5.1.0 Productivity Suite (Offline QR, PageWatcher, CommandPalette, MediaBoost, Cookie/ForceDark)
            var qrMatrix = QrCodeGenerator.Encode("https://github.com/edizdar/ED-Browser");
            using var qrBmp = QrCodeGenerator.RenderBitmap("https://github.com/edizdar/ED-Browser", 4, 2);
            Assert(qrMatrix.GetLength(0) >= 25 && qrBmp.Width > 100 && qrBmp.Height == qrBmp.Width,
                $"QrCodeGenerator encodes & renders offline QR cleanly ({qrMatrix.GetLength(0)}x{qrMatrix.GetLength(0)})");

            var (h1, snip1) = PageWatcherService.ExtractNormalizedSignature("<html><script>var x=1;</script><body><h1>Fiyat: 999 TL</h1></body></html>");
            var (h2, _) = PageWatcherService.ExtractNormalizedSignature("<html><script>var x=2;</script><body><h1>Fiyat: 899 TL</h1></body></html>");
            Assert(!string.IsNullOrEmpty(h1) && h1 != h2 && snip1.Contains("999 TL"),
                "PageWatcherService normalizes HTML and detects content changes accurately");

            using (var cp = new CommandPalettePopup(null, ThemeService.Dark, new List<CommandPaletteEntry>
            {
                new("Komut", "VPN & Gizlilik Kalkanı", "Ücretsiz VPN", "", () => { }),
                new("Sekme", "GitHub", "https://github.com", "", () => { })
            }, enableAutoDismiss: false))
            {
                cp.Location = new Point(-32000, -32000);
                cp.Show();
                cp.ApplyFilter("vpn");
                Application.DoEvents();
                Assert(cp.Visible && cp.VisibleResultCount == 1, "CommandPalettePopup renders & filters commands cleanly");
                cp.SafeClose();
            }

            using (var qrDlg = new QrCodePopup("GitHub", "https://github.com/edizdar/ED-Browser", ThemeService.Dark))
            {
                qrDlg.StartPosition = FormStartPosition.Manual;
                qrDlg.Location = new Point(-32000, -32000);
                qrDlg.Show();
                Application.DoEvents();
                Assert(qrDlg.Visible, "QrCodePopup renders cleanly");
                qrDlg.Close();
            }

            using (var mbDlg = new MediaBoostPopup(1.5, 200, ThemeService.Dark, (_, _) => { }))
            {
                mbDlg.StartPosition = FormStartPosition.Manual;
                mbDlg.Location = new Point(-32000, -32000);
                mbDlg.Show();
                Application.DoEvents();
                Assert(mbDlg.Visible, "MediaBoostPopup renders cleanly");
                mbDlg.Close();
            }

            using (var pwDlg = new PageWatcherDialog(dummyCtx.PageWatcher, ThemeService.Dark, "Test", "https://example.com", _ => { }))
            {
                pwDlg.StartPosition = FormStartPosition.Manual;
                pwDlg.Location = new Point(-32000, -32000);
                pwDlg.Show();
                Application.DoEvents();
                Assert(pwDlg.Visible, "PageWatcherDialog renders cleanly");
                pwDlg.Close();
            }

            // 15. Test Native CDP Mobile Device Emulation payloads (UA + Client Hints + Metrics + Touch)
            var (mUa, mMet, mTch, mMse) = BrowserTab.BuildMobileCdpPayloads(MobileDeviceProfile.AndroidPixel8);
            Assert(mUa.Contains("\"mobile\":true") && mUa.Contains("Pixel 8") && mUa.Contains("userAgentMetadata") &&
                   mMet.Contains("\"width\":412") && mMet.Contains("\"mobile\":true") &&
                   mTch.Contains("\"maxTouchPoints\":5") && mMse.Contains("\"configuration\":\"mobile\""),
                "Native CDP Mobile Emulation emits full Android Pixel 8 UA, Client Hints, Viewport & Touch payloads");

            // 16. Test Lossless TV & Android Cast (SSDP/UPnP XML + SOAP + LocalLanCastServer + CastToTvDialog)
            var ssdpLoc = MediaCastService.ParseSsdpLocation("HTTP/1.1 200 OK\r\nLOCATION: http://192.168.1.50:8008/desc.xml\r\nST: urn:schemas-upnp-org:device:MediaRenderer:1\r\n\r\n");
            const string sampleUpnpXml = "<root><device><friendlyName>Salon Android TV</friendlyName><manufacturer>Sony</manufacturer><modelName>Bravia 4K</modelName><UDN>uuid:test-tv-1</UDN><serviceList><service><serviceType>urn:schemas-upnp-org:service:AVTransport:1</serviceType><controlURL>/upnp/control/AVTransport1</controlURL></service></serviceList></device></root>";
            var parsedDev = MediaCastService.ParseDeviceDescriptionXml("http://192.168.1.50:8008/desc.xml", sampleUpnpXml);
            var didlXml = MediaCastService.BuildDidlLiteMetadata("http://192.168.1.10:9000/stream", "Film", "video/mp4");
            var soapEnv = MediaCastService.BuildSoapEnvelope("urn:schemas-upnp-org:service:AVTransport:1", "Play", "<InstanceID>0</InstanceID>");
            Assert(ssdpLoc == "http://192.168.1.50:8008/desc.xml" &&
                   parsedDev is { FriendlyName: "Salon Android TV", AvTransportControlUrl: "http://192.168.1.50:8008/upnp/control/AVTransport1" } &&
                   didlXml.Contains("object.item.videoItem") && soapEnv.Contains("u:Play"),
                "MediaCastService parses SSDP/UPnP TV descriptions & builds DLNA SOAP/DIDL-Lite payloads");

            var castWire = ChromecastV2Client.EncodeCastMessage("sender-0", "receiver-0", "urn:x-cast:com.google.cast.receiver", "{\"type\":\"GET_STATUS\"}");
            var (decNs, decJson) = ChromecastV2Client.DecodeCastMessage(castWire[4..]);
            var fakeMdns = new List<byte> { 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0 };
            fakeMdns.AddRange(System.Text.Encoding.UTF8.GetBytes("_googlecast._tcp.local"));
            void AddTxt(string s) { var b = System.Text.Encoding.UTF8.GetBytes(s); fakeMdns.Add((byte)b.Length); fakeMdns.AddRange(b); }
            AddTxt("fn=Android TV"); AddTxt("md=KM1"); AddTxt("id=abc123");
            var castDev = MediaCastService.ParseChromecastMdnsResponse("192.168.1.101", fakeMdns.ToArray());
            Assert(decNs == "urn:x-cast:com.google.cast.receiver" && decJson.Contains("GET_STATUS") &&
                   castDev is { Protocol: CastProtocol.Chromecast, FriendlyName: "Android TV", ModelName: "KM1", HostIp: "192.168.1.101" },
                "ChromecastV2Client protobuf roundtrip & mDNS _googlecast._tcp parser verified");

            using (var castSrv = new LocalLanCastServer())
            {
                castSrv.StartOrUpdate("https://example.com/video.mp4", "https://example.com/", "Test Yayın");
                using var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                var playerHtml = http.GetStringAsync($"http://127.0.0.1:{castSrv.Port}/").GetAwaiter().GetResult();
                Assert(castSrv.IsRunning && playerHtml.Contains("<video") && playerHtml.Contains("Test Yayın"),
                    $"LocalLanCastServer serves fullscreen HTML5 player cleanly (port={castSrv.Port})");

                using var castDlg = new CastToTvDialog(ThemeService.Dark, "Test", "https://example.com", new[] { "https://example.com/video.mp4" }, castSrv, autoScanOnShow: false);
                castDlg.StartPosition = FormStartPosition.Manual;
                castDlg.Location = new Point(-32000, -32000);
                castDlg.Show();
                Application.DoEvents();
                Assert(castDlg.Visible, "CastToTvDialog renders cleanly");
                castDlg.Close();
            }

            Assert(StreamSnifferHelper.ClassifyStreamUrl("https://cdn.example.com/hls/master.m3u8?token=abc") == "HLS (M3U8)"
                && StreamSnifferHelper.ClassifyStreamUrl("https://cdn.example.com/movie/hd.mp4") == "MP4 Video"
                && StreamSnifferHelper.ClassifyStreamUrl("https://cdn.example.com/app.js") is null,
                "StreamSnifferHelper classifies M3U8/MP4 streams and ignores static JS/image assets");
            var adM3u8 = StreamSnifferHelper.ParseM3u8Info("#EXTM3U\n#EXTINF:15.0,\nad1.ts\n#EXTINF:15.0,\nad2.ts\n#EXT-X-ENDLIST\n");
            var movieMaster = StreamSnifferHelper.ParseM3u8Info("#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=3000000,RESOLUTION=1920x1080\n1080.m3u8\n#EXT-X-STREAM-INF:BANDWIDTH=1500000,RESOLUTION=1280x720\n720.m3u8\n", new Uri("https://cdn.example.com/v/master.m3u8"));
            Assert(adM3u8.DurationSeconds is > 29 and < 31 && !adM3u8.IsLive && movieMaster.Qualities.Contains("1080p") && movieMaster.Qualities.Contains("720p"),
                "StreamSnifferHelper.ParseM3u8Info extracts exact duration (30s ad) & 1080p/720p qualities");
            // Synthetic MP4 mvhd v0 box (timescale=1000, duration=15000 => 15.0s short ad)
            var mvhdBytes = new byte[48];
            mvhdBytes[7] = 108; // standard mvhd v0 atom size
            mvhdBytes[8] = (byte)'m'; mvhdBytes[9] = (byte)'v'; mvhdBytes[10] = (byte)'h'; mvhdBytes[11] = (byte)'d';
            mvhdBytes[12] = 0; // version 0
            mvhdBytes[26] = 0x03; mvhdBytes[27] = 0xE8; // timescale = 1000
            mvhdBytes[30] = 0x3A; mvhdBytes[31] = 0x98; // duration = 15000
            var parsedMp4Dur = StreamSnifferHelper.TryParseMp4DurationSeconds(mvhdBytes);
            var shortProbe = new StreamProbeInfo("https://cdn.example.com/ad.mp4", "MP4 Video", parsedMp4Dur, "720p", false, false, 1500000);
            Assert(parsedMp4Dur is > 14.9 and < 15.1 && shortProbe.IsShortAdClip
                && StreamSnifferHelper.IsLikelyAdVideoUrl("https://cdn.exoclick.com/vast/preroll.mp4")
                && !StreamSnifferHelper.IsLikelyAdVideoUrl("https://cdn.moviesite.com/hd/1080p.mp4"),
                "StreamSnifferHelper parses MP4 mvhd duration & filters <2min / VAST ad clips");
            using (var dohClient = StreamSnifferHelper.CreateDohHttpClient(TimeSpan.FromSeconds(4)))
            {
                var directHtml = LocalLanCastServer.BuildDirectPlayerHtml("https://cdn.example.com/movie.m3u8", "Movie", new[] { "https://cdn.example.com/movie.m3u8" }, "http://127.0.0.1:1234/stream", forceHls: true, preferRelayFirst: true);
                Assert(dohClient is not null && directHtml.Contains("https://cdn.example.com/movie.m3u8") && directHtml.Contains("const forceHlsInitial = true;") && directHtml.Contains("const preferRelay = true;"),
                    "Direct player supports Referer-aware relay-first HLS + 1.1.1.1 DoH HttpClient cleanly");
            }
            Assert(BrowserTab.InferSaveFileName("https://example.com/dl?id=1", "\"rapor.pdf\"", "application/pdf", "dosya", ".bin") == "rapor.pdf"
                && BrowserTab.InferSaveFileName("https://cdn.example.com/clip.mp4?token=1", null, "video/mp4", "video", ".mp4") == "clip.mp4"
                && BrowserTab.InferSaveFileName("https://cdn.example.com/media/123", null, "image/webp", "resim", ".png").EndsWith(".webp", StringComparison.OrdinalIgnoreCase)
                && BrowserTab.InferSaveFileName("https://example.com/dl", "\"../../evil.pdf\"", "application/pdf", "dosya", ".bin") == "evil.pdf"
                && BrowserTab.InferSaveFileName("https://example.com/dl", "CON", null, "dosya", ".bin") == "_CON.bin"
                && ProxyService.SanitizeChromiumProxyArg("http://1.2.3.4:8080\" --disable-web-security") is null,
                "BrowserTab.InferSaveFileName & ProxyService.SanitizeChromiumProxyArg handle traversal, reserved names, and CLI injection");
            var rewrittenHls = LocalLanCastServer.RewriteHlsPlaylist("#EXTM3U\n#EXTINF:6.0,\nseg01.ts\n", new Uri("https://cdn.example.com/v/master.m3u8"));
            Assert(rewrittenHls.Contains("/proxy?u=https%3A%2F%2Fcdn.example.com%2Fv%2Fseg01.ts"),
                "LocalLanCastServer.RewriteHlsPlaylist rewrites relative HLS segments via Referer-aware /proxy");
            using (var directDlg = new DirectStreamPlayerDialog(
                dummyCtx, ThemeService.Dark, new[] { "https://cdn.example.com/master.m3u8" },
                "https://example.com/watch", "Test Video",
                () => Task.FromResult((new List<string>(), "", "")), skipWebViewInit: true))
            {
                directDlg.StartPosition = FormStartPosition.Manual;
                directDlg.Location = new Point(-32000, -32000);
                directDlg.Show();
                Application.DoEvents();
                Assert(directDlg.Visible, "DirectStreamPlayerDialog renders cleanly");
                directDlg.Close();
            }

            dummyCtx.Favicons.Dispose();
            dummyCtx.LanCastServer.Dispose();
            dummyCtx.VpnRouter.Dispose();
        }
        catch (Exception ex)
        {
            failed++;
            Log("[EXCEPTION] " + ex);
        }

        Log(failed == 0 ? "ALL SELF-TESTS PASSED" : $"SELF-TESTS FAILED: {failed}");
        if (!string.IsNullOrEmpty(logPath))
        {
            try { File.WriteAllLines(logPath, logLines); } catch { }
        }
        return failed == 0 ? 0 : 1;
    }

    public static int VerifyLiveVpnEndToEnd(string? logPath = null)
    {
        var lines = new List<string>();
        void Log(string m) { Console.WriteLine(m); lines.Add(m); }

        int exit = 1;
        using var router = new LocalVpnRouterService();
        try
        {
            var found = ProxyService.DiscoverVerifiedFreeRelaysAsync(6).GetAwaiter().GetResult();
            Log($"Verified multi-site relays found: {found.Count}");
            foreach (var s in found)
                Log($" - {s.DisplayText} | IP={s.ExitIp} | {s.ProxyUrl}");

            if (found.Count > 0)
            {
                router.Start();
                router.SetFreeFailoverPool(found);
                var cfg = new BrowserSettings
                {
                    VpnEnabled = true,
                    ProxyMode = ProxyMode.FreeCommunity,
                    ActiveFreeServerUrl = found[0].ProxyUrl,
                    ActiveFreeServerCountry = found[0].CountryCode,
                    ActiveFreeServerLabel = found[0].DisplayText
                };
                router.ApplySettings(cfg);

                using var h = new System.Net.Http.SocketsHttpHandler
                {
                    Proxy = new System.Net.WebProxy($"http://127.0.0.1:{router.ListenPort}"),
                    UseProxy = true,
                    ConnectTimeout = TimeSpan.FromSeconds(6)
                };
                using var http = new System.Net.Http.HttpClient(h) { Timeout = TimeSpan.FromSeconds(10) };

                var gResp = http.GetAsync("https://www.google.com/generate_204").GetAwaiter().GetResult();
                var exResp = http.GetAsync("https://example.com/").GetAwaiter().GetResult();
                var cfTrace = http.GetStringAsync("https://cloudflare.com/cdn-cgi/trace").GetAwaiter().GetResult();
                Log($"Live Router -> google/generate_204: {(int)gResp.StatusCode}");
                Log($"Live Router -> https://example.com/: {(int)exResp.StatusCode}");
                Log($"Live Router -> cloudflare trace len: {cfTrace.Length}");

                if ((int)gResp.StatusCode is 204 or 200 && (int)exResp.StatusCode is >= 200 and < 400 && cfTrace.Contains("ip="))
                {
                    Log("LIVE VPN END-TO-END PASS");
                    exit = 0;
                }
            }
        }
        catch (Exception ex)
        {
            Log("[LIVE EXCEPTION] " + ex.Message + (ex.InnerException is not null ? " | INNER: " + ex.InnerException.Message : ""));
        }

        if (!string.IsNullOrEmpty(logPath))
        {
            try { File.WriteAllLines(logPath, lines); } catch { }
        }
        return exit;
    }

    public static void RenderUiPreview(string outDir)
    {
        Directory.CreateDirectory(outDir);
        var ctx = new BrowserContext();
        bool prevBmBar = ctx.Settings.ShowBookmarkBar;
        ctx.Settings.ShowBookmarkBar = true;
        bool addedSampleBm = false;
        if (ctx.Bookmarks.Count == 0)
        {
            addedSampleBm = true;
            ctx.Bookmarks.Add(new BookmarkItem { Type = "folder", Name = "Çalışma", Children = new() { new() { Type = "bookmark", Name = "GitHub", Url = "https://github.com" } } });
            ctx.Bookmarks.Add(new BookmarkItem { Type = "bookmark", Name = "Google", Url = "https://google.com" });
            ctx.Bookmarks.Add(new BookmarkItem { Type = "bookmark", Name = "YouTube", Url = "https://youtube.com" });
            ctx.Bookmarks.Add(new BookmarkItem { Type = "bookmark", Name = "ED Browser", Url = "https://github.com/edizdar/ED-Browser" });
        }

        using var main = new MainForm(ctx, incognito: false, initialUrl: null, skipInitialNavigate: true);
        main.StartPosition = FormStartPosition.Manual;
        main.Location = new Point(-32000, -32000);
        main.Show();
        main._bookmarkBar.SetBookmarks(ctx.Bookmarks);
        Application.DoEvents();
        using (var bmp = new Bitmap(main.Width, main.Height))
        {
            main.DrawToBitmap(bmp, new Rectangle(0, 0, main.Width, main.Height));
            bmp.Save(Path.Combine(outDir, "main_dark.png"), ImageFormat.Png);
        }

        // Capture Vertical Tabs preview
        bool prevVert = ctx.Settings.UseVerticalTabs;
        main._verticalTabBar.Visible = true;
        main._tabBar.Visible = false;
        main.RenderTabs();
        Application.DoEvents();
        using (var bmp = new Bitmap(main.Width, main.Height))
        {
            main.DrawToBitmap(bmp, new Rectangle(0, 0, main.Width, main.Height));
            bmp.Save(Path.Combine(outDir, "vertical_tabs.png"), ImageFormat.Png);
        }
        main._verticalTabBar.Visible = prevVert;
        main._tabBar.Visible = !prevVert;

        // Capture Split View preview
        main._splitPane.Width = 560;
        main._splitSplitter.Visible = true;
        main._splitPane.Visible = true;
        main._splitUrlBox.Text = "https://github.com/edizdar/ED-Browser";
        Application.DoEvents();
        using (var bmp = new Bitmap(main.Width, main.Height))
        {
            main.DrawToBitmap(bmp, new Rectangle(0, 0, main.Width, main.Height));
            bmp.Save(Path.Combine(outDir, "split_view.png"), ImageFormat.Png);
        }
        main._splitPane.Visible = false;
        main._splitSplitter.Visible = false;

        // Capture Task Manager preview
        using (var tmDlg = new TaskManagerDialog(ThemeService.GetPalette(ctx.Settings.Theme, false), () => main._tabs.AsReadOnly(), _ => Task.CompletedTask, () => { }))
        {
            tmDlg.StartPosition = FormStartPosition.Manual;
            tmDlg.Location = new Point(-32000, -32000);
            tmDlg.Show();
            Application.DoEvents();
            using var bmp = new Bitmap(tmDlg.Width, tmDlg.Height);
            tmDlg.DrawToBitmap(bmp, new Rectangle(0, 0, tmDlg.Width, tmDlg.Height));
            bmp.Save(Path.Combine(outDir, "task_manager.png"), ImageFormat.Png);
            tmDlg.Close();
        }

        var palette = ThemeService.GetPalette(ctx.Settings.Theme, false);

        // Capture AppMenuPopup preview
        var menuState = main.BuildAppMenuState(49);
        using (var popup = new AppMenuPopup(main, new AppMenuState
        {
            Version = menuState.Version,
            TotalRamMb = 49,
            IsDarkTheme = true,
            AdBlockEnabled = true,
            ShowBookmarkBar = ctx.Settings.ShowBookmarkBar,
            CanReopenClosedTab = true,
            HasNavigatedTab = true,
            ZoomPercent = 100
        }, palette, new Point(-31000, -31800), enableOutsideDismiss: false))
        {
            popup.Location = new Point(-32000, -32000);
            popup.Show();
            Application.DoEvents();
            using var bmp = new Bitmap(popup.Width, popup.Height);
            popup.DrawToBitmap(bmp, new Rectangle(0, 0, popup.Width, popup.Height));
            bmp.Save(Path.Combine(outDir, "app_menu.png"), ImageFormat.Png);
            popup.SafeClose();
        }

        // Capture Docked DevTools preview
        main._devToolsPanel.Visible = true;
        main._devToolsSplitter.Visible = true;
        main.ApplyDevToolsDockMode(DevToolsDockMode.Right);
        main._devToolsPanel.PopulatePreviewSampleData();
        Application.DoEvents();
        using (var bmp = new Bitmap(main.Width, main.Height))
        {
            main.DrawToBitmap(bmp, new Rectangle(0, 0, main.Width, main.Height));
            bmp.Save(Path.Combine(outDir, "devtools_docked.png"), ImageFormat.Png);
        }
        main.CloseDevToolsPanel();

        // Capture ClearBrowsingDataDialog preview
        using (var clrDlg = new ClearBrowsingDataDialog(palette))
        {
            clrDlg.StartPosition = FormStartPosition.Manual;
            clrDlg.Location = new Point(-32000, -32000);
            clrDlg.Show();
            Application.DoEvents();
            using var bmp = new Bitmap(clrDlg.Width, clrDlg.Height);
            clrDlg.DrawToBitmap(bmp, new Rectangle(0, 0, clrDlg.Width, clrDlg.Height));
            bmp.Save(Path.Combine(outDir, "clear_data_dialog.png"), ImageFormat.Png);
            clrDlg.Close();
        }

        // Capture ExtensionsDialog preview
        using (var extDlg = new ExtensionsDialog(ctx, null, _u => { }, palette))
        {
            extDlg.StartPosition = FormStartPosition.Manual;
            extDlg.Location = new Point(-32000, -32000);
            extDlg.Show();
            Application.DoEvents();
            using var bmp = new Bitmap(extDlg.Width, extDlg.Height);
            extDlg.DrawToBitmap(bmp, new Rectangle(0, 0, extDlg.Width, extDlg.Height));
            bmp.Save(Path.Combine(outDir, "extensions_dialog.png"), ImageFormat.Png);
            extDlg.Close();
        }

        // Capture VpnPrivacyPopup preview with verified sample servers & live connected badge
        bool prevVpn = ctx.Settings.VpnEnabled;
        var prevMode = ctx.Settings.ProxyMode;
        using (var vpnPop = new VpnPrivacyPopup(main, ctx, palette, new Point(-31800, -31800), () => { }, () => { }, _u => { }, enableOutsideDismiss: false))
        {
            vpnPop.Location = new Point(-32000, -32000);
            vpnPop.Show();
            vpnPop.PopulatePreviewSample();
            Application.DoEvents();
            using var bmp = new Bitmap(vpnPop.Width, vpnPop.Height);
            vpnPop.DrawToBitmap(bmp, new Rectangle(0, 0, vpnPop.Width, vpnPop.Height));
            bmp.Save(Path.Combine(outDir, "vpn_privacy_popup.png"), ImageFormat.Png);
            vpnPop.SafeClose();
        }
        ctx.Settings.VpnEnabled = prevVpn;
        ctx.Settings.ProxyMode = prevMode;

        // Capture History Panel preview with sample entries if empty
        bool addedSampleHist = false;
        if (ctx.History.Count == 0)
        {
            addedSampleHist = true;
            ctx.History.Add(new HistoryEntry { Title = "Örnek Sayfa", Url = "https://example.com" });
            ctx.History.Add(new HistoryEntry { Title = "GitHub — edizdar/ED-Browser", Url = "https://github.com/edizdar/ED-Browser" });
        }
        main._sidePanel.ShowMode("hist");
        Application.DoEvents();
        using (var bmp = new Bitmap(main.Width, main.Height))
        {
            main.DrawToBitmap(bmp, new Rectangle(0, 0, main.Width, main.Height));
            bmp.Save(Path.Combine(outDir, "history_panel.png"), ImageFormat.Png);
        }
        if (addedSampleHist) ctx.History.Clear();
        main._sidePanel.HidePanel();

        var sampleBms = new List<BookmarkItem>
        {
            new() { Type = "folder", Name = "İş" },
            new() { Type = "folder", Name = "Araçlar" }
        };
        using (var bmDlg = new BookmarkEditDialog(sampleBms, null, "Örnek Site", "https://example.com", palette))
        {
            bmDlg.StartPosition = FormStartPosition.Manual;
            bmDlg.Location = new Point(-32000, -32000);
            bmDlg.Show();
            Application.DoEvents();
            using var bmp = new Bitmap(bmDlg.Width, bmDlg.Height);
            bmDlg.DrawToBitmap(bmp, new Rectangle(0, 0, bmDlg.Width, bmDlg.Height));
            bmp.Save(Path.Combine(outDir, "bookmark_dialog.png"), ImageFormat.Png);
            bmDlg.Close();
        }

        // Capture BookmarkManagerDialog preview with sample hierarchy
        var prevBmsSnapshot = ctx.Bookmarks.ToList();
        if (ctx.Bookmarks.Count < 3)
        {
            ctx.Bookmarks.Add(new BookmarkItem
            {
                Type = "folder",
                Name = "Araçlar",
                Children = new List<BookmarkItem>
                {
                    new() { Type = "bookmark", Name = "GitHub", Url = "https://github.com/edizdar/ED-Browser" },
                    new() { Type = "bookmark", Name = "Cloudflare DNS", Url = "https://1.1.1.1" }
                }
            });
            ctx.Bookmarks.Add(new BookmarkItem { Type = "bookmark", Name = "Erol Dizdar", Url = "https://www.eroldizdar.tr" });
        }
        using (var bmMgrDlg = new BookmarkManagerDialog(ctx, palette, _ => { }, _ => { }, () => { }))
        {
            bmMgrDlg.StartPosition = FormStartPosition.Manual;
            bmMgrDlg.Location = new Point(-32000, -32000);
            bmMgrDlg.Show();
            Application.DoEvents();
            using var bmp = new Bitmap(bmMgrDlg.Width, bmMgrDlg.Height);
            bmMgrDlg.DrawToBitmap(bmp, new Rectangle(0, 0, bmMgrDlg.Width, bmMgrDlg.Height));
            bmp.Save(Path.Combine(outDir, "bookmark_manager.png"), ImageFormat.Png);
            bmMgrDlg.Close();
        }
        ctx.Bookmarks.Clear();
        ctx.Bookmarks.AddRange(prevBmsSnapshot);

        using var dlg = new SettingsDialog(ctx, palette, () => { }, () => { });
        dlg.StartPosition = FormStartPosition.Manual;
        dlg.Location = new Point(-32000, -32000);
        dlg.Show();
        string[] names = { "settings_general.png", "settings_privacy.png", "settings_performance.png", "settings_system.png" };
        for (int i = 0; i < names.Length; i++)
        {
            dlg.SelectSection(i);
            Application.DoEvents();
            using var bmp = new Bitmap(dlg.Width, dlg.Height);
            dlg.DrawToBitmap(bmp, new Rectangle(0, 0, dlg.Width, dlg.Height));
            bmp.Save(Path.Combine(outDir, names[i]), ImageFormat.Png);
        }
        dlg.Close();
        if (addedSampleBm) ctx.Bookmarks.Clear();
        ctx.Settings.ShowBookmarkBar = prevBmBar;
        main.Close();
        ctx.Favicons.Dispose();
        ctx.VpnRouter.Dispose();
    }
}

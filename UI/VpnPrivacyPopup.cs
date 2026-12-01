using System.Runtime.InteropServices;
using EDBrowser.Models;
using EDBrowser.Services;

namespace EDBrowser.UI;

/// <summary>
/// Opera-VPN-style effortless 1-Click VPN popup:
/// Big ON/OFF switch, 4 clean Location pills (En İyi Konum / Avrupa / Amerika / Asya),
/// instant 1-click server rotation, live speed & exit IP badge, plus a collapsible
/// Advanced & Privacy Shield drawer (Kill Switch, WARP, Tor, Custom Profiles, DoH, AdBlock).
/// </summary>
public sealed class VpnPrivacyPopup : Form
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private const int CS_DROPSHADOW = 0x00020000;
    private const int VK_LBUTTON = 0x01;
    private const int VK_RBUTTON = 0x02;

    private static readonly ProxyMode[] ModeOrder =
    {
        ProxyMode.FreeCommunity,
        ProxyMode.CloudflareWarp,
        ProxyMode.Tor,
        ProxyMode.Custom
    };

    private static readonly (string Code, string Label)[] Regions =
    {
        ("ALL", "En İyi Konum"),
        ("EU", "Avrupa"),
        ("US", "Amerika"),
        ("AS", "Asya")
    };

    private static List<FreeVpnServer> _cachedServers = new();

    private readonly Form? _ownerForm;
    private readonly BrowserContext _ctx;
    private readonly ThemePalette _p;
    private readonly Action _onSettingsChanged;
    private readonly Action<string> _openTabAction;
    private readonly Point _anchorBottomLeftScreen;
    private readonly System.Windows.Forms.Timer _outsideClickTimer;
    private readonly System.Windows.Forms.Timer _bwTimer;
    private readonly Panel _host;
    private readonly Panel _advancedPanel;
    private readonly IconButton _advancedToggleBtn;
    private readonly int _popupW;
    private readonly int _compactHeight;
    private readonly int _expandedHeight;
    private readonly float _sc;
    private bool _advancedExpanded;
    private bool _closing;
    private bool _suppressOutsideDismiss;
    private bool _comboDropDownOpen;
    private DateTime _lastComboCloseUtc = DateTime.MinValue;
    private bool _syncingUi;

    private readonly ModernCardPanel _heroCard;
    private readonly Label _heroStatusLbl;
    private readonly Label _bwLbl;
    private readonly ModernToggleSwitch _vpnToggle;
    private readonly Dictionary<string, IconButton> _regionBtns = new(StringComparer.OrdinalIgnoreCase);
    private readonly IconButton _nextServerBtn;
    private readonly IconButton _testIpBtn;
    private readonly Label _ipResultLbl;

    // Advanced drawer controls
    private readonly ModernToggleSwitch _killSwitchToggle;
    private readonly ComboBox _modeCombo;
    private readonly ComboBox _freeServerCombo;
    private readonly ModernButton _scanBtn;
    private readonly ComboBox _profileCombo;
    private readonly RoundedTextBox _proxyBox;
    private readonly ComboBox _dohCombo;
    private readonly Label _tunnelProbeLbl;

    public bool IsComboDropDownGuardActive => _comboDropDownOpen || _suppressOutsideDismiss;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= CS_DROPSHADOW;
            return cp;
        }
    }

    public VpnPrivacyPopup(
        Form? ownerForm,
        BrowserContext ctx,
        ThemePalette palette,
        Point anchorBottomLeftScreen,
        Action onSettingsChanged,
        Action _unusedRestartCallback,
        Action<string> openTabAction,
        bool enableOutsideDismiss = true)
    {
        _ownerForm = ownerForm;
        _ctx = ctx;
        _p = palette;
        _anchorBottomLeftScreen = anchorBottomLeftScreen;
        _onSettingsChanged = onSettingsChanged;
        _openTabAction = openTabAction;

        // Hydrate from session-wide pre-warmed pool
        if (_ctx.CachedFreeVpnServers.Count > 0 &&
            (DateTime.UtcNow - _ctx.CachedFreeVpnServersUtc).TotalMinutes < 6)
        {
            _cachedServers = _ctx.CachedFreeVpnServers.ToList();
        }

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

        _sc = DeviceDpi > 0 ? DeviceDpi / 96f : 1f;
        int S(int px) => (int)Math.Round(px * _sc);

        _popupW = S(388);
        int padX = S(14);
        int innerW = _popupW - padX * 2;

        _host = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _p.SurfaceBg,
            AutoScroll = false
        };
        Controls.Add(_host);

        var s = _ctx.Settings;
        int y = S(12);

        // ── 1. Opera-Style Hero Power Card ────────────────────────────────────────
        int heroH = S(82);
        _heroCard = new ModernCardPanel
        {
            Location = new Point(padX, y),
            Size = new Size(innerW, heroH),
            FillColor = _p.ElevatedBg,
            BorderColor = s.VpnEnabled ? _p.Green : _p.Border
        };

        int togW = S(54);
        int togH = S(28);
        var heroTitle = new Label
        {
            Text = "Ücretsiz VPN",
            Location = new Point(S(14), S(10)),
            Size = new Size(innerW - togW - S(30), S(24)),
            Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
            ForeColor = _p.TextPrimary,
            BackColor = Color.Transparent,
            UseMnemonic = false
        };

        _heroStatusLbl = new Label
        {
            Location = new Point(S(14), S(35)),
            Size = new Size(innerW - togW - S(30), S(20)),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            UseMnemonic = false
        };

        _bwLbl = new Label
        {
            Text = "Hız: ↓ 0.0 KB/s   ↑ 0.0 KB/s",
            Location = new Point(S(14), S(56)),
            Size = new Size(innerW - S(28), S(18)),
            Font = new Font("Segoe UI", 7.75f),
            ForeColor = _p.TextMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            UseMnemonic = false
        };

        _vpnToggle = new ModernToggleSwitch
        {
            Checked = s.VpnEnabled,
            Location = new Point(innerW - togW - S(14), S(18)),
            Size = new Size(togW, togH),
            OnColorStart = _p.Green,
            OnColorEnd = _p.Accent,
            OffTrackColor = _p.Border
        };

        _heroCard.Controls.AddRange(new Control[] { heroTitle, _heroStatusLbl, _bwLbl, _vpnToggle });
        _host.Controls.Add(_heroCard);
        y += heroH + S(12);

        // ── 2. 4 Clean Opera-Style Virtual Location Pills ─────────────────────────
        var locTitle = new Label
        {
            Text = "Sanal Konum",
            Location = new Point(padX, y),
            Size = new Size(innerW, S(18)),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = _p.TextSecondary,
            UseMnemonic = false
        };
        _host.Controls.Add(locTitle);
        y += S(22);

        int gridGap = S(8);
        int pillW = (innerW - gridGap) / 2;
        int pillH = S(34);
        for (int i = 0; i < Regions.Length; i++)
        {
            var reg = Regions[i];
            int col = i % 2;
            int row = i / 2;
            var btn = new IconButton
            {
                IconType = VectorIcon.Globe,
                LabelText = reg.Label,
                Location = new Point(padX + col * (pillW + gridGap), y + row * (pillH + gridGap)),
                Size = new Size(pillW, pillH),
                IconSizePx = 13,
                CornerRadius = 9,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
                NormalBg = _p.ElevatedBg,
                HoverBg = _p.HoverBg,
                IconColor = _p.TextPrimary,
                BorderColor = _p.Border
            };
            var code = reg.Code;
            btn.Click += async (_, _) => await SelectRegionQuickAsync(code);
            _regionBtns[code] = btn;
            _host.Controls.Add(btn);
        }
        y += pillH * 2 + gridGap + S(12);

        // ── 3. Quick 1-Click Server Switch + Exit IP Row ──────────────────────────
        int btnGap = S(8);
        int switchW = S(162);
        _nextServerBtn = MakeSmallBtn("↻ Hızlı Sunucuya Geç", new Point(padX, y), switchW, S(30), async (_, _) => await RotateOrScanServerAsync());
        _testIpBtn = MakeSmallBtn("IP Kontrol Et", new Point(padX + switchW + btnGap, y), innerW - switchW - btnGap, S(30), async (_, _) => await RunIpTraceTestAsync());
        _host.Controls.AddRange(new Control[] { _nextServerBtn, _testIpBtn });
        y += S(34);

        _ipResultLbl = new Label
        {
            Text = "Çıkış IP: Bağlanınca otomatik görünür",
            Location = new Point(padX, y),
            Size = new Size(innerW, S(20)),
            Font = new Font("Segoe UI", 8f),
            ForeColor = _p.TextMuted,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false
        };
        _host.Controls.Add(_ipResultLbl);
        y += S(24);

        // ── 4. Collapsible Advanced & Privacy Shield Toggle ───────────────────────
        _advancedToggleBtn = MakeSmallBtn("⚙ Gelişmiş Ayarlar & Gizlilik Kalkanı ▾", new Point(padX, y), innerW, S(30), (_, _) => ToggleAdvancedDrawer());
        _host.Controls.Add(_advancedToggleBtn);
        y += S(38);

        _compactHeight = y + S(4);

        // ── 5. Advanced & Privacy Shield Drawer (Collapsed by default) ────────────
        _advancedPanel = new Panel
        {
            Location = new Point(0, y),
            Size = new Size(_popupW, S(10)),
            BackColor = _p.SurfaceBg,
            Visible = false
        };
        int ay = S(4);
        ay = AddDivider(_advancedPanel, ay, padX, innerW, S);

        // Kill Switch
        (_killSwitchToggle, ay) = AddToggleRow(_advancedPanel, "Kill Switch (VPN koparsa trafiği kes)", s.VpnKillSwitch, ay, padX, innerW, S, v =>
        {
            _ctx.Settings.VpnKillSwitch = v;
            ApplyLiveAndNotify();
        });
        ay += S(2);

        // Tunnel Mode
        int modeLblW = S(96);
        _advancedPanel.Controls.Add(new Label
        {
            Text = "Tünel Modu:",
            Location = new Point(padX, ay + S(4)),
            Size = new Size(modeLblW, S(22)),
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            ForeColor = _p.TextSecondary,
            UseMnemonic = false
        });
        int curModeIdx = Math.Max(0, Array.IndexOf(ModeOrder, s.ProxyMode));
        _modeCombo = MakeCombo(new Point(padX + modeLblW, ay + S(1)), innerW - modeLblW, new[]
        {
            "Ücretsiz VPN (Otomatik)",
            "Cloudflare WARP (:40000)",
            "Tor Ağı (:9050)",
            "Özel Proxy / VPN Profili"
        }, curModeIdx);
        _advancedPanel.Controls.Add(_modeCombo);
        ay += S(32);

        // Verified server dropdown + Scan
        _scanBtn = new ModernButton
        {
            Text = "Sunucu Bul",
            Primary = true,
            Height = S(27)
        };
        _scanBtn.ApplyTheme(_p);
        _scanBtn.FitWidthToText(96, 18);
        _scanBtn.Location = new Point(padX + innerW - _scanBtn.Width, ay);

        _freeServerCombo = MakeCombo(new Point(padX, ay + S(1)), innerW - _scanBtn.Width - S(8), Array.Empty<string>(), 0);
        PopulateFreeServerCombo();
        _advancedPanel.Controls.AddRange(new Control[] { _freeServerCombo, _scanBtn });
        ay += S(32);

        // Local WARP/Tor probe
        _tunnelProbeLbl = new Label
        {
            Text = "Yerel tüneller kontrol ediliyor…",
            Location = new Point(padX, ay),
            Size = new Size(innerW, S(18)),
            Font = new Font("Segoe UI", 7.75f),
            ForeColor = _p.TextMuted,
            UseMnemonic = false
        };
        _advancedPanel.Controls.Add(_tunnelProbeLbl);
        ay += S(22);

        // Custom VPN Profiles
        int btnDelW = S(42);
        int btnAddW = S(58);
        int profComboW = innerW - btnAddW - btnDelW - S(10);
        _profileCombo = MakeCombo(new Point(padX, ay + S(1)), profComboW, Array.Empty<string>(), 0);
        var addProfBtn = MakeSmallBtn("+ Ekle", new Point(padX + profComboW + S(5), ay), btnAddW, S(26), (_, _) => AddVpnProfileInline());
        var delProfBtn = MakeSmallBtn("Sil", new Point(padX + profComboW + btnAddW + S(10), ay), btnDelW, S(26), (_, _) => DeleteActiveVpnProfile());
        _advancedPanel.Controls.AddRange(new Control[] { _profileCombo, addProfBtn, delProfBtn });
        ay += S(31);

        _proxyBox = new RoundedTextBox
        {
            Location = new Point(padX, ay),
            Size = new Size(innerW, S(28)),
            Text = s.CustomProxy,
            PlaceholderText = "Özel proxy: socks5://127.0.0.1:1080 veya http://host:port"
        };
        _proxyBox.ApplyTheme(_p);
        _proxyBox.Inner.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                _ctx.Settings.CustomProxy = _proxyBox.Text.Trim();
                if (!string.IsNullOrEmpty(_ctx.Settings.CustomProxy))
                {
                    _ctx.Settings.ProxyMode = ProxyMode.Custom;
                    _ctx.Settings.VpnEnabled = true;
                }
                SyncControlsFromSettings();
                ApplyLiveAndNotify();
            }
        };
        _advancedPanel.Controls.Add(_proxyBox);
        ay += S(34);
        PopulateProfilesCombo();

        // Quick 1-click Profile Sources
        int resGap = S(6);
        int resW = (innerW - resGap * 2) / 3;
        var warpLinkBtn = MakeSmallBtn("WARP İndir", new Point(padX, ay), resW, S(25), (_, _) => OpenUrlExternalSafe("https://one.one.one.one/"));
        var torLinkBtn = MakeSmallBtn("Tor İndir", new Point(padX + resW + resGap, ay), resW, S(25), (_, _) => OpenUrlExternalSafe("https://www.torproject.org/download/"));
        var extVpnBtn = MakeSmallBtn("VPN Eklentisi", new Point(padX + (resW + resGap) * 2, ay), innerW - (resW + resGap) * 2, S(25), (_, _) => OpenUrlExternalSafe("https://chromewebstore.google.com/search/vpn"));
        _advancedPanel.Controls.AddRange(new Control[] { warpLinkBtn, torLinkBtn, extVpnBtn });
        ay += S(30);

        ay = AddDivider(_advancedPanel, ay, padX, innerW, S);

        // Privacy Shields
        ay = AddSectionTitle(_advancedPanel, "Anlık Gizlilik Kalkanları", ay, padX, innerW, S);
        (_, ay) = AddToggleRow(_advancedPanel, "Reklam & İzleyici Engelleyici", s.AdBlockEnabled, ay, padX, innerW, S, v =>
        {
            _ctx.Settings.AdBlockEnabled = v;
            _ctx.Storage.SaveSettings(_ctx.Settings);
            _onSettingsChanged();
        });
        (_, ay) = AddToggleRow(_advancedPanel, "Otomatik Çerez Penceresi Engelleyici", s.AutoHideCookieBanners, ay, padX, innerW, S, v =>
        {
            _ctx.Settings.AutoHideCookieBanners = v;
            _ctx.Storage.SaveSettings(_ctx.Settings);
        });
        (_, ay) = AddToggleRow(_advancedPanel, "HTTPS-Only (Otomatik HTTPS)", s.HttpsOnlyMode, ay, padX, innerW, S, v =>
        {
            _ctx.Settings.HttpsOnlyMode = v;
            _ctx.Storage.SaveSettings(_ctx.Settings);
        });
        (_, ay) = AddToggleRow(_advancedPanel, "URL İzleme Temizleyici (utm / fbclid)", s.StripTrackingParams, ay, padX, innerW, S, v =>
        {
            _ctx.Settings.StripTrackingParams = v;
            _ctx.Storage.SaveSettings(_ctx.Settings);
        });
        (_, ay) = AddToggleRow(_advancedPanel, "WebRTC Yerel IP Sızıntı Koruması*", s.WebRtcLeakProtection, ay, padX, innerW, S, v =>
        {
            _ctx.Settings.WebRtcLeakProtection = v;
            _ctx.Storage.SaveSettings(_ctx.Settings);
        });
        (_, ay) = AddToggleRow(_advancedPanel, "Parmak İzi + GPC / DNT Başlıkları", s.FingerprintProtection, ay, padX, innerW, S, v =>
        {
            _ctx.Settings.FingerprintProtection = v;
            _ctx.Settings.SendGpcAndDnt = v;
            _ctx.Storage.SaveSettings(_ctx.Settings);
        });

        int dohLblW = S(124);
        _advancedPanel.Controls.Add(new Label
        {
            Text = "DNS-over-HTTPS*:",
            Location = new Point(padX, ay + S(4)),
            Size = new Size(dohLblW, S(22)),
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            ForeColor = _p.TextSecondary,
            UseMnemonic = false
        });
        _dohCombo = MakeCombo(new Point(padX + dohLblW, ay + S(1)), innerW - dohLblW, new[]
        {
            "Kapalı (Sistem DNS)",
            "Cloudflare (1.1.1.1)",
            "Quad9 Güvenli (9.9.9.9)",
            "AdGuard DNS (Reklamsız)"
        }, (int)s.DohProvider);
        _dohCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingUi) return;
            _ctx.Settings.DohProvider = (DohProvider)Math.Clamp(_dohCombo.SelectedIndex, 0, 3);
            _ctx.Storage.SaveSettings(_ctx.Settings);
            _onSettingsChanged();
        };
        _advancedPanel.Controls.Add(_dohCombo);
        ay += S(34);

        _advancedPanel.Height = ay + S(4);
        _host.Controls.Add(_advancedPanel);
        _expandedHeight = _compactHeight + _advancedPanel.Height;

        WireInteractiveEvents();
        UpdateRegionPillsUi();
        UpdateHeroCardUi();
        ApplyPopupSizeAndPosition();

        Paint += (_, e) =>
        {
            using var pen = new Pen(_p.Border, 1.2f);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        };

        _bwTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _bwTimer.Tick += (_, _) => UpdateBandwidthLabel();

        _outsideClickTimer = new System.Windows.Forms.Timer { Interval = 80 };
        if (enableOutsideDismiss)
        {
            Deactivate += (_, _) =>
            {
                if (!ShouldIgnoreOutsideDismiss())
                    SafeClose();
            };
            _outsideClickTimer.Tick += (_, _) =>
            {
                if (ShouldIgnoreOutsideDismiss() || _closing || IsDisposed || !Visible) return;
                bool lDown = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
                bool rDown = (GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0;
                if ((lDown || rDown) && !Bounds.Contains(Cursor.Position))
                    SafeClose();
            };
            Shown += async (_, _) =>
            {
                _outsideClickTimer.Start();
                _bwTimer.Start();
                await ProbeLocalTunnelsAsync();
                if (_ctx.Settings.VpnEnabled && !IsDisposed)
                    _ = RunIpTraceTestAsync(silent: true);
            };
        }
    }

    private void ToggleAdvancedDrawer()
    {
        _advancedExpanded = !_advancedExpanded;
        _advancedPanel.Visible = _advancedExpanded;
        _advancedToggleBtn.LabelText = _advancedExpanded
            ? "⚙ Gelişmiş Ayarlar & Gizlilik Kalkanı ▴"
            : "⚙ Gelişmiş Ayarlar & Gizlilik Kalkanı ▾";
        _advancedToggleBtn.Invalidate();
        ApplyPopupSizeAndPosition();
    }

    private void ApplyPopupSizeAndPosition()
    {
        int desiredH = _advancedExpanded ? _expandedHeight : _compactHeight;
        var wa = Screen.FromPoint(_anchorBottomLeftScreen).WorkingArea;
        int maxH = Math.Max(320, wa.Height - 28);
        bool needsScroll = desiredH > maxH;
        _host.AutoScroll = needsScroll;
        int finalH = Math.Min(desiredH, maxH);
        int finalW = _popupW + (needsScroll ? SystemInformation.VerticalScrollBarWidth : 0);

        int posX = Math.Clamp(_anchorBottomLeftScreen.X, wa.Left + 8, wa.Right - finalW - 8);
        int posY = _anchorBottomLeftScreen.Y + finalH <= wa.Bottom - 6
            ? _anchorBottomLeftScreen.Y
            : Math.Max(wa.Top + 6, wa.Bottom - finalH - 8);

        Size = new Size(finalW, finalH);
        Location = new Point(posX, posY);
        Invalidate();
    }

    private void UpdateRegionPillsUi()
    {
        var active = string.IsNullOrWhiteSpace(_ctx.Settings.VpnPreferredRegion)
            ? "ALL"
            : _ctx.Settings.VpnPreferredRegion;
        foreach (var (code, btn) in _regionBtns)
        {
            bool sel = code.Equals(active, StringComparison.OrdinalIgnoreCase);
            btn.NormalBg = sel ? Color.FromArgb(40, _p.Accent) : _p.ElevatedBg;
            btn.BorderColor = sel ? _p.Accent : _p.Border;
            btn.IconColor = sel ? _p.Accent : _p.TextPrimary;
            btn.Invalidate();
        }
    }

    private async Task SelectRegionQuickAsync(string regionCode)
    {
        if (IsDisposed) return;
        _ctx.Settings.VpnPreferredRegion = regionCode;
        _ctx.Settings.ProxyMode = ProxyMode.FreeCommunity;
        _ctx.Storage.SaveSettings(_ctx.Settings);
        UpdateRegionPillsUi();

        // Instant connect if pre-warmed pool already has a fresh relay matching this region
        bool cacheFresh = _cachedServers.Count > 0 &&
                          (DateTime.UtcNow - _ctx.CachedFreeVpnServersUtc).TotalMinutes < 5;
        if (cacheFresh)
        {
            var match = _cachedServers.FirstOrDefault(s => ProxyService.MatchesRegion(s.CountryCode, regionCode));
            if (match is not null)
            {
                SelectFreeServer(match, activateVpn: true);
                _ = RunIpTraceTestAsync(silent: true);
                return;
            }
        }

        _ctx.Settings.VpnEnabled = true;
        SyncControlsFromSettings();
        await ScanFreeServersAsync(autoConnectFirst: true);
    }

    private async Task RotateOrScanServerAsync()
    {
        if (IsDisposed) return;
        bool cacheFresh = _cachedServers.Count > 1 &&
                          (DateTime.UtcNow - _ctx.CachedFreeVpnServersUtc).TotalMinutes < 5;
        if (cacheFresh)
        {
            int curIdx = _cachedServers.FindIndex(s =>
                s.ProxyUrl.Equals(_ctx.Settings.ActiveFreeServerUrl, StringComparison.OrdinalIgnoreCase));
            var next = _cachedServers[(curIdx + 1) % _cachedServers.Count];
            SelectFreeServer(next, activateVpn: true);
            _ = RunIpTraceTestAsync(silent: true);
            return;
        }

        await ScanFreeServersAsync(autoConnectFirst: true);
    }

    private void UpdateBandwidthLabel()
    {
        if (IsDisposed) return;
        var bw = _ctx.VpnRouter.SampleBandwidth();
        string totalStr = FormatBytes(bw.TotalDown + bw.TotalUp);
        _bwLbl.Text = $"Hız: ↓ {bw.DownKBps:0.0} KB/s   ↑ {bw.UpKBps:0.0} KB/s   •   {totalStr}";
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.0} KB";
        return $"{bytes / (1024.0 * 1024.0):0.0} MB";
    }

    private bool ShouldIgnoreOutsideDismiss() =>
        _suppressOutsideDismiss || _comboDropDownOpen || (DateTime.UtcNow - _lastComboCloseUtc).TotalMilliseconds < 240;

    private void WireInteractiveEvents()
    {
        _vpnToggle.CheckedChanged += async (_, _) =>
        {
            if (_syncingUi) return;
            bool enable = _vpnToggle.Checked;
            _ctx.Settings.VpnEnabled = enable;

            if (enable)
            {
                if (_ctx.Settings.ProxyMode is ProxyMode.Direct or ProxyMode.System)
                {
                    bool warpOpen = ProxyService.IsPortOpenFast("127.0.0.1", 40000, 120);
                    _ctx.Settings.ProxyMode = warpOpen ? ProxyMode.CloudflareWarp : ProxyMode.FreeCommunity;
                    SyncControlsFromSettings();
                }

                if (_ctx.Settings.ProxyMode == ProxyMode.CloudflareWarp &&
                    !await ProxyService.CheckLocalPortAsync("127.0.0.1", 40000, 250))
                {
                    if (IsDisposed) return;
                    // Fall back smoothly to FreeCommunity if user just wants 1-click VPN
                    _ctx.Settings.ProxyMode = ProxyMode.FreeCommunity;
                    SyncControlsFromSettings();
                }

                if (_ctx.Settings.ProxyMode == ProxyMode.Tor &&
                    !await ProxyService.CheckLocalPortAsync("127.0.0.1", 9050, 250) &&
                    !await ProxyService.CheckLocalPortAsync("127.0.0.1", 9150, 250))
                {
                    if (IsDisposed) return;
                    _ctx.Settings.VpnEnabled = false;
                    SyncControlsFromSettings();
                    _heroStatusLbl.ForeColor = _p.Red;
                    _heroStatusLbl.Text = "Tor (:9050) çalışmıyor — önce Tor'u açın veya Ücretsiz VPN seçin";
                    ApplyLiveAndNotify();
                    return;
                }

                if (_ctx.Settings.ProxyMode == ProxyMode.FreeCommunity)
                {
                    // Instant connect from pre-warmed pool (0-wait Opera VPN feel!)
                    bool cacheFresh = _cachedServers.Count > 0 &&
                                      (DateTime.UtcNow - _ctx.CachedFreeVpnServersUtc).TotalMinutes < 5;
                    if (cacheFresh)
                    {
                        var preferred = _cachedServers.FirstOrDefault(x =>
                            ProxyService.MatchesRegion(x.CountryCode, _ctx.Settings.VpnPreferredRegion)) ?? _cachedServers[0];
                        SelectFreeServer(preferred, activateVpn: true);
                        _ = RunIpTraceTestAsync(silent: true);
                        return;
                    }

                    var curUrl = _ctx.Settings.ActiveFreeServerUrl;
                    if (!string.IsNullOrWhiteSpace(curUrl))
                    {
                        _heroStatusLbl.ForeColor = _p.Accent;
                        _heroStatusLbl.Text = "Bağlanıyor…";
                        bool alive = await ProxyService.VerifyRelayMultiSiteAsync(curUrl, 2800);
                        if (IsDisposed) return;
                        if (alive && _ctx.VpnRouter.HasFailoverRoutes)
                        {
                            ApplyLiveAndNotify();
                            _ = RunIpTraceTestAsync(silent: true);
                            return;
                        }
                    }

                    await ScanFreeServersAsync(autoConnectFirst: true);
                    return;
                }
            }
            else
            {
                _ipResultLbl.ForeColor = _p.TextMuted;
                _ipResultLbl.Text = "Çıkış IP: VPN kapalı (Doğrudan bağlantı)";
            }

            ApplyLiveAndNotify();
            if (enable)
                _ = RunIpTraceTestAsync(silent: true);
        };

        _modeCombo.SelectedIndexChanged += async (_, _) =>
        {
            if (_syncingUi) return;
            int idx = Math.Clamp(_modeCombo.SelectedIndex, 0, ModeOrder.Length - 1);
            var chosen = ModeOrder[idx];
            _ctx.Settings.ProxyMode = chosen;

            if (chosen == ProxyMode.FreeCommunity)
            {
                bool cacheFresh = _cachedServers.Count > 0 &&
                                  (DateTime.UtcNow - _ctx.CachedFreeVpnServersUtc).TotalMinutes < 5;
                if (cacheFresh)
                {
                    SelectFreeServer(_cachedServers[0], activateVpn: true);
                    return;
                }
                _ctx.Settings.VpnEnabled = true;
                SyncControlsFromSettings();
                await ScanFreeServersAsync(autoConnectFirst: true);
                return;
            }
            else if (chosen == ProxyMode.CloudflareWarp)
            {
                bool ok = await ProxyService.CheckLocalPortAsync("127.0.0.1", 40000, 250);
                if (IsDisposed) return;
                _ctx.Settings.VpnEnabled = ok;
                SyncControlsFromSettings();
                ApplyLiveAndNotify();
                if (!ok)
                {
                    _heroStatusLbl.ForeColor = _p.Red;
                    _heroStatusLbl.Text = "WARP (:40000) çalışmıyor — önce WARP'ı açın";
                }
                return;
            }
            else if (chosen == ProxyMode.Tor)
            {
                bool ok = await ProxyService.CheckLocalPortAsync("127.0.0.1", 9050, 250) ||
                          await ProxyService.CheckLocalPortAsync("127.0.0.1", 9150, 250);
                if (IsDisposed) return;
                _ctx.Settings.VpnEnabled = ok;
                SyncControlsFromSettings();
                ApplyLiveAndNotify();
                if (!ok)
                {
                    _heroStatusLbl.ForeColor = _p.Red;
                    _heroStatusLbl.Text = "Tor (:9050) çalışmıyor — önce Tor'u açın";
                }
                return;
            }
            else if (chosen == ProxyMode.Custom && !string.IsNullOrWhiteSpace(_proxyBox.Text))
            {
                _ctx.Settings.VpnEnabled = true;
            }

            SyncControlsFromSettings();
            ApplyLiveAndNotify();
        };

        _freeServerCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingUi) return;
            int idx = _freeServerCombo.SelectedIndex;
            if (idx > 0 && idx - 1 < _cachedServers.Count)
            {
                SelectFreeServer(_cachedServers[idx - 1], activateVpn: true);
                _ = RunIpTraceTestAsync(silent: true);
            }
        };

        _scanBtn.Click += async (_, _) => await ScanFreeServersAsync(autoConnectFirst: true);

        _profileCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingUi) return;
            int idx = _profileCombo.SelectedIndex;
            if (idx <= 0)
            {
                _ctx.Settings.ActiveVpnProfileId = string.Empty;
            }
            else if (idx - 1 < _ctx.Settings.VpnProfiles.Count)
            {
                var p = _ctx.Settings.VpnProfiles[idx - 1];
                _ctx.Settings.ActiveVpnProfileId = p.Id;
                _ctx.Settings.CustomProxy = p.ProxyUrl;
                _ctx.Settings.ProxyMode = ProxyMode.Custom;
                _ctx.Settings.VpnEnabled = true;
                SyncControlsFromSettings();
                ApplyLiveAndNotify();
            }
        };
    }

    private void SelectFreeServer(FreeVpnServer srv, bool activateVpn)
    {
        if (_cachedServers.Count > 0)
            _ctx.VpnRouter.SetFreeFailoverPool(_cachedServers);

        _ctx.Settings.ActiveFreeServerUrl = srv.ProxyUrl;
        _ctx.Settings.ActiveFreeServerLabel = srv.DisplayText;
        _ctx.Settings.ActiveFreeServerCountry = srv.CountryCode;
        _ctx.Settings.ProxyMode = ProxyMode.FreeCommunity;
        if (activateVpn)
            _ctx.Settings.VpnEnabled = true;

        if (!string.IsNullOrWhiteSpace(srv.ExitIp))
        {
            _ipResultLbl.ForeColor = _p.Green;
            _ipResultLbl.Text = $"Çıkış IP: {srv.ExitIp} ({srv.CountryName})";
        }

        SyncControlsFromSettings();
        ApplyLiveAndNotify();
    }

    private async Task ScanFreeServersAsync(bool autoConnectFirst)
    {
        if (IsDisposed) return;
        _scanBtn.Enabled = false;
        _nextServerBtn.Enabled = false;
        _scanBtn.Text = "Taranıyor…";
        _heroStatusLbl.ForeColor = _p.Accent;
        _heroStatusLbl.Text = "En hızlı ücretsiz sunucular bulunuyor…";

        try
        {
            var found = await ProxyService.DiscoverVerifiedFreeRelaysAsync(8, _ctx.Settings.VpnPreferredRegion);
            if (IsDisposed) return;

            if (found.Count > 0)
            {
                _cachedServers = found;
                _ctx.CachedFreeVpnServers = found;
                _ctx.CachedFreeVpnServersUtc = DateTime.UtcNow;
                _ctx.VpnRouter.SetFreeFailoverPool(found);
                PopulateFreeServerCombo();
                if (autoConnectFirst)
                    SelectFreeServer(found[0], activateVpn: true);
                else
                    UpdateHeroCardUi();
            }
            else
            {
                if (autoConnectFirst && !_ctx.Settings.VpnKillSwitch)
                {
                    _ctx.Settings.VpnEnabled = false;
                    SyncControlsFromSettings();
                    ApplyLiveAndNotify();
                }
                _heroStatusLbl.ForeColor = _p.Red;
                _heroStatusLbl.Text = "Şu an uygun sunucu bulunamadı — tekrar deneyin";
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _scanBtn.Enabled = true;
                _nextServerBtn.Enabled = true;
                _scanBtn.Text = "Sunucu Bul";
            }
        }
    }

    private void ApplyLiveAndNotify()
    {
        _ctx.VpnRouter.ApplySettings(_ctx.Settings);
        _ctx.Storage.SaveSettings(_ctx.Settings);
        UpdateHeroCardUi();
        _onSettingsChanged();
    }

    private void SyncControlsFromSettings()
    {
        _syncingUi = true;
        try
        {
            var s = _ctx.Settings;
            _vpnToggle.Checked = s.VpnEnabled;
            _killSwitchToggle.Checked = s.VpnKillSwitch;
            int modeIdx = Array.IndexOf(ModeOrder, s.ProxyMode);
            if (modeIdx >= 0 && modeIdx < _modeCombo.Items.Count)
                _modeCombo.SelectedIndex = modeIdx;
            if (_proxyBox.Text != s.CustomProxy)
                _proxyBox.Text = s.CustomProxy;
            PopulateFreeServerCombo();
            UpdateRegionPillsUi();
            UpdateHeroCardUi();
        }
        finally
        {
            _syncingUi = false;
        }
    }

    private void UpdateHeroCardUi()
    {
        var s = _ctx.Settings;
        _heroCard.BorderColor = _ctx.VpnRouter.IsKillSwitchBlocking
            ? _p.Red
            : (s.VpnEnabled ? _p.Green : _p.Border);
        _heroCard.Invalidate();

        if (!s.VpnEnabled)
        {
            _heroStatusLbl.ForeColor = _p.TextMuted;
            _heroStatusLbl.Text = "Kapalı • Tek tıkla ücretsiz bağlan";
            return;
        }

        if (_ctx.VpnRouter.IsKillSwitchBlocking)
        {
            _heroStatusLbl.ForeColor = _p.Red;
            _heroStatusLbl.Text = "Kill Switch Aktif • Trafik korunuyor";
            return;
        }

        _heroStatusLbl.ForeColor = _p.Green;
        _heroStatusLbl.Text = s.ProxyMode switch
        {
            ProxyMode.FreeCommunity when !string.IsNullOrEmpty(s.ActiveFreeServerLabel)
                => $"BAĞLI • {s.ActiveFreeServerLabel}",
            ProxyMode.FreeCommunity => "BAĞLI • Sunucu hazırlanıyor…",
            ProxyMode.CloudflareWarp => "BAĞLI • Cloudflare WARP (Sınırsız)",
            ProxyMode.Tor => "BAĞLI • Tor Ağı (:9050)",
            ProxyMode.Custom => $"BAĞLI • {ProxyService.GetActiveVpnProfile(s)?.Name ?? (string.IsNullOrEmpty(s.CustomProxy) ? "Özel Profil" : s.CustomProxy)}",
            _ => "BAĞLI"
        };
    }

    private async Task RunIpTraceTestAsync(bool silent = false)
    {
        _ctx.VpnRouter.ApplySettings(_ctx.Settings);
        if (!silent)
        {
            _ipResultLbl.Text = "Çıkış IP kontrol ediliyor…";
            _ipResultLbl.ForeColor = _p.Accent;
        }
        var res = await ProxyService.FetchTraceAsync(_ctx.Settings, _ctx.VpnRouter.ListenPort);
        if (IsDisposed) return;
        if (res.Success)
        {
            _ipResultLbl.ForeColor = _p.Green;
            _ipResultLbl.Text = $"Çıkış IP: {res.Ip} ({ProxyService.MapCountryNameTr(res.Location)}) • {res.TunnelLabel}";
        }
        else if (!silent)
        {
            _ipResultLbl.ForeColor = _p.Red;
            _ipResultLbl.Text = "Tünel yanıt vermedi — 'Hızlı Sunucuya Geç' deneyin";
        }
    }

    private void OpenUrlExternalSafe(string url)
    {
        SafeClose();
        if (_ownerForm is { IsDisposed: false, IsHandleCreated: true })
            _ownerForm.BeginInvoke(() => _openTabAction(url));
        else
            _openTabAction(url);
    }

    private void PopulateFreeServerCombo()
    {
        bool prev = _syncingUi;
        _syncingUi = true;
        try
        {
            _freeServerCombo.Items.Clear();
            if (_cachedServers.Count == 0)
            {
                _freeServerCombo.Items.Add(string.IsNullOrEmpty(_ctx.Settings.ActiveFreeServerLabel)
                    ? "— 'Sunucu Bul' ile canlı sunucu tara —"
                    : $"Kayıtlı: {_ctx.Settings.ActiveFreeServerLabel}");
                _freeServerCombo.SelectedIndex = 0;
                return;
            }

            _freeServerCombo.Items.Add($"— Hazır {_cachedServers.Count} Hızlı Sunucu —");
            int sel = 0;
            for (int i = 0; i < _cachedServers.Count; i++)
            {
                var srv = _cachedServers[i];
                _freeServerCombo.Items.Add(srv.DisplayText);
                if (srv.ProxyUrl.Equals(_ctx.Settings.ActiveFreeServerUrl, StringComparison.OrdinalIgnoreCase))
                    sel = i + 1;
            }
            _freeServerCombo.SelectedIndex = sel;
        }
        finally
        {
            _syncingUi = prev;
        }
    }

    public void PopulatePreviewSample()
    {
        _cachedServers = new List<FreeVpnServer>
        {
            new("socks5://de.example:1080", "socks5", "DE", "Almanya", 84, "198.51.100.10"),
            new("socks5://nl.example:1080", "socks5", "NL", "Hollanda", 96, "198.51.100.11"),
            new("http://us.example:8080", "http", "US", "ABD", 142, "198.51.100.12")
        };
        _syncingUi = true;
        _vpnToggle.Checked = true;
        _modeCombo.SelectedIndex = 0;
        PopulateFreeServerCombo();
        _freeServerCombo.SelectedIndex = 1;
        _heroCard.BorderColor = _p.Green;
        _heroStatusLbl.ForeColor = _p.Green;
        _heroStatusLbl.Text = "BAĞLI • DE — Almanya (84 ms) • SOCKS5";
        _bwLbl.Text = "Hız: ↓ 412.5 KB/s   ↑ 38.2 KB/s   •   14.8 MB";
        _tunnelProbeLbl.Text = "WARP: Açık (:40000)   •   Tor: Kapalı";
        _tunnelProbeLbl.ForeColor = _p.Green;
        _ipResultLbl.Text = "Çıkış IP: 198.51.100.10 (Almanya) • Ücretsiz VPN (DE)";
        _ipResultLbl.ForeColor = _p.Green;
        UpdateRegionPillsUi();
        _syncingUi = false;
    }

    public void SimulateVpnToggleForTest(bool enabled)
    {
        _vpnToggle.Checked = enabled;
        _ctx.Settings.VpnEnabled = enabled;
        _ctx.VpnRouter.ApplySettings(_ctx.Settings);
        UpdateHeroCardUi();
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
        if (keyData == Keys.Escape && !_comboDropDownOpen)
        {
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
        _bwTimer.Stop();
        Close();
    }

    private async Task ProbeLocalTunnelsAsync()
    {
        bool warp = await ProxyService.CheckLocalPortAsync("127.0.0.1", 40000);
        bool tor9050 = await ProxyService.CheckLocalPortAsync("127.0.0.1", 9050);
        bool tor9150 = !tor9050 && await ProxyService.CheckLocalPortAsync("127.0.0.1", 9150);
        if (IsDisposed) return;

        string warpTxt = warp ? "WARP: Açık (:40000)" : "WARP: Kapalı";
        string torTxt = tor9050 ? "Tor: Açık (:9050)" : tor9150 ? "Tor: Açık (:9150)" : "Tor: Kapalı";
        _tunnelProbeLbl.Text = $"{warpTxt}   •   {torTxt}";
        _tunnelProbeLbl.ForeColor = (warp || tor9050 || tor9150) ? _p.Green : _p.TextMuted;
    }

    private void PopulateProfilesCombo()
    {
        bool prev = _syncingUi;
        _syncingUi = true;
        try
        {
            _profileCombo.Items.Clear();
            _profileCombo.Items.Add("— Özel VPN Profili Seç —");
            int sel = 0;
            for (int i = 0; i < _ctx.Settings.VpnProfiles.Count; i++)
            {
                var vp = _ctx.Settings.VpnProfiles[i];
                _profileCombo.Items.Add($"{vp.Name} ({vp.ProxyUrl})");
                if (vp.Id == _ctx.Settings.ActiveVpnProfileId)
                    sel = i + 1;
            }
            _profileCombo.SelectedIndex = sel;
        }
        finally
        {
            _syncingUi = prev;
        }
    }

    private void AddVpnProfileInline()
    {
        _suppressOutsideDismiss = true;
        try
        {
            var name = PromptDialog.Show(this, "VPN Profili Ekle", "Profil adı (ör: Almanya WireGuard/SOCKS5):", "", _p);
            if (string.IsNullOrWhiteSpace(name)) return;
            var addr = PromptDialog.Show(this, "VPN / Proxy Adresi", "Proxy adresi (ör: socks5://127.0.0.1:1080):", _proxyBox.Text.Trim(), _p);
            if (string.IsNullOrWhiteSpace(addr)) return;

            var prof = new VpnProfile { Name = name.Trim(), ProxyUrl = addr.Trim() };
            _ctx.Settings.VpnProfiles.Add(prof);
            _ctx.Settings.ActiveVpnProfileId = prof.Id;
            _ctx.Settings.ProxyMode = ProxyMode.Custom;
            _ctx.Settings.CustomProxy = prof.ProxyUrl;
            _ctx.Settings.VpnEnabled = true;
            PopulateProfilesCombo();
            SyncControlsFromSettings();
            ApplyLiveAndNotify();
        }
        finally
        {
            _suppressOutsideDismiss = false;
        }
    }

    private void DeleteActiveVpnProfile()
    {
        int idx = _profileCombo.SelectedIndex;
        if (idx <= 0 || idx - 1 >= _ctx.Settings.VpnProfiles.Count) return;
        _ctx.Settings.VpnProfiles.RemoveAt(idx - 1);
        _ctx.Settings.ActiveVpnProfileId = string.Empty;
        _ctx.Storage.SaveSettings(_ctx.Settings);
        PopulateProfilesCombo();
        ApplyLiveAndNotify();
    }

    private int AddSectionTitle(Panel host, string text, int y, int padX, int width, Func<int, int> S)
    {
        host.Controls.Add(new Label
        {
            Text = text,
            Location = new Point(padX, y),
            Size = new Size(width, S(18)),
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            ForeColor = _p.Accent,
            UseMnemonic = false
        });
        return y + S(20);
    }

    private int AddDivider(Panel host, int y, int padX, int width, Func<int, int> S)
    {
        host.Controls.Add(new Panel { Location = new Point(padX, y + S(1)), Size = new Size(width, 1), BackColor = _p.Border });
        return y + S(7);
    }

    private (ModernToggleSwitch Toggle, int NextY) AddToggleRow(
        Panel host, string label, bool checkedVal, int y, int padX, int width, Func<int, int> S, Action<bool> onChanged)
    {
        int togW = S(42);
        int togH = S(21);
        var lbl = new Label
        {
            Text = label,
            Location = new Point(padX, y),
            Size = new Size(width - togW - S(8), S(23)),
            Font = new Font("Segoe UI", 8.25f),
            ForeColor = _p.TextPrimary,
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };
        var tog = new ModernToggleSwitch
        {
            Checked = checkedVal,
            Location = new Point(padX + width - togW, y + S(1)),
            Size = new Size(togW, togH),
            OnColorStart = _p.Accent,
            OnColorEnd = _p.AccentPurple,
            OffTrackColor = _p.Border
        };
        tog.CheckedChanged += (_, _) => onChanged(tog.Checked);
        host.Controls.AddRange(new Control[] { lbl, tog });
        return (tog, y + S(25));
    }

    private ComboBox MakeCombo(Point loc, int width, string[] items, int selectedIndex)
    {
        var cb = new ComboBox
        {
            Location = loc,
            Width = width,
            DropDownStyle = ComboBoxStyle.DropDownList,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = (int)Math.Round(23 * _sc),
            BackColor = _p.BaseBg,
            ForeColor = _p.TextPrimary,
            Font = new Font("Segoe UI", 8.25f),
            FlatStyle = FlatStyle.Flat
        };
        cb.DropDown += (_, _) => _comboDropDownOpen = true;
        cb.DropDownClosed += (_, _) =>
        {
            _comboDropDownOpen = false;
            _lastComboCloseUtc = DateTime.UtcNow;
        };
        cb.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using var br = new SolidBrush(sel ? _p.HoverBg : _p.BaseBg);
            e.Graphics.FillRectangle(br, e.Bounds);
            TextRenderer.DrawText(e.Graphics, cb.Items[e.Index]?.ToString() ?? "", cb.Font,
                new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 16, e.Bounds.Height),
                _p.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };
        if (items.Length > 0)
        {
            cb.Items.AddRange(items);
            cb.SelectedIndex = Math.Clamp(selectedIndex, 0, items.Length - 1);
        }
        return cb;
    }

    private IconButton MakeSmallBtn(string text, Point loc, int width, int height, EventHandler onClick)
    {
        var b = new IconButton
        {
            IconType = VectorIcon.None,
            LabelText = text,
            Location = loc,
            Size = new Size(width, height),
            CornerRadius = 7,
            Font = new Font("Segoe UI", 8f, FontStyle.Bold),
            NormalBg = _p.ElevatedBg,
            HoverBg = _p.HoverBg,
            IconColor = _p.TextPrimary,
            BorderColor = _p.Border
        };
        b.Click += onClick;
        return b;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _outsideClickTimer.Dispose();
            _bwTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}

using System.Runtime.InteropServices;
using EDBrowser.Models;
using EDBrowser.Services;

namespace EDBrowser.UI;

/// <summary>
/// Clean 1-Click Private DNS (DoH — one.one.one.one / AdGuard / Quad9 / Google)
/// & Privacy Shield popup, with an optional collapsible Advanced drawer for
/// Cloudflare WARP, Tor, and Custom SOCKS5/HTTPS Proxy.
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

    private static readonly (DohProvider Provider, string Label, string Host)[] DnsProviders =
    {
        (DohProvider.Cloudflare, "1.1.1.1 Cloudflare", "one.one.one.one"),
        (DohProvider.AdGuard, "AdGuard DNS", "dns.adguard-dns.com"),
        (DohProvider.Quad9, "Quad9 Güvenli", "dns.quad9.net"),
        (DohProvider.Google, "8.8.8.8 Google", "dns.google")
    };

    private static readonly ProxyMode[] AdvancedModes =
    {
        ProxyMode.CloudflareWarp,
        ProxyMode.Tor,
        ProxyMode.Custom
    };

    private readonly Form? _ownerForm;
    private readonly BrowserContext _ctx;
    private readonly ThemePalette _p;
    private readonly Action _onSettingsChanged;
    private readonly Action _restartCallback;
    private readonly Action<string> _openTabAction;
    private readonly Point _anchorBottomLeftScreen;
    private readonly System.Windows.Forms.Timer _outsideClickTimer;
    private readonly Panel _host;
    private readonly Panel _advancedPanel;
    private readonly IconButton _advancedToggleBtn;
    private readonly int _popupW;
    private readonly int _compactHeight;
    private readonly int _expandedHeight;
    private readonly float _sc;
    private bool _advancedExpanded;
    private bool _closing;
    private bool _comboDropDownOpen;
    private DateTime _lastComboCloseUtc = DateTime.MinValue;
    private bool _syncingUi;
    private bool _networkRestartNeeded;
    private DohProvider _lastSelectedProvider = DohProvider.Cloudflare;

    private readonly ModernCardPanel _heroCard;
    private readonly Label _heroStatusLbl;
    private readonly Label _heroSubLbl;
    private readonly ModernToggleSwitch _dnsToggle;
    private readonly Dictionary<DohProvider, IconButton> _dnsBtns = new();
    private readonly IconButton _applyRestartBtn;
    private readonly IconButton _testIpBtn;
    private readonly Label _ipResultLbl;

    // Advanced drawer controls
    private readonly ModernToggleSwitch _proxyToggle;
    private readonly ComboBox _modeCombo;
    private readonly TextBox _proxyBox;
    private readonly Label _tunnelProbeLbl;

    public bool IsComboDropDownGuardActive => _comboDropDownOpen;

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
        Action restartCallback,
        Action<string> openTabAction,
        bool enableOutsideDismiss = true)
    {
        _ownerForm = ownerForm;
        _ctx = ctx;
        _p = palette;
        _anchorBottomLeftScreen = anchorBottomLeftScreen;
        _onSettingsChanged = onSettingsChanged;
        _restartCallback = restartCallback;
        _openTabAction = openTabAction;

        var s = _ctx.Settings;
        if (s.DohProvider != DohProvider.Off)
            _lastSelectedProvider = s.DohProvider;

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

        int y = S(12);

        // ── 1. Private DNS (DoH 1.1.1.1) Hero Card ───────────────────────────────
        int heroH = S(82);
        _heroCard = new ModernCardPanel
        {
            Location = new Point(padX, y),
            Size = new Size(innerW, heroH),
            FillColor = _p.ElevatedBg,
            BorderColor = s.DohProvider != DohProvider.Off ? _p.Green : _p.Border
        };

        int togW = S(54);
        int togH = S(28);
        var heroTitle = new Label
        {
            Text = "Özel DNS (DoH)",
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

        _heroSubLbl = new Label
        {
            Text = "Doğrudan hızlı bağlantı • Proxy/SSL hatası yok",
            Location = new Point(S(14), S(56)),
            Size = new Size(innerW - S(28), S(18)),
            Font = new Font("Segoe UI", 7.75f),
            ForeColor = _p.TextMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            UseMnemonic = false
        };

        _dnsToggle = new ModernToggleSwitch
        {
            Checked = s.DohProvider != DohProvider.Off,
            Location = new Point(innerW - togW - S(14), S(18)),
            Size = new Size(togW, togH),
            OnColorStart = _p.Green,
            OnColorEnd = _p.Accent,
            OffTrackColor = _p.Border
        };
        _dnsToggle.CheckedChanged += (_, _) =>
        {
            if (_syncingUi) return;
            _ctx.Settings.DohProvider = _dnsToggle.Checked ? _lastSelectedProvider : DohProvider.Off;
            _ctx.Settings.UseCloudflareDoH = _ctx.Settings.DohProvider != DohProvider.Off;
            _networkRestartNeeded = true;
            SaveAndRefresh();
        };

        _heroCard.Controls.AddRange(new Control[] { heroTitle, _heroStatusLbl, _heroSubLbl, _dnsToggle });
        _host.Controls.Add(_heroCard);
        y += heroH + S(12);

        // ── 2. 4 Fast Private DNS Provider Pills ──────────────────────────────────
        var dnsTitle = new Label
        {
            Text = "Şifreli DNS Sağlayıcısı (DNS-over-HTTPS)",
            Location = new Point(padX, y),
            Size = new Size(innerW, S(18)),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            ForeColor = _p.TextSecondary,
            UseMnemonic = false
        };
        _host.Controls.Add(dnsTitle);
        y += S(22);

        int gridGap = S(8);
        int pillW = (innerW - gridGap) / 2;
        int pillH = S(34);
        for (int i = 0; i < DnsProviders.Length; i++)
        {
            var dp = DnsProviders[i];
            int col = i % 2;
            int row = i / 2;
            var btn = new IconButton
            {
                IconType = VectorIcon.Shield,
                LabelText = dp.Label,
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
            var prov = dp.Provider;
            btn.Click += (_, _) =>
            {
                _lastSelectedProvider = prov;
                _ctx.Settings.DohProvider = prov;
                _ctx.Settings.UseCloudflareDoH = prov != DohProvider.Off;
                _networkRestartNeeded = true;
                SaveAndRefresh();
            };
            _dnsBtns[prov] = btn;
            _host.Controls.Add(btn);
        }
        y += pillH * 2 + gridGap + S(12);

        // ── 3. Apply & IP Check Row ───────────────────────────────────────────────
        int btnGap = S(8);
        int applyW = S(188);
        _applyRestartBtn = MakeSmallBtn("↻ Uygula & Yeniden Başlat", new Point(padX, y), applyW, S(30), (_, _) =>
        {
            _ctx.Storage.SaveSettings(_ctx.Settings);
            SafeClose();
            _restartCallback();
        });
        _testIpBtn = MakeSmallBtn("Bağlantı & IP Testi", new Point(padX + applyW + btnGap, y), innerW - applyW - btnGap, S(30), async (_, _) => await RunIpTraceTestAsync());
        _host.Controls.AddRange(new Control[] { _applyRestartBtn, _testIpBtn });
        y += S(34);

        _ipResultLbl = new Label
        {
            Text = "Bağlantı: Doğrudan • DNS: one.one.one.one",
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

        // ── 4. Collapsible Advanced Proxy & Privacy Shield Drawer ─────────────────
        _advancedToggleBtn = MakeSmallBtn("⚙ Gelişmiş Proxy (WARP / Tor) & Gizlilik ▾", new Point(padX, y), innerW, S(30), (_, _) => ToggleAdvancedDrawer());
        _host.Controls.Add(_advancedToggleBtn);
        y += S(38);

        _compactHeight = y + S(4);

        _advancedPanel = new Panel
        {
            Location = new Point(0, y),
            Size = new Size(_popupW, S(10)),
            BackColor = _p.SurfaceBg,
            Visible = false
        };
        int ay = S(4);
        ay = AddDivider(_advancedPanel, ay, padX, innerW, S);

        // Optional Proxy / WARP / Tor Toggle
        (_proxyToggle, ay) = AddToggleRow(_advancedPanel, "Özel Proxy / WARP / Tor Tüneli (İsteğe bağlı)", s.VpnEnabled, ay, padX, innerW, S, v =>
        {
            _ctx.Settings.VpnEnabled = v;
            if (v && Array.IndexOf(AdvancedModes, _ctx.Settings.ProxyMode) < 0)
                _ctx.Settings.ProxyMode = ProxyMode.CloudflareWarp;
            if (v) _ctx.EnsureVpnRouterStarted();
            _networkRestartNeeded = true;
            SaveAndRefresh();
        });
        ay += S(2);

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
        int curModeIdx = Math.Max(0, Array.IndexOf(AdvancedModes, s.ProxyMode));
        _modeCombo = MakeCombo(new Point(padX + modeLblW, ay + S(1)), innerW - modeLblW, new[]
        {
            "Cloudflare WARP (127.0.0.1:40000)",
            "Tor Ağı (127.0.0.1:9050)",
            "Özel Proxy (SOCKS5 / HTTPS)"
        }, curModeIdx);
        _modeCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingUi || _modeCombo.SelectedIndex < 0) return;
            _ctx.Settings.ProxyMode = AdvancedModes[_modeCombo.SelectedIndex];
            _networkRestartNeeded = true;
            SaveAndRefresh();
            _ = ProbeLocalTunnelAsync();
        };
        _advancedPanel.Controls.Add(_modeCombo);
        ay += S(30);

        _proxyBox = new TextBox
        {
            Location = new Point(padX, ay),
            Size = new Size(innerW, S(26)),
            BackColor = _p.ElevatedBg,
            ForeColor = _p.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 8.5f),
            PlaceholderText = "socks5://127.0.0.1:1080 veya http://host:port",
            Text = s.CustomProxy
        };
        _proxyBox.Leave += (_, _) =>
        {
            if (_syncingUi) return;
            _ctx.Settings.CustomProxy = _proxyBox.Text.Trim();
            _networkRestartNeeded = true;
            SaveAndRefresh();
        };
        _advancedPanel.Controls.Add(_proxyBox);
        ay += S(32);

        _tunnelProbeLbl = new Label
        {
            Text = "WARP / Tor: İsteğe bağlı yerel istemci gerekir",
            Location = new Point(padX, ay),
            Size = new Size(innerW, S(18)),
            Font = new Font("Segoe UI", 7.75f),
            ForeColor = _p.TextMuted,
            UseMnemonic = false
        };
        _advancedPanel.Controls.Add(_tunnelProbeLbl);
        ay += S(22);

        ay = AddDivider(_advancedPanel, ay, padX, innerW, S);

        // Privacy Shield Toggles
        (_, ay) = AddToggleRow(_advancedPanel, "Reklam & İzleyici Engelleyici", s.AdBlockEnabled, ay, padX, innerW, S, v =>
        {
            _ctx.Settings.AdBlockEnabled = v;
            SaveAndRefresh();
        });
        (_, ay) = AddToggleRow(_advancedPanel, "Otomatik Çerez Uyarılarını Gizle", s.AutoHideCookieBanners, ay, padX, innerW, S, v =>
        {
            _ctx.Settings.AutoHideCookieBanners = v;
            SaveAndRefresh();
        });
        (_, ay) = AddToggleRow(_advancedPanel, "HTTPS-Only (Güvenli Bağlantı)", s.HttpsOnlyMode, ay, padX, innerW, S, v =>
        {
            _ctx.Settings.HttpsOnlyMode = v;
            SaveAndRefresh();
        });
        (_, ay) = AddToggleRow(_advancedPanel, "WebRTC IP Sızıntı Koruması", s.WebRtcLeakProtection, ay, padX, innerW, S, v =>
        {
            _ctx.Settings.WebRtcLeakProtection = v;
            _networkRestartNeeded = true;
            SaveAndRefresh();
        });
        (_, ay) = AddToggleRow(_advancedPanel, "Parmak İzi (Fingerprint) Koruması", s.FingerprintProtection, ay, padX, innerW, S, v =>
        {
            _ctx.Settings.FingerprintProtection = v;
            SaveAndRefresh();
        });

        _advancedPanel.Height = ay + S(8);
        _host.Controls.Add(_advancedPanel);
        _expandedHeight = _compactHeight + _advancedPanel.Height;

        Size = new Size(_popupW, _compactHeight);
        PositionOnScreen();
        RefreshUiState();

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) SafeClose();
        };

        _outsideClickTimer = new System.Windows.Forms.Timer { Interval = 90 };
        _outsideClickTimer.Tick += (_, _) =>
        {
            if (_closing || IsDisposed || !Visible || IsComboDropDownGuardActive) return;
            if ((DateTime.UtcNow - _lastComboCloseUtc).TotalMilliseconds < 350) return;
            bool mouseDown = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0 || (GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0;
            if (mouseDown && !Bounds.Contains(Cursor.Position))
                SafeClose();
        };
        if (enableOutsideDismiss)
            _outsideClickTimer.Start();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int val = _ctx.Settings.Theme == BrowserTheme.Dark ? 1 : 0;
            _ = DwmSetWindowAttribute(Handle, 20, ref val, sizeof(int));
        }
        catch { }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(_p.Border, 1f);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    public void PopulatePreviewSample() => RefreshUiState();

    public void SimulateVpnToggleForTest(bool enable)
    {
        _ctx.Settings.VpnEnabled = enable;
        if (enable && Array.IndexOf(AdvancedModes, _ctx.Settings.ProxyMode) < 0)
            _ctx.Settings.ProxyMode = ProxyMode.CloudflareWarp;
        SaveAndRefresh();
    }

    public void SafeClose()
    {
        if (_closing) return;
        _closing = true;
        try { _outsideClickTimer.Stop(); } catch { }
        try { Close(); } catch { }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { _outsideClickTimer.Dispose(); } catch { }
        }
        base.Dispose(disposing);
    }

    private void PositionOnScreen()
    {
        var wa = Screen.FromPoint(_anchorBottomLeftScreen).WorkingArea;
        int x = Math.Clamp(_anchorBottomLeftScreen.X, wa.Left + 6, Math.Max(wa.Left + 6, wa.Right - Width - 6));
        int y = Math.Clamp(_anchorBottomLeftScreen.Y, wa.Top + 6, Math.Max(wa.Top + 6, wa.Bottom - Height - 6));
        Location = new Point(x, y);
    }

    private void ToggleAdvancedDrawer()
    {
        _advancedExpanded = !_advancedExpanded;
        _advancedPanel.Visible = _advancedExpanded;
        _advancedToggleBtn.LabelText = _advancedExpanded
            ? "⚙ Gelişmiş Proxy (WARP / Tor) & Gizlilik ▴"
            : "⚙ Gelişmiş Proxy (WARP / Tor) & Gizlilik ▾";
        Size = new Size(_popupW, _advancedExpanded ? _expandedHeight : _compactHeight);
        PositionOnScreen();
        if (_advancedExpanded)
            _ = ProbeLocalTunnelAsync();
    }

    private void SaveAndRefresh()
    {
        _ctx.Storage.SaveSettings(_ctx.Settings);
        if (_ctx.Settings.VpnEnabled)
            _ctx.VpnRouter.ApplySettings(_ctx.Settings);
        RefreshUiState();
        _onSettingsChanged();
    }

    private void RefreshUiState()
    {
        _syncingUi = true;
        try
        {
            var s = _ctx.Settings;
            bool dnsOn = s.DohProvider != DohProvider.Off;
            _dnsToggle.Checked = dnsOn;
            _proxyToggle.Checked = s.VpnEnabled;

            var host = s.DohProvider switch
            {
                DohProvider.Cloudflare => "one.one.one.one (1.1.1.1)",
                DohProvider.AdGuard => "dns.adguard-dns.com",
                DohProvider.Quad9 => "dns.quad9.net",
                DohProvider.Google => "dns.google (8.8.8.8)",
                _ => "Sistem DNS"
            };

            _heroCard.BorderColor = dnsOn ? _p.Green : _p.Border;
            _heroStatusLbl.ForeColor = dnsOn ? _p.Green : _p.TextMuted;
            _heroStatusLbl.Text = dnsOn
                ? $"Aktif • {host}"
                : "Kapalı • Sistem DNS kullanılıyor";
            _heroSubLbl.Text = s.VpnEnabled
                ? $"Gelişmiş Tünel Açık ({s.ProxyMode}) • Yeniden başlatma gerekir"
                : "Doğrudan hızlı bağlantı • Proxy/SSL hatası yok";

            foreach (var (prov, btn) in _dnsBtns)
            {
                bool active = s.DohProvider == prov;
                btn.NormalBg = active ? Color.FromArgb(42, _p.Accent) : _p.ElevatedBg;
                btn.BorderColor = active ? _p.Accent : _p.Border;
                btn.IconColor = active ? _p.Accent : _p.TextMuted;
                btn.Invalidate();
            }

            _applyRestartBtn.NormalBg = _networkRestartNeeded ? Color.FromArgb(46, _p.Green) : _p.ElevatedBg;
            _applyRestartBtn.BorderColor = _networkRestartNeeded ? _p.Green : _p.Border;
            _applyRestartBtn.IconColor = _networkRestartNeeded ? _p.Green : _p.TextPrimary;
            _applyRestartBtn.Invalidate();

            _ipResultLbl.Text = _networkRestartNeeded
                ? "Değişiklik yapıldı — uygulamak için 'Uygula & Yeniden Başlat' tıkla"
                : $"Aktif Mod: {(s.VpnEnabled ? s.ProxyMode.ToString() : "Doğrudan")} • DNS: {host}";
            _ipResultLbl.ForeColor = _networkRestartNeeded ? _p.Accent : _p.TextMuted;

            _proxyBox.Enabled = s.ProxyMode == ProxyMode.Custom;
            _heroCard.Invalidate();
        }
        finally
        {
            _syncingUi = false;
        }
    }

    private async Task RunIpTraceTestAsync()
    {
        _ipResultLbl.Text = "Bağlantı ve IP kontrol ediliyor…";
        _ipResultLbl.ForeColor = _p.Accent;
        int port = _ctx.Settings.VpnEnabled ? _ctx.VpnRouter.ListenPort : 0;
        var info = await ProxyService.FetchTraceAsync(_ctx.Settings, port);
        if (IsDisposed) return;
        _ipResultLbl.Text = info.Success
            ? $"IP: {info.Ip} ({info.Location}) • {info.TunnelLabel}"
            : $"Bağlantı kontrolü başarısız ({info.Location})";
        _ipResultLbl.ForeColor = info.Success ? _p.Green : Color.FromArgb(248, 113, 113);
    }

    private async Task ProbeLocalTunnelAsync()
    {
        var mode = _ctx.Settings.ProxyMode;
        if (mode == ProxyMode.CloudflareWarp)
        {
            bool ok = await ProxyService.CheckLocalPortAsync("127.0.0.1", 40000);
            if (!IsDisposed)
            {
                _tunnelProbeLbl.Text = ok
                    ? "✓ Cloudflare WARP (127.0.0.1:40000) çalışıyor"
                    : "Cloudflare WARP portu (40000) bulunamadı (WARP istemcisini açın)";
                _tunnelProbeLbl.ForeColor = ok ? _p.Green : _p.TextMuted;
            }
        }
        else if (mode == ProxyMode.Tor)
        {
            bool ok = await ProxyService.CheckLocalPortAsync("127.0.0.1", 9050) || await ProxyService.CheckLocalPortAsync("127.0.0.1", 9150);
            if (!IsDisposed)
            {
                _tunnelProbeLbl.Text = ok
                    ? "✓ Tor SOCKS5 (9050/9150) çalışıyor"
                    : "Tor servisi (9050/9150) bulunamadı";
                _tunnelProbeLbl.ForeColor = ok ? _p.Green : _p.TextMuted;
            }
        }
        else
        {
            _tunnelProbeLbl.Text = "Özel SOCKS5 veya HTTPS proxy adresini yukarıya yazın";
            _tunnelProbeLbl.ForeColor = _p.TextMuted;
        }
    }

    private IconButton MakeSmallBtn(string text, Point loc, int width, int height, EventHandler onClick)
    {
        var b = new IconButton
        {
            IconType = VectorIcon.None,
            LabelText = text,
            Location = loc,
            Size = new Size(width, height),
            CornerRadius = 8,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            NormalBg = _p.ElevatedBg,
            HoverBg = _p.HoverBg,
            IconColor = _p.TextPrimary,
            BorderColor = _p.Border
        };
        b.Click += onClick;
        return b;
    }

    private ComboBox MakeCombo(Point loc, int width, string[] items, int selectedIdx)
    {
        var cb = new ComboBox
        {
            Location = loc,
            Size = new Size(width, 26),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = _p.ElevatedBg,
            ForeColor = _p.TextPrimary,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.5f)
        };
        cb.Items.AddRange(items);
        if (selectedIdx >= 0 && selectedIdx < items.Length)
            cb.SelectedIndex = selectedIdx;
        cb.DropDown += (_, _) => _comboDropDownOpen = true;
        cb.DropDownClosed += (_, _) =>
        {
            _comboDropDownOpen = false;
            _lastComboCloseUtc = DateTime.UtcNow;
        };
        return cb;
    }

    private (ModernToggleSwitch toggle, int nextY) AddToggleRow(
        Panel parent, string label, bool initial, int y, int padX, int innerW, Func<int, int> S, Action<bool> onChanged)
    {
        int rowH = S(28);
        int togW = S(40);
        int togH = S(20);
        parent.Controls.Add(new Label
        {
            Text = label,
            Location = new Point(padX, y + S(4)),
            Size = new Size(innerW - togW - S(8), S(20)),
            Font = new Font("Segoe UI", 8.25f),
            ForeColor = _p.TextPrimary,
            AutoEllipsis = true,
            UseMnemonic = false
        });
        var tog = new ModernToggleSwitch
        {
            Checked = initial,
            Location = new Point(padX + innerW - togW, y + S(4)),
            Size = new Size(togW, togH),
            OnColorStart = _p.Green,
            OnColorEnd = _p.Accent,
            OffTrackColor = _p.Border
        };
        tog.CheckedChanged += (_, _) =>
        {
            if (!_syncingUi) onChanged(tog.Checked);
        };
        parent.Controls.Add(tog);
        return (tog, y + rowH);
    }

    private int AddDivider(Panel parent, int y, int padX, int innerW, Func<int, int> S)
    {
        parent.Controls.Add(new Panel
        {
            Location = new Point(padX, y),
            Size = new Size(innerW, 1),
            BackColor = _p.Border
        });
        return y + S(8);
    }
}

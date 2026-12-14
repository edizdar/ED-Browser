using System.Net.Http;
using System.Text.Json;
using EDBrowser.Models;
using EDBrowser.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace EDBrowser.UI;

public sealed class BrowserTab : IDisposable
{
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string Title { get; private set; } = "Yeni Sekme";
    public string Url { get; private set; } = string.Empty;
    public string? DisplayUrlOverride { get; set; }
    public bool IsLoading { get; private set; }
    public bool IsSleeping { get; private set; }
    public bool IsDeepUnloaded { get; private set; }
    public DateTime LastActiveUtc { get; set; } = DateTime.UtcNow;
    public int BlockedOnTab { get; private set; }
    public double ZoomFactor { get; set; } = 1.0;
    public bool IsPinned { get; set; }
    public string GroupName { get; set; } = string.Empty;
    public Color GroupColor { get; set; } = Color.Empty;
    public bool IsReaderMode { get; private set; }
    public bool IsTranslated { get; private set; }
    public string TranslatedLangCode { get; private set; } = string.Empty;
    public string FaviconUri { get; private set; } = string.Empty;
    public bool IsMuted => WebView?.CoreWebView2?.IsMuted ?? false;
    public bool IsPlayingAudio => WebView?.CoreWebView2?.IsDocumentPlayingAudio ?? false;
    public bool CanGoBack => WebView?.CoreWebView2?.CanGoBack ?? false;
    public bool CanGoForward => WebView?.CoreWebView2?.CanGoForward ?? false;

    public WebView2? WebView { get; private set; }
    public bool IsInitialized { get; private set; }
    public bool HasNavigated => !string.IsNullOrEmpty(Url);

    private readonly BrowserContext _ctx;
    private readonly Control _hostContainer;
    private readonly bool _incognito;
    private readonly string? _incognitoDir;
    private string? _pendingUrl;
    private string _topHost = string.Empty;
    private readonly HashSet<string> _httpsFailedHosts = new(StringComparer.OrdinalIgnoreCase);
    private string? _lastUpgradedFromHttpUrl;
    public double PlaybackSpeed { get; private set; } = 1.0;
    public int VolumeBoostPercent { get; private set; } = 100;
    public MobileDeviceProfile? ActiveMobileProfile { get; private set; }
    public bool IsMobileEmulationActive => ActiveMobileProfile is not null;
    private readonly List<string> _detectedMediaStreams = new();
    private readonly Dictionary<string, (string Referer, bool IsHls)> _streamMeta = new(StringComparer.OrdinalIgnoreCase);
    private string _directReturnUrl = string.Empty;

    private bool _disposed;
    private bool _autoInstallAttempted;
    private Panel? _statusOverlayPanel;
    private DateTime _lastLegitLinkUtc = DateTime.MinValue;
    private string _lastLegitLinkHref = string.Empty;

    public int DetectedMediaCount { get { lock (_detectedMediaStreams) return _detectedMediaStreams.Count; } }
    public string? LatestDetectedMediaUrl { get { lock (_detectedMediaStreams) return _detectedMediaStreams.Count > 0 ? _detectedMediaStreams[0] : null; } }

    public event Action<BrowserTab>? StateChanged;
    public event Action<BrowserTab, bool>? FullscreenRequested;
    public event Action<BrowserTab, string>? MediaStreamDetected;
    public event Action<BrowserTab, string>? OpenNewTabRequested;
    public event Action<BrowserTab, string>? UrlNavigated;
    public event Action<BrowserTab, DownloadRecord>? DownloadStarted;
    public event Action<BrowserTab, DownloadRecord>? DownloadUpdated;
    public event Action<BrowserTab, DownloadRecord>? DownloadCompleted;
    public event Action<BrowserTab, string>? PasswordOfferRequested;
    public event Action<string>? StoreInstallRequested;
    public event Action<string>? OpenInNewWindowRequested;
    public event Action<string>? OpenInIncognitoRequested;
    public event Action<string, string>? BookmarkUrlRequested;
    public event Action? SavePageRequested;
    public event Action? PrintRequested;
    public event Action? PrintToPdfRequested;
    public event Action? ScreenshotRequested;
    public event Action? ReaderModeRequested;
    public event Action? QrCodeRequested;
    public event Action? ExportMarkdownRequested;
    public event Action? ToggleMobileModeRequested;
    public event Action? CastToTvRequested;
    public event Action<string>? TranslatePageRequested;
    public event Action? RestoreOriginalLanguageRequested;
    public event Action<string, string>? TranslateSelectionRequested;
    public event Action<Keys>? AcceleratorForwarded;
    public event Action? FindRequested;
    public event Action? BookmarkRequested;
    public event Action<BrowserTab, double>? ZoomChanged;
    public event Action<int, int>? InspectRequested;
    public event Action? ViewSourceRequested;
    public event Action<string>? DevToolsElementPicked;

    public BrowserTab(
        BrowserContext ctx,
        Control hostContainer,
        bool incognito,
        string? incognitoDir)
    {
        _ctx = ctx;
        _hostContainer = hostContainer;
        _incognito = incognito;
        _incognitoDir = incognitoDir;
    }

    public async Task NavigateAsync(string url)
    {
        if (_disposed || string.IsNullOrWhiteSpace(url))
            return;

        Url = url;
        IsDeepUnloaded = false;
        IsSleeping = false;
        LastActiveUtc = DateTime.UtcNow;

        if (WebView is null)
        {
            _pendingUrl = url;
            await EnsureWebViewAsync();
        }
        else if (IsInitialized && WebView.CoreWebView2 is not null)
        {
            if (WebView.CoreWebView2.IsSuspended)
                WebView.Visible = true;
            WebView.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
            WebView.CoreWebView2.Navigate(url);
        }
        else
        {
            _pendingUrl = url;
        }

        StateChanged?.Invoke(this);
    }

    private WebView2 CreateAttachedWebViewControl()
    {
        var wv = new WebView2
        {
            Dock = DockStyle.Fill,
            Visible = true,
            DefaultBackgroundColor = _ctx.Settings.Theme == BrowserTheme.Light
                ? Color.White
                : Color.FromArgb(12, 12, 20)
        };
        WebView = wv;
        ((System.ComponentModel.ISupportInitialize)wv).BeginInit();
        _hostContainer.Controls.Add(wv);
        ((System.ComponentModel.ISupportInitialize)wv).EndInit();
        wv.BringToFront();
        wv.CreateControl();
        _ = wv.Handle;
        return wv;
    }

    private void DetachAndDisposeWebView(WebView2? wv)
    {
        if (wv is null) return;
        try { _hostContainer.Controls.Remove(wv); } catch { }
        try { wv.Dispose(); } catch { }
        if (WebView == wv) WebView = null;
    }

    public async Task EnsureWebViewAsync()
    {
        if (_disposed || WebView is not null)
            return;

        var wv = CreateAttachedWebViewControl();

        try
        {
            async Task InitOnControlAsync(WebView2 targetWv, CoreWebView2Environment env)
            {
                if (_disposed || targetWv.IsDisposed) return;
                if (!targetWv.IsHandleCreated)
                {
                    targetWv.CreateControl();
                    _ = targetWv.Handle;
                }
                if (_incognito)
                {
                    var ctrlOpts = env.CreateCoreWebView2ControllerOptions();
                    ctrlOpts.IsInPrivateModeEnabled = true;
                    await targetWv.EnsureCoreWebView2Async(env, ctrlOpts);
                }
                else
                {
                    await targetWv.EnsureCoreWebView2Async(env);
                }
            }

            try
            {
                // Tier 1: Standard shared environment (deterministic port 18745)
                var env = await _ctx.GetSharedEnvironmentAsync(_incognito ? _incognitoDir : null);
                await InitOnControlAsync(wv, env);
            }
            catch (Exception tier1Ex) when (!_disposed)
            {
                // Tier 2: Recreate a brand-new WebView2 control + isolated per-PID session folder
                // (Recovers cleanly from 0x8007139F UserDataFolder lock / multi-instance / stale msedgewebview2)
                try
                {
                    DetachAndDisposeWebView(wv);
                    wv = CreateAttachedWebViewControl();
                    var fallbackEnv = await _ctx.CreateFallbackSessionEnvironmentAsync(minimalOptions: false);
                    await InitOnControlAsync(wv, fallbackEnv);
                }
                catch when (!_disposed)
                {
                    // Tier 3: Recreate WebView2 control with ZERO custom flags (guaranteed maximum compatibility)
                    DetachAndDisposeWebView(wv);
                    wv = CreateAttachedWebViewControl();
                    var minEnv = await _ctx.CreateFallbackSessionEnvironmentAsync(minimalOptions: true);
                    await InitOnControlAsync(wv, minEnv);
                    _ = tier1Ex;
                }
            }
            if (_disposed || wv.CoreWebView2 is null) return;

            var core = wv.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsBuiltInErrorPageEnabled = true;
            core.Settings.IsPasswordAutosaveEnabled = false;
            core.Settings.IsGeneralAutofillEnabled = false;

            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnWebResourceRequested;
            core.WebResourceResponseReceived += OnWebResourceResponseReceived;
            core.NavigationStarting += OnNavigationStarting;
            core.NavigationCompleted += OnNavigationCompleted;
            core.DocumentTitleChanged += OnDocumentTitleChanged;
            core.SourceChanged += OnSourceChanged;
            core.NewWindowRequested += OnNewWindowRequested;
            core.DownloadStarting += OnDownloadStarting;
            core.ContextMenuRequested += OnContextMenuRequested;
            core.WebMessageReceived += OnWebMessageReceived;
            core.BasicAuthenticationRequested += OnBasicAuthRequested;
            core.IsDocumentPlayingAudioChanged += (_, _) => StateChanged?.Invoke(this);
            core.IsMutedChanged += (_, _) => StateChanged?.Invoke(this);
            core.ContainsFullScreenElementChanged += (_, _) => FullscreenRequested?.Invoke(this, core.ContainsFullScreenElement);
            core.FaviconChanged += (_, _) =>
            {
                FaviconUri = core.FaviconUri ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(Url))
                    _ = _ctx.Favicons.FetchAndCacheAsync(Url, FaviconUri);
            };
            wv.ZoomFactorChanged += (_, _) =>
            {
                ZoomFactor = wv.ZoomFactor;
                ZoomChanged?.Invoke(this, ZoomFactor);
            };
            wv.KeyDown += OnWebViewKeyDown;

            // Inject lightweight form submit listener for password save prompt
            if (!_incognito)
            {
                await core.AddScriptToExecuteOnDocumentCreatedAsync(@"
                    document.addEventListener('submit', function(e) {
                        try {
                            var form = e.target;
                            if (!form || !form.querySelector) return;
                            var p = form.querySelector('input[type=""password""]');
                            if (!p || !p.value) return;
                            var u = form.querySelector('input[type=""email""],input[type=""text""],input[name*=""user""],input[name*=""email""],input[id*=""user""],input[id*=""email""]');
                            if (u && u.value && window.chrome && window.chrome.webview) {
                                window.chrome.webview.postMessage(JSON.stringify({
                                    type: 'ed-pw-submit',
                                    url: location.href,
                                    username: u.value,
                                    password: p.value
                                }));
                            }
                        } catch(_) {}
                    }, true);
                ");

                await core.AddScriptToExecuteOnDocumentCreatedAsync("""
                    (function() {
                        try {
                            var h = location.hostname.toLowerCase();
                            var isStoreHost = (h === 'chromewebstore.google.com' || h === 'chrome.google.com' || h === 'microsoftedge.microsoft.com');
                            if (!isStoreHost) return;

                            var installSet = {
                                "chrome'a ekle": true,
                                "add to chrome": true,
                                "edge'e ekle": true,
                                "add to edge": true,
                                "al": true,
                                "get": true,
                                "yükle": true,
                                "install": true
                            };

                            document.addEventListener('click', function(e) {
                                try {
                                    if (!location.pathname.includes('/detail/')) return;
                                    var t = e.target;
                                    if (!t || !t.closest) return;
                                    var btn = t.closest('button, [role="button"]');
                                    if (!btn) return;
                                    var raw = (btn.innerText || btn.textContent || '').replace(/\s+/g, ' ').replace(/\u2019/g, "'").trim();
                                    if (!raw || raw.length > 24) return;
                                    var lowEn = raw.toLowerCase();
                                    var lowTr = raw.toLocaleLowerCase('tr-TR');
                                    if (lowTr.includes('kaldır') || lowEn.includes('remove') || lowEn.includes('uninstall')) return;
                                    if ((installSet[lowEn] || installSet[lowTr]) && window.chrome && window.chrome.webview) {
                                        e.preventDefault();
                                        e.stopImmediatePropagation();
                                        window.chrome.webview.postMessage(JSON.stringify({
                                            type: 'ed-store-install',
                                            url: location.href
                                        }));
                                    }
                                } catch(_) {}
                            }, true);
                        } catch(_) {}
                    })();
                """);
            }

            if (_ctx.Settings.AdBlockEnabled)
            {
                await core.AddScriptToExecuteOnDocumentCreatedAsync(@"
                    (function(){
                        try {
                            function isTransparentClickHijack(el) {
                                if (!el || el === document.body || el === document.documentElement) return false;
                                var tag = (el.tagName || '').toUpperCase();
                                if (tag !== 'DIV' && tag !== 'A' && tag !== 'SPAN' && tag !== 'SECTION') return false;
                                var st = getComputedStyle(el);
                                if (st.position !== 'fixed' && st.position !== 'absolute') return false;
                                var z = parseInt(st.zIndex, 10) || 0;
                                if (z < 99) return false;
                                var r = el.getBoundingClientRect();
                                var big = (r.width >= window.innerWidth * 0.35 && r.height >= window.innerHeight * 0.25);
                                if (!big) return false;
                                var txt = (el.innerText || '').trim();
                                var hasMedia = !!el.querySelector('video, iframe, input, button, img');
                                var op = parseFloat(st.opacity);
                                var bg = st.backgroundColor || '';
                                var transparentBg = (bg === 'transparent' || bg === 'rgba(0, 0, 0, 0)' || op < 0.05);
                                return transparentBg && txt.length === 0 && !hasMedia;
                            }

                            function purgeOverlays() {
                                try {
                                    var nodes = document.querySelectorAll('body > div, body > a, div[style*=""z-index""], a[style*=""z-index""]');
                                    for (var i = 0; i < nodes.length; i++) {
                                        if (isTransparentClickHijack(nodes[i])) {
                                            nodes[i].remove();
                                        }
                                    }
                                } catch(_) {}
                            }

                            document.addEventListener('DOMContentLoaded', purgeOverlays, true);
                            setTimeout(purgeOverlays, 800);
                            setTimeout(purgeOverlays, 2500);

                            function isCloseAndPlayEl(el) {
                                if (!el) return false;
                                var txt = (el.innerText || el.textContent || '').trim();
                                return /^(close\s+and\s+play|close\s+ad|skip\s+ad|reklamı\s+kapat|reklami\s+kapat|kapat\s+ve\s+oynat)$/i.test(txt);
                            }

                            function dismissVideoAdOverlay(btn) {
                                try {
                                    var cur = btn;
                                    for (var d = 0; d < 6 && cur && cur !== document.body; d++) {
                                        var st = getComputedStyle(cur);
                                        var hasPlayer = !!cur.querySelector('video, iframe');
                                        if ((st.position === 'absolute' || st.position === 'fixed') && !hasPlayer) {
                                            cur.style.setProperty('display', 'none', 'important');
                                            cur.style.setProperty('pointer-events', 'none', 'important');
                                            break;
                                        }
                                        cur = cur.parentElement;
                                    }
                                    if (btn && !btn.querySelector('video, iframe')) {
                                        btn.style.setProperty('display', 'none', 'important');
                                    }
                                    var vids = document.querySelectorAll('video');
                                    for (var i = 0; i < vids.length; i++) {
                                        if (vids[i].paused) {
                                            try { vids[i].play().catch(function(){}); } catch(_) {}
                                        }
                                    }
                                } catch(_) {}
                            }

                            // Track real visible link clicks & neutralize transparent click-hijack overlays
                            document.addEventListener('click', function(e) {
                                try {
                                    var t = e.target;
                                    var capBtn = t && t.closest ? t.closest('button, a, div, span') : null;
                                    if (isCloseAndPlayEl(t) || isCloseAndPlayEl(capBtn)) {
                                        setTimeout(function() { dismissVideoAdOverlay(isCloseAndPlayEl(t) ? t : capBtn); }, 50);
                                        return;
                                    }
                                    if (isTransparentClickHijack(t)) {
                                        t.remove();
                                        return;
                                    }
                                    var a = t && t.closest ? t.closest('a[href]') : null;
                                    if (a && a.href && !a.href.startsWith('javascript:') && !isTransparentClickHijack(a)) {
                                        var r = a.getBoundingClientRect();
                                        if (r.width > 4 && r.height > 4 && window.chrome && window.chrome.webview) {
                                            window.chrome.webview.postMessage(JSON.stringify({ type: 'ed-legit-link', href: a.href }));
                                        }
                                    }
                                } catch(_) {}
                            }, true);

                            // Block detached synthetic cross-origin <a target='_blank'>.click() popunders
                            var origAnchorClick = HTMLAnchorElement.prototype.click;
                            HTMLAnchorElement.prototype.click = function() {
                                try {
                                    if (this && this.target === '_blank' && !document.body.contains(this) && this.href) {
                                        var u = new URL(this.href, location.href);
                                        if (u.hostname !== location.hostname) return;
                                    }
                                } catch(_) {}
                                return origAnchorClick.apply(this, arguments);
                            };

                            // Return a harmless stub when scripts call window.open for cross-origin ad popunders
                            // so players checking `if (window.open(...))` still dismiss their overlay and play video
                            var origOpen = window.open;
                            window.open = function(url, name, specs) {
                                try {
                                    if (typeof url === 'string' && url.length > 0 && !url.startsWith('#')) {
                                        var u = new URL(url, location.href);
                                        if (u.hostname !== location.hostname &&
                                            !/(google|microsoft|github|apple|facebook|youtube|twitter|x|whatsapp|telegram|discord|paypal)\.com$/i.test(u.hostname)) {
                                            return { closed: false, close: function(){}, focus: function(){}, blur: function(){}, location: { href: url } };
                                        }
                                    }
                                } catch(_) {}
                                return origOpen.apply(this, arguments);
                            };
                        } catch(_) {}
                    })();
                ");
            }

            if (_ctx.Settings.FingerprintProtection)
            {
                await core.AddScriptToExecuteOnDocumentCreatedAsync(@"
                    (function(){
                        try {
                            Object.defineProperty(Navigator.prototype, 'globalPrivacyControl', { get: () => true, configurable: true });
                            Object.defineProperty(Navigator.prototype, 'doNotTrack', { get: () => '1', configurable: true });
                            if (navigator.getBattery) {
                                Navigator.prototype.getBattery = () => Promise.reject(new DOMException('Disabled for privacy', 'NotAllowedError'));
                            }
                            Object.defineProperty(Navigator.prototype, 'hardwareConcurrency', { get: () => 4, configurable: true });
                            Object.defineProperty(Navigator.prototype, 'deviceMemory', { get: () => 8, configurable: true });
                        } catch(_) {}
                    })();
                ");
            }

            IsInitialized = true;
            wv.ZoomFactor = ZoomFactor;

            if (!_incognito)
                _ = _ctx.Extensions.SyncWithProfileAsync(core.Profile);

            if (!string.IsNullOrEmpty(_pendingUrl))
            {
                var target = _pendingUrl;
                _pendingUrl = null;
                core.Navigate(target);
            }
        }
        catch (WebView2RuntimeNotFoundException) when (!_disposed && !_autoInstallAttempted)
        {
            _autoInstallAttempted = true;
            Title = "Motor Kuruluyor...";
            StateChanged?.Invoke(this);
            DetachAndDisposeWebView(wv);

            var panel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(16, 18, 28), Padding = new Padding(44) };
            var titleLbl = new Label
            {
                Location = new Point(44, 44),
                Size = new Size(760, 34),
                ForeColor = Color.FromArgb(56, 189, 248),
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                Text = "WebView2 Tarayıcı Motoru Otomatik Kuruluyor…",
                UseMnemonic = false
            };
            var descLbl = new Label
            {
                Location = new Point(44, 86),
                Size = new Size(760, 48),
                ForeColor = Color.FromArgb(203, 213, 225),
                Font = new Font("Segoe UI", 9.75f),
                Text = "Bu bilgisayarda Microsoft Edge WebView2 Runtime eksik. ED Browser resmi Microsoft kurucusunu (~1.8 MB) arka planda indirip tek seferlik kuruyor; tamamlandığında sayfa otomatik açılacaktır.",
                UseMnemonic = false
            };
            var bar = new ProgressBar
            {
                Location = new Point(44, 146),
                Size = new Size(460, 12),
                Style = ProgressBarStyle.Marquee,
                MarqueeAnimationSpeed = 28
            };
            var statusLbl = new Label
            {
                Location = new Point(44, 170),
                Size = new Size(760, 26),
                ForeColor = Color.FromArgb(148, 163, 184),
                Font = new Font("Segoe UI", 9f),
                Text = "Hazırlanıyor…",
                UseMnemonic = false
            };
            panel.Controls.AddRange(new Control[] { titleLbl, descLbl, bar, statusLbl });
            RemoveStatusOverlay();
            _statusOverlayPanel = panel;
            _hostContainer.Controls.Add(panel);
            panel.BringToFront();

            var (ok, msg) = await BrowserContext.EnsureWebView2RuntimeInstalledAsync(progress =>
            {
                if (_disposed || statusLbl.IsDisposed) return;
                try { statusLbl.BeginInvoke(() => { if (!statusLbl.IsDisposed) statusLbl.Text = progress; }); } catch { }
            });

            if (_disposed) return;

            if (ok)
            {
                RemoveStatusOverlay();
                _ctx.ResetSharedEnvironment();
                await EnsureWebViewAsync();
                return;
            }

            Title = "Hata";
            bar.Visible = false;
            titleLbl.ForeColor = Color.FromArgb(248, 113, 113);
            titleLbl.Text = "WebView2 Otomatik Kurulumu Tamamlanamadı";
            statusLbl.ForeColor = Color.FromArgb(248, 113, 113);
            statusLbl.Text = msg;

            var retryBtn = new Button
            {
                Text = "Tekrar Dene (Otomatik Kur)",
                Location = new Point(44, 212),
                Size = new Size(230, 38),
                BackColor = Color.FromArgb(56, 189, 248),
                ForeColor = Color.FromArgb(12, 14, 22),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            retryBtn.FlatAppearance.BorderSize = 0;
            retryBtn.Click += async (_, _) =>
            {
                _autoInstallAttempted = false;
                RemoveStatusOverlay();
                await EnsureWebViewAsync();
            };

            var manualBtn = new Button
            {
                Text = "Tarayıcıda İndir (Manuel)",
                Location = new Point(286, 212),
                Size = new Size(210, 38),
                BackColor = Color.FromArgb(30, 34, 52),
                ForeColor = Color.FromArgb(226, 232, 240),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.25f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            manualBtn.FlatAppearance.BorderColor = Color.FromArgb(56, 62, 92);
            manualBtn.Click += (_, _) =>
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(BrowserContext.WebView2BootstrapperUrl) { UseShellExecute = true }); } catch { }
            };

            panel.Controls.Add(retryBtn);
            panel.Controls.Add(manualBtn);
            StateChanged?.Invoke(this);
        }
        catch (Exception ex)
        {
            Title = "Hata";
            try
            {
                var logPath = Path.Combine(_ctx.Storage.DataDirectory, "edbrowser.log");
                File.AppendAllText(logPath,
                    $"[{DateTime.Now:O}] WebView2 init error (3-tier exhausted): {ex}\n");
            }
            catch { }

            try
            {
                DetachAndDisposeWebView(wv);
                RemoveStatusOverlay();
                var errPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(16, 18, 28), Padding = new Padding(40) };
                var errLbl = new Label
                {
                    Dock = DockStyle.Top,
                    Height = 120,
                    ForeColor = Color.FromArgb(248, 113, 113),
                    Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                    Text = $"WebView2 motoru başlatılamadı ({ex.GetType().Name}: 0x{ex.HResult:X8}).\n\n" +
                           "Bu bilgisayarda Microsoft Edge WebView2 Runtime eksik veya bozuk olabilir.\n" +
                           "Aşağıdaki düğmeden WebView2 Runtime'ı otomatik kurabilir veya onarabilirsiniz.",
                    UseMnemonic = false
                };
                var dlBtn = new Button
                {
                    Text = "WebView2 Runtime'ı Otomatik Kur / Onar",
                    Location = new Point(40, 170),
                    Size = new Size(320, 38),
                    BackColor = Color.FromArgb(56, 189, 248),
                    ForeColor = Color.FromArgb(12, 14, 22),
                    FlatStyle = FlatStyle.Flat,
                    Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                    Cursor = Cursors.Hand
                };
                dlBtn.FlatAppearance.BorderSize = 0;
                dlBtn.Click += async (_, _) =>
                {
                    _autoInstallAttempted = false;
                    RemoveStatusOverlay();
                    await EnsureWebViewAsync();
                };
                errPanel.Controls.Add(dlBtn);
                errPanel.Controls.Add(errLbl);
                _statusOverlayPanel = errPanel;
                _hostContainer.Controls.Add(errPanel);
                errPanel.BringToFront();
            }
            catch { }
            StateChanged?.Invoke(this);
        }
    }

    private void RemoveStatusOverlay()
    {
        if (_statusOverlayPanel is null) return;
        try
        {
            _hostContainer.Controls.Remove(_statusOverlayPanel);
            _statusOverlayPanel.Dispose();
        }
        catch { }
        _statusOverlayPanel = null;
    }

    private void OnBasicAuthRequested(object? sender, CoreWebView2BasicAuthenticationRequestedEventArgs e)
    {
        var prof = ProxyService.GetActiveVpnProfile(_ctx.Settings);
        if (_ctx.Settings.ProxyMode == ProxyMode.Custom && prof is not null && !string.IsNullOrEmpty(prof.Username))
        {
            e.Response.UserName = prof.Username;
            e.Response.Password = prof.Password;
        }
    }

    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var core = WebView?.CoreWebView2;
        if (_disposed || core is null) return;
        var reqUrl = e.Request.Uri;

        if (_ctx.Settings.SendGpcAndDnt)
        {
            try
            {
                e.Request.Headers.SetHeader("DNT", "1");
                e.Request.Headers.SetHeader("Sec-GPC", "1");
            }
            catch { }
        }

        if (_ctx.Settings.AdBlockEnabled && _ctx.AdBlocker.ShouldBlock(reqUrl, _topHost, _ctx.Settings.AdBlockWhitelistHosts))
        {
            _ctx.AdBlocker.RecordBlocked();
            BlockedOnTab++;
            e.Response = core.Environment.CreateWebResourceResponse(
                Stream.Null, 204, "Blocked", "");
            return;
        }

        if (!_ctx.Settings.LoadImages && e.ResourceContext == CoreWebView2WebResourceContext.Image)
        {
            e.Response = core.Environment.CreateWebResourceResponse(
                Stream.Null, 204, "Image Blocked", "");
            return;
        }

        // Capture direct media stream URLs (.m3u8, .m3u, .mpd, .mp4, .webm) for Direct Video Player & TV Cast
        if (IsCastableMediaUrl(reqUrl, e.ResourceContext) || StreamSnifferHelper.ClassifyStreamUrl(reqUrl) is not null)
        {
            string reqRef = string.Empty;
            try { reqRef = e.Request.Headers.GetHeader("Referer") ?? string.Empty; } catch { }
            bool isHlsByUrl = reqUrl.Contains(".m3u8", StringComparison.OrdinalIgnoreCase) || reqUrl.Contains(".m3u", StringComparison.OrdinalIgnoreCase);
            RecordDetectedMediaStream(reqUrl, reqRef, isHlsByUrl);
        }
    }

    private void OnWebResourceResponseReceived(object? sender, CoreWebView2WebResourceResponseReceivedEventArgs e)
    {
        try
        {
            var reqUrl = e.Request.Uri;
            if (string.IsNullOrWhiteSpace(reqUrl) || !reqUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                return;
            if (_ctx.AdBlocker.ShouldBlock(reqUrl, _topHost, _ctx.Settings.AdBlockWhitelistHosts))
                return;

            string ct = string.Empty;
            try { ct = e.Response.Headers.GetHeader("Content-Type") ?? string.Empty; } catch { }
            if (string.IsNullOrWhiteSpace(ct)) return;

            var lowCt = ct.ToLowerInvariant();
            bool isHls = lowCt.Contains("mpegurl");
            bool isMediaResponse =
                isHls ||
                lowCt.Contains("dash+xml") ||
                lowCt.StartsWith("video/mp4") ||
                lowCt.StartsWith("video/webm") ||
                lowCt.StartsWith("video/x-matroska") ||
                lowCt.StartsWith("video/ogg");

            if (isMediaResponse)
            {
                string reqRef = string.Empty;
                try { reqRef = e.Request.Headers.GetHeader("Referer") ?? string.Empty; } catch { }
                RecordDetectedMediaStream(reqUrl, reqRef, isHls);
            }
        }
        catch { }
    }

    public (string Referer, bool IsHls) GetStreamMetadata(string url)
    {
        lock (_detectedMediaStreams)
        {
            if (_streamMeta.TryGetValue(url, out var meta))
                return meta;
        }
        return (Url ?? string.Empty, url.Contains(".m3u8", StringComparison.OrdinalIgnoreCase));
    }

    private void RecordDetectedMediaStream(string url, string? referer = null, bool isHls = false)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return;
        if (url.StartsWith("http://127.0.0.1:", StringComparison.OrdinalIgnoreCase))
            return;
        bool added = false;
        lock (_detectedMediaStreams)
        {
            if (_streamMeta.TryGetValue(url, out var existing))
            {
                var bestRef = !string.IsNullOrWhiteSpace(referer) ? referer : existing.Referer;
                _streamMeta[url] = (bestRef, existing.IsHls || isHls);
            }
            else
            {
                _streamMeta[url] = (referer ?? string.Empty, isHls);
            }

            if (!_detectedMediaStreams.Contains(url, StringComparer.OrdinalIgnoreCase))
            {
                _detectedMediaStreams.Insert(0, url);
                if (_detectedMediaStreams.Count > 16)
                    _detectedMediaStreams.RemoveAt(_detectedMediaStreams.Count - 1);
                added = true;
            }
        }
        if (added)
            MediaStreamDetected?.Invoke(this, url);
    }

    private static bool IsCastableMediaUrl(string url, CoreWebView2WebResourceContext ctx)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            return false;
        var lower = url.ToLowerInvariant();
        if (lower.Contains(".m3u8") || lower.Contains(".mp4") || lower.Contains(".webm") || lower.Contains(".mkv") || lower.Contains(".mov"))
            return !lower.Contains(".ts?") && !lower.EndsWith(".ts");
        return ctx == CoreWebView2WebResourceContext.Media;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        lock (_detectedMediaStreams)
        {
            _detectedMediaStreams.Clear();
            _streamMeta.Clear();
        }
        if (e.Uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || e.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            DisplayUrlOverride = null;
        if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var rawUri))
        {
            if (_ctx.Settings.HttpsOnlyMode &&
                rawUri.Scheme == Uri.UriSchemeHttp &&
                !_httpsFailedHosts.Contains(rawUri.Host) &&
                !_ctx.Settings.HttpsOnlyBypassHosts.Contains(rawUri.Host, StringComparer.OrdinalIgnoreCase) &&
                ProxyService.TryUpgradeToHttps(e.Uri, out var httpsUri))
            {
                _lastUpgradedFromHttpUrl = e.Uri;
                e.Cancel = true;
                WebView?.CoreWebView2?.Navigate(httpsUri);
                return;
            }

            if (_ctx.Settings.StripTrackingParams)
            {
                var cleaned = ProxyService.CleanTrackingParameters(e.Uri);
                if (!string.Equals(cleaned, e.Uri, StringComparison.Ordinal))
                {
                    e.Cancel = true;
                    WebView?.CoreWebView2?.Navigate(cleaned);
                    return;
                }
            }

            if (_ctx.Settings.AdBlockEnabled && !string.IsNullOrEmpty(_topHost) &&
                _ctx.AdBlocker.ShouldBlock(e.Uri, _topHost, _ctx.Settings.AdBlockWhitelistHosts))
            {
                e.Cancel = true;
                BlockedOnTab++;
                _ctx.AdBlocker.RecordBlocked();
                StateChanged?.Invoke(this);
                return;
            }

            _topHost = rawUri.Host;
        }

        IsLoading = true;
        IsSleeping = false;
        IsReaderMode = false;
        if (e.IsUserInitiated || e.NavigationId != 0)
        {
            IsTranslated = false;
            TranslatedLangCode = string.Empty;
        }
        BlockedOnTab = 0;
        Url = e.Uri;
        StateChanged?.Invoke(this);
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        IsLoading = false;
        if (!e.IsSuccess && !string.IsNullOrEmpty(_lastUpgradedFromHttpUrl) &&
            Uri.TryCreate(Url, UriKind.Absolute, out var curUri) &&
            curUri.Scheme == Uri.UriSchemeHttps &&
            e.WebErrorStatus is CoreWebView2WebErrorStatus.CertificateCommonNameIsIncorrect
                or CoreWebView2WebErrorStatus.CertificateExpired
                or CoreWebView2WebErrorStatus.CertificateRevoked
                or CoreWebView2WebErrorStatus.CertificateIsInvalid
                or CoreWebView2WebErrorStatus.CannotConnect
                or CoreWebView2WebErrorStatus.ConnectionAborted
                or CoreWebView2WebErrorStatus.ConnectionReset)
        {
            _httpsFailedHosts.Add(curUri.Host);
            var fallbackHttp = _lastUpgradedFromHttpUrl;
            _lastUpgradedFromHttpUrl = null;
            WebView?.CoreWebView2?.Navigate(fallbackHttp);
            return;
        }
        _lastUpgradedFromHttpUrl = null;

        if (WebView?.CoreWebView2 is not null)
        {
            Url = WebView.CoreWebView2.Source;
            if (!string.IsNullOrWhiteSpace(WebView.CoreWebView2.DocumentTitle))
                Title = WebView.CoreWebView2.DocumentTitle;
        }

        if (!_incognito && e.IsSuccess && !string.IsNullOrWhiteSpace(Url))
            _ctx.AddHistory(Title, Url);

        if (e.IsSuccess && WebView?.CoreWebView2 is not null)
        {
            _ = _ctx.Favicons.FetchAndCacheAsync(Url, FaviconUri);
            _ = ScanPageForVideoStreamsDelayedAsync();
            if (_ctx.Settings.AdBlockEnabled && _ctx.Settings.CosmeticAdBlockEnabled &&
                !_ctx.Settings.AdBlockWhitelistHosts.Contains(_topHost, StringComparer.OrdinalIgnoreCase))
            {
                var cssJson = JsonSerializer.Serialize(AdBlockerService.CosmeticHideCss);
                _ = WebView.CoreWebView2.ExecuteScriptAsync($@"
                    (function(){{
                        if (!document.getElementById('ed-cosmetic-adblock')) {{
                            var st = document.createElement('style');
                            st.id = 'ed-cosmetic-adblock';
                            st.textContent = {cssJson};
                            (document.head || document.documentElement).appendChild(st);
                        }}
                    }})();");
            }

            if (_ctx.Settings.AutoHideCookieBanners &&
                !_ctx.Settings.AdBlockWhitelistHosts.Contains(_topHost, StringComparer.OrdinalIgnoreCase))
            {
                _ = InjectCookieBannerBlockerAsync();
            }

            bool forceDark = _ctx.Settings.ForceDarkAllSites ||
                             (!string.IsNullOrEmpty(_topHost) &&
                              _ctx.Settings.ForceDarkHosts.Contains(_topHost, StringComparer.OrdinalIgnoreCase));
            if (forceDark)
            {
                _ = ApplyForceDarkModeAsync(true);
            }
        }

        StateChanged?.Invoke(this);
        UrlNavigated?.Invoke(this, Url);
    }

    private void OnDocumentTitleChanged(object? sender, object e)
    {
        if (WebView?.CoreWebView2 is not null && !string.IsNullOrWhiteSpace(WebView.CoreWebView2.DocumentTitle))
        {
            Title = WebView.CoreWebView2.DocumentTitle;
            StateChanged?.Invoke(this);
        }
    }

    private void OnSourceChanged(object? sender, CoreWebView2SourceChangedEventArgs e)
    {
        if (WebView?.CoreWebView2 is not null)
        {
            Url = WebView.CoreWebView2.Source;
            StateChanged?.Invoke(this);
        }
    }

    private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (string.IsNullOrWhiteSpace(e.Uri)) return;

        if (_ctx.Settings.AdBlockEnabled)
        {
            bool recentLegit = (DateTime.UtcNow - _lastLegitLinkUtc) < TimeSpan.FromSeconds(2);
            if (_ctx.AdBlocker.ShouldBlockPopup(
                    e.Uri,
                    _topHost,
                    e.IsUserInitiated,
                    recentLegit,
                    _lastLegitLinkHref,
                    _ctx.Settings.AdBlockWhitelistHosts))
            {
                BlockedOnTab++;
                _ctx.AdBlocker.RecordBlocked();
                StateChanged?.Invoke(this);
                return;
            }
        }

        OpenNewTabRequested?.Invoke(this, e.Uri);
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        var fileName = Path.GetFileName(e.ResultFilePath);
        if (string.IsNullOrWhiteSpace(fileName))
            fileName = "indirilen_dosya";

        var savePath = Path.Combine(_ctx.Storage.DownloadsDirectory, fileName);
        if (File.Exists(savePath))
        {
            var name = Path.GetFileNameWithoutExtension(fileName);
            var ext = Path.GetExtension(fileName);
            savePath = Path.Combine(_ctx.Storage.DownloadsDirectory, $"{name}_{DateTime.Now:HHmmss}{ext}");
        }

        e.ResultFilePath = savePath;
        var op = e.DownloadOperation;
        var rec = new DownloadRecord
        {
            FileName = Path.GetFileName(savePath),
            FullPath = savePath,
            Url = op.Uri,
            TotalBytes = (long)(op.TotalBytesToReceive ?? 0),
            ReceivedBytes = op.BytesReceived,
            State = "InProgress"
        };

        if (!_incognito)
        {
            _ctx.Downloads.Insert(0, rec);
            _ctx.Storage.SaveDownloads(_ctx.Downloads);
        }

        DownloadStarted?.Invoke(this, rec);

        op.BytesReceivedChanged += (_, _) =>
        {
            rec.ReceivedBytes = op.BytesReceived;
            rec.TotalBytes = (long)(op.TotalBytesToReceive ?? 0);
            DownloadUpdated?.Invoke(this, rec);
        };

        op.StateChanged += (_, _) =>
        {
            if (op.State == CoreWebView2DownloadState.Completed)
            {
                rec.State = "Completed";
                rec.ReceivedBytes = rec.TotalBytes > 0 ? rec.TotalBytes : op.BytesReceived;
                if (!_incognito) _ctx.Storage.SaveDownloads(_ctx.Downloads);
                DownloadCompleted?.Invoke(this, rec);
            }
            else if (op.State == CoreWebView2DownloadState.Interrupted)
            {
                rec.State = "Interrupted";
                if (!_incognito) _ctx.Storage.SaveDownloads(_ctx.Downloads);
                DownloadCompleted?.Invoke(this, rec);
            }
        };
    }

    private static readonly HashSet<string> EditableNativeItemNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "undo", "redo", "cut", "copy", "paste", "pasteAndMatchStyle", "delete", "selectAll", "emoji", "spelling", "writingTools"
    };

    private static readonly HashSet<string> BlockedNativeItemNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "moreTools", "other", "share", "webCapture", "createQrCode", "inspectElement", "viewSource",
        "saveAs", "print", "back", "forward", "reload", "translate", "readAloud", "collections",
        "sidebarSearch", "miniMenu", "magnifyImage", "visualSearch", "copyLinkToHighlight",
        "addToCollections", "sendToDevice"
    };

    /// <summary>
    /// Filters out empty Edge submenus (e.g. empty "Diğer araçlar") and duplicate Edge-only entries
    /// while preserving essential native clipboard/edit commands.
    /// </summary>
    public static bool ShouldKeepNativeContextMenuItem(
        string? name,
        CoreWebView2ContextMenuItemKind kind,
        int childCount,
        bool isEditable,
        bool hasSelection)
    {
        if (kind == CoreWebView2ContextMenuItemKind.Separator)
            return true;
        if (kind == CoreWebView2ContextMenuItemKind.Submenu && childCount == 0)
            return false;

        var n = (name ?? string.Empty).Trim();
        if (BlockedNativeItemNames.Contains(n))
            return false;

        if (isEditable)
            return EditableNativeItemNames.Contains(n) || string.Equals(n, "spellcheck", StringComparison.OrdinalIgnoreCase);

        if (hasSelection && string.Equals(n, "copy", StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }

    private static bool LooksLikeNavigableUrl(string raw)
    {
        var s = (raw ?? string.Empty).Trim();
        if (s.Length < 4 || s.Contains(' ') || s.Contains('\n')) return false;
        return s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
               s.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
               (s.Contains('.') && !s.StartsWith('.') && !s.EndsWith('.'));
    }

    private void OnContextMenuRequested(object? sender, CoreWebView2ContextMenuRequestedEventArgs e)
    {
        if (WebView?.CoreWebView2 is null) return;
        var env = WebView.CoreWebView2.Environment;
        var target = e.ContextMenuTarget;

        // 1. Prune Edge bloat & empty submenus ("Diğer araçlar"), preserving edit/copy essentials
        for (int i = e.MenuItems.Count - 1; i >= 0; i--)
        {
            var mi = e.MenuItems[i];
            int childCount = mi.Kind == CoreWebView2ContextMenuItemKind.Submenu ? mi.Children.Count : 0;
            if (!ShouldKeepNativeContextMenuItem(mi.Name, mi.Kind, childCount, target.IsEditable, target.HasSelection))
                e.MenuItems.RemoveAt(i);
        }

        // Remove consecutive or boundary separators after pruning
        for (int i = e.MenuItems.Count - 1; i >= 0; i--)
        {
            if (e.MenuItems[i].Kind != CoreWebView2ContextMenuItemKind.Separator) continue;
            bool atStart = i == 0;
            bool atEnd = i == e.MenuItems.Count - 1;
            bool nextIsSep = i + 1 < e.MenuItems.Count && e.MenuItems[i + 1].Kind == CoreWebView2ContextMenuItemKind.Separator;
            if (atStart || atEnd || nextIsSep)
                e.MenuItems.RemoveAt(i);
        }

        CoreWebView2ContextMenuItem MakeCmd(string label, Action onClick, bool enabled = true)
        {
            var item = env.CreateContextMenuItem(label, null, CoreWebView2ContextMenuItemKind.Command);
            item.IsEnabled = enabled;
            item.CustomItemSelected += (_, _) => onClick();
            return item;
        }

        void AddSep(ref int idx)
        {
            if (idx > 0 && idx <= e.MenuItems.Count && e.MenuItems[idx - 1].Kind != CoreWebView2ContextMenuItemKind.Separator)
                e.MenuItems.Insert(idx++, env.CreateContextMenuItem("", null, CoreWebView2ContextMenuItemKind.Separator));
        }

        int insertAt = 0;

        // 2. Link actions (top-level primary + submenu)
        if (target.HasLinkUri && !string.IsNullOrEmpty(target.LinkUri))
        {
            var link = target.LinkUri;
            e.MenuItems.Insert(insertAt++, MakeCmd("Bağlantıyı Yeni Sekmede Aç", () => OpenNewTabRequested?.Invoke(this, link)));
            var linkSub = env.CreateContextMenuItem("Bağlantı İşlemleri", null, CoreWebView2ContextMenuItemKind.Submenu);
            linkSub.Children.Add(MakeCmd("Bağlantıyı Yeni Pencerede Aç", () => OpenInNewWindowRequested?.Invoke(link)));
            linkSub.Children.Add(MakeCmd("Bağlantıyı Gizli Pencerede Aç", () => OpenInIncognitoRequested?.Invoke(link)));
            linkSub.Children.Add(MakeCmd("Bağlantı Adresini Kopyala", () => { try { Clipboard.SetText(link); } catch { } }));
            linkSub.Children.Add(MakeCmd("Bağlantıyı Farklı Kaydet…", () => _ = SaveResourceAsAsync(link, "Bağlantıyı / Belgeyi Farklı Kaydet", "dosya", ".html", "Tüm Dosyalar|*.*|Belgeler (*.pdf;*.docx;*.xlsx;*.txt)|*.pdf;*.docx;*.xlsx;*.txt|Videolar (*.mp4;*.webm;*.mkv)|*.mp4;*.webm;*.mkv|Görseller (*.png;*.jpg;*.webp)|*.png;*.jpg;*.webp")));
            linkSub.Children.Add(MakeCmd("Bağlantıyı Yer İmine Ekle", () => BookmarkUrlRequested?.Invoke(link, link)));
            e.MenuItems.Insert(insertAt++, linkSub);
            AddSep(ref insertAt);
        }

        // 3. Image actions (top-level Save + submenu)
        if (target.Kind == CoreWebView2ContextMenuTargetKind.Image && !string.IsNullOrEmpty(target.SourceUri))
        {
            var imgUrl = target.SourceUri;
            e.MenuItems.Insert(insertAt++, MakeCmd("Resmi Farklı Kaydet…", () => _ = SaveResourceAsAsync(imgUrl, "Resmi Farklı Kaydet", "resim", ".png", "Görseller|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp;*.svg|Tüm Dosyalar|*.*")));
            var imgSub = env.CreateContextMenuItem("Görsel İşlemleri", null, CoreWebView2ContextMenuItemKind.Submenu);
            imgSub.Children.Add(MakeCmd("Resmi Yeni Sekmede Aç", () => OpenNewTabRequested?.Invoke(this, imgUrl)));
            imgSub.Children.Add(MakeCmd("Resmi Panoya Kopyala", () => _ = CopyImageToClipboardAsync(imgUrl)));
            imgSub.Children.Add(MakeCmd("Resim Adresini Kopyala", () => { try { Clipboard.SetText(imgUrl); } catch { } }));
            e.MenuItems.Insert(insertAt++, imgSub);
            AddSep(ref insertAt);
        }

        // 4. Video / Media actions (top-level Save + submenu)
        if (target.Kind == CoreWebView2ContextMenuTargetKind.Video)
        {
            var mediaUrl = (!string.IsNullOrWhiteSpace(target.SourceUri) && target.SourceUri.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                ? target.SourceUri
                : (LatestDetectedMediaUrl ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(mediaUrl))
                e.MenuItems.Insert(insertAt++, MakeCmd("Videoyu Farklı Kaydet…", () => _ = SaveResourceAsAsync(mediaUrl, "Videoyu Farklı Kaydet", "video", ".mp4", "Videolar|*.mp4;*.webm;*.mkv;*.m3u8;*.mov|Tüm Dosyalar|*.*")));

            var videoSub = env.CreateContextMenuItem("Video İşlemleri", null, CoreWebView2ContextMenuItemKind.Submenu);
            if (!string.IsNullOrWhiteSpace(mediaUrl))
            {
                videoSub.Children.Add(MakeCmd("Videoyu Yeni Sekmede Aç", () => OpenNewTabRequested?.Invoke(this, mediaUrl)));
                videoSub.Children.Add(MakeCmd("Video Adresini Kopyala", () => { try { Clipboard.SetText(mediaUrl); } catch { } }));
            }
            videoSub.Children.Add(MakeCmd("Resim İçinde Resim (PiP)", () => _ = TogglePictureInPictureAsync()));
            e.MenuItems.Insert(insertAt++, videoSub);
            AddSep(ref insertAt);
        }

        // 4b. Audio actions
        if (target.Kind == CoreWebView2ContextMenuTargetKind.Audio && !string.IsNullOrEmpty(target.SourceUri))
        {
            var audioUrl = target.SourceUri;
            e.MenuItems.Insert(insertAt++, MakeCmd("Sesi Farklı Kaydet…", () => _ = SaveResourceAsAsync(audioUrl, "Sesi Farklı Kaydet", "ses", ".mp3", "Ses Dosyaları|*.mp3;*.wav;*.ogg;*.m4a;*.flac|Tüm Dosyalar|*.*")));
            e.MenuItems.Insert(insertAt++, MakeCmd("Ses Adresini Kopyala", () => { try { Clipboard.SetText(audioUrl); } catch { } }));
            AddSep(ref insertAt);
        }

        // 5. Text Selection actions
        if (target.HasSelection && !string.IsNullOrWhiteSpace(target.SelectionText))
        {
            var sel = target.SelectionText.Trim();
            var label = sel.Length > 24 ? sel[..24] + "…" : sel;
            e.MenuItems.Insert(insertAt++, MakeCmd("Seçili Metni Türkçe'ye Çevir", () => TranslateSelectionRequested?.Invoke(sel, "tr")));
            e.MenuItems.Insert(insertAt++, MakeCmd($"\"{label}\" için web'de ara", () =>
            {
                var q = _ctx.NormalizeUrlOrSearch(sel);
                OpenNewTabRequested?.Invoke(this, q);
            }));
            if (LooksLikeNavigableUrl(sel))
            {
                e.MenuItems.Insert(insertAt++, MakeCmd($"\"{label}\" adresine git", () => OpenNewTabRequested?.Invoke(this, _ctx.NormalizeUrlOrSearch(sel))));
            }
            AddSep(ref insertAt);
        }

        // 6. Editable field extra action ("Düz Metin Olarak Yapıştır")
        if (target.IsEditable)
        {
            e.MenuItems.Add(MakeCmd("Düz Metin Olarak Yapıştır", () =>
            {
                try
                {
                    if (Clipboard.ContainsText())
                        _ = PastePlainTextAsync(Clipboard.GetText());
                }
                catch { }
            }));
        }

        if (e.MenuItems.Count > 0 && e.MenuItems[^1].Kind != CoreWebView2ContextMenuItemKind.Separator)
            e.MenuItems.Add(env.CreateContextMenuItem("", null, CoreWebView2ContextMenuItemKind.Separator));

        // 7. Navigation (Geri / İleri / Yenile)
        e.MenuItems.Add(MakeCmd("Geri", GoBack, CanGoBack));
        e.MenuItems.Add(MakeCmd("İleri", GoForward, CanGoForward));
        e.MenuItems.Add(MakeCmd("Yenile (F5)", ReloadOrStop));

        e.MenuItems.Add(env.CreateContextMenuItem("", null, CoreWebView2ContextMenuItemKind.Separator));

        // 8. Categorized Submenus (Kaydet & Dışa Aktar / Çevir / Paylaş & Görünüm / Sayfa & Geliştirici)
        var saveSub = env.CreateContextMenuItem("Kaydet & Dışa Aktar", null, CoreWebView2ContextMenuItemKind.Submenu);
        if (IsDirectDownloadableResourceUrl(Url))
            saveSub.Children.Add(MakeCmd("Farklı Kaydet… (Dosya / Medya)", () => _ = SaveResourceAsAsync(Url, "Dosyayı Farklı Kaydet", "dosya", ".bin", "Tüm Dosyalar|*.*")));
        saveSub.Children.Add(MakeCmd("Sayfayı Farklı Kaydet… (Ctrl+S)", () => SavePageRequested?.Invoke()));
        saveSub.Children.Add(MakeCmd("PDF Olarak Kaydet", () => PrintToPdfRequested?.Invoke()));
        saveSub.Children.Add(MakeCmd("Makaleyi Markdown / Metin Kaydet", () => ExportMarkdownRequested?.Invoke()));
        saveSub.Children.Add(MakeCmd("Ekran Görüntüsü Al (Ctrl+Shift+S)", () => ScreenshotRequested?.Invoke()));
        saveSub.Children.Add(MakeCmd("Yazdır… (Ctrl+P)", () => PrintRequested?.Invoke()));
        e.MenuItems.Add(saveSub);

        var translateSub = env.CreateContextMenuItem("Çevir", null, CoreWebView2ContextMenuItemKind.Submenu);
        if (IsTranslated)
            translateSub.Children.Add(MakeCmd("Orijinal Dile Dön", () => RestoreOriginalLanguageRequested?.Invoke()));
        else
            translateSub.Children.Add(MakeCmd("Türkçe Diline Çevir", () => TranslatePageRequested?.Invoke("tr")));
        translateSub.Children.Add(env.CreateContextMenuItem("", null, CoreWebView2ContextMenuItemKind.Separator));
        foreach (var (code, langName) in TranslationService.SupportedLanguages)
        {
            var targetCode = code;
            translateSub.Children.Add(MakeCmd(langName, () => TranslatePageRequested?.Invoke(targetCode)));
        }
        e.MenuItems.Add(translateSub);

        var shareViewSub = env.CreateContextMenuItem("Paylaş & Görünüm", null, CoreWebView2ContextMenuItemKind.Submenu);
        shareViewSub.Children.Add(MakeCmd("TV'ye / Android'e Yayınla (Kalite Kayıpsız)", () => CastToTvRequested?.Invoke()));
        shareViewSub.Children.Add(MakeCmd("Telefona Gönder (QR Kod)", () => QrCodeRequested?.Invoke()));
        shareViewSub.Children.Add(MakeCmd(IsMobileEmulationActive ? "Masaüstü Görünümüne Dön (Ctrl+Shift+M)" : "Telefon Moduna Geç — Mobil Görünüm (Ctrl+Shift+M)", () => ToggleMobileModeRequested?.Invoke()));
        shareViewSub.Children.Add(MakeCmd(IsReaderMode ? "Okuyucu Modundan Çık" : "Okuyucu Modu (Ctrl+Alt+R)", () => ReaderModeRequested?.Invoke()));
        e.MenuItems.Add(shareViewSub);

        var pageDevSub = env.CreateContextMenuItem("Sayfa & Geliştirici", null, CoreWebView2ContextMenuItemKind.Submenu);
        pageDevSub.Children.Add(MakeCmd("Sayfada Ara (Ctrl+F)", () => FindRequested?.Invoke()));
        pageDevSub.Children.Add(MakeCmd("Bu Sayfayı Yer İmine Ekle (Ctrl+D)", () => BookmarkRequested?.Invoke()));
        pageDevSub.Children.Add(MakeCmd("Sayfa Bağlantısını Kopyala", () =>
        {
            if (!string.IsNullOrWhiteSpace(Url))
            {
                try { Clipboard.SetText(Url); } catch { }
            }
        }));
        pageDevSub.Children.Add(env.CreateContextMenuItem("", null, CoreWebView2ContextMenuItemKind.Separator));
        pageDevSub.Children.Add(MakeCmd("Sayfa Kaynağını Görüntüle (Ctrl+U)", () => ViewSourceRequested?.Invoke()));
        var loc = e.Location;
        pageDevSub.Children.Add(MakeCmd("İncele (F12)", () => InspectRequested?.Invoke(loc.X, loc.Y)));
        e.MenuItems.Add(pageDevSub);
    }

    private async Task PastePlainTextAsync(string text)
    {
        if (WebView?.CoreWebView2 is null || string.IsNullOrEmpty(text)) return;
        var json = JsonSerializer.Serialize(text);
        await WebView.CoreWebView2.ExecuteScriptAsync($@"
            (function(){{
                var txt = {json};
                var el = document.activeElement;
                if (!el) return;
                if (typeof el.selectionStart === 'number' && typeof el.value === 'string') {{
                    var s = el.selectionStart, end = el.selectionEnd;
                    el.value = el.value.slice(0, s) + txt + el.value.slice(end);
                    el.selectionStart = el.selectionEnd = s + txt.length;
                    el.dispatchEvent(new Event('input', {{bubbles:true}}));
                }} else {{
                    document.execCommand('insertText', false, txt);
                }}
            }})();");
    }

    private static bool IsDirectDownloadableResourceUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        var ext = Path.GetExtension(uri.AbsolutePath).ToLowerInvariant();
        return ext is ".pdf" or ".mp4" or ".webm" or ".mkv" or ".mov" or ".mp3" or ".wav" or ".ogg" or ".m4a"
            or ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" or ".svg" or ".bmp"
            or ".zip" or ".rar" or ".7z" or ".doc" or ".docx" or ".xls" or ".xlsx" or ".ppt" or ".pptx" or ".txt" or ".csv" or ".json" or ".xml";
    }

    public static string InferSaveFileName(string url, string? contentDispositionFileName, string? contentType, string defaultPrefix, string defaultExt)
    {
        string rawName = string.Empty;
        if (!string.IsNullOrWhiteSpace(contentDispositionFileName))
        {
            rawName = contentDispositionFileName.Trim().Trim('"', '\'');
            if (rawName.StartsWith("utf-8''", StringComparison.OrdinalIgnoreCase))
                rawName = rawName[7..];
            try { rawName = Uri.UnescapeDataString(rawName); } catch { }
        }

        if (string.IsNullOrWhiteSpace(rawName) && Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            string seg = string.Empty;
            try { seg = Uri.UnescapeDataString(Path.GetFileName(uri.AbsolutePath) ?? string.Empty); }
            catch { seg = Path.GetFileName(uri.AbsolutePath) ?? string.Empty; }
            if (!string.IsNullOrWhiteSpace(seg))
                rawName = seg;
        }

        rawName = Path.GetFileName(rawName);
        var invalidChars = Path.GetInvalidFileNameChars();
        rawName = string.Concat(rawName.Where(c => !invalidChars.Contains(c))).Trim().Trim('.');
        var ext = Path.GetExtension(rawName);
        if (string.IsNullOrWhiteSpace(ext) || ext.Length > 8)
        {
            var lowCt = (contentType ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant();
            ext = lowCt switch
            {
                "video/mp4" => ".mp4",
                "video/webm" => ".webm",
                "video/x-matroska" => ".mkv",
                "video/quicktime" => ".mov",
                "application/vnd.apple.mpegurl" or "application/x-mpegurl" => ".m3u8",
                "audio/mpeg" => ".mp3",
                "audio/mp4" => ".m4a",
                "audio/flac" => ".flac",
                "audio/ogg" => ".ogg",
                "audio/wav" => ".wav",
                "image/png" => ".png",
                "image/jpeg" => ".jpg",
                "image/webp" => ".webp",
                "image/gif" => ".gif",
                "image/svg+xml" => ".svg",
                "application/pdf" => ".pdf",
                "application/zip" => ".zip",
                "application/json" => ".json",
                "text/plain" => ".txt",
                "text/html" => ".html",
                _ => defaultExt
            };
            if (string.IsNullOrWhiteSpace(rawName))
                rawName = $"{defaultPrefix}_{DateTime.Now:yyyyMMdd_HHmmss}{ext}";
            else
                rawName += ext;
        }

        var stem = Path.GetFileNameWithoutExtension(rawName);
        var finalExt = Path.GetExtension(rawName);
        if (stem.Length > 150) stem = stem[..150];
        if (IsWindowsReservedName(stem)) stem = "_" + stem;
        return stem + finalExt;
    }

    private static bool IsWindowsReservedName(string name)
    {
        var up = name.Trim().ToUpperInvariant();
        return up is "CON" or "PRN" or "AUX" or "NUL"
            or "COM1" or "COM2" or "COM3" or "COM4" or "COM5" or "COM6" or "COM7" or "COM8" or "COM9"
            or "LPT1" or "LPT2" or "LPT3" or "LPT4" or "LPT5" or "LPT6" or "LPT7" or "LPT8" or "LPT9";
    }

    private async Task SaveResourceAsAsync(string url, string dialogTitle, string defaultPrefix, string defaultExt, string filter)
    {
        DownloadRecord? rec = null;
        try
        {
            if (_disposed) return;
            var ownerForm = _hostContainer.FindForm();
            if (ownerForm is null || ownerForm.IsDisposed) return;

            if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                int comma = url.IndexOf(',');
                if (comma <= 5) return;
                var meta = url[5..comma];
                var mime = meta.Split(';')[0].Trim();
                var dataBytes = meta.Contains("base64", StringComparison.OrdinalIgnoreCase)
                    ? Convert.FromBase64String(url[(comma + 1)..])
                    : System.Text.Encoding.UTF8.GetBytes(Uri.UnescapeDataString(url[(comma + 1)..]));
                var suggested = InferSaveFileName("", null, mime, defaultPrefix, defaultExt);
                using var sfdData = new SaveFileDialog
                {
                    Title = dialogTitle,
                    FileName = suggested,
                    InitialDirectory = _ctx.Storage.DownloadsDirectory,
                    Filter = filter
                };
                if (sfdData.ShowDialog(ownerForm) != DialogResult.OK) return;
                await File.WriteAllBytesAsync(sfdData.FileName, dataBytes);
                RecordCustomDownload(sfdData.FileName, url, dataBytes.Length, "Completed");
                return;
            }

            var (capturedRef, _) = GetStreamMetadata(url);
            var effectiveRef = !string.IsNullOrWhiteSpace(capturedRef) ? capturedRef : Url;
            var cookies = await GetCookieHeaderForUrlAsync(url);

            using var http = StreamSnifferHelper.CreateDohHttpClient(TimeSpan.FromMinutes(30));
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
            if (!string.IsNullOrWhiteSpace(effectiveRef) && Uri.TryCreate(effectiveRef, UriKind.Absolute, out var refUri))
                req.Headers.Referrer = refUri;
            if (!string.IsNullOrWhiteSpace(cookies))
                req.Headers.TryAddWithoutValidation("Cookie", cookies);

            using var resp = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();

            if (_disposed || ownerForm.IsDisposed) return;

            var cdFile = resp.Content.Headers.ContentDisposition?.FileNameStar ?? resp.Content.Headers.ContentDisposition?.FileName;
            var ct = resp.Content.Headers.ContentType?.MediaType;
            var totalBytes = resp.Content.Headers.ContentLength ?? 0;
            var fname = InferSaveFileName(url, cdFile, ct, defaultPrefix, defaultExt);

            using var sfd = new SaveFileDialog
            {
                Title = dialogTitle,
                FileName = fname,
                InitialDirectory = _ctx.Storage.DownloadsDirectory,
                Filter = filter
            };
            if (sfd.ShowDialog(ownerForm) != DialogResult.OK)
                return;

            rec = new DownloadRecord
            {
                FileName = Path.GetFileName(sfd.FileName),
                FullPath = sfd.FileName,
                Url = url,
                TotalBytes = totalBytes,
                ReceivedBytes = 0,
                State = "InProgress"
            };
            if (!_incognito)
            {
                _ctx.Downloads.Insert(0, rec);
                _ctx.Storage.SaveDownloads(_ctx.Downloads);
            }
            DownloadStarted?.Invoke(this, rec);

            await using var netStream = await resp.Content.ReadAsStreamAsync();
            await using var fs = new FileStream(sfd.FileName, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true);
            var buffer = new byte[65536];
            long written = 0;
            var lastUi = DateTime.UtcNow;
            int read;
            while ((read = await netStream.ReadAsync(buffer)) > 0)
            {
                await fs.WriteAsync(buffer.AsMemory(0, read));
                written += read;
                if ((DateTime.UtcNow - lastUi).TotalMilliseconds >= 250)
                {
                    rec.ReceivedBytes = written;
                    DownloadUpdated?.Invoke(this, rec);
                    lastUi = DateTime.UtcNow;
                }
            }

            rec.ReceivedBytes = written;
            rec.TotalBytes = totalBytes > 0 ? totalBytes : written;
            rec.State = "Completed";
            if (!_incognito) _ctx.Storage.SaveDownloads(_ctx.Downloads);
            DownloadCompleted?.Invoke(this, rec);
        }
        catch
        {
            if (rec is not null)
            {
                rec.State = "Interrupted";
                if (!_incognito) _ctx.Storage.SaveDownloads(_ctx.Downloads);
                DownloadCompleted?.Invoke(this, rec);
            }
        }
    }

    private void RecordCustomDownload(string fullPath, string url, long bytes, string state)
    {
        var rec = new DownloadRecord
        {
            FileName = Path.GetFileName(fullPath),
            FullPath = fullPath,
            Url = url,
            TotalBytes = bytes,
            ReceivedBytes = bytes,
            State = state
        };
        if (!_incognito)
        {
            _ctx.Downloads.Insert(0, rec);
            _ctx.Storage.SaveDownloads(_ctx.Downloads);
        }
        DownloadCompleted?.Invoke(this, rec);
    }

    private async Task CopyImageToClipboardAsync(string url)
    {
        try
        {
            using var http = StreamSnifferHelper.CreateDohHttpClient(TimeSpan.FromSeconds(15));
            var bytes = await http.GetByteArrayAsync(url);
            using var ms = new MemoryStream(bytes);
            using var img = Image.FromStream(ms);
            using var bmp = new Bitmap(img);
            Clipboard.SetImage(bmp);
        }
        catch
        {
            try { Clipboard.SetText(url); } catch { }
        }
    }

    private async Task DownloadDirectFileAsync(string url)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            var bytes = await http.GetByteArrayAsync(url);
            var uri = new Uri(url);
            var fname = Path.GetFileName(uri.LocalPath);
            if (string.IsNullOrWhiteSpace(fname) || !fname.Contains('.'))
                fname = $"image_{DateTime.Now:yyyyMMdd_HHmmss}.png";
            var dest = Path.Combine(_ctx.Storage.DownloadsDirectory, fname);
            await File.WriteAllBytesAsync(dest, bytes);

            var rec = new DownloadRecord
            {
                FileName = Path.GetFileName(dest),
                FullPath = dest,
                Url = url,
                TotalBytes = bytes.Length,
                ReceivedBytes = bytes.Length,
                State = "Completed"
            };
            if (!_incognito)
            {
                _ctx.Downloads.Insert(0, rec);
                _ctx.Storage.SaveDownloads(_ctx.Downloads);
            }
            DownloadCompleted?.Invoke(this, rec);
        }
        catch
        {
            // Ignore failed direct download
        }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            var json = e.TryGetWebMessageAsString();
            if (string.IsNullOrWhiteSpace(json)) return;
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("type", out var tp)) return;
            var msgType = tp.GetString();

            if (msgType == "ed-devtools-pick")
            {
                DevToolsElementPicked?.Invoke(json);
                return;
            }

            if (msgType == "ed-direct-back")
            {
                if (!string.IsNullOrWhiteSpace(_directReturnUrl))
                {
                    DisplayUrlOverride = null;
                    WebView?.CoreWebView2?.Navigate(_directReturnUrl);
                }
                return;
            }

            if (msgType == "ed-legit-link")
            {
                var href = doc.RootElement.TryGetProperty("href", out var hProp) ? (hProp.GetString() ?? "") : "";
                if (!string.IsNullOrWhiteSpace(href))
                {
                    _lastLegitLinkUtc = DateTime.UtcNow;
                    _lastLegitLinkHref = href;
                }
                return;
            }

            if (_incognito) return;

            if (msgType == "ed-store-install")
            {
                var storeUrl = doc.RootElement.TryGetProperty("url", out var uProp) ? (uProp.GetString() ?? "") : "";
                if (!string.IsNullOrWhiteSpace(storeUrl))
                    StoreInstallRequested?.Invoke(storeUrl);
                return;
            }

            if (msgType == "ed-pw-submit")
            {
                var url = doc.RootElement.GetProperty("url").GetString() ?? "";
                var user = doc.RootElement.GetProperty("username").GetString() ?? "";
                var pass = doc.RootElement.GetProperty("password").GetString() ?? "";
                if (!string.IsNullOrWhiteSpace(url) && !string.IsNullOrWhiteSpace(user) && !string.IsNullOrEmpty(pass))
                {
                    if (!_ctx.Vault.HasCredential(url, user))
                    {
                        PasswordOfferRequested?.Invoke(this, JsonSerializer.Serialize(new { url, user, pass }));
                    }
                }
            }
        }
        catch
        {
            // Ignore malformed messages
        }
    }

    private void OnWebViewKeyDown(object? sender, KeyEventArgs e)
    {
        var key = e.KeyCode;
        var mods = e.Modifiers;
        var combo = e.KeyData;

        bool shouldForward = key is Keys.F5 or Keys.F11 or Keys.F12 or Keys.Escape ||
            (mods == Keys.Shift && key == Keys.Escape) ||
            (mods == (Keys.Control | Keys.Alt) && key == Keys.R) ||
            (mods == Keys.Control && key is Keys.T or Keys.W or Keys.L or Keys.R or Keys.D or Keys.F or Keys.P
                or Keys.N or Keys.H or Keys.S or Keys.U or Keys.Oemcomma
                or Keys.Oemplus or Keys.Add or Keys.OemMinus or Keys.Subtract or Keys.D0 or Keys.NumPad0
                or >= Keys.D1 and <= Keys.D9) ||
            (mods == (Keys.Control | Keys.Shift) && key is Keys.P or Keys.B or Keys.J or Keys.S or Keys.I or Keys.T or Keys.O or Keys.C or Keys.E or Keys.L or Keys.V or Keys.X or Keys.Delete) ||
            (mods == Keys.Alt && key is Keys.Left or Keys.Right);

        if (shouldForward)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            AcceleratorForwarded?.Invoke(combo);
        }
    }

    public async Task ActivateAsync()
    {
        LastActiveUtc = DateTime.UtcNow;

        if (IsDeepUnloaded && !string.IsNullOrEmpty(Url))
        {
            IsDeepUnloaded = false;
            IsSleeping = false;
            await NavigateAsync(Url);
            return;
        }

        if (WebView is not null)
        {
            WebView.Visible = true;
            WebView.BringToFront();
            if (WebView.CoreWebView2 is not null)
            {
                WebView.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
                IsSleeping = false;
            }
        }
        StateChanged?.Invoke(this);
    }

    public void Deactivate()
    {
        if (WebView is not null)
        {
            WebView.Visible = false;
            if (_ctx.Settings.BackgroundTabThrottle && WebView.CoreWebView2 is not null)
            {
                WebView.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            }
        }
    }

    public async Task<bool> TrySleepAsync()
    {
        if (IsSleeping || IsDeepUnloaded || IsLoading || WebView?.CoreWebView2 is null)
            return false;

        try
        {
            WebView.Visible = false;
            WebView.CoreWebView2.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            bool ok = await WebView.CoreWebView2.TrySuspendAsync();
            if (ok)
            {
                IsSleeping = true;
                StateChanged?.Invoke(this);
            }
            return ok;
        }
        catch
        {
            return false;
        }
    }

    public void SetRestoredStub(string title, string url)
    {
        Title = string.IsNullOrWhiteSpace(title) ? url : title;
        Url = url;
        IsDeepUnloaded = true;
        IsSleeping = false;
    }

    public void DeepUnload()
    {
        if (IsDeepUnloaded || string.IsNullOrEmpty(Url) || WebView is null)
            return;

        _hostContainer.Controls.Remove(WebView);
        WebView.Dispose();
        WebView = null;
        IsInitialized = false;
        IsSleeping = false;
        IsDeepUnloaded = true;
        StateChanged?.Invoke(this);
    }

    public void GoBack() { if (CanGoBack) WebView?.CoreWebView2?.GoBack(); }
    public void GoForward() { if (CanGoForward) WebView?.CoreWebView2?.GoForward(); }

    public void ReloadOrStop()
    {
        if (WebView?.CoreWebView2 is null) return;
        if (IsLoading) WebView.CoreWebView2.Stop();
        else WebView.CoreWebView2.Reload();
    }

    public void ApplyZoom(double factor)
    {
        ZoomFactor = Math.Clamp(factor, 0.25, 3.0);
        if (WebView is not null)
            WebView.ZoomFactor = ZoomFactor;
        ZoomChanged?.Invoke(this, ZoomFactor);
    }

    public void ToggleMute()
    {
        if (WebView?.CoreWebView2 is null) return;
        WebView.CoreWebView2.IsMuted = !WebView.CoreWebView2.IsMuted;
        StateChanged?.Invoke(this);
    }

    public async Task ToggleMediaPlayPauseAsync()
    {
        if (WebView?.CoreWebView2 is null) return;
        try
        {
            await WebView.CoreWebView2.ExecuteScriptAsync(@"
                (function(){
                    var els = Array.from(document.querySelectorAll('video,audio'));
                    var playing = els.find(e => !e.paused && !e.ended);
                    if (playing) { playing.pause(); }
                    else if (els.length > 0) { els[0].play().catch(()=>{}); }
                })();");
        }
        catch { }
    }

    public async Task TogglePictureInPictureAsync()
    {
        if (WebView?.CoreWebView2 is null) return;
        try
        {
            await WebView.CoreWebView2.ExecuteScriptAsync(@"
                (async function(){
                    try {
                        if (document.pictureInPictureElement) {
                            await document.exitPictureInPicture();
                            return;
                        }
                        var vids = Array.from(document.querySelectorAll('video')).filter(v => v.readyState >= 1);
                        if (vids.length > 0) await vids[0].requestPictureInPicture();
                    } catch(_) {}
                })();");
        }
        catch { }
    }

    public async Task ToggleReaderModeAsync()
    {
        if (WebView?.CoreWebView2 is null || !HasNavigated) return;
        bool dark = _incognito || _ctx.Settings.Theme == BrowserTheme.Dark;
        try
        {
            var res = await WebView.CoreWebView2.ExecuteScriptAsync($@"
                (function(){{
                    var old = document.getElementById('ed-reader-overlay');
                    if (old) {{
                        old.remove();
                        document.documentElement.style.overflow = '';
                        return 'off';
                    }}
                    var root = document.querySelector('article, main, [role=""main""], .post-content, .article-content') || document.body;
                    var clone = root.cloneNode(true);
                    clone.querySelectorAll('script,style,noscript,iframe,nav,aside,header,footer,.ad,.ads,.advertisement').forEach(e => e.remove());
                    var title = document.querySelector('h1')?.innerText || document.title || '';
                    var wrap = document.createElement('div');
                    wrap.id = 'ed-reader-overlay';
                    wrap.style.cssText = 'position:fixed;inset:0;z-index:2147483647;overflow:auto;padding:40px 24px;' +
                        'background:{(dark ? "#10121b" : "#faf9f6")};color:{(dark ? "#e2e8f0" : "#1e293b")};' +
                        'font-family:Georgia,Segoe UI,serif;font-size:19px;line-height:1.75;';
                    var inner = document.createElement('div');
                    inner.style.cssText = 'max-width:740px;margin:0 auto;';
                    var bar = document.createElement('div');
                    bar.style.cssText = 'display:flex;justify-content:space-between;align-items:center;margin-bottom:24px;padding-bottom:12px;border-bottom:1px solid rgba(148,163,184,0.25);font-family:Segoe UI,sans-serif;font-size:13px;';
                    bar.innerHTML = '<span>ED Okuyucu Modu</span><div><button id=""ed-r-sm"" style=""margin-right:6px;padding:4px 10px;cursor:pointer;"">A-</button><button id=""ed-r-lg"" style=""margin-right:6px;padding:4px 10px;cursor:pointer;"">A+</button><button id=""ed-r-x"" style=""padding:4px 12px;cursor:pointer;"">Kapat</button></div>';
                    var h = document.createElement('h1');
                    h.style.cssText = 'font-size:30px;line-height:1.3;margin:0 0 22px 0;';
                    h.innerText = title;
                    inner.appendChild(bar);
                    inner.appendChild(h);
                    inner.appendChild(clone);
                    wrap.appendChild(inner);
                    document.body.appendChild(wrap);
                    document.documentElement.style.overflow = 'hidden';
                    document.getElementById('ed-r-sm').onclick = () => {{ var cur = parseFloat(wrap.style.fontSize)||19; wrap.style.fontSize = Math.max(14, cur-2)+'px'; }};
                    document.getElementById('ed-r-lg').onclick = () => {{ var cur = parseFloat(wrap.style.fontSize)||19; wrap.style.fontSize = Math.min(30, cur+2)+'px'; }};
                    document.getElementById('ed-r-x').onclick = () => {{ wrap.remove(); document.documentElement.style.overflow = ''; }};
                    return 'on';
                }})();");
            IsReaderMode = res.Contains("on", StringComparison.OrdinalIgnoreCase);
            StateChanged?.Invoke(this);
        }
        catch { }
    }

    public void OpenDevTools() => WebView?.CoreWebView2?.OpenDevToolsWindow();

    public async Task SavePageAsAsync()
    {
        if (WebView?.CoreWebView2 is null) return;
        try
        {
            var safeTitle = string.Concat((Title ?? "sayfa").Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim();
            if (string.IsNullOrWhiteSpace(safeTitle)) safeTitle = "sayfa";
            using var sfd = new SaveFileDialog
            {
                Title = "Sayfayı Farklı Kaydet",
                Filter = "Web Sayfası, Tek Dosya (*.mhtml)|*.mhtml|HTML Dosyası (*.html)|*.html",
                FileName = safeTitle + ".mhtml"
            };
            if (sfd.ShowDialog() != DialogResult.OK) return;

            if (sfd.FileName.EndsWith(".mhtml", StringComparison.OrdinalIgnoreCase))
            {
                var snapJson = await WebView.CoreWebView2.CallDevToolsProtocolMethodAsync("Page.captureSnapshot", "{\"format\":\"mhtml\"}");
                using var doc = System.Text.Json.JsonDocument.Parse(snapJson);
                if (doc.RootElement.TryGetProperty("data", out var dataProp) && dataProp.GetString() is string mhtml)
                {
                    await File.WriteAllTextAsync(sfd.FileName, mhtml, System.Text.Encoding.UTF8);
                    return;
                }
            }

            var htmlJson = await WebView.CoreWebView2.ExecuteScriptAsync("document.documentElement.outerHTML");
            var html = System.Text.Json.JsonSerializer.Deserialize<string>(htmlJson) ?? string.Empty;
            await File.WriteAllTextAsync(sfd.FileName, html, System.Text.Encoding.UTF8);
        }
        catch { }
    }

    public void PrintPage()
    {
        if (WebView?.CoreWebView2 is null) return;
        try { WebView.CoreWebView2.ShowPrintUI(); }
        catch { _ = WebView.CoreWebView2.ExecuteScriptAsync("window.print()"); }
    }

    public async Task<bool> PrintToPdfAsync(string filePath)
    {
        if (WebView?.CoreWebView2 is null) return false;
        try { return await WebView.CoreWebView2.PrintToPdfAsync(filePath); }
        catch { return false; }
    }

    public async Task ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds kinds)
    {
        if (WebView?.CoreWebView2 is null) return;
        try { await WebView.CoreWebView2.Profile.ClearBrowsingDataAsync(kinds); }
        catch { }
    }

    public async Task<bool> HasPasswordInputAsync()
    {
        if (WebView?.CoreWebView2 is null) return false;
        try
        {
            var res = await WebView.CoreWebView2.ExecuteScriptAsync("document.querySelector('input[type=\"password\"]')!==null");
            return res == "true";
        }
        catch
        {
            return false;
        }
    }

    public async Task FillPasswordAsync(string username, string password)
    {
        if (WebView?.CoreWebView2 is null) return;
        var uJson = JsonSerializer.Serialize(username);
        var pJson = JsonSerializer.Serialize(password);
        await WebView.CoreWebView2.ExecuteScriptAsync($@"
            (function(){{
                var u = document.querySelector('input[type=""email""],input[type=""text""],input[name*=""user""],input[name*=""email""],input[id*=""user""],input[id*=""email""]');
                var p = document.querySelector('input[type=""password""]');
                if (u) {{ u.value = {uJson}; u.dispatchEvent(new Event('input', {{bubbles:true}})); u.dispatchEvent(new Event('change', {{bubbles:true}})); }}
                if (p) {{ p.value = {pJson}; p.dispatchEvent(new Event('input', {{bubbles:true}})); p.dispatchEvent(new Event('change', {{bubbles:true}})); }}
            }})();");
    }

    public async Task FindInPageAsync(string query, bool forward = true)
    {
        if (WebView?.CoreWebView2 is null || string.IsNullOrEmpty(query)) return;
        var qJson = JsonSerializer.Serialize(query);
        var backFlag = forward ? "false" : "true";
        await WebView.CoreWebView2.ExecuteScriptAsync($"window.find({qJson}, false, {backFlag}, true, false, false, false);");
    }

    public async Task ClearFindSelectionAsync()
    {
        if (WebView?.CoreWebView2 is null) return;
        await WebView.CoreWebView2.ExecuteScriptAsync("window.getSelection()?.removeAllRanges();");
    }

    public async Task<byte[]?> CapturePreviewPngAsync()
    {
        if (WebView?.CoreWebView2 is null) return null;
        using var ms = new MemoryStream();
        await WebView.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms);
        return ms.ToArray();
    }

    public async Task<(bool Ok, string Error)> TranslatePageInPlaceAsync(string targetLang = "tr")
    {
        if (WebView?.CoreWebView2 is null)
            return (false, "Aktif sayfa yok.");

        try
        {
            // Collect all visible text nodes once and cache originals in window.__edTransNodes
            const string collectScript = """
                (function() {
                    if (!window.__edTransNodes) {
                        var skip = { SCRIPT: 1, STYLE: 1, NOSCRIPT: 1, CODE: 1, PRE: 1, TEXTAREA: 1, INPUT: 1, SVG: 1, SELECT: 1 };
                        var walker = document.createTreeWalker(document.body || document.documentElement, NodeFilter.SHOW_TEXT, {
                            acceptNode: function(node) {
                                var p = node.parentElement;
                                if (!p || skip[p.tagName]) return NodeFilter.FILTER_REJECT;
                                if (p.closest && p.closest('#ed-selection-trans-box')) return NodeFilter.FILTER_REJECT;
                                var t = node.nodeValue;
                                if (!t || !t.trim() || t.trim().length < 2) return NodeFilter.FILTER_REJECT;
                                if (/^[\d\s\p{P}\p{S}]+$/u.test(t.trim())) return NodeFilter.FILTER_REJECT;
                                return NodeFilter.FILTER_ACCEPT;
                            }
                        });
                        var list = [];
                        var n;
                        while ((n = walker.nextNode()) && list.length < 700) {
                            var orig = n.nodeValue;
                            var leadMatch = orig.match(/^\s*/);
                            var trailMatch = orig.match(/\s*$/);
                            list.push({
                                node: n,
                                orig: orig,
                                lead: leadMatch ? leadMatch[0] : '',
                                trail: trailMatch ? trailMatch[0] : '',
                                core: orig.trim()
                            });
                        }
                        window.__edTransNodes = list;
                        window.__edTransOrigTitle = document.title;
                    }
                    var uniq = [];
                    var seen = Object.create(null);
                    for (var i = 0; i < window.__edTransNodes.length; i++) {
                        var c = window.__edTransNodes[i].core;
                        if (!seen[c]) { seen[c] = true; uniq.push(c); }
                    }
                    if (window.__edTransOrigTitle && !seen[window.__edTransOrigTitle]) {
                        uniq.push(window.__edTransOrigTitle);
                    }
                    return uniq;
                })();
            """;

            var rawJson = await WebView.CoreWebView2.ExecuteScriptAsync(collectScript);
            var uniqueTexts = JsonSerializer.Deserialize<List<string>>(rawJson) ?? new List<string>();
            if (uniqueTexts.Count == 0)
                return (false, "Çevrilecek görünür metin bulunamadı.");

            var translations = await TranslationService.TranslateBatchAsync(uniqueTexts, targetLang);
            if (translations.Count == 0)
                return (false, "Çeviri servisinden yanıt alınamadı. İnternet veya VPN bağlantınızı kontrol edin.");

            var dictJson = JsonSerializer.Serialize(translations);
            var applyScript = $@"
                (function() {{
                    var dict = {dictJson};
                    var list = window.__edTransNodes || [];
                    for (var i = 0; i < list.length; i++) {{
                        var e = list[i];
                        var tr = dict[e.core];
                        if (tr && e.node && e.node.nodeValue !== undefined) {{
                            e.node.nodeValue = e.lead + tr + e.trail;
                        }}
                    }}
                    if (window.__edTransOrigTitle && dict[window.__edTransOrigTitle]) {{
                        document.title = dict[window.__edTransOrigTitle];
                    }}
                }})();";
            await WebView.CoreWebView2.ExecuteScriptAsync(applyScript);

            IsTranslated = true;
            TranslatedLangCode = targetLang;
            StateChanged?.Invoke(this);
            return (true, string.Empty);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public async Task RestoreOriginalPageLanguageAsync()
    {
        if (WebView?.CoreWebView2 is null) return;
        try
        {
            const string restoreScript = """
                (function() {
                    var list = window.__edTransNodes || [];
                    for (var i = 0; i < list.length; i++) {
                        var e = list[i];
                        if (e.node && e.node.nodeValue !== undefined) {
                            e.node.nodeValue = e.orig;
                        }
                    }
                    if (typeof window.__edTransOrigTitle === 'string') {
                        document.title = window.__edTransOrigTitle;
                    }
                })();
            """;
            await WebView.CoreWebView2.ExecuteScriptAsync(restoreScript);
        }
        catch { }
        IsTranslated = false;
        TranslatedLangCode = string.Empty;
        StateChanged?.Invoke(this);
    }

    public async Task ShowSelectionTranslationPopupAsync(string selectedText, string targetLang = "tr")
    {
        if (WebView?.CoreWebView2 is null || string.IsNullOrWhiteSpace(selectedText)) return;
        var res = await TranslationService.TranslateTextAsync(selectedText, targetLang, "auto");
        var display = res.Ok ? res.Translated : $"Çeviri hatası: {res.Error}";
        var srcLabel = res.Ok ? $"{TranslationService.GetLanguageDisplayName(res.DetectedSourceLang)} → {TranslationService.GetLanguageDisplayName(targetLang)}" : "ED Çeviri";

        var titleJson = JsonSerializer.Serialize(srcLabel);
        var bodyJson = JsonSerializer.Serialize(display);
        var script = $@"
            (function() {{
                var old = document.getElementById('ed-selection-trans-box');
                if (old) old.remove();
                var box = document.createElement('div');
                box.id = 'ed-selection-trans-box';
                box.style.cssText = 'position:fixed;right:20px;bottom:20px;z-index:2147483647;max-width:420px;min-width:260px;background:#111120;color:#e2e8f0;border:1px solid #38bdf8;border-radius:12px;box-shadow:0 12px 32px rgba(0,0,0,0.45);font-family:Segoe UI,system-ui,sans-serif;padding:12px 14px;';
                var hdr = document.createElement('div');
                hdr.style.cssText = 'display:flex;align-items:center;justify-content:space-between;margin-bottom:8px;font-size:12px;font-weight:700;color:#38bdf8;';
                var ttl = document.createElement('span');
                ttl.textContent = {titleJson};
                var close = document.createElement('button');
                close.textContent = '✕';
                close.style.cssText = 'background:transparent;border:none;color:#94a3b8;font-size:14px;cursor:pointer;padding:0 4px;';
                close.onclick = function() {{ box.remove(); }};
                hdr.appendChild(ttl);
                hdr.appendChild(close);
                var body = document.createElement('div');
                body.style.cssText = 'font-size:13.5px;line-height:1.5;max-height:220px;overflow:auto;white-space:pre-wrap;color:#f1f5f9;';
                body.textContent = {bodyJson};
                var act = document.createElement('div');
                act.style.cssText = 'display:flex;justify-content:flex-end;gap:8px;margin-top:10px;';
                var cp = document.createElement('button');
                cp.textContent = 'Çeviriyi Kopyala';
                cp.style.cssText = 'background:#1e293b;color:#38bdf8;border:1px solid #334155;border-radius:6px;padding:4px 10px;font-size:12px;font-weight:600;cursor:pointer;';
                cp.onclick = function() {{ navigator.clipboard?.writeText(body.textContent || ''); cp.textContent = 'Kopyalandı ✓'; }};
                act.appendChild(cp);
                box.appendChild(hdr);
                box.appendChild(body);
                box.appendChild(act);
                (document.body || document.documentElement).appendChild(box);
            }})();";
        await WebView.CoreWebView2.ExecuteScriptAsync(script);
    }

    public async Task InjectCookieBannerBlockerAsync()
    {
        if (WebView?.CoreWebView2 is null) return;
        const string script = """
            (function() {
                if (document.getElementById('ed-cookie-blocker-css')) return;
                const css = `
                    #onetrust-consent-sdk, #onetrust-banner-sdk, .onetrust-pc-dark-filter,
                    #CybotCookiebotDialog, #CybotCookiebotDialogBodyUnderlay,
                    #didomi-host, .didomi-popup-backdrop,
                    .qc-cmp2-container, .fc-consent-root, .fc-dialog-overlay,
                    #cookie-notice, #cookie-law-info-bar, #cookiebanner, #cookie-banner,
                    .cookie-banner, .cookie-consent, .cookie-consent-banner, .cookie-notice,
                    .cc-window, .cc-banner, .gdpr-banner, .cmp-container,
                    [id*="cookie-consent" i], [class*="cookie-consent" i],
                    [id*="cookie-banner" i], [class*="cookie-banner" i]
                    { display: none !important; visibility: hidden !important; pointer-events: none !important; }
                `;
                const st = document.createElement('style');
                st.id = 'ed-cookie-blocker-css';
                st.textContent = css;
                (document.head || document.documentElement).appendChild(st);
                try {
                    const b = document.body;
                    if (b && getComputedStyle(b).overflow === 'hidden' && document.querySelector('#onetrust-consent-sdk, .qc-cmp2-container, .fc-consent-root, #didomi-host')) {
                        b.style.setProperty('overflow', 'auto', 'important');
                        document.documentElement.style.setProperty('overflow', 'auto', 'important');
                    }
                } catch {}
            })();
            """;
        try { await WebView.CoreWebView2.ExecuteScriptAsync(script); } catch { }
    }

    public async Task ApplyForceDarkModeAsync(bool enable)
    {
        if (WebView?.CoreWebView2 is null) return;
        if (!enable)
        {
            try { await WebView.CoreWebView2.ExecuteScriptAsync("document.getElementById('ed-force-dark-css')?.remove();"); } catch { }
            return;
        }
        const string script = """
            (function() {
                if (document.getElementById('ed-force-dark-css')) return;
                const st = document.createElement('style');
                st.id = 'ed-force-dark-css';
                st.textContent = `
                    html { filter: invert(0.92) hue-rotate(180deg) !important; background-color: #111318 !important; }
                    img, video, picture, canvas, svg, iframe, [style*="background-image"] {
                        filter: invert(1) hue-rotate(180deg) !important;
                    }
                `;
                (document.head || document.documentElement).appendChild(st);
            })();
            """;
        try { await WebView.CoreWebView2.ExecuteScriptAsync(script); } catch { }
    }

    public async Task ApplyMediaBoostAsync(double speed, int volumePercent)
    {
        PlaybackSpeed = Math.Clamp(speed, 0.5, 3.0);
        VolumeBoostPercent = Math.Clamp(volumePercent, 100, 300);
        if (WebView?.CoreWebView2 is null) return;

        var speedStr = PlaybackSpeed.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var gainStr = (VolumeBoostPercent / 100.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        var script = $$"""
            (function() {
                const spd = {{speedStr}};
                const gainVal = {{gainStr}};
                window.__edMediaGains = window.__edMediaGains || new WeakMap();
                const els = document.querySelectorAll('video, audio');
                for (const el of els) {
                    try { el.playbackRate = spd; } catch {}
                    try {
                        let rec = window.__edMediaGains.get(el);
                        if (!rec && gainVal > 1.0) {
                            const AC = window.AudioContext || window.webkitAudioContext;
                            if (AC) {
                                const ctx = new AC();
                                const src = ctx.createMediaElementSource(el);
                                const gain = ctx.createGain();
                                src.connect(gain);
                                gain.connect(ctx.destination);
                                rec = { ctx, gain };
                                window.__edMediaGains.set(el, rec);
                            }
                        }
                        if (rec) {
                            if (rec.ctx.state === 'suspended') rec.ctx.resume().catch(() => {});
                            rec.gain.gain.value = gainVal;
                        }
                    } catch {}
                }
            })();
            """;
        try { await WebView.CoreWebView2.ExecuteScriptAsync(script); } catch { }
    }

    public async Task<string> ExtractCleanArticleAsync(bool asMarkdown)
    {
        if (WebView?.CoreWebView2 is null) return string.Empty;
        string mdFlag = asMarkdown ? "true" : "false";
        var script = $$"""
            (function() {
                const asMd = {{mdFlag}};
                const root = document.querySelector('article, main, [role="main"], .post-content, .article-body') || document.body;
                if (!root) return '';
                const clone = root.cloneNode(true);
                clone.querySelectorAll('script, style, nav, footer, aside, iframe, noscript, form, button, .ad, [class*="cookie" i]').forEach(n => n.remove());
                const lines = [];
                const title = (document.title || '').trim();
                if (title) lines.push(asMd ? ('# ' + title) : title);
                lines.push(asMd ? ('> Kaynak: ' + location.href) : ('Kaynak: ' + location.href));
                lines.push('');

                const blocks = clone.querySelectorAll('h1, h2, h3, h4, p, li, blockquote, pre');
                const seen = new Set();
                for (const el of blocks) {
                    const txt = (el.innerText || el.textContent || '').replace(/\s+/g, ' ').trim();
                    if (!txt || txt.length < 3 || seen.has(txt)) continue;
                    seen.add(txt);
                    const tag = el.tagName.toLowerCase();
                    if (asMd) {
                        if (tag === 'h1') lines.push('# ' + txt);
                        else if (tag === 'h2') lines.push('## ' + txt);
                        else if (tag === 'h3' || tag === 'h4') lines.push('### ' + txt);
                        else if (tag === 'li') lines.push('- ' + txt);
                        else if (tag === 'blockquote') lines.push('> ' + txt);
                        else if (tag === 'pre') lines.push('```\n' + txt + '\n```');
                        else lines.push(txt);
                    } else {
                        lines.push(tag === 'li' ? ('• ' + txt) : txt);
                    }
                    lines.push('');
                }
                if (lines.length <= 3) {
                    lines.push((clone.innerText || '').trim());
                }
                return lines.join('\n').replace(/\n{3,}/g, '\n\n').trim();
            })();
            """;
        try
        {
            var raw = await WebView.CoreWebView2.ExecuteScriptAsync(script);
            return JsonSerializer.Deserialize<string>(raw) ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    public async Task SetMobileEmulationAsync(MobileDeviceProfile? profile, bool reloadAfter = true)
    {
        ActiveMobileProfile = profile;
        if (WebView?.CoreWebView2 is null)
        {
            StateChanged?.Invoke(this);
            return;
        }

        try
        {
            var core = WebView.CoreWebView2;
            if (profile is null)
            {
                await core.CallDevToolsProtocolMethodAsync("Emulation.clearDeviceMetricsOverride", "{}");
                await core.CallDevToolsProtocolMethodAsync("Emulation.setTouchEmulationEnabled", "{\"enabled\":false}");
                await core.CallDevToolsProtocolMethodAsync("Emulation.setEmitTouchEventsForMouse", "{\"enabled\":false}");
                await core.CallDevToolsProtocolMethodAsync("Emulation.setUserAgentOverride", "{\"userAgent\":\"\"}");
            }
            else
            {
                var (uaJson, metricsJson, touchJson, mouseTouchJson) = BuildMobileCdpPayloads(profile);
                await core.CallDevToolsProtocolMethodAsync("Emulation.setUserAgentOverride", uaJson);
                await core.CallDevToolsProtocolMethodAsync("Emulation.setDeviceMetricsOverride", metricsJson);
                await core.CallDevToolsProtocolMethodAsync("Emulation.setTouchEmulationEnabled", touchJson);
                await core.CallDevToolsProtocolMethodAsync("Emulation.setEmitTouchEventsForMouse", mouseTouchJson);
            }

            if (reloadAfter && HasNavigated)
                core.Reload();
        }
        catch { }

        StateChanged?.Invoke(this);
    }

    public static (string UaPayload, string MetricsPayload, string TouchPayload, string MouseTouchPayload) BuildMobileCdpPayloads(MobileDeviceProfile profile)
    {
        object uaObj = profile.IncludeAndroidClientHints
            ? new
            {
                userAgent = profile.UserAgent,
                acceptLanguage = "tr-TR,tr;q=0.9,en-US;q=0.8,en;q=0.7",
                platform = profile.Platform,
                userAgentMetadata = new
                {
                    brands = new[]
                    {
                        new { brand = "Chromium", version = "131" },
                        new { brand = "Google Chrome", version = "131" },
                        new { brand = "Not_A Brand", version = "24" }
                    },
                    fullVersionList = new[]
                    {
                        new { brand = "Chromium", version = "131.0.6778.200" },
                        new { brand = "Google Chrome", version = "131.0.6778.200" },
                        new { brand = "Not_A Brand", version = "24.0.0.0" }
                    },
                    fullVersion = "131.0.6778.200",
                    platform = "Android",
                    platformVersion = "14.0.0",
                    architecture = "",
                    model = profile.ModelName,
                    mobile = profile.IsPhone
                }
            }
            : new
            {
                userAgent = profile.UserAgent,
                acceptLanguage = "tr-TR,tr;q=0.9,en-US;q=0.8,en;q=0.7",
                platform = profile.Platform
            };

        var metricsObj = new
        {
            width = profile.Width,
            height = profile.Height,
            deviceScaleFactor = profile.DeviceScaleFactor,
            mobile = true,
            screenWidth = profile.Width,
            screenHeight = profile.Height,
            screenOrientation = new { type = "portraitPrimary", angle = 0 }
        };

        var touchObj = new { enabled = true, maxTouchPoints = 5 };
        var mouseTouchObj = new { enabled = true, configuration = "mobile" };

        return (
            JsonSerializer.Serialize(uaObj),
            JsonSerializer.Serialize(metricsObj),
            JsonSerializer.Serialize(touchObj),
            JsonSerializer.Serialize(mouseTouchObj));
    }

    public async Task<byte[]?> CaptureVisibleViewportJpegAsync()
    {
        if (WebView?.CoreWebView2 is null) return null;
        try
        {
            using var ms = new MemoryStream();
            await WebView.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, ms);
            return ms.ToArray();
        }
        catch
        {
            return null;
        }
    }

    private async Task ScanPageForVideoStreamsDelayedAsync()
    {
        try
        {
            await Task.Delay(700);
            if (_disposed || WebView?.CoreWebView2 is null) return;
            var found = await DetectPageVideoUrlsAsync();
            foreach (var u in found)
                RecordDetectedMediaStream(u);
        }
        catch { }
    }

    public async Task<List<string>> DetectPageVideoUrlsAsync()
    {
        var results = new List<string>();
        lock (_detectedMediaStreams)
            results.AddRange(_detectedMediaStreams);

        if (WebView?.CoreWebView2 is not null)
        {
            const string js = """
                (function() {
                    const out = [];
                    function add(u) {
                        if (!u || typeof u !== 'string') return;
                        u = u.replace(/\\\//g, '/').trim();
                        if (/^https?:\/\//i.test(u) && !/^http:\/\/127\.0\.0\.1:/i.test(u) && !out.includes(u)) out.push(u);
                    }
                    document.querySelectorAll('video, video source').forEach(el => {
                        add(el.currentSrc || el.src || el.getAttribute('data-src') || '');
                    });
                    try {
                        performance.getEntriesByType('resource').forEach(r => {
                            if (r && r.name && /\.(m3u8|m3u|mp4|webm|mpd)(\?|#|$)/i.test(r.name)) add(r.name);
                        });
                    } catch(_) {}
                    try {
                        const html = document.documentElement ? document.documentElement.innerHTML : '';
                        const re = /https?:\\?\/\\?\/[^"'\\\s<>]{8,}?\.(?:m3u8|mp4|webm|mpd)(?:\?[^"'\\\s<>]*)?/gi;
                        const matches = html.match(re) || [];
                        for (let i = 0; i < Math.min(matches.length, 24); i++) add(matches[i]);
                    } catch(_) {}
                    return JSON.stringify(out);
                })();
                """;
            try
            {
                var raw = await WebView.CoreWebView2.ExecuteScriptAsync(js);
                var inner = JsonSerializer.Deserialize<string>(raw);
                if (!string.IsNullOrWhiteSpace(inner))
                {
                    var domUrls = JsonSerializer.Deserialize<List<string>>(inner);
                    if (domUrls is not null)
                    {
                        foreach (var u in domUrls)
                            if (!_ctx.AdBlocker.ShouldBlock(u, _topHost, _ctx.Settings.AdBlockWhitelistHosts) &&
                                !results.Contains(u, StringComparer.OrdinalIgnoreCase))
                                results.Add(u);
                    }
                }
            }
            catch { }
        }
        return results;
    }

    public async Task<string> GetCookieHeaderForUrlAsync(string url)
    {
        if (WebView?.CoreWebView2 is null || string.IsNullOrWhiteSpace(url)) return string.Empty;
        try
        {
            var cookies = await WebView.CoreWebView2.CookieManager.GetCookiesAsync(url);
            if (cookies is null || cookies.Count == 0) return string.Empty;
            return string.Join("; ", cookies.Select(c => $"{c.Name}={c.Value}"));
        }
        catch
        {
            return string.Empty;
        }
    }

    public async Task OpenDirectPlayerHtmlInTabAsync(string html, string displayStreamUrl, string? returnPageUrl = null)
    {
        await EnsureWebViewAsync();
        if (_disposed || WebView?.CoreWebView2 is null) return;
        if (!string.IsNullOrWhiteSpace(returnPageUrl))
            _directReturnUrl = returnPageUrl;
        DisplayUrlOverride = displayStreamUrl;
        Title = "▶ Doğrudan Oynatıcı";
        Url = displayStreamUrl;
        WebView.CoreWebView2.NavigateToString(html);
        StateChanged?.Invoke(this);
    }

    /// <summary>
    /// Mounts a full-viewport ad-free IPTV-style cinema player directly inside the active tab
    /// (zero 127.0.0.1 redirect, inherits WebView2's 1.1.1.1 DoH, cookies, Referer &amp; TLS).
    /// Tries the direct upstream URL first and falls back to fallbackRelayUrl only on CORS/network error.
    /// </summary>
    public async Task<bool> PlayDirectOverlayInTabAsync(string streamUrl, IReadOnlyList<string> candidateStreams, string? fallbackRelayUrl = null)
    {
        if (_disposed || WebView?.CoreWebView2 is null || string.IsNullOrWhiteSpace(streamUrl))
            return false;
        try
        {
            var urlJson = JsonSerializer.Serialize(streamUrl);
            var listJson = JsonSerializer.Serialize(candidateStreams ?? Array.Empty<string>());
            var fbJson = JsonSerializer.Serialize(fallbackRelayUrl ?? string.Empty);
            var script = $$"""
                (function() {
                    try {
                        document.querySelectorAll('video').forEach(v => { try { v.pause(); } catch(_) {} });
                        var old = document.getElementById('ed-direct-cinema');
                        if (old) old.remove();

                        var initialUrl = {{urlJson}};
                        var list = {{listJson}};
                        var fallbackUrl = {{fbJson}};
                        if (!list.includes(initialUrl)) list.unshift(initialUrl);

                        var root = document.createElement('div');
                        root.id = 'ed-direct-cinema';
                        root.style.cssText = 'position:fixed;inset:0;z-index:2147483647;background:#05070c;display:flex;flex-direction:column;font-family:system-ui,Segoe UI,sans-serif;color:#e2e8f0;';

                        var bar = document.createElement('div');
                        bar.style.cssText = 'background:#0f1422;border-bottom:1px solid #1e293b;padding:8px 12px;display:flex;gap:8px;align-items:center;flex-wrap:wrap;';

                        function mkBtn(txt, pri) {
                            var b = document.createElement('button');
                            b.textContent = txt;
                            b.style.cssText = pri
                                ? 'background:#38bdf8;color:#0b1120;border:none;border-radius:7px;padding:6px 12px;font-size:12px;font-weight:700;cursor:pointer;white-space:nowrap;'
                                : 'background:#1e293b;color:#e2e8f0;border:1px solid #334155;border-radius:7px;padding:6px 11px;font-size:12px;font-weight:600;cursor:pointer;white-space:nowrap;';
                            return b;
                        }

                        var backBtn = mkBtn('← Siteye Dön', false);
                        var sel = document.createElement('select');
                        sel.style.cssText = 'background:#171e30;color:#e2e8f0;border:1px solid #334155;border-radius:7px;padding:6px 8px;font-size:12px;max-width:240px;';
                        list.forEach(function(u) {
                            var o = document.createElement('option');
                            o.value = u;
                            o.textContent = u.length > 52 ? u.slice(0, 52) + '…' : u;
                            if (u === initialUrl) o.selected = true;
                            sel.appendChild(o);
                        });
                        if (list.length <= 1) sel.style.display = 'none';

                        var box = document.createElement('input');
                        box.type = 'text';
                        box.value = initialUrl;
                        box.style.cssText = 'flex:1;min-width:180px;background:#171e30;color:#f1f5f9;border:1px solid #334155;border-radius:7px;padding:6px 10px;font-size:12px;outline:none;';

                        var playBtn = mkBtn('▶ Oynat', true);
                        var copyBtn = mkBtn('📋 Kopyala', false);
                        var qual = document.createElement('select');
                        qual.style.cssText = 'display:none;background:#171e30;color:#e2e8f0;border:1px solid #334155;border-radius:7px;padding:6px 8px;font-size:12px;';

                        var spd = document.createElement('select');
                        spd.style.cssText = 'background:#171e30;color:#e2e8f0;border:1px solid #334155;border-radius:7px;padding:6px 8px;font-size:12px;';
                        ['0.5','0.75','1','1.25','1.5','2'].forEach(function(s) {
                            var o = document.createElement('option'); o.value = s; o.textContent = s + 'x';
                            if (s === '1') o.selected = true;
                            spd.appendChild(o);
                        });

                        var pipBtn = mkBtn('PiP', false);
                        var fsBtn = mkBtn('⛶ Tam Ekran', false);
                        bar.append(backBtn, sel, box, playBtn, copyBtn, qual, spd, pipBtn, fsBtn);

                        var stage = document.createElement('div');
                        stage.style.cssText = 'flex:1;position:relative;background:#000;display:flex;align-items:center;justify-content:center;overflow:hidden;';
                        var v = document.createElement('video');
                        v.controls = true; v.autoplay = true; v.playsInline = true;
                        v.style.cssText = 'width:100%;height:100%;background:#000;outline:none;';
                        var msg = document.createElement('div');
                        msg.style.cssText = 'position:absolute;bottom:22px;left:50%;transform:translateX(-50%);background:rgba(15,23,42,.92);color:#bae6fd;border:1px solid #38bdf8;padding:8px 16px;border-radius:8px;font-size:13px;display:none;';
                        stage.append(v, msg);
                        root.append(bar, stage);

                        var prevOverflow = document.documentElement.style.overflow;
                        document.documentElement.style.overflow = 'hidden';
                        document.body.appendChild(root);

                        var activeHls = null;
                        function showMsg(t, ms) { msg.textContent = t; msg.style.display = 'block'; if (ms) setTimeout(function(){ msg.style.display='none'; }, ms); }
                        function cleanup() {
                            try { if (activeHls) { activeHls.destroy(); activeHls = null; } } catch(_) {}
                            try { v.pause(); v.removeAttribute('src'); v.load(); } catch(_) {}
                            document.documentElement.style.overflow = prevOverflow;
                            root.remove();
                        }

                        function loadStream(u, triedFallback) {
                            try { if (activeHls) { activeHls.destroy(); activeHls = null; } } catch(_) {}
                            qual.style.display = 'none';
                            var isHls = /\.m3u8(\?|$|#)/i.test(u) || /\.m3u(\?|$|#)/i.test(u);
                            if (!isHls) {
                                v.onerror = function() {
                                    if (!triedFallback && fallbackUrl && u === initialUrl) {
                                        showMsg('Doğrudan akış engellendi — 1.1.1.1 yedek aktarım deneniyor…', 2500);
                                        loadStream(fallbackUrl, true);
                                    }
                                };
                                v.src = u;
                                v.play().catch(function(){});
                                return;
                            }
                            if (v.canPlayType('application/vnd.apple.mpegurl')) {
                                v.src = u; v.play().catch(function(){});
                                return;
                            }
                            function startHls() {
                                if (!window.Hls || !window.Hls.isSupported()) { v.src = u; return; }
                                var h = new window.Hls({ enableWorker: true, lowLatencyMode: false });
                                activeHls = h;
                                h.loadSource(u);
                                h.attachMedia(v);
                                h.on(window.Hls.Events.MANIFEST_PARSED, function() {
                                    if (h.levels && h.levels.length > 1) {
                                        qual.innerHTML = '<option value="-1">Kalite: Otomatik</option>';
                                        h.levels.forEach(function(lv, idx) {
                                            var o = document.createElement('option');
                                            o.value = String(idx);
                                            o.textContent = 'Kalite: ' + (lv.height ? (lv.height + 'p') : (Math.round((lv.bitrate||0)/1000) + ' kbps'));
                                            qual.appendChild(o);
                                        });
                                        qual.style.display = 'inline-block';
                                        qual.onchange = function() { h.currentLevel = parseInt(qual.value, 10); };
                                    }
                                    v.play().catch(function(){});
                                });
                                h.on(window.Hls.Events.ERROR, function(_, d) {
                                    if (d && d.fatal) {
                                        if (!triedFallback && fallbackUrl && u === initialUrl) {
                                            showMsg('CORS engeli aşıldı — 1.1.1.1 yedek aktarım başlatılıyor…', 2500);
                                            loadStream(fallbackUrl, true);
                                        } else {
                                            showMsg('Akış yüklenemedi: ' + (d.details || 'hata'), 0);
                                        }
                                    }
                                });
                            }
                            if (window.Hls) { startHls(); }
                            else {
                                var s = document.createElement('script');
                                s.src = 'https://cdn.jsdelivr.net/npm/hls.js@1/dist/hls.min.js';
                                s.onload = startHls;
                                s.onerror = function() { if (!triedFallback && fallbackUrl) loadStream(fallbackUrl, true); else v.src = u; };
                                document.head.appendChild(s);
                            }
                        }

                        backBtn.onclick = cleanup;
                        sel.onchange = function() { box.value = sel.value; loadStream(sel.value, false); };
                        playBtn.onclick = function() { var u = (box.value||'').trim(); if (u) loadStream(u, false); };
                        box.onkeydown = function(e) { if (e.key === 'Enter') playBtn.click(); };
                        copyBtn.onclick = function() { var u = (box.value||'').trim(); if (u && navigator.clipboard) navigator.clipboard.writeText(u).then(function(){ showMsg('Akış adresi kopyalandı!', 1800); }); };
                        spd.onchange = function() { v.playbackRate = parseFloat(spd.value) || 1; };
                        pipBtn.onclick = function() { if (document.pictureInPictureElement) document.exitPictureInPicture(); else if (v.requestPictureInPicture) v.requestPictureInPicture().catch(function(){}); };
                        fsBtn.onclick = function() { if (document.fullscreenElement) document.exitFullscreen(); else v.requestFullscreen().catch(function(){}); };
                        v.ondblclick = fsBtn.onclick;
                        root.addEventListener('keydown', function(e) { if (e.key === 'Escape' && !document.fullscreenElement) cleanup(); });

                        loadStream(initialUrl, false);
                        return 'ok';
                    } catch(err) {
                        return 'err:' + err;
                    }
                })();
                """;
            var res = await WebView.CoreWebView2.ExecuteScriptAsync(script);
            return res is not null && res.Contains("ok", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        RemoveStatusOverlay();
        if (WebView is not null)
        {
            _hostContainer.Controls.Remove(WebView);
            WebView.Dispose();
            WebView = null;
        }
    }
}

public sealed record MobileDeviceProfile(
    string Id,
    string DisplayName,
    string UserAgent,
    string Platform,
    string ModelName,
    int Width,
    int Height,
    double DeviceScaleFactor,
    bool IsPhone,
    bool IncludeAndroidClientHints)
{
    public static readonly MobileDeviceProfile AndroidPixel8 = new(
        "pixel8",
        "Android — Google Pixel 8 (412×915)",
        "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.6778.200 Mobile Safari/537.36",
        "Linux armv8l",
        "Pixel 8",
        412,
        915,
        2.625,
        IsPhone: true,
        IncludeAndroidClientHints: true);

    public static readonly MobileDeviceProfile IPhone15Pro = new(
        "iphone15pro",
        "iPhone 15 Pro — iOS 17 Safari (393×852)",
        "Mozilla/5.0 (iPhone; CPU iPhone OS 17_6 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.6 Mobile/15E148 Safari/604.1",
        "iPhone",
        "iPhone",
        393,
        852,
        3.0,
        IsPhone: true,
        IncludeAndroidClientHints: false);

    public static readonly MobileDeviceProfile IPadAir = new(
        "ipadair",
        "iPad Air — Tablet Görünümü (820×1180)",
        "Mozilla/5.0 (iPad; CPU OS 17_6 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.6 Mobile/15E148 Safari/604.1",
        "iPad",
        "iPad",
        820,
        1180,
        2.0,
        IsPhone: false,
        IncludeAndroidClientHints: false);

    public static readonly MobileDeviceProfile[] AllPresets = { AndroidPixel8, IPhone15Pro, IPadAir };
}

using System.Runtime.InteropServices;
using EDBrowser.Services;
using Microsoft.Web.WebView2.WinForms;

namespace EDBrowser.UI;

/// <summary>
/// Clean, ad-free, non-modal Direct Video Stream Player (HLS .m3u8 / IPTV .m3u / MP4 / WebM / MPD).
/// Captures video URLs from the active tab or accepts pasted stream URLs, relays them with
/// the page's Referer via LocalLanCastServer (zero 403/CORS errors), and supports true fullscreen.
/// </summary>
public sealed class DirectStreamPlayerDialog : Form
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly BrowserContext _ctx;
    private readonly ThemePalette _p;
    private readonly Func<Task<(List<string> Streams, string PageUrl, string PageTitle)>> _scanPageCallback;
    private readonly Action<string>? _castToTvCallback;

    private readonly Panel _topBar;
    private readonly ComboBox _streamCombo;
    private readonly TextBox _urlBox;
    private readonly Button _playBtn;
    private readonly Button _scanBtn;
    private readonly Button _copyBtn;
    private readonly Button _castBtn;
    private readonly Button _fsBtn;
    private readonly Label _statusLbl;
    private readonly Panel _videoHost;
    private WebView2? _playerWebView;
    private readonly LocalLanCastServer _localServer = new();

    private readonly List<string> _streams = new();
    private string _currentReferer = string.Empty;
    private string _currentTitle = "Doğrudan Video Oynatıcı";
    private bool _isFs;
    private FormWindowState _preFsState;
    private FormBorderStyle _preFsBorder;

    public DirectStreamPlayerDialog(
        BrowserContext ctx,
        ThemePalette palette,
        IReadOnlyList<string> initialStreams,
        string pageUrl,
        string pageTitle,
        Func<Task<(List<string> Streams, string PageUrl, string PageTitle)>> scanPageCallback,
        Action<string>? castToTvCallback = null,
        bool skipWebViewInit = false)
    {
        _ctx = ctx;
        _p = palette;
        _currentReferer = pageUrl ?? string.Empty;
        _currentTitle = string.IsNullOrWhiteSpace(pageTitle) ? "Doğrudan Video Oynatıcı" : pageTitle;
        _scanPageCallback = scanPageCallback;
        _castToTvCallback = castToTvCallback;

        Text = $"ED Browser — Doğrudan Video Oynatıcı (M3U8 / MP4) • {_currentTitle}";
        Size = new Size(980, 620);
        MinimumSize = new Size(720, 460);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Color.FromArgb(10, 12, 18);
        ForeColor = _p.TextPrimary;
        KeyPreview = true;

        _topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 96,
            BackColor = _p.SurfaceBg,
            Padding = new Padding(12, 8, 12, 6)
        };

        var row1 = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Color.Transparent };
        var lblStreams = new Label
        {
            Text = "Yakalanan Akış:",
            Location = new Point(0, 6),
            Size = new Size(106, 22),
            Font = new Font("Segoe UI", 8.75f, FontStyle.Bold),
            ForeColor = _p.Accent,
            UseMnemonic = false
        };
        _streamCombo = new ComboBox
        {
            Location = new Point(110, 3),
            Size = new Size(560, 26),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = _p.ElevatedBg,
            ForeColor = _p.TextPrimary,
            FlatStyle = FlatStyle.Flat,
            Font = new Font("Segoe UI", 8.75f)
        };
        _streamCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_streamCombo.SelectedIndex >= 0 && _streamCombo.SelectedIndex < _streams.Count)
                _urlBox.Text = _streams[_streamCombo.SelectedIndex];
        };

        _scanBtn = MakeBtn("🔄 Tara", new Point(678, 2), 82, false);
        _scanBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _scanBtn.Click += async (_, _) => await RescanPageAsync();

        _copyBtn = MakeBtn("📋 Kopyala", new Point(766, 2), 92, false);
        _copyBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _copyBtn.Click += (_, _) =>
        {
            var u = _urlBox.Text.Trim();
            if (!string.IsNullOrEmpty(u))
            {
                try { Clipboard.SetText(u); _statusLbl.Text = "Akış adresi panoya kopyalandı (VLC / PotPlayer'da açabilirsin)."; } catch { }
            }
        };

        _fsBtn = MakeBtn("⛶ Tam Ekran", new Point(864, 2), 92, false);
        _fsBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _fsBtn.Click += (_, _) => ToggleFullscreen();

        row1.Controls.AddRange(new Control[] { lblStreams, _streamCombo, _scanBtn, _copyBtn, _fsBtn });

        var row2 = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 0) };
        _urlBox = new TextBox
        {
            Location = new Point(0, 5),
            Size = new Size(670, 24),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = _p.ElevatedBg,
            ForeColor = _p.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 8.75f),
            PlaceholderText = "Doğrudan .m3u8 / .m3u / .mp4 / .webm video adresi yapıştır veya yukarıdan seç..."
        };
        _urlBox.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                _ = PlayCurrentUrlAsync();
            }
        };

        _playBtn = MakeBtn("▶ Reklamsız Oynat", new Point(678, 3), 156, true);
        _playBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _playBtn.Click += async (_, _) => await PlayCurrentUrlAsync();

        _castBtn = MakeBtn("📺 TV'ye Yayınla", new Point(840, 3), 116, false);
        _castBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _castBtn.Click += (_, _) =>
        {
            var u = _urlBox.Text.Trim();
            if (!string.IsNullOrEmpty(u))
                _castToTvCallback?.Invoke(u);
        };

        row2.Controls.AddRange(new Control[] { _urlBox, _playBtn, _castBtn });

        _statusLbl = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 18,
            Font = new Font("Segoe UI", 8f),
            ForeColor = _p.TextMuted,
            Text = "Hazır — Reklamsız, açılır penceresiz doğrudan akış oynatıcı (Space: Duraklat • ←/→: ±10sn • F: Tam Ekran)",
            AutoEllipsis = true,
            UseMnemonic = false
        };

        _topBar.Controls.Add(_statusLbl);
        _topBar.Controls.Add(row2);
        _topBar.Controls.Add(row1);

        _videoHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Black
        };

        Controls.Add(_videoHost);
        Controls.Add(_topBar);

        PopulateStreams(initialStreams);

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F11)
            {
                e.Handled = true;
                ToggleFullscreen();
            }
            else if (e.KeyCode == Keys.Escape && _isFs)
            {
                e.Handled = true;
                SetFullscreen(false);
            }
        };

        if (!skipWebViewInit)
        {
            Shown += async (_, _) =>
            {
                if (_streams.Count > 0)
                    await PlayCurrentUrlAsync();
            };
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try
        {
            int val = _ctx.Settings.Theme == Models.BrowserTheme.Dark ? 1 : 0;
            _ = DwmSetWindowAttribute(Handle, 20, ref val, sizeof(int));
        }
        catch { }
    }

    public void UpdateDetectedStreams(IReadOnlyList<string> streams, string pageUrl, string pageTitle)
    {
        _currentReferer = pageUrl ?? _currentReferer;
        if (!string.IsNullOrWhiteSpace(pageTitle))
        {
            _currentTitle = pageTitle;
            Text = $"ED Browser — Doğrudan Video Oynatıcı (M3U8 / MP4) • {_currentTitle}";
        }
        PopulateStreams(streams);
    }

    private void PopulateStreams(IReadOnlyList<string> incoming)
    {
        _streams.Clear();
        _streamCombo.Items.Clear();
        foreach (var raw in incoming)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            if (_streams.Contains(raw, StringComparer.OrdinalIgnoreCase)) continue;
            _streams.Add(raw);
            var kind = StreamSnifferHelper.ClassifyStreamUrl(raw) ?? "Medya";
            var shortName = raw.Length > 78 ? raw[..78] + "…" : raw;
            _streamCombo.Items.Add($"[{kind}] {shortName}");
        }

        if (_streams.Count > 0)
        {
            _streamCombo.SelectedIndex = 0;
            _urlBox.Text = _streams[0];
            _statusLbl.Text = $"{_streams.Count} video akışı yakalandı — '▶ Reklamsız Oynat' ile doğrudan izle.";
            _statusLbl.ForeColor = _p.Green;
        }
        else
        {
            _streamCombo.Items.Add("— Henüz akış yakalanmadı (sayfada videoyu oynatıp 🔄 Tara tıkla veya URL yapıştır) —");
            _streamCombo.SelectedIndex = 0;
            _statusLbl.Text = "Sayfada videoyu bir kez oynatıp '🔄 Tara'ya basabilir veya doğrudan .m3u8/.mp4 linki yapıştırabilirsin.";
            _statusLbl.ForeColor = _p.TextMuted;
        }
    }

    private async Task RescanPageAsync()
    {
        _statusLbl.Text = "Sayfadaki video akışları taranıyor…";
        _statusLbl.ForeColor = _p.Accent;
        try
        {
            var (list, url, title) = await _scanPageCallback();
            if (IsDisposed) return;
            UpdateDetectedStreams(list, url, title);
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _statusLbl.Text = "Tarama hatası: " + ex.Message;
                _statusLbl.ForeColor = Color.FromArgb(248, 113, 113);
            }
        }
    }

    public async Task PlayCurrentUrlAsync()
    {
        var url = _urlBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            _statusLbl.Text = "Geçerli bir http/https video adresi (.m3u8, .mp4, .webm) seçin veya yapıştırın.";
            _statusLbl.ForeColor = Color.FromArgb(248, 113, 113);
            return;
        }

        try
        {
            _statusLbl.Text = "Akış yerel reklamsız oynatıcıda başlatılıyor…";
            _statusLbl.ForeColor = _p.Accent;

            _localServer.StartOrUpdate(url, _currentReferer, _currentTitle);
            var playerUrl = _localServer.LocalDirectPlayerUrl;

            if (_playerWebView is null)
            {
                var wv = new WebView2
                {
                    Dock = DockStyle.Fill,
                    DefaultBackgroundColor = Color.Black
                };
                _playerWebView = wv;
                _videoHost.Controls.Add(wv);
                var env = await _ctx.GetSharedEnvironmentAsync();
                await wv.EnsureCoreWebView2Async(env);
                if (IsDisposed) return;
                wv.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                wv.CoreWebView2.Settings.IsStatusBarEnabled = false;
                wv.CoreWebView2.NewWindowRequested += (_, e) => e.Handled = true;
                wv.CoreWebView2.ContainsFullScreenElementChanged += (_, _) =>
                {
                    if (!IsDisposed && wv.CoreWebView2 is not null)
                        BeginInvoke(() => SetFullscreen(wv.CoreWebView2.ContainsFullScreenElement));
                };
            }

            _playerWebView.CoreWebView2.Navigate($"{playerUrl}?t={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}");
            var kind = StreamSnifferHelper.ClassifyStreamUrl(url) ?? "Video";
            _statusLbl.Text = $"Oynatılıyor ({kind}) • Reklamsız doğrudan akış aktif (Çift tık / F11: Tam Ekran)";
            _statusLbl.ForeColor = _p.Green;
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _statusLbl.Text = "Oynatma başlatılamadı: " + ex.Message;
                _statusLbl.ForeColor = Color.FromArgb(248, 113, 113);
            }
        }
    }

    private void ToggleFullscreen() => SetFullscreen(!_isFs);

    private void SetFullscreen(bool enter)
    {
        if (enter == _isFs) return;
        _isFs = enter;
        if (_isFs)
        {
            _preFsState = WindowState;
            _preFsBorder = FormBorderStyle;
            _topBar.Visible = false;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Normal;
            WindowState = FormWindowState.Maximized;
        }
        else
        {
            FormBorderStyle = _preFsBorder;
            WindowState = _preFsState;
            _topBar.Visible = true;
            try
            {
                if (_playerWebView?.CoreWebView2?.ContainsFullScreenElement == true)
                    _ = _playerWebView.CoreWebView2.ExecuteScriptAsync("if (document.fullscreenElement) document.exitFullscreen().catch(()=>{});");
            }
            catch { }
        }
    }

    private Button MakeBtn(string text, Point loc, int width, bool primary)
    {
        var b = new Button
        {
            Text = text,
            Location = loc,
            Size = new Size(width, 28),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? _p.Accent : _p.ElevatedBg,
            ForeColor = primary ? Color.FromArgb(10, 14, 24) : _p.TextPrimary,
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderSize = primary ? 0 : 1;
        b.FlatAppearance.BorderColor = _p.Border;
        return b;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try { _localServer.Dispose(); } catch { }
            try { _playerWebView?.Dispose(); } catch { }
        }
        base.Dispose(disposing);
    }
}

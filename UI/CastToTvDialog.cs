using System.Runtime.InteropServices;
using EDBrowser.Services;

namespace EDBrowser.UI;

/// <summary>
/// Lossless TV &amp; Android Cast Dialog:
/// - Lists auto-detected .mp4 / .m3u8 video streams from the active page (or custom URL).
/// - Discovers DLNA / UPnP Smart TVs &amp; Android TVs on the same Wi-Fi network.
/// - Casts original-quality video directly or via zero-reencode Local LAN Relay.
/// - Remote transport controls (Play / Pause / Stop / Volume) + QR Code Local LAN Mini-Player.
/// </summary>
public sealed class CastToTvDialog : Form
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly ThemePalette _p;
    private readonly string _pageTitle;
    private readonly string _pageUrl;
    private readonly LocalLanCastServer _lanServer;
    private readonly Func<Task<byte[]?>>? _captureTabJpegAsync;
    private readonly System.Windows.Forms.Timer _liveMirrorTimer;
    private readonly ComboBox _streamCombo;
    private readonly ComboBox _qualityCombo;
    private readonly TextBox _urlBox;
    private readonly CheckBox _useRelayChk;
    private readonly ListBox _deviceList;
    private readonly Label _statusLbl;
    private readonly ModernButton _scanBtn;
    private readonly ModernButton _castBtn;
    private readonly ModernButton _lanStartBtn;
    private readonly TextBox _lanUrlBox;
    private readonly PictureBox _qrBox;
    private Bitmap? _qrBmp;
    private List<CastDevice> _devices = new();
    private CastDevice? _activeMirrorDevice;
    private bool _mirrorWholeScreen;
    private bool _mirrorTickBusy;
    private bool _allowCloseDispose;

    public bool IsLiveCasting => _activeMirrorDevice is not null || _liveMirrorTimer.Enabled;
    public string ActiveCastDeviceName => _activeMirrorDevice?.FriendlyName ?? "";
    public event Action<bool, string>? CastStateChanged;

    private const string ModeFullScreen = "🖥️ Tüm Bilgisayar Ekranını Yayınla (Masaüstü Yansıtma)";
    private const string ModeActiveTab = "🌐 Açık Tarayıcı Sekmesini Yayınla";

    public CastToTvDialog(
        ThemePalette palette,
        string pageTitle,
        string pageUrl,
        IReadOnlyList<string> detectedStreams,
        LocalLanCastServer sharedLanServer,
        bool autoScanOnShow = true,
        Func<Task<byte[]?>>? captureTabJpegAsync = null)
    {
        _p = palette;
        _pageTitle = string.IsNullOrWhiteSpace(pageTitle) ? "ED Browser Yayını" : pageTitle;
        _pageUrl = pageUrl ?? string.Empty;
        _lanServer = sharedLanServer;
        _captureTabJpegAsync = captureTabJpegAsync;

        _liveMirrorTimer = new System.Windows.Forms.Timer { Interval = 125 };
        _liveMirrorTimer.Tick += async (_, _) => await PushLiveMirrorFrameAsync();

        Text = "TV'ye / Android'e Yayınla — Chromecast · DLNA · Miracast · Yerel Ağ";
        Size = new Size(760, 585);
        MinimumSize = new Size(720, 550);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = true;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = _p.BaseBg;
        ForeColor = _p.TextPrimary;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) HideOrClose(); };
        FormClosing += (_, e) =>
        {
            if (!_allowCloseDispose && IsLiveCasting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
        };

        int pad = 16;
        int fullW = ClientSize.Width - pad * 2;
        int y = 12;

        // ── 1. Source Selection (Full Screen / Active Tab / Detected Video) ───────
        Controls.Add(MakeHeader("1. Yayın Kaynağı (Tüm Ekran · Açık Sekme · Orijinal Kalite Video)", pad, y, fullW));
        y += 22;

        _streamCombo = new ComboBox
        {
            Location = new Point(pad, y),
            Size = new Size(fullW, 26),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = _p.SurfaceBg,
            ForeColor = _p.TextPrimary,
            Font = new Font("Segoe UI", 8.5f),
            FlatStyle = FlatStyle.Flat
        };
        foreach (var u in detectedStreams)
            _streamCombo.Items.Add(u);
        _streamCombo.Items.Add(ModeFullScreen);
        _streamCombo.Items.Add(ModeActiveTab);
        _streamCombo.SelectedIndex = 0;

        _streamCombo.SelectedIndexChanged += (_, _) =>
        {
            var sel = _streamCombo.SelectedItem?.ToString() ?? "";
            _urlBox.Text = sel.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? sel : "";
        };
        Controls.Add(_streamCombo);
        y += 32;

        _urlBox = new TextBox
        {
            Location = new Point(pad, y),
            Size = new Size(fullW, 26),
            BackColor = _p.SurfaceBg,
            ForeColor = _p.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 8.5f),
            PlaceholderText = "İsteğe bağlı: Doğrudan video adresi (.mp4, .m3u8) yapıştır (boşsa yukarıdaki kaynak yayınlanır)…",
            Text = detectedStreams.Count > 0 ? detectedStreams[0] : ""
        };
        Controls.Add(_urlBox);
        y += 32;

        _useRelayChk = new CheckBox
        {
            Location = new Point(pad, y + 2),
            Size = new Size(fullW - 216, 22),
            Text = "Yerel Ağ Köprüsü (LAN Relay) kullan",
            Checked = true,
            ForeColor = _p.TextSecondary,
            Font = new Font("Segoe UI", 8.25f)
        };
        _qualityCombo = new ComboBox
        {
            Location = new Point(pad + fullW - 210, y),
            Size = new Size(210, 24),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = _p.SurfaceBg,
            ForeColor = _p.Accent,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            FlatStyle = FlatStyle.Flat
        };
        _qualityCombo.Items.AddRange(new object[]
        {
            "Kalite: Ultra Net (1080p • %94)",
            "Kalite: Orijinal Ekran (%96)",
            "Kalite: Akıcı (720p • %80)"
        });
        _qualityCombo.SelectedIndex = 0;
        Controls.AddRange(new Control[] { _useRelayChk, _qualityCombo });
        y += 30;

        // ── 2. Left: Chromecast + DLNA Smart TVs | Right: QR LAN Mini-Player ──────
        int leftW = 436;
        int rightX = pad + leftW + 16;
        int rightW = fullW - leftW - 16;

        Controls.Add(MakeHeader("2. Aynı Ağdaki Chromecast / Android TV / DLNA", pad, y, leftW));
        Controls.Add(MakeHeader("3. Android Telefon / TV Tarayıcısı (QR)", rightX, y, rightW));
        y += 24;

        _deviceList = new ListBox
        {
            Location = new Point(pad, y),
            Size = new Size(leftW, 174),
            BackColor = _p.SurfaceBg,
            ForeColor = _p.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 9f),
            ItemHeight = 24
        };
        _deviceList.Items.Add("Ağdaki Chromecast / Android TV / DLNA cihazları taranıyor…");
        Controls.Add(_deviceList);

        _scanBtn = new ModernButton
        {
            Text = "↻ Ağı Tara",
            Location = new Point(pad, y + 182),
            Size = new Size(106, 32)
        };
        _scanBtn.ApplyTheme(_p);
        _scanBtn.Click += async (_, _) => await ScanDevicesAsync();

        _castBtn = new ModernButton
        {
            Text = "▶ TV'ye Yayınla (Orijinal Kalite)",
            Location = new Point(pad + 114, y + 182),
            Size = new Size(leftW - 114, 32),
            Primary = true
        };
        _castBtn.ApplyTheme(_p);
        _castBtn.Click += async (_, _) => await CastToSelectedDeviceAsync();

        // Transport Remote Bar (properly sized so zero text truncation!)
        int ry = y + 222;
        var playBtn = MakeRemoteBtn("▶ Oynat", pad, ry, 92, async () => await SendRemoteAsync("Play"));
        var pauseBtn = MakeRemoteBtn("⏸ Duraklat", pad + 98, ry, 110, async () => await SendRemoteAsync("Pause"));
        var stopBtn = MakeRemoteBtn("⏹ Durdur", pad + 214, ry, 98, async () => await SendRemoteAsync("Stop"));
        var volDownBtn = MakeRemoteBtn("🔉 -", pad + 318, ry, 54, async () => await SendVolumeAsync(35));
        var volUpBtn = MakeRemoteBtn("🔊 +", pad + 378, ry, 58, async () => await SendVolumeAsync(80));
        Controls.AddRange(new Control[] { _scanBtn, _castBtn, playBtn, pauseBtn, stopBtn, volDownBtn, volUpBtn });

        var miracastBtn = new ModernButton
        {
            Text = "📺 Miracast / Kablosuz Ekran Yansıtma (Windows Win+K)",
            Location = new Point(pad, ry + 38),
            Size = new Size(leftW, 30)
        };
        miracastBtn.ApplyTheme(_p);
        miracastBtn.Click += (_, _) =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings-connectabledevices:devicediscovery") { UseShellExecute = true });
                _statusLbl.ForeColor = _p.Accent;
                _statusLbl.Text = "Windows Kablosuz Ekran (Miracast / Smart View) paneli açıldı.";
            }
            catch
            {
                _statusLbl.ForeColor = _p.TextMuted;
                _statusLbl.Text = "Miracast için klavyeden Win + K tuşlarına basabilirsin.";
            }
        };
        Controls.Add(miracastBtn);

        // Right Column: Local LAN QR Mini-Player
        _qrBox = new PictureBox
        {
            Location = new Point(rightX + (rightW - 176) / 2, y),
            Size = new Size(176, 176),
            SizeMode = PictureBoxSizeMode.Zoom,
            BackColor = _p.SurfaceBg,
            BorderStyle = BorderStyle.FixedSingle
        };
        Controls.Add(_qrBox);

        _lanUrlBox = new TextBox
        {
            Location = new Point(rightX, y + 184),
            Size = new Size(rightW, 24),
            ReadOnly = true,
            BackColor = _p.SurfaceBg,
            ForeColor = _p.Accent,
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Segoe UI", 8.25f),
            Text = "Yayın başlatılmadı"
        };
        Controls.Add(_lanUrlBox);

        _lanStartBtn = new ModernButton
        {
            Text = "Yerel Ağ Yayını & QR Oluştur",
            Location = new Point(rightX, y + 216),
            Size = new Size(rightW, 32)
        };
        _lanStartBtn.ApplyTheme(_p);
        _lanStartBtn.Click += async (_, _) => await StartLanMiniPlayerAsync();
        Controls.Add(_lanStartBtn);

        var tipLbl = new Label
        {
            Location = new Point(rightX, y + 252),
            Size = new Size(rightW, 38),
            Text = "Aynı Wi-Fi'deki Android telefon veya TV tarayıcısından QR'ı okutup orijinal kalitede izle.",
            ForeColor = _p.TextMuted,
            Font = new Font("Segoe UI", 7.5f),
            UseMnemonic = false
        };
        Controls.Add(tipLbl);

        // Status bar at bottom
        _statusLbl = new Label
        {
            Location = new Point(pad, ClientSize.Height - 36),
            Size = new Size(fullW, 24),
            Text = "Hazır • TV'de DLNA / UPnP (veya Android TV'de VLC / Kodi / BubbleUPnP) açıksa otomatik bulunur.",
            ForeColor = _p.TextSecondary,
            Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            UseMnemonic = false
        };
        Controls.Add(_statusLbl);

        if (autoScanOnShow)
        {
            Shown += async (_, _) =>
            {
                await StartLanMiniPlayerAsync();
                await ScanDevicesAsync();
            };
        }
    }

    private Label MakeHeader(string text, int x, int y, int w) => new()
    {
        Text = text,
        Location = new Point(x, y),
        Size = new Size(w, 20),
        Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
        ForeColor = _p.Accent,
        UseMnemonic = false
    };

    private ModernButton MakeRemoteBtn(string text, int x, int y, int w, Func<Task> onClick)
    {
        var b = new ModernButton
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(w, 30)
        };
        b.ApplyTheme(_p);
        b.Click += async (_, _) => await onClick();
        return b;
    }

    private async Task ScanDevicesAsync()
    {
        if (IsDisposed) return;
        _scanBtn.Enabled = false;
        _statusLbl.ForeColor = _p.Accent;
        _statusLbl.Text = "Aynı ağdaki TV / Android TV cihazları (SSDP / UPnP) taranıyor…";
        try
        {
            var found = await MediaCastService.DiscoverDevicesAsync(2600);
            if (IsDisposed) return;
            _devices = found;
            _deviceList.Items.Clear();
            if (found.Count == 0)
            {
                _deviceList.Items.Add("DLNA / UPnP cihazı bulunamadı (Sağdaki QR ile Android TV/Telefona yayınlayabilirsin)");
                _statusLbl.ForeColor = _p.TextMuted;
                _statusLbl.Text = "DLNA cihazı bulunamadı • TV'de DLNA açık olduğundan emin ol veya sağdaki Yerel Ağ QR'ını kullan.";
            }
            else
            {
                foreach (var d in found)
                    _deviceList.Items.Add(d.DisplayLabel);
                _deviceList.SelectedIndex = 0;
                _statusLbl.ForeColor = _p.Green;
                _statusLbl.Text = $"{found.Count} TV / Medya alıcısı bulundu — seçip 'TV'ye Yayınla'ya tıkla.";
            }
        }
        finally
        {
            if (!IsDisposed) _scanBtn.Enabled = true;
        }
    }

    private (int MaxWidth, long JpegQuality) GetSelectedQualitySpec() =>
        _qualityCombo.SelectedIndex switch
        {
            1 => (3840, 96L), // Native full resolution, near-lossless
            2 => (1280, 80L), // Fast 720p for weak Wi-Fi
            _ => (1920, 94L)  // Default: razor-sharp 1080p HD
        };

    private static byte[]? CapturePrimaryScreenJpeg(int maxWidth, long jpegQuality)
    {
        try
        {
            var bounds = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
            using var rawBmp = new Bitmap(bounds.Width, bounds.Height);
            using (var g = Graphics.FromImage(rawBmp))
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);

            Bitmap outBmp = rawBmp;
            Bitmap? scaledBmp = null;
            if (bounds.Width > maxWidth)
            {
                int tw = maxWidth;
                int th = (int)Math.Round(bounds.Height * ((double)maxWidth / bounds.Width));
                scaledBmp = new Bitmap(tw, th);
                using var sg = Graphics.FromImage(scaledBmp);
                sg.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                sg.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                sg.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                sg.DrawImage(rawBmp, 0, 0, tw, th);
                outBmp = scaledBmp;
            }

            try
            {
                using var ms = new MemoryStream();
                var jpgCodec = System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders()
                    .FirstOrDefault(c => c.FormatID == System.Drawing.Imaging.ImageFormat.Jpeg.Guid);
                if (jpgCodec is not null)
                {
                    using var ep = new System.Drawing.Imaging.EncoderParameters(1);
                    ep.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, jpegQuality);
                    outBmp.Save(ms, jpgCodec, ep);
                }
                else
                {
                    outBmp.Save(ms, System.Drawing.Imaging.ImageFormat.Jpeg);
                }
                return ms.ToArray();
            }
            finally
            {
                scaledBmp?.Dispose();
            }
        }
        catch
        {
            return null;
        }
    }

    private async Task<byte[]?> CaptureSelectedFrameAsync(bool wholeScreen)
    {
        if (!wholeScreen && _captureTabJpegAsync is not null)
        {
            var tabBytes = await _captureTabJpegAsync();
            if (tabBytes is { Length: > 0 })
                return tabBytes;
        }
        var (maxW, q) = GetSelectedQualitySpec();
        return await Task.Run(() => CapturePrimaryScreenJpeg(maxW, q));
    }

    private async Task PushLiveMirrorFrameAsync()
    {
        if (_mirrorTickBusy || IsDisposed) return;
        _mirrorTickBusy = true;
        try
        {
            var frame = await CaptureSelectedFrameAsync(_mirrorWholeScreen);
            if (frame is null || IsDisposed) return;
            // Only updates the in-memory frame buffer pushed over the single continuous /mjpeg stream (ZERO reload / ZERO blink!)
            _lanServer.UpdateTabFrame(frame, _mirrorWholeScreen ? "ED Browser — Tüm Ekran" : _pageTitle);
        }
        catch { }
        finally
        {
            _mirrorTickBusy = false;
        }
    }

    private async Task StartLanMiniPlayerAsync()
    {
        var mediaUrl = _urlBox.Text.Trim();
        var selectedMode = _streamCombo.SelectedItem?.ToString() ?? "";

        if (!string.IsNullOrWhiteSpace(mediaUrl) && mediaUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            _liveMirrorTimer.Stop();
            _activeMirrorDevice = null;
            _lanServer.StartOrUpdate(mediaUrl, _pageUrl, _pageTitle);
        }
        else
        {
            _mirrorWholeScreen = selectedMode != ModeActiveTab;
            var frame = await CaptureSelectedFrameAsync(_mirrorWholeScreen);
            if (IsDisposed) return;
            if (frame is not null)
            {
                _lanServer.StartOrUpdate("", _pageUrl, _mirrorWholeScreen ? "ED Browser — Tüm Ekran" : _pageTitle);
                _lanServer.UpdateTabFrame(frame, _mirrorWholeScreen ? "ED Browser — Tüm Ekran" : _pageTitle);
                _liveMirrorTimer.Start();
            }
        }

        _lanUrlBox.Text = _lanServer.LanPlayerUrl;
        _qrBmp?.Dispose();
        _qrBmp = QrCodeGenerator.RenderBitmap(_lanServer.LanPlayerUrl, pixelsPerModule: 5, quietZoneModules: 3);
        _qrBox.Image = _qrBmp;

        _statusLbl.ForeColor = _p.Green;
        _statusLbl.Text = $"Yerel ağ yayını hazır: {_lanServer.LanPlayerUrl}";
    }

    private async Task CastToSelectedDeviceAsync()
    {
        if (_deviceList.SelectedIndex < 0 || _deviceList.SelectedIndex >= _devices.Count)
        {
            _statusLbl.ForeColor = _p.Red;
            _statusLbl.Text = "Listeden bir TV seçin (ör. [Chromecast] Android TV) veya sağdaki QR'ı kullanın.";
            return;
        }

        var dev = _devices[_deviceList.SelectedIndex];
        var mediaUrl = _urlBox.Text.Trim();
        var selectedMode = _streamCombo.SelectedItem?.ToString() ?? "";

        _castBtn.Enabled = false;
        try
        {
            string targetUrl;
            bool isScreenMirror = string.IsNullOrWhiteSpace(mediaUrl) || !mediaUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase);

            if (isScreenMirror)
            {
                _mirrorWholeScreen = selectedMode != ModeActiveTab;
                _statusLbl.ForeColor = _p.Accent;
                _statusLbl.Text = _mirrorWholeScreen
                    ? $"Tüm ekran yakalanıp gönderiliyor → {dev.FriendlyName}…"
                    : $"Açık sekme yakalanıp gönderiliyor → {dev.FriendlyName}…";

                var frame = await CaptureSelectedFrameAsync(_mirrorWholeScreen);
                if (IsDisposed) return;
                if (frame is null || frame.Length == 0)
                {
                    _statusLbl.ForeColor = _p.Red;
                    _statusLbl.Text = "Ekran görüntüsü alınamadı.";
                    return;
                }

                _lanServer.StartOrUpdate("", _pageUrl, _mirrorWholeScreen ? "ED Browser — Tüm Ekran" : _pageTitle);
                _lanServer.UpdateTabFrame(frame, _mirrorWholeScreen ? "ED Browser — Tüm Ekran" : _pageTitle);
                _lanUrlBox.Text = _lanServer.LanPlayerUrl;
                // Chromecast renders continuous zero-blink MJPEG in a single LOAD; DLNA TVs render single /tab.jpg cleanly
                targetUrl = dev.Protocol == CastProtocol.Chromecast ? _lanServer.LanMjpegUrl : _lanServer.LanTabImageUrl;
                _activeMirrorDevice = dev;
            }
            else
            {
                _liveMirrorTimer.Stop();
                _activeMirrorDevice = null;
                targetUrl = mediaUrl;
                if (_useRelayChk.Checked)
                {
                    _lanServer.StartOrUpdate(mediaUrl, _pageUrl, _pageTitle);
                    targetUrl = _lanServer.LanStreamUrl;
                    _lanUrlBox.Text = _lanServer.LanPlayerUrl;
                }
                _statusLbl.ForeColor = _p.Accent;
                _statusLbl.Text = $"Orijinal kalite video gönderiliyor → {dev.FriendlyName}…";
            }

            var (ok, msg) = await MediaCastService.CastUrlToDeviceAsync(dev, targetUrl, _pageTitle);
            if (IsDisposed) return;
            _statusLbl.ForeColor = ok ? _p.Green : _p.Red;
            _statusLbl.Text = ok && isScreenMirror
                ? $"Canlı ekran yayını aktif → {dev.FriendlyName} (Durdurmak için 'Durdur'a tıkla)"
                : msg;

            if (ok && isScreenMirror)
            {
                _liveMirrorTimer.Start();
                CastStateChanged?.Invoke(true, dev.FriendlyName);
                // Auto-hide dialog so it never blocks the browser or appears in the cast screen!
                Hide();
            }
            else if (ok)
            {
                CastStateChanged?.Invoke(true, dev.FriendlyName);
                Hide();
            }
            else
            {
                _activeMirrorDevice = null;
            }
        }
        finally
        {
            if (!IsDisposed) _castBtn.Enabled = true;
        }
    }

    public async Task StopActiveCastAsync()
    {
        await SendRemoteAsync("Stop");
    }

    public void ForceCloseAndDispose()
    {
        _allowCloseDispose = true;
        _liveMirrorTimer.Stop();
        _activeMirrorDevice = null;
        if (!IsDisposed) Close();
    }

    private void HideOrClose()
    {
        if (IsLiveCasting) Hide();
        else Close();
    }

    private async Task SendRemoteAsync(string action)
    {
        if (action == "Stop")
        {
            _liveMirrorTimer.Stop();
            var stopDev = _activeMirrorDevice;
            _activeMirrorDevice = null;
            CastStateChanged?.Invoke(false, "");
            if (stopDev is not null)
                _ = await MediaCastService.SendTransportCommandAsync(stopDev, "Stop");
            if (!IsDisposed)
            {
                _statusLbl.ForeColor = _p.Green;
                _statusLbl.Text = "Yayın durduruldu.";
            }
            return;
        }
        if (_deviceList.SelectedIndex < 0 || _deviceList.SelectedIndex >= _devices.Count) return;
        var dev = _devices[_deviceList.SelectedIndex];
        bool ok = await MediaCastService.SendTransportCommandAsync(dev, action);
        if (!IsDisposed)
        {
            _statusLbl.ForeColor = ok ? _p.Green : _p.Red;
            _statusLbl.Text = ok ? $"{dev.FriendlyName}: {action} komutu gönderildi." : "TV komuta yanıt vermedi.";
        }
    }

    private async Task SendVolumeAsync(int vol)
    {
        if (_deviceList.SelectedIndex < 0 || _deviceList.SelectedIndex >= _devices.Count) return;
        var dev = _devices[_deviceList.SelectedIndex];
        bool ok = await MediaCastService.SetVolumeAsync(dev, vol);
        if (!IsDisposed)
        {
            _statusLbl.ForeColor = ok ? _p.Green : _p.TextMuted;
            _statusLbl.Text = ok ? $"{dev.FriendlyName}: Ses %{vol} ayarlandı." : "Bu TV uzaktan ses kontrolünü desteklemiyor.";
        }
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
        {
            _liveMirrorTimer.Stop();
            _liveMirrorTimer.Dispose();
            _qrBmp?.Dispose();
        }
        base.Dispose(disposing);
    }
}

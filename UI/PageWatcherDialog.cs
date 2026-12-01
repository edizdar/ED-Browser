using System.Runtime.InteropServices;
using EDBrowser.Services;

namespace EDBrowser.UI;

/// <summary>
/// Page Change Watcher manager dialog (Fiyat / Duyuru / İçerik Değişiklik Takipçisi).
/// </summary>
public sealed class PageWatcherDialog : Form
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private readonly PageWatcherService _watcher;
    private readonly ThemePalette _p;
    private readonly string _currentTitle;
    private readonly string _currentUrl;
    private readonly Action<string> _openUrl;
    private readonly ListView _listView;
    private readonly Label _statusLbl;

    public PageWatcherDialog(
        PageWatcherService watcher,
        ThemePalette palette,
        string currentTitle,
        string currentUrl,
        Action<string> openUrl)
    {
        _watcher = watcher;
        _p = palette;
        _currentTitle = currentTitle;
        _currentUrl = currentUrl;
        _openUrl = openUrl;

        Text = "Sayfa Değişiklik Takipçisi (Fiyat & Duyuru İzleyici)";
        Size = new Size(740, 440);
        MinimumSize = new Size(640, 360);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = _p.BaseBg;
        ForeColor = _p.TextPrimary;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };

        var topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 52,
            BackColor = _p.SurfaceBg,
            Padding = new Padding(12, 10, 12, 10)
        };

        var addCurrentBtn = new ModernButton
        {
            Text = "+ Mevcut Sayfayı Takibe Al",
            Location = new Point(12, 10),
            Size = new Size(200, 32),
            Primary = true,
            Enabled = !string.IsNullOrWhiteSpace(_currentUrl) && _currentUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
        };
        addCurrentBtn.ApplyTheme(_p);
        addCurrentBtn.Click += async (_, _) =>
        {
            var item = _watcher.AddOrUpdate(_currentTitle, _currentUrl, 15);
            _statusLbl.Text = "İlk anlık görüntü alınıyor…";
            await _watcher.CheckItemAsync(item);
            if (!IsDisposed)
            {
                _statusLbl.Text = $"Takibe alındı: {item.Title} (15 dakikada bir otomatik kontrol)";
                RefreshList();
            }
        };

        var checkNowBtn = new ModernButton
        {
            Text = "Şimdi Kontrol Et",
            Location = new Point(220, 10),
            Size = new Size(134, 32)
        };
        checkNowBtn.ApplyTheme(_p);
        checkNowBtn.Click += async (_, _) =>
        {
            checkNowBtn.Enabled = false;
            _statusLbl.Text = "Takip edilen sayfalar kontrol ediliyor…";
            int changed = 0;
            foreach (var it in _watcher.GetSnapshot())
            {
                if (await _watcher.CheckItemAsync(it))
                    changed++;
            }
            if (!IsDisposed)
            {
                checkNowBtn.Enabled = true;
                _statusLbl.Text = changed > 0 ? $"{changed} sayfada yeni değişiklik tespit edildi!" : "Tüm sayfalar güncel.";
                RefreshList();
            }
        };

        var openBtn = new ModernButton
        {
            Text = "Sayfayı Aç",
            Location = new Point(362, 10),
            Size = new Size(100, 32)
        };
        openBtn.ApplyTheme(_p);
        openBtn.Click += (_, _) => OpenSelected();

        var delBtn = new ModernButton
        {
            Text = "Takipten Çıkar",
            Location = new Point(470, 10),
            Size = new Size(124, 32)
        };
        delBtn.ApplyTheme(_p);
        delBtn.Click += (_, _) =>
        {
            if (_listView.SelectedItems.Count == 0) return;
            var it = (WatchedPageItem)_listView.SelectedItems[0].Tag!;
            _watcher.Remove(it.Id);
            RefreshList();
        };

        topBar.Controls.AddRange(new Control[] { addCurrentBtn, checkNowBtn, openBtn, delBtn });

        _listView = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            BackColor = _p.BaseBg,
            ForeColor = _p.TextPrimary,
            BorderStyle = BorderStyle.None,
            Font = new Font("Segoe UI", 9f)
        };
        _listView.Columns.Add("Sayfa Başlığı", 210);
        _listView.Columns.Add("Durum", 125);
        _listView.Columns.Add("Son Kontrol", 130);
        _listView.Columns.Add("Adres (URL)", 240);
        _listView.DoubleClick += (_, _) => OpenSelected();

        var bottomBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 32,
            BackColor = _p.SurfaceBg,
            Padding = new Padding(12, 0, 12, 0)
        };
        _statusLbl = new Label
        {
            Dock = DockStyle.Fill,
            Text = "Ürün fiyatları, duyuru sayfaları veya sınav sonuçları değiştiğinde otomatik bildirim alırsın.",
            ForeColor = _p.TextSecondary,
            Font = new Font("Segoe UI", 8.25f),
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false
        };
        bottomBar.Controls.Add(_statusLbl);

        Controls.Add(_listView);
        Controls.Add(topBar);
        Controls.Add(bottomBar);

        RefreshList();
    }

    private void OpenSelected()
    {
        if (_listView.SelectedItems.Count == 0) return;
        var it = (WatchedPageItem)_listView.SelectedItems[0].Tag!;
        _watcher.MarkRead(it.Id);
        _openUrl(it.Url);
        Close();
    }

    private void RefreshList()
    {
        _listView.Items.Clear();
        foreach (var it in _watcher.GetSnapshot())
        {
            var status = it.HasUnreadChange
                ? "● Değişiklik Var!"
                : (it.LastCheckedUtc == DateTime.MinValue ? "Bekleniyor" : "✓ Güncel");
            var checkedStr = it.LastCheckedUtc == DateTime.MinValue
                ? "—"
                : it.LastCheckedUtc.ToLocalTime().ToString("dd.MM HH:mm");

            var lvi = new ListViewItem(it.Title) { Tag = it };
            lvi.SubItems.Add(status);
            lvi.SubItems.Add(checkedStr);
            lvi.SubItems.Add(it.Url);
            if (it.HasUnreadChange)
                lvi.ForeColor = _p.Green;
            _listView.Items.Add(lvi);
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
}

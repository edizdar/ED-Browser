using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using EDBrowser.Models;
using EDBrowser.Services;

namespace EDBrowser.UI;

/// <summary>
/// Draggable, scrollable, custom-drawn folder/overflow popup for the Bookmarks Bar.
/// Supports reordering items directly inside the folder via mouse-capture drag-and-drop,
/// dropping items into nested subfolders, cascading child popups, and dragging items out
/// directly onto the Bookmark Bar.
/// </summary>
public sealed class BookmarkFolderPopup : Form
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private const int CS_DROPSHADOW = 0x00020000;
    private const int VK_LBUTTON = 0x01;
    private const int VK_RBUTTON = 0x02;
    private const int PopupWidthDip = 268;
    private const int RowHeightDip = 30;
    private const int HeaderHeightDip = 28;
    private const int PadDip = 6;

    private readonly Form _ownerForm;
    private readonly List<BookmarkItem> _items;
    private readonly string _title;
    private readonly ThemePalette _p;
    private readonly BookmarkBarControl? _barControl;
    private readonly Func<string, Image?>? _faviconResolver;
    private readonly Action<string> _onNavigate;
    private readonly Action<string> _onOpenNewTab;
    private readonly Action<BookmarkItem> _onEditItem;
    private readonly Action<BookmarkItem> _onMoveToRoot;
    private readonly Action<BookmarkItem> _onUnpackFolder;
    private readonly Action _onMutated;
    private readonly Rectangle _anchorScreenRect;
    private readonly BookmarkFolderPopup? _parentPopup;
    private readonly System.Windows.Forms.Timer? _outsideTimer;

    private BookmarkFolderPopup? _childPopup;
    private int _hoverIdx = -1;
    private int _pressIdx = -1;
    private Point _pressPt;
    private bool _dragging;
    private bool _dragOverExternalBar;
    private Point _dragCursorClient;
    private int _dropIntoFolderIdx = -1;
    private int _insertSlot = -1;
    private int _scrollY;
    private bool _contextMenuOpen;
    private bool _closing;

    public bool IsDragging => _dragging || (_childPopup?.IsDragging ?? false);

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

    public BookmarkFolderPopup(
        Form ownerForm,
        List<BookmarkItem> items,
        string title,
        ThemePalette palette,
        Point anchorScreenPos,
        Rectangle anchorScreenRect,
        BookmarkBarControl? barControl,
        Func<string, Image?>? faviconResolver,
        Action<string> onNavigate,
        Action<string> onOpenNewTab,
        Action<BookmarkItem> onEditItem,
        Action<BookmarkItem> onMoveToRoot,
        Action<BookmarkItem> onUnpackFolder,
        Action onMutated,
        BookmarkFolderPopup? parentPopup = null,
        bool enableOutsideDismiss = true)
    {
        _ownerForm = ownerForm;
        _items = items;
        _title = title;
        _p = palette;
        _anchorScreenRect = anchorScreenRect;
        _barControl = barControl;
        _faviconResolver = faviconResolver;
        _onNavigate = onNavigate;
        _onOpenNewTab = onOpenNewTab;
        _onEditItem = onEditItem;
        _onMoveToRoot = onMoveToRoot;
        _onUnpackFolder = onUnpackFolder;
        _onMutated = onMutated;
        _parentPopup = parentPopup;

        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = _p.SurfaceBg;
        ForeColor = _p.TextPrimary;
        Font = new Font("Segoe UI", 8.75f);
        KeyPreview = true;

        RecalcWindowBounds(anchorScreenPos);

        if (_parentPopup is null && enableOutsideDismiss)
        {
            _outsideTimer = new System.Windows.Forms.Timer { Interval = 75 };
            _outsideTimer.Tick += OnOutsideCheckTick;
            Shown += (_, _) => _outsideTimer.Start();
        }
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
            GetRootPopup().CloseTree();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private BookmarkFolderPopup GetRootPopup()
    {
        var cur = this;
        while (cur._parentPopup is not null)
            cur = cur._parentPopup;
        return cur;
    }

    private float Sc() => GraphicsExt.DpiScale(this);
    private int RowH() => (int)Math.Round(RowHeightDip * Sc());
    private int HeaderH() => (int)Math.Round(HeaderHeightDip * Sc());
    private int Pad() => (int)Math.Round(PadDip * Sc());
    private int ContentTop() => HeaderH() + Pad();

    private void RecalcWindowBounds(Point? explicitScreenPos = null)
    {
        float sc = Sc();
        int w = (int)Math.Round(PopupWidthDip * sc);
        int rowH = RowH();
        int hdrH = HeaderH();
        int pad = Pad();
        int itemCount = Math.Max(1, _items.Count);
        int contentH = hdrH + pad * 2 + itemCount * rowH;

        var wa = Screen.FromPoint(explicitScreenPos ?? Location).WorkingArea;
        int maxH = Math.Min((int)Math.Round(520 * sc), Math.Max(220, wa.Height - 48));
        int h = Math.Min(contentH, maxH);

        if (explicitScreenPos.HasValue)
        {
            int x = Math.Clamp(explicitScreenPos.Value.X, wa.Left + 6, wa.Right - w - 6);
            int y = explicitScreenPos.Value.Y + h <= wa.Bottom - 6
                ? explicitScreenPos.Value.Y
                : Math.Max(wa.Top + 6, wa.Bottom - h - 6);
            Bounds = new Rectangle(x, y, w, h);
        }
        else
        {
            Size = new Size(w, h);
        }

        ClampScroll();
    }

    private int MaxScrollY()
    {
        int viewportH = Height - ContentTop() - Pad();
        int totalH = _items.Count * RowH();
        return Math.Max(0, totalH - viewportH);
    }

    private void ClampScroll()
    {
        _scrollY = Math.Clamp(_scrollY, 0, MaxScrollY());
    }

    private int HitTestRow(Point clientPt)
    {
        if (clientPt.Y < ContentTop() || clientPt.Y >= Height - Pad())
            return -1;
        int idx = (clientPt.Y - ContentTop() + _scrollY) / RowH();
        return (idx >= 0 && idx < _items.Count) ? idx : -1;
    }

    private Rectangle GetRowClientRect(int idx)
    {
        int pad = Pad();
        int y = ContentTop() + idx * RowH() - _scrollY;
        return new Rectangle(pad, y, Width - pad * 2 - (MaxScrollY() > 0 ? 7 : 0), RowH());
    }

    public bool ContainsScreenPointRecursive(Point screenPt)
    {
        if (_closing || IsDisposed || !Visible) return false;
        var b = Bounds;
        b.Inflate(4, 4);
        if (b.Contains(screenPt)) return true;
        return _childPopup is not null && _childPopup.ContainsScreenPointRecursive(screenPt);
    }

    public void CloseTree()
    {
        if (_closing) return;
        _closing = true;
        _outsideTimer?.Stop();
        _barControl?.ClearExternalDropPreview();
        CloseChildPopup();
        if (!IsDisposed) Close();
    }

    private void CloseChildPopup()
    {
        if (_childPopup is not null)
        {
            var ch = _childPopup;
            _childPopup = null;
            ch.CloseTree();
        }
    }

    private void OnOutsideCheckTick(object? sender, EventArgs e)
    {
        if (_closing || IsDisposed || !Visible || IsDragging || _contextMenuOpen) return;
        bool lDown = (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
        bool rDown = (GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0;
        if (!lDown && !rDown) return;

        var pt = Cursor.Position;
        if (ContainsScreenPointRecursive(pt)) return;
        var anchor = _anchorScreenRect;
        anchor.Inflate(3, 3);
        if (!anchor.IsEmpty && anchor.Contains(pt)) return;

        CloseTree();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (MaxScrollY() > 0)
        {
            _scrollY -= Math.Sign(e.Delta) * RowH() * 2;
            ClampScroll();
            Invalidate();
        }
        base.OnMouseWheel(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressIdx = HitTestRow(e.Location);
            _pressPt = e.Location;
            _dragging = false;
            _dragOverExternalBar = false;
            _dropIntoFolderIdx = -1;
            _insertSlot = -1;
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_pressIdx >= 0 && _pressIdx < _items.Count && (Control.MouseButtons & MouseButtons.Left) == MouseButtons.Left)
        {
            if (!_dragging && (Math.Abs(e.X - _pressPt.X) >= 5 || Math.Abs(e.Y - _pressPt.Y) >= 5))
            {
                CloseChildPopup();
                _dragging = true;
                Capture = true;
                Cursor = Cursors.SizeAll;
            }

            if (_dragging)
            {
                _dragCursorClient = e.Location;
                var dragged = _items[_pressIdx];
                var screenPt = PointToScreen(e.Location);

                if (_barControl is not null && !ClientRectangle.Contains(e.Location) && _barControl.UpdateExternalDropPreview(screenPt, dragged))
                {
                    _dragOverExternalBar = true;
                    _dropIntoFolderIdx = -1;
                    _insertSlot = -1;
                }
                else
                {
                    _dragOverExternalBar = false;
                    _barControl?.ClearExternalDropPreview();

                    // Auto-scroll gently near top/bottom edge while dragging inside
                    if (MaxScrollY() > 0)
                    {
                        if (e.Y < ContentTop() + 14) _scrollY -= 6;
                        else if (e.Y > Height - Pad() - 14) _scrollY += 6;
                        ClampScroll();
                    }

                    UpdateInternalDropTarget(e.Location, dragged);
                }

                Invalidate();
                return;
            }
        }

        int newHover = HitTestRow(e.Location);
        if (newHover != _hoverIdx)
        {
            _hoverIdx = newHover;
            Cursor = newHover >= 0 ? Cursors.Hand : Cursors.Default;
            Invalidate();

            if (newHover >= 0 && _items[newHover].IsFolder)
                OpenSubfolderPopup(newHover);
            else if (newHover >= 0)
                CloseChildPopup();
        }

        base.OnMouseMove(e);
    }

    private void UpdateInternalDropTarget(Point clientPt, BookmarkItem dragged)
    {
        _dropIntoFolderIdx = -1;
        _insertSlot = -1;

        for (int j = 0; j < _items.Count; j++)
        {
            if (j == _pressIdx) continue;
            var target = _items[j];
            if (!target.IsFolder) continue;
            if (dragged.IsFolder && (dragged.Id == target.Id || SidePanelHost.IsDescendant(dragged, target.Id)))
                continue;

            var r = GetRowClientRect(j);
            var middleZone = new Rectangle(r.X, r.Y + (int)(r.Height * 0.22), r.Width, (int)(r.Height * 0.56));
            if (middleZone.Contains(clientPt))
            {
                _dropIntoFolderIdx = j;
                return;
            }
        }

        int slot = _items.Count;
        for (int i = 0; i < _items.Count; i++)
        {
            var r = GetRowClientRect(i);
            int midY = r.Y + r.Height / 2;
            if (clientPt.Y < midY)
            {
                slot = i;
                break;
            }
        }
        _insertSlot = slot;
    }

    private bool CommitInternalDrop(int fromIndex, int dropIntoFolderIdx, int insertSlot)
    {
        if (fromIndex < 0 || fromIndex >= _items.Count) return false;
        var dragged = _items[fromIndex];

        if (dropIntoFolderIdx >= 0 && dropIntoFolderIdx < _items.Count && dropIntoFolderIdx != fromIndex)
        {
            var folder = _items[dropIntoFolderIdx];
            if (folder.IsFolder && !(dragged.IsFolder && (dragged.Id == folder.Id || SidePanelHost.IsDescendant(dragged, folder.Id))))
            {
                _items.RemoveAt(fromIndex);
                folder.Children.Add(dragged);
                RecalcWindowBounds();
                Invalidate();
                _onMutated();
                return true;
            }
        }

        if (insertSlot >= 0)
        {
            int targetIdx = Math.Clamp(insertSlot, 0, _items.Count);
            if (targetIdx == fromIndex || targetIdx == fromIndex + 1) return false;

            _items.RemoveAt(fromIndex);
            if (targetIdx > fromIndex) targetIdx--;
            targetIdx = Math.Clamp(targetIdx, 0, _items.Count);
            _items.Insert(targetIdx, dragged);

            RecalcWindowBounds();
            Invalidate();
            _onMutated();
            return true;
        }

        return false;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            if (_dragging)
            {
                int from = _pressIdx;
                int dropFolder = _dropIntoFolderIdx;
                int slot = _insertSlot;
                bool external = _dragOverExternalBar;
                var dragged = (from >= 0 && from < _items.Count) ? _items[from] : null;
                var screenPt = PointToScreen(e.Location);

                ResetDragState();
                _barControl?.ClearExternalDropPreview();

                if (external && dragged is not null && _barControl is not null)
                {
                    if (_barControl.CommitExternalDrop(dragged, screenPt))
                    {
                        _onMutated();
                        if (_items.Count == 0) GetRootPopup().CloseTree();
                        else { RecalcWindowBounds(); Invalidate(); }
                    }
                }
                else
                {
                    CommitInternalDrop(from, dropFolder, slot);
                }
                return;
            }

            int upIdx = HitTestRow(e.Location);
            int pressed = _pressIdx;
            _pressIdx = -1;
            if (pressed >= 0 && pressed == upIdx && upIdx < _items.Count)
            {
                var clicked = _items[upIdx];
                if (clicked.IsFolder)
                {
                    OpenSubfolderPopup(upIdx);
                }
                else
                {
                    var url = clicked.Url;
                    GetRootPopup().CloseTree();
                    _onNavigate(url);
                }
                return;
            }
        }
        else if (e.Button == MouseButtons.Middle)
        {
            int idx = HitTestRow(e.Location);
            if (idx >= 0 && !_items[idx].IsFolder)
            {
                var url = _items[idx].Url;
                GetRootPopup().CloseTree();
                _onOpenNewTab(url);
            }
        }
        else if (e.Button == MouseButtons.Right)
        {
            int idx = HitTestRow(e.Location);
            if (idx >= 0)
                ShowRowContextMenu(_items[idx], PointToScreen(e.Location));
        }

        base.OnMouseUp(e);
    }

    private void ResetDragState()
    {
        _dragging = false;
        _dragOverExternalBar = false;
        _pressIdx = -1;
        _dropIntoFolderIdx = -1;
        _insertSlot = -1;
        if (Capture) Capture = false;
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (_dragging)
        {
            ResetDragState();
            _barControl?.ClearExternalDropPreview();
        }
        base.OnMouseCaptureChanged(e);
    }

    private void OpenSubfolderPopup(int rowIdx)
    {
        if (rowIdx < 0 || rowIdx >= _items.Count || !_items[rowIdx].IsFolder) return;
        var folder = _items[rowIdx];
        CloseChildPopup();

        var r = GetRowClientRect(rowIdx);
        var screenRect = RectangleToScreen(r);
        var wa = Screen.FromPoint(screenRect.Location).WorkingArea;
        float sc = Sc();
        int childW = (int)Math.Round(PopupWidthDip * sc);
        int spawnX = screenRect.Right + childW <= wa.Right - 4
            ? screenRect.Right - 2
            : Math.Max(wa.Left + 4, screenRect.Left - childW + 2);
        var spawnPt = new Point(spawnX, screenRect.Top);

        _childPopup = new BookmarkFolderPopup(
            _ownerForm, folder.Children, folder.Name, _p, spawnPt, screenRect,
            _barControl, _faviconResolver, _onNavigate, _onOpenNewTab,
            _onEditItem, _onMoveToRoot, _onUnpackFolder, () =>
            {
                _onMutated();
                RecalcWindowBounds();
                Invalidate();
            },
            parentPopup: this);
        _childPopup.Show(_ownerForm);
    }

    private void ShowRowContextMenu(BookmarkItem item, Point screenPt)
    {
        var menu = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_p), ShowImageMargin = false, Padding = new Padding(4) };
        if (!item.IsFolder)
        {
            menu.Items.Add("Aç", null, (_, _) => { GetRootPopup().CloseTree(); _onNavigate(item.Url); });
            menu.Items.Add("Yeni Sekmede Aç", null, (_, _) => { GetRootPopup().CloseTree(); _onOpenNewTab(item.Url); });
            menu.Items.Add("URL Kopyala", null, (_, _) => Clipboard.SetText(item.Url));
            menu.Items.Add("Düzenle…", null, (_, _) =>
            {
                GetRootPopup().CloseTree();
                _onEditItem(item);
            });
        }
        else
        {
            menu.Items.Add("Yeniden Adlandır…", null, (_, _) =>
            {
                _contextMenuOpen = true;
                var n = PromptDialog.Show(this, "Yeniden Adlandır", "Yeni klasör adı:", item.Name, _p);
                _contextMenuOpen = false;
                if (!string.IsNullOrWhiteSpace(n))
                {
                    item.Name = n.Trim();
                    _onMutated();
                    Invalidate();
                }
            });
            if (item.Children.Count > 0)
            {
                menu.Items.Add("İçeriği Dışarı Çıkar", null, (_, _) =>
                {
                    GetRootPopup().CloseTree();
                    _onUnpackFolder(item);
                });
            }
        }

        menu.Items.Add("Çubuğa (Kök Dizine) Çıkar", null, (_, _) =>
        {
            GetRootPopup().CloseTree();
            _onMoveToRoot(item);
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Sil", null, (_, _) =>
        {
            _items.Remove(item);
            _onMutated();
            if (_items.Count == 0) GetRootPopup().CloseTree();
            else { RecalcWindowBounds(); Invalidate(); }
        });

        _contextMenuOpen = true;
        menu.Closed += (_, _) => _contextMenuOpen = false;
        menu.Show(screenPt);
    }

    /// <summary>
    /// Programmatically exercises drag-and-drop inside this folder popup for automated verification.
    /// </summary>
    public bool PerformDragDropSimulation(int fromIndex, int targetSlot)
    {
        if (fromIndex < 0 || fromIndex >= _items.Count) return false;
        return CommitInternalDrop(fromIndex, -1, targetSlot);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        float sc = Sc();
        int hdrH = HeaderH();
        int pad = Pad();

        using (var bg = new SolidBrush(_p.SurfaceBg))
            g.FillRectangle(bg, ClientRectangle);

        // Compact header bar with drag hint
        using (var hbr = new SolidBrush(_p.ElevatedBg))
            g.FillRectangle(hbr, 0, 0, Width, hdrH);
        using (var hpen = new Pen(_p.Border, 1f))
            g.DrawLine(hpen, 0, hdrH - 1, Width, hdrH - 1);

        TextRenderer.DrawText(g, _title, new Font("Segoe UI", 8.25f, FontStyle.Bold),
            new Rectangle((int)(10 * sc), 0, Width - (int)(110 * sc), hdrH),
            _p.Accent, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, "Sürükle & Sırala", new Font("Segoe UI", 7.25f),
            new Rectangle(Width - (int)(100 * sc), 0, (int)(90 * sc), hdrH),
            _p.TextMuted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        if (_items.Count == 0)
        {
            TextRenderer.DrawText(g, "(Boş klasör)", Font,
                new Rectangle(0, hdrH, Width, Height - hdrH),
                _p.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
        else
        {
            var clipRect = new Rectangle(0, ContentTop(), Width, Math.Max(1, Height - ContentTop() - pad));
            g.SetClip(clipRect);

            for (int i = 0; i < _items.Count; i++)
            {
                var r = GetRowClientRect(i);
                if (r.Bottom < ContentTop() || r.Top > Height) continue;

                var item = _items[i];
                bool isSrc = _dragging && i == _pressIdx;
                bool isDropFolder = _dragging && i == _dropIntoFolderIdx;
                bool hovered = !_dragging && i == _hoverIdx;

                if (isDropFolder || hovered)
                {
                    var rf = new RectangleF(r.X, r.Y + 1, r.Width, r.Height - 2);
                    using var gp = GraphicsExt.CreateRoundedRect(rf, 6f * sc);
                    using var fillBr = new SolidBrush(isDropFolder ? Color.FromArgb(55, _p.Accent) : _p.HoverBg);
                    g.FillPath(fillBr, gp);
                    if (isDropFolder)
                    {
                        using var pen = new Pen(_p.Accent, 1.5f);
                        g.DrawPath(pen, gp);
                    }
                }

                float iconSz = 13f * sc;
                var icoRect = new RectangleF(r.X + 8f * sc, r.Y + (r.Height - iconSz) / 2f, iconSz, iconSz);
                Color icoClr = isSrc ? _p.TextMuted : (isDropFolder || item.IsFolder ? _p.Accent : _p.TextSecondary);
                Image? fav = !item.IsFolder ? _faviconResolver?.Invoke(item.Url) : null;
                if (fav is not null)
                    g.DrawImage(fav, icoRect);
                else
                    IconPainter.Draw(g, item.IsFolder ? VectorIcon.Folder : VectorIcon.Bookmark, icoRect, icoClr, 1.45f);

                int rightMargin = item.IsFolder ? (int)(22 * sc) : (int)(8 * sc);
                var txtRect = new Rectangle(r.X + (int)(26 * sc), r.Y, Math.Max(20, r.Width - (int)(26 * sc) - rightMargin), r.Height);
                string label = string.IsNullOrWhiteSpace(item.Name) ? item.Url : item.Name;
                TextRenderer.DrawText(g, label, Font, txtRect, isSrc ? _p.TextMuted : _p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                if (item.IsFolder)
                {
                    IconPainter.Draw(g, VectorIcon.ChevronRight,
                        new RectangleF(r.Right - 16f * sc, r.Y + (r.Height - 10f * sc) / 2f, 10f * sc, 10f * sc),
                        _p.TextMuted, 1.5f);
                }
            }

            // Insertion line
            if (_dragging && !_dragOverExternalBar && _dropIntoFolderIdx < 0 && _insertSlot >= 0)
            {
                int lineY = ContentTop() + _insertSlot * RowH() - _scrollY;
                lineY = Math.Clamp(lineY, ContentTop() + 1, Height - pad - 2);
                using var lpen = new Pen(_p.Accent, 2.2f * sc);
                g.DrawLine(lpen, pad + 4, lineY, Width - pad - 4, lineY);
                using var cbr = new SolidBrush(_p.Accent);
                float cr = 3f * sc;
                g.FillEllipse(cbr, pad + 2, lineY - cr, cr * 2, cr * 2);
            }

            // Ghost pill under cursor
            if (_dragging && !_dragOverExternalBar && _pressIdx >= 0 && _pressIdx < _items.Count)
            {
                var ghostItem = _items[_pressIdx];
                int gY = Math.Clamp(_dragCursorClient.Y - RowH() / 2, ContentTop(), Height - pad - RowH());
                var gRect = new RectangleF(pad + 4, gY, Width - (pad + 4) * 2, RowH() - 2);
                using var gp = GraphicsExt.CreateRoundedRect(gRect, 6f * sc);
                using (var gbr = new SolidBrush(Color.FromArgb(228, _p.ElevatedBg)))
                    g.FillPath(gbr, gp);
                using (var gpen = new Pen(_p.Accent, 1.4f))
                    g.DrawPath(gpen, gp);

                string label = string.IsNullOrWhiteSpace(ghostItem.Name) ? ghostItem.Url : ghostItem.Name;
                TextRenderer.DrawText(g, label, Font,
                    new Rectangle((int)(gRect.X + 12), (int)gRect.Y, (int)Math.Max(20, gRect.Width - 20), (int)gRect.Height),
                    _p.TextPrimary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            g.ResetClip();

            // Thin scrollbar thumb when overflowing
            int maxSc = MaxScrollY();
            if (maxSc > 0)
            {
                int trackH = Math.Max(20, Height - ContentTop() - pad);
                int totalH = _items.Count * RowH();
                int thumbH = Math.Max(24, (int)(trackH * (trackH / (float)totalH)));
                int thumbY = ContentTop() + (int)((trackH - thumbH) * (_scrollY / (float)maxSc));
                using var tbr = new SolidBrush(Color.FromArgb(140, _p.TextMuted));
                using var tgp = GraphicsExt.CreateRoundedRect(new RectangleF(Width - 6, thumbY, 4, thumbH), 2);
                g.FillPath(tbr, tgp);
            }
        }

        using var borderPen = new Pen(_p.Border, 1.2f);
        g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _outsideTimer?.Stop();
            _outsideTimer?.Dispose();
        }
        base.Dispose(disposing);
    }
}

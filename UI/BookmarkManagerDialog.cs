using EDBrowser.Models;
using EDBrowser.Services;

namespace EDBrowser.UI;

/// <summary>
/// Full-featured Bookmark Manager dialog with folder hierarchy tree, live search,
/// drag-and-drop moving, reorder controls, HTML/JSON & installed browser import, and HTML export.
/// </summary>
public sealed class BookmarkManagerDialog : Form
{
    private readonly BrowserContext _ctx;
    private readonly ThemePalette _p;
    private readonly Action<string> _onNavigate;
    private readonly Action<string> _onOpenNewTab;
    private readonly Action _onBookmarksChanged;

    private readonly RoundedTextBox _searchBox;
    private readonly TreeView _folderTree;
    private readonly ListView _listView;
    private readonly Label _statsLbl;
    private readonly ModernButton _editBtn;
    private readonly ModernButton _upBtn;
    private readonly ModernButton _downBtn;
    private readonly ModernButton _delBtn;

    private BookmarkItem? _selectedFolder;

    public BookmarkManagerDialog(
        BrowserContext ctx,
        ThemePalette palette,
        Action<string> onNavigate,
        Action<string> onOpenNewTab,
        Action onBookmarksChanged)
    {
        _ctx = ctx;
        _p = palette;
        _onNavigate = onNavigate;
        _onOpenNewTab = onOpenNewTab;
        _onBookmarksChanged = onBookmarksChanged;

        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        Text = "Yer İmleri Yöneticisi — ED Browser";
        Size = new Size(940, 620);
        MinimumSize = new Size(760, 480);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = _p.BaseBg;
        ForeColor = _p.TextPrimary;
        KeyPreview = true;
        ThemeService.ApplyNativeTitleBarTheme(Handle, _p != ThemeService.Light);

        // 1. Top Toolbar
        var topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 56,
            BackColor = _p.SurfaceBg,
            Padding = new Padding(14, 10, 14, 10)
        };
        topBar.Paint += (_, e) =>
        {
            using var pen = new Pen(_p.Border, 1f);
            e.Graphics.DrawLine(pen, 0, topBar.Height - 1, topBar.Width, topBar.Height - 1);
        };

        var rightBtns = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = Color.Transparent,
            Padding = new Padding(10, 0, 0, 0)
        };

        var addBmBtn = MakeTopBtn("+ Yer İmi", primary: true);
        addBmBtn.Click += (_, _) => AddNewBookmark();

        var addFolderBtn = MakeTopBtn("+ Klasör");
        addFolderBtn.Click += (_, _) => AddNewFolder(_selectedFolder);

        var importBtn = MakeTopBtn("İçe Aktar ▾");
        importBtn.Click += (_, _) => ShowImportMenu(importBtn);

        var exportBtn = MakeTopBtn("Dışa Aktar (HTML)");
        exportBtn.Margin = new Padding(0);
        exportBtn.Click += (_, _) => ExportBookmarksHtml();

        rightBtns.Controls.AddRange(new Control[] { addBmBtn, addFolderBtn, importBtn, exportBtn });

        _searchBox = new RoundedTextBox
        {
            Dock = DockStyle.Fill,
            PlaceholderText = "Yer imlerinde ara (başlık veya URL)…",
            Height = 36
        };
        _searchBox.ApplyTheme(_p, elevated: true);
        _searchBox.Inner.TextChanged += (_, _) => PopulateListView();

        topBar.Controls.Add(_searchBox);
        topBar.Controls.Add(rightBtns);

        // 2. Bottom Footer Bar
        var bottomBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 52,
            BackColor = _p.SurfaceBg,
            Padding = new Padding(14, 9, 14, 9)
        };
        bottomBar.Paint += (_, e) =>
        {
            using var pen = new Pen(_p.Border, 1f);
            e.Graphics.DrawLine(pen, 0, 0, bottomBar.Width, 0);
        };

        var leftActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = Color.Transparent
        };

        _editBtn = MakeBottomBtn("Düzenle");
        _editBtn.Click += (_, _) => EditSelectedItem();
        _upBtn = MakeBottomBtn("Yukarı");
        _upBtn.Click += (_, _) => MoveSelectedItem(-1);
        _downBtn = MakeBottomBtn("Aşağı");
        _downBtn.Click += (_, _) => MoveSelectedItem(1);
        _delBtn = MakeBottomBtn("Sil");
        _delBtn.SecondaryText = _p.Red;
        _delBtn.Margin = new Padding(0);
        _delBtn.Click += (_, _) => DeleteSelectedItems();

        leftActions.Controls.AddRange(new Control[] { _editBtn, _upBtn, _downBtn, _delBtn });

        var closeBtn = new ModernButton { Text = "Kapat", Width = 96, Height = 32, Dock = DockStyle.Right };
        closeBtn.ApplyTheme(_p);
        closeBtn.Click += (_, _) => Close();

        _statsLbl = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = _p.TextSecondary,
            Font = new Font("Segoe UI", 8.75f),
            Padding = new Padding(0, 0, 14, 0),
            UseMnemonic = false
        };

        bottomBar.Controls.Add(_statsLbl);
        bottomBar.Controls.Add(closeBtn);
        bottomBar.Controls.Add(leftActions);

        // 3. Main Two-Pane Layout (Left Folder Tree + Splitter + Right Items ListView)
        var leftPane = new Panel
        {
            Dock = DockStyle.Left,
            Width = 248,
            BackColor = _p.SurfaceBg,
            Padding = new Padding(6)
        };

        var splitter = new Splitter
        {
            Dock = DockStyle.Left,
            Width = 5,
            MinSize = 170,
            MinExtra = 340,
            BackColor = _p.Border
        };

        var rightPane = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _p.BaseBg,
            Padding = new Padding(8)
        };

        _folderTree = new TreeView
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = _p.SurfaceBg,
            ForeColor = _p.TextPrimary,
            Font = new Font("Segoe UI", 9.5f),
            ItemHeight = 26,
            HideSelection = false,
            ShowLines = true,
            FullRowSelect = true,
            AllowDrop = true
        };
        _folderTree.AfterSelect += (_, e) =>
        {
            _selectedFolder = e.Node?.Tag as BookmarkItem;
            PopulateListView();
        };
        _folderTree.NodeMouseClick += OnFolderTreeNodeMouseClick;
        _folderTree.ItemDrag += (_, e) =>
        {
            if (e.Item is TreeNode tn && tn.Tag is BookmarkItem bm)
                _folderTree.DoDragDrop(bm, DragDropEffects.Move);
        };
        _folderTree.DragEnter += OnFolderTreeDragEnter;
        _folderTree.DragOver += OnFolderTreeDragOver;
        _folderTree.DragDrop += OnFolderTreeDragDrop;

        _listView = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = true,
            HideSelection = false,
            GridLines = false,
            OwnerDraw = true,
            AllowDrop = true,
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = _p.BaseBg,
            ForeColor = _p.TextPrimary,
            Font = new Font("Segoe UI", 9.25f)
        };
        _listView.Columns.Add("Başlık", 240);
        _listView.Columns.Add("URL", 270);
        _listView.Columns.Add("Konum", 120);

        _listView.DrawColumnHeader += (_, e) =>
        {
            using var bg = new SolidBrush(_p.SurfaceBg);
            e.Graphics.FillRectangle(bg, e.Bounds);
            using var pen = new Pen(_p.Border, 1f);
            e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            e.Graphics.DrawLine(pen, e.Bounds.Right - 1, e.Bounds.Top + 4, e.Bounds.Right - 1, e.Bounds.Bottom - 4);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? "", new Font("Segoe UI", 9f, FontStyle.Bold),
                new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(10, e.Bounds.Width - 12), e.Bounds.Height),
                _p.TextSecondary, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        _listView.DrawItem += (_, e) =>
        {
            bool sel = e.Item.Selected;
            using var bg = new SolidBrush(sel ? _p.HoverBg : _p.BaseBg);
            e.Graphics.FillRectangle(bg, e.Bounds);
            using var pen = new Pen(_p.Border, 1f);
            e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
        };
        _listView.DrawSubItem += (_, e) =>
        {
            if (e.Item is null || e.SubItem is null) return;
            var clr = e.ColumnIndex == 0 ? _p.TextPrimary : (e.ColumnIndex == 1 ? _p.Accent : _p.TextMuted);
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, _listView.Font,
                new Rectangle(e.Bounds.X + 8, e.Bounds.Y, Math.Max(10, e.Bounds.Width - 14), e.Bounds.Height),
                clr, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };

        void FitListColumns()
        {
            int avail = Math.Max(420, _listView.ClientSize.Width - 6);
            int c0 = (int)(avail * 0.36);
            int c2 = (int)(avail * 0.20);
            int c1 = Math.Max(120, avail - c0 - c2);
            if (_listView.Columns.Count >= 3)
            {
                _listView.Columns[0].Width = c0;
                _listView.Columns[1].Width = c1;
                _listView.Columns[2].Width = c2;
            }
        }
        _listView.Resize += (_, _) => FitListColumns();

        _listView.SelectedIndexChanged += (_, _) => UpdateSelectionButtons();
        _listView.DoubleClick += (_, _) => OpenOrEditOnDoubleClick();
        _listView.MouseUp += OnListViewMouseUp;
        _listView.ItemDrag += (_, e) =>
        {
            if (e.Item is ListViewItem lvi && lvi.Tag is BookmarkRowTag tag)
                _listView.DoDragDrop(tag.Item, DragDropEffects.Move);
        };
        _listView.DragEnter += (_, e) =>
        {
            if (e.Data?.GetDataPresent(typeof(BookmarkItem)) == true)
                e.Effect = DragDropEffects.Move;
        };
        _listView.DragOver += (_, e) =>
        {
            if (e.Data?.GetDataPresent(typeof(BookmarkItem)) == true)
                e.Effect = DragDropEffects.Move;
        };
        _listView.DragDrop += OnListViewDragDrop;

        leftPane.Controls.Add(_folderTree);
        rightPane.Controls.Add(_listView);

        Controls.Add(rightPane);
        Controls.Add(splitter);
        Controls.Add(leftPane);
        Controls.Add(bottomBar);
        Controls.Add(topBar);

        Shown += (_, _) =>
        {
            FitListColumns();
            ActiveControl = _listView;
        };

        RefreshAll();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeService.ApplyNativeTitleBarTheme(Handle, _p != ThemeService.Light);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }
        if (keyData == (Keys.Control | Keys.F))
        {
            _searchBox.Focus();
            _searchBox.Inner.SelectAll();
            return true;
        }
        if (keyData == Keys.Delete && _listView.Focused && _listView.SelectedItems.Count > 0)
        {
            DeleteSelectedItems();
            return true;
        }
        if (keyData == Keys.F2 && _listView.Focused && _listView.SelectedItems.Count == 1)
        {
            EditSelectedItem();
            return true;
        }
        if (keyData == Keys.Enter && _listView.Focused && _listView.SelectedItems.Count == 1)
        {
            OpenOrEditOnDoubleClick();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private ModernButton MakeTopBtn(string text, bool primary = false)
    {
        var b = new ModernButton
        {
            Text = text,
            Primary = primary,
            Height = 34,
            Margin = new Padding(0, 0, 6, 0)
        };
        b.ApplyTheme(_p);
        b.FitWidthToText(84, 24);
        return b;
    }

    private ModernButton MakeBottomBtn(string text)
    {
        var b = new ModernButton
        {
            Text = text,
            Height = 32,
            Margin = new Padding(0, 0, 8, 0)
        };
        b.ApplyTheme(_p);
        b.FitWidthToText(72, 22);
        return b;
    }

    private sealed record BookmarkRowTag(BookmarkItem Item, string FolderPath);

    private void RefreshAll(BookmarkItem? selectFolderOverride = null)
    {
        var targetFolder = selectFolderOverride ?? _selectedFolder;
        if (targetFolder is not null && !FolderExistsInTree(_ctx.Bookmarks, targetFolder.Id))
            targetFolder = null;

        _folderTree.BeginUpdate();
        _folderTree.Nodes.Clear();

        var rootNode = new TreeNode("📚  Tüm Yer İmleri") { Tag = null };
        _folderTree.Nodes.Add(rootNode);

        TreeNode? nodeToSelect = rootNode;
        void AddFolders(List<BookmarkItem> items, TreeNodeCollection parentNodes)
        {
            foreach (var it in items.Where(x => x.IsFolder))
            {
                var tn = new TreeNode($"📁  {it.Name}") { Tag = it };
                parentNodes.Add(tn);
                if (targetFolder is not null && it.Id == targetFolder.Id)
                    nodeToSelect = tn;
                AddFolders(it.Children, tn.Nodes);
            }
        }
        AddFolders(_ctx.Bookmarks, rootNode.Nodes);
        rootNode.ExpandAll();
        _folderTree.SelectedNode = nodeToSelect;
        _selectedFolder = nodeToSelect?.Tag as BookmarkItem;
        _folderTree.EndUpdate();

        PopulateListView();
        UpdateStats();
    }

    private void PopulateListView()
    {
        var query = _searchBox.Text.Trim();
        _listView.BeginUpdate();
        _listView.Items.Clear();

        if (!string.IsNullOrEmpty(query))
        {
            void SearchRecursive(List<BookmarkItem> list, string folderPath)
            {
                foreach (var it in list)
                {
                    if (it.IsFolder)
                    {
                        var nextPath = string.IsNullOrEmpty(folderPath) ? it.Name : $"{folderPath} / {it.Name}";
                        if (it.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                        {
                            AddRow(it, folderPath);
                        }
                        SearchRecursive(it.Children, nextPath);
                    }
                    else
                    {
                        if (it.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                            it.Url.Contains(query, StringComparison.OrdinalIgnoreCase))
                        {
                            AddRow(it, string.IsNullOrEmpty(folderPath) ? "Kök Dizin" : folderPath);
                        }
                    }
                }
            }
            SearchRecursive(_ctx.Bookmarks, "");
        }
        else
        {
            var sourceList = _selectedFolder is null ? _ctx.Bookmarks : _selectedFolder.Children;
            var loc = _selectedFolder is null ? "Kök Dizin" : _selectedFolder.Name;
            foreach (var it in sourceList)
                AddRow(it, loc);
        }

        _listView.EndUpdate();
        UpdateSelectionButtons();
    }

    private void AddRow(BookmarkItem item, string location)
    {
        var title = item.IsFolder ? $"📁 {item.Name} ({item.Children.Count})" : $"🔖 {(string.IsNullOrWhiteSpace(item.Name) ? item.Url : item.Name)}";
        var url = item.IsFolder ? "[Klasör]" : item.Url;
        var lvi = new ListViewItem(new[] { title, url, location })
        {
            Tag = new BookmarkRowTag(item, location)
        };
        _listView.Items.Add(lvi);
    }

    private void UpdateStats()
    {
        int bmCount = ImportService.CountBookmarks(_ctx.Bookmarks);
        int folderCount = ImportService.CountFolders(_ctx.Bookmarks);
        _statsLbl.Text = $"{bmCount} yer imi  •  {folderCount} klasör";
    }

    private void UpdateSelectionButtons()
    {
        int sel = _listView.SelectedItems.Count;
        bool searching = !string.IsNullOrWhiteSpace(_searchBox.Text);
        _editBtn.Enabled = sel == 1;
        _delBtn.Enabled = sel > 0;
        _upBtn.Enabled = !searching && sel == 1 && _listView.SelectedIndices[0] > 0;
        _downBtn.Enabled = !searching && sel == 1 && _listView.SelectedIndices[0] < _listView.Items.Count - 1;
    }

    private void PersistAndRefresh(BookmarkItem? keepFolder = null)
    {
        _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
        _onBookmarksChanged();
        RefreshAll(keepFolder ?? _selectedFolder);
    }

    private void AddNewBookmark()
    {
        using var dlg = new BookmarkEditDialog(_ctx.Bookmarks, null, "", "https://", _p, () =>
        {
            _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
            _onBookmarksChanged();
        });
        if (dlg.ShowDialog(this) == DialogResult.OK)
            PersistAndRefresh();
    }

    private void AddNewFolder(BookmarkItem? parentFolder)
    {
        var name = PromptDialog.Show(this, "Yeni Klasör", "Klasör adı:", "", _p);
        if (string.IsNullOrWhiteSpace(name)) return;
        var folder = new BookmarkItem { Type = "folder", Name = name.Trim() };
        if (parentFolder is null) _ctx.Bookmarks.Add(folder);
        else parentFolder.Children.Add(folder);
        PersistAndRefresh(parentFolder);
    }

    private void EditSelectedItem()
    {
        if (_listView.SelectedItems.Count != 1) return;
        if (_listView.SelectedItems[0].Tag is not BookmarkRowTag tag) return;

        if (tag.Item.IsFolder)
        {
            var newName = PromptDialog.Show(this, "Klasörü Yeniden Adlandır", "Yeni klasör adı:", tag.Item.Name, _p);
            if (!string.IsNullOrWhiteSpace(newName))
            {
                tag.Item.Name = newName.Trim();
                PersistAndRefresh();
            }
            return;
        }

        using var dlg = new BookmarkEditDialog(_ctx.Bookmarks, tag.Item, palette: _p, onFoldersChanged: () =>
        {
            _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
            _onBookmarksChanged();
        });
        if (dlg.ShowDialog(this) == DialogResult.OK)
            PersistAndRefresh();
    }

    private void MoveSelectedItem(int delta)
    {
        if (_listView.SelectedItems.Count != 1 || !string.IsNullOrWhiteSpace(_searchBox.Text)) return;
        if (_listView.SelectedItems[0].Tag is not BookmarkRowTag tag) return;

        var list = _selectedFolder is null ? _ctx.Bookmarks : _selectedFolder.Children;
        int idx = list.IndexOf(tag.Item);
        int targetIdx = idx + delta;
        if (idx < 0 || targetIdx < 0 || targetIdx >= list.Count) return;

        list.RemoveAt(idx);
        list.Insert(targetIdx, tag.Item);
        _ctx.Storage.SaveBookmarks(_ctx.Bookmarks);
        _onBookmarksChanged();
        PopulateListView();
        if (targetIdx < _listView.Items.Count)
        {
            _listView.Items[targetIdx].Selected = true;
            _listView.Items[targetIdx].EnsureVisible();
        }
    }

    private void DeleteSelectedItems()
    {
        if (_listView.SelectedItems.Count == 0) return;
        int n = _listView.SelectedItems.Count;
        var msg = n == 1
            ? $"'{((BookmarkRowTag)_listView.SelectedItems[0].Tag!).Item.Name}' silinsin mi?"
            : $"Seçili {n} öğe kalıcı olarak silinsin mi?";
        if (MessageBox.Show(this, msg, "Yer İmini Sil", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        foreach (ListViewItem lvi in _listView.SelectedItems)
        {
            if (lvi.Tag is BookmarkRowTag tag)
                SidePanelHost.RemoveBookmarkById(_ctx.Bookmarks, tag.Item.Id);
        }
        PersistAndRefresh();
    }

    private void OpenOrEditOnDoubleClick()
    {
        if (_listView.SelectedItems.Count != 1) return;
        if (_listView.SelectedItems[0].Tag is not BookmarkRowTag tag) return;

        if (tag.Item.IsFolder)
        {
            SelectTreeNodeByFolderId(tag.Item.Id);
            return;
        }
        _onNavigate(tag.Item.Url);
    }

    private void SelectTreeNodeByFolderId(string folderId)
    {
        TreeNode? FindNode(TreeNodeCollection nodes)
        {
            foreach (TreeNode n in nodes)
            {
                if (n.Tag is BookmarkItem b && b.Id == folderId)
                    return n;
                var deeper = FindNode(n.Nodes);
                if (deeper is not null) return deeper;
            }
            return null;
        }
        var found = FindNode(_folderTree.Nodes);
        if (found is not null)
        {
            _folderTree.SelectedNode = found;
            found.EnsureVisible();
        }
    }

    private void OnListViewMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Right) return;
        var hit = _listView.HitTest(e.Location);
        if (hit.Item is not null && !hit.Item.Selected)
        {
            _listView.SelectedItems.Clear();
            hit.Item.Selected = true;
        }
        if (_listView.SelectedItems.Count == 0) return;

        var tag = _listView.SelectedItems[0].Tag as BookmarkRowTag;
        if (tag is null) return;

        var menu = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_p), ShowImageMargin = false, Padding = new Padding(4) };
        if (_listView.SelectedItems.Count == 1 && !tag.Item.IsFolder)
        {
            menu.Items.Add("Aç", null, (_, _) => _onNavigate(tag.Item.Url));
            menu.Items.Add("Yeni Sekmede Aç", null, (_, _) => _onOpenNewTab(tag.Item.Url));
            menu.Items.Add("URL Kopyala", null, (_, _) => Clipboard.SetText(tag.Item.Url));
            menu.Items.Add(new ToolStripSeparator());
        }
        if (_listView.SelectedItems.Count == 1)
        {
            menu.Items.Add("Düzenle…", null, (_, _) => EditSelectedItem());
            if (string.IsNullOrWhiteSpace(_searchBox.Text))
            {
                menu.Items.Add("Yukarı Taşı", null, (_, _) => MoveSelectedItem(-1));
                menu.Items.Add("Aşağı Taşı", null, (_, _) => MoveSelectedItem(1));
            }
            if (!_ctx.Bookmarks.Any(x => x.Id == tag.Item.Id))
            {
                menu.Items.Add("Kök Dizine Taşı", null, (_, _) =>
                {
                    SidePanelHost.RemoveBookmarkById(_ctx.Bookmarks, tag.Item.Id);
                    _ctx.Bookmarks.Add(tag.Item);
                    PersistAndRefresh();
                });
            }
            menu.Items.Add(new ToolStripSeparator());
        }
        menu.Items.Add("Sil", null, (_, _) => DeleteSelectedItems());
        menu.Show(_listView, e.Location);
    }

    private void OnFolderTreeNodeMouseClick(object? sender, TreeNodeMouseClickEventArgs e)
    {
        if (e.Button != MouseButtons.Right || e.Node is null) return;
        _folderTree.SelectedNode = e.Node;
        var folder = e.Node.Tag as BookmarkItem;

        var menu = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_p), ShowImageMargin = false, Padding = new Padding(4) };
        menu.Items.Add("Yeni Alt Klasör Ekle…", null, (_, _) => AddNewFolder(folder));
        if (folder is not null)
        {
            menu.Items.Add("Yeniden Adlandır…", null, (_, _) =>
            {
                var n = PromptDialog.Show(this, "Klasörü Yeniden Adlandır", "Yeni klasör adı:", folder.Name, _p);
                if (!string.IsNullOrWhiteSpace(n))
                {
                    folder.Name = n.Trim();
                    PersistAndRefresh(folder);
                }
            });
            if (!_ctx.Bookmarks.Any(x => x.Id == folder.Id))
            {
                menu.Items.Add("Kök Dizine Taşı", null, (_, _) =>
                {
                    SidePanelHost.RemoveBookmarkById(_ctx.Bookmarks, folder.Id);
                    _ctx.Bookmarks.Add(folder);
                    PersistAndRefresh(folder);
                });
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Klasörü Sil", null, (_, _) =>
            {
                if (MessageBox.Show(this, $"'{folder.Name}' klasörü ve içindeki tüm yer imleri silinsin mi?", "Klasörü Sil",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                {
                    SidePanelHost.RemoveBookmarkById(_ctx.Bookmarks, folder.Id);
                    PersistAndRefresh(null);
                }
            });
        }
        menu.Show(_folderTree, e.Location);
    }

    private static void OnFolderTreeDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(typeof(BookmarkItem)) == true)
            e.Effect = DragDropEffects.Move;
    }

    private void OnListViewDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(typeof(BookmarkItem)) is not BookmarkItem draggedItem) return;

        var pt = _listView.PointToClient(new Point(e.X, e.Y));
        var hit = _listView.HitTest(pt);

        if (hit.Item?.Tag is BookmarkRowTag targetTag)
        {
            var targetItem = targetTag.Item;
            if (targetItem.Id == draggedItem.Id) return;

            if (targetItem.IsFolder && !(draggedItem.IsFolder && SidePanelHost.IsDescendant(draggedItem, targetItem.Id)))
            {
                SidePanelHost.RemoveBookmarkById(_ctx.Bookmarks, draggedItem.Id);
                targetItem.Children.Add(draggedItem);
                PersistAndRefresh();
                return;
            }

            if (string.IsNullOrWhiteSpace(_searchBox.Text))
            {
                var list = _selectedFolder is null ? _ctx.Bookmarks : _selectedFolder.Children;
                int targetIdx = list.IndexOf(targetItem);
                if (targetIdx >= 0)
                {
                    int oldIdx = list.IndexOf(draggedItem);
                    SidePanelHost.RemoveBookmarkById(_ctx.Bookmarks, draggedItem.Id);
                    if (oldIdx >= 0 && oldIdx < targetIdx) targetIdx = Math.Max(0, targetIdx - 1);
                    list.Insert(Math.Clamp(targetIdx, 0, list.Count), draggedItem);
                    PersistAndRefresh();
                    return;
                }
            }
        }
        else if (string.IsNullOrWhiteSpace(_searchBox.Text))
        {
            var list = _selectedFolder is null ? _ctx.Bookmarks : _selectedFolder.Children;
            SidePanelHost.RemoveBookmarkById(_ctx.Bookmarks, draggedItem.Id);
            list.Add(draggedItem);
            PersistAndRefresh();
        }
    }

    private void OnFolderTreeDragOver(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(typeof(BookmarkItem)) != true) return;
        e.Effect = DragDropEffects.Move;
        var pt = _folderTree.PointToClient(new Point(e.X, e.Y));
        var over = _folderTree.GetNodeAt(pt);
        if (over is not null && _folderTree.SelectedNode != over)
            _folderTree.SelectedNode = over;
    }

    private void OnFolderTreeDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(typeof(BookmarkItem)) is not BookmarkItem draggedItem) return;
        var pt = _folderTree.PointToClient(new Point(e.X, e.Y));
        var targetNode = _folderTree.GetNodeAt(pt);
        var targetFolder = targetNode?.Tag as BookmarkItem;

        if (targetFolder is not null &&
            (targetFolder.Id == draggedItem.Id || (draggedItem.IsFolder && SidePanelHost.IsDescendant(draggedItem, targetFolder.Id))))
            return;

        SidePanelHost.RemoveBookmarkById(_ctx.Bookmarks, draggedItem.Id);
        if (targetFolder is null) _ctx.Bookmarks.Add(draggedItem);
        else targetFolder.Children.Add(draggedItem);

        PersistAndRefresh(targetFolder);
    }

    private void ShowImportMenu(Control anchor)
    {
        var menu = new ContextMenuStrip { Renderer = new ModernMenuRenderer(_p), ShowImageMargin = false, Padding = new Padding(4) };
        menu.Items.Add("HTML / JSON Dosyasından İçe Aktar…", null, (_, _) => ImportFromFile());

        var sources = ImportService.DetectInstalledBrowserBookmarkSources();
        if (sources.Count > 0)
        {
            menu.Items.Add(new ToolStripSeparator());
            var hdr = new ToolStripMenuItem("Kurulu Tarayıcılardan Otomatik Çek") { Enabled = false };
            menu.Items.Add(hdr);
            foreach (var src in sources)
            {
                var captured = src;
                menu.Items.Add($"📥  {captured.DisplayName}", null, (_, _) =>
                {
                    try
                    {
                        int n = ImportService.ImportFromDetectedBrowser(captured, _ctx.Bookmarks);
                        PersistAndRefresh();
                        MessageBox.Show(this,
                            n > 0
                                ? $"{captured.DisplayName} içinden {n} yer imi klasör yapısıyla aktarıldı."
                                : $"{captured.DisplayName} içinde aktarılacak HTTP/HTTPS yer imi bulunamadı.",
                            "İçe Aktarım", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "İçe aktarım hatası:\n" + ex.Message, "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                });
            }
        }

        menu.Show(anchor, new Point(0, anchor.Height));
    }

    private void ImportFromFile()
    {
        using var ofd = new OpenFileDialog
        {
            Title = "Yer İmi Dosyası Seç (Chrome, Edge, Firefox HTML veya JSON)",
            Filter = "Yer İmi Dosyaları|*.html;*.htm;*.json|Tüm Dosyalar|*.*"
        };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            int count = ImportService.ImportBookmarksFromFile(ofd.FileName, _ctx.Bookmarks);
            PersistAndRefresh();
            MessageBox.Show(this,
                count > 0
                    ? $"{count} yer imi klasör yapısıyla başarıyla içe aktarıldı."
                    : "Seçilen dosyada geçerli HTTP/HTTPS yer imi bulunamadı.",
                "İçe Aktarım", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "İçe aktarım hatası:\n" + ex.Message, "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ExportBookmarksHtml()
    {
        using var sfd = new SaveFileDialog
        {
            Title = "Yer İmlerini HTML Olarak Dışa Aktar",
            Filter = "HTML Yer İmleri|*.html",
            FileName = $"ED_Browser_Yer_Imleri_{DateTime.Now:yyyyMMdd}.html"
        };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            ImportService.ExportBookmarksToHtml(_ctx.Bookmarks, sfd.FileName);
            MessageBox.Show(this, $"Yer imleri dışa aktarıldı:\n{sfd.FileName}", "Dışa Aktarım", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Dışa aktarım hatası:\n" + ex.Message, "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static bool FolderExistsInTree(List<BookmarkItem> list, string folderId)
    {
        foreach (var it in list)
        {
            if (it.IsFolder && (it.Id == folderId || FolderExistsInTree(it.Children, folderId)))
                return true;
        }
        return false;
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 跨文件的播放书签库（1.53.0）。
    /// <para>
    /// 窗口只接收主窗体给的快照和回调，不直接读盘。选择用「完整路径 + 书签 ID」作键；
    /// 旧文件的书签也能改备注 / 删除，只有跳转要求它正是当前已加载的本地文件。
    /// </para>
    /// </summary>
    internal sealed class BookmarkLibraryDialog : Form
    {
        private const int DesignWidth = 1080;
        private const int DesignHeight = 560;

        private readonly Func<PlaybackBookmarkKey, bool> _rename;
        private readonly Func<IReadOnlyList<PlaybackBookmarkKey>, bool> _delete;
        private readonly Func<PlaybackBookmarkKey, bool> _jump;

        private readonly Label _summary = new Label();
        private readonly TextBox _search = new TextBox();
        private readonly Label _hint = new Label();
        private readonly Label _notice = new Label();
        private readonly Label _empty = new Label();
        private readonly ListView _list = new ListView();
        private readonly Button _renameButton = new Button();
        private readonly Button _jumpButton = new Button();
        private readonly Button _deleteButton = new Button();
        private readonly Button _closeButton = new Button();

        private readonly List<PlaybackBookmarkLibraryEntry> _allRows =
            new List<PlaybackBookmarkLibraryEntry>();
        private readonly List<PlaybackBookmarkLibraryEntry> _rows =
            new List<PlaybackBookmarkLibraryEntry>();

        private BookmarkLibrarySortField _sortField = BookmarkLibrarySortField.FileName;
        private bool _sortDescending;
        private bool _canModify;
        private string? _jumpablePath;
        private bool _refreshing;
        private bool _layingOut;
        private bool _firstView = true;

        internal BookmarkLibraryDialog(
            Func<PlaybackBookmarkKey, bool> rename,
            Func<IReadOnlyList<PlaybackBookmarkKey>, bool> delete,
            Func<PlaybackBookmarkKey, bool> jump)
        {
            _rename = rename ?? throw new ArgumentNullException(nameof(rename));
            _delete = delete ?? throw new ArgumentNullException(nameof(delete));
            _jump = jump ?? throw new ArgumentNullException(nameof(jump));

            Text = "播放书签库";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            MinimumSize = new Size(880, 480);
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _summary.AutoSize = true;

            _search.AccessibleName = "搜索播放书签";
            _search.PlaceholderText = "搜索文件名、路径或备注；空格分隔多个词";
            _search.TextChanged += (s, e) => RebuildVisible(CurrentSelectedKeys(), allowFallback: false, selectFirst: false);

            _hint.AutoSize = true;
            _notice.AutoSize = true;
            _notice.Visible = false;

            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.MultiSelect = true;
            _list.HideSelection = false;
            _list.HeaderStyle = ColumnHeaderStyle.Clickable;
            _list.ShowItemToolTips = true;
            _list.Columns.Add("文件名", 210);
            _list.Columns.Add("路径", 320);
            _list.Columns.Add("时间", 95);
            _list.Columns.Add("备注", 400);
            _list.ColumnClick += (s, e) => SortByColumn(e.Column);
            _list.SelectedIndexChanged += (s, e) =>
            {
                if (!_refreshing) UpdateButtons();
            };
            _list.DoubleClick += (s, e) => JumpSelected();

            _empty.TextAlign = ContentAlignment.MiddleCenter;

            _renameButton.Text = "改备注…";
            _jumpButton.Text = "跳转";
            _deleteButton.Text = "删除所选…";
            _closeButton.Text = "关闭";

            _renameButton.Click += (s, e) => RenameSelected();
            _jumpButton.Click += (s, e) => JumpSelected();
            _deleteButton.Click += (s, e) => DeleteSelected();
            _closeButton.Click += (s, e) => Close();

            Controls.AddRange(new Control[]
            {
                _summary, _search, _hint, _notice, _list, _empty,
                _renameButton, _jumpButton, _deleteButton, _closeButton
            });

            CancelButton = _closeButton;
            ApplyDpiLayout();
            UpdateButtons();
        }

        /// <summary>
        /// 主窗体每次刷新都给全量非空书签快照。数据和播放状态变化时保留仍存在的选择；
        /// 所选行被删掉（或改备注后被当前搜索筛掉）时选原位置之后的第一条幸存行，没有就选前一条。
        /// 只有第一次看到数据时自动选第一行；空表没有选择。
        /// </summary>
        internal void RefreshView(
            IReadOnlyList<PlaybackBookmarkLibraryEntry>? entries,
            bool canModify,
            string? jumpablePath,
            string? notice)
        {
            if (IsDisposed) return;

            var previousKeys = CurrentSelectedKeys();
            _canModify = canModify;
            _jumpablePath = string.IsNullOrWhiteSpace(jumpablePath) ? null : jumpablePath;

            _notice.Text = notice ?? string.Empty;
            _notice.Visible = _notice.Text.Length > 0;

            _allRows.Clear();
            if (entries != null)
            {
                foreach (var entry in entries)
                    if (entry != null) _allRows.Add(entry);
            }

            RebuildVisible(previousKeys, allowFallback: true, selectFirst: _firstView);
            _firstView = false;
            ApplyDpiLayout();
        }

        private void RebuildVisible(HashSet<PlaybackBookmarkKey> preferredKeys,
            bool allowFallback, bool selectFirst)
        {
            // 先记下旧可见行里最靠前的选中位置；删除多条后要选这个位置之后的第一条幸存行。
            var oldVisible = _rows.ToList();
            var hadSelection = preferredKeys.Count > 0;
            var fallbackIndex = oldVisible.Count;

            for (var i = 0; i < oldVisible.Count; i++)
            {
                if (!preferredKeys.Contains(oldVisible[i].Key)) continue;
                fallbackIndex = i;
                break;
            }

            var sorted = BookmarkLibraryView.Apply(
                _allRows, _search.Text, _sortField, _sortDescending);
            _rows.Clear();
            _rows.AddRange(sorted);

            _refreshing = true;
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();

                foreach (var entry in _rows)
                {
                    var fileName = Path.GetFileName(entry.FilePath);
                    var time = MainForm.BookmarkTimeText(entry.Bookmark.PositionMs);
                    var item = new ListViewItem(fileName.Length == 0 ? entry.FilePath : fileName)
                    {
                        Tag = entry,
                        ToolTipText = entry.FilePath
                    };
                    item.SubItems.Add(entry.FilePath);
                    item.SubItems.Add(time);
                    item.SubItems.Add(entry.Bookmark.Note);
                    _list.Items.Add(item);
                }

                var selectedAny = false;
                for (var i = 0; i < _rows.Count; i++)
                {
                    if (!preferredKeys.Contains(_rows[i].Key)) continue;
                    _list.Items[i].Selected = true;
                    if (!selectedAny) _list.Items[i].Focused = true;
                    selectedAny = true;
                }

                if (!selectedAny && allowFallback && hadSelection && _rows.Count > 0)
                {
                    var target = Math.Min(fallbackIndex, _rows.Count - 1);
                    _list.Items[target].Selected = true;
                    _list.Items[target].Focused = true;
                    _list.EnsureVisible(target);
                    selectedAny = true;
                }
                else if (!selectedAny && selectFirst && _rows.Count > 0)
                {
                    _list.Items[0].Selected = true;
                    _list.Items[0].Focused = true;
                    _list.EnsureVisible(0);
                }
            }
            finally
            {
                _list.EndUpdate();
                _refreshing = false;
            }

            _summary.Text = $"共 {_allRows.Count} 条书签 / {BookmarkLibraryView.CountFiles(_allRows)} 个文件；"
                            + $"当前显示 {_rows.Count} 条";
            _hint.Text = _jumpablePath == null
                ? "跳转只对当前已加载的本地文件生效；先播放对应文件，再回来选择它的书签。"
                : "只有选中与当前播放文件相同路径的书签才能跳转；不会切歌、改列表或自动播放。";
            _empty.Text = _allRows.Count == 0
                ? "还没有可显示的播放书签。播放本地文件时按 Ctrl+B 可以添加。"
                : "当前搜索没有匹配的书签。";
            _list.Visible = _rows.Count > 0;
            _empty.Visible = _rows.Count == 0;

            UpdateButtons();
        }

        private HashSet<PlaybackBookmarkKey> CurrentSelectedKeys()
        {
            var keys = new HashSet<PlaybackBookmarkKey>();

            if (_list.SelectedItems.Count == 0) return keys;

            foreach (ListViewItem item in _list.SelectedItems)
            {
                if (item.Tag is PlaybackBookmarkLibraryEntry entry) keys.Add(entry.Key);
            }

            return keys;
        }

        private List<PlaybackBookmarkLibraryEntry> SelectedEntries()
        {
            var selected = new List<PlaybackBookmarkLibraryEntry>();

            foreach (ListViewItem item in _list.SelectedItems)
            {
                if (item.Tag is PlaybackBookmarkLibraryEntry entry) selected.Add(entry);
            }

            selected.Sort((left, right) =>
                _rows.IndexOf(left).CompareTo(_rows.IndexOf(right)));
            return selected;
        }

        private void UpdateButtons()
        {
            var selected = SelectedEntries();
            var one = selected.Count == 1;
            var jumpable = one && _jumpablePath != null &&
                           string.Equals(selected[0].FilePath, _jumpablePath, StringComparison.OrdinalIgnoreCase);

            _renameButton.Enabled = one && _canModify;
            _jumpButton.Enabled = jumpable;
            _deleteButton.Enabled = selected.Count > 0 && _canModify;
        }

        private void RenameSelected()
        {
            var selected = SelectedEntries();
            if (selected.Count != 1 || !_renameButton.Enabled) return;
            _rename(selected[0].Key);
        }

        private void JumpSelected()
        {
            var selected = SelectedEntries();
            if (selected.Count != 1 || !_jumpButton.Enabled) return;
            _jump(selected[0].Key);
        }

        private void DeleteSelected()
        {
            var selected = SelectedEntries();
            if (selected.Count == 0 || !_deleteButton.Enabled) return;

            IReadOnlyList<PlaybackBookmarkKey> keys = selected.Select(entry => entry.Key).ToArray();
            _delete(keys);
        }

        private void SortByColumn(int column)
        {
            var field = column switch
            {
                0 => BookmarkLibrarySortField.FileName,
                1 => BookmarkLibrarySortField.Path,
                2 => BookmarkLibrarySortField.Time,
                3 => BookmarkLibrarySortField.Note,
                _ => BookmarkLibrarySortField.FileName
            };

            if (_sortField == field)
                _sortDescending = !_sortDescending;
            else
            {
                _sortField = field;
                _sortDescending = false;
            }

            RebuildVisible(CurrentSelectedKeys(), allowFallback: false, selectFirst: false);
        }

        internal void ApplyPalette(ThemePalette palette)
        {
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _summary.ForeColor = palette.ListFore;
            _search.BackColor = palette.ListBack;
            _search.ForeColor = palette.ListFore;
            _hint.ForeColor = palette.HintFore;
            _notice.ForeColor = palette.ErrorFore;
            _empty.ForeColor = palette.HintFore;
            _empty.BackColor = palette.ListBack;
            _list.BackColor = palette.ListBack;
            _list.ForeColor = palette.ListFore;

            foreach (var button in new[] { _renameButton, _jumpButton, _deleteButton, _closeButton })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.MenuBack;
                button.ForeColor = palette.MenuFore;
                button.FlatAppearance.BorderColor = palette.MenuBorder;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyDpiLayout();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            ApplyDpiLayout();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            if (_layingOut || !IsHandleCreated || WindowState == FormWindowState.Minimized)
                return;

            ApplyDpiLayout();
        }

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        private int ButtonWidth(string text) => Math.Max(
            Scaled(82), TextRenderer.MeasureText(text, Font).Width + Scaled(26));

        private void ApplyDpiLayout()
        {
            if (_layingOut) return;
            _layingOut = true;

            try
            {
                var padding = Scaled(14);
                var gap = Scaled(10);
                var smallGap = Scaled(4);
                var buttonHeight = Math.Max(
                    Scaled(30), TextRenderer.MeasureText("改备注…", Font).Height + Scaled(12));
                var searchHeight = Math.Max(
                    Scaled(25), TextRenderer.MeasureText("搜索播放书签", Font).Height + Scaled(8));
                var widths = new[]
                {
                    ButtonWidth("改备注…"), ButtonWidth("跳转"), ButtonWidth("删除所选…"), ButtonWidth("关闭")
                };
                var buttonsWidth = widths.Sum() + gap * (widths.Length - 1);

                var width = Math.Max(
                    ClientSize.Width,
                    Math.Max(Scaled(DesignWidth), padding * 2 + buttonsWidth));
                var height = Math.Max(ClientSize.Height, Scaled(DesignHeight));
                var contentWidth = width - padding * 2;
                var top = padding;

                _summary.Location = new Point(padding, top);
                top = _summary.Bottom + smallGap;

                _search.Bounds = new Rectangle(padding, top, contentWidth, searchHeight);
                top = _search.Bottom + Scaled(3);

                var labels = new[] { _hint, _notice };
                foreach (var label in labels)
                {
                    label.Location = new Point(padding, top);
                    label.MaximumSize = new Size(contentWidth, 0);
                    if (!label.Visible) continue;
                    top = label.Bottom + smallGap;
                }

                var buttonTop = height - padding - buttonHeight;
                var listTop = top + Scaled(6);
                var listBottom = buttonTop - gap;
                var listBounds = new Rectangle(
                    padding, listTop, contentWidth, Math.Max(Scaled(120), listBottom - listTop));

                _list.Bounds = listBounds;
                _empty.Bounds = listBounds;

                var right = width - padding;

                for (var i = widths.Length - 1; i >= 0; i--)
                {
                    right -= widths[i];
                    var button = i switch
                    {
                        0 => _renameButton,
                        1 => _jumpButton,
                        2 => _deleteButton,
                        _ => _closeButton
                    };

                    button.Bounds = new Rectangle(right, buttonTop, widths[i], buttonHeight);
                    right -= gap;
                }

                var fileNameWidth = Scaled(210);
                var pathWidth = Scaled(320);
                var timeWidth = Scaled(95);
                var noteWidth = Math.Max(
                    Scaled(160),
                    contentWidth - fileNameWidth - pathWidth - timeWidth - SystemInformation.VerticalScrollBarWidth);

                _list.Columns[0].Width = fileNameWidth;
                _list.Columns[1].Width = pathWidth;
                _list.Columns[2].Width = timeWidth;
                _list.Columns[3].Width = noteWidth;

                var target = new Size(width, height);
                if (ClientSize != target) ClientSize = target;
            }
            finally
            {
                _layingOut = false;
            }
        }

        // ---- 测试入口 ---------------------------------------------------------

        internal IReadOnlyList<PlaybackBookmarkLibraryEntry> RowsForTest => _rows;

        internal IReadOnlyList<PlaybackBookmarkLibraryEntry> AllRowsForTest => _allRows;

        internal IReadOnlyList<PlaybackBookmarkKey> SelectedKeysForTest =>
            SelectedEntries().Select(entry => entry.Key).ToArray();

        internal string SummaryForTest => _summary.Text;

        internal string HintForTest => _hint.Text;

        internal string NoticeForTest => _notice.Text;

        internal bool NoticeVisibleForTest => _notice.Visible;

        internal string EmptyTextForTest => _empty.Text;

        internal bool EmptyVisibleForTest => _empty.Visible;

        internal TextBox SearchForTest => _search;

        internal ListView ListForTest => _list;

        internal Button RenameButtonForTest => _renameButton;

        internal Button JumpButtonForTest => _jumpButton;

        internal Button DeleteButtonForTest => _deleteButton;

        internal Button CloseButtonForTest => _closeButton;

        internal BookmarkLibrarySortField SortFieldForTest => _sortField;

        internal bool SortDescendingForTest => _sortDescending;

        internal void SelectRowsForTest(params int[] indices)
        {
            _refreshing = true;
            try
            {
                _list.SelectedItems.Clear();
                foreach (var index in indices)
                {
                    if (index < 0 || index >= _rows.Count) continue;
                    _list.Items[index].Selected = true;
                    _list.Items[index].Focused = true;
                }
            }
            finally
            {
                _refreshing = false;
            }

            UpdateButtons();
        }

        internal void SortByColumnForTest(int column) => SortByColumn(column);

        internal void DoubleClickSelectionForTest() => JumpSelected();
    }
}

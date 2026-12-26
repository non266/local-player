using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 「当前文件的播放书签」窗口（1.52.0）。
    /// <para>
    /// 只显示主窗体给它的当前文件与书签快照；添加、跳转、改备注、删除都交回主窗体。
    /// 这样换歌 / 停止之后不会拿旧行号去改另一个文件。窗口不模态，播放可以继续。
    /// </para>
    /// </summary>
    internal sealed class PlaybackBookmarksDialog : Form
    {
        private const int DesignWidth = 760;
        private const int DesignHeight = 440;

        private readonly Func<bool> _addCurrent;
        private readonly Func<string?, PlaybackBookmark, bool> _jump;
        private readonly Func<string?, PlaybackBookmark, bool> _rename;
        private readonly Func<string?, PlaybackBookmark, bool> _delete;

        private readonly Label _summary = new Label();
        private readonly Label _hint = new Label();
        private readonly Label _notice = new Label();
        private readonly Label _empty = new Label();
        private readonly ListView _list = new ListView();
        private readonly Button _addButton = new Button();
        private readonly Button _jumpButton = new Button();
        private readonly Button _renameButton = new Button();
        private readonly Button _deleteButton = new Button();
        private readonly Button _closeButton = new Button();

        private readonly List<PlaybackBookmark> _rows = new List<PlaybackBookmark>();
        private string? _filePath;
        private string? _selectedId;
        private string? _preferredId;
        private int _fallbackIndex = -1;
        private bool _refreshing;
        private bool _layingOut;
        private bool _canAdd;
        private bool _canJump;
        private bool _canModify;

        internal PlaybackBookmarksDialog(
            Func<bool> addCurrent,
            Func<string?, PlaybackBookmark, bool> jump,
            Func<string?, PlaybackBookmark, bool> rename,
            Func<string?, PlaybackBookmark, bool> delete)
        {
            _addCurrent = addCurrent ?? throw new ArgumentNullException(nameof(addCurrent));
            _jump = jump ?? throw new ArgumentNullException(nameof(jump));
            _rename = rename ?? throw new ArgumentNullException(nameof(rename));
            _delete = delete ?? throw new ArgumentNullException(nameof(delete));

            Text = "当前文件的播放书签";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            MinimumSize = new Size(620, 360);
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _summary.AutoSize = true;
            _hint.AutoSize = true;
            _hint.Text = "书签只记本地文件的时间点和可选备注；添加、改备注都不会暂停或改变播放位置。";
            _notice.AutoSize = true;
            _notice.Visible = false;

            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.MultiSelect = false;
            _list.HideSelection = false;
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _list.ShowItemToolTips = true;
            _list.Columns.Add("时间", 110);
            _list.Columns.Add("备注", 540);
            _list.SelectedIndexChanged += (s, e) => OnSelectionChanged();
            _list.DoubleClick += (s, e) => JumpSelected();

            _empty.TextAlign = ContentAlignment.MiddleCenter;
            _empty.Text = "这个文件还没有书签";

            _addButton.Text = "添加当前时间…";
            _jumpButton.Text = "跳转";
            _renameButton.Text = "改备注…";
            _deleteButton.Text = "删除";
            _closeButton.Text = "关闭";

            _addButton.Click += (s, e) => InvokeAdd();
            _jumpButton.Click += (s, e) => JumpSelected();
            _renameButton.Click += (s, e) => InvokeForSelection(_rename);
            _deleteButton.Click += (s, e) => DeleteSelected();
            _closeButton.Click += (s, e) => Close();

            Controls.AddRange(new Control[]
            {
                _summary, _hint, _notice, _list, _empty,
                _addButton, _jumpButton, _renameButton, _deleteButton, _closeButton
            });

            CancelButton = _closeButton;
            ApplyDpiLayout();
            UpdateButtons();
        }

        /// <summary>
        /// 主窗体刷新当前文件时调这里。选择按稳定 ID 保留；书签被删或换了文件时选原位置
        /// 的相邻项，没有则由第一项接手。空表时没有任何选择与可操作按钮。
        /// </summary>
        internal void RefreshView(
            string? filePath, string? displayName, IReadOnlyList<PlaybackBookmark>? bookmarks,
            bool canAdd, bool canJump, bool canModify, string? notice)
        {
            if (IsDisposed) return;

            var oldId = _preferredId ?? _selectedId;
            var oldFallback = _fallbackIndex;
            var oldPath = _filePath;

            _filePath = filePath;
            _canAdd = canAdd;
            _canJump = canJump;
            _canModify = canModify;

            _rows.Clear();
            if (bookmarks != null)
            {
                foreach (var bookmark in bookmarks)
                    if (bookmark != null) _rows.Add(bookmark);
            }

            _summary.Text = string.IsNullOrWhiteSpace(filePath)
                ? "当前没有可显示书签的本地文件"
                : (string.IsNullOrWhiteSpace(displayName) ? "当前文件" : displayName)
                  + $" · {_rows.Count} / {PlaybackBookmarks.MaximumBookmarksPerFile} 条书签";

            _hint.Visible = !string.IsNullOrWhiteSpace(filePath);
            _notice.Text = notice ?? string.Empty;
            _notice.Visible = _notice.Text.Length > 0;

            _empty.Text = string.IsNullOrWhiteSpace(filePath)
                ? "先播放一个本地文件，再打开这里管理它的书签。"
                : "这个文件还没有书签，可以用「添加当前时间…」记下现在的位置。";

            _refreshing = true;
            _list.BeginUpdate();

            try
            {
                _list.Items.Clear();

                foreach (var bookmark in _rows)
                {
                    var time = TimeFormatter.FormatWithHours(
                        TimeSpan.FromMilliseconds(bookmark.PositionMs));
                    var item = new ListViewItem(time) { Tag = bookmark };
                    item.SubItems.Add(bookmark.Note);
                    item.ToolTipText = bookmark.Note.Length == 0
                        ? time + Environment.NewLine + "（无备注）"
                        : time + Environment.NewLine + bookmark.Note;
                    _list.Items.Add(item);
                }
            }
            finally
            {
                _list.EndUpdate();
                _refreshing = false;
            }

            var target = -1;

            if (!string.IsNullOrEmpty(oldId))
            {
                for (var i = 0; i < _rows.Count; i++)
                {
                    if (_rows[i].Id != oldId) continue;
                    target = i;
                    break;
                }
            }

            if (target < 0 && _rows.Count > 0)
            {
                target = oldFallback >= 0
                    ? Math.Min(oldFallback, _rows.Count - 1)
                    : 0;
            }

            if (target >= 0)
            {
                _list.Items[target].Selected = true;
                _list.Items[target].Focused = true;
                _list.EnsureVisible(target);
                _selectedId = _rows[target].Id;
            }
            else
            {
                _selectedId = null;
            }

            _list.Visible = _rows.Count > 0;
            _empty.Visible = _rows.Count == 0;

            // 换到另一个文件后，删除回退位置不再属于这一页。
            if (!string.Equals(oldPath, filePath, StringComparison.OrdinalIgnoreCase))
                _fallbackIndex = -1;

            UpdateButtons();
            ApplyDpiLayout();
        }

        private void OnSelectionChanged()
        {
            if (_refreshing) return;

            _selectedId = SelectedBookmark()?.Id;
            UpdateButtons();
        }

        private PlaybackBookmark? SelectedBookmark()
        {
            if (_selectedId == null) return null;
            foreach (var bookmark in _rows)
                if (bookmark.Id == _selectedId) return bookmark;
            return null;
        }

        private void UpdateButtons()
        {
            var hasSelection = SelectedBookmark() != null;

            _addButton.Enabled = _canAdd && _canModify;
            _jumpButton.Enabled = hasSelection && _canJump;
            _renameButton.Enabled = hasSelection && _canModify;
            _deleteButton.Enabled = hasSelection && _canModify;
        }

        private void InvokeAdd()
        {
            if (!_addButton.Enabled) return;
            _preferredId = _selectedId;
            _fallbackIndex = -1;

            try
            {
                _addCurrent();
            }
            finally
            {
                _preferredId = null;
                _fallbackIndex = -1;
            }
        }

        private void JumpSelected()
        {
            var selected = SelectedBookmark();
            if (selected == null || !_jumpButton.Enabled) return;
            _jump(_filePath, selected);
        }

        private void InvokeForSelection(Func<string?, PlaybackBookmark, bool> action)
        {
            var selected = SelectedBookmark();
            if (selected == null) return;

            _preferredId = selected.Id;
            _fallbackIndex = -1;

            try
            {
                action(_filePath, selected);
            }
            finally
            {
                _preferredId = null;
                _fallbackIndex = -1;
            }
        }

        private void DeleteSelected()
        {
            var selected = SelectedBookmark();
            if (selected == null || !_deleteButton.Enabled) return;

            var index = _rows.FindIndex(item => item.Id == selected.Id);
            _preferredId = selected.Id;
            _fallbackIndex = Math.Max(0, index);

            try
            {
                _delete(_filePath, selected);
            }
            finally
            {
                _preferredId = null;
                _fallbackIndex = -1;
            }
        }

        internal void ApplyPalette(ThemePalette palette)
        {
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _summary.ForeColor = palette.ListFore;
            _hint.ForeColor = palette.HintFore;
            _notice.ForeColor = palette.ErrorFore;
            _empty.ForeColor = palette.HintFore;
            _empty.BackColor = palette.ListBack;
            _list.BackColor = palette.ListBack;
            _list.ForeColor = palette.ListFore;

            foreach (var button in new[]
                     {
                         _addButton, _jumpButton, _renameButton, _deleteButton, _closeButton
                     })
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
                var labels = new[] { _summary, _hint, _notice };
                var buttonHeight = Math.Max(
                    Scaled(30), TextRenderer.MeasureText("添加当前时间…", Font).Height + Scaled(12));
                var widths = new[]
                {
                    ButtonWidth("添加当前时间…"), ButtonWidth("跳转"), ButtonWidth("改备注…"),
                    ButtonWidth("删除"), ButtonWidth("关闭")
                };

                var width = Math.Max(
                    ClientSize.Width,
                    Math.Max(Scaled(DesignWidth), padding * 2 + Sum(widths) + gap * (widths.Length - 1)));
                var height = Math.Max(ClientSize.Height, Scaled(DesignHeight));
                var contentWidth = width - padding * 2;

                var top = padding;

                foreach (var label in labels)
                {
                    label.Location = new Point(padding, top);
                    label.MaximumSize = new Size(contentWidth, 0);
                    if (!label.Visible) continue;
                    top = label.Bottom + Scaled(4);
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
                        0 => _addButton,
                        1 => _jumpButton,
                        2 => _renameButton,
                        3 => _deleteButton,
                        _ => _closeButton
                    };

                    button.Bounds = new Rectangle(right, buttonTop, widths[i], buttonHeight);
                    right -= gap;
                }

                _list.Columns[0].Width = Scaled(110);
                _list.Columns[1].Width = Math.Max(
                    Scaled(160),
                    contentWidth - _list.Columns[0].Width - SystemInformation.VerticalScrollBarWidth);

                var target = new Size(width, height);
                if (ClientSize != target) ClientSize = target;
            }
            finally
            {
                _layingOut = false;
            }
        }

        private static int Sum(int[] values)
        {
            var total = 0;
            foreach (var value in values) total += value;
            return total;
        }

        // ---- 测试入口 ---------------------------------------------------------

        internal IReadOnlyList<PlaybackBookmark> RowsForTest => _rows;

        internal string? SelectedIdForTest => _selectedId;

        internal IReadOnlyList<PlaybackBookmark> SelectedRowsForTest
        {
            get
            {
                var selected = new List<PlaybackBookmark>();
                var bookmark = SelectedBookmark();
                if (bookmark != null) selected.Add(bookmark);
                return selected;
            }
        }

        internal string SummaryForTest => _summary.Text;

        internal string NoticeForTest => _notice.Text;

        internal bool NoticeVisibleForTest => _notice.Visible;

        internal string EmptyTextForTest => _empty.Text;

        internal bool EmptyVisibleForTest => _empty.Visible;

        internal ListView ListForTest => _list;

        internal Button AddButtonForTest => _addButton;

        internal Button JumpButtonForTest => _jumpButton;

        internal Button RenameButtonForTest => _renameButton;

        internal Button DeleteButtonForTest => _deleteButton;

        internal Button CloseButtonForTest => _closeButton;

        internal void SelectRowForTest(int index)
        {
            if (index < 0 || index >= _rows.Count) return;

            _list.SelectedItems.Clear();
            _list.Items[index].Selected = true;
            _list.Items[index].Focused = true;
            _selectedId = _rows[index].Id;
            UpdateButtons();
        }
    }
}

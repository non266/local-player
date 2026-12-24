using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>队列窗口的一行：路径只给选择 / 操作核对用，标题与位置只供显示。</summary>
    internal sealed class PlaybackQueueRow
    {
        internal PlaybackQueueRow(string path, string title, string detail)
        {
            Path = path;
            Title = title;
            Detail = detail;
        }

        internal string Path { get; }

        internal string Title { get; }

        internal string Detail { get; }
    }

    /// <summary>
    /// 「下一首队列」窗口：按实际播放顺序列出队里的条目（1.47.0）；
    /// 1.50.0 支持多选成块移动 / 拖动、批量移除以及窗口内的撤销 / 重做。
    /// <para>
    /// 窗口<b>不直接改队列</b>：它把所选路径交给主窗体，由主窗体在操作发生时重新查
    /// 当前队序与真实下标，再刷新界面。队列只活在内存里，但会随会话快照 v3 保存 / 恢复；
    /// 窗口内的撤销只属于这个窗口，不写设置、不进快照，关闭即丢。
    /// </para>
    /// </summary>
    internal sealed partial class PlaybackQueueDialog : Form
    {
        private const int DesignWidth = 980;
        private const int DesignHeight = 520;

        private readonly Func<IReadOnlyList<string>, bool> _remove;
        private readonly Func<IReadOnlyList<string>, int, bool> _moveBy;
        private readonly Func<IReadOnlyList<string>, string?, bool> _moveBefore;
        private readonly Func<bool> _clear;
        private readonly Func<IReadOnlyList<string>, IReadOnlyList<string>, bool> _restore;
        private readonly List<QueueEditEntry> _undo = new List<QueueEditEntry>();
        private readonly List<QueueEditEntry> _redo = new List<QueueEditEntry>();

        private readonly Label _summary = new Label();
        private readonly Label _hint = new Label();
        private readonly Label _empty = new Label();
        private readonly ListView _list = new ListView();
        private readonly Button _up = new Button();
        private readonly Button _down = new Button();
        private readonly Button _removeButton = new Button();
        private readonly Button _clearButton = new Button();
        private readonly Button _undoButton = new Button();
        private readonly Button _redoButton = new Button();
        private readonly Button _close = new Button();

        private readonly HashSet<string> _selectedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private IReadOnlyList<PlaybackQueueRow> _rows = Array.Empty<PlaybackQueueRow>();
        private string? _focusPath;
        private bool _layingOut;
        private bool _refreshing;
        private bool _editInProgress;
        private bool _draggingRows;

        internal PlaybackQueueDialog(
            IReadOnlyList<PlaybackQueueRow> rows,
            Func<IReadOnlyList<string>, bool> remove,
            Func<IReadOnlyList<string>, int, bool> moveBy,
            Func<IReadOnlyList<string>, string?, bool> moveBefore,
            Func<bool> clear,
            Func<IReadOnlyList<string>, IReadOnlyList<string>, bool> restore)
        {
            _remove = remove ?? throw new ArgumentNullException(nameof(remove));
            _moveBy = moveBy ?? throw new ArgumentNullException(nameof(moveBy));
            _moveBefore = moveBefore ?? throw new ArgumentNullException(nameof(moveBefore));
            _clear = clear ?? throw new ArgumentNullException(nameof(clear));
            _restore = restore ?? throw new ArgumentNullException(nameof(restore));

            Text = "下一首队列";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            MinimumSize = new Size(760, 420);
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _summary.AutoSize = true;
            _hint.AutoSize = true;
            _hint.Text = "这里只调整下一首播放的顺序；队列随会话快照保存，不改播放列表，也不立即播放。"
                           + " 拖动行可整块换位，Ctrl+Z / Ctrl+Y 撤销 / 重做。";

            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.MultiSelect = true;
            _list.HideSelection = false;
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _list.ShowItemToolTips = true;
            _list.AllowDrop = true;
            _list.Columns.Add("#", 50);
            _list.Columns.Add("标题", 300);
            _list.Columns.Add("位置", 420);
            _list.SelectedIndexChanged += (s, e) => OnListSelectionChanged();
            _list.ItemDrag += OnRowDrag;
            _list.DragOver += OnRowsDragOver;
            _list.DragDrop += OnRowsDragDrop;
            _list.DragLeave += (s, e) => _list.InsertionMark.Index = -1;

            _empty.TextAlign = ContentAlignment.MiddleCenter;
            _empty.Text = "下一首队列现在是空的";

            _up.Text = "上移";
            _down.Text = "下移";
            _removeButton.Text = "移除所选";
            _clearButton.Text = "清空队列";
            _undoButton.Text = "撤销";
            _redoButton.Text = "重做";
            _close.Text = "关闭";

            _up.Click += (s, e) => MoveSelectedBy(-1);
            _down.Click += (s, e) => MoveSelectedBy(1);
            _removeButton.Click += (s, e) => RemoveSelected();
            _clearButton.Click += (s, e) => ClearAll();
            _undoButton.Click += (s, e) => UndoEdit();
            _redoButton.Click += (s, e) => RedoEdit();
            _close.Click += (s, e) => Close();

            Controls.AddRange(new Control[]
            {
                _summary, _hint, _list, _empty,
                _up, _down, _removeButton, _clearButton, _undoButton, _redoButton, _close
            });

            CancelButton = _close;

            RefreshRows(rows);
            ApplyDpiLayout();
        }

        /// <summary>
        /// 用主窗体刚读出的真实队序重画。选择按路径保留相交部分，路径不在新队里就清掉；
        /// 不是本窗口动作造成、且路径序列确实变了的刷新会清空撤销 / 重做。
        /// </summary>
        internal void RefreshRows(IReadOnlyList<PlaybackQueueRow>? rows)
        {
            if (IsDisposed) return;

            var before = CurrentPaths();
            var next = new List<PlaybackQueueRow>();

            if (rows != null)
            {
                foreach (var row in rows)
                {
                    if (row == null || string.IsNullOrWhiteSpace(row.Path)) continue;
                    next.Add(row);
                }
            }

            var after = next.Select(row => row.Path).ToList();
            var sequenceChanged = !PathsEqual(before, after);
            _rows = next;

            if (!_editInProgress && sequenceChanged) ClearHistory();

            var available = new HashSet<string>(after, StringComparer.OrdinalIgnoreCase);
            _selectedPaths.RemoveWhere(path => !available.Contains(path));

            if (_focusPath != null && !_selectedPaths.Contains(_focusPath)) _focusPath = null;
            if (_focusPath == null) _focusPath = FirstSelectedPath();

            _refreshing = true;
            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();

                for (var i = 0; i < _rows.Count; i++)
                {
                    var entry = _rows[i];
                    var item = new ListViewItem((i + 1).ToString())
                    {
                        Tag = entry.Path,
                        ToolTipText = entry.Title + Environment.NewLine + entry.Detail
                    };

                    item.SubItems.Add(entry.Title);
                    item.SubItems.Add(entry.Detail);
                    _list.Items.Add(item);
                }
            }
            finally
            {
                _list.EndUpdate();
                _refreshing = false;
            }

            _list.Visible = _rows.Count > 0;
            _empty.Visible = _rows.Count == 0;
            SyncListSelection();
        }

        private void OnListSelectionChanged()
        {
            if (_refreshing) return;

            _selectedPaths.Clear();

            foreach (ListViewItem item in _list.SelectedItems)
            {
                if (item.Tag is string path) _selectedPaths.Add(path);
            }

            var focused = _list.FocusedItem?.Tag as string;

            if (focused != null && _selectedPaths.Contains(focused))
                _focusPath = focused;
            else if (_focusPath == null || !_selectedPaths.Contains(_focusPath))
                _focusPath = FirstSelectedPath();

            UpdateButtons();
        }

        private IReadOnlyList<string> CurrentPaths() => _rows.Select(row => row.Path).ToList();

        private IReadOnlyList<string> SelectedPaths()
        {
            var selected = new List<string>();
            foreach (var row in _rows)
                if (_selectedPaths.Contains(row.Path)) selected.Add(row.Path);
            return selected;
        }

        private string? FirstSelectedPath()
        {
            foreach (var row in _rows)
                if (_selectedPaths.Contains(row.Path)) return row.Path;
            return null;
        }

        private List<int> SelectedIndices()
        {
            var indices = new List<int>();
            for (var i = 0; i < _rows.Count; i++)
                if (_selectedPaths.Contains(_rows[i].Path)) indices.Add(i);
            return indices;
        }

        private void UpdateButtons()
        {
            var indices = SelectedIndices();
            var hasSelection = indices.Count > 0;

            _up.Enabled = hasSelection && indices[0] > 0;
            _down.Enabled = hasSelection && indices[^1] < _rows.Count - 1;
            _removeButton.Enabled = hasSelection;
            _clearButton.Enabled = _rows.Count > 0;
            _undoButton.Enabled = _undo.Count > 0;
            _redoButton.Enabled = _redo.Count > 0;

            _summary.Text = "共 " + _rows.Count + " / " + PlaybackQueue.Capacity
                            + " 条 · 已选 " + _selectedPaths.Count + " 条 · 队首 → 队尾";
        }

        private void MoveSelectedBy(int delta)
        {
            if (delta != -1 && delta != 1) return;
            var paths = SelectedPaths();
            if (paths.Count == 0) return;

            var before = CurrentPaths();
            _editInProgress = true;

            try
            {
                var accepted = _moveBy(paths, delta);
                var after = CurrentPaths();

                if (accepted && !PathsEqual(before, after))
                    RecordEdit(before, after, paths);
                else if (!PathsEqual(before, after))
                    ClearHistory();
            }
            finally
            {
                _editInProgress = false;
            }

            // 选中项仍是同一批路径；主窗体刷新后按路径重新选中，这里再对齐一次列表显示。
            SyncListSelection();
        }

        private void RemoveSelected()
        {
            var paths = SelectedPaths();
            if (paths.Count == 0) return;

            var before = CurrentPaths();
            var handoff = HandoffAfterRemoving(paths);
            _editInProgress = true;

            try
            {
                var accepted = _remove(paths);
                var after = CurrentPaths();

                if (accepted && !PathsEqual(before, after))
                {
                    RecordEdit(before, after, paths);
                    _selectedPaths.Clear();
                    if (!string.IsNullOrEmpty(handoff)) _selectedPaths.Add(handoff);
                    _focusPath = handoff;
                }
                else if (!PathsEqual(before, after))
                {
                    ClearHistory();
                }
            }
            finally
            {
                _editInProgress = false;
            }

            SyncListSelection();
        }

        private string? HandoffAfterRemoving(IReadOnlyList<string> removedPaths)
        {
            var removed = new HashSet<string>(removedPaths, StringComparer.OrdinalIgnoreCase);
            var lastRemoved = -1;

            for (var i = 0; i < _rows.Count; i++)
                if (removed.Contains(_rows[i].Path)) lastRemoved = i;

            if (lastRemoved < 0) return null;

            for (var i = lastRemoved + 1; i < _rows.Count; i++)
                if (!removed.Contains(_rows[i].Path)) return _rows[i].Path;

            for (var i = lastRemoved - 1; i >= 0; i--)
                if (!removed.Contains(_rows[i].Path)) return _rows[i].Path;

            return null;
        }

        private void ClearAll()
        {
            var before = CurrentPaths();
            if (before.Count == 0) return;

            _editInProgress = true;

            try
            {
                var accepted = _clear();
                var after = CurrentPaths();

                if (accepted && !PathsEqual(before, after))
                {
                    RecordEdit(before, after, before);
                    _selectedPaths.Clear();
                    _focusPath = null;
                }
                else if (!PathsEqual(before, after))
                {
                    ClearHistory();
                }
            }
            finally
            {
                _editInProgress = false;
            }

            SyncListSelection();
        }

        private void SyncListSelection()
        {
            if (IsDisposed) return;

            var available = new HashSet<string>(
                _rows.Select(row => row.Path), StringComparer.OrdinalIgnoreCase);
            _selectedPaths.RemoveWhere(path => !available.Contains(path));

            if (_focusPath != null && !_selectedPaths.Contains(_focusPath)) _focusPath = null;
            if (_focusPath == null) _focusPath = FirstSelectedPath();

            _refreshing = true;

            try
            {
                ListViewItem? focusItem = null;

                foreach (ListViewItem item in _list.Items)
                {
                    var path = item.Tag as string;
                    item.Selected = path != null && _selectedPaths.Contains(path);

                    if (path != null && string.Equals(path, _focusPath, StringComparison.OrdinalIgnoreCase))
                        focusItem = item;
                }

                if (focusItem != null)
                {
                    focusItem.Focused = true;
                    focusItem.EnsureVisible();
                }
            }
            finally
            {
                _refreshing = false;
            }

            UpdateButtons();
        }

        internal static bool PathsEqual(IReadOnlyList<string> left, IReadOnlyList<string> right)
        {
            if (left.Count != right.Count) return false;

            for (var i = 0; i < left.Count; i++)
                if (!string.Equals(left[i], right[i], StringComparison.OrdinalIgnoreCase)) return false;

            return true;
        }

        internal void ApplyPalette(ThemePalette palette)
        {
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _summary.ForeColor = palette.ListFore;
            _hint.ForeColor = palette.HintFore;
            _empty.ForeColor = palette.HintFore;
            _empty.BackColor = palette.ListBack;
            _list.BackColor = palette.ListBack;
            _list.ForeColor = palette.ListFore;

            foreach (var button in new[]
                     {
                         _up, _down, _removeButton, _clearButton,
                         _undoButton, _redoButton, _close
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

        private void ApplyDpiLayout()
        {
            if (_layingOut) return;

            _layingOut = true;

            try
            {
                var padding = Scaled(14);
                var gap = Scaled(10);
                var buttonHeight = Math.Max(
                    Scaled(30), TextRenderer.MeasureText("移除所选", Font).Height + Scaled(12));

                var widths = new[]
                {
                    ButtonWidth("上移"), ButtonWidth("下移"), ButtonWidth("移除所选"),
                    ButtonWidth("清空队列"), ButtonWidth("撤销"), ButtonWidth("重做"),
                    ButtonWidth("关闭")
                };

                var width = Math.Max(
                    ClientSize.Width,
                    Math.Max(Scaled(DesignWidth), padding * 2 + Sum(widths) + gap * (widths.Length - 1)));
                var height = Math.Max(ClientSize.Height, Scaled(DesignHeight));
                var contentWidth = width - padding * 2;

                _summary.Location = new Point(padding, padding);
                _hint.Location = new Point(padding, _summary.Bottom + Scaled(4));
                _hint.MaximumSize = new Size(contentWidth, 0);

                var buttonTop = height - padding - buttonHeight;
                var listTop = _hint.Bottom + Scaled(10);
                var listBottom = buttonTop - gap;
                var listBounds = new Rectangle(
                    padding,
                    listTop,
                    contentWidth,
                    Math.Max(Scaled(120), listBottom - listTop));

                _list.Bounds = listBounds;
                _empty.Bounds = listBounds;

                var right = width - padding;

                for (var i = widths.Length - 1; i >= 0; i--)
                {
                    right -= widths[i];
                    var button = i switch
                    {
                        0 => _up,
                        1 => _down,
                        2 => _removeButton,
                        3 => _clearButton,
                        4 => _undoButton,
                        5 => _redoButton,
                        _ => _close
                    };

                    button.Bounds = new Rectangle(right, buttonTop, widths[i], buttonHeight);
                    right -= gap;
                }

                _list.Columns[0].Width = Scaled(50);
                _list.Columns[1].Width = Math.Max(Scaled(220), (int)Math.Round(contentWidth * 0.42));
                _list.Columns[2].Width = Math.Max(
                    Scaled(200),
                    contentWidth - _list.Columns[0].Width - _list.Columns[1].Width
                    - SystemInformation.VerticalScrollBarWidth);

                var target = new Size(width, height);
                if (ClientSize != target) ClientSize = target;
            }
            finally
            {
                _layingOut = false;
            }
        }

        private int ButtonWidth(string text) => Math.Max(
            Scaled(82), TextRenderer.MeasureText(text, Font).Width + Scaled(26));

        private int Sum(int[] values)
        {
            var total = 0;
            foreach (var value in values) total += value;
            return total;
        }

        // ---- 测试入口 ---------------------------------------------------------

        internal IReadOnlyList<PlaybackQueueRow> RowsForTest => _rows;

        internal IReadOnlyList<string> SelectedPathsForTest => SelectedPaths();

        internal string? SelectedPathForTest =>
            _selectedPaths.Count == 1 ? _selectedPaths.First() : null;

        internal string SummaryForTest => _summary.Text;

        internal string HintForTest => _hint.Text;

        internal string EmptyTextForTest => _empty.Text;

        internal bool EmptyVisibleForTest => _empty.Visible;

        internal ListView ListForTest => _list;

        internal Button UpButtonForTest => _up;

        internal Button DownButtonForTest => _down;

        internal Button RemoveButtonForTest => _removeButton;

        internal Button ClearButtonForTest => _clearButton;

        internal Button UndoButtonForTest => _undoButton;

        internal Button RedoButtonForTest => _redoButton;

        internal Button CloseButtonForTest => _close;

        internal int UndoDepthForTest => _undo.Count;

        internal int RedoDepthForTest => _redo.Count;

        internal bool ProcessShortcutForTest(Keys keyData)
        {
            var message = new Message();
            return ProcessCmdKey(ref message, keyData);
        }

        internal void SelectRowForTest(int index)
        {
            if (index < 0 || index >= _rows.Count) return;

            _selectedPaths.Clear();
            _selectedPaths.Add(_rows[index].Path);
            _focusPath = _rows[index].Path;
            SyncListSelection();
        }

        internal void SelectRowsForTest(params int[] indexes)
        {
            _selectedPaths.Clear();

            foreach (var index in indexes)
                if (index >= 0 && index < _rows.Count) _selectedPaths.Add(_rows[index].Path);

            _focusPath = _selectedPaths.Count == 0 ? null : FirstSelectedPath();
            SyncListSelection();
        }

        internal void ClearSelectionForTest()
        {
            _selectedPaths.Clear();
            _focusPath = null;
            SyncListSelection();
        }
    }
}

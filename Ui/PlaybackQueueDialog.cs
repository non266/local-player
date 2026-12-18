using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>队列窗口的一行：路径只给选择 / 操作核对用，标题与位置只供显示（1.47.0）。</summary>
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
    /// 「下一首队列」窗口（1.47.0）：按实际播放顺序列出队里的条目，只做单条上移 / 下移 /
    /// 移除与整队清空。
    /// <para>
    /// 窗口<b>不直接改队列</b>：它把选中项的路径交给主窗体，由主窗体在操作发生时重新查
    /// 当前队序，再刷新界面。队列仍只活在内存里；这里不写设置、不读标签、不联网、不用计时器。
    /// </para>
    /// </summary>
    internal sealed class PlaybackQueueDialog : Form
    {
        private const int DesignWidth = 860;
        private const int DesignHeight = 520;

        private readonly Action<string> _remove;
        private readonly Action<string, int> _move;
        private readonly Action _clear;

        private readonly Label _summary = new Label();
        private readonly Label _hint = new Label();
        private readonly Label _empty = new Label();
        private readonly ListView _list = new ListView();
        private readonly Button _up = new Button();
        private readonly Button _down = new Button();
        private readonly Button _removeButton = new Button();
        private readonly Button _clearButton = new Button();
        private readonly Button _close = new Button();

        private IReadOnlyList<PlaybackQueueRow> _rows = Array.Empty<PlaybackQueueRow>();
        private string? _selectedPath;
        private string? _preferredPath;
        private bool _layingOut;

        internal PlaybackQueueDialog(
            IReadOnlyList<PlaybackQueueRow> rows,
            Action<string> remove,
            Action<string, int> move,
            Action clear)
        {
            _remove = remove ?? throw new ArgumentNullException(nameof(remove));
            _move = move ?? throw new ArgumentNullException(nameof(move));
            _clear = clear ?? throw new ArgumentNullException(nameof(clear));

            Text = "下一首队列";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            MinimumSize = new Size(700, 420);
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _summary.AutoSize = true;
            _hint.AutoSize = true;
            _hint.Text = "这里只调整下一首播放的顺序；队列只保存在本次运行中，关闭程序后会清空。";

            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.MultiSelect = false;
            _list.HideSelection = false;
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _list.ShowItemToolTips = true;
            _list.Columns.Add("#", 50);
            _list.Columns.Add("标题", 300);
            _list.Columns.Add("位置", 420);
            _list.SelectedIndexChanged += (s, e) => OnListSelectionChanged();

            _empty.TextAlign = ContentAlignment.MiddleCenter;
            _empty.Text = "下一首队列现在是空的";

            _up.Text = "上移";
            _down.Text = "下移";
            _removeButton.Text = "移除所选";
            _clearButton.Text = "清空队列";
            _close.Text = "关闭";

            _up.Click += (s, e) => MoveSelected(-1);
            _down.Click += (s, e) => MoveSelected(1);
            _removeButton.Click += (s, e) => RemoveSelected();
            _clearButton.Click += (s, e) =>
            {
                _selectedPath = null;
                _preferredPath = null;
                _clear();
            };
            _close.Click += (s, e) => Close();

            Controls.AddRange(new Control[]
            {
                _summary, _hint, _list, _empty,
                _up, _down, _removeButton, _clearButton, _close
            });

            CancelButton = _close;

            RefreshRows(rows);
            ApplyDpiLayout();
        }

        /// <summary>用主窗体刚读出的真实队序重画；选中项按路径保留，路径不在新队里就清掉选择。</summary>
        internal void RefreshRows(IReadOnlyList<PlaybackQueueRow>? rows)
        {
            if (IsDisposed) return;

            var previous = _selectedPath;
            var wanted = _preferredPath ?? previous;
            var next = new List<PlaybackQueueRow>();

            if (rows != null)
            {
                foreach (var row in rows)
                {
                    if (row == null || string.IsNullOrWhiteSpace(row.Path)) continue;
                    next.Add(row);
                }
            }

            _rows = next;
            _selectedPath = null;

            _list.BeginUpdate();
            try
            {
                _list.SelectedItems.Clear();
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
            }

            if (!string.IsNullOrEmpty(wanted))
            {
                foreach (ListViewItem item in _list.Items)
                {
                    if (item.Tag is not string path ||
                        !string.Equals(path, wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    item.Selected = true;
                    item.Focused = true;
                    item.EnsureVisible();
                    break;
                }
            }

            _preferredPath = null;
            _list.Visible = _rows.Count > 0;
            _empty.Visible = _rows.Count == 0;
            OnListSelectionChanged();
        }

        private void OnListSelectionChanged()
        {
            _selectedPath = _list.SelectedItems.Count == 1
                ? _list.SelectedItems[0].Tag as string
                : null;

            UpdateButtons();
        }

        private int SelectedIndex()
        {
            if (string.IsNullOrEmpty(_selectedPath)) return -1;

            for (var i = 0; i < _rows.Count; i++)
            {
                if (string.Equals(_rows[i].Path, _selectedPath, StringComparison.OrdinalIgnoreCase))
                    return i;
            }

            return -1;
        }

        private void UpdateButtons()
        {
            var index = SelectedIndex();

            _up.Enabled = index > 0;
            _down.Enabled = index >= 0 && index < _rows.Count - 1;
            _removeButton.Enabled = index >= 0;
            _clearButton.Enabled = _rows.Count > 0;

            _summary.Text = "共 " + _rows.Count + " / " + PlaybackQueue.Capacity
                            + " 条 · 队首 → 队尾";
        }

        private void MoveSelected(int delta)
        {
            var path = _selectedPath;
            if (string.IsNullOrEmpty(path)) return;

            _move(path, delta);
        }

        private void RemoveSelected()
        {
            var path = _selectedPath;
            var index = SelectedIndex();
            if (string.IsNullOrEmpty(path) || index < 0) return;

            // 自己移除时把选择交给原位置的下一条（没有就上一条）；外部变化仍按路径消失清选择。
            _preferredPath = index + 1 < _rows.Count
                ? _rows[index + 1].Path
                : index > 0 ? _rows[index - 1].Path : null;

            try
            {
                _remove(path);
            }
            finally
            {
                _preferredPath = null;
            }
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

            foreach (var button in new[] { _up, _down, _removeButton, _clearButton, _close })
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
                    ButtonWidth("清空队列"), ButtonWidth("关闭")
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

        internal string? SelectedPathForTest => _selectedPath;

        internal string SummaryForTest => _summary.Text;

        internal string EmptyTextForTest => _empty.Text;

        internal bool EmptyVisibleForTest => _empty.Visible;

        internal ListView ListForTest => _list;

        internal Button UpButtonForTest => _up;

        internal Button DownButtonForTest => _down;

        internal Button RemoveButtonForTest => _removeButton;

        internal Button ClearButtonForTest => _clearButton;

        internal Button CloseButtonForTest => _close;

        internal void SelectRowForTest(int index)
        {
            if (index < 0 || index >= _list.Items.Count) return;

            _list.SelectedItems.Clear();
            _list.Items[index].Selected = true;
            _list.Items[index].Focused = true;
            OnListSelectionChanged();
        }
    }
}

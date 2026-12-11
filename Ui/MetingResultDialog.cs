using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// Meting 获取结果窗口（1.42.0）：先看清返回了什么、哪些已经在当前列表里，
    /// 再逐条勾选加入。窗口本身不联网、不改播放列表。
    /// </summary>
    internal sealed class MetingResultDialog : Form
    {
        private const int DesignWidth = 780;
        private const int DesignHeight = 560;

        private readonly MetingFetchResult _result;
        private readonly HashSet<string> _existing;
        private readonly Label _summary = new Label();
        private readonly ListView _list = new ListView();
        private readonly Label _selection = new Label();
        private readonly Button _selectAll = new Button();
        private readonly Button _selectNone = new Button();
        private readonly Button _selectNew = new Button();
        private readonly Button _add = new Button();
        private readonly Button _cancel = new Button();

        private bool _updating;
        private IReadOnlyList<MetingTrack>? _selected;

        internal MetingResultDialog(MetingFetchResult result, IEnumerable<string>? existingPaths)
        {
            _result = result ?? throw new ArgumentNullException(nameof(result));
            _existing = new HashSet<string>(
                existingPaths ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);

            Text = "Meting 获取结果";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            MinimumSize = new Size(560, 360);
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _summary.AutoSize = true;
            _summary.MaximumSize = new Size(Scaled(DesignWidth) - Scaled(32), 0);

            _list.View = View.Details;
            _list.CheckBoxes = true;
            _list.FullRowSelect = true;
            _list.MultiSelect = false;
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _list.HideSelection = false;
            _list.ShowItemToolTips = true;
            _list.Columns.Add("标题", Scaled(440));
            _list.Columns.Add("歌手", Scaled(170));
            _list.Columns.Add("状态", Scaled(90));
            _list.ItemChecked += (s, e) =>
            {
                if (!_updating) UpdateSelection();
            };

            _selection.AutoSize = true;

            _selectAll.Text = "全选";
            _selectAll.Click += (s, e) => SetAllChecked(true);

            _selectNone.Text = "全不选";
            _selectNone.Click += (s, e) => SetAllChecked(false);

            _selectNew.Text = "只选可加入";
            _selectNew.Click += (s, e) => SelectNew();

            _add.Text = "加入所选";
            _add.Click += (s, e) => AcceptSelection();

            _cancel.Text = "取消";
            _cancel.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                _summary, _list, _selection, _selectAll, _selectNone, _selectNew, _add, _cancel
            });

            AcceptButton = _add;
            CancelButton = _cancel;

            BuildItems();
            UpdateSelection();
            ApplyDpiLayout();
        }

        /// <summary>打开窗口；返回选中的曲目（按接口顺序），取消返回 <c>null</c>。</summary>
        internal static IReadOnlyList<MetingTrack>? Show(
            IWin32Window owner,
            ThemePalette palette,
            MetingFetchResult result,
            IEnumerable<string>? existingPaths)
        {
            using var dialog = new MetingResultDialog(result, existingPaths);

            dialog.ApplyPalette(palette);
            dialog.ShowDialog(owner);

            return dialog._selected;
        }

        internal string SummaryForTest => _summary.Text;

        internal string SelectionForTest => _selection.Text;

        internal int CheckedCountForTest => _list.CheckedItems.Count;

        internal bool AddEnabledForTest => _add.Enabled;

        internal IReadOnlyList<MetingTrack>? SelectedForTest => _selected;

        internal void SetAllCheckedForTest(bool value) => SetAllChecked(value);

        internal void SelectNewForTest() => SelectNew();

        internal void AcceptForTest() => AcceptSelection();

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

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        private void BuildItems()
        {
            _updating = true;

            try
            {
                _list.BeginUpdate();

                try
                {
                    foreach (var track in _result.Tracks)
                    {
                        var duplicate = _existing.Contains(track.Url);
                        var item = new ListViewItem(track.Name)
                        {
                            Tag = track,
                            ToolTipText = track.Url,
                            Checked = !duplicate
                        };

                        item.SubItems.Add(string.IsNullOrWhiteSpace(track.Artist) ? "—" : track.Artist);
                        item.SubItems.Add(duplicate ? "已在列表" : "可加入");
                        _list.Items.Add(item);
                    }
                }
                finally
                {
                    _list.EndUpdate();
                }
            }
            finally
            {
                _updating = false;
            }

            var duplicateCount = _result.Tracks.Count(track => _existing.Contains(track.Url));

            var parts = new List<string> { "Meting 返回 " + _result.Tracks.Count + " 项" };

            if (_result.Skipped > 0)
                parts.Add(_result.Skipped + " 项没有播放地址或重复，已跳过");

            if (duplicateCount > 0)
                parts.Add(duplicateCount + " 项已在当前列表");

            if (_result.Truncated)
                parts.Add("服务端超过 " + Meting.MaximumTracks + " 项，只取了前 " + Meting.MaximumTracks + " 项");

            _summary.Text = string.Join("；", parts);
        }

        private void SetAllChecked(bool value)
        {
            _updating = true;

            try
            {
                foreach (ListViewItem item in _list.Items)
                    item.Checked = value;
            }
            finally
            {
                _updating = false;
            }

            UpdateSelection();
        }

        private void SelectNew()
        {
            _updating = true;

            try
            {
                foreach (ListViewItem item in _list.Items)
                {
                    var track = item.Tag as MetingTrack;
                    item.Checked = track != null && !_existing.Contains(track.Url);
                }
            }
            finally
            {
                _updating = false;
            }

            UpdateSelection();
        }

        private void UpdateSelection()
        {
            var count = _list.CheckedItems.Count;

            _selection.Text = "已选 " + count + " / " + _list.Items.Count + " 项";
            _add.Enabled = count > 0;
            _add.Text = count > 0 ? "加入所选（" + count + "）" : "加入所选";
        }

        private void AcceptSelection()
        {
            var selected = _list.Items
                .Cast<ListViewItem>()
                .Where(item => item.Checked)
                .Select(item => item.Tag)
                .OfType<MetingTrack>()
                .ToList();

            if (selected.Count == 0) return;

            _selected = selected;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void ApplyPalette(ThemePalette palette)
        {
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _summary.ForeColor = palette.HintFore;
            _selection.ForeColor = palette.HintFore;
            _list.BackColor = palette.ListBack;
            _list.ForeColor = palette.ListFore;

            foreach (var button in new[] { _selectAll, _selectNone, _selectNew, _add, _cancel })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.MenuBack;
                button.ForeColor = palette.MenuFore;
                button.FlatAppearance.BorderColor = palette.MenuBorder;
            }

            _add.BackColor = palette.Accent;
            _add.ForeColor = palette.MenuFore;
        }

        private void ApplyDpiLayout()
        {
            var padding = Scaled(14);
            var gap = Scaled(10);
            var buttonHeight = Scaled(30);
            var width = Math.Max(ClientSize.Width, Scaled(DesignWidth));
            var height = Math.Max(ClientSize.Height, Scaled(DesignHeight));
            var contentWidth = width - padding * 2;

            _summary.Location = new Point(padding, padding);
            _summary.MaximumSize = new Size(contentWidth, 0);

            _selection.Location = new Point(padding, height - padding - buttonHeight - Scaled(4));

            var buttonWidth = Scaled(96);
            var right = width - padding;

            _cancel.Bounds = new Rectangle(right - buttonWidth,
                height - padding - buttonHeight, buttonWidth, buttonHeight);
            _add.Bounds = new Rectangle(_cancel.Left - gap - buttonWidth,
                _cancel.Top, buttonWidth, buttonHeight);
            _selectNew.Bounds = new Rectangle(padding,
                _cancel.Top, Scaled(104), buttonHeight);
            _selectNone.Bounds = new Rectangle(_selectNew.Right + gap,
                _cancel.Top, Scaled(78), buttonHeight);
            _selectAll.Bounds = new Rectangle(_selectNone.Right + gap,
                _cancel.Top, Scaled(70), buttonHeight);

            var listTop = _summary.Bottom + Scaled(10);
            var listBottom = _selection.Top - Scaled(8);

            _list.Bounds = new Rectangle(
                padding, listTop, contentWidth, Math.Max(Scaled(120), listBottom - listTop));

            _list.Columns[0].Width = Math.Max(Scaled(180), contentWidth - Scaled(270));
            _list.Columns[1].Width = Scaled(170);
            _list.Columns[2].Width = Scaled(90);

            if (ClientSize.Width < Scaled(DesignWidth) || ClientSize.Height < Scaled(DesignHeight))
                ClientSize = new Size(width, height);
        }
    }
}

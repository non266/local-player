using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>Meting 结果应用到当前列表的方式（1.48.0）。</summary>
    internal enum MetingApplyMode
    {
        Append,
        Replace
    }

    /// <summary>预览窗口交回的选择：只含勾选条目和用户点击的动作。</summary>
    internal sealed class MetingResultSelection
    {
        internal MetingResultSelection(
            IReadOnlyList<MetingTrack> tracks, MetingApplyMode mode)
        {
            Tracks = tracks;
            Mode = mode;
        }

        internal IReadOnlyList<MetingTrack> Tracks { get; }

        internal MetingApplyMode Mode { get; }
    }

    /// <summary>
    /// Meting 获取结果窗口（1.42.0）：先看清返回了什么、哪些已经在当前列表里，
    /// 再逐条勾选。1.48.0 起交回「追加」或「覆盖」意图；窗口本身仍不联网、不改播放列表。
    /// </summary>
    internal sealed class MetingResultDialog : Form
    {
        private const int DesignWidth = 920;
        private const int DesignHeight = 580;

        private readonly MetingFetchResult _result;
        private readonly HashSet<string> _existing;
        private readonly Label _summary = new Label();
        private readonly ListView _list = new ListView();
        private readonly Label _selection = new Label();
        private readonly Button _selectAll = new Button();
        private readonly Button _selectNone = new Button();
        private readonly Button _selectNew = new Button();
        private readonly Label _modeHint = new Label();
        private readonly Button _append = new Button();
        private readonly Button _replace = new Button();
        private readonly Button _cancel = new Button();

        private bool _updating;
        private bool _layingOut;
        private MetingResultSelection? _choice;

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

            _selectNew.Text = "只选不在列表的";
            _selectNew.Click += (s, e) => SelectNew();

            _modeHint.AutoSize = true;
            _modeHint.Text = "两个动作都只用已勾选的条目：追加会跳过当前列表已有的；"
                             + "覆盖只替换当前列表，不改歌单库文件，也不自动保存。";

            _append.Text = "追加所选";
            _append.Click += (s, e) => AcceptSelection(MetingApplyMode.Append);

            _replace.Text = "覆盖当前列表…";
            _replace.Click += (s, e) => AcceptSelection(MetingApplyMode.Replace);

            _cancel.Text = "取消";
            _cancel.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                _summary, _modeHint, _list, _selection,
                _selectAll, _selectNone, _selectNew, _append, _replace, _cancel
            });

            AcceptButton = _append;
            CancelButton = _cancel;

            BuildItems();
            UpdateSelection();
            ApplyDpiLayout();
        }

        /// <summary>打开窗口；返回勾选曲目和动作，取消返回 <c>null</c>。</summary>
        internal static MetingResultSelection? Show(
            IWin32Window owner,
            ThemePalette palette,
            MetingFetchResult result,
            IEnumerable<string>? existingPaths)
        {
            using var dialog = new MetingResultDialog(result, existingPaths);

            dialog.ApplyPalette(palette);
            dialog.ShowDialog(owner);

            return dialog._choice;
        }

        internal string SummaryForTest => _summary.Text;

        internal string SelectionForTest => _selection.Text;

        internal int CheckedCountForTest => _list.CheckedItems.Count;

        internal bool AddEnabledForTest => _append.Enabled;

        internal bool ReplaceEnabledForTest => _replace.Enabled;

        internal MetingResultSelection? ChoiceForTest => _choice;

        internal IReadOnlyList<MetingTrack>? SelectedForTest => _choice?.Tracks;

        internal Rectangle SelectionBoundsForTest => _selection.Bounds;

        internal Rectangle AddBoundsForTest => _append.Bounds;

        internal Rectangle ReplaceBoundsForTest => _replace.Bounds;

        internal Rectangle CancelBoundsForTest => _cancel.Bounds;

        internal Rectangle SelectNewBoundsForTest => _selectNew.Bounds;

        internal Rectangle ListBoundsForTest => _list.Bounds;

        internal Rectangle SummaryBoundsForTest => _summary.Bounds;

        internal Rectangle ModeHintBoundsForTest => _modeHint.Bounds;

        internal string ModeHintForTest => _modeHint.Text;

        internal string AddTextForTest => _append.Text;

        internal string ReplaceTextForTest => _replace.Text;

        internal void SetAllCheckedForTest(bool value) => SetAllChecked(value);

        internal void SelectNewForTest() => SelectNew();

        internal void AcceptForTest() => AcceptSelection(MetingApplyMode.Append);

        internal void AcceptForTest(MetingApplyMode mode) => AcceptSelection(mode);

        internal void ClickAppendForTest() => _append.PerformClick();

        internal void ClickReplaceForTest() => _replace.PerformClick();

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

            // 这是可缩放窗口：拉大 / 最大化之后底栏也要跟着贴边。
            // 布局里自己设 ClientSize 会再触发一次 OnResize，靠 _layingOut 挡掉。
            if (_layingOut || !IsHandleCreated || _list.Columns.Count < 3 ||
                WindowState == FormWindowState.Minimized)
            {
                return;
            }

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
                            // 1.48.0：同一勾选集合可以直接追加或覆盖；默认全选。
                            Checked = true
                        };

                        item.SubItems.Add(string.IsNullOrWhiteSpace(track.Artist) ? "—" : track.Artist);
                        item.SubItems.Add(duplicate ? "当前列表已有" : "不在当前列表");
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
            _append.Enabled = count > 0;
            _replace.Enabled = count > 0;
            _append.Text = count > 0 ? "追加所选（" + count + "）" : "追加所选";
            _replace.Text = count > 0
                ? "覆盖当前列表…（" + count + "）"
                : "覆盖当前列表…";
        }

        private void AcceptSelection(MetingApplyMode mode)
        {
            var selected = _list.Items
                .Cast<ListViewItem>()
                .Where(item => item.Checked)
                .Select(item => item.Tag)
                .OfType<MetingTrack>()
                .ToList();

            if (selected.Count == 0) return;

            _choice = new MetingResultSelection(selected, mode);
            DialogResult = DialogResult.OK;
            Close();
        }

        private void ApplyPalette(ThemePalette palette)
        {
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _summary.ForeColor = palette.HintFore;
            _modeHint.ForeColor = palette.HintFore;
            _selection.ForeColor = palette.HintFore;
            _list.BackColor = palette.ListBack;
            _list.ForeColor = palette.ListFore;

            foreach (var button in new[]
                     { _selectAll, _selectNone, _selectNew, _append, _replace, _cancel })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.MenuBack;
                button.ForeColor = palette.MenuFore;
                button.FlatAppearance.BorderColor = palette.MenuBorder;
            }

            _append.BackColor = palette.Accent;
            _append.ForeColor = palette.MenuFore;
            _replace.ForeColor = palette.ErrorFore;
        }

        private void ApplyDpiLayout()
        {
            if (_layingOut) return;

            _layingOut = true;

            try
            {
                var padding = Scaled(14);
                var gap = Scaled(10);

                // 按钮宽度 / 高度按当前字体现量。动作按钮文字会随勾选数变长，
                // 直接按上限 Meting.MaximumTracks（2000）预留，勾选时不用再重排。
                var addSample = "追加所选（" + Meting.MaximumTracks + "）";
                var replaceSample = "覆盖当前列表…（" + Meting.MaximumTracks + "）";
                var buttonHeight = Math.Max(
                    Scaled(30),
                    TextRenderer.MeasureText(addSample, Font).Height + Scaled(12));

                var selectAllWidth = ButtonWidth("全选", 70);
                var selectNoneWidth = ButtonWidth("全不选", 78);
                var selectNewWidth = ButtonWidth("只选不在列表的", 136);
                var addWidth = ButtonWidth(addSample, 112);
                var replaceWidth = ButtonWidth(replaceSample, 174);
                var cancelWidth = ButtonWidth("取消", 88);

                var leftGroupWidth = selectAllWidth + gap + selectNoneWidth + gap + selectNewWidth;
                var rightGroupWidth = addWidth + gap + replaceWidth + gap + cancelWidth;
                var requiredWidth = padding * 2 + leftGroupWidth + gap + rightGroupWidth;

                var width = Math.Max(ClientSize.Width, Math.Max(Scaled(DesignWidth), requiredWidth));
                var height = Math.Max(ClientSize.Height, Scaled(DesignHeight));
                var contentWidth = width - padding * 2;

                _summary.Location = new Point(padding, padding);
                _summary.MaximumSize = new Size(contentWidth, 0);

                _modeHint.Location = new Point(padding, _summary.Bottom + Scaled(6));
                _modeHint.MaximumSize = new Size(contentWidth, 0);

                var buttonTop = height - padding - buttonHeight;

                // 先让计数行按自身高度让位，再拿它的上边算列表底边。
                // 老写法只减 Scaled(4)，AutoSize 标签会直接压进按钮行。
                _selection.Location = new Point(
                    padding,
                    buttonTop - Scaled(6) - _selection.PreferredSize.Height);

                var listTop = _modeHint.Bottom + Scaled(8);
                var listBottom = _selection.Top - Scaled(8);

                _list.Bounds = new Rectangle(
                    padding,
                    listTop,
                    contentWidth,
                    Math.Max(Scaled(120), listBottom - listTop));

                var right = width - padding;

                _cancel.Bounds = new Rectangle(
                    right - cancelWidth, buttonTop, cancelWidth, buttonHeight);
                _replace.Bounds = new Rectangle(
                    _cancel.Left - gap - replaceWidth, buttonTop, replaceWidth, buttonHeight);
                _append.Bounds = new Rectangle(
                    _replace.Left - gap - addWidth, buttonTop, addWidth, buttonHeight);
                _selectNew.Bounds = new Rectangle(
                    padding, buttonTop, selectNewWidth, buttonHeight);
                _selectNone.Bounds = new Rectangle(
                    _selectNew.Right + gap, buttonTop, selectNoneWidth, buttonHeight);
                _selectAll.Bounds = new Rectangle(
                    _selectNone.Right + gap, buttonTop, selectAllWidth, buttonHeight);

                _list.Columns[0].Width = Math.Max(Scaled(180), contentWidth - Scaled(270));
                _list.Columns[1].Width = Scaled(170);
                _list.Columns[2].Width = Scaled(90);

                var target = new Size(width, height);

                if (ClientSize != target)
                    ClientSize = target;
            }
            finally
            {
                _layingOut = false;
            }
        }

        private int ButtonWidth(string text, int designWidth) =>
            Math.Max(Scaled(designWidth), TextRenderer.MeasureText(text, Font).Width + Scaled(24));
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;
using LyricHit = 播放器.Core.LrcApi.LyricHit;

namespace 播放器.Ui
{
    /// <summary>
    /// 在线歌词 / 封面候选手选（1.36.0）。
    /// <para>
    /// 自动获取只能挑一条最像的；同名翻唱、Live、不同版本一起返回时经常挑错。
    /// 这里把服务端这次返回的候选原样列出来：标题、歌手、有没有时间轴、有没有封面，
    /// 选中一条可以预览歌词，再由用户决定用哪一条。
    /// </para>
    /// <para>
    /// 窗口只负责“选哪一条、用不用它的封面”；应用、写缓存、刷新侧栏都在主窗体。
    /// 候选封面只显示“有 / 无”，不在这里批量下载缩略图——一次搜索不该变成 N 次下载。
    /// </para>
    /// </summary>
    internal sealed class OnlineCandidateDialog : Form
    {
        private const int DesignWidth = 780;

        /// <summary>窗口确认后的选择。</summary>
        internal sealed class Choice
        {
            internal Choice(LyricHit hit, bool useLyrics, bool useCover)
            {
                Hit = hit;
                UseLyrics = useLyrics;
                UseCover = useCover;
            }

            internal LyricHit Hit { get; }

            internal bool UseLyrics { get; }

            internal bool UseCover { get; }
        }

        private readonly ListView _list = new ListView();
        private readonly Label _hint = new Label();
        private readonly Label _summary = new Label();
        private readonly TextBox _preview = new TextBox();
        private readonly CheckBox _useLyrics = new CheckBox();
        private readonly CheckBox _useCover = new CheckBox();
        private readonly Button _applyButton = new Button();
        private readonly Button _cancelButton = new Button();

        private readonly IReadOnlyList<LyricHit> _hits;
        private readonly bool _hasCurrentCover;
        private readonly string _serviceLabel;

        private Choice? _result;
        private bool _updatingChecks;
        private LyricHit? _selected;

        /// <summary>只读入口：给冒烟测试看候选条数与选中项。</summary>
        internal IReadOnlyList<LyricHit> CandidatesForTest => _hits;

        internal LyricHit? SelectedForTest => _selected ?? (_hits.Count > 0 ? _hits[0] : null);

        internal string PreviewTextForTest => _preview.Text;

        internal bool UseLyricsForTest => _useLyrics.Checked;

        internal bool UseCoverForTest => _useCover.Checked;

        internal bool ApplyEnabledForTest => _applyButton.Enabled;

        internal static string DescribeLyricsKindForTest(LyricHit hit) => DescribeLyricsKind(hit);

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        internal OnlineCandidateDialog(
            string? title,
            string? artist,
            IReadOnlyList<LyricHit> hits,
            bool hasCurrentCover,
            string? serviceLabel,
            int totalCandidates = 0)
        {
            _hits = hits ?? Array.Empty<LyricHit>();
            _hasCurrentCover = hasCurrentCover;
            _serviceLabel = string.IsNullOrWhiteSpace(serviceLabel) ? "（未填写）" : serviceLabel!;

            Text = "在线候选";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            BuildLayout();

            _hint.Text = "候选来自 LrcApi（" + _serviceLabel + "）；"
                         + "服务端不提供逐条平台来源，界面不编造。"
                         + Environment.NewLine
                         + "自动挑的那条不对时，在这里自己选一条。"
                         + (totalCandidates > _hits.Count
                             ? Environment.NewLine
                               + $"只列排序后的前 {_hits.Count} 条（服务端共返回 {totalCandidates} 条）。"
                             : string.Empty);

            Populate(title, artist);
            OnSelectionChanged();
            ApplyDpiLayout();
        }

        /// <summary>打开窗口并返回用户的选择；取消返回 <c>null</c>。</summary>
        internal static Choice? Show(
            IWin32Window owner,
            ThemePalette palette,
            string? title,
            string? artist,
            IReadOnlyList<LyricHit> hits,
            bool hasCurrentCover,
            string? serviceLabel,
            int totalCandidates = 0)
        {
            using var dialog = new OnlineCandidateDialog(
                title, artist, hits, hasCurrentCover, serviceLabel, totalCandidates);

            dialog.ApplyPalette(palette);
            dialog.ShowDialog(owner);

            return dialog._result;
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

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            // 构造时 ListView 还没有句柄，Selected 不一定会保留下来；
            // 真正显示之后把默认那一行重新选上，免得“第一行标了推荐却没有任何选中态”。
            if (_list.SelectedItems.Count == 0 && _selected != null)
            {
                foreach (ListViewItem row in _list.Items)
                {
                    if (!ReferenceEquals(row.Tag, _selected)) continue;

                    row.Selected = true;
                    row.Focused = true;
                    row.EnsureVisible();
                    break;
                }

                OnSelectionChanged();
            }
        }

        private void BuildLayout()
        {
            _hint.AutoSize = true;

            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.MultiSelect = false;
            _list.HideSelection = false;
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _list.ShowItemToolTips = true;
            _list.UseCompatibleStateImageBehavior = false;
            _list.BorderStyle = BorderStyle.FixedSingle;

            _list.Columns.Add("推荐", 44, HorizontalAlignment.Center);
            _list.Columns.Add("标题", 210, HorizontalAlignment.Left);
            _list.Columns.Add("歌手", 140, HorizontalAlignment.Left);
            _list.Columns.Add("歌词", 80, HorizontalAlignment.Left);
            _list.Columns.Add("封面", 60, HorizontalAlignment.Left);

            _list.SelectedIndexChanged += (s, e) => OnSelectionChanged();
            _list.DoubleClick += (s, e) => AcceptIfPossible();

            _summary.AutoSize = false;
            _summary.TextAlign = ContentAlignment.MiddleLeft;

            _preview.Multiline = true;
            _preview.ReadOnly = true;
            _preview.ScrollBars = ScrollBars.Vertical;
            _preview.WordWrap = true;
            _preview.BorderStyle = BorderStyle.FixedSingle;
            _preview.Font = UiFonts.Sidebar;

            _useLyrics.Text = "使用这条的歌词";
            _useLyrics.AutoSize = true;
            _useLyrics.CheckedChanged += (s, e) => UpdateApplyState();

            _useCover.Text = "同时使用这条候选的封面（如果有）";
            _useCover.AutoSize = true;
            _useCover.CheckedChanged += (s, e) => UpdateApplyState();

            _applyButton.Text = "使用这一条";
            _applyButton.Click += (s, e) => AcceptIfPossible();

            _cancelButton.Text = "取消";
            _cancelButton.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                _hint, _list, _summary, _preview, _useLyrics, _useCover, _applyButton, _cancelButton
            });

            AcceptButton = _applyButton;
            CancelButton = _cancelButton;
        }

        private void Populate(string? title, string? artist)
        {
            _list.BeginUpdate();

            try
            {
                _list.Items.Clear();

                for (var i = 0; i < _hits.Count; i++)
                {
                    var hit = _hits[i];

                    var row = new ListViewItem(i == 0 ? "★" : string.Empty)
                    {
                        Tag = hit,
                        ToolTipText = DescribeHit(hit)
                    };

                    row.SubItems.Add(string.IsNullOrWhiteSpace(hit.Title) ? "（无标题）" : hit.Title);
                    row.SubItems.Add(string.IsNullOrWhiteSpace(hit.Artist) ? "（未知歌手）" : hit.Artist);
                    row.SubItems.Add(DescribeLyricsKind(hit));
                    row.SubItems.Add(string.IsNullOrWhiteSpace(hit.CoverUrl) ? "无" : "有");

                    _list.Items.Add(row);
                }
            }
            finally
            {
                _list.EndUpdate();
            }

            if (_list.Items.Count > 0) _list.Items[0].Selected = true;

            _selected = _hits.Count > 0 ? _hits[0] : null;
        }

        private static string DescribeHit(LyricHit hit)
        {
            var title = string.IsNullOrWhiteSpace(hit.Title) ? "（无标题）" : hit.Title;
            var artist = string.IsNullOrWhiteSpace(hit.Artist) ? "（未知歌手）" : hit.Artist;
            var id = string.IsNullOrWhiteSpace(hit.Id) ? string.Empty : " · 候选 " + hit.Id;

            return title + " - " + artist + id;
        }

        private static string DescribeLyricsKind(LyricHit hit)
        {
            if (!hit.HasLyrics) return "无";

            if (hit.HasWordTiming) return "逐字";
            return hit.IsSynchronized ? "带时间轴" : "纯文本";
        }

        private void OnSelectionChanged()
        {
            if (_list.SelectedItems.Count > 0 &&
                _list.SelectedItems[0].Tag is LyricHit picked)
            {
                _selected = picked;
            }

            var hit = SelectedForTest;

            _updatingChecks = true;

            try
            {
                var hasLyrics = hit != null && hit.HasLyrics;
                var hasCover = hit != null && !string.IsNullOrWhiteSpace(hit.CoverUrl);

                _useLyrics.Enabled = hasLyrics;
                _useLyrics.Checked = hasLyrics;

                _useCover.Enabled = hasCover;
                _useCover.Text = hasCover
                    ? "同时使用这条候选的封面（如果有）"
                    : "这条候选没有封面地址";

                // 当前已经有封面时不默认覆盖：用户只是来换歌词的，别顺手把封面也换了。
                _useCover.Checked = hasCover && !_hasCurrentCover;

                UpdatePreview(hit);
            }
            finally
            {
                _updatingChecks = false;
            }

            UpdateApplyState();
        }

        private void UpdatePreview(LyricHit? hit)
        {
            if (hit == null)
            {
                _preview.Text = string.Empty;
                _summary.Text = "没有选中候选";
                return;
            }

            if (!hit.HasLyrics)
            {
                _preview.Text = "这条候选没有歌词，只能用它的封面。";
                _summary.Text = string.IsNullOrWhiteSpace(hit.CoverUrl)
                    ? "没有可用内容"
                    : "无歌词 · 有封面";
                return;
            }

            var lines = hit.PreviewText.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var shown = lines.Take(40).ToArray();
            var more = lines.Length > shown.Length;

            _preview.Text = string.Join(Environment.NewLine, shown)
                            + (more
                                ? Environment.NewLine + "…（还有 " + (lines.Length - shown.Length) + " 行）"
                                : string.Empty);

            _preview.SelectionStart = 0;
            _preview.SelectionLength = 0;

            var nonEmpty = lines.Count(line => !string.IsNullOrWhiteSpace(line));

            _summary.Text = $"共 {nonEmpty} 行 · "
                            + (hit.HasWordTiming ? "逐字时间轴" : hit.IsSynchronized ? "带时间轴" : "纯文本（没有时间轴）")
                            + (string.IsNullOrWhiteSpace(hit.CoverUrl) ? " · 无封面" : " · 有封面");
        }

        private void UpdateApplyState()
        {
            if (_updatingChecks) return;

            var hit = SelectedForTest;

            var canUseLyrics = _useLyrics.Checked && hit != null && hit.HasLyrics;
            var canUseCover = _useCover.Checked && hit != null && !string.IsNullOrWhiteSpace(hit.CoverUrl);

            _applyButton.Enabled = canUseLyrics || canUseCover;
        }

        private void AcceptIfPossible()
        {
            if (!_applyButton.Enabled) return;

            var hit = SelectedForTest;
            if (hit == null) return;

            _result = new Choice(
                hit,
                _useLyrics.Checked && hit.HasLyrics,
                _useCover.Checked && !string.IsNullOrWhiteSpace(hit.CoverUrl));

            DialogResult = DialogResult.OK;
            Close();
        }

        // ---- 测试入口 ---------------------------------------------------------

        /// <summary>按候选 id 选中一行（冒烟测试用；不依赖鼠标）。</summary>
        internal bool SelectForTest(string id)
        {
            foreach (ListViewItem row in _list.Items)
            {
                if (row.Tag is not LyricHit hit) continue;
                if (!string.Equals(hit.Id, id, StringComparison.Ordinal)) continue;

                _selected = hit;
                _list.SelectedItems.Clear();
                row.Selected = true;
                row.Focused = true;
                row.EnsureVisible();
                OnSelectionChanged();
                return true;
            }

            return false;
        }

        internal Choice? BuildChoiceForTest()
        {
            var hit = SelectedForTest;
            if (hit == null || !_applyButton.Enabled) return null;

            return new Choice(
                hit,
                _useLyrics.Checked && hit.HasLyrics,
                _useCover.Checked && !string.IsNullOrWhiteSpace(hit.CoverUrl));
        }

        /// <summary>测试取消：结果保持 <c>null</c>，不产生 Choice。</summary>
        internal void CancelForTest()
        {
            _result = null;
            DialogResult = DialogResult.Cancel;
        }

        /// <summary>测试用：窗口最终带出去的选择（未确认时为 <c>null</c>）。</summary>
        internal Choice? ResultForTest => _result;

        // ---- 主题 / DPI -------------------------------------------------------

        private void ApplyPalette(ThemePalette palette)
        {
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _hint.ForeColor = palette.HintFore;
            _summary.ForeColor = palette.HintFore;

            _list.BackColor = palette.ListBack;
            _list.ForeColor = palette.ListFore;

            _preview.BackColor = palette.ListBack;
            _preview.ForeColor = palette.ListFore;

            _useLyrics.ForeColor = palette.ListFore;
            _useCover.ForeColor = palette.ListFore;

            foreach (var button in new[] { _applyButton, _cancelButton })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.MenuBack;
                button.ForeColor = palette.MenuFore;
                button.FlatAppearance.BorderColor = palette.MenuBorder;
            }
        }

        private void ApplyDpiLayout()
        {
            var padding = Scaled(14);
            var gap = Scaled(8);
            var buttonHeight = Scaled(30);
            var width = Scaled(DesignWidth);
            var innerWidth = width - padding * 2;

            _hint.Location = new Point(padding, Scaled(12));
            _hint.MaximumSize = new Size(innerWidth, 0);

            var hintBottom = _hint.Top + Math.Max(Scaled(34), _hint.PreferredSize.Height) + Scaled(8);

            _list.Bounds = new Rectangle(padding, hintBottom, innerWidth, Scaled(210));
            _list.Columns[0].Width = Scaled(44);
            _list.Columns[1].Width = Math.Max(Scaled(150),
                innerWidth - Scaled(44) - Scaled(140) - Scaled(80) - Scaled(60) - Scaled(24));
            _list.Columns[2].Width = Scaled(140);
            _list.Columns[3].Width = Scaled(80);
            _list.Columns[4].Width = Scaled(60);

            _summary.Bounds = new Rectangle(
                padding, _list.Bottom + gap, innerWidth, Scaled(22));

            _preview.Bounds = new Rectangle(
                padding, _summary.Bottom + Scaled(4), innerWidth, Scaled(170));

            _useLyrics.Location = new Point(padding, _preview.Bottom + gap);
            _useCover.Location = new Point(
                padding, _useLyrics.Bottom + Scaled(4));
            _useCover.MaximumSize = new Size(innerWidth, 0);

            var row = Math.Max(
                _useCover.Bottom + Scaled(10),
                _preview.Bottom + Scaled(64));

            var applyWidth = Scaled(120);
            var cancelWidth = Scaled(88);

            _applyButton.Bounds = new Rectangle(
                width - padding - cancelWidth - gap - applyWidth, row, applyWidth, buttonHeight);
            _cancelButton.Bounds = new Rectangle(
                width - padding - cancelWidth, row, cancelWidth, buttonHeight);

            ClientSize = new Size(width, row + buttonHeight + Scaled(14));
        }
    }
}

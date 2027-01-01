using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 聆听统计与历史：顶部是全部 / 今日 / 近 7 天摘要，下面是全部保留曲目和按日汇总。
    /// 只读展示；清空需要确认，且只清统计文件。
    /// </summary>
    internal sealed class ListeningStatsDialog : Form
    {
        private readonly ListeningStatsService _service;
        private readonly ThemePalette _palette;
        private readonly Label _summary = new Label();
        private readonly Label _notice = new Label();
        private readonly TabControl _tabs = new TabControl();
        private readonly TabPage _tracksPage = new TabPage("曲目历史");
        private readonly TabPage _daysPage = new TabPage("按日期");
        private readonly TextBox _search = new TextBox();
        private readonly ListView _tracks = new ListView();
        private readonly ListView _days = new ListView();
        private readonly FlowLayoutPanel _buttons = new FlowLayoutPanel();
        private readonly Button _clearButton = new Button();
        private readonly Button _closeButton = new Button();

        private ListeningTrackSort _sort = ListeningTrackSort.LastPlayed;
        private bool _descending = true;

        public ListeningStatsDialog(ListeningStatsService service, ThemePalette palette)
        {
            _service = service;
            _palette = palette;

            Text = "聆听统计与历史";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = true;
            Font = UiFonts.Sidebar;
            ClientSize = new Size(1020, 620);
            MinimumSize = new Size(760, 460);
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _summary.Dock = DockStyle.Top;
            _summary.Height = 52;
            _summary.Padding = new Padding(14, 12, 14, 6);
            _summary.TextAlign = ContentAlignment.MiddleLeft;
            _summary.Font = new Font(UiFonts.Sidebar.FontFamily, UiFonts.Sidebar.Size + 1f, FontStyle.Bold);

            _notice.Dock = DockStyle.Top;
            _notice.Height = 34;
            _notice.Padding = new Padding(14, 4, 14, 6);
            _notice.TextAlign = ContentAlignment.MiddleLeft;
            _notice.ForeColor = palette.HintFore;

            _tabs.Dock = DockStyle.Fill;
            _tracksPage.BackColor = palette.WindowBack;
            _daysPage.BackColor = palette.WindowBack;

            var searchPanel = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 7, 8, 5) };
            _search.Dock = DockStyle.Fill;
            _search.BorderStyle = BorderStyle.FixedSingle;
            _search.BackColor = palette.ListBack;
            _search.ForeColor = palette.ListFore;
            _search.PlaceholderText = "按标题 / 歌手 / 路径筛选（空格分隔多个关键字）";
            _search.TextChanged += (s, e) => PopulateTracks();
            searchPanel.Controls.Add(_search);

            _tracks.Dock = DockStyle.Fill;
            _tracks.View = View.Details;
            _tracks.FullRowSelect = true;
            _tracks.HideSelection = false;
            _tracks.MultiSelect = false;
            _tracks.GridLines = false;
            _tracks.BackColor = palette.ListBack;
            _tracks.ForeColor = palette.ListFore;
            _tracks.Columns.Add("标题", 230);
            _tracks.Columns.Add("歌手", 140);
            _tracks.Columns.Add("播放次数", 84);
            _tracks.Columns.Add("收听时长", 110);
            _tracks.Columns.Add("最近播放", 142);
            _tracks.Columns.Add("路径", 300);
            _tracks.ColumnClick += OnTrackColumnClick;
            _tracks.AccessibleName = "全部曲目聆听历史";

            _tracksPage.Controls.Add(_tracks);
            _tracksPage.Controls.Add(searchPanel);

            _days.Dock = DockStyle.Fill;
            _days.View = View.Details;
            _days.FullRowSelect = true;
            _days.HideSelection = false;
            _days.MultiSelect = false;
            _days.BackColor = palette.ListBack;
            _days.ForeColor = palette.ListFore;
            _days.Columns.Add("日期", 160);
            _days.Columns.Add("播放次数", 120);
            _days.Columns.Add("收听时长", 160);
            _days.AccessibleName = "按日期聆听统计";
            _daysPage.Controls.Add(_days);

            _tabs.TabPages.Add(_tracksPage);
            _tabs.TabPages.Add(_daysPage);

            _buttons.Dock = DockStyle.Bottom;
            _buttons.Height = 52;
            _buttons.FlowDirection = FlowDirection.RightToLeft;
            _buttons.WrapContents = false;
            _buttons.Padding = new Padding(12, 10, 12, 6);
            _buttons.BackColor = palette.WindowBack;

            _closeButton.Text = "关闭";
            _closeButton.AutoSize = true;
            _closeButton.MinimumSize = new Size(86, 30);
            _closeButton.Click += (s, e) => Close();

            _clearButton.Text = "清空统计…";
            _clearButton.AutoSize = true;
            _clearButton.MinimumSize = new Size(100, 30);
            _clearButton.Click += (s, e) => ClearStats();

            foreach (var button in new[] { _closeButton, _clearButton })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.MenuBack;
                button.ForeColor = palette.MenuFore;
                button.FlatAppearance.BorderColor = palette.MenuBorder;
                _buttons.Controls.Add(button);
            }

            Controls.Add(_tabs);
            Controls.Add(_notice);
            Controls.Add(_summary);
            Controls.Add(_buttons);
            CancelButton = _closeButton;

            _service.Changed += OnServiceChanged;
            RefreshAll();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            if (_palette.IsDark)
            {
                if (_tracks.IsHandleCreated) NativeTheme.ApplyListView(_tracks.Handle, true);
                if (_days.IsHandleCreated) NativeTheme.ApplyListView(_days.Handle, true);
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _service.Changed -= OnServiceChanged;
            base.OnFormClosed(e);
        }

        private void OnServiceChanged(object? sender, EventArgs e)
        {
            if (IsDisposed) return;

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action(RefreshAll));
                }
                catch (InvalidOperationException)
                {
                    // 窗口正在关闭。
                }

                return;
            }

            RefreshAll();
        }

        private void RefreshAll()
        {
            if (IsDisposed) return;

            var stats = _service.Stats;
            var today = DateOnly.FromDateTime(DateTime.Now);
            var todayStart = today.AddDays(-6);
            long todayMs = 0, weekMs = 0;
            int todayPlays = 0, weekPlays = 0;

            foreach (var day in stats.Days)
            {
                if (day.Date == today)
                {
                    todayMs += day.Milliseconds;
                    todayPlays += day.Plays;
                }

                if (day.Date >= todayStart && day.Date <= today)
                {
                    weekMs += day.Milliseconds;
                    weekPlays += day.Plays;
                }
            }

            _summary.Text =
                $"全部：{FormatDuration(stats.TotalMilliseconds)} · 有效播放 {stats.TotalPlays:N0} 次" +
                $"　　今日：{FormatDuration(todayMs)} · {todayPlays:N0} 次" +
                $"　　近 7 天：{FormatDuration(weekMs)} · {weekPlays:N0} 次";

            if (stats.IsReadOnly)
            {
                _notice.Text = "本次只读：" + stats.LoadError + "；原文件保持不动，不会写入或清空。";
                _notice.ForeColor = _palette.ErrorFore;
            }
            else if (!string.IsNullOrEmpty(stats.LastSaveError))
            {
                _notice.Text = stats.LastSaveError + "（下一次会重试）";
                _notice.ForeColor = _palette.ErrorFore;
            }
            else
            {
                _notice.Text = "只统计本地文件的有效播放；明细保留最近 5000 首 / 3650 天，全部累计不受淘汰影响。";
                _notice.ForeColor = _palette.HintFore;
            }

            _clearButton.Enabled = !stats.IsReadOnly;
            PopulateTracks();
            PopulateDays();
        }

        private void PopulateTracks()
        {
            var selected = _tracks.SelectedItems.Count == 1
                ? (_tracks.SelectedItems[0].Tag as ListeningTrackRecord)?.Path
                : null;

            var rows = ListeningStatsView.Tracks(
                _service.Stats.Tracks,
                _search.Text,
                _sort,
                _descending);

            _tracks.BeginUpdate();

            try
            {
                _tracks.Items.Clear();

                foreach (var track in rows)
                {
                    var item = new ListViewItem(string.IsNullOrWhiteSpace(track.Title)
                        ? System.IO.Path.GetFileNameWithoutExtension(track.Path)
                        : track.Title) { Tag = track };
                    item.SubItems.Add(track.Artist);
                    item.SubItems.Add(track.Plays.ToString("N0", CultureInfo.CurrentCulture));
                    item.SubItems.Add(FormatDuration(track.Milliseconds));
                    item.SubItems.Add(track.LastPlayedUtc == default
                        ? "—"
                        : track.LastPlayedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
                    item.SubItems.Add(track.Path);
                    _tracks.Items.Add(item);
                    if (selected != null &&
                        string.Equals(selected, track.Path, StringComparison.OrdinalIgnoreCase))
                        item.Selected = true;
                }
            }
            finally
            {
                _tracks.EndUpdate();
            }
        }

        private void PopulateDays()
        {
            _days.BeginUpdate();

            try
            {
                _days.Items.Clear();

                foreach (var day in _service.Stats.Days.OrderByDescending(d => d.Date))
                {
                    var item = new ListViewItem(day.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                    {
                        Tag = day
                    };
                    item.SubItems.Add(day.Plays.ToString("N0", CultureInfo.CurrentCulture));
                    item.SubItems.Add(FormatDuration(day.Milliseconds));
                    _days.Items.Add(item);
                }
            }
            finally
            {
                _days.EndUpdate();
            }
        }

        private void OnTrackColumnClick(object? sender, ColumnClickEventArgs e)
        {
            var sort = e.Column switch
            {
                0 => ListeningTrackSort.Title,
                1 => ListeningTrackSort.Artist,
                2 => ListeningTrackSort.Plays,
                3 => ListeningTrackSort.Duration,
                4 => ListeningTrackSort.LastPlayed,
                5 => ListeningTrackSort.Path,
                _ => _sort
            };

            if (sort == _sort) _descending = !_descending;
            else
            {
                _sort = sort;
                _descending = sort is ListeningTrackSort.Plays or ListeningTrackSort.Duration or
                    ListeningTrackSort.LastPlayed;
            }

            PopulateTracks();
        }

        private void ClearStats()
        {
            if (_service.Stats.IsReadOnly) return;

            if (MessageBox.Show(
                    this,
                    "清空全部聆听统计和曲目历史？\n只清 listening-stats.json；续播位置、最近播放、书签、歌单和缓存都不受影响。",
                    "清空播放统计",
                    MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Warning) != DialogResult.OK)
                return;

            if (!_service.Clear(out var error))
            {
                MessageBox.Show(this, error, "清空失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            RefreshAll();
        }

        internal static string FormatDuration(long milliseconds)
        {
            if (milliseconds <= 0) return "0 秒";

            var totalSeconds = (long)Math.Round(milliseconds / 1000.0);
            var hours = totalSeconds / 3600;
            var minutes = totalSeconds % 3600 / 60;
            var seconds = totalSeconds % 60;

            if (hours > 0) return $"{hours} 小时 {minutes} 分";
            if (minutes > 0) return $"{minutes} 分 {seconds} 秒";
            return seconds + " 秒";
        }

        internal string SummaryForTest => _summary.Text;

        internal string NoticeForTest => _notice.Text;

        internal IReadOnlyList<ListeningTrackRecord> TracksForTest =>
            _tracks.Items.Cast<ListViewItem>().Select(i => (ListeningTrackRecord)i.Tag!).ToList();

        internal IReadOnlyList<ListeningDayRecord> DaysForTest =>
            _days.Items.Cast<ListViewItem>().Select(i => (ListeningDayRecord)i.Tag!).ToList();

        internal TextBox SearchForTest => _search;

        internal Button ClearButtonForTest => _clearButton;

        internal void RefreshForTest() => RefreshAll();
    }
}

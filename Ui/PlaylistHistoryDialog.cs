using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 歌单历史（1.38.0）：列出覆盖保存前的旧版，恢复或删除其中一版。
    /// <para>
    /// 窗口只负责选择与调用 Core；留版顺序、20 版 / 90 天、恢复前先给当前版留档都在
    /// <see cref="PlaylistVersionStore"/> 里。恢复本身还要主窗体确认并重新载入列表，
    /// 所以这里只把选中的版本交回去，不直接写当前歌单。
    /// </para>
    /// </summary>
    internal sealed class PlaylistHistoryDialog : Form
    {
        private const int DesignWidth = 620;

        private readonly string _playlistName;
        private readonly ListView _list = new ListView();
        private readonly Label _hint = new Label();
        private readonly Label _detail = new Label();
        private readonly Button _restoreButton = new Button();
        private readonly Button _deleteButton = new Button();
        private readonly Button _closeButton = new Button();

        private IReadOnlyList<PlaylistVersion> _versions = Array.Empty<PlaylistVersion>();
        private PlaylistVersion? _result;
        private string? _note;

        internal PlaylistHistoryDialog(string playlistName)
        {
            _playlistName = playlistName ?? throw new ArgumentNullException(nameof(playlistName));

            Text = "歌单历史：" + _playlistName;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            BuildLayout();
            ApplyDpiLayout();
            Reload();
        }

        internal PlaylistVersion? ResultForTest => _result;

        internal IReadOnlyList<PlaylistVersion> VersionsForTest => _versions;

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        public static PlaylistVersion? Show(IWin32Window owner, ThemePalette palette, string playlistName)
        {
            using var dialog = new PlaylistHistoryDialog(playlistName);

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

        private void BuildLayout()
        {
            _hint.AutoSize = true;
            _hint.Text = "覆盖保存前自动留一版，最多 20 版 / 90 天。"
                         + "恢复前会先给当前版也留一档，所以恢复本身也能回退。";

            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.MultiSelect = false;
            _list.HideSelection = false;
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _list.ShowItemToolTips = true;
            _list.UseCompatibleStateImageBehavior = false;
            _list.BorderStyle = BorderStyle.FixedSingle;
            _list.Columns.Add("版本时间", 190, HorizontalAlignment.Left);
            _list.Columns.Add("曲目", 64, HorizontalAlignment.Right);
            _list.Columns.Add("大小", 90, HorizontalAlignment.Right);

            _list.SelectedIndexChanged += (s, e) =>
            {
                _note = null;
                UpdateSelectionState();
            };
            _list.DoubleClick += (s, e) => RestoreSelected(interactive: true);

            _detail.AutoSize = true;

            _restoreButton.Text = "恢复这一版";
            _restoreButton.Click += (s, e) => RestoreSelected(interactive: true);

            _deleteButton.Text = "删除这一版…";
            _deleteButton.Click += (s, e) => DeleteSelected(interactive: true);

            _closeButton.Text = "关闭";
            _closeButton.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                _hint, _list, _detail, _restoreButton, _deleteButton, _closeButton
            });

            AcceptButton = _restoreButton;
            CancelButton = _closeButton;
        }

        private void ApplyDpiLayout()
        {
            var padding = Scaled(14);
            var gap = Scaled(8);
            var buttonHeight = Scaled(30);
            var width = Scaled(DesignWidth);

            _hint.Location = new Point(padding, Scaled(12));
            _hint.MaximumSize = new Size(width - padding * 2, 0);

            var hintHeight = Math.Max(Scaled(30), _hint.PreferredSize.Height);
            var listTop = _hint.Top + hintHeight + Scaled(10);
            var listWidth = width - padding * 2;

            _list.Bounds = new Rectangle(padding, listTop, listWidth, Scaled(250));
            _list.Columns[0].Width = Math.Max(
                Scaled(130), listWidth - Scaled(64) - Scaled(90) - Scaled(24));
            _list.Columns[1].Width = Scaled(64);
            _list.Columns[2].Width = Scaled(90);

            _detail.MaximumSize = new Size(listWidth, 0);
            _detail.Location = new Point(padding, _list.Bottom + gap);

            var row = Math.Max(_list.Bottom + Scaled(34), _detail.Bottom + gap + Scaled(6));

            var restoreWidth = Scaled(110);
            var deleteWidth = Scaled(120);
            var closeWidth = Scaled(88);

            _restoreButton.Bounds = new Rectangle(padding, row, restoreWidth, buttonHeight);
            _deleteButton.Bounds = new Rectangle(
                _restoreButton.Right + gap, row, deleteWidth, buttonHeight);
            _closeButton.Bounds = new Rectangle(
                width - padding - closeWidth, row, closeWidth, buttonHeight);

            ClientSize = new Size(width, row + buttonHeight + Scaled(14));
        }

        private void ApplyPalette(ThemePalette palette)
        {
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _hint.ForeColor = palette.HintFore;
            _detail.ForeColor = palette.ListFore;

            _list.BackColor = palette.ListBack;
            _list.ForeColor = palette.ListFore;

            foreach (var button in new[] { _restoreButton, _deleteButton, _closeButton })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.MenuBack;
                button.ForeColor = palette.MenuFore;
                button.FlatAppearance.BorderColor = palette.MenuBorder;
            }
        }

        private void Reload()
        {
            _versions = PlaylistVersionStore.List(_playlistName);
            _result = null;

            _list.BeginUpdate();
            try
            {
                _list.Items.Clear();

                foreach (var version in _versions)
                {
                    var row = new ListViewItem(version.ContentModifiedLocal.ToString("yyyy-MM-dd HH:mm:ss"))
                    {
                        Tag = version
                    };

                    row.SubItems.Add(version.ItemCount.ToString());
                    row.SubItems.Add(FormatSize(version.Size));
                    row.ToolTipText = $"内容时间：{version.ContentModifiedLocal:yyyy-MM-dd HH:mm:ss}\n"
                                      + $"备份时间：{version.CapturedLocal:yyyy-MM-dd HH:mm:ss}\n"
                                      + $"大小：{version.Size:N0} 字节";
                    _list.Items.Add(row);
                }
            }
            finally
            {
                _list.EndUpdate();
            }

            if (_list.Items.Count > 0)
            {
                _list.Items[0].Selected = true;
                _list.Items[0].Focused = true;
            }

            UpdateSelectionState();
        }

        private void UpdateSelectionState()
        {
            var selected = SelectedVersion();
            _restoreButton.Enabled = selected != null;
            _deleteButton.Enabled = selected != null;

            if (_note != null)
            {
                _detail.Text = _note;
                return;
            }

            if (selected == null)
            {
                _detail.Text = _versions.Count == 0
                    ? "还没有历史版本；覆盖保存一次之后就会出现。"
                    : "选中一版；双击可以恢复。";
                return;
            }

            _detail.Text = $"{selected.ItemCount} 项 · {FormatSize(selected.Size)} · "
                           + $"内容时间 {selected.ContentModifiedLocal:yyyy-MM-dd HH:mm:ss} · "
                           + $"备份于 {selected.CapturedLocal:yyyy-MM-dd HH:mm:ss}";
        }

        private PlaylistVersion? SelectedVersion() =>
            _list.SelectedItems.Count == 0
                ? null
                : _list.SelectedItems[0].Tag as PlaylistVersion;

        private void RestoreSelected(bool interactive)
        {
            var selected = SelectedVersion();

            if (selected == null)
            {
                _note = "请先选中要恢复的版本。";
                UpdateSelectionState();
                return;
            }

            _result = selected;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void DeleteSelected(bool interactive)
        {
            var selected = SelectedVersion();

            if (selected == null) return;

            if (interactive)
            {
                var answer = MessageBox.Show(
                    this,
                    $"要删除 {selected.ContentModifiedLocal:yyyy-MM-dd HH:mm:ss} 这个历史版本吗？\n\n"
                    + "只删这一份历史副本，当前歌单不动。",
                    "删除历史版本",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (answer != DialogResult.Yes) return;
            }

            if (!PlaylistVersionStore.Delete(selected.FilePath))
            {
                _note = "删除失败：这个历史版本可能已经被别的程序移走了。";
                UpdateSelectionState();
                return;
            }

            Reload();
            _note = "已删除选中的历史版本。";
            UpdateSelectionState();
        }

        internal void SelectForTest(int index)
        {
            if (index < 0 || index >= _list.Items.Count) return;

            _list.SelectedItems.Clear();
            _list.Items[index].Selected = true;
            _list.Items[index].Focused = true;
            UpdateSelectionState();
        }

        internal void RestoreSelectedForTest() => RestoreSelected(interactive: false);

        internal void DeleteSelectedForTest() => DeleteSelected(interactive: false);

        internal string DetailTextForTest => _detail.Text;

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024L * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            return (bytes / (1024.0 * 1024)).ToString("0.0") + " MB";
        }
    }
}

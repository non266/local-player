using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 歌单回收站（1.35.0）：列出删除过的歌单，按原字节恢复 / 永久删除 / 清空。
    /// <para>
    /// 窗口只负责选择与调用 Core；恢复顺序、同名拒绝、30 天 / 100 条清理都在
    /// <see cref="PlaylistRecycleBin"/> 里。关掉程序之后记录仍在数据目录。
    /// </para>
    /// </summary>
    internal sealed class PlaylistRecycleDialog : Form
    {
        private const int DesignWidth = 680;

        internal sealed class Result
        {
            public int Restored { get; internal set; }

            public int Purged { get; internal set; }

            public List<string> RestoredNames { get; } = new List<string>();

            public bool Changed => Restored > 0 || Purged > 0;
        }

        private readonly ListView _list = new ListView();
        private readonly Label _hint = new Label();
        private readonly Label _detail = new Label();
        private readonly Button _restoreButton = new Button();
        private readonly Button _purgeButton = new Button();
        private readonly Button _clearButton = new Button();
        private readonly Button _closeButton = new Button();

        private readonly Result _result = new Result();
        private IReadOnlyList<DeletedPlaylist> _records = Array.Empty<DeletedPlaylist>();
        private string? _note;
        private bool _suppressNoteClear;

        internal PlaylistRecycleDialog()
        {
            Text = "歌单回收站";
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

        internal Result SelectionResult => _result;

        internal IReadOnlyList<DeletedPlaylist> RecordsForTest => _records;

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        public static Result Show(IWin32Window owner, ThemePalette palette)
        {
            using var dialog = new PlaylistRecycleDialog();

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
            _hint.Text = "删除的歌单会在这里保留 30 天（最多 100 条）。恢复按原字节写回；"
                         + "同名歌单已经存在时不会覆盖，失败项会留在回收站里。";

            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.MultiSelect = true;
            _list.HideSelection = false;
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _list.ShowItemToolTips = true;
            _list.UseCompatibleStateImageBehavior = false;
            _list.BorderStyle = BorderStyle.FixedSingle;
            _list.Columns.Add("歌单", 250, HorizontalAlignment.Left);
            _list.Columns.Add("曲目", 64, HorizontalAlignment.Right);
            _list.Columns.Add("大小", 90, HorizontalAlignment.Right);
            _list.Columns.Add("删除时间", 150, HorizontalAlignment.Left);

            _list.SelectedIndexChanged += (s, e) =>
            {
                if (!_suppressNoteClear) _note = null;
                UpdateSelectionState();
            };
            _list.DoubleClick += (s, e) => RestoreSelected(interactive: true);

            _detail.AutoSize = true;

            _restoreButton.Text = "恢复选中";
            _restoreButton.Click += (s, e) => RestoreSelected(interactive: true);

            _purgeButton.Text = "永久删除";
            _purgeButton.Click += (s, e) => PurgeSelected(interactive: true);

            _clearButton.Text = "清空回收站";
            _clearButton.Click += (s, e) => PurgeAll(interactive: true);

            _closeButton.Text = "关闭";
            _closeButton.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                _hint, _list, _detail, _restoreButton, _purgeButton, _clearButton, _closeButton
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

            _list.Bounds = new Rectangle(padding, listTop, listWidth, Scaled(260));
            _list.Columns[0].Width = Math.Max(
                Scaled(140), listWidth - Scaled(64) - Scaled(90) - Scaled(150) - Scaled(24));
            _list.Columns[1].Width = Scaled(64);
            _list.Columns[2].Width = Scaled(90);
            _list.Columns[3].Width = Scaled(150);

            _detail.MaximumSize = new Size(listWidth, 0);
            _detail.Location = new Point(padding, _list.Bottom + gap);

            var row = Math.Max(_list.Bottom + Scaled(34), _detail.Bottom + gap + Scaled(6));

            var restoreWidth = Scaled(110);
            var purgeWidth = Scaled(110);
            var clearWidth = Scaled(120);
            var closeWidth = Scaled(88);

            _restoreButton.Bounds = new Rectangle(padding, row, restoreWidth, buttonHeight);
            _purgeButton.Bounds = new Rectangle(
                _restoreButton.Right + gap, row, purgeWidth, buttonHeight);
            _clearButton.Bounds = new Rectangle(
                _purgeButton.Right + gap, row, clearWidth, buttonHeight);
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

            foreach (var button in new[]
                     {
                         _restoreButton, _purgeButton, _clearButton, _closeButton
                     })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.MenuBack;
                button.ForeColor = palette.MenuFore;
                button.FlatAppearance.BorderColor = palette.MenuBorder;
            }
        }

        private void Reload(string? selectName = null)
        {
            _records = PlaylistRecycleBin.List();

            _suppressNoteClear = true;
            try
            {
                _list.BeginUpdate();
                try
                {
                    _list.Items.Clear();

                    foreach (var record in _records)
                    {
                        var row = new ListViewItem(record.Name) { Tag = record };
                        row.SubItems.Add(record.ItemCount.ToString());
                        row.SubItems.Add(FormatSize(record.Size));
                        row.SubItems.Add(record.DeletedLocal.ToString("yyyy-MM-dd HH:mm"));
                        row.ToolTipText = $"{record.Name}{record.Extension}\n"
                                          + $"删除于 {record.DeletedLocal:yyyy-MM-dd HH:mm:ss}\n"
                                          + $"原始大小 {record.Size:N0} 字节";
                        _list.Items.Add(row);
                    }
                }
                finally
                {
                    _list.EndUpdate();
                }

                if (selectName != null) SelectByName(selectName);
            }
            finally
            {
                _suppressNoteClear = false;
            }

            UpdateSelectionState();
        }

        private void SelectByName(string name)
        {
            foreach (ListViewItem row in _list.Items)
            {
                if (row.Tag is not DeletedPlaylist record) continue;
                if (!string.Equals(record.Name, name, StringComparison.CurrentCultureIgnoreCase)) continue;

                row.Selected = true;
                row.Focused = true;
                row.EnsureVisible();
                return;
            }
        }

        private void UpdateSelectionState()
        {
            var selected = SelectedRecords();

            _restoreButton.Enabled = selected.Count > 0;
            _purgeButton.Enabled = selected.Count > 0;
            _clearButton.Enabled = _records.Count > 0;

            if (_note != null)
            {
                _detail.Text = _note;
                return;
            }

            if (selected.Count == 0)
            {
                _detail.Text = _records.Count == 0
                    ? "回收站是空的。删除歌单后可以在这里恢复。"
                    : "选中一条或多条回收记录；双击可以恢复。";
                return;
            }

            var first = selected[0];
            _detail.Text = selected.Count == 1
                ? $"{first.Name}{first.Extension} · {FormatSize(first.Size)} · "
                  + $"{first.ItemCount} 项 · 删除于 {first.DeletedLocal:yyyy-MM-dd HH:mm}"
                : $"已选中 {selected.Count} 条回收记录。";
        }

        private IReadOnlyList<DeletedPlaylist> SelectedRecords() =>
            _list.SelectedItems.Cast<ListViewItem>()
                .Select(row => row.Tag as DeletedPlaylist)
                .Where(record => record != null)
                .Cast<DeletedPlaylist>()
                .ToList();

        private int RestoreSelected(bool interactive)
        {
            var selected = SelectedRecords();
            if (selected.Count == 0)
            {
                _note = "请先选中要恢复的歌单。";
                UpdateSelectionState();
                return 0;
            }

            var restored = new List<string>();
            var failures = new List<string>();

            foreach (var record in selected)
            {
                if (PlaylistRecycleBin.Restore(record, out var name, out var error))
                {
                    restored.Add(name);
                    _result.Restored++;
                    _result.RestoredNames.Add(name);
                }
                else
                {
                    failures.Add($"「{record.Name}」：{error}");
                }
            }

            if (restored.Count == 0)
            {
                _note = "恢复失败：" + string.Join("；", failures);
                UpdateSelectionState();

                if (interactive)
                {
                    MessageBox.Show(this, string.Join("\n", failures), "恢复歌单失败",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }

                return 0;
            }

            _note = restored.Count == 1
                ? $"已恢复歌单「{restored[0]}」。"
                : $"已恢复 {restored.Count} 个歌单（{string.Join("、", restored)}）。";

            if (failures.Count > 0)
            {
                _note += $" 另有 {failures.Count} 个没能恢复：{string.Join("；", failures)}";

                if (interactive)
                {
                    MessageBox.Show(this, string.Join("\n", failures), "部分歌单没能恢复",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }

            Reload(restored[0]);
            return restored.Count;
        }

        private int PurgeSelected(bool interactive)
        {
            var selected = SelectedRecords();
            if (selected.Count == 0) return 0;

            if (interactive)
            {
                var text = selected.Count == 1
                    ? $"要永久删除回收站里的「{selected[0].Name}」吗？"
                    : $"要永久删除选中的 {selected.Count} 条回收记录吗？";

                var answer = MessageBox.Show(
                    this,
                    text + "\n\n永久删除之后就不能再恢复了。",
                    "永久删除回收记录",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);

                if (answer != DialogResult.Yes) return 0;
            }

            var purged = 0;
            var failures = new List<string>();

            foreach (var record in selected)
            {
                if (PlaylistRecycleBin.Purge(record, out var error))
                {
                    purged++;
                    _result.Purged++;
                }
                else
                {
                    failures.Add($"「{record.Name}」：{error}");
                }
            }

            _note = purged == 0
                ? "永久删除失败：" + string.Join("；", failures)
                : $"已永久删除 {purged} 条回收记录。";

            if (failures.Count > 0)
                _note += $" 另有 {failures.Count} 条没删掉：{string.Join("；", failures)}";

            Reload();
            return purged;
        }

        private int PurgeAll(bool interactive)
        {
            if (_records.Count == 0) return 0;

            if (interactive)
            {
                var answer = MessageBox.Show(
                    this,
                    $"要清空回收站里的 {_records.Count} 条记录吗？\n\n"
                    + "清空之后就不能再恢复这些歌单了。",
                    "清空回收站",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);

                if (answer != DialogResult.Yes) return 0;
            }

            var purged = PlaylistRecycleBin.PurgeAll(out var error);

            _result.Purged += purged;
            _note = purged == 0
                ? "回收站已经是空的。"
                : $"已清空回收站：删除 {purged} 条记录。";

            if (error.Length > 0) _note += " 有目录没能删掉：" + error;

            Reload();
            return purged;
        }

        internal int RestoreSelectedForTest() => RestoreSelected(interactive: false);

        internal int PurgeSelectedForTest() => PurgeSelected(interactive: false);

        internal int PurgeAllForTest() => PurgeAll(interactive: false);

        internal void SelectForTest(string name) => SelectByName(name);

        internal string DetailTextForTest => _detail.Text;

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024L * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            return (bytes / (1024.0 * 1024)).ToString("0.0") + " MB";
        }
    }
}

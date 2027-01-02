using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>用户数据的备份与恢复。恢复只暂存，真正替换在下一次启动。</summary>
    internal sealed class UserDataBackupDialog : Form
    {
        private sealed class Choice
        {
            public string Id = string.Empty;
            public string Text = string.Empty;
            public override string ToString() => Text;
        }

        private readonly ThemePalette _palette;
        private readonly CheckedListBox _backupList = new CheckedListBox();
        private readonly CheckedListBox _restoreList = new CheckedListBox();
        private readonly Label _restoreDetails = new Label();
        private readonly Label _pending = new Label();
        private readonly Button _create = new Button();
        private readonly Button _choose = new Button();
        private readonly Button _restore = new Button();
        private readonly Button _cancelPending = new Button();
        private readonly Button _exit = new Button();
        private readonly Button _close = new Button();

        private UserDataBackupPreview? _preview;
        private string _previewText = string.Empty;

        internal UserDataBackupDialog(ThemePalette palette)
        {
            _palette = palette;
            Text = "数据备份与恢复";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = UiFonts.Sidebar;
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;
            ClientSize = new Size(600, 642);

            AddLabel(
                "备份把设置、字体、歌单与个人记录保存为一份 ZIP；恢复会在下次启动时替换所选类别。",
                20, 14, 560, 40);
            AddSection("创建备份", 64);
            AddLabel(
                "选择要保存的类别。令牌、最近串流、Meting 服务地址和缓存不会写入备份；ZIP 没有加密。",
                20, 94, 560, 40);
            _backupList.SetBounds(20, 138, 560, 112);
            _backupList.CheckOnClick = true;
            _backupList.IntegralHeight = false;
            _backupList.AccessibleName = "要备份的类别";
            Controls.Add(_backupList);
            ConfigureButton(_create, "创建备份…", 430, 258, 150);
            _create.Click += (s, e) => CreateBackup();
            Controls.Add(_create);

            AddSection("从备份恢复", 304);
            AddLabel(
                "先完整校验并预览。确认后只准备恢复计划，不会立刻改动当前数据。",
                20, 334, 560, 24);
            ConfigureButton(_choose, "选择备份并预览…", 20, 366, 160);
            _choose.Click += (s, e) => ChooseBackup();
            Controls.Add(_choose);
            _restoreDetails.SetBounds(192, 360, 388, 68);
            _restoreDetails.Text = "尚未选择备份。";
            Controls.Add(_restoreDetails);
            _restoreList.SetBounds(20, 436, 560, 112);
            _restoreList.CheckOnClick = true;
            _restoreList.IntegralHeight = false;
            _restoreList.Enabled = false;
            _restoreList.AccessibleName = "备份中包含的类别";
            _restoreList.ItemCheck += (s, e) => BeginInvoke(new Action(UpdateRestoreSummary));
            Controls.Add(_restoreList);
            ConfigureButton(_restore, "准备恢复所选类别…", 390, 556, 190);
            _restore.Enabled = false;
            _restore.Click += (s, e) => StageRestore();
            Controls.Add(_restore);

            _pending.SetBounds(20, 596, 560, 26);
            Controls.Add(_pending);
            ConfigureButton(_cancelPending, "取消待恢复", 20, 630, 120);
            _cancelPending.Click += (s, e) => CancelPending();
            Controls.Add(_cancelPending);
            ConfigureButton(_exit, "现在退出", 360, 630, 100);
            _exit.Click += (s, e) =>
            {
                ExitRequested = true;
                Close();
            };
            Controls.Add(_exit);
            ConfigureButton(_close, "关闭", 470, 630, 110);
            _close.Click += (s, e) => Close();
            Controls.Add(_close);
            CancelButton = _close;

            LoadAvailableComponents();
            RefreshPendingState();
            ApplyPalette();
        }

        internal bool ExitRequested { get; private set; }

        private void AddSection(string text, int y)
        {
            var label = new Label
            {
                Text = text,
                AutoSize = true,
                Font = new Font(Font, FontStyle.Bold)
            };
            label.SetBounds(20, y, 200, 24);
            Controls.Add(label);
        }

        private void AddLabel(string text, int x, int y, int width, int height)
        {
            var label = new Label
            {
                Text = text,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft
            };
            label.SetBounds(x, y, width, height);
            Controls.Add(label);
        }

        private void ConfigureButton(Button button, string text, int x, int y, int width)
        {
            button.Text = text;
            button.SetBounds(x, y, width, 30);
        }

        private void ApplyPalette()
        {
            foreach (Control control in Controls)
            {
                switch (control)
                {
                    case Button button:
                        button.FlatStyle = FlatStyle.Flat;
                        button.BackColor = _palette.MenuBack;
                        button.ForeColor = _palette.MenuFore;
                        button.FlatAppearance.BorderColor = _palette.MenuBorder;
                        break;
                    case Label label:
                        label.ForeColor = _palette.ListFore;
                        break;
                    case CheckedListBox list:
                        list.BackColor = _palette.ListBack;
                        list.ForeColor = _palette.ListFore;
                        break;
                }
            }
        }

        private void LoadAvailableComponents()
        {
            _backupList.Items.Clear();
            foreach (var id in UserDataBackup.AvailableComponents(AppSettings.SettingsDirectory))
            {
                var count = UserDataBackup.GetCurrentManagedPaths(AppSettings.SettingsDirectory, id).Count();
                _backupList.Items.Add(new Choice
                {
                    Id = id,
                    Text = UserDataBackupComponents.DisplayName(id) + "（" + count + " 个文件）"
                }, true);
            }
        }

        private void RefreshPendingState()
        {
            var pending = UserDataBackupRestore.HasPending(AppSettings.SettingsDirectory);
            _pending.Text = pending
                ? "已有一份等待恢复的数据。完全退出并重新打开后才会应用；应用前会先自动留底。"
                : "没有等待恢复的数据。";
            _create.Enabled = !pending && _backupList.Items.Count > 0;
            _choose.Enabled = !pending;
            _restore.Enabled = !pending && _preview != null;
            _cancelPending.Enabled = pending;
            _exit.Visible = pending;
            _close.Text = pending ? "暂时不退出" : "关闭";
        }

        private void CreateBackup()
        {
            var selected = SelectedIds(_backupList);
            if (selected.Count == 0)
            {
                MessageBox.Show(this, "至少选择一个类别。", "创建备份", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var dialog = new SaveFileDialog
            {
                Title = "保存用户数据备份",
                Filter = "播放器备份 (*.zip)|*.zip",
                DefaultExt = "zip",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = "本地播放器备份-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (!UserDataBackup.TryCreate(
                    AppSettings.SettingsDirectory, selected, dialog.FileName,
                    typeof(UserDataBackupDialog).Assembly.GetName().Version?.ToString(3) ?? string.Empty,
                    out var error))
            {
                MessageBox.Show(this, "没有创建备份：" + error, "创建备份", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            MessageBox.Show(this, "备份已创建：\n" + dialog.FileName +
                                  "\n\n它是未加密的普通 ZIP，请妥善保管。", "创建备份",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ChooseBackup()
        {
            using var dialog = new OpenFileDialog
            {
                Title = "选择用户数据备份",
                Filter = "播放器备份 (*.zip)|*.zip|所有文件 (*.*)|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (!UserDataBackup.TryInspect(dialog.FileName, out var preview, out var error))
            {
                MessageBox.Show(this, "这份备份不能用于恢复：" + error, "预览备份",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _preview = preview;
            _previewText = "备份时间：" + preview.Manifest.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") +
                           "，共 " + preview.Manifest.Components.Count + " 类 / " + preview.FileCount +
                           " 个文件。选择一个或多个类别；恢复它们会替换当前对应数据，当前多出的条目会被移除。";
            _restoreList.Items.Clear();
            foreach (var component in preview.Manifest.Components)
            {
                _restoreList.Items.Add(new Choice
                {
                    Id = component.Id,
                    Text = UserDataBackupComponents.DisplayName(component.Id) +
                           "（" + component.Files.Count + " 个文件）"
                }, true);
            }
            _restoreList.Enabled = true;
            UpdateRestoreSummary();
            RefreshPendingState();
        }

        private void UpdateRestoreSummary()
        {
            if (_preview == null) return;
            var selected = SelectedIds(_restoreList);
            var added = 0;
            var removed = 0;
            var common = 0;
            foreach (var component in _preview.Manifest.Components.Where(c => selected.Contains(c.Id)))
            {
                var incoming = new HashSet<string>(component.Files.Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
                var current = new HashSet<string>(
                    UserDataBackup.GetCurrentManagedPaths(AppSettings.SettingsDirectory, component.Id),
                    StringComparer.OrdinalIgnoreCase);
                added += incoming.Count(path => !current.Contains(path));
                removed += current.Count(path => !incoming.Contains(path));
                common += incoming.Count(current.Contains);
            }

            _restoreDetails.Text = _previewText + "\n本次：" + common + " 替换 / " + added + " 新增 / " + removed + " 移除。";
            _restore.Enabled = selected.Count > 0;
        }

        private void StageRestore()
        {
            if (_preview == null) return;
            var selected = SelectedIds(_restoreList);
            if (selected.Count == 0) return;
            var names = string.Join("、", selected.Select(UserDataBackupComponents.DisplayName));
            if (MessageBox.Show(
                    this,
                    "将准备恢复：" + names + "。\n\n当前对应类别会被整体替换，多出的方案、歌单或记录也会移除。" +
                    "\n不会立刻改动，下一次启动前会自动保存当前数据作为安全备份。确认继续？",
                    "准备恢复", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (!UserDataBackupRestore.TryStage(
                    _preview.FilePath, AppSettings.SettingsDirectory, selected, out var error))
            {
                MessageBox.Show(this, "没有准备恢复：" + error, "准备恢复",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _preview = null;
            _restoreList.Items.Clear();
            _restoreList.Enabled = false;
            _restoreDetails.Text = "恢复计划已准备好，但还没有改动当前数据。";
            RefreshPendingState();
            MessageBox.Show(this, "已准备好恢复。请完全退出程序再重新打开；启动时才会应用所选数据。",
                "下次启动恢复", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void CancelPending()
        {
            if (!UserDataBackupRestore.TryCancelPending(AppSettings.SettingsDirectory, out var error))
            {
                MessageBox.Show(this, "不能取消待恢复：" + error, "取消待恢复",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _pending.Text = "已取消待恢复，当前数据没有改动。";
            _cancelPending.Enabled = false;
            _exit.Visible = false;
            LoadAvailableComponents();
            RefreshPendingState();
        }

        private static List<string> SelectedIds(CheckedListBox list) =>
            list.CheckedItems.Cast<Choice>().Select(c => c.Id).ToList();

        internal ToolStripMenuItemInfo MenuInfoForTest => new()
        {
            HasBackupList = _backupList.Items.Count > 0,
            RestoreEnabled = _restore.Enabled,
            CancelEnabled = _cancelPending.Enabled
        };

        internal sealed class ToolStripMenuItemInfo
        {
            public bool HasBackupList { get; set; }
            public bool RestoreEnabled { get; set; }
            public bool CancelEnabled { get; set; }
        }
    }
}

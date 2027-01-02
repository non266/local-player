using System;
using System.Windows.Forms;
using 播放器.Core;
using 播放器.Ui;

namespace 播放器
{
    public partial class MainForm
    {
        private ToolStripMenuItem? _menuUserDataBackup;

        private void ConfigureUserDataBackupMenu()
        {
            _menuUserDataBackup = new ToolStripMenuItem("数据备份与恢复…");
            _menuUserDataBackup.Click += (s, e) => ShowUserDataBackupDialog();
            var exitAt = menuFile.DropDownItems.IndexOf(menuFileExit);
            menuFile.DropDownItems.Insert(exitAt > 0 ? exitAt - 1 : menuFile.DropDownItems.Count, _menuUserDataBackup);
        }

        internal ToolStripMenuItem? MenuUserDataBackup => _menuUserDataBackup;

        private void ShowUserDataBackupDialog()
        {
            using var dialog = new UserDataBackupDialog(_palette);
            dialog.ShowDialog(this);
            if (dialog.ExitRequested) Close();
        }

        private void ShowRestoreResultOnce()
        {
            var result = UserDataBackupRestore.ConsumeResult(AppSettings.SettingsDirectory);
            if (result == null || string.IsNullOrWhiteSpace(result.Message)) return;
            MessageBox.Show(
                this, result.Message, "数据恢复",
                MessageBoxButtons.OK,
                result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
    }
}

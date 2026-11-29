using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器
{
    /// <summary>
    /// 「帮助 → 检查更新…」（1.34.0）。
    /// <para>
    /// 只在用户点的时候查一次 GitHub 最新 Release；不自动下载、不自动安装、不在启动时联网。
    /// 版本比较与网络错误处理都在 <see cref="UpdateChecker"/> 里，这里只负责菜单、提示与打开浏览器。
    /// </para>
    /// </summary>
    public partial class MainForm
    {
        private ToolStripMenuItem? _menuCheckUpdates;

        private bool _checkingUpdates;

        /// <summary>测试用：帮助菜单里的「检查更新…」项。</summary>
        internal ToolStripMenuItem? MenuCheckUpdates => _menuCheckUpdates;

        private void ConfigureUpdateMenu()
        {
            if (_menuCheckUpdates != null) return;

            _menuCheckUpdates = new ToolStripMenuItem("检查更新(&U)…")
            {
                Name = "menuHelpCheckUpdates",
                ToolTipText = "手动查一下 GitHub 上的最新发布版；不会自动下载或安装"
            };

            _menuCheckUpdates.Click += async (s, e) => await CheckForUpdatesAsync();

            var index = menuHelp.DropDownItems.IndexOf(menuAbout);

            if (index < 0) menuHelp.DropDownItems.Add(_menuCheckUpdates);
            else menuHelp.DropDownItems.Insert(index, _menuCheckUpdates);
        }

        private async Task CheckForUpdatesAsync()
        {
            if (_checkingUpdates) return;

            _checkingUpdates = true;
            UpdateCheckMenuState();

            try
            {
                var version = typeof(MainForm).Assembly.GetName().Version?.ToString() ?? "0.0.0";
                var result = await UpdateChecker.CheckAsync(version).ConfigureAwait(true);

                if (IsDisposed) return;

                SetStatus(result.Message);

                if (!result.Succeeded)
                {
                    MessageBox.Show(
                        this,
                        result.Message + "\n\n可以手动打开项目 Releases 页查看。",
                        "检查更新失败",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);

                    return;
                }

                if (!result.HasUpdate)
                {
                    MessageBox.Show(
                        this,
                        result.Message,
                        "检查更新",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    return;
                }

                var answer = MessageBox.Show(
                    this,
                    result.Message + "\n\n要打开发布页吗？",
                    "发现新版本",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);

                if (answer == DialogResult.Yes) OpenReleasePage(result.ReleaseUrl);
            }
            catch (Exception ex)
            {
                // CheckAsync 自己不会抛；这里兜住"窗体已经关了 / 菜单已经没了"这类界面侧异常。
                AppLog.Warn("检查更新界面处理失败", ex);

                if (!IsDisposed)
                    SetStatus("检查更新失败：" + ex.Message);
            }
            finally
            {
                _checkingUpdates = false;
                UpdateCheckMenuState();
            }
        }

        private void UpdateCheckMenuState()
        {
            if (_menuCheckUpdates == null || _menuCheckUpdates.IsDisposed) return;

            _menuCheckUpdates.Enabled = !_checkingUpdates;
            _menuCheckUpdates.Text = _checkingUpdates ? "正在检查更新…" : "检查更新(&U)…";
        }

        private void OpenReleasePage(string? url)
        {
            var target = UpdateChecker.IsTrustedReleaseUrl(url)
                ? url!
                : UpdateChecker.ReleasesPage;

            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                SetStatus("已在浏览器中打开发布页：" + target);
            }
            catch (Exception ex)
            {
                ShowError("打开发布页失败", ex);
            }
        }
    }
}

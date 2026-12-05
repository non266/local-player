using System;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;
using 播放器.Ui;

namespace 播放器
{
    /// <summary>
    /// 歌单历史（1.38.0）：覆盖保存前的旧版查看 / 恢复。
    /// <para>
    /// 菜单项每次下拉时按当前歌单重建；恢复本身要确认、写回、重新载入，
    /// 都在这里和 <see cref="PlaylistVersionStore"/> 里完成，历史窗口只把选中的版本交回来。
    /// </para>
    /// </summary>
    public partial class MainForm
    {
        internal const string PlaylistHistoryMenuName = "menuPlaylistHistory";

        /// <summary>在「覆盖保存」之后插一项歌单历史。</summary>
        internal void AddPlaylistHistoryMenu(ToolStripItemCollection items)
        {
            var count = PlaylistVersionStore.Count(_playlists.CurrentName);

            var item = new ToolStripMenuItem($"歌单历史（{count} 版）…")
            {
                Name = PlaylistHistoryMenuName,
                Enabled = count > 0,
                ToolTipText = count > 0
                    ? "查看覆盖保存前的旧版；恢复会先给当前版也留一档"
                    : "覆盖保存前会自动留一版；现在还没有旧版"
            };

            item.Click += (s, e) => ShowPlaylistHistory();
            items.Add(item);
        }

        internal void ShowPlaylistHistory()
        {
            var name = _playlists.CurrentName;

            if (name.Length == 0)
            {
                SetStatus("当前列表还没有对应的歌单，没有歌单历史");
                return;
            }

            var version = PlaylistHistoryDialog.Show(this, _palette, name);

            if (version == null) return;

            RestorePlaylistVersion(name, version, confirm: true);
        }

        /// <summary>给冒烟测试用：跳过确认框，直接走真实恢复路径。</summary>
        internal bool RestorePlaylistVersionForTest(string name, string versionPath)
        {
            var version = PlaylistVersionStore.List(name)
                .FirstOrDefault(item => string.Equals(item.FilePath, versionPath, StringComparison.OrdinalIgnoreCase));

            if (version == null) return false;

            return RestorePlaylistVersion(name, version, confirm: false);
        }

        private bool RestorePlaylistVersion(string name, PlaylistVersion version, bool confirm)
        {
            var wasCurrent = _playlists.IsCurrent(name);

            if (confirm)
            {
                var text = $"要把「{name}」恢复成 {version.ContentModifiedLocal:yyyy-MM-dd HH:mm:ss} 这一版吗？\n\n"
                           + "当前内容会先留一版，然后重新载入这份歌单（会停止播放）。";

                if (wasCurrent && _playlists.Modified)
                {
                    text += "\n\n这个歌单还有未保存的改动；恢复历史版本会丢弃这些改动，"
                            + "且不会自动保存。";
                }

                var answer = MessageBox.Show(
                    this, text, "恢复歌单历史版本",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question);

                if (answer != DialogResult.Yes) return false;
            }

            if (!PlaylistVersionStore.Restore(name, version.FilePath, out var error))
            {
                Warn("恢复歌单历史失败", error);
                return false;
            }

            if (!wasCurrent)
            {
                SetStatus($"已把歌单「{name}」恢复成 {version.ContentModifiedLocal:yyyy-MM-dd HH:mm:ss} 这一版");
                return true;
            }

            if (!LoadPlaylistFromLibrary(name, replace: true))
            {
                SetStatus($"歌单「{name}」的历史版本已经写回，但重新载入失败；"
                          + "可以从「歌单历史」再试一次，或直接载入这份歌单");
                return false;
            }

            SetStatus($"已把歌单「{name}」恢复成 {version.ContentModifiedLocal:yyyy-MM-dd HH:mm:ss} 这一版"
                      + "（恢复前的版本也留了一档）");
            return true;
        }
    }
}

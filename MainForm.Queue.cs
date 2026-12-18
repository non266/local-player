using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;
using 播放器.Ui;

namespace 播放器
{
    /// <summary>
    /// 「下一首播放」队列：把选中的几项排到当前这首后面（临时插播，最多
    /// <see cref="PlaybackQueue.Capacity"/> 条、不重复），当前这首<b>自然播完</b>时先播队首，
    /// 队列空了再回到列表原来的位置继续。
    /// <para>
    /// 队列和列表是两件事：插播时<b>不动列表的当前项</b>（<c>PlayIndex(…, keepCurrent: true)</c>），
    /// 所以"回到列表继续"是从插播之前那一项的下一条接着走——这正是按「下一首播放」时想要的意思。
    /// 队列不落盘，关掉程序就没了（见 <see cref="PlaybackQueue"/>）。
    /// </para>
    /// </summary>
    public partial class MainForm
    {
        private ToolStripMenuItem? _menuPlayNext;

        private ToolStripMenuItem? _menuClearQueue;

        private ToolStripMenuItem? _menuViewQueue;

        private ToolStripMenuItem? _cmsViewQueue;

        private PlaybackQueueDialog? _queueDialog;

        /// <summary>只读入口，给冒烟测试用（主工程里有 <c>InternalsVisibleTo("SmokeTest")</c>）。</summary>
        internal PlaybackQueue Queue => _workspace.Queue;

        internal ToolStripMenuItem? MenuPlayNext => _menuPlayNext;

        internal ToolStripMenuItem? MenuClearQueue => _menuClearQueue;

        internal ToolStripMenuItem? MenuViewQueue => _menuViewQueue;

        internal ToolStripMenuItem? CmsViewQueue => _cmsViewQueue;

        internal PlaybackQueueDialog? QueueDialogForTest => _queueDialog;

        private void ConfigureQueueMenu()
        {
            menuPlayback.DropDownItems.Add(new ToolStripSeparator());

            _menuPlayNext = new ToolStripMenuItem("下一首播放") { Name = "menuPlayNext" };
            _menuPlayNext.Click += (s, e) => QueueSelectedForNext();
            menuPlayback.DropDownItems.Add(_menuPlayNext);

            _menuViewQueue = new ToolStripMenuItem("查看下一首队列…")
            {
                Name = "menuViewQueue",
                ToolTipText = "按实际播放顺序查看、调整或移除下一首要播的条目"
            };
            _menuViewQueue.Click += (s, e) => ShowPlaybackQueueDialog();
            menuPlayback.DropDownItems.Add(_menuViewQueue);

            _menuClearQueue = new ToolStripMenuItem("清空下一首队列") { Name = "menuClearQueue" };
            _menuClearQueue.Click += (s, e) => ClearPlayNextQueue();
            menuPlayback.DropDownItems.Add(_menuClearQueue);

            _cmsViewQueue = new ToolStripMenuItem("查看下一首队列…")
            {
                Name = "cmsViewQueue",
                ToolTipText = "按实际播放顺序查看、调整或移除下一首要播的条目"
            };
            _cmsViewQueue.Click += (s, e) => ShowPlaybackQueueDialog();

            var queueIndex = contextMenuPlaylist.Items.IndexOf(cmsPlayNext);

            if (queueIndex >= 0)
                contextMenuPlaylist.Items.Insert(queueIndex + 1, _cmsViewQueue);
            else
                contextMenuPlaylist.Items.Add(_cmsViewQueue);

            // 队列长度只有下拉那一刻才是新的（跟 A-B 循环那几项一个道理）。
            // 右键菜单同理：它的"清空"项也要按队列空不空来置灰。
            menuPlayback.DropDownOpening += (s, e) => RefreshQueueMenu();
            contextMenuPlaylist.Opening += (s, e) => RefreshQueueMenu();
            RefreshQueueMenu();
        }

        private void RefreshQueueMenu()
        {
            var hasQueue = _queue.Count > 0;

            if (_menuPlayNext != null)
            {
                _menuPlayNext.Enabled = _playlist.Count > 0;
                _menuPlayNext.Text = _queue.Count == 0
                    ? "下一首播放"
                    : $"下一首播放（队列里 {_queue.Count} 项）";
            }

            if (_menuClearQueue != null)
            {
                _menuClearQueue.Enabled = hasQueue;
                _menuClearQueue.Text = _queue.Count == 0
                    ? "清空下一首队列"
                    : $"清空下一首队列（{_queue.Count} 项）";
            }

            cmsPlayNext.Enabled = _playlist.Count > 0;
            cmsClearQueue.Enabled = hasQueue;

            // 空队列也能打开看一眼空状态；窗口里只有关闭可点，不会假装能编辑。
            if (_menuViewQueue != null) _menuViewQueue.Enabled = true;
            if (_cmsViewQueue != null) _cmsViewQueue.Enabled = true;
        }

        /// <summary>
        /// 队列变了的唯一界面出口：菜单 / 列表上的 ▶ / 仍打开的窗口一次刷新完（1.47.0）。
        /// 协调器的 <see cref="PlaybackCoordinator.QueueChanged"/> 与主窗体自己入队、清空、
        /// 在队列窗口里操作都走这里，别只改模型漏掉其中一块。
        /// </summary>
        private void RefreshQueueViews()
        {
            MarkQueuedItems();
            RefreshQueueMenu();

            var dialog = _queueDialog;

            if (dialog != null && !dialog.IsDisposed)
                dialog.RefreshRows(BuildQueueRows());
        }

        private void ShowPlaybackQueueDialog()
        {
            if (_queueDialog != null && !_queueDialog.IsDisposed)
            {
                _queueDialog.Activate();
                return;
            }

            using var dialog = CreatePlaybackQueueDialog();
            dialog.ShowDialog(this);
        }

        /// <summary>冒烟用：走同一个工厂，但非模态显示，测试才能在窗口开着时驱动队列和按钮。</summary>
        internal PlaybackQueueDialog OpenPlaybackQueueDialogForTest()
        {
            var dialog = CreatePlaybackQueueDialog();
            dialog.Show(this);
            return dialog;
        }

        private PlaybackQueueDialog CreatePlaybackQueueDialog()
        {
            var dialog = new PlaybackQueueDialog(
                BuildQueueRows(),
                RemoveQueueEntry,
                MoveQueueEntry,
                ClearPlayNextQueue);

            dialog.ApplyPalette(_palette);
            dialog.FormClosed += (s, e) =>
            {
                if (ReferenceEquals(_queueDialog, dialog)) _queueDialog = null;
            };

            _queueDialog = dialog;
            return dialog;
        }

        private IReadOnlyList<PlaybackQueueRow> BuildQueueRows()
        {
            var rows = new List<PlaybackQueueRow>(_queue.Count);

            foreach (var path in _queue.Paths)
            {
                var index = _playlist.IndexOfPath(path);
                var item = index >= 0 && index < _playlist.Count ? _playlist.Items[index] : null;

                rows.Add(new PlaybackQueueRow(
                    path,
                    QueueEntryTitle(path, item),
                    QueueEntryLocation(path)));
            }

            return rows;
        }

        internal static string QueueEntryTitle(string path, PlaylistItem? item)
        {
            if (item != null && !string.IsNullOrWhiteSpace(item.Title))
                return item.DisplayName;

            // 未命名网络地址不能把完整 query / userinfo 直接摊在标题列里。
            if (MediaFormats.IsStreamUri(path))
                return RecentStreams.Describe(path);

            return item != null ? item.DisplayName : new PlaylistItem(path).DisplayName;
        }

        internal static string QueueEntryLocation(string path) =>
            MediaFormats.IsStreamUri(path) ? RecentStreams.Describe(path) : path;

        private void RemoveQueueEntry(string path)
        {
            var label = QueueEntryTitle(path, FindQueuePlaylistItem(path));

            if (!_queue.Remove(path))
            {
                RefreshQueueViews();
                return;
            }

            RefreshQueueViews();
            SetStatus($"已从下一首队列移除「{label}」");
        }

        private void MoveQueueEntry(string path, int delta)
        {
            if (delta != -1 && delta != 1) return;

            var index = _queue.IndexOf(path);
            var target = index + delta;

            if (index < 0 || target < 0 || target >= _queue.Count)
            {
                RefreshQueueViews();
                return;
            }

            if (!_queue.Move(index, target)) return;

            RefreshQueueViews();
            SetStatus("已调整下一首队列顺序");
        }

        private PlaylistItem? FindQueuePlaylistItem(string path)
        {
            var index = _playlist.IndexOfPath(path);
            return index >= 0 && index < _playlist.Count ? _playlist.Items[index] : null;
        }

        /// <summary>把列表里选中的那几项排进「下一首播放」（右键菜单与「播放」菜单共用）。</summary>
        private void QueueSelectedForNext() => QueueForNext(GetSelectedPlaylistIndices());

        private void QueueForNext(IReadOnlyList<int> indexes)
        {
            if (indexes.Count == 0)
            {
                SetStatus("先在列表里选一项，再点「下一首播放」");
                return;
            }

            var paths = new List<string>();

            foreach (var index in indexes)
            {
                if (index < 0 || index >= _playlist.Count) continue;

                paths.Add(_playlist.Items[index].FilePath);
            }

            QueuePathsForNext(paths);
        }

        /// <summary>
        /// 把一批路径排进「下一首播放」；文件浏览器与播放列表右键共用这一条。
        /// </summary>
        private void QueuePathsForNext(IReadOnlyList<string> paths)
        {
            if (paths.Count == 0)
            {
                SetStatus("先选一项，再点「下一首播放」");
                return;
            }

            var added = 0;
            var already = 0;
            var full = 0;

            foreach (var path in paths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;

                switch (_queue.Enqueue(path))
                {
                    case QueueAddResult.Added:
                        added++;
                        break;
                    case QueueAddResult.AlreadyQueued:
                        already++;
                        break;
                    case QueueAddResult.Full:
                        full++;
                        break;
                }
            }

            RefreshQueueViews();

            // 一条都没进也要说清为什么，别让用户以为点了没反应。
            if (added == 0)
            {
                SetStatus(full > 0
                    ? $"「下一首播放」队列最多 {PlaybackQueue.Capacity} 条，现在满了"
                    : $"选中的 {already} 条已经在「下一首播放」队列里了");
                return;
            }

            var extra = already > 0 ? $"，另有 {already} 条本来就在队里" : string.Empty;
            var fullNote = full > 0 ? $"，{full} 条没进（队列最多 {PlaybackQueue.Capacity} 条）" : string.Empty;

            SetStatus($"已排入「下一首播放」{added} 条{extra}{fullNote}"
                    + $"（队列里现在有 {_queue.Count} 项）");
        }

        private void ClearPlayNextQueue()
        {
            if (_queue.Count == 0)
            {
                SetStatus("「下一首播放」队列本来就是空的");
                return;
            }

            var count = _queue.Count;
            _queue.Clear();
            RefreshQueueViews();

            SetStatus($"已清空「下一首播放」队列（{count} 项）");
        }

        /// <summary>
        /// 把队列里的路径同步到列表项的 <c>▶</c> 标记上。
        /// <para>队列只认路径，标记挂在列表项上，所以每次队列一变都要对一遍。</para>
        /// </summary>
        private void MarkQueuedItems()
        {
            var changed = false;

            foreach (var item in _playlist.Items)
            {
                var queued = _queue.Contains(item.FilePath);
                if (item.Queued == queued) continue;

                item.Queued = queued;
                changed = true;
            }

            if (changed) RefreshPlaylistView();
        }

        /// <summary>状态栏里那句"队列里还有几项"（队空时什么都不加）。</summary>
        private string QueueStatusSuffix() =>
            _queue.Count == 0 ? string.Empty : $"（「下一首播放」队列里还有 {_queue.Count} 项）";

        /// <summary>
        /// 正在播的这一项在列表里的索引（按引擎真正打开的路径找）。
        /// <para>
        /// 不能只看 <c>_playlist.CurrentIndex</c>：插播时列表当前项是<b>刻意不动</b>的
        /// （见 <see cref="PlaybackCoordinator"/> 的插播逻辑），照它找会指到另外一首。
        /// </para>
        /// <para>不在列表里（不在 / 还没播）返回 <c>-1</c>。</para>
        /// </summary>
        private int PlayingPlaylistIndex()
        {
            var path = _engine.CurrentPath;
            if (string.IsNullOrEmpty(path)) return -1;

            return _playlist.IndexOfPath(path);
        }

        /// <summary>
        /// 正在播的这一份怎么称呼（状态栏用）。
        /// <para>同样按引擎路径认，不按列表当前项——否则插播时会报成另外一首。</para>
        /// </summary>
        private string NowPlayingDisplayName()
        {
            var path = _engine.CurrentPath;
            if (string.IsNullOrEmpty(path)) return _playlist.Current?.DisplayName ?? string.Empty;

            var item = _playlist.Items.FirstOrDefault(
                candidate => string.Equals(candidate.FilePath, path, System.StringComparison.OrdinalIgnoreCase));

            if (item != null) return item.DisplayName;

            try
            {
                return Path.GetFileName(path);
            }
            catch (System.ArgumentException)
            {
                return path;
            }
        }
    }
}

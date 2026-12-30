using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;
using 播放器.Ui;

namespace 播放器
{
    /// <summary>
    /// 丢失媒体重新定位（1.44.0；1.45.0 起窗口可累计多个搜索文件夹并手选同名候选）：
    /// 右键入口、调用窗口、核对后换路径。
    /// 窗口只负责把「找到哪儿」交给主窗体；真正的模型修改 / 历史 / 队列都在这里。
    /// </summary>
    public partial class MainForm
    {
        private ToolStripMenuItem? _cmsRelocateMedia;

        /// <summary>测试用：右键菜单里的「重新定位丢失的媒体」。</summary>
        internal ToolStripMenuItem? MenuRelocateMedia => _cmsRelocateMedia;

        /// <summary>
        /// 在右键菜单里加「重新定位丢失的媒体…」。与「找出重复项 / 移除重复项」同一做法，
        /// 运行时插在它们后面，不改 Designer。
        /// </summary>
        private void ConfigureRelocateMediaMenu()
        {
            if (_cmsRelocateMedia != null) return;

            _cmsRelocateMedia = new ToolStripMenuItem("重新定位丢失的媒体…")
            {
                Name = "cmsRelocateMedia",
                ToolTipText = "只检查本地媒体：可添加多个文件夹，按同名文件改路径（同名多份可手动选择），"
                              + "可撤销；不移动 / 删除文件"
            };

            _cmsRelocateMedia.Click += (s, e) => ShowRelocateMediaDialog();

            var anchor = _cmsRemoveDuplicates;
            var index = anchor == null ? -1 : contextMenuPlaylist.Items.IndexOf(anchor);

            if (index < 0) contextMenuPlaylist.Items.Add(_cmsRelocateMedia);
            else contextMenuPlaylist.Items.Insert(index + 1, _cmsRelocateMedia);
        }

        private void ShowRelocateMediaDialog()
        {
            if (_playlist.Count == 0)
            {
                SetStatus("播放列表是空的，没有需要重新定位的媒体");
                return;
            }

            var snapshot = _playlist.Items.ToList();
            var selected = RelocateMediaDialog.Show(this, _palette, snapshot);

            if (selected == null || selected.Count == 0) return;

            ApplyRelocations(selected);
        }

        /// <summary>测试用：跳过模态窗口，直接走与「应用」相同的核对 / 提交路径。</summary>
        internal int ApplyRelocationsForTest(IReadOnlyList<RelocationCandidate> candidates) =>
            ApplyRelocations(candidates);

        private int ApplyRelocations(IReadOnlyList<RelocationCandidate> candidates)
        {
            if (candidates == null || candidates.Count == 0) return 0;

            var accepted = new Dictionary<int, string>();
            var oldPaths = new Dictionary<int, string>();
            var seen = new HashSet<int>();
            var existing = new HashSet<string>(
                _playlist.GetPaths(), StringComparer.OrdinalIgnoreCase);
            var playing = _engine.CurrentPath;
            var skipped = 0;
            var duplicateTargets = 0;

            foreach (var candidate in candidates)
            {
                var missing = candidate?.Missing;
                var newPath = candidate?.NewPath;

                if (missing == null || !seen.Add(missing.Index))
                {
                    skipped++;
                    continue;
                }

                if (missing.Index < 0 || missing.Index >= _playlist.Count ||
                    !string.Equals(
                        _playlist.Items[missing.Index].FilePath,
                        missing.OldPath,
                        StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(newPath) ||
                    string.Equals(missing.OldPath, newPath, StringComparison.OrdinalIgnoreCase) ||
                    MediaFormats.IsLocationUri(newPath) ||
                    MediaFormats.IsNetworkPath(newPath) ||
                    string.Equals(playing, missing.OldPath, StringComparison.OrdinalIgnoreCase) ||
                    File.Exists(missing.OldPath) ||
                    !File.Exists(newPath))
                {
                    skipped++;
                    continue;
                }

                accepted[missing.Index] = newPath!;
                oldPaths[missing.Index] = missing.OldPath;

                if (existing.Contains(newPath!)) duplicateTargets++;
            }

            if (accepted.Count == 0)
            {
                SetStatus("没有可应用的重新定位（目标文件不存在，或播放列表已经变化）");
                return 0;
            }

            var applied = 0;

            BeginPlaylistEdit(PlaylistEditKind.Relocation);
            var success = false;
            try
            {
                applied = _playlist.ReplacePaths(accepted);
                success = applied > 0;

                if (applied > 0)
                {
                    var queued = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                    foreach (var pair in oldPaths)
                        queued[pair.Value] = accepted[pair.Key];

                    _playback.ReplaceQueuedPaths(queued);
                    _scanner.Enqueue(accepted.Values);
                }
            }
            finally
            {
                EndPlaylistEdit(success);
            }

            if (applied == 0)
            {
                SetStatus("没有可应用的重新定位");
                return 0;
            }

            // 播放记忆只跟本次真正换成功的路径走；同一条旧路径在列表里出现多次时，
            // 只有第一条被接受的映射拥有它的记忆（不让一份历史复制到多个目标）。
            var migrationPairs = new List<KeyValuePair<string, string>>();
            var seenOldPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var index in accepted.Keys.OrderBy(i => i))
            {
                if (!oldPaths.TryGetValue(index, out var oldPath)) continue;
                if (!seenOldPaths.Add(oldPath)) continue;

                migrationPairs.Add(new KeyValuePair<string, string>(oldPath, accepted[index]));
            }

            PlaybackHistoryRelocationResult historyMigration;

            try
            {
                historyMigration = _historyService.History.RelocatePaths(migrationPairs);
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("重新定位后迁移播放记忆失败", ex);
                historyMigration = PlaybackHistoryRelocationResult.Fail("播放历史迁移失败");
            }

            OnlineCacheRelocationResult cacheMigration;

            try
            {
                cacheMigration = _onlineCache.RelocateManualEntries(migrationPairs);
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("重新定位后迁移手选在线缓存失败", ex);
                cacheMigration = new OnlineCacheRelocationResult();
            }

            PlaybackBookmarksRelocationResult bookmarkMigration;

            try
            {
                bookmarkMigration = _bookmarks.RelocatePaths(migrationPairs);
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("重新定位后迁移播放书签失败", ex);
                bookmarkMigration = new PlaybackBookmarksRelocationResult
                {
                    Ok = false,
                    Error = "播放书签迁移失败"
                };
            }

            // 书签路径变了，之前那次删除的撤销快照可能指向旧路径，直接作废，避免撤回到旧位置。
            if (bookmarkMigration.Ok &&
                (bookmarkMigration.MovedFiles > 0 || bookmarkMigration.MergedFiles > 0))
            {
                _libraryBookmarkUndo = null;
            }

            var parts = new List<string>
            {
                "已重新定位 " + applied + " 项（Ctrl+Z 可撤销）"
            };

            if (historyMigration.Ok)
            {
                var historyMoved = historyMigration.Moved + historyMigration.Merged;
                if (historyMoved > 0)
                {
                    parts.Add("播放记忆已迁移 " + historyMoved + " 项"
                              + (historyMigration.Merged > 0
                                  ? "（其中 " + historyMigration.Merged + " 项与目标已有记录合并）"
                                  : string.Empty));
                }
            }
            else
            {
                parts.Add("播放记忆未迁移：" + historyMigration.Error);
            }

            if (cacheMigration.Moved > 0)
                parts.Add("手选歌词 / 封面缓存已迁移 " + cacheMigration.Moved + " 条");

            if (cacheMigration.Conflicts > 0)
            {
                parts.Add(cacheMigration.Conflicts
                          + " 条手选缓存因目标已有手选条目未覆盖（两边都保留）");
            }

            if (cacheMigration.Failed > 0)
                parts.Add(cacheMigration.Failed + " 条手选缓存迁移失败（旧条目保留）");

            if (bookmarkMigration.Ok)
            {
                if (bookmarkMigration.BookmarkCount > 0)
                {
                    parts.Add("播放书签已迁移 " + bookmarkMigration.BookmarkCount + " 条（"
                              + (bookmarkMigration.MovedFiles + bookmarkMigration.MergedFiles) + " 个文件"
                              + (bookmarkMigration.MergedFiles > 0
                                  ? "，其中 " + bookmarkMigration.MergedFiles + " 个与目标已有书签合并"
                                  : string.Empty)
                              + "）");
                }
            }
            else
            {
                parts.Add("播放书签未迁移：" + bookmarkMigration.Error);
            }

            if ((historyMigration.Ok && historyMigration.Moved + historyMigration.Merged > 0) ||
                cacheMigration.Moved > 0 ||
                (bookmarkMigration.Ok && bookmarkMigration.BookmarkCount > 0))
            {
                parts.Add("撤销只还原列表路径，不迁回播放记忆");
            }

            if (skipped > 0) parts.Add("跳过 " + skipped + " 项");
            if (duplicateTargets > 0)
                parts.Add(duplicateTargets + " 项的新路径已在列表中，可用「移除重复项」清理");

            RefreshBookmarksUi();
            SetStatus(string.Join("；", parts));
            UpdateWindowTitle();

            return applied;
        }
    }
}

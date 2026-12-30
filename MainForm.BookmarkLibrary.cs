using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Windows.Forms;
using 播放器.Core;
using 播放器.Ui;

namespace 播放器
{
    /// <summary>
    /// 跨文件播放书签库（1.53.0；1.56.0 起可直接打开并定位、改时间、撤销本窗口最近一次删除、
    /// 导入 / 导出备份）。所有文件的书签仍由 <see cref="PlaybackBookmarks"/> 持有；
    /// 这里只处理菜单入口、窗口生命周期、按「路径 + ID」定位与文件读写。
    /// </summary>
    public partial class MainForm : Form
    {
        private BookmarkLibraryDialog? _bookmarkLibraryDialog;

        /// <summary>书签库最近一次删除的完整快照；只活在本次运行内，只用于撤销那一次删除。</summary>
        private IReadOnlyList<PlaybackBookmarkLibraryEntry>? _libraryBookmarkUndo;

        internal BookmarkLibraryDialog? BookmarkLibraryDialogForTest => _bookmarkLibraryDialog;

        internal int BookmarkLibraryUndoCountForTest => _libraryBookmarkUndo?.Count ?? 0;

        private void ShowBookmarkLibraryDialog()
        {
            if (_bookmarkLibraryDialog == null || _bookmarkLibraryDialog.IsDisposed)
            {
                var actions = new BookmarkLibraryActions(
                    EditLibraryBookmarkNote,
                    EditLibraryBookmarkTime,
                    OpenLibraryBookmark,
                    DeleteLibraryBookmarks,
                    UndoLibraryBookmarkDelete,
                    () => ImportLibraryBookmarks(),
                    () => ExportLibraryBookmarks());

                var dialog = new BookmarkLibraryDialog(actions);

                dialog.ApplyPalette(_palette);
                dialog.FormClosed += (s, e) =>
                {
                    if (ReferenceEquals(_bookmarkLibraryDialog, dialog)) _bookmarkLibraryDialog = null;
                };

                _bookmarkLibraryDialog = dialog;
            }

            RefreshBookmarksUi();

            if (!_bookmarkLibraryDialog.Visible)
                _bookmarkLibraryDialog.Show(this);
            else
                _bookmarkLibraryDialog.Activate();
        }

        /// <summary>冒烟用：走同一个工厂，显示非模态窗口并返回它。</summary>
        internal BookmarkLibraryDialog? OpenBookmarkLibraryDialogForTest()
        {
            ShowBookmarkLibraryDialog();
            return _bookmarkLibraryDialog;
        }

        /// <summary>窗口只收内存快照；播放 / 换歌 / 增删改后重新推送条目、可写状态与撤销条数。</summary>
        private void RefreshBookmarkLibrary()
        {
            var dialog = _bookmarkLibraryDialog;
            if (dialog == null || dialog.IsDisposed) return;

            var notice = _bookmarks.LoadError != null
                ? "播放书签当前是只读的：" + _bookmarks.LoadError
                : _bookmarks.LoadWarning;

            dialog.RefreshView(
                _bookmarks.ListAll(),
                !_bookmarks.IsReadOnly,
                _libraryBookmarkUndo?.Count ?? 0,
                notice);
        }

        private PlaybackBookmark? FindBookmarkByKey(PlaybackBookmarkKey key)
        {
            foreach (var bookmark in _bookmarks.List(key.Path))
                if (string.Equals(bookmark.Id, key.Id, StringComparison.Ordinal)) return bookmark;

            return null;
        }

        private IWin32Window? BookmarkLibraryOwner()
        {
            return _bookmarkLibraryDialog != null &&
                   !_bookmarkLibraryDialog.IsDisposed &&
                   _bookmarkLibraryDialog.Visible
                ? _bookmarkLibraryDialog
                : null;
        }

        /// <summary>
        /// 书签库的改备注：不要求这个文件是当前媒体，也不能套单文件窗口的当前路径守卫。
        /// 仍按路径 + ID 重查真实记录；窗口期间被另一窗口删掉就说明并刷新，不写错对象。
        /// </summary>
        internal bool EditLibraryBookmarkNote(PlaybackBookmarkKey key)
        {
            if (_bookmarks.IsReadOnly)
            {
                SetStatus("播放书签当前是只读的：" + _bookmarks.LoadError);
                return false;
            }

            var bookmark = FindBookmarkByKey(key);
            if (bookmark == null)
            {
                SetStatus("找不到这条书签，可能已经刚被删除；请刷新后再试");
                RefreshBookmarksUi();
                return false;
            }

            var stamp = BookmarkTimeText(bookmark.PositionMs);
            var name = Path.GetFileName(key.Path);
            var hint = $"只修改备注，不改位置（{stamp}）；这个文件不必正在播放。"
                       + Environment.NewLine
                       + "备注可选，最多 " + PlaybackBookmarks.MaximumNoteLength + " 个字符。";

            var result = ShowBookmarkNotePrompt(
                "修改书签备注", hint, bookmark.Note, note =>
                {
                    var updated = _bookmarks.UpdateNote(key.Path, key.Id, note);
                    if (!updated.Ok) return updated.Error;

                    RefreshBookmarksUi();
                    SetStatus("已修改书签备注（" + (name.Length == 0 ? key.Path : name) + " · " + stamp + "）");
                    return null;
                }, BookmarkLibraryOwner());

            return result != null;
        }

        /// <summary>时间输入框的默认文本：整秒用 hh:mm:ss，有毫秒就带上 .fff，保证原样往回读。</summary>
        internal static string BookmarkEditableTimeText(long positionMs)
        {
            var span = TimeSpan.FromMilliseconds(Math.Max(0, positionMs));
            var text = TimeFormatter.FormatWithHours(span);
            return span.Milliseconds == 0
                ? text
                : text + "." + span.Milliseconds.ToString("000", CultureInfo.InvariantCulture);
        }

        /// <summary>解析书签时间输入：复用 TimeFormatter.TryParse，再挡掉溢出并换算成整毫秒。</summary>
        internal static bool TryParseBookmarkTime(string? text, out long positionMs, out string error)
        {
            positionMs = 0;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(text))
            {
                error = "请输入时间码，例如 90、1:30 或 00:01:23.456";
                return false;
            }

            var trimmed = text.Trim();

            // 直接填秒数时 90 就是 90 秒（TimeFormatter.TryParse 的单段只接受 <60 秒，
            // 这里按书签输入的习惯放宽；带冒号的写法仍共用它的规则）。
            if (!trimmed.Contains(':'))
            {
                if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) ||
                    double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
                {
                    error = "时间码看不懂：请输入如 90、1:30 或 00:01:23.456";
                    return false;
                }

                var totalMilliseconds = seconds * 1000.0;
                if (totalMilliseconds > long.MaxValue)
                {
                    error = "时间码过大或无法换算";
                    return false;
                }

                positionMs = (long)Math.Round(totalMilliseconds, MidpointRounding.AwayFromZero);
                return true;
            }

            TimeSpan span;

            try
            {
                if (!TimeFormatter.TryParse(trimmed, out span))
                {
                    error = "时间码看不懂：请输入如 90、1:30 或 00:01:23.456";
                    return false;
                }
            }
            catch (Exception ex) when (ex is OverflowException or ArgumentException)
            {
                error = "时间码过大或无法换算";
                return false;
            }

            var milliseconds = span.TotalMilliseconds;
            if (span < TimeSpan.Zero || double.IsNaN(milliseconds) || double.IsInfinity(milliseconds) ||
                milliseconds > long.MaxValue)
            {
                error = "时间码必须是有效的非负值";
                return false;
            }

            positionMs = (long)Math.Round(milliseconds, MidpointRounding.AwayFromZero);
            return true;
        }

        /// <summary>书签库的改时间：不要求文件正在播放，不校验时长；只改时间点，不改备注 / ID。</summary>
        internal bool EditLibraryBookmarkTime(PlaybackBookmarkKey key)
        {
            if (_bookmarks.IsReadOnly)
            {
                SetStatus("播放书签当前是只读的：" + _bookmarks.LoadError);
                return false;
            }

            var bookmark = FindBookmarkByKey(key);
            if (bookmark == null)
            {
                SetStatus("找不到这条书签，可能已经刚被删除；请刷新后再试");
                RefreshBookmarksUi();
                return false;
            }

            var oldStamp = BookmarkTimeText(bookmark.PositionMs);
            var name = Path.GetFileName(key.Path);
            var hint = $"只修改时间点（现在是 {oldStamp}），不改备注与 ID；这个文件不必正在播放。"
                       + Environment.NewLine
                       + "可填 90、1:30 或 00:01:23.456（小数秒可选）；不能为负，不按文件时长截断。";

            var result = ShowBookmarkNotePrompt(
                "修改书签时间", hint, BookmarkEditableTimeText(bookmark.PositionMs), text =>
                {
                    if (!TryParseBookmarkTime(text, out var positionMs, out var parseError))
                        return parseError;

                    if (positionMs == bookmark.PositionMs)
                    {
                        SetStatus("书签时间没有变化");
                        return null;
                    }

                    var updated = _bookmarks.UpdatePosition(key.Path, key.Id, positionMs);
                    if (!updated.Ok) return updated.Error;

                    RefreshBookmarksUi();
                    RefreshCommandSurfaces();
                    SetStatus("已修改书签时间（" + (name.Length == 0 ? key.Path : name) + " · "
                              + oldStamp + " → " + BookmarkTimeText(positionMs) + "）");
                    return null;
                }, BookmarkLibraryOwner());

            return result != null;
        }

        /// <summary>
        /// 打开并定位：当前文件走原有跳转；列表里已有就切过去；不在列表就追加一项再播放。
        /// 追加只通过播放列表模型加单个文件，不经过目录 / m3u 分类。
        /// </summary>
        internal bool OpenLibraryBookmark(PlaybackBookmarkKey key)
        {
            if (!PlaybackBookmarks.TryNormalizeLocalPath(key.Path, out var fullPath, out _))
            {
                SetStatus("找不到这条书签对应的本地文件记录，请刷新后再试");
                RefreshBookmarksUi();
                return false;
            }

            var bookmark = FindBookmarkByKey(new PlaybackBookmarkKey(fullPath, key.Id));
            if (bookmark == null)
            {
                SetStatus("找不到这条书签，可能已经刚被删除；请刷新后再试");
                RefreshBookmarksUi();
                return false;
            }

            if (!File.Exists(fullPath))
            {
                SetStatus("书签对应的文件不在了或无法访问：" + fullPath + "（书签仍保留，列表没有改动）");
                RefreshBookmarksUi();
                return false;
            }

            if (IsCurrentBookmarkFile(fullPath) && CanJumpToBookmarks())
                return JumpToBookmarkFromUi(fullPath, bookmark);

            var index = -1;
            var current = _playlist.Current;

            if (current != null &&
                string.Equals(current.FilePath, fullPath, StringComparison.OrdinalIgnoreCase))
            {
                index = _playlist.CurrentIndex;
            }

            if (index < 0) index = _playlist.IndexOfPath(fullPath);

            if (index < 0)
            {
                var added = _playlist.AddRangeDistinct(new[] { fullPath });
                if (added.Count == 0)
                {
                    SetStatus("这个书签的文件没有加入播放列表，未开始播放");
                    RefreshBookmarksUi();
                    return false;
                }

                index = added[0];
                _scanner.Enqueue(new[] { fullPath });
                SetStatus("已把书签文件加入播放列表：" + Path.GetFileName(fullPath));
            }

            if (!_playback.PlayIndexAt(index, TimeSpan.FromMilliseconds(bookmark.PositionMs)))
            {
                SetStatus("现在不能打开这个书签");
                RefreshBookmarksUi();
                return false;
            }

            return true;
        }

        /// <summary>
        /// 删除书签库里选中的一条或多条。确认前先按路径 + ID 重查；有一个已经不在就整次拒绝，
        /// 不能假装删成功，也不能只删剩下的。实际写入走一次原子 DeleteMany；成功后才把删除前
        /// 的快照记作本窗口最近一次可撤销删除。
        /// </summary>
        internal bool DeleteLibraryBookmarks(IReadOnlyList<PlaybackBookmarkKey>? keys)
        {
            if (keys == null || keys.Count == 0) return false;

            if (_bookmarks.IsReadOnly)
            {
                SetStatus("播放书签当前是只读的：" + _bookmarks.LoadError);
                return false;
            }

            var resolved = new List<PlaybackBookmarkKey>();
            var deletedSnapshots = new List<PlaybackBookmarkLibraryEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            PlaybackBookmark? single = null;

            foreach (var key in keys)
            {
                if (!PlaybackBookmarks.TryNormalizeLocalPath(key.Path, out var fullPath, out _))
                {
                    SetStatus("找不到这条书签对应的本地文件记录，请刷新后再试");
                    RefreshBookmarksUi();
                    return false;
                }

                if (!seen.Add(fullPath + "\0" + key.Id)) continue;

                var bookmark = FindBookmarkByKey(new PlaybackBookmarkKey(fullPath, key.Id));
                if (bookmark == null)
                {
                    SetStatus("有书签已经不在库里，可能刚被删除；请刷新后再试，这次没有删除任何书签");
                    RefreshBookmarksUi();
                    return false;
                }

                single = bookmark;
                resolved.Add(new PlaybackBookmarkKey(fullPath, key.Id));
                deletedSnapshots.Add(new PlaybackBookmarkLibraryEntry(fullPath, bookmark));
            }

            if (resolved.Count == 0) return false;

            var fileCount = resolved
                .Select(key => key.Path)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();
            string prompt;

            if (resolved.Count == 1 && single != null)
            {
                var stamp = BookmarkTimeText(single.PositionMs);
                var name = Path.GetFileName(resolved[0].Path);
                var description = (name.Length == 0 ? resolved[0].Path : name) + " · " + stamp
                                  + (single.Note.Length == 0 ? " · （无备注）" : Environment.NewLine + single.Note);
                prompt = "删除这个书签？" + Environment.NewLine + Environment.NewLine + description
                         + Environment.NewLine + Environment.NewLine
                         + "删除后可在书签库点「撤销删除」（只保留最近一次，本次运行内有效）。";
            }
            else
            {
                prompt = $"删除选中的 {resolved.Count} 条书签？" + Environment.NewLine + Environment.NewLine
                         + $"来自 {fileCount} 个文件。" + Environment.NewLine + Environment.NewLine
                         + "删除后可在书签库点「撤销删除」（只保留最近一次，本次运行内有效）。";
            }

            bool confirmed;

            if (ConfirmBookmarkDeleteForTest != null)
            {
                confirmed = ConfirmBookmarkDeleteForTest(prompt);
            }
            else
            {
                var owner = BookmarkLibraryOwner() ?? this;
                confirmed = MessageBox.Show(
                    owner,
                    prompt,
                    "删除播放书签",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            }

            if (!confirmed) return false;

            var deleted = _bookmarks.DeleteMany(resolved);
            if (!deleted.Ok)
            {
                SetStatus(deleted.Error);
                RefreshBookmarksUi();
                return false;
            }

            _libraryBookmarkUndo = deletedSnapshots.ToArray();
            RefreshBookmarksUi();
            RefreshCommandSurfaces();
            SetStatus($"已删除 {deleted.DeletedCount} 条书签");
            return true;
        }

        /// <summary>撤销本窗口最近一次删除：整批原样恢复；任何一条冲突 / 超限 / 写失败都保留撤销机会。</summary>
        internal bool UndoLibraryBookmarkDelete()
        {
            if (_libraryBookmarkUndo is not { Count: > 0 } batch)
            {
                SetStatus("没有可撤销的书签删除");
                RefreshBookmarksUi();
                return false;
            }

            if (_bookmarks.IsReadOnly)
            {
                SetStatus("播放书签当前是只读的：" + _bookmarks.LoadError);
                return false;
            }

            var restored = _bookmarks.RestoreMany(batch);
            if (!restored.Ok)
            {
                SetStatus("撤销书签删除失败：" + restored.Error);
                RefreshBookmarksUi();
                return false;
            }

            _libraryBookmarkUndo = null;
            RefreshBookmarksUi();
            RefreshCommandSurfaces();
            SetStatus($"已恢复 {restored.RestoredCount} 条书签");
            return true;
        }

        internal bool ImportLibraryBookmarks()
        {
            if (_bookmarks.IsReadOnly)
            {
                SetStatus("播放书签当前是只读的：" + _bookmarks.LoadError);
                return false;
            }

            using var dialog = new OpenFileDialog
            {
                Title = "导入播放书签备份",
                Filter = "播放书签备份 (*.json)|*.json|所有文件 (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };

            return dialog.ShowDialog(this) == DialogResult.OK &&
                   ImportLibraryBookmarksFrom(dialog.FileName);
        }

        /// <summary>导入的接路径版本（测试直接调用；不在里面弹文件对话框）。</summary>
        internal bool ImportLibraryBookmarksFrom(string? path)
        {
            if (_bookmarks.IsReadOnly)
            {
                SetStatus("播放书签当前是只读的：" + _bookmarks.LoadError);
                return false;
            }

            if (string.IsNullOrWhiteSpace(path)) return false;

            try
            {
                var info = new FileInfo(path);
                if (!info.Exists)
                {
                    SetStatus("导入播放书签失败：找不到备份文件");
                    return false;
                }

                if (info.Length > PlaybackBookmarks.MaximumFileBytes)
                {
                    SetStatus($"导入播放书签失败：备份文件超过 "
                              + $"{PlaybackBookmarks.MaximumFileBytes / 1024 / 1024} MiB");
                    return false;
                }

                var parsed = PlaybackBookmarks.ParseBackup(File.ReadAllText(path));
                if (!parsed.Ok)
                {
                    SetStatus("导入播放书签失败：" + parsed.Error);
                    return false;
                }

                var imported = _bookmarks.ImportMany(parsed.Entries);
                if (!imported.Ok)
                {
                    SetStatus("导入播放书签失败：" + imported.Error);
                    return false;
                }

                RefreshBookmarksUi();
                RefreshCommandSurfaces();

                var parts = new List<string> { $"已导入 {imported.AddedCount} 条书签" };
                if (imported.DuplicateCount > 0)
                    parts.Add($"跳过重复 {imported.DuplicateCount} 条");

                var reassigned = parsed.RepairedIdCount + imported.ReassignedIdCount;
                if (reassigned > 0) parts.Add($"补新 ID {reassigned} 条");
                if (parsed.SkippedCount > 0) parts.Add($"忽略无效记录 {parsed.SkippedCount} 条");

                SetStatus(string.Join("；", parts));
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                           ArgumentException or NotSupportedException or SecurityException)
            {
                SetStatus("导入播放书签失败：" + ex.Message);
                return false;
            }
        }

        internal bool ExportLibraryBookmarks()
        {
            if (_bookmarks.IsReadOnly)
            {
                SetStatus("播放书签当前是只读的：" + _bookmarks.LoadError);
                return false;
            }

            if (_bookmarks.ListAll().Count == 0)
            {
                SetStatus("还没有书签可以导出");
                return false;
            }

            using var dialog = new SaveFileDialog
            {
                Title = "导出全部播放书签（备份含完整本地路径）",
                Filter = "播放书签备份 (*.json)|*.json|所有文件 (*.*)|*.*",
                FileName = "播放书签备份-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
                           + ".json",
                DefaultExt = "json",
                AddExtension = true,
                OverwritePrompt = true
            };

            return dialog.ShowDialog(this) == DialogResult.OK &&
                   ExportLibraryBookmarksTo(dialog.FileName);
        }

        /// <summary>导出的接路径版本；拒绝指向正在使用的 bookmarks.json，写盘全有或全无。</summary>
        internal bool ExportLibraryBookmarksTo(string? path)
        {
            if (_bookmarks.IsReadOnly)
            {
                SetStatus("播放书签当前是只读的：" + _bookmarks.LoadError);
                return false;
            }

            if (string.IsNullOrWhiteSpace(path)) return false;

            try
            {
                var destination = Path.GetFullPath(path);

                if (_bookmarks.ListAll().Count == 0)
                {
                    SetStatus("还没有书签可以导出");
                    return false;
                }

                if (string.Equals(destination, Path.GetFullPath(_bookmarks.FilePath),
                        StringComparison.OrdinalIgnoreCase))
                {
                    SetStatus("不能导出到正在使用的 bookmarks.json；请换一个文件名");
                    return false;
                }

                SafeFile.WriteAllText(destination, _bookmarks.ToBackupJson());
                SetStatus("已导出全部书签到 " + Path.GetFileName(destination)
                          + "（备份含完整本地路径，请妥善保管）");
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                           ArgumentException or NotSupportedException or SecurityException)
            {
                SetStatus("导出播放书签失败：" + ex.Message);
                return false;
            }
        }
    }
}

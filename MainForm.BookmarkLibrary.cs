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
    /// 跨文件播放书签库（1.53.0）。所有文件的书签仍由 <see cref="PlaybackBookmarks"/> 持有；
    /// 这里只处理菜单入口、窗口生命周期与按「路径 + ID」定位的操作。编辑旧文件不需要它正在播放，
    /// 但跳转仍遵守单文件窗口的当前媒体规则，书签库自身不能换歌或自动播放。
    /// </summary>
    public partial class MainForm : Form
    {
        private BookmarkLibraryDialog? _bookmarkLibraryDialog;

        internal BookmarkLibraryDialog? BookmarkLibraryDialogForTest => _bookmarkLibraryDialog;

        private void ShowBookmarkLibraryDialog()
        {
            if (_bookmarkLibraryDialog == null || _bookmarkLibraryDialog.IsDisposed)
            {
                var dialog = new BookmarkLibraryDialog(
                    EditLibraryBookmarkNote,
                    DeleteLibraryBookmarks,
                    JumpToLibraryBookmark);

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

        /// <summary>窗口只收内存快照；播放 / 换歌 / 停止只重算跳转可用路径。</summary>
        private void RefreshBookmarkLibrary()
        {
            var dialog = _bookmarkLibraryDialog;
            if (dialog == null || dialog.IsDisposed) return;

            var notice = _bookmarks.LoadError != null
                ? "播放书签当前是只读的：" + _bookmarks.LoadError
                : _bookmarks.LoadWarning;
            var jumpablePath = CanJumpToBookmarks() ? CurrentLocalBookmarkPath() : null;

            dialog.RefreshView(
                _bookmarks.ListAll(),
                !_bookmarks.IsReadOnly,
                jumpablePath,
                notice);
        }

        private PlaybackBookmark? FindBookmarkByKey(PlaybackBookmarkKey key)
        {
            foreach (var bookmark in _bookmarks.List(key.Path))
                if (string.Equals(bookmark.Id, key.Id, StringComparison.Ordinal)) return bookmark;

            return null;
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
            IWin32Window? owner = _bookmarkLibraryDialog != null &&
                                  !_bookmarkLibraryDialog.IsDisposed &&
                                  _bookmarkLibraryDialog.Visible
                ? _bookmarkLibraryDialog
                : null;

            var result = ShowBookmarkNotePrompt(
                "修改书签备注", hint, bookmark.Note, note =>
                {
                    var updated = _bookmarks.UpdateNote(key.Path, key.Id, note);
                    if (!updated.Ok) return updated.Error;

                    RefreshBookmarksUi();
                    SetStatus("已修改书签备注（" + (name.Length == 0 ? key.Path : name) + " · " + stamp + "）");
                    return null;
                }, owner);

            return result != null;
        }

        /// <summary>
        /// 删除书签库里选中的一条或多条。确认前先按路径 + ID 重查；有一个已经不在就整次拒绝，
        /// 不能假装删成功，也不能只删剩下的。实际写入走一次原子 DeleteMany。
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
                         + Environment.NewLine + Environment.NewLine + "删除后不能恢复。";
            }
            else
            {
                prompt = $"删除选中的 {resolved.Count} 条书签？" + Environment.NewLine + Environment.NewLine
                         + $"来自 {fileCount} 个文件。" + Environment.NewLine + Environment.NewLine
                         + "删除后不能恢复。";
            }

            bool confirmed;

            if (ConfirmBookmarkDeleteForTest != null)
            {
                confirmed = ConfirmBookmarkDeleteForTest(prompt);
            }
            else
            {
                var owner = _bookmarkLibraryDialog != null &&
                            !_bookmarkLibraryDialog.IsDisposed &&
                            _bookmarkLibraryDialog.Visible
                    ? (IWin32Window)_bookmarkLibraryDialog
                    : this;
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

            RefreshBookmarksUi();
            RefreshCommandSurfaces();
            SetStatus($"已删除 {deleted.DeletedCount} 条书签");
            return true;
        }

        /// <summary>只有该路径仍是当前已加载的本地文件时才能跳到书签；不替用户打开旧文件。</summary>
        internal bool JumpToLibraryBookmark(PlaybackBookmarkKey key)
        {
            if (!IsCurrentBookmarkFile(key.Path))
            {
                SetStatus("这个书签不属于当前文件，不能跳转；先播放对应文件");
                RefreshBookmarksUi();
                return false;
            }

            var bookmark = FindBookmarkByKey(key);
            if (bookmark == null)
            {
                SetStatus("找不到这条书签，可能已经刚被删除；请刷新后再试");
                RefreshBookmarksUi();
                return false;
            }

            return JumpToBookmarkFromUi(key.Path, bookmark);
        }
    }
}

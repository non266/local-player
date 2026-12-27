using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using 播放器.Core;
using 播放器.Ui;

namespace 播放器
{
    /// <summary>
    /// 按文件记住的播放书签（1.52.0）：捕获当前时间、备注弹窗、菜单 / 管理窗口与跳转。
    /// <para>
    /// 书签独立存 <c>bookmarks.json</c>，不跟历史每几秒写的那一份混在一起；这里只通过
    /// <see cref="PlaybackBookmarks"/> 改它。管理窗口始终只显示当前本地文件，过期行不能
    /// 用来改另一个文件的书签。
    /// </para>
    /// </summary>
    public partial class MainForm : Form
    {
        private readonly PlaybackBookmarks _bookmarks = new PlaybackBookmarks();

        internal PlaybackBookmarks Bookmarks => _bookmarks;

        private ToolStripMenuItem? _menuBookmarks;
        private ToolStripMenuItem? _menuAddBookmark;
        private ToolStripMenuItem? _menuManageBookmarks;
        private ToolStripMenuItem? _menuOpenBookmarkLibrary;
        private PlaybackBookmarksDialog? _bookmarksDialog;
        private bool? _bookmarkAddAvailable;

        internal ToolStripMenuItem? MenuBookmarks => _menuBookmarks;

        internal ToolStripMenuItem? MenuAddBookmark => _menuAddBookmark;

        internal ToolStripMenuItem? MenuManageBookmarks => _menuManageBookmarks;

        internal ToolStripMenuItem? MenuOpenBookmarkLibrary => _menuOpenBookmarkLibrary;

        internal PlaybackBookmarksDialog? BookmarksDialogForTest => _bookmarksDialog;

        /// <summary>冒烟测试用：替代真正弹出的备注窗口；参数与弹窗相同，返回 null 表示取消。</summary>
        [System.ComponentModel.DesignerSerializationVisibility(
            System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Func<string, string, string, Func<string, string?>, string?>? BookmarkNotePromptForTest { get; set; }

        /// <summary>冒烟测试用：替代删除前的确认框；返回 false 表示取消。</summary>
        [System.ComponentModel.DesignerSerializationVisibility(
            System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        internal Func<string, bool>? ConfirmBookmarkDeleteForTest { get; set; }

        private void ConfigureBookmarkMenu()
        {
            if (_menuBookmarks != null) return;

            _menuBookmarks = new ToolStripMenuItem("播放书签(&K)")
            {
                Name = "menuBookmarks",
                ToolTipText = "按当前文件记录时间点和备注"
            };

            _menuAddBookmark = new ToolStripMenuItem("添加书签…")
            {
                Name = "menuAddBookmark",
                ToolTipText = "在当前时刻记一个带备注的书签；不会暂停播放"
            };

            _menuManageBookmarks = new ToolStripMenuItem("管理当前文件的播放书签…")
            {
                Name = "menuManageBookmarks",
                ToolTipText = "查看、跳转、改备注或删除当前文件的播放书签"
            };
            _menuManageBookmarks.Click += (s, e) => ShowPlaybackBookmarksDialog();

            _menuOpenBookmarkLibrary = new ToolStripMenuItem("打开播放书签库…")
            {
                Name = "menuOpenBookmarkLibrary",
                ToolTipText = "管理全部文件的书签：搜索、排序、改备注、批量删除"
            };
            _menuOpenBookmarkLibrary.Click += (s, e) => ShowBookmarkLibraryDialog();

            _menuBookmarks.DropDownItems.Add(_menuAddBookmark);
            _menuBookmarks.DropDownItems.Add(_menuManageBookmarks);
            _menuBookmarks.DropDownItems.Add(_menuOpenBookmarkLibrary);
            _menuBookmarks.DropDownItems.Add(new ToolStripSeparator());
            _menuBookmarks.DropDownOpening += (s, e) => RebuildPlaybackBookmarksMenu();

            menuPlayback.DropDownItems.Add(new ToolStripSeparator());
            menuPlayback.DropDownItems.Add(_menuBookmarks);
        }

        /// <summary>
        /// 当前有媒体、是本地文件、处在可定位的播放 / 暂停状态且总时长已知。
        /// 只有这时才能捕获「现在的时刻」；已经在结尾时不把整段片尾当新书签。
        /// </summary>
        private bool TryCaptureBookmarkTarget(out string path, out long positionMs, out long durationMs)
        {
            path = string.Empty;
            positionMs = 0;
            durationMs = 0;

            if (!_engine.HasMedia ||
                _engine.State is not (PlayerState.Playing or PlayerState.Paused) ||
                !PlaybackBookmarks.TryNormalizeLocalPath(_engine.CurrentPath, out path, out _))
            {
                return false;
            }

            durationMs = _engine.Length;
            positionMs = _engine.Time;

            return durationMs > 0 && positionMs >= 0 && positionMs < durationMs;
        }

        /// <summary>命令层的「能不能加」：书签只读、位置不可记时都不算。</summary>
        private bool CanAddBookmarkNow() =>
            !_bookmarks.IsReadOnly && TryCaptureBookmarkTarget(out _, out _, out _);

        private string BookmarkAddBlockedReason()
        {
            if (_bookmarks.IsReadOnly)
                return "播放书签当前是只读的：" + _bookmarks.LoadError;

            if (!_engine.HasMedia ||
                _engine.State is not (PlayerState.Playing or PlayerState.Paused or PlayerState.Ended))
                return "先播放一个本地文件，再在当前位置添加书签";

            if (!PlaybackBookmarks.TryNormalizeLocalPath(_engine.CurrentPath, out _, out _))
                return "书签只记本地文件；网络串流、网络位置和光盘不记";

            if (_engine.Length <= 0)
                return "这个文件的时长还没读出来，稍后再添加书签";

            if (_engine.State == PlayerState.Ended || _engine.Time >= _engine.Length)
                return "已经在文件结尾，不能在这里添加书签；先重新播放再选位置";

            return "现在不能添加书签";
        }

        /// <summary>从「添加书签…」命令或管理窗口里按下按钮时进入；时间在这一刻捕获。</summary>
        internal bool AddBookmarkAtCurrentPosition()
        {
            if (!CanAddBookmarkNow())
            {
                SetStatus(BookmarkAddBlockedReason());
                return false;
            }

            if (!TryCaptureBookmarkTarget(out var path, out var positionMs, out var durationMs))
            {
                SetStatus(BookmarkAddBlockedReason());
                return false;
            }

            var stamp = BookmarkTimeText(positionMs);
            var name = Path.GetFileName(path);
            var hint = $"将记录 {stamp}（{name}）。播放不会暂停；确认前后经过的时间不会改变这个位置。"
                       + Environment.NewLine + "备注可选，最多 " + PlaybackBookmarks.MaximumNoteLength + " 个字符。";

            var result = ShowBookmarkNotePrompt(
                "添加播放书签", hint, string.Empty, note =>
                {
                    // 还在同一个文件时采纳它现在报告的时长；已经自然换歌则保留捕获时的快照。
                    var currentPath = CurrentLocalBookmarkPath();
                    var durationNow = string.Equals(currentPath, path, StringComparison.OrdinalIgnoreCase) &&
                                      _engine.HasMedia
                        ? _engine.Length
                        : durationMs;

                    if (durationNow > 0 && (positionMs < 0 || positionMs >= durationNow))
                        return "这个位置已经不在文件时长内，没有添加书签";

                    var added = _bookmarks.Add(path, positionMs, note);
                    if (!added.Ok) return added.Error;

                    RefreshBookmarksUi();
                    RefreshCommandSurfaces();
                    SetStatus("已添加书签 " + stamp + (note.Length == 0 ? string.Empty : "：" + note));
                    return null;
                });

            if (result == null && !string.IsNullOrEmpty(_bookmarks.LoadError))
                SetStatus("播放书签当前是只读的：" + _bookmarks.LoadError);

            return result != null;
        }

        private string? ShowBookmarkNotePrompt(
            string title, string hint, string initial, Func<string, string?> commit,
            IWin32Window? ownerOverride = null)
        {
            if (BookmarkNotePromptForTest != null)
                return BookmarkNotePromptForTest(title, hint, initial, commit);

            var owner = ownerOverride
                        ?? (_bookmarksDialog != null && !_bookmarksDialog.IsDisposed && _bookmarksDialog.Visible
                            ? (IWin32Window)_bookmarksDialog
                            : this);

            return BookmarkNoteDialog.Show(owner, _palette, title, hint, initial, commit);
        }

        private string? CurrentLocalBookmarkPath()
        {
            if (!_engine.HasMedia) return null;
            return PlaybackBookmarks.TryNormalizeLocalPath(_engine.CurrentPath, out var full, out _)
                ? full
                : null;
        }

        private bool IsCurrentBookmarkFile(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) ||
                !PlaybackBookmarks.TryNormalizeLocalPath(path, out var full, out _))
            {
                return false;
            }

            var current = CurrentLocalBookmarkPath();
            return current != null && string.Equals(current, full, StringComparison.OrdinalIgnoreCase);
        }

        private bool CanJumpToBookmarks()
        {
            return _engine.HasMedia &&
                   _engine.State is PlayerState.Playing or PlayerState.Paused or PlayerState.Ended &&
                   _engine.Length > 0 &&
                   CurrentLocalBookmarkPath() != null;
        }

        /// <summary>
        /// 跳到一个书签。暂停时保持暂停，正在播时继续播；已经自然播完但该媒体仍在时，
        /// 先用协调器排下一次性定位再重新播放，落到书签而不是从头。位置越界不截断、不执行。
        /// </summary>
        internal bool JumpToBookmark(PlaybackBookmark? bookmark)
        {
            if (bookmark == null || !CanJumpToBookmarks())
            {
                SetStatus("现在不能跳转书签；先播放一个本地文件并等时长读出来");
                return false;
            }

            var path = CurrentLocalBookmarkPath();
            if (!IsCurrentBookmarkFile(path))
            {
                SetStatus("这个书签不属于当前文件，不能跳转");
                return false;
            }

            var length = _engine.Length;
            if (bookmark.PositionMs < 0 || bookmark.PositionMs >= length)
            {
                SetStatus("这个书签已超过文件当前时长，没有跳转（书签仍保留）");
                return false;
            }

            var stamp = BookmarkTimeText(bookmark.PositionMs);

            if (_engine.State == PlayerState.Ended)
            {
                _playback.ScheduleResumeAt(TimeSpan.FromMilliseconds(bookmark.PositionMs));
                _engine.Play();
            }
            else
            {
                _engine.SeekTo(bookmark.PositionMs);
            }

            SetStatus("已跳到书签 " + stamp + (bookmark.Note.Length == 0 ? string.Empty : "：" + bookmark.Note));
            return true;
        }

        internal bool JumpToBookmarkFromUi(string? path, PlaybackBookmark bookmark)
        {
            if (!IsCurrentBookmarkFile(path))
            {
                SetStatus("播放已经换了文件，这个旧书签不能跳转");
                RefreshBookmarksUi();
                return false;
            }

            return JumpToBookmark(bookmark);
        }

        /// <summary>改备注只改文字，不改时间；成功才刷新列表，取消 / 写失败原文不变。</summary>
        internal bool EditBookmarkNote(string? path, PlaybackBookmark? bookmark)
        {
            if (bookmark == null) return false;

            if (!IsCurrentBookmarkFile(path))
            {
                SetStatus("播放已经换了文件，这个旧书签不能修改");
                RefreshBookmarksUi();
                return false;
            }

            if (_bookmarks.IsReadOnly)
            {
                SetStatus("播放书签当前是只读的：" + _bookmarks.LoadError);
                return false;
            }

            var stamp = BookmarkTimeText(bookmark.PositionMs);
            var hint = $"只修改备注，不改位置（{stamp}）。留空会保留一个没有备注的书签。";

            var result = ShowBookmarkNotePrompt(
                "修改书签备注", hint, bookmark.Note, note =>
                {
                    var updated = _bookmarks.UpdateNote(path, bookmark.Id, note);
                    if (!updated.Ok) return updated.Error;

                    RefreshBookmarksUi();
                    SetStatus("已修改书签备注（" + stamp + "）");
                    return null;
                });

            return result != null;
        }

        /// <summary>删除前确认；成功才移除并选相邻项。失败时原备注和原位置都保留。</summary>
        internal bool DeleteBookmark(string? path, PlaybackBookmark? bookmark)
        {
            if (bookmark == null) return false;

            if (!IsCurrentBookmarkFile(path))
            {
                SetStatus("播放已经换了文件，这个旧书签不能删除");
                RefreshBookmarksUi();
                return false;
            }

            if (_bookmarks.IsReadOnly)
            {
                SetStatus("播放书签当前是只读的：" + _bookmarks.LoadError);
                return false;
            }

            var stamp = BookmarkTimeText(bookmark.PositionMs);
            var description = stamp + (bookmark.Note.Length == 0 ? string.Empty : "：" + bookmark.Note);

            bool confirmed;

            if (ConfirmBookmarkDeleteForTest != null)
            {
                confirmed = ConfirmBookmarkDeleteForTest(description);
            }
            else
            {
                var owner = _bookmarksDialog != null && !_bookmarksDialog.IsDisposed && _bookmarksDialog.Visible
                    ? (IWin32Window)_bookmarksDialog
                    : this;
                confirmed = MessageBox.Show(
                    owner,
                    "删除这个书签？" + Environment.NewLine + Environment.NewLine + description
                    + Environment.NewLine + Environment.NewLine + "删除后不能恢复。",
                    "删除播放书签",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            }

            if (!confirmed) return false;

            var deleted = _bookmarks.Delete(path, bookmark.Id);

            if (!deleted.Ok)
            {
                SetStatus(deleted.Error);
                return false;
            }

            RefreshBookmarksUi();
            RefreshCommandSurfaces();
            SetStatus("已删除书签 " + stamp);
            return true;
        }

        private void ShowPlaybackBookmarksDialog()
        {
            if (!IsCurrentBookmarkFile(CurrentLocalBookmarkPath()))
            {
                SetStatus("先播放一个本地文件，再管理它的播放书签");
                return;
            }

            if (_bookmarksDialog == null || _bookmarksDialog.IsDisposed)
            {
                var dialog = new PlaybackBookmarksDialog(
                    AddBookmarkAtCurrentPosition,
                    JumpToBookmarkFromUi,
                    EditBookmarkNote,
                    DeleteBookmark);

                dialog.ApplyPalette(_palette);
                dialog.FormClosed += (s, e) =>
                {
                    if (ReferenceEquals(_bookmarksDialog, dialog)) _bookmarksDialog = null;
                };

                _bookmarksDialog = dialog;
            }

            RefreshBookmarksUi();

            if (!_bookmarksDialog.Visible)
                _bookmarksDialog.Show(this);
            else
                _bookmarksDialog.Activate();
        }

        /// <summary>冒烟用：走同一个工厂，显示非模态窗口并返回它。</summary>
        internal PlaybackBookmarksDialog? OpenPlaybackBookmarksDialogForTest()
        {
            ShowPlaybackBookmarksDialog();
            return _bookmarksDialog;
        }

        /// <summary>
        /// 书签唯一界面出口：子菜单、窗口、按钮可用性与命令表面一次刷新。由播放状态变化、
        /// 增删改与重新定位完成后调用；没有窗口时只重建菜单。
        /// </summary>
        internal void RefreshBookmarksUi()
        {
            if (_menuBookmarks == null) return;

            RebuildPlaybackBookmarksMenu();
            RefreshCurrentBookmarkDialog();
            RefreshBookmarkLibrary();
        }

        private void RefreshCurrentBookmarkDialog()
        {
            var dialog = _bookmarksDialog;
            if (dialog == null || dialog.IsDisposed) return;

            var path = CurrentLocalBookmarkPath();
            var bookmarks = path == null ? Array.Empty<PlaybackBookmark>() : _bookmarks.List(path);
            var name = path == null ? null : Path.GetFileName(path);
            var notice = _bookmarks.LoadError != null
                ? "播放书签当前是只读的：" + _bookmarks.LoadError
                : _bookmarks.LoadWarning;

            dialog.RefreshView(
                path,
                name,
                bookmarks,
                CanAddBookmarkNow(),
                CanJumpToBookmarks(),
                path != null && !_bookmarks.IsReadOnly,
                notice);
        }

        /// <summary>下拉前 / 换歌 / 增删改后按当前文件重建书签子菜单。</summary>
        internal void RebuildPlaybackBookmarksMenu()
        {
            if (_menuBookmarks == null || _menuAddBookmark == null || _menuManageBookmarks == null ||
                _menuOpenBookmarkLibrary == null)
                return;

            var items = _menuBookmarks.DropDownItems;

            for (var i = items.Count - 1; i >= 4; i--)
            {
                var item = items[i];
                items.RemoveAt(i);
                item.Dispose();
            }

            var path = CurrentLocalBookmarkPath();
            _menuManageBookmarks.Enabled = path != null;
            _menuOpenBookmarkLibrary!.Enabled = true;
            _menuBookmarks.Enabled = true;

            var bookmarks = path == null ? Array.Empty<PlaybackBookmark>() : _bookmarks.List(path);

            if (bookmarks.Count == 0)
            {
                items.Add(new ToolStripMenuItem(
                    _bookmarks.IsReadOnly ? "（书签文件无法安全读取，当前只读）" : "（当前文件还没有书签）")
                {
                    Enabled = false
                });
                return;
            }

            var canJump = CanJumpToBookmarks();

            foreach (var bookmark in bookmarks)
            {
                var target = bookmark;
                var item = new ToolStripMenuItem(BookmarkMenuText(target))
                {
                    Enabled = canJump,
                    ToolTipText = BookmarkTimeText(target.PositionMs)
                                  + (target.Note.Length == 0 ? string.Empty : Environment.NewLine + target.Note)
                };
                item.Click += (s, e) => JumpToBookmarkFromUi(path, target);
                items.Add(item);
            }
        }

        /// <summary>时间统一显示为带小时的 HH:MM:SS；内部仍保存捕获到的毫秒。</summary>
        internal static string BookmarkTimeText(long positionMs) =>
            TimeFormatter.FormatWithHours(TimeSpan.FromMilliseconds(Math.Max(0, positionMs)));

        private static string BookmarkMenuText(PlaybackBookmark bookmark)
        {
            var note = bookmark.Note;

            if (note.Length == 0) return BookmarkTimeText(bookmark.PositionMs);

            const int menuNoteLength = 40;
            if (note.Length > menuNoteLength) note = note[..menuNoteLength] + "…";

            // & 是菜单加速键前缀；备注是用户文字，必须按字面显示。
            return BookmarkTimeText(bookmark.PositionMs) + "  " + note.Replace("&", "&&");
        }

        /// <summary>
        /// 播放位置 / 时长在开播后异步才知道；命令菜单的可用性跟着这次“能加 / 不能加”的
        /// 变化刷一次，不必每个 200 ms 拍都重建菜单和窗口。
        /// </summary>
        private void SyncBookmarkAddAvailabilityFromTimer()
        {
            var canAdd = CanAddBookmarkNow();
            if (_bookmarkAddAvailable.HasValue && _bookmarkAddAvailable.Value == canAdd) return;

            _bookmarkAddAvailable = canAdd;
            RefreshCommandSurfaces();
            RefreshBookmarksUi();
        }
    }
}

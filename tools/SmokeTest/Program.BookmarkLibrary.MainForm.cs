// 检查点 44：跨文件播放书签库在真实主窗体 / libvlc 上的管理、同步与跳转（1.53.0）。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckBookmarkLibraryInMainForm()
        {
            var root = NewBookmarkLibraryTestDirectory("main-form");
            var dirA = Path.Combine(root, "one");
            var dirB = Path.Combine(root, "two");
            Directory.CreateDirectory(dirA);
            Directory.CreateDirectory(dirB);
            var wavA = Path.Combine(dirA, "one.wav");
            var wavB = Path.Combine(dirB, "two.wav");
            var missing = Path.Combine(root, "gone", "missing.wav");
            WriteWav(wavA, seconds: 30, frequency: 440);
            WriteWav(wavB, seconds: 30, frequency: 570);
            TryDelete(PlaybackBookmarks.DefaultFilePath);
            TryDelete(PlaybackBookmarks.DefaultFilePath + ".corrupt");

            using var form = new 播放器.MainForm(Array.Empty<string>());
            form.Show();
            PumpMessages(220);

            try
            {
                // 先放三条旧书签：其中一条的媒体根本不存在。书签库不能查存在性，
                // 也不要求有当前播放文件就能打开和编辑。
                var a1 = form.Bookmarks.Add(wavA, 12000, "A 原文").Bookmark!;
                var a2 = form.Bookmarks.Add(wavA, 3000, "A 早先").Bookmark!;
                var b1 = form.Bookmarks.Add(wavB, 7000, "B 原文").Bookmark!;
                var ghost = form.Bookmarks.Add(missing, 9000, "旧文件").Bookmark!;
                var playlistBefore = form.Playlist.Count;
                form.RefreshBookmarksUi();

                if (!BookmarkLibraryCheck(!form.Engine.HasMedia &&
                                           form.MenuOpenBookmarkLibrary != null &&
                                           form.MenuOpenBookmarkLibrary.Enabled &&
                                           form.MenuBookmarks != null &&
                                           form.MenuBookmarks.DropDownItems.Contains(form.MenuOpenBookmarkLibrary),
                        "书签库主窗体：无媒体时书签库菜单不可用，或新入口没有挂在「播放书签」父菜单下"))
                    return false;

                var library = form.OpenBookmarkLibraryDialogForTest();
                PumpMessages(120);

                if (!BookmarkLibraryCheck(library != null && library.Visible &&
                                           library.AllRowsForTest.Count == 4 &&
                                           library.RowsForTest.Any(row => row.FilePath == missing &&
                                                                          row.Bookmark.Note == "旧文件") &&
                                           library.SummaryForTest == "共 4 条书签 / 3 个文件；当前显示 4 条" &&
                                           library.JumpButtonForTest.Enabled &&
                                           form.BookmarkLibraryDialogForTest == library,
                        "书签库主窗体：无播放时打不开、没列离线旧文件，或选中单条时打开并定位没有启用"))
                    return false;

                int IndexOf(PlaybackBookmarkKey key) =>
                    library!.RowsForTest.ToList().FindIndex(row => row.Key == key);

                // 改一个未加载且在磁盘上不存在的文件的书签：走新的库入口，不能被
                // 单文件窗口的"必须是当前文件"守卫挡住，也不能查文件是否存在。
                var ghostKey = library!.AllRowsForTest
                    .Single(row => row.FilePath == missing && row.Bookmark.Id == ghost.Id).Key;
                library!.SelectRowsForTest(IndexOf(ghostKey));
                string? editTitle = null;
                string? editHint = null;
                string? editInitial = null;
                form.BookmarkNotePromptForTest = (title, hint, initial, commit) =>
                {
                    editTitle = title;
                    editHint = hint;
                    editInitial = initial;
                    var error = commit("离线旧文件也可改");
                    return error == null ? "离线旧文件也可改" : null;
                };
                library.RenameButtonForTest.PerformClick();
                form.BookmarkNotePromptForTest = null;
                PumpMessages(80);

                var editedGhost = form.Bookmarks.List(missing).Single(row => row.Id == ghost.Id);
                var reloadedGhost = new PlaybackBookmarks(form.Bookmarks.FilePath)
                    .List(missing).Single(row => row.Id == ghost.Id);

                if (!BookmarkLibraryCheck(editTitle == "修改书签备注" && editInitial == "旧文件" &&
                                           editHint != null &&
                                           editHint.Contains("不必正在播放", StringComparison.Ordinal) &&
                                           editedGhost.PositionMs == 9000 &&
                                           editedGhost.Note == "离线旧文件也可改" &&
                                           reloadedGhost.PositionMs == 9000 &&
                                           reloadedGhost.Note == "离线旧文件也可改" &&
                                           library.SelectedKeysForTest.Count == 1 &&
                                           library.SelectedKeysForTest[0] == ghostKey &&
                                           library.RowsForTest.Single(row => row.Key == ghostKey)
                                               .Bookmark.Note == "离线旧文件也可改" &&
                                           !form.Engine.HasMedia && form.Playlist.Count == playlistBefore,
                        "书签库主窗体：旧文件 / 离线文件改备注被当前文件守卫挡住、没落盘，或悄悄换了播放 / 列表"))
                    return false;

                // 批量删除：取消时保持原样；确认框写清条数和文件数，确认后一次删光两条。
                var b1Key = new PlaybackBookmarkKey(wavB, b1.Id);
                library.SelectRowsForTest(IndexOf(ghostKey), IndexOf(b1Key));
                string? cancelText = null;
                form.ConfirmBookmarkDeleteForTest = text =>
                {
                    cancelText = text;
                    return false;
                };
                library.DeleteButtonForTest.PerformClick();
                form.ConfirmBookmarkDeleteForTest = null;

                if (!BookmarkLibraryCheck(form.Bookmarks.ListAll().Count == 4 &&
                                           library.RowsForTest.Count == 4 &&
                                           library.SelectedKeysForTest.Count == 2 &&
                                           cancelText != null &&
                                           cancelText.Contains("2 条书签", StringComparison.Ordinal) &&
                                           cancelText.Contains("2 个文件", StringComparison.Ordinal),
                        "书签库主窗体：删除确认取消后仍删了，或确认框没写清选中条数 / 文件数"))
                    return false;

                string? batchText = null;
                form.ConfirmBookmarkDeleteForTest = text =>
                {
                    batchText = text;
                    return true;
                };
                library.DeleteButtonForTest.PerformClick();
                form.ConfirmBookmarkDeleteForTest = null;
                PumpMessages(100);

                var afterBatch = form.Bookmarks.ListAll();

                if (!BookmarkLibraryCheck(batchText != null &&
                                           batchText.Contains("2 条书签", StringComparison.Ordinal) &&
                                           batchText.Contains("2 个文件", StringComparison.Ordinal) &&
                                           afterBatch.Count == 2 &&
                                           afterBatch.All(row => row.FilePath == wavA) &&
                                           form.Bookmarks.List(missing).Count == 0 &&
                                           form.Bookmarks.List(wavB).Count == 0 &&
                                           library.RowsForTest.Count == 2 &&
                                           library.SelectedKeysForTest.Count == 1 &&
                                           library.SelectedKeysForTest[0].Id == a2.Id &&
                                           new PlaybackBookmarks(form.Bookmarks.FilePath).ListAll().Count == 2,
                        "书签库主窗体：批量删除没有一次删走跨文件两条、清掉空的旧文件组，或删除后选择 / 磁盘不对"))
                    return false;

                // 真实播放第一个文件，打开原单文件窗口，验证两边同时开着时编辑双向刷新。
                form.AddPathsForTest(new[] { wavA, wavB });
                PumpMessages(150);
                var playlistIndexA = form.Playlist.Items.ToList()
                    .FindIndex(item => string.Equals(item.FilePath, wavA, StringComparison.OrdinalIgnoreCase));
                if (playlistIndexA < 0)
                {
                    Log(44, "书签库主窗体：准备真实播放时测试音频没有进列表");
                    return false;
                }

                form.Playback.PlayIndex(playlistIndexA);

                if (!PumpUntil(() => form.Engine.HasMedia && form.Engine.State == PlayerState.Playing &&
                                     form.Engine.Length > 0 &&
                                     string.Equals(form.Engine.CurrentPath, wavA, StringComparison.OrdinalIgnoreCase),
                        15000))
                {
                    Log(44, "书签库主窗体：第一条测试音频没有真正播起来");
                    return false;
                }

                if (!PumpUntil(() => library.JumpButtonForTest.Enabled, 10000))
                {
                    Log(44, "书签库主窗体：当前文件播起来后，原本选中的当前文件书签没有启用跳转");
                    return false;
                }

                var single = form.OpenPlaybackBookmarksDialogForTest();
                PumpMessages(100);

                if (!BookmarkLibraryCheck(single != null && single.Visible &&
                                           single.RowsForTest.Count == 2 &&
                                           single.JumpButtonForTest.Enabled &&
                                           library.RowsForTest.Count == 2,
                        "书签库主窗体：打开原单文件窗口后两边不同时显示当前文件的清单，或原窗口跳转不可用"))
                    return false;

                var a2Key = new PlaybackBookmarkKey(wavA, a2.Id);
                library.SelectRowsForTest(IndexOf(a2Key));
                form.BookmarkNotePromptForTest = (title, hint, initial, commit) =>
                {
                    var error = commit("A 经书签库改");
                    return error == null ? "A 经书签库改" : null;
                };
                library.RenameButtonForTest.PerformClick();
                form.BookmarkNotePromptForTest = null;
                PumpMessages(70);

                if (!BookmarkLibraryCheck(library.RowsForTest.Single(row => row.Key == a2Key).Bookmark.Note ==
                                          "A 经书签库改" &&
                                          single.RowsForTest.Single(row => row.Id == a2.Id).Note ==
                                          "A 经书签库改" &&
                                          form.Bookmarks.List(wavA).Single(row => row.Id == a2.Id).Note ==
                                          "A 经书签库改",
                        "书签库主窗体：书签库改当前文件备注后，原单文件窗口没有同步刷新"))
                    return false;

                single.SelectRowForTest(single.RowsForTest.ToList().FindIndex(row => row.Id == a1.Id));
                form.BookmarkNotePromptForTest = (title, hint, initial, commit) =>
                {
                    var error = commit("A 经单文件窗口改");
                    return error == null ? "A 经单文件窗口改" : null;
                };
                single.RenameButtonForTest.PerformClick();
                form.BookmarkNotePromptForTest = null;
                PumpMessages(70);

                var a1Key = new PlaybackBookmarkKey(wavA, a1.Id);

                if (!BookmarkLibraryCheck(library.RowsForTest.Single(row => row.Key == a1Key).Bookmark.Note ==
                                          "A 经单文件窗口改" &&
                                          single.RowsForTest.Single(row => row.Id == a1.Id).Note ==
                                          "A 经单文件窗口改",
                        "书签库主窗体：原单文件窗口改备注后，书签库没有同步刷新"))
                    return false;

                // 反向删除：从原单文件窗口删一条新增，书签库那个文件的清单立即少一条。
                var undoBeforeSingleDelete = form.BookmarkLibraryUndoCountForTest;
                var extra = form.Bookmarks.Add(wavA, 15000, "只为反向删除").Bookmark!;
                form.RefreshBookmarksUi();
                PumpMessages(50);
                single.SelectRowForTest(single.RowsForTest.ToList().FindIndex(row => row.Id == extra.Id));
                form.ConfirmBookmarkDeleteForTest = _ => true;
                single.DeleteButtonForTest.PerformClick();
                form.ConfirmBookmarkDeleteForTest = null;
                PumpMessages(70);

                if (!BookmarkLibraryCheck(library.RowsForTest.Count == 2 &&
                                           library.RowsForTest.All(row => row.Bookmark.Id != extra.Id) &&
                                           single.RowsForTest.Count == 2 &&
                                           form.Bookmarks.List(wavA).Count == 2,
                        "书签库主窗体：原单文件窗口删除后，书签库没有同步移除，或列表数量不一致"))
                    return false;

                if (!BookmarkLibraryCheck(undoBeforeSingleDelete == 2 &&
                                           form.BookmarkLibraryUndoCountForTest == undoBeforeSingleDelete,
                        "书签库主窗体：单文件窗口里的删除被记成书签库可撤销删除，或改掉了原来的撤销批"))
                    return false;

                // 书签库不再要求书签属于当前文件：单条选中就可打开并定位。
                var b2 = form.Bookmarks.Add(wavB, 8000, "B 当前之外").Bookmark!;
                var missing2 = Path.Combine(root, "gone", "missing2.wav");
                var ghost2 = form.Bookmarks.Add(missing2, 9000, "旧文件二").Bookmark!;
                form.RefreshBookmarksUi();
                PumpMessages(50);
                var b2Key = new PlaybackBookmarkKey(wavB, b2.Id);
                var ghost2Key = new PlaybackBookmarkKey(missing2, ghost2.Id);
                library.SelectRowsForTest(IndexOf(b2Key));

                if (!BookmarkLibraryCheck(library.JumpButtonForTest.Enabled &&
                                           library.RowsForTest.Count == 4,
                        "书签库主窗体：非当前文件的书签没有启用打开并定位，或新增的其他文件行不见"))
                    return false;

                var listCountBefore = form.Playlist.Count;
                var missingOpen = form.OpenLibraryBookmark(ghost2Key);

                if (!BookmarkLibraryCheck(!missingOpen &&
                                           form.StatusText.Contains("不在了或无法访问", StringComparison.Ordinal) &&
                                           string.Equals(form.Engine.CurrentPath, wavA, StringComparison.OrdinalIgnoreCase) &&
                                           form.Playlist.Count == listCountBefore &&
                                           form.Bookmarks.List(missing2).Count == 1,
                        "书签库主窗体：缺失文件的书签仍打开 / 改列表 / 换歌，或把书签吞掉了"))
                    return false;

                // 给 wavB 记一个更早的续播位置：书签位置 8 秒必须压过它，不能恢复到 20 秒。
                form.History.Record(wavB, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(30));
                var oldResume = form.Settings.ResumePlayback;
                form.Settings.ResumePlayback = true;
                var depthBeforeOpen = form.PlaylistUndoDepthForTest;
                var switched = form.OpenLibraryBookmark(b2Key);

                if (!PumpUntil(() => form.Engine.HasMedia && form.Engine.State == PlayerState.Playing &&
                                     form.Engine.Length > 0 &&
                                     string.Equals(form.Engine.CurrentPath, wavB, StringComparison.OrdinalIgnoreCase) &&
                                     Math.Abs(form.Engine.Time - 8000) <= 1500, 5000))
                {
                    Log(44, "书签库主窗体：从书签打开列表内的文件没有切歌并定位（"
                            + $"位置 {form.Engine.Time}，状态 {form.Engine.State}，文件 {form.Engine.CurrentPath}）");
                    return false;
                }

                form.Settings.ResumePlayback = oldResume;

                if (!BookmarkLibraryCheck(switched && form.Playlist.Count == listCountBefore &&
                                           form.PlaylistUndoDepthForTest == depthBeforeOpen,
                        "书签库主窗体：打开已在列表里的文件多加了列表项 / 撤销步骤"))
                    return false;

                // 暂停时从书签库跳到当前文件的保存毫秒值：保持暂停，不切列表项。
                form.Engine.Pause();

                if (!PumpUntil(() => form.Engine.State == PlayerState.Paused, 8000))
                {
                    Log(44, "书签库主窗体：准备测试暂停跳转时没能暂停");
                    return false;
                }

                form.Engine.SeekTo(1000);
                PumpUntil(() => Math.Abs(form.Engine.Time - 1000) <= 1800, 8000);
                PumpMessages(50);
                library.SelectRowsForTest(IndexOf(b2Key));

                if (!PumpUntil(() => library.JumpButtonForTest.Enabled, 5000))
                {
                    Log(44, "书签库主窗体：暂停后选中当前文件的书签，跳转按钮没有启用");
                    return false;
                }

                library.JumpButtonForTest.PerformClick();

                if (!PumpUntil(() => Math.Abs(form.Engine.Time - 8000) <= 1800, 10000) ||
                    form.Engine.State != PlayerState.Paused ||
                    !string.Equals(form.Engine.CurrentPath, wavB, StringComparison.OrdinalIgnoreCase))
                {
                    Log(44, "书签库主窗体：暂停时从书签库跳转没有到保存位置，或把暂停变成播放 / 换了文件"
                            + $"（位置 {form.Engine.Time}，状态 {form.Engine.State}，文件 {form.Engine.CurrentPath}）");
                    return false;
                }

                // 停止后书签库保留旧文件行和选择，打开并定位对选中的那一条仍然可用。
                form.Playback.Stop();
                PumpMessages(120);

                if (!BookmarkLibraryCheck(form.Engine.State == PlayerState.Stopped &&
                                           !form.Engine.HasMedia &&
                                           library.RowsForTest.Count == 4 &&
                                           library.SelectedKeysForTest.Count == 1 &&
                                           library.SelectedKeysForTest[0] == b2Key &&
                                           library.JumpButtonForTest.Enabled &&
                                           form.MenuOpenBookmarkLibrary != null &&
                                           form.MenuOpenBookmarkLibrary.Enabled,
                        "书签库主窗体：停止后清掉了书签库的旧文件行 / 选择，或没有保留打开并定位，或菜单也失效"))
                    return false;

                // 不在当前列表的文件：追加到模型末尾再播放并定位，只多一个播放列表撤销步骤。
                var wavC = Path.Combine(root, "three.wav");
                WriteWav(wavC, seconds: 30, frequency: 660);
                var c1 = form.Bookmarks.Add(wavC, 5000, "C 不在列表").Bookmark!;
                form.RefreshBookmarksUi();
                PumpMessages(50);
                var c1Key = new PlaybackBookmarkKey(wavC, c1.Id);
                library.SelectRowsForTest(IndexOf(c1Key));
                var countBeforeAppend = form.Playlist.Count;
                var depthBeforeAppend = form.PlaylistUndoDepthForTest;
                var appended = form.OpenLibraryBookmark(c1Key);

                if (!PumpUntil(() => form.Engine.HasMedia && form.Engine.State == PlayerState.Playing &&
                                     form.Engine.Length > 0 &&
                                     string.Equals(form.Engine.CurrentPath, wavC, StringComparison.OrdinalIgnoreCase) &&
                                     Math.Abs(form.Engine.Time - 5000) <= 1500, 4000))
                {
                    Log(44, "书签库主窗体：不在列表里的书签没有追加并播放定位（"
                            + $"位置 {form.Engine.Time}，状态 {form.Engine.State}，文件 {form.Engine.CurrentPath}）");
                    return false;
                }

                if (!BookmarkLibraryCheck(appended &&
                                           form.Playlist.Count == countBeforeAppend + 1 &&
                                           string.Equals(
                                               form.Playlist.Items[form.Playlist.Items.Count - 1].FilePath,
                                               wavC, StringComparison.OrdinalIgnoreCase) &&
                                           form.PlaylistUndoDepthForTest == depthBeforeAppend + 1,
                        "书签库主窗体：不在列表的书签没有追加到模型末尾，或没有只记一步播放列表撤销"))
                    return false;

                // 越界书签从另一首文件打开：不执行越界 seek，从头播放，书签仍保留。
                var aOut = form.Bookmarks.Add(wavA, 45000, "A 越界").Bookmark!;
                form.RefreshBookmarksUi();
                PumpMessages(50);
                var aOutKey = new PlaybackBookmarkKey(wavA, aOut.Id);
                library.SelectRowsForTest(IndexOf(aOutKey));
                var openedOutOfRange = form.OpenLibraryBookmark(aOutKey);

                if (!PumpUntil(() => form.Engine.HasMedia && form.Engine.State == PlayerState.Playing &&
                                     form.Engine.Length > 0 &&
                                     string.Equals(form.Engine.CurrentPath, wavA, StringComparison.OrdinalIgnoreCase),
                             15000))
                {
                    Log(44, "书签库主窗体：打开越界书签的文件失败，或没有开始播放");
                    return false;
                }

                PumpUntil(() => form.StatusText.Contains("已从头播放", StringComparison.Ordinal), 5000);

                if (!BookmarkLibraryCheck(openedOutOfRange &&
                                           form.StatusText.Contains("超过当前文件时长", StringComparison.Ordinal) &&
                                           form.StatusText.Contains("已从头播放", StringComparison.Ordinal) &&
                                           form.Engine.Time < 5000 &&
                                           form.Bookmarks.List(wavA).Any(row => row.Id == aOut.Id),
                        "书签库主窗体：越界书签仍执行跳转 / 没说明 / 没从头播放 / 丢书签（"
                        + form.StatusText + "）"))
                    return false;

                Log(44, "书签库主窗体正常：无播放可管理全部旧文件；离线文件可改；批量删除 / 撤销与单文件窗口同步；任意单条书签可打开并定位；列表内切歌、书签位置压过续播记忆；不在列表追加末尾且只记一步撤销；缺失文件不改状态；暂停跳当前文件保持暂停；越界从头播放并保留书签；停止不清全库");
                return true;
            }
            finally
            {
                form.BookmarkNotePromptForTest = null;
                form.ConfirmBookmarkDeleteForTest = null;
                form.BookmarksDialogForTest?.Close();
                form.BookmarkLibraryDialogForTest?.Close();
                TryDelete(PlaybackBookmarks.DefaultFilePath);
                TryDelete(PlaybackBookmarks.DefaultFilePath + ".corrupt");
            }
        }

    }
}

using System.Text.Json;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>1.56.0：真实书签库窗口上的改时间、撤销删除、导入 / 导出与主窗体接线。</summary>
        private static bool CheckBookmarkLibraryPhase2InMainForm()
        {
            var root = NewBookmarkLibraryTestDirectory("phase2-main");
            var offline = Path.Combine(root, "offline", "missing.wav");
            var b = Path.Combine(root, "b.wav");
            var live = PlaybackBookmarks.DefaultFilePath;
            TryDelete(live);
            TryDelete(live + ".corrupt");

            using var form = new 播放器.MainForm(Array.Empty<string>());
            form.Show();
            PumpMessages(220);

            try
            {
                var a1 = form.Bookmarks.Add(offline, 1000, "one").Bookmark!;
                var a2 = form.Bookmarks.Add(offline, 2000, "two").Bookmark!;
                var b1 = form.Bookmarks.Add(b, 3000, "bee").Bookmark!;
                form.RefreshBookmarksUi();

                var library = form.OpenBookmarkLibraryDialogForTest();
                if (library == null)
                {
                    Log(44, "书签库二期主窗体：打不开书签库窗口");
                    return false;
                }

                PumpMessages(100);

                int IndexOf(PlaybackBookmarkKey key) =>
                    library.RowsForTest.ToList().FindIndex(row => row.Key == key);

                var a1Key = new PlaybackBookmarkKey(offline, a1.Id);
                var a2Key = new PlaybackBookmarkKey(offline, a2.Id);

                // 改时间：不要求文件存在 / 正在播放；保留 ID / 备注并真实落盘。
                library.SelectRowsForTest(IndexOf(a1Key));
                string? timeTitle = null;
                string? timeHint = null;
                string? timeInitial = null;
                form.BookmarkNotePromptForTest = (title, hint, initial, commit) =>
                {
                    timeTitle = title;
                    timeHint = hint;
                    timeInitial = initial;
                    var error = commit("00:00:12.345");
                    return error == null ? "ok" : null;
                };
                library.EditTimeButtonForTest.PerformClick();
                form.BookmarkNotePromptForTest = null;
                PumpMessages(70);

                var a1After = form.Bookmarks.List(offline).Single(row => row.Id == a1.Id);
                var a1Reload = new PlaybackBookmarks(live).List(offline).Single(row => row.Id == a1.Id);

                if (!BookmarkLibraryCheck(timeTitle == "修改书签时间" &&
                                           timeInitial == "00:00:01" &&
                                           timeHint != null &&
                                           timeHint.Contains("不改备注", StringComparison.Ordinal) &&
                                           a1After.PositionMs == 12345 &&
                                           a1After.Note == "one" &&
                                           a1Reload.PositionMs == 12345 &&
                                           a1Reload.Note == "one" &&
                                           library.RowsForTest.Single(row => row.Key == a1Key)
                                               .Bookmark.PositionMs == 12345 &&
                                           library.SelectedKeysForTest.Count == 1 &&
                                           library.SelectedKeysForTest[0] == a1Key,
                        "书签库二期主窗体：改时间被当前文件 / 存在性挡住、改了备注、没落盘，或刷新后行 / 选择不对"))
                    return false;

                // 非法时间：返回错误，不写盘。
                var bytesAt12345 = File.ReadAllBytes(live);
                string? badTimeError = null;
                form.BookmarkNotePromptForTest = (title, hint, initial, commit) =>
                {
                    badTimeError = commit("不是时间");
                    return badTimeError == null ? "bad" : null;
                };
                library.EditTimeButtonForTest.PerformClick();
                form.BookmarkNotePromptForTest = null;
                PumpMessages(40);

                if (!BookmarkLibraryCheck(!string.IsNullOrWhiteSpace(badTimeError) &&
                                           form.Bookmarks.List(offline).Single(row => row.Id == a1.Id).PositionMs == 12345 &&
                                           bytesAt12345.SequenceEqual(File.ReadAllBytes(live)),
                    "书签库二期主窗体：非法时间被接受，或失败时写了盘"))
                    return false;

                // 时间没有变化：告知且不写盘。
                form.BookmarkNotePromptForTest = (title, hint, initial, commit) =>
                {
                    var error = commit(initial);
                    return error == null ? "same" : null;
                };
                library.EditTimeButtonForTest.PerformClick();
                form.BookmarkNotePromptForTest = null;
                PumpMessages(40);

                if (!BookmarkLibraryCheck(form.StatusText.Contains("书签时间没有变化", StringComparison.Ordinal) &&
                                           bytesAt12345.SequenceEqual(File.ReadAllBytes(live)),
                    "书签库二期主窗体：时间没有变化时没有说明，或仍然写了盘"))
                    return false;

                // 删除 → 撤销：按钮条数、确认文案、关掉重开仍保留撤销位，恢复原 ID / 时间 / 备注。
                library.SelectRowsForTest(IndexOf(a2Key));
                string? deletePrompt = null;
                form.ConfirmBookmarkDeleteForTest = text =>
                {
                    deletePrompt = text;
                    return true;
                };
                library.DeleteButtonForTest.PerformClick();
                form.ConfirmBookmarkDeleteForTest = null;
                PumpMessages(70);

                if (!BookmarkLibraryCheck(deletePrompt != null &&
                                           deletePrompt.Contains("撤销删除", StringComparison.Ordinal) &&
                                           form.Bookmarks.List(offline).All(row => row.Id != a2.Id) &&
                                           form.BookmarkLibraryUndoCountForTest == 1 &&
                                           library.UndoButtonForTest.Enabled &&
                                           library.UndoButtonForTest.Text.Contains("1", StringComparison.Ordinal),
                        "书签库二期主窗体：删除确认没提可撤销，或删除后没有记下一条可撤销记录 / 启用按钮"))
                    return false;

                library.Close();
                PumpMessages(80);
                library = form.OpenBookmarkLibraryDialogForTest();
                if (library == null)
                {
                    Log(44, "书签库二期主窗体：关闭后重开书签库窗口失败");
                    return false;
                }
                PumpMessages(100);

                if (!BookmarkLibraryCheck(form.BookmarkLibraryUndoCountForTest == 1 &&
                                           library.UndoButtonForTest.Enabled &&
                                           library.RowsForTest.All(row => row.Bookmark.Id != a2.Id),
                        "书签库二期主窗体：关闭重开窗口后撤销位丢了，或已删的书签又出现了"))
                    return false;

                library.UndoButtonForTest.PerformClick();
                PumpMessages(70);
                var restoredA2 = form.Bookmarks.List(offline).SingleOrDefault(row => row.Id == a2.Id);
                var reloadedA2 = new PlaybackBookmarks(live).List(offline).SingleOrDefault(row => row.Id == a2.Id);

                if (!BookmarkLibraryCheck(restoredA2 != null && restoredA2.PositionMs == 2000 &&
                                           restoredA2.Note == "two" &&
                                           reloadedA2 != null && reloadedA2.PositionMs == 2000 &&
                                           reloadedA2.Note == "two" &&
                                           form.BookmarkLibraryUndoCountForTest == 0 &&
                                           !library.UndoButtonForTest.Enabled &&
                                           library.RowsForTest.Any(row => row.Key == a2Key),
                        "书签库二期主窗体：撤销没有恢复原 ID / 时间 / 备注、没有清掉撤销位，或窗口行没回来"))
                    return false;

                // 导出 / 导入：导出全部；再导入幂等；冲突 key 使撤销整批拒绝。
                var backup = Path.Combine(root, "backup.json");
                var exported = form.ExportLibraryBookmarksTo(backup);
                var parsedExport = File.Exists(backup)
                    ? PlaybackBookmarks.ParseBackup(File.ReadAllText(backup))
                    : null;

                if (!BookmarkLibraryCheck(exported && parsedExport != null && parsedExport.Ok &&
                                           parsedExport.Entries.Count == 3 &&
                                           parsedExport.Entries.Any(entry =>
                                               entry.FilePath == offline &&
                                               entry.Bookmark.Id == a1.Id &&
                                               entry.Bookmark.PositionMs == 12345),
                        "书签库二期主窗体：导出失败，或备份没有包含改过时间的离线书签 / 全部三条"))
                    return false;

                // 再导出到正在使用的 bookmarks.json 必须被拒，且原文件不变。
                var liveBytes = File.ReadAllBytes(live);
                var refusedLive = form.ExportLibraryBookmarksTo(live);

                if (!BookmarkLibraryCheck(!refusedLive &&
                                           form.StatusText.Contains("正在使用", StringComparison.Ordinal) &&
                                           liveBytes.SequenceEqual(File.ReadAllBytes(live)),
                        "书签库二期主窗体：允许导出到正在使用的 bookmarks.json，或拒绝了却改了原文件"))
                    return false;

                // 再次导入同一份备份：全部按重复跳过、不写盘。
                var beforeSecondImport = File.ReadAllBytes(live);
                var secondImported = form.ImportLibraryBookmarksFrom(backup);

                if (!BookmarkLibraryCheck(secondImported &&
                                           form.StatusText.Contains("已导入 0 条书签", StringComparison.Ordinal) &&
                                           form.StatusText.Contains("跳过重复 3 条", StringComparison.Ordinal) &&
                                           beforeSecondImport.SequenceEqual(File.ReadAllBytes(live)),
                        "书签库二期主窗体：同一份备份二次导入没有全部算重复 / 写了盘，或状态没报数"))
                    return false;

                // 删除 a1 后，导入刚才的备份会把它按同一 ID 加回来；随后撤销会撞上已存在的 key，整批拒绝并保留撤销位。
                library.SelectRowsForTest(IndexOf(a1Key));
                form.ConfirmBookmarkDeleteForTest = _ => true;
                library.DeleteButtonForTest.PerformClick();
                form.ConfirmBookmarkDeleteForTest = null;
                PumpMessages(60);

                var afterDeleteA1 = form.Bookmarks.List(offline);
                var reimported = form.ImportLibraryBookmarksFrom(backup);
                var afterReimport = form.Bookmarks.List(offline);
                var undoBlocked = form.UndoLibraryBookmarkDelete();
                PumpMessages(40);
                var afterBlockedUndo = form.Bookmarks.List(offline);

                if (!BookmarkLibraryCheck(afterDeleteA1.All(row => row.Id != a1.Id) &&
                                           reimported &&
                                           form.StatusText.Length > 0 &&
                                           afterReimport.Count(row => row.Id == a1.Id) == 1 &&
                                           afterReimport.Single(row => row.Id == a1.Id).PositionMs == 12345 &&
                                           !undoBlocked &&
                                           form.StatusText.Contains("撤销书签删除失败", StringComparison.Ordinal) &&
                                           form.BookmarkLibraryUndoCountForTest == 1 &&
                                           afterBlockedUndo.Count(row => row.Id == a1.Id) == 1 &&
                                           afterBlockedUndo.Count == 2,
                        "书签库二期主窗体：删除后导入没有按原 ID 加回；或撤销遇到已存在 key 时覆盖 / 重复 / 丢掉撤销位"))
                    return false;

                // 再来一次新的删除：撤销位只保留「最近一次」，旧的那次不再能被撤销。
                var b1Key = new PlaybackBookmarkKey(b, b1.Id);
                library.SelectRowsForTest(IndexOf(b1Key));
                form.ConfirmBookmarkDeleteForTest = _ => true;
                library.DeleteButtonForTest.PerformClick();
                form.ConfirmBookmarkDeleteForTest = null;
                PumpMessages(60);

                if (!BookmarkLibraryCheck(form.Bookmarks.List(b).All(row => row.Id != b1.Id) &&
                                           form.BookmarkLibraryUndoCountForTest == 1,
                        "书签库二期主窗体：第二次删除没有把撤销位替换成最近这一批"))
                    return false;

                library.UndoButtonForTest.PerformClick();
                PumpMessages(60);

                if (!BookmarkLibraryCheck(form.Bookmarks.List(b).Any(row => row.Id == b1.Id) &&
                                           form.Bookmarks.List(offline).Any(row => row.Id == a1.Id) &&
                                           form.BookmarkLibraryUndoCountForTest == 0,
                        "书签库二期主窗体：新删除的撤销把更早那次也带回来，或没有恢复新删除的 b1"))
                    return false;

                // 坏记录跳过、整份坏备份拒绝。
                var okPath = Path.Combine(root, "import-ok.wav");
                var badBackup = Path.Combine(root, "bad-record.json");
                File.WriteAllText(badBackup, JsonSerializer.Serialize(new
                {
                    v = 1,
                    files = new object[]
                    {
                        new { path = "relative.wav", bookmarks = new[] { new { id = "x", ms = 1, note = "n" } } },
                        new
                        {
                            path = okPath,
                            bookmarks = new object[]
                            {
                                new { id = "good", ms = 5000, note = "ok" },
                                new { id = "bad", ms = -1, note = "no" }
                            }
                        }
                    }
                }));
                var badImport = form.ImportLibraryBookmarksFrom(badBackup);
                var afterBadImport = form.Bookmarks.List(okPath);

                if (!BookmarkLibraryCheck(badImport &&
                                           afterBadImport.Count == 1 &&
                                           afterBadImport[0].Id == "good" &&
                                           form.StatusText.Contains("忽略无效记录", StringComparison.Ordinal),
                        "书签库二期主窗体：带坏记录的备份没有跳过坏记录并导入好的，或状态没说跳过"))
                    return false;

                var corrupt = Path.Combine(root, "corrupt.json");
                File.WriteAllText(corrupt, "{不是 JSON");
                var corruptBefore = File.ReadAllBytes(live);
                var corruptImport = form.ImportLibraryBookmarksFrom(corrupt);

                if (!BookmarkLibraryCheck(!corruptImport &&
                                           form.StatusText.Contains("导入播放书签失败", StringComparison.Ordinal) &&
                                           corruptBefore.SequenceEqual(File.ReadAllBytes(live)),
                        "书签库二期主窗体：坏备份被接受，或失败时改写了现有书签"))
                    return false;

                Log(44, "书签库二期主窗体正常：离线改时间保留 ID / 备注并落盘、非法 / 无变化不写；删除确认提到撤销、窗口重开仍可撤销且原样恢复；导出全部、拒绝导出到正在使用的文件；导入幂等、撞 key 的撤销整批拒绝并保留撤销位、坏记录跳过、坏备份拒绝");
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

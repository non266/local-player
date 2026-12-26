// 检查点 43：播放书签在真实主窗体 / libvlc 上的添加、菜单、窗口、跳转与换文件（1.52.0）。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckBookmarksInMainForm()
        {
            var root = NewBookmarkTestDirectory("main-form");
            var dirA = Path.Combine(root, "one");
            var dirB = Path.Combine(root, "two");
            Directory.CreateDirectory(dirA);
            Directory.CreateDirectory(dirB);

            // 同名不同目录：路径是唯一身份，不能按文件名串书签。
            var wavA = Path.Combine(dirA, "same.wav");
            var wavB = Path.Combine(dirB, "same.wav");
            WriteWav(wavA, seconds: 30, frequency: 440);
            WriteWav(wavB, seconds: 30, frequency: 570);

            TryDelete(PlaybackBookmarks.DefaultFilePath);
            TryDelete(PlaybackBookmarks.DefaultFilePath + ".corrupt");

            using var form = new 播放器.MainForm(Array.Empty<string>());
            form.Show();
            PumpMessages(250);

            try
            {
                if (!BookmarkCheck(form.MenuBookmarks != null && form.MenuAddBookmark != null &&
                                   form.MenuManageBookmarks != null &&
                                   form.MenuAddBookmark.ShortcutKeyDisplayString == "Ctrl+B" &&
                                   form.BuildShortcutsText().Contains("添加书签", StringComparison.Ordinal) &&
                                   form.BuildShortcutsText().Contains("Ctrl+B", StringComparison.Ordinal),
                        "书签主窗体：菜单 / Ctrl+B 提示 / F1 没有同一份命令来源"))
                    return false;

                if (!BookmarkCheck(!form.CanExecuteCommand(PlayerCommandId.BookmarkAdd) &&
                                   !form.MenuAddBookmark.Enabled &&
                                   form.CommandExecutionCount(PlayerCommandId.BookmarkAdd) == 0,
                        "书签主窗体：没有媒体时命令或菜单仍可用"))
                    return false;

                form.ProcessShortcut(Keys.Control | Keys.B);

                if (!BookmarkCheck(form.CommandExecutionCount(PlayerCommandId.BookmarkAdd) == 0 &&
                                   form.StatusText.Contains("先播放", StringComparison.Ordinal),
                        "书签主窗体：无媒体按 Ctrl+B 没有说明原因，或仍执行了命令"))
                    return false;

                form.AddPathsForTest(new[] { wavA, wavB });
                PumpMessages(150);

                if (!BookmarkCheck(form.Playlist.Count == 2, "书签主窗体：两条测试音频没有加入列表"))
                    return false;

                form.Playback.PlayIndex(0);

                if (!PumpUntil(() => form.Engine.HasMedia && form.Engine.State == PlayerState.Playing &&
                                     form.Engine.Length > 0 &&
                                     string.Equals(form.Engine.CurrentPath, wavA, StringComparison.OrdinalIgnoreCase),
                        15000))
                {
                    Log(43, "书签主窗体：第一条测试音频没有真正播起来");
                    return false;
                }

                form.Playback.ClearPendingResume();
                form.Engine.SeekTo(12000);

                if (!PumpUntil(() => Math.Abs(form.Engine.Time - 12000) <= 1800, 10000))
                {
                    Log(43, "书签主窗体：定位到准备添加书签的位置失败");
                    return false;
                }

                if (!PumpUntil(() => form.CanExecuteCommand(PlayerCommandId.BookmarkAdd) &&
                                     form.MenuAddBookmark.Enabled, 10000))
                {
                    Log(43, "书签主窗体：本地音频播起来后添加书签仍不可用");
                    return false;
                }

                var before = form.Engine.Time;
                long promptTime = 0;
                long lateInPrompt = 0;
                string? promptTitle = null;
                string? promptHint = null;
                string? promptInitial = null;
                string? promptError = null;

                form.BookmarkNotePromptForTest = (title, hint, initial, commit) =>
                {
                    promptTitle = title;
                    promptHint = hint;
                    promptInitial = initial;
                    promptTime = form.Engine.Time;

                    // 备注窗口打开期间播放继续走；确认时不能重新取“现在”。
                    PumpMessages(700);
                    lateInPrompt = form.Engine.Time;
                    promptError = commit("  第一处\n重点 ");
                    return promptError == null ? "  第一处\n重点 " : null;
                };

                var handled = form.ProcessShortcut(Keys.Control | Keys.B);
                form.BookmarkNotePromptForTest = null;
                PumpMessages(120);

                if (!BookmarkCheck(handled && form.LastCommand == PlayerCommandId.BookmarkAdd &&
                                   form.CommandExecutionCount(PlayerCommandId.BookmarkAdd) == 1 &&
                                   promptError == null && promptTitle == "添加播放书签" &&
                                   promptInitial == string.Empty &&
                                   promptHint != null && promptHint.Contains("不会暂停", StringComparison.Ordinal) &&
                                   promptHint.Contains("00:00:1", StringComparison.Ordinal),
                        "书签主窗体：Ctrl+B 没走添加命令，或弹窗没显示捕获时间和不暂停的说明"))
                    return false;

                var rows = form.Bookmarks.List(wavA);

                if (!BookmarkCheck(rows.Count == 1 && rows[0].Note == "第一处 重点" &&
                                   Math.Abs(rows[0].PositionMs - before) <= 1800 &&
                                   rows[0].PositionMs < lateInPrompt - 200 &&
                                   form.Engine.State == PlayerState.Playing &&
                                   form.Engine.Time >= lateInPrompt - 200,
                        "书签主窗体：保存的不是触发时捕获的毫秒位置、备注没规范化，或添加导致播放暂停 / 回跳"
                        + $"（位置 {rows.FirstOrDefault()?.PositionMs}，触发 {before}，弹窗中 {promptTime}/{lateInPrompt}，"
                        + $"状态 {form.Engine.State}）"))
                    return false;

                var firstId = rows[0].Id;
                var firstPosition = rows[0].PositionMs;
                var rowsAfterReload = new PlaybackBookmarks(form.Bookmarks.FilePath).List(wavA);

                if (!BookmarkCheck(rowsAfterReload.Count == 1 && rowsAfterReload[0].Id == firstId &&
                                   rowsAfterReload[0].PositionMs == firstPosition &&
                                   rowsAfterReload[0].Note == "第一处 重点" &&
                                   File.ReadAllText(form.Bookmarks.FilePath).Contains("第一处 重点", StringComparison.Ordinal),
                        "书签主窗体：添加成功后磁盘里读不到同一条书签，或不是真实保存"))
                    return false;

                form.RebuildPlaybackBookmarksMenu();

                if (!BookmarkCheck(form.MenuBookmarks!.DropDownItems.Count == 4 &&
                                   form.MenuBookmarks.DropDownItems[3].Text.Contains("第一处 重点", StringComparison.Ordinal) &&
                                   form.MenuBookmarks.DropDownItems[3].Enabled &&
                                   form.MenuManageBookmarks!.Enabled,
                        "书签主窗体：添加后子菜单没有立即列出当前文件的这一条"))
                    return false;

                var dialog = form.OpenPlaybackBookmarksDialogForTest();
                PumpMessages(100);

                if (!BookmarkCheck(dialog != null && dialog.Visible && dialog.RowsForTest.Count == 1 &&
                                   dialog.SelectedIdForTest == firstId &&
                                   dialog.AddButtonForTest.Enabled && dialog.JumpButtonForTest.Enabled &&
                                   dialog.RenameButtonForTest.Enabled && dialog.DeleteButtonForTest.Enabled &&
                                   dialog.SummaryForTest.Contains("1 / 100", StringComparison.Ordinal),
                        "书签主窗体：非模态管理窗口没有显示当前文件 / 当前选择，或按钮状态不对"))
                    return false;

                // 窗口开着时再加一条：选择仍留在原书签，不跳去新行。
                form.BookmarkNotePromptForTest = (title, hint, initial, commit) =>
                {
                    var error = commit("后来的");
                    return error == null ? "后来的" : null;
                };
                dialog!.AddButtonForTest.PerformClick();
                form.BookmarkNotePromptForTest = null;
                PumpMessages(100);

                var twoRows = form.Bookmarks.List(wavA);

                if (!BookmarkCheck(twoRows.Count == 2 && twoRows.Any(row => row.Note == "后来的") &&
                                   dialog.RowsForTest.Count == 2 && dialog.SelectedIdForTest == firstId &&
                                   dialog.AddButtonForTest.Enabled,
                        "书签主窗体：窗口里的添加没保存第二条，或刷新后把原选择跳去了新行"))
                    return false;

                // 改备注：只改备注，ID / 位置 / 选择都不变。
                string? renameInitial = null;
                form.BookmarkNotePromptForTest = (title, hint, initial, commit) =>
                {
                    renameInitial = initial;
                    var error = commit("改后的备注");
                    return error == null ? "改后的备注" : null;
                };
                dialog.RenameButtonForTest.PerformClick();
                form.BookmarkNotePromptForTest = null;
                PumpMessages(60);

                var renamed = form.Bookmarks.List(wavA).Single(row => row.Id == firstId);

                if (!BookmarkCheck(renameInitial == "第一处 重点" &&
                                   renamed.Note == "改后的备注" && renamed.PositionMs == firstPosition &&
                                   dialog.SelectedIdForTest == firstId && dialog.RowsForTest.Count == 2,
                        "书签主窗体：改备注没有预填原文，改了时间 / ID / 选择，或条数变了"))
                    return false;

                // 删除确认：取消不删；确认后删所选并选相邻幸存项。
                string? confirmText = null;
                form.ConfirmBookmarkDeleteForTest = description =>
                {
                    confirmText = description;
                    return false;
                };
                dialog.DeleteButtonForTest.PerformClick();

                if (!BookmarkCheck(form.Bookmarks.List(wavA).Count == 2 && confirmText != null &&
                                   confirmText.Contains("改后的备注", StringComparison.Ordinal),
                        "书签主窗体：删除确认取消后仍删了，或确认内容没带上原本的备注"))
                    return false;

                form.ConfirmBookmarkDeleteForTest = _ => true;
                dialog.DeleteButtonForTest.PerformClick();
                form.ConfirmBookmarkDeleteForTest = null;
                PumpMessages(60);

                var afterDelete = form.Bookmarks.List(wavA);
                var survivor = afterDelete.Single();

                if (!BookmarkCheck(afterDelete.Count == 1 && survivor.Id != firstId &&
                                   dialog.SelectedIdForTest == survivor.Id &&
                                   dialog.RowsForTest.Count == 1 &&
                                   dialog.RowsForTest[0].Id == survivor.Id,
                        "书签主窗体：确认删除后没有选相邻幸存项，或列表没移除"))
                    return false;

                // 跳转：暂停时为普通定位，保持暂停，位置回到保存的毫秒而不是 0。
                form.Engine.Pause();

                if (!PumpUntil(() => form.Engine.State == PlayerState.Paused, 8000))
                {
                    Log(43, "书签主窗体：准备测暂停跳转时没能暂停");
                    return false;
                }

                form.Engine.SeekTo(1000);
                PumpUntil(() => Math.Abs(form.Engine.Time - 1000) <= 1800, 8000);
                PumpMessages(40);
                dialog.JumpButtonForTest.PerformClick();

                if (!PumpUntil(() => Math.Abs(form.Engine.Time - survivor.PositionMs) <= 1800, 10000) ||
                    form.Engine.State != PlayerState.Paused)
                {
                    Log(43, "书签主窗体：点窗口「跳转」没有定位到已保存位置，或把暂停变成了播放"
                            + $"（期望 {survivor.PositionMs}，现在 {form.Engine.Time} / {form.Engine.State}）");
                    return false;
                }

                // 格式不合法 / 位置超过现在时长的书签不能截到片尾偷偷跳过去。
                var outOfRange = form.Bookmarks.Add(wavA, 900000, "越界").Bookmark!;
                form.RefreshBookmarksUi();
                var beforeBadJump = form.Engine.Time;
                var acceptedBadJump = form.JumpToBookmark(outOfRange);

                if (!BookmarkCheck(!acceptedBadJump &&
                                   form.StatusText.Contains("超过", StringComparison.Ordinal) &&
                                   Math.Abs(form.Engine.Time - beforeBadJump) <= 1200 &&
                                   form.Bookmarks.List(wavA).Any(row => row.Id == outOfRange.Id),
                        "书签主窗体：超时长书签被静默截断跳转、被删掉，或没有说明"))
                    return false;

                form.Bookmarks.Delete(wavA, outOfRange.Id);
                form.RefreshBookmarksUi();

                // 换到同名但不同目录的第二个文件：窗口清空，不显示也不再改第一个文件。
                form.Engine.Play();
                form.Playback.PlayIndex(1);

                if (!PumpUntil(() => form.Engine.HasMedia &&
                                     string.Equals(form.Engine.CurrentPath, wavB, StringComparison.OrdinalIgnoreCase) &&
                                     form.Engine.Length > 0, 15000))
                {
                    Log(43, "书签主窗体：没有切到同名但不同目录的第二个文件");
                    return false;
                }

                if (!PumpUntil(() => dialog.RowsForTest.Count == 0 && dialog.SelectedIdForTest == null &&
                                     dialog.EmptyVisibleForTest, 5000))
                {
                    Log(43, "书签主窗体：换成同名不同目录的文件后，窗口仍显示上一个文件的书签");
                    return false;
                }

                if (!PumpUntil(() => dialog.AddButtonForTest.Enabled, 10000))
                {
                    Log(43, "书签主窗体：第二个文件在播，但管理窗口的添加仍不可用");
                    return false;
                }

                form.BookmarkNotePromptForTest = (title, hint, initial, commit) =>
                {
                    var error = commit("第二本");
                    return error == null ? "第二本" : null;
                };
                dialog.AddButtonForTest.PerformClick();
                form.BookmarkNotePromptForTest = null;
                PumpMessages(80);

                if (!BookmarkCheck(form.Bookmarks.List(wavB).Count == 1 &&
                                   form.Bookmarks.List(wavB)[0].Note == "第二本" &&
                                   form.Bookmarks.List(wavA).Count == 1 &&
                                   form.Bookmarks.List(wavA)[0].Note == "后来的" &&
                                   dialog.RowsForTest.Count == 1 &&
                                   dialog.RowsForTest[0].Note == "第二本",
                        "书签主窗体：同名不同目录的书签串了，或切文件后窗口里添加保存到了旧文件"))
                    return false;

                // 停止：窗口回到无文件状态，菜单 / 快捷键随之不可用。
                form.Playback.Stop();
                PumpMessages(100);

                if (!BookmarkCheck(form.Engine.State == PlayerState.Stopped &&
                                   !form.CanExecuteCommand(PlayerCommandId.BookmarkAdd) &&
                                   dialog.RowsForTest.Count == 0 && dialog.EmptyVisibleForTest &&
                                   !dialog.AddButtonForTest.Enabled &&
                                   !form.MenuManageBookmarks.Enabled,
                        "书签主窗体：停止后窗口 / 菜单 / 命令还挂在旧文件上"))
                    return false;

                dialog.Close();
                PumpMessages(50);

                Log(43, "书签主窗体正常：Ctrl+B 真实走命令且捕获时不暂停 / 不漂移；菜单即时列出并可打开非模态窗口；增删改、选择保留、相邻接手、暂停跳转保持暂停、越界拒绝保留、同名文件隔离、停止后全部失效、重启可读");
                return true;
            }
            finally
            {
                form.BookmarkNotePromptForTest = null;
                form.ConfirmBookmarkDeleteForTest = null;
                form.BookmarksDialogForTest?.Close();
                TryDelete(PlaybackBookmarks.DefaultFilePath);
                TryDelete(PlaybackBookmarks.DefaultFilePath + ".corrupt");
            }
        }

        private static bool CheckBookmarkAfterPlaybackEnded()
        {
            var root = NewBookmarkTestDirectory("jump-after-ended");
            var wav = Path.Combine(root, "last-bookmark.wav");
            WriteWav(wav, seconds: 4, frequency: 440);
            TryDelete(PlaybackBookmarks.DefaultFilePath);

            using var form = new 播放器.MainForm(Array.Empty<string>());
            form.Show();
            PumpMessages(200);

            try
            {
                form.AddPathsForTest(new[] { wav });
                PumpMessages(100);
                form.Playback.PlayIndex(0);

                if (!PumpUntil(() => form.Engine.HasMedia && form.Engine.State == PlayerState.Playing &&
                                     form.Engine.Length > 0, 15000))
                {
                    Log(43, "书签播完跳转：短音频没有播起来");
                    return false;
                }

                form.BookmarkNotePromptForTest = (title, hint, initial, commit) =>
                {
                    var error = commit("尾点");
                    return error == null ? "尾点" : null;
                };
                form.AddBookmarkAtCurrentPosition();
                form.BookmarkNotePromptForTest = null;

                var bookmark = form.Bookmarks.List(wav).SingleOrDefault();

                if (!BookmarkCheck(bookmark != null &&
                                   PumpUntil(() => form.Engine.State == PlayerState.Stopped &&
                                                   form.Engine.Time == 0 &&
                                                   !form.Engine.HasMedia, 15000),
                        "书签播完边界：没有成功添加书签，或短音频没有自然播完并收口为停止"
                        + $"（书签 {form.Bookmarks.List(wav).Count}，状态 {form.Engine.State}，"
                        + $"时间 {form.Engine.Time} / {form.Engine.Length}，提示「{form.StatusText}」）"))
                    return false;

                // 本程序的自然播完会像停止一样清掉引擎媒体（不是“仍保有该媒体”的状态）；
                // 因此这里必须不能跳到旧位置，同时书签本身要仍然留着，等再次打开文件还能用。
                if (!BookmarkCheck(!form.JumpToBookmark(bookmark) &&
                                   form.Engine.State == PlayerState.Stopped &&
                                   form.Engine.Time == 0 &&
                                   form.Bookmarks.List(wav).Count == 1 &&
                                   form.StatusText.Contains("先播放", StringComparison.Ordinal),
                        "书签播完：自然播完清掉媒体后仍能跳到旧位置，或书签被误删、没说明要重新播放文件"
                        + $"（状态 {form.Engine.State}，时间 {form.Engine.Time}，"
                        + $"书签 {form.Bookmarks.List(wav).Count}，提示「{form.StatusText}」）"))
                    return false;

                Log(43, "书签播完边界正常：自然播完后引擎已像停止一样清掉媒体，此时跳转明确不可用且书签仍保留；不会悄悄拿旧位置去播放别的或空媒体");
                return true;
            }
            finally
            {
                form.BookmarkNotePromptForTest = null;
                TryDelete(PlaybackBookmarks.DefaultFilePath);
            }
        }

        private static bool CheckBookmarkRelocationInMainForm()
        {
            var root = NewBookmarkTestDirectory("main-relocation");
            var oldDir = Path.Combine(root, "before");
            var newDir = Path.Combine(root, "after");
            Directory.CreateDirectory(oldDir);
            Directory.CreateDirectory(newDir);
            var oldPath = Path.Combine(oldDir, "moved.wav");
            var newPath = Path.Combine(newDir, "moved.wav");
            WriteWav(newPath, seconds: 2, frequency: 440);
            TryDelete(PlaybackBookmarks.DefaultFilePath);

            using var form = new 播放器.MainForm(Array.Empty<string>());
            form.Show();
            PumpMessages(200);

            try
            {
                form.Playlist.Add(oldPath);
                PumpMessages(80);
                form.Bookmarks.Add(oldPath, 1000, "旧路径一");
                form.Bookmarks.Add(oldPath, 2000, "旧路径二");
                form.Bookmarks.Add(newPath, 1000, "目标原有");
                form.RefreshBookmarksUi();

                var missing = PlaylistRelocation.FindMissing(form.Playlist.Items);
                var candidates = PlaylistRelocation.Match(missing.Items, new[] { newPath });
                var applied = candidates.Count == 1 && candidates[0].CanApply
                    ? form.ApplyRelocationsForTest(candidates)
                    : 0;
                PumpMessages(150);

                var rows = form.Bookmarks.List(newPath);

                if (!BookmarkCheck(applied == 1 && form.Playlist.Count == 1 &&
                                   string.Equals(form.Playlist.Items[0].FilePath, newPath,
                                       StringComparison.OrdinalIgnoreCase) &&
                                   form.Bookmarks.List(oldPath).Count == 0 &&
                                   rows.Count == 3 &&
                                   rows.Any(row => row.PositionMs == 1000 && row.Note == "旧路径一") &&
                                   rows.Any(row => row.PositionMs == 2000 && row.Note == "旧路径二") &&
                                   rows.Any(row => row.PositionMs == 1000 && row.Note == "目标原有") &&
                                   form.StatusText.Contains("播放书签已迁移 2 条", StringComparison.Ordinal) &&
                                   form.StatusText.Contains("1 个与目标已有书签合并", StringComparison.Ordinal),
                        "书签重新定位主窗体：成功换路径后没有迁移 / 合并书签和状态说明，或旧路径还有书签"
                        + $"（应用 {applied}，旧 {form.Bookmarks.List(oldPath).Count}，新 {rows.Count}，"
                        + $"提示「{form.StatusText}」）"))
                    return false;

                var reloaded = new PlaybackBookmarks(form.Bookmarks.FilePath);

                if (!BookmarkCheck(reloaded.List(newPath).Count == 3 &&
                                   reloaded.List(oldPath).Count == 0,
                        "书签重新定位主窗体：迁移结果没有真的落盘"))
                    return false;

                Log(43, "书签重新定位主窗体正常：现有重新定位成功换路径后，书签随真实映射迁到新路径并合并目标已有；状态栏报条数 / 合并，旧路径清空且磁盘可读");
                return true;
            }
            finally
            {
                TryDelete(PlaybackBookmarks.DefaultFilePath);
            }
        }
    }
}

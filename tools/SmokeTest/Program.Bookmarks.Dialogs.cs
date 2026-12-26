// 检查点 43：播放书签的备注窗口、当前文件窗口的状态与布局（1.52.0）。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckBookmarkNoteDialog()
        {
            var commits = new List<string>();
            var shouldFail = true;

            using (var dialog = new BookmarkNoteDialog(
                       "添加播放书签", "将记录 00:00:12。播放不会暂停。", string.Empty,
                       note =>
                       {
                           commits.Add(note);
                           return shouldFail ? "写不进去（测试）" : null;
                       }))
            {
                dialog.Show();
                PumpMessages(30);
                dialog.SetNoteForTest("  第一处\n重点 ");
                dialog.AcceptForTest();

                if (!BookmarkCheck(dialog.ErrorVisibleForTest &&
                                   dialog.ErrorForTest.Contains("写不进去", StringComparison.Ordinal) &&
                                   dialog.ResultForTest == null && dialog.SaveEnabledForTest &&
                                   dialog.NoteForTest == "  第一处\n重点 " &&
                                   commits.Count == 1 && commits[0] == "第一处 重点",
                        "书签备注窗：写失败后没有留在窗口里、文字或错误提示丢了，或不可重试"))
                    return false;

                shouldFail = false;
                dialog.AcceptForTest();

                if (!BookmarkCheck(dialog.ResultForTest == "第一处 重点" &&
                                   dialog.ErrorForTest.Length == 0 && commits.Count == 2,
                        "书签备注窗：重试成功后没有返回规范化备注，或错误提示还留着"
                        + $"（结果「{dialog.ResultForTest ?? "null"}」，错误「{dialog.ErrorForTest}」，"
                        + $"提交 {commits.Count}）"))
                    return false;
            }

            var invalidCalls = 0;
            using (var over = new BookmarkNoteDialog("添加播放书签", "提示", "", note =>
                   {
                       invalidCalls++;
                       return null;
                   }))
            {
                over.Show();
                PumpMessages(30);
                over.SetNoteForTest(new string('长', PlaybackBookmarks.MaximumNoteLength + 1));
                over.AcceptForTest();

                if (!BookmarkCheck(over.ErrorVisibleForTest && invalidCalls == 0 &&
                                   over.ErrorForTest.Contains("200", StringComparison.Ordinal),
                        "书签备注窗：超过 200 字仍提交，或没有指出上限"
                        + $"（当前长度 {over.NoteForTest.Length}，提交 {invalidCalls}，"
                        + $"错误可见 {over.ErrorVisibleForTest}，说明「{over.ErrorForTest}」）"))
                    return false;
            }

            Log(43, "书签备注窗正常：添加 / 改备注共用，保存失败不关窗且保留原文并可重试，成功返回规范化备注，超长直接挡住");
            return true;
        }

        private static bool RefreshBookmarkDialogForTest(
            PlaybackBookmarksDialog dialog, PlaybackBookmarks store, string? path, bool canAdd = true,
            bool canJump = true, bool canModify = true, string? notice = null)
        {
            dialog.RefreshView(
                path,
                string.IsNullOrWhiteSpace(path) ? null : Path.GetFileName(path),
                path == null ? Array.Empty<PlaybackBookmark>() : store.List(path),
                canAdd,
                canJump,
                canModify,
                notice);
            return true;
        }

        private static bool CheckBookmarkManagerDialog()
        {
            var root = NewBookmarkTestDirectory("manager-dialog");
            var store = new PlaybackBookmarks(Path.Combine(root, "bookmarks.json"));
            var a = Path.Combine(root, "album", "same.wav");
            var b = Path.Combine(root, "disk2", "same.wav");
            var first = store.Add(a, 3000, "三").Bookmark!;
            var second = store.Add(a, 1000, "一").Bookmark!;
            var third = store.Add(a, 2000, "二").Bookmark!;
            store.Add(b, 4000, "另一个文件");

            var actions = new List<string>();
            var addCalls = 0;
            PlaybackBookmarksDialog? dialog = null;

            dialog = new PlaybackBookmarksDialog(
                () =>
                {
                    addCalls++;
                    return true;
                },
                (path, bookmark) =>
                {
                    actions.Add("jump|" + path + "|" + bookmark.Id);
                    return true;
                },
                (path, bookmark) =>
                {
                    actions.Add("rename|" + path + "|" + bookmark.Id);
                    var changed = store.UpdateNote(path, bookmark.Id, "改后的备注");
                    if (changed.Ok) RefreshBookmarkDialogForTest(dialog!, store, path);
                    return changed.Ok;
                },
                (path, bookmark) =>
                {
                    actions.Add("delete|" + path + "|" + bookmark.Id);
                    var removed = store.Delete(path, bookmark.Id);
                    if (removed.Ok) RefreshBookmarkDialogForTest(dialog!, store, path);
                    return removed.Ok;
                });

            using (dialog)
            {
                dialog.Show();
                PumpMessages(50);
                RefreshBookmarkDialogForTest(dialog, store, a);
                PumpMessages(20);

                var rows = dialog.RowsForTest;

                if (!BookmarkCheck(rows.Count == 3 &&
                                   rows.Select(row => row.PositionMs).SequenceEqual(new long[] { 1000, 2000, 3000 }) &&
                                   dialog.ListForTest.Columns.Count == 2 &&
                                   dialog.SummaryForTest.Contains("3 / 100", StringComparison.Ordinal) &&
                                   dialog.SelectedIdForTest == second.Id &&
                                   dialog.AddButtonForTest.Enabled && dialog.JumpButtonForTest.Enabled &&
                                   dialog.RenameButtonForTest.Enabled && dialog.DeleteButtonForTest.Enabled &&
                                   !dialog.EmptyVisibleForTest,
                        "书签窗口：初始顺序 / 第一项选择 / 按钮或摘要不对"))
                    return false;

                dialog.AddButtonForTest.PerformClick();

                if (!BookmarkCheck(addCalls == 1, "书签窗口：添加按钮没有交回主窗体"))
                    return false;

                dialog.SelectRowForTest(2);
                dialog.JumpButtonForTest.PerformClick();

                if (!BookmarkCheck(actions.Count == 1 && actions[0] == "jump|" + a + "|" + first.Id,
                        "书签窗口：跳转交回的不是带当前路径的那个选中项"))
                    return false;

                dialog.RenameButtonForTest.PerformClick();

                if (!BookmarkCheck(actions.Count == 2 &&
                                   actions[1] == "rename|" + a + "|" + first.Id &&
                                   store.List(a).Single(row => row.Id == first.Id).Note == "改后的备注" &&
                                   dialog.SelectedIdForTest == first.Id && dialog.RowsForTest[2].Note == "改后的备注",
                        "书签窗口：改备注后没有保留同一个 ID 的选择，或刷新丢字"))
                    return false;

                // 删除中间项，下一次选择是原位置上的后一项（原 3000 那条）。
                dialog.SelectRowForTest(1);
                dialog.DeleteButtonForTest.PerformClick();

                if (!BookmarkCheck(actions.Count == 3 &&
                                   actions[2] == "delete|" + a + "|" + third.Id &&
                                   dialog.RowsForTest.Count == 2 &&
                                   dialog.SelectedIdForTest == first.Id &&
                                   dialog.RowsForTest.All(row => row.Id != third.Id),
                        "书签窗口：删除后没有选相邻幸存项，或旧行仍留在列表里"))
                    return false;

                dialog.AddButtonForTest.PerformClick();

                if (!BookmarkCheck(addCalls == 2, "书签窗口：添加按钮只能在启动时点一次"))
                    return false;

                RefreshBookmarkDialogForTest(dialog, store, b);

                if (!BookmarkCheck(dialog.RowsForTest.Count == 1 &&
                                   dialog.RowsForTest[0].Note == "另一个文件" &&
                                   dialog.SelectedIdForTest == dialog.RowsForTest[0].Id,
                        "书签窗口：换成另一个同名文件后仍显示旧文件的书签或旧选择"))
                    return false;

                RefreshBookmarkDialogForTest(dialog, store, b, canAdd: false, canJump: false,
                    canModify: false, notice: "只读提示");

                if (!BookmarkCheck(!dialog.AddButtonForTest.Enabled && !dialog.JumpButtonForTest.Enabled &&
                                   !dialog.RenameButtonForTest.Enabled && !dialog.DeleteButtonForTest.Enabled &&
                                   dialog.NoticeVisibleForTest && dialog.NoticeForTest == "只读提示",
                        "书签窗口：只读 / 暂停等不可用状态没置灰，或没有显示原因"))
                    return false;

                RefreshBookmarkDialogForTest(dialog, store, null, canAdd: false, canJump: false,
                    canModify: false);

                if (!BookmarkCheck(dialog.RowsForTest.Count == 0 && dialog.EmptyVisibleForTest &&
                                   !dialog.AddButtonForTest.Enabled && !dialog.JumpButtonForTest.Enabled &&
                                   !dialog.RenameButtonForTest.Enabled && !dialog.DeleteButtonForTest.Enabled &&
                                   dialog.SummaryForTest.Contains("没有可显示", StringComparison.Ordinal),
                        "书签窗口：没有当前文件时没有回到空状态并禁用所有动作"))
                    return false;

                RefreshBookmarkDialogForTest(dialog, store, a);
                PumpMessages(20);
                var client = dialog.ClientSize;
                var bounds = dialog.ListForTest.Bounds;

                if (!BookmarkCheck(dialog.AddButtonForTest.Bottom <= client.Height &&
                                   dialog.AddButtonForTest.Right <= client.Width &&
                                   dialog.CloseButtonForTest.Bottom <= client.Height &&
                                   bounds.Bottom <= dialog.AddButtonForTest.Top &&
                                   dialog.ListForTest.Columns[0].Width > 0 &&
                                   dialog.ListForTest.Columns[1].Width > 0 &&
                                   bounds.Left >= 0 && bounds.Right <= client.Width,
                        "书签窗口布局：在默认 DPI 下列表 / 按钮超出客户区或互相压住"))
                    return false;
            }

            Log(43, "书签窗口正常：只列当前文件并按时间排；添加、跳转、改备注、删除都交回主窗体；刷新按 ID 保留选择、删除选相邻幸存项；换文件 / 无媒体 / 只读时按钮与提示正确，默认 DPI 布局不越界");
            return true;
        }
    }
}

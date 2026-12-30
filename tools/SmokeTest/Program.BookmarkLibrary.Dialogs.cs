// 检查点 44：跨文件播放书签库的搜索 / 排序 / 选择 / 回调与布局（1.53.0）。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool RefreshBookmarkLibraryForTest(
            BookmarkLibraryDialog dialog, PlaybackBookmarks store,
            string? _ = null, bool canModify = true, string? notice = null, int undoCount = 0)
        {
            dialog.RefreshView(store.ListAll(), canModify, undoCount, notice);
            return true;
        }

        private static bool CheckBookmarkLibraryDialog()
        {
            var root = NewBookmarkLibraryTestDirectory("library-dialog");
            var file = Path.Combine(root, "bookmarks.json");
            var a = Path.Combine(root, "album", "same.wav");
            var b = Path.Combine(root, "disk2", "same.wav");
            var c = Path.Combine(root, "other", "track.mp3");

            WriteBookmarkDocument(file, new[]
            {
                new BookmarkFixtureFile(a, new[]
                {
                    new BookmarkFixture("a1", 1000, "Alpha 共有"),
                    new BookmarkFixture("a2", 5000, "Beta 共有")
                }),
                new BookmarkFixtureFile(b, new[] { new BookmarkFixture("dup", 4000, "Gamma") }),
                new BookmarkFixtureFile(c, new[] { new BookmarkFixture("dup", 300, "Delta") })
            });

            var store = new PlaybackBookmarks(file);
            var actions = new List<string>();
            Func<PlaybackBookmarkKey, bool> renameImpl = _ => true;
            Func<PlaybackBookmarkKey, bool> editTimeImpl = _ => true;
            Func<IReadOnlyList<PlaybackBookmarkKey>, bool> deleteImpl = _ => true;
            Func<PlaybackBookmarkKey, bool> jumpImpl = _ => true;
            Func<bool> undoImpl = () => true;

            using var dialog = new BookmarkLibraryDialog(new BookmarkLibraryActions(
                key =>
                {
                    actions.Add("rename|" + key.Id + "|" + key.Path);
                    return renameImpl(key);
                },
                key =>
                {
                    actions.Add("time|" + key.Id + "|" + key.Path);
                    return editTimeImpl(key);
                },
                key =>
                {
                    actions.Add("jump|" + key.Id + "|" + key.Path);
                    return jumpImpl(key);
                },
                keys =>
                {
                    actions.Add("delete|" + string.Join(",", keys.Select(key => key.Id + "@" + key.Path)));
                    return deleteImpl(keys);
                },
                () =>
                {
                    actions.Add("undo");
                    return undoImpl();
                },
                () => actions.Add("import"),
                () => actions.Add("export")));

            dialog.Show();
            PumpMessages(40);
            RefreshBookmarkLibraryForTest(dialog, store, a);
            PumpMessages(20);

            var initial = dialog.RowsForTest;
            var a1 = initial.Single(row => row.Bookmark.Id == "a1").Key;

            if (!BookmarkLibraryCheck(initial.Count == 4 &&
                                       initial.Select(row => row.Bookmark.Id)
                                           .SequenceEqual(new[] { "a1", "a2", "dup", "dup" }) &&
                                       initial.Select(row => row.Bookmark.Note)
                                           .SequenceEqual(new[] { "Alpha 共有", "Beta 共有", "Gamma", "Delta" }) &&
                                       dialog.SelectedKeysForTest.Count == 1 &&
                                       dialog.SelectedKeysForTest[0] == a1 &&
                                       dialog.SummaryForTest == "共 4 条书签 / 3 个文件；当前显示 4 条" &&
                                       dialog.ListForTest.Columns.Count == 4 &&
                                       dialog.RenameButtonForTest.Enabled &&
                                       dialog.EditTimeButtonForTest.Enabled &&
                                       dialog.JumpButtonForTest.Enabled &&
                                       dialog.DeleteButtonForTest.Enabled &&
                                       dialog.ImportButtonForTest.Enabled &&
                                       dialog.ExportButtonForTest.Enabled &&
                                       !dialog.UndoButtonForTest.Enabled &&
                                       !dialog.EmptyVisibleForTest,
                    "书签库窗口：初始跨文件顺序 / 首项选择 / 四列 / 摘要 / 按钮不对"))
                return false;

            // 筛选：当前行仍可见就保留；掉出结果就清选择，不擅自改选别的行。
            dialog.SearchForTest.Text = "same";

            if (!BookmarkLibraryCheck(dialog.RowsForTest.Count == 3 &&
                                       dialog.SelectedKeysForTest.Count == 1 &&
                                       dialog.SelectedKeysForTest[0] == a1 &&
                                       dialog.SummaryForTest.Contains("当前显示 3 条", StringComparison.Ordinal),
                    "书签库窗口：筛选后可见行 / 计数不对，或可见的当前选择丢了"))
                return false;

            dialog.SearchForTest.Text = "DELTA";

            if (!BookmarkLibraryCheck(dialog.RowsForTest.Count == 1 &&
                                       dialog.RowsForTest[0].FilePath == c &&
                                       dialog.SelectedKeysForTest.Count == 0 &&
                                       !dialog.RenameButtonForTest.Enabled &&
                                       !dialog.EditTimeButtonForTest.Enabled &&
                                       !dialog.JumpButtonForTest.Enabled &&
                                       !dialog.DeleteButtonForTest.Enabled &&
                                       !dialog.EmptyVisibleForTest,
                    "书签库窗口：搜索大小写不对，或所选行被筛掉后仍保留 / 自动改选了第一行"))
                return false;

            dialog.SearchForTest.Text = "完全不存在的词";

            if (!BookmarkLibraryCheck(dialog.RowsForTest.Count == 0 && dialog.EmptyVisibleForTest &&
                                       dialog.EmptyTextForTest.Contains("搜索", StringComparison.Ordinal) &&
                                       dialog.SummaryForTest == "共 4 条书签 / 3 个文件；当前显示 0 条",
                    "书签库窗口：无匹配时没有空状态，或把「无匹配」说成还没有书签"))
                return false;

            dialog.SearchForTest.Text = "";

            if (!BookmarkLibraryCheck(dialog.RowsForTest.Count == 4 &&
                                       dialog.SelectedKeysForTest.Count == 0,
                    "书签库窗口：清空搜索后没有恢复全部行，或擅自选择了第一行"))
                return false;

            // 改备注把所选行改出当前搜索，而原位置之后还有幸存行：选择交给它，不丢成无选择。
            dialog.SearchForTest.Text = "共有";
            dialog.SelectRowsForTest(0);
            renameImpl = key =>
            {
                var changed = store.UpdateNote(key.Path, key.Id, "Alpha 已不匹配");
                return changed.Ok;
            };
            dialog.RenameButtonForTest.PerformClick();
            RefreshBookmarkLibraryForTest(dialog, store, a);

            if (!BookmarkLibraryCheck(dialog.SearchForTest.Text == "共有" &&
                                       dialog.RowsForTest.Count == 1 &&
                                       dialog.RowsForTest[0].Bookmark.Id == "a2" &&
                                       dialog.SelectedKeysForTest.Count == 1 &&
                                       dialog.SelectedKeysForTest[0].Id == "a2" &&
                                       dialog.SelectedKeysForTest[0].Path == a,
                    "书签库窗口：改备注把所选行改出当前筛选后，没有选择原位置之后的第一条幸存可见行"))
                return false;

            dialog.SearchForTest.Text = "";
            actions.Clear();

            // 改备注：旧文件照样能改；刷新后 ID / 位置 / 选择不变，文字保留。
            dialog.SelectRowsForTest(0);
            renameImpl = key =>
            {
                var changed = store.UpdateNote(key.Path, key.Id, "Alpha 改后");
                return changed.Ok;
            };
            dialog.RenameButtonForTest.PerformClick();
            RefreshBookmarkLibraryForTest(dialog, store, a);

            if (!BookmarkLibraryCheck(actions.Count == 1 &&
                                       actions[0] == "rename|a1|" + a &&
                                       store.List(a).Single(row => row.Id == "a1").Note == "Alpha 改后" &&
                                       dialog.RowsForTest.Single(row => row.Key == a1).Bookmark.Note == "Alpha 改后" &&
                                       dialog.SelectedKeysForTest.Count == 1 &&
                                       dialog.SelectedKeysForTest[0] == a1,
                    "书签库窗口：改备注没把所选的旧文件 key 交回，或刷新后 ID / 位置 / 选择变了"))
                return false;

            // 同一个 ID 出现在两个文件：选择中间那一项只能改它对应的路径。
            var bDup = dialog.RowsForTest.Single(row => row.FilePath == b).Key;
            var cDup = dialog.RowsForTest.Single(row => row.FilePath == c).Key;
            var bIndex = dialog.RowsForTest.ToList().FindIndex(row => row.Key == bDup);
            dialog.SelectRowsForTest(bIndex);
            renameImpl = key =>
            {
                var changed = store.UpdateNote(key.Path, key.Id, "Gamma 改后");
                return changed.Ok;
            };
            dialog.RenameButtonForTest.PerformClick();
            RefreshBookmarkLibraryForTest(dialog, store, a);

            if (!BookmarkLibraryCheck(actions.Count == 2 && actions[1] == "rename|dup|" + b &&
                                       store.List(b).Single(row => row.Id == "dup").Note == "Gamma 改后" &&
                                       store.List(c).Single(row => row.Id == "dup").Note == "Delta" &&
                                       dialog.SelectedKeysForTest.Count == 1 &&
                                       dialog.SelectedKeysForTest[0] == bDup,
                    "书签库窗口：同一个 ID 在另一个文件时选错记录 / 改到了另一个文件"))
                return false;

            dialog.SelectRowsForTest(dialog.RowsForTest.ToList().FindIndex(row => row.Key == cDup));

            // 打开并定位对任意一条书签都可用：不在当前列表也可以交回主窗体去追加 / 播放。
            RefreshBookmarkLibraryForTest(dialog, store, a);

            if (!BookmarkLibraryCheck(dialog.JumpButtonForTest.Enabled &&
                                       dialog.EditTimeButtonForTest.Enabled &&
                                       dialog.HintForTest.Contains("追加到列表末尾", StringComparison.Ordinal) &&
                                       dialog.HintForTest.Contains("撤销删除", StringComparison.Ordinal) &&
                                       dialog.RowsForTest.Count == 4,
                    "书签库窗口：非当前文件时打开并定位 / 改时间没有启用，提示不对，或数据行丢了"))
                return false;

            var jumpsBefore = actions.Count(action => action.StartsWith("jump|", StringComparison.Ordinal));
            dialog.DoubleClickSelectionForTest();

            if (!BookmarkLibraryCheck(
                    actions.Count(action => action.StartsWith("jump|", StringComparison.Ordinal)) ==
                    jumpsBefore + 1 &&
                    actions[^1] == "jump|dup|" + c,
                    "书签库窗口：双击没有把所选的非当前文件书签（路径 + ID）交回主窗体"))
                return false;

            RefreshBookmarkLibraryForTest(dialog, store, null);

            if (!BookmarkLibraryCheck(dialog.JumpButtonForTest.Enabled &&
                                       dialog.HintForTest.Contains("追加到列表末尾", StringComparison.Ordinal),
                    "书签库窗口：没有当前文件时仍禁用打开，或没有说明会追加到列表"))
                return false;

            // 改时间 / 撤销 / 导入 / 导出按钮：都交回主窗体，窗口自己不写盘。
            dialog.SelectRowsForTest(dialog.RowsForTest.ToList().FindIndex(row => row.Key == a1));
            actions.Clear();
            dialog.EditTimeButtonForTest.PerformClick();

            if (!BookmarkLibraryCheck(actions.Count == 1 && actions[0] == "time|a1|" + a,
                    "书签库窗口：点击改时间没有把所选 key 交回主窗体"))
                return false;

            RefreshBookmarkLibraryForTest(dialog, store, a, undoCount: 2);
            dialog.SelectRowsForTest(dialog.RowsForTest.ToList().FindIndex(row => row.Key == a1));

            if (!BookmarkLibraryCheck(dialog.UndoButtonForTest.Enabled &&
                                       dialog.UndoButtonForTest.Text.Contains("2", StringComparison.Ordinal),
                    "书签库窗口：有两条可撤销删除时撤销按钮没有启用 / 显示条数"))
                return false;

            actions.Clear();

            if (!BookmarkLibraryCheck(!dialog.HandleUndoShortcutForTest(listFocused: false) &&
                                       actions.Count == 0 &&
                                       dialog.HandleUndoShortcutForTest(listFocused: true) &&
                                       actions.SequenceEqual(new[] { "undo" }),
                    "书签库窗口：Ctrl+Z 撤销没有只在列表有焦点时触发（或没有调用撤销）"))
                return false;

            actions.Clear();
            dialog.UndoButtonForTest.PerformClick();
            dialog.ImportButtonForTest.PerformClick();
            dialog.ExportButtonForTest.PerformClick();

            if (!BookmarkLibraryCheck(actions.SequenceEqual(new[] { "undo", "import", "export" }),
                    "书签库窗口：撤销 / 导入 / 导出按钮没有各自交回主窗体一次"))
                return false;

            RefreshBookmarkLibraryForTest(dialog, store, a);
            dialog.SelectRowsForTest(dialog.RowsForTest.ToList().FindIndex(row => row.Key == a1));
            actions.Clear();
            dialog.JumpButtonForTest.PerformClick();

            if (!BookmarkLibraryCheck(actions.Count == 1 && actions[0] == "jump|a1|" + a,
                    "书签库窗口：点击打开并定位没有把所选 key 交回主窗体"))
                return false;

            actions.Clear();

            // 列头排序：主字段升降，选择按 key 保留，不改存储。
            dialog.SelectRowsForTest(dialog.RowsForTest.ToList().FindIndex(row => row.Key == a1));
            var beforeSort = File.ReadAllBytes(file);
            dialog.SortByColumnForTest(2);

            if (!BookmarkLibraryCheck(dialog.SortFieldForTest == BookmarkLibrarySortField.Time &&
                                       !dialog.SortDescendingForTest &&
                                       dialog.RowsForTest[0].FilePath == c &&
                                       dialog.RowsForTest[0].Bookmark.PositionMs == 300 &&
                                       dialog.SelectedKeysForTest.Count == 1 &&
                                       dialog.SelectedKeysForTest[0] == a1 &&
                                       beforeSort.SequenceEqual(File.ReadAllBytes(file)),
                    "书签库窗口：按时间升序没有按毫秒排、没有保留选择，或排序写了盘"))
                return false;

            dialog.SortByColumnForTest(2);

            if (!BookmarkLibraryCheck(dialog.SortDescendingForTest &&
                                       dialog.RowsForTest[0].Bookmark.PositionMs == 5000 &&
                                       dialog.SelectedKeysForTest.Count == 1 &&
                                       dialog.SelectedKeysForTest[0] == a1,
                    "书签库窗口：再点同一列没有切到降序，或降序丢了选择"))
                return false;

            dialog.SortByColumnForTest(0);
            dialog.SortByColumnForTest(0);

            if (!BookmarkLibraryCheck(dialog.SortFieldForTest == BookmarkLibrarySortField.FileName &&
                                       dialog.SortDescendingForTest &&
                                       dialog.RowsForTest[0].Bookmark.Id == "dup" &&
                                       dialog.RowsForTest[0].FilePath == c,
                    "书签库窗口：换列头后没有从升序开始，或文件名降序 / 同值次序不对"))
                return false;

            dialog.SortByColumnForTest(0);

            // 多选删除：先回调一次批量键；成功后按原最早位置选第一条幸存可见行。
            RefreshBookmarkLibraryForTest(dialog, store, a);
            dialog.SelectRowsForTest(1, 2);

            if (!BookmarkLibraryCheck(!dialog.RenameButtonForTest.Enabled &&
                                       !dialog.EditTimeButtonForTest.Enabled &&
                                       !dialog.JumpButtonForTest.Enabled &&
                                       dialog.DeleteButtonForTest.Enabled &&
                                       dialog.SelectedKeysForTest.Count == 2,
                    "书签库窗口：多选时改备注 / 跳转没有只认恰好一条，或删除所选不可用"))
                return false;

            IReadOnlyList<PlaybackBookmarkKey>? firstDeletedKeys = null;
            deleteImpl = keys =>
            {
                firstDeletedKeys = keys.ToArray();
                return store.DeleteMany(keys).Ok;
            };
            dialog.DeleteButtonForTest.PerformClick();
            RefreshBookmarkLibraryForTest(dialog, store, a);

            if (!BookmarkLibraryCheck(firstDeletedKeys != null && firstDeletedKeys.Count == 2 &&
                                       firstDeletedKeys.Any(key => key.Path == a && key.Id == "a2") &&
                                       firstDeletedKeys.Any(key => key.Path == b && key.Id == "dup") &&
                                       store.ListAll().Count == 2 &&
                                       dialog.RowsForTest.Count == 2 &&
                                       dialog.SelectedKeysForTest.Count == 1 &&
                                       dialog.SelectedKeysForTest[0] == cDup &&
                                       dialog.RowsForTest.Single(row => row.Key == cDup).Bookmark.Id == "dup",
                    "书签库窗口：批量删除没有把两条的路径 + ID 都交回，写后没把选择交给原位置之后的幸存行，或删错同 ID 的另一个文件"))
                return false;

            // 删最后一条：没有后面的行就选前面的幸存行；取消 / 失败时原选择与行保留。
            dialog.SelectRowsForTest(dialog.RowsForTest.ToList().FindIndex(row => row.Key == cDup));
            deleteImpl = _ => false;
            dialog.DeleteButtonForTest.PerformClick();

            if (!BookmarkLibraryCheck(store.ListAll().Count == 2 &&
                                       dialog.SelectedKeysForTest.Count == 1 &&
                                       dialog.SelectedKeysForTest[0] == cDup &&
                                       dialog.DeleteButtonForTest.Enabled,
                    "书签库窗口：删除回调失败 / 取消后擅自删行或丢了所选"))
                return false;

            deleteImpl = keys => store.DeleteMany(keys).Ok;
            dialog.DeleteButtonForTest.PerformClick();
            RefreshBookmarkLibraryForTest(dialog, store, a);

            if (!BookmarkLibraryCheck(dialog.RowsForTest.Count == 1 &&
                                       dialog.RowsForTest[0].Key == a1 &&
                                       dialog.SelectedKeysForTest.Count == 1 &&
                                       dialog.SelectedKeysForTest[0] == a1,
                    "书签库窗口：删最后一条时没有选前面的幸存行，或行 / 存储不一致"))
                return false;

            // 只读：能看、能搜、单条仍可交回主窗体尝试打开，但不能改备注 / 时间 / 删除 / 撤销 / 导入导出。
            RefreshBookmarkLibraryForTest(dialog, store, a, canModify: false, notice: "播放书签当前是只读的：测试");
            dialog.SelectRowsForTest(0);

            if (!BookmarkLibraryCheck(dialog.RowsForTest.Count == 1 &&
                                       !dialog.RenameButtonForTest.Enabled &&
                                       !dialog.EditTimeButtonForTest.Enabled &&
                                       !dialog.DeleteButtonForTest.Enabled &&
                                       !dialog.UndoButtonForTest.Enabled &&
                                       !dialog.ImportButtonForTest.Enabled &&
                                       !dialog.ExportButtonForTest.Enabled &&
                                       dialog.JumpButtonForTest.Enabled &&
                                       dialog.NoticeVisibleForTest &&
                                       dialog.NoticeForTest.Contains("只读", StringComparison.Ordinal),
                    "书签库窗口：只读时仍能改备注 / 删除、连查看或跳转也禁了，或没显示只读原因"))
                return false;

            RefreshBookmarkLibraryForTest(dialog, store, a);
            PumpMessages(20);
            dialog.SelectRowsForTest(0);
            var client = dialog.ClientSize;
            var listBounds = dialog.ListForTest.Bounds;

            if (!BookmarkLibraryCheck(dialog.RenameButtonForTest.Bottom <= client.Height &&
                                       dialog.EditTimeButtonForTest.Bottom <= client.Height &&
                                       dialog.UndoButtonForTest.Bottom <= client.Height &&
                                       dialog.ImportButtonForTest.Bottom <= client.Height &&
                                       dialog.ExportButtonForTest.Bottom <= client.Height &&
                                       dialog.DeleteButtonForTest.Right <= client.Width &&
                                       dialog.CloseButtonForTest.Bottom <= client.Height &&
                                       listBounds.Bottom <= dialog.RenameButtonForTest.Top &&
                                       dialog.SearchForTest.Bottom <= listBounds.Top &&
                                       dialog.ListForTest.Columns.Cast<ColumnHeader>().All(column => column.Width > 0) &&
                                       listBounds.Left >= 0 && listBounds.Right <= client.Width,
                    "书签库窗口布局：默认 DPI 下列表 / 搜索框 / 按钮越界或互相压住"))
                return false;

            // 删光最后一条：没有幸存项就不能留下过期选择。
            dialog.DeleteButtonForTest.PerformClick();
            RefreshBookmarkLibraryForTest(dialog, store, a);

            if (!BookmarkLibraryCheck(store.ListAll().Count == 0 &&
                                       dialog.RowsForTest.Count == 0 && dialog.EmptyVisibleForTest &&
                                       dialog.EmptyTextForTest.Contains("还没有", StringComparison.Ordinal) &&
                                       dialog.SelectedKeysForTest.Count == 0 &&
                                       !dialog.RenameButtonForTest.Enabled &&
                                       !dialog.EditTimeButtonForTest.Enabled &&
                                       !dialog.JumpButtonForTest.Enabled &&
                                       !dialog.DeleteButtonForTest.Enabled &&
                                       !dialog.UndoButtonForTest.Enabled &&
                                       !dialog.ExportButtonForTest.Enabled &&
                                       dialog.ImportButtonForTest.Enabled &&
                                       dialog.SummaryForTest == "共 0 条书签 / 0 个文件；当前显示 0 条",
                    "书签库窗口：删光最后一条后仍留着空行 / 旧选择 / 可用按钮，或空库摘要不对"))
                return false;

            Log(44, "书签库窗口正常：跨文件列表 / 搜索 / 列头排序保留选择；旧文件和同 ID 不同文件按路径 + ID 定位；跳转只对当前文件；多选删除与相邻幸存选择、失败保留、只读与空库、默认 DPI 布局全部正确");
            return true;
        }
    }
}

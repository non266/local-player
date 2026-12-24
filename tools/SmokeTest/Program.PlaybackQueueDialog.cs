// 1.50.0：下一首队列窗口二期——多选成块移动 / 拖动、批量移除、窗口内撤销 / 重做。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckPlaybackQueueDialog()
        {
            if (!CheckQueueMoveCore()) return false;
            if (!CheckQueueDialogState()) return false;
            if (!CheckQueueDialogHost()) return false;

            Log(6, "下一首队列窗口正常：多选成块移动 / 拖动、批量移除、撤销重做与外部变化失效、"
                   + "路径核对、自然消费后实时清空");
            return true;
        }

        private static bool QueueDialogFail(string message)
        {
            Log(6, "下一首队列窗口：" + message);
            return false;
        }

        private static bool CheckQueueMoveCore()
        {
            var queue = new PlaybackQueue();
            queue.Enqueue("a.mp3");
            queue.Enqueue("b.mp3");
            queue.Enqueue("c.mp3");
            queue.Enqueue("D.MP3");

            if (queue.IndexOf("c.mp3") != 2 || queue.IndexOf("d.mp3") != 3
                || queue.IndexOf("never.mp3") != -1 || queue.IndexOf(string.Empty) != -1)
            {
                return QueueDialogFail("IndexOf 的队序下标或大小写口径不对");
            }

            if (!queue.Move(0, 2) || !queue.Paths.SequenceEqual(new[] { "b.mp3", "c.mp3", "a.mp3", "D.MP3" }))
                return QueueDialogFail("Move 下移到最终下标 2 之后的顺序不对");

            if (!queue.Move(3, 1) || !queue.Paths.SequenceEqual(new[] { "b.mp3", "D.MP3", "c.mp3", "a.mp3" }))
                return QueueDialogFail("Move 上移之后的顺序不对");

            var before = queue.Paths.ToArray();

            if (queue.Move(0, 0) || queue.Move(-1, 1) || queue.Move(0, 4) || queue.Move(9, 0)
                || !queue.Paths.SequenceEqual(before) || queue.Count != 4)
            {
                return QueueDialogFail("Move 的相同 / 越界下标不该改队列");
            }

            if (queue.Dequeue() != "b.mp3" || queue.Paths[0] != "D.MP3")
                return QueueDialogFail("调整顺序之后 Dequeue 没按新的队首");

            // 1.50.0：MoveMany 是块语义，insertBefore 是移动前的边界坐标。
            var bulk = new PlaybackQueue();
            foreach (var path in new[] { "a", "b", "c", "d", "e", "f" }) bulk.Enqueue(path);
            var changes = 0;
            bulk.Changed += (s, e) => changes++;

            var moved = bulk.MoveMany(new[] { 3, 1, 3, -1, 99 }, 5);

            if (!bulk.Paths.SequenceEqual(new[] { "a", "c", "e", "b", "d", "f" })
                || !moved.SequenceEqual(new[] { 3, 4 }) || changes != 1)
            {
                return QueueDialogFail("MoveMany 没按块 / 相对顺序插到移动前的边界前，或没只通知一次（"
                                       + string.Join(",", bulk.Paths) + "；变化 " + changes + " 次）");
            }

            if (bulk.MoveMany(new[] { 0, 1 }, 0).Count != 0
                || bulk.MoveMany(new[] { 0, 1 }, 1).Count != 0
                || bulk.MoveMany(new[] { 0, 1 }, 2).Count != 0
                || bulk.MoveMany(Enumerable.Range(0, bulk.Count), 0).Count != 0
                || bulk.MoveMany(new[] { 2, 4 }, 4).Count != 0
                || bulk.MoveMany(Array.Empty<int>(), 3).Count != 0
                || bulk.MoveMany(new[] { 1 }, -1).Count != 0
                || bulk.MoveMany(new[] { 1 }, bulk.Count + 1).Count != 0
                || changes != 1
                || !bulk.Paths.SequenceEqual(new[] { "a", "c", "e", "b", "d", "f" }))
            {
                return QueueDialogFail("MoveMany 的块内落点 / 全选 / 越界 / 空选择不该改队列或发通知");
            }

            var down = bulk.MoveMany(new[] { 1, 3 }, 5);

            if (!bulk.Paths.SequenceEqual(new[] { "a", "e", "d", "c", "b", "f" })
                || !down.SequenceEqual(new[] { 3, 4 }) || changes != 2)
            {
                return QueueDialogFail("MoveMany 移动非连续选择时没有跨过中间项、保持块内顺序，或新下标不对（"
                                       + string.Join(",", bulk.Paths) + "）");
            }

            var removed = bulk.RemoveMany(new[] { 4, 1, 1, 99, -1 });

            if (removed != 2 || !bulk.Paths.SequenceEqual(new[] { "a", "d", "c", "f" }) || changes != 3)
            {
                return QueueDialogFail("RemoveMany 没一次删完所选 / 去重越界，或通知次数不对（剩 "
                                       + string.Join(",", bulk.Paths) + "；删 " + removed + "；变化 " + changes + "）");
            }

            if (bulk.RemoveMany(new[] { 9, -1 }) != 0 || changes != 3
                || !bulk.Paths.SequenceEqual(new[] { "a", "d", "c", "f" }))
            {
                return QueueDialogFail("RemoveMany 的无效下标不该改队列或发通知");
            }

            // ReplaceAll：非法整次拒绝且不发通知；相同序列接受但不重建；合法恢复只通知一次。
            var restore = new PlaybackQueue();
            foreach (var path in new[] { "a", "b", "c" }) restore.Enqueue(path);
            var restoreChanges = 0;
            restore.Changed += (s, e) => restoreChanges++;

            if (restore.ReplaceAll(null)
                || restore.ReplaceAll(Enumerable.Range(0, PlaybackQueue.Capacity + 1)
                    .Select(i => "f" + i).ToList())
                || restore.ReplaceAll(new[] { "a", "" })
                || restore.ReplaceAll(new[] { "a", "b", "c", "A" })
                || restoreChanges != 0 || restore.Count != 3)
            {
                return QueueDialogFail("ReplaceAll 接受了 null / 空项 / 重复项 / 超上限，或动了队列");
            }

            if (!restore.ReplaceAll(new[] { "a", "b", "c" }) || restoreChanges != 0)
                return QueueDialogFail("ReplaceAll 对相同序列应返回真但不发通知");

            if (!restore.ReplaceAll(new[] { "x", "a" })
                || !restore.Paths.SequenceEqual(new[] { "x", "a" })
                || restoreChanges != 1)
            {
                return QueueDialogFail("ReplaceAll 合法恢复没有原样换入 / 只通知一次");
            }

            if (!restore.ReplaceAll(Array.Empty<string>())
                || restore.Count != 0 || restoreChanges != 2)
            {
                return QueueDialogFail("ReplaceAll 空表没有清空队序 / 通知一次");
            }

            return true;
        }

        /// <summary>
        /// 窗口状态机：多选、整块上移 / 下移 / 拖动、批量移除接手、撤销重做、外部刷新与失配。
        /// 回调用真实的 PlaybackQueue 当后端，窗口仍只提交路径。
        /// </summary>
        private static bool CheckQueueDialogState()
        {
            const string sensitive =
                "https://alice:secret@example.invalid/private/song.mp3?token=topsecret#fragment";
            var unnamedStream = new 播放器.Core.PlaylistItem(sensitive);
            var queueTitle = 播放器.MainForm.QueueEntryTitle(sensitive, unnamedStream);
            var queueLocation = 播放器.MainForm.QueueEntryLocation(sensitive);

            if (queueTitle.Contains("alice", StringComparison.OrdinalIgnoreCase)
                || queueTitle.Contains("secret", StringComparison.OrdinalIgnoreCase)
                || queueTitle.Contains("token", StringComparison.OrdinalIgnoreCase)
                || queueLocation.Contains("secret", StringComparison.OrdinalIgnoreCase)
                || queueLocation.Contains("topsecret", StringComparison.OrdinalIgnoreCase)
                || !queueTitle.Contains("example.invalid", StringComparison.OrdinalIgnoreCase))
            {
                return QueueDialogFail("未命名网络地址的队列标题 / 位置会露出账号或查询参数");
            }

            var namedStream = new 播放器.Core.PlaylistItem(sensitive, "显示名", "歌手");

            if (播放器.MainForm.QueueEntryTitle(sensitive, namedStream) != "显示名 - 歌手"
                || 播放器.MainForm.QueueEntryLocation(sensitive).Contains("topsecret", StringComparison.Ordinal))
            {
                return QueueDialogFail("有标题的网络条目没有优先用标题 / 歌手，或位置没脱敏");
            }

            var queue = new PlaybackQueue();
            foreach (var path in new[] { "q-a.mp3", "q-b.mp3", "q-c.mp3", "q-d.mp3" })
                queue.Enqueue(path);

            var changes = 0;
            queue.Changed += (s, e) => changes++;
            var refreshTitles = false;
            var removed = 0;
            播放器.Ui.PlaybackQueueDialog? dialog = null;

            var titleNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["q-a.mp3"] = "标题甲",
                ["q-b.mp3"] = "标题乙",
                ["q-c.mp3"] = "标题丙",
                ["q-d.mp3"] = "标题丁",
                ["q-e.mp3"] = "标题戊",
                ["q-f.mp3"] = "标题己"
            };

            List<播放器.Ui.PlaybackQueueRow> Snapshot() => queue.Paths
                .Select(path => new 播放器.Ui.PlaybackQueueRow(
                    path,
                    (refreshTitles ? "新" : "") + (titleNames.TryGetValue(path, out var title) ? title : path),
                    @"C:\music\" + path))
                .ToList();

            void Refresh() => dialog!.RefreshRows(Snapshot());

            bool RemoveMany(IReadOnlyList<string> paths)
            {
                var indices = new List<int>();
                foreach (var path in paths)
                {
                    var index = queue.IndexOf(path);
                    if (index >= 0) indices.Add(index);
                }

                var count = queue.RemoveMany(indices);
                if (count == 0) return false;
                removed += count;
                Refresh();
                return true;
            }

            bool MoveBy(IReadOnlyList<string> paths, int delta)
            {
                if (delta != -1 && delta != 1) return false;
                var indices = new List<int>();
                foreach (var path in paths)
                {
                    var index = queue.IndexOf(path);
                    if (index >= 0) indices.Add(index);
                }

                indices.Sort();
                if (indices.Count == 0) return false;
                var boundary = delta == -1 ? indices[0] - 1 : indices[^1] + 2;
                if (boundary < 0 || boundary > queue.Count) return false;

                var moved = queue.MoveMany(indices, boundary);
                if (moved.Count == 0) return false;
                Refresh();
                return true;
            }

            bool MoveBefore(IReadOnlyList<string> paths, string? beforePath)
            {
                var indices = new List<int>();
                foreach (var path in paths)
                {
                    var index = queue.IndexOf(path);
                    if (index >= 0) indices.Add(index);
                }

                indices.Sort();
                var boundary = beforePath == null ? queue.Count : queue.IndexOf(beforePath);
                if (indices.Count == 0 || boundary < 0) return false;

                var moved = queue.MoveMany(indices, boundary);
                if (moved.Count == 0) return false;
                Refresh();
                return true;
            }

            bool Clear()
            {
                if (queue.Count == 0) return false;
                queue.Clear();
                Refresh();
                return true;
            }

            bool Restore(IReadOnlyList<string> expected, IReadOnlyList<string> target)
            {
                if (!播放器.Ui.PlaybackQueueDialog.PathsEqual(queue.Paths, expected)
                    || !queue.ReplaceAll(target))
                {
                    Refresh();
                    return false;
                }

                Refresh();
                return true;
            }

            dialog = new 播放器.Ui.PlaybackQueueDialog(
                Snapshot(), RemoveMany, MoveBy, MoveBefore, Clear, Restore);
            dialog.Show();
            PumpMessages(150);

            try
            {
                var list = dialog.ListForTest;

                if (list.Items.Count != 4
                    || !list.MultiSelect
                    || list.Items[0].SubItems[1].Text != "标题甲"
                    || list.Items[3].SubItems[1].Text != "标题丁"
                    || dialog.SummaryForTest != "共 4 / 20 条 · 已选 0 条 · 队首 → 队尾"
                    || !dialog.HintForTest.Contains("会话快照", StringComparison.Ordinal)
                    || dialog.HintForTest.Contains("关闭程序后会清空", StringComparison.Ordinal))
                {
                    return QueueDialogFail("初始行序 / 多选开关 / 计数 / 会话口径提示不对");
                }

                if (dialog.SelectedPathsForTest.Count != 0
                    || dialog.UpButtonForTest.Enabled
                    || dialog.DownButtonForTest.Enabled
                    || dialog.RemoveButtonForTest.Enabled
                    || dialog.UndoButtonForTest.Enabled
                    || dialog.RedoButtonForTest.Enabled
                    || !dialog.ClearButtonForTest.Enabled)
                {
                    return QueueDialogFail("无选中 / 无历史时的按钮启用矩阵不对");
                }

                // 非连续多选 [b, d] 上移：当成块插到最前，块内顺序不变，空隙收起。
                dialog.SelectRowsForTest(1, 3);

                if (!dialog.SelectedPathsForTest.SequenceEqual(new[] { "q-b.mp3", "q-d.mp3" })
                    || !dialog.UpButtonForTest.Enabled || dialog.DownButtonForTest.Enabled
                    || !dialog.RemoveButtonForTest.Enabled)
                {
                    return QueueDialogFail("多选 [b, d] 的选中路径或按钮启用状态不对");
                }

                changes = 0;
                dialog.UpButtonForTest.PerformClick();
                PumpMessages(40);

                if (changes != 1
                    || !queue.Paths.SequenceEqual(new[] { "q-b.mp3", "q-d.mp3", "q-a.mp3", "q-c.mp3" })
                    || !dialog.SelectedPathsForTest.SequenceEqual(new[] { "q-b.mp3", "q-d.mp3" })
                    || dialog.UpButtonForTest.Enabled || !dialog.DownButtonForTest.Enabled
                    || dialog.UndoDepthForTest != 1 || dialog.RedoDepthForTest != 0
                    || dialog.SummaryForTest != "共 4 / 20 条 · 已选 2 条 · 队首 → 队尾")
                {
                    return QueueDialogFail("多选上移没有成块移动 / 选择跟路径 / 只发一次通知 / 记一步历史（"
                                           + string.Join(",", queue.Paths) + "；变化 " + changes + " 次）");
                }

                changes = 0;
                dialog.UndoButtonForTest.PerformClick();
                PumpMessages(40);

                if (changes != 1 || !queue.Paths.SequenceEqual(new[] { "q-a.mp3", "q-b.mp3", "q-c.mp3", "q-d.mp3" })
                    || !dialog.SelectedPathsForTest.SequenceEqual(new[] { "q-b.mp3", "q-d.mp3" })
                    || dialog.UndoDepthForTest != 0 || dialog.RedoDepthForTest != 1
                    || dialog.UndoButtonForTest.Enabled || !dialog.RedoButtonForTest.Enabled)
                {
                    return QueueDialogFail("撤销多选上移没有还原队序 / 选项 / 按钮，或通知次数不对");
                }

                changes = 0;
                if (!dialog.ProcessShortcutForTest(Keys.Control | Keys.Y))
                {
                    return QueueDialogFail("窗口没有消费 Ctrl+Y");
                }

                PumpMessages(40);

                if (changes != 1
                    || !queue.Paths.SequenceEqual(new[] { "q-b.mp3", "q-d.mp3", "q-a.mp3", "q-c.mp3" })
                    || !dialog.SelectedPathsForTest.SequenceEqual(new[] { "q-b.mp3", "q-d.mp3" })
                    || dialog.UndoDepthForTest != 1 || dialog.RedoDepthForTest != 0)
                {
                    return QueueDialogFail("重做多选上移没有回到新队序 / 选项");
                }

                // 只换同路径的标题：不是队列变化，不能清掉历史或丢掉选中。
                refreshTitles = true;
                dialog.RefreshRows(Snapshot());
                PumpMessages(40);

                if (!dialog.ListForTest.Items[0].SubItems[1].Text.StartsWith("新标题乙", StringComparison.Ordinal)
                    || dialog.UndoDepthForTest != 1
                    || !dialog.SelectedPathsForTest.SequenceEqual(new[] { "q-b.mp3", "q-d.mp3" }))
                {
                    return QueueDialogFail("标题刷新被当成队列变化、清了历史或丢了选择");
                }

                // 落点还在选中块首尾范围里：不改队列，不记一步，不弄丢已有撤销。
                dialog.SelectRowsForTest(0, 1);
                changes = 0;

                if (dialog.MoveSelectedBlockToForTest(1, true) || changes != 0
                    || dialog.UndoDepthForTest != 1
                    || !queue.Paths.SequenceEqual(new[] { "q-b.mp3", "q-d.mp3", "q-a.mp3", "q-c.mp3" }))
                {
                    return QueueDialogFail("拖回选中块内部不是 no-op，或清掉了历史");
                }

                // 拖动在最后一条之后：整块 b,d 挪到 c 后面 -> a,c,b,d。
                changes = 0;

                if (!dialog.MoveSelectedBlockToForTest(3, true) || changes != 1
                    || !queue.Paths.SequenceEqual(new[] { "q-a.mp3", "q-c.mp3", "q-b.mp3", "q-d.mp3" })
                    || !dialog.SelectedPathsForTest.SequenceEqual(new[] { "q-b.mp3", "q-d.mp3" })
                    || dialog.UndoDepthForTest != 2)
                {
                    return QueueDialogFail("拖动整块换位没有跨过未选项 / 保持块内顺序 / 记历史（"
                                           + string.Join(",", queue.Paths) + "）");
                }

                // Ctrl+Z 由窗口消费，撤销队列拖动；随后用按钮重做。
                changes = 0;

                if (!dialog.ProcessShortcutForTest(Keys.Control | Keys.Z) || changes != 1
                    || !queue.Paths.SequenceEqual(new[] { "q-b.mp3", "q-d.mp3", "q-a.mp3", "q-c.mp3" })
                    || dialog.UndoDepthForTest != 1 || dialog.RedoDepthForTest != 1
                    || !dialog.SelectedPathsForTest.SequenceEqual(new[] { "q-b.mp3", "q-d.mp3" }))
                {
                    return QueueDialogFail("窗口 Ctrl+Z 没撤销队列拖动 / 选择不对");
                }

                dialog.RedoButtonForTest.PerformClick();
                PumpMessages(40);

                if (!queue.Paths.SequenceEqual(new[] { "q-a.mp3", "q-c.mp3", "q-b.mp3", "q-d.mp3" })
                    || dialog.UndoDepthForTest != 2 || dialog.RedoDepthForTest != 0)
                {
                    return QueueDialogFail("按钮重做拖动没有恢复队序");
                }

                // 批量移除非连续的 c,b；选择交给最大被删位置之后的第一条幸存项 d。
                changes = 0;
                removed = 0;
                dialog.SelectRowsForTest(1, 2);
                dialog.RemoveButtonForTest.PerformClick();
                PumpMessages(40);

                if (changes != 1 || removed != 2
                    || !queue.Paths.SequenceEqual(new[] { "q-a.mp3", "q-d.mp3" })
                    || !dialog.SelectedPathsForTest.SequenceEqual(new[] { "q-d.mp3" })
                    || dialog.UndoDepthForTest != 3)
                {
                    return QueueDialogFail("批量移除没有一次删掉所选 / 接手选择不对（"
                                           + string.Join(",", queue.Paths) + "；删 " + removed + "；选 "
                                           + string.Join(",", dialog.SelectedPathsForTest) + "）");
                }

                changes = 0;
                dialog.UndoButtonForTest.PerformClick();
                PumpMessages(40);

                if (changes != 1
                    || !queue.Paths.SequenceEqual(new[] { "q-a.mp3", "q-c.mp3", "q-b.mp3", "q-d.mp3" })
                    || !dialog.SelectedPathsForTest.SequenceEqual(new[] { "q-c.mp3", "q-b.mp3" })
                    || dialog.UndoDepthForTest != 2 || dialog.RedoDepthForTest != 1)
                {
                    return QueueDialogFail("撤销批量移除没有还原队序并把恢复的受影响路径选上");
                }

                dialog.RedoButtonForTest.PerformClick();
                PumpMessages(40);

                if (!queue.Paths.SequenceEqual(new[] { "q-a.mp3", "q-d.mp3" })
                    || dialog.SelectedPathsForTest.Count != 0
                    || dialog.UndoDepthForTest != 3 || dialog.RedoDepthForTest != 0)
                {
                    return QueueDialogFail("重做批量移除没有再次去掉条目 / 不存在的路径仍被选中");
                }

                // 清空后空状态仍可撤销；撤销清空把恢复条目全选，重做清空没有选择。
                changes = 0;
                dialog.ClearButtonForTest.PerformClick();
                PumpMessages(40);

                if (changes != 1 || queue.Count != 0 || dialog.RowsForTest.Count != 0
                    || !dialog.EmptyVisibleForTest || dialog.ClearButtonForTest.Enabled
                    || dialog.UndoDepthForTest != 4 || !dialog.UndoButtonForTest.Enabled
                    || dialog.SelectedPathsForTest.Count != 0)
                {
                    return QueueDialogFail("清空没有进入空状态，或空状态时撤销按钮不可用");
                }

                changes = 0;
                dialog.UndoButtonForTest.PerformClick();
                PumpMessages(40);

                if (changes != 1 || !queue.Paths.SequenceEqual(new[] { "q-a.mp3", "q-d.mp3" })
                    || dialog.EmptyVisibleForTest
                    || !dialog.SelectedPathsForTest.SequenceEqual(new[] { "q-a.mp3", "q-d.mp3" })
                    || dialog.UpButtonForTest.Enabled || dialog.DownButtonForTest.Enabled
                    || dialog.UndoDepthForTest != 3 || dialog.RedoDepthForTest != 1)
                {
                    return QueueDialogFail("撤销清空没有恢复队序 / 全选恢复项 / 还原历史");
                }

                dialog.RedoButtonForTest.PerformClick();
                PumpMessages(40);

                if (queue.Count != 0 || dialog.RowsForTest.Count != 0
                    || !dialog.EmptyVisibleForTest || dialog.SelectedPathsForTest.Count != 0)
                {
                    return QueueDialogFail("重做清空没有再次清空 / 选项不为空");
                }

                dialog.UndoButtonForTest.PerformClick();
                PumpMessages(40);

                // 外部入队：窗口刷新时必须清掉既有历史（不能拿旧快照覆盖外部队列）。
                dialog.ClearSelectionForTest();
                queue.Enqueue("q-e.mp3");
                Refresh();
                PumpMessages(40);

                if (!queue.Paths.SequenceEqual(new[] { "q-a.mp3", "q-d.mp3", "q-e.mp3" })
                    || !dialog.RowsForTest.Select(row => row.Path)
                        .SequenceEqual(new[] { "q-a.mp3", "q-d.mp3", "q-e.mp3" })
                    || dialog.UndoDepthForTest != 0 || dialog.RedoDepthForTest != 0
                    || dialog.UndoButtonForTest.Enabled || dialog.RedoButtonForTest.Enabled)
                {
                    return QueueDialogFail("外部入队刷新后没有清掉撤销 / 重做历史");
                }

                // 伪造“窗口没收到外部刷新”：模型先被自然出队，再按窗口旧状态撤销。
                // 回调里的当前队序核对必须拒绝，不能把已播出的 d 复活。
                dialog.SelectRowForTest(0);
                dialog.DownButtonForTest.PerformClick();
                PumpMessages(40);

                if (dialog.UndoDepthForTest != 1
                    || !queue.Paths.SequenceEqual(new[] { "q-d.mp3", "q-a.mp3", "q-e.mp3" }))
                {
                    return QueueDialogFail("失配测试前置：单条下移没有记历史");
                }

                if (queue.Dequeue() != "q-d.mp3") return QueueDialogFail("失配测试前置：出队失败");

                changes = 0;
                dialog.UndoButtonForTest.PerformClick();
                PumpMessages(40);

                if (changes != 0
                    || !queue.Paths.SequenceEqual(new[] { "q-a.mp3", "q-e.mp3" })
                    || dialog.RowsForTest.Count != 2
                    || dialog.UndoDepthForTest != 0 || dialog.RedoDepthForTest != 0)
                {
                    return QueueDialogFail("当前队序已变时撤销仍覆盖了外部队列 / 复活了已出队条目");
                }

                // 深度上限 8 步；超出的最旧一步丢掉。
                for (var i = 0; i < 10; i++)
                {
                    dialog.SelectRowForTest(0);
                    dialog.DownButtonForTest.PerformClick();
                    PumpMessages(10);
                }

                if (dialog.UndoDepthForTest != 8)
                {
                    return QueueDialogFail("撤销栈没有限制在 8 步（现在 " + dialog.UndoDepthForTest + " 步）");
                }

                // 撤销一步出现重做；新的编辑必须清掉重做。两次换位又让状态回到 [a, e]。
                dialog.UndoButtonForTest.PerformClick();
                PumpMessages(40);

                if (dialog.RedoDepthForTest != 1)
                {
                    return QueueDialogFail("撤销后没有生成重做历史");
                }

                dialog.SelectRowForTest(0);
                dialog.DownButtonForTest.PerformClick();
                PumpMessages(40);

                if (dialog.RedoDepthForTest != 0
                    || !queue.Paths.SequenceEqual(new[] { "q-a.mp3", "q-e.mp3" }))
                {
                    return QueueDialogFail("新的队列编辑没有清掉重做 / 队序不对");
                }

                // 外部移除选中路径后选择必须清掉，不能留着旧路径操作。
                dialog.SelectRowForTest(0);
                var vanished = dialog.SelectedPathsForTest[0];
                queue.Remove(vanished);
                Refresh();
                PumpMessages(30);

                if (dialog.SelectedPathsForTest.Count != 0
                    || dialog.UndoDepthForTest != 0
                    || !queue.Paths.SequenceEqual(new[] { "q-a.mp3", "q-e.mp3" }.Where(
                        path => !string.Equals(path, vanished, StringComparison.OrdinalIgnoreCase))))
                {
                    return QueueDialogFail("外部移除选中路径后选择没有清掉或历史没失效");
                }

                // 已经空历史时按 Ctrl+Z 仍要由窗口消费（不落到播放列表的撤销）。
                if (!dialog.ProcessShortcutForTest(Keys.Control | Keys.Z))
                {
                    return QueueDialogFail("无历史时窗口没有消费 Ctrl+Z");
                }

                return true;
            }
            finally
            {
                dialog.Close();
                PumpMessages(100);
            }
        }

        /// <summary>真实主窗体：多选、撤销重做、窗口键不穿透、路径替换失效、自然播完与标记同步。</summary>
        private static bool CheckQueueDialogHost()
        {
            var first = Path.Combine(AppContext.BaseDirectory, "queue-view-a.wav");
            var second = Path.Combine(AppContext.BaseDirectory, "queue-view-b.wav");
            var third = Path.Combine(AppContext.BaseDirectory, "queue-view-c.wav");

            WriteWav(first, seconds: 3, frequency: 410);
            WriteWav(second, seconds: 3, frequency: 450);
            WriteWav(third, seconds: 3, frequency: 490);

            try
            {
                using var form = new 播放器.MainForm(new[] { first, second, third });
                form.Show();
                PumpMessages(450);
                form.Engine.Pause();

                var list = Find(form, "listViewPlaylist") as ListView;
                var playNext = MenuItem(list?.ContextMenuStrip, "cmsPlayNext");
                var play = FindTopMenuItem(form, "播放");

                if (list == null || playNext == null || form.MenuViewQueue == null
                    || form.CmsViewQueue == null
                    || play == null
                    || form.MenuViewQueue.Text != "查看下一首队列…"
                    || form.CmsViewQueue.Text != "查看下一首队列…")
                {
                    return QueueDialogFail("主窗体没有在「播放」与列表右键两处加「查看下一首队列…」");
                }

                if (!form.MenuViewQueue.Enabled || !form.CmsViewQueue.Enabled
                    || !play.DropDownItems.Contains(form.MenuViewQueue)
                    || !list.ContextMenuStrip!.Items.Contains(form.CmsViewQueue))
                {
                    return QueueDialogFail("队列窗口入口不在菜单里或空队列时不可打开");
                }

                // 列表第 3 项先入队，再把第 2 项排到后面；真实队序 [C, B]。
                SelectRows(list, 2);
                playNext.PerformClick();
                PumpMessages(100);
                SelectRows(list, 1);
                playNext.PerformClick();
                PumpMessages(100);

                if (!form.Queue.Paths.SequenceEqual(new[] { third, second }))
                    return QueueDialogFail("测试前置：队列没有按预期放入 [C, B]");

                var dialog = form.OpenPlaybackQueueDialogForTest();
                PumpMessages(150);

                try
                {
                    if (!ReferenceEquals(form.QueueDialogForTest, dialog)
                        || dialog.RowsForTest.Count != 2
                        || dialog.RowsForTest[0].Path != third
                        || dialog.RowsForTest[1].Path != second)
                    {
                        return QueueDialogFail("打开的窗口没有按真实队序列出 C → B");
                    }

                    dialog.SelectRowsForTest(0, 1);

                    if (dialog.UpButtonForTest.Enabled || dialog.DownButtonForTest.Enabled
                        || !dialog.RemoveButtonForTest.Enabled)
                    {
                        return QueueDialogFail("真实主窗体里多选全部时上下移动没有同时禁用");
                    }

                    // 把 B 上移到 C 前面；窗口和模型都应是 [B, C]，选中 B 还保留。
                    dialog.SelectRowForTest(1);
                    dialog.UpButtonForTest.PerformClick();
                    PumpMessages(100);

                    if (!form.Queue.Paths.SequenceEqual(new[] { second, third })
                        || dialog.RowsForTest.Count != 2
                        || dialog.RowsForTest[0].Path != second
                        || !dialog.SelectedPathsForTest.SequenceEqual(new[] { second })
                        || dialog.UndoDepthForTest != 1)
                    {
                        return QueueDialogFail("窗口上移没有改到主窗体的真实队列 / 选中没跟住 / 没记历史");
                    }

                    dialog.UndoButtonForTest.PerformClick();
                    PumpMessages(100);

                    if (!form.Queue.Paths.SequenceEqual(new[] { third, second })
                        || !dialog.SelectedPathsForTest.SequenceEqual(new[] { second })
                        || dialog.UndoDepthForTest != 0 || dialog.RedoDepthForTest != 1)
                    {
                        return QueueDialogFail("主窗体队列没有撤销回 [C, B]，或选择 / 历史不对");
                    }

                    dialog.RedoButtonForTest.PerformClick();
                    PumpMessages(100);

                    if (!form.Queue.Paths.SequenceEqual(new[] { second, third })
                        || dialog.UndoDepthForTest != 1 || dialog.RedoDepthForTest != 0)
                    {
                        return QueueDialogFail("主窗体队列没有重做回 [B, C]");
                    }

                    // 真实主窗体的批量移除：全选两条 -> 空 -> 撤销恢复并全选；整批只走一次模型出口。
                    dialog.SelectRowsForTest(0, 1);
                    dialog.RemoveButtonForTest.PerformClick();
                    PumpMessages(100);

                    if (form.Queue.Count != 0 || dialog.RowsForTest.Count != 0
                        || !dialog.EmptyVisibleForTest || !dialog.UndoButtonForTest.Enabled)
                    {
                        return QueueDialogFail("主窗体全选批量移除没有一次清空，或空状态时不可撤销");
                    }

                    dialog.UndoButtonForTest.PerformClick();
                    PumpMessages(100);

                    if (!form.Queue.Paths.SequenceEqual(new[] { second, third })
                        || !dialog.SelectedPathsForTest.SequenceEqual(new[] { second, third })
                        || !form.MenuPlayNext!.Text.Contains("2 项", StringComparison.Ordinal))
                    {
                        return QueueDialogFail("主窗体撤销批量移除没有恢复真实队列 / 全选 / 菜单计数");
                    }

                    // 协调器换掉选中路径（重新定位）→ 打开着的窗口刷新；旧路径的选择与历史清掉。
                    dialog.SelectRowForTest(0);
                    var replaced = Path.Combine(AppContext.BaseDirectory, "queue-view-replaced.wav");
                    form.Playback.ReplaceQueuedPaths(new Dictionary<string, string>
                    {
                        [second] = replaced
                    });
                    PumpMessages(100);

                    if (!form.Queue.Paths.SequenceEqual(new[] { replaced, third })
                        || dialog.RowsForTest[0].Path != replaced
                        || dialog.SelectedPathsForTest.Count != 0
                        || dialog.UndoDepthForTest != 0 || dialog.RedoDepthForTest != 0
                        || dialog.UpButtonForTest.Enabled
                        || dialog.DownButtonForTest.Enabled
                        || dialog.RemoveButtonForTest.Enabled)
                    {
                        return QueueDialogFail("队列路径被换掉后窗口没刷新，或旧选择 / 历史没清掉");
                    }

                    form.Playback.ReplaceQueuedPaths(new Dictionary<string, string>
                    {
                        [replaced] = second
                    });
                    PumpMessages(100);

                    if (!form.Queue.Paths.SequenceEqual(new[] { second, third })
                        || dialog.RowsForTest[0].Path != second
                        || dialog.SelectedPathsForTest.Count != 0)
                    {
                        return QueueDialogFail("路径换回后窗口没有刷新，或清掉的选择又冒出来了");
                    }

                    // 队列没有历史时，窗口的 Ctrl+Z 也不能穿透成播放列表撤销。
                    var playlistBefore = form.Playlist.GetPaths().ToArray();
                    SelectRows(list, 0);
                    form.ReorderPlaylistForTest(2);
                    PumpMessages(150);

                    if (!form.CanUndoPlaylistEditForTest || !form.CanReorderPlaylistForTest(out _))
                    {
                        return QueueDialogFail("测试前置：没有建立播放列表撤销历史");
                    }

                    var playlistMoved = form.Playlist.GetPaths().ToArray();
                    var playlistDepth = form.PlaylistUndoDepthForTest;

                    if (!dialog.ProcessShortcutForTest(Keys.Control | Keys.Z))
                    {
                        return QueueDialogFail("队列无历史时窗口没有消费 Ctrl+Z");
                    }

                    PumpMessages(100);

                    if (form.PlaylistUndoDepthForTest != playlistDepth
                        || !form.Playlist.GetPaths().SequenceEqual(playlistMoved, StringComparer.OrdinalIgnoreCase))
                    {
                        return QueueDialogFail("队列窗口的 Ctrl+Z 穿透撤销了播放列表");
                    }

                    form.HandlePlaylistKeyForTest(Keys.Z, control: true);
                    PumpMessages(150);

                    if (!form.Playlist.GetPaths().SequenceEqual(playlistBefore, StringComparer.OrdinalIgnoreCase)
                        || form.CanUndoPlaylistEditForTest)
                    {
                        return QueueDialogFail("清理播放列表撤销历史失败");
                    }

                    // 窗口还按旧队序记着撤销时，外部队列已经被自然出队：
                    // 主窗体的当前队序核对必须拒绝撤销，不能把已播出的条目复活。
                    dialog.SelectRowForTest(0);
                    dialog.DownButtonForTest.PerformClick();
                    PumpMessages(100);

                    if (!form.Queue.Paths.SequenceEqual(new[] { third, second })
                        || dialog.UndoDepthForTest != 1)
                    {
                        return QueueDialogFail("失配前置：真实队列没有换位 / 记下撤销");
                    }

                    if (!string.Equals(form.Queue.Dequeue(), third, StringComparison.OrdinalIgnoreCase))
                    {
                        return QueueDialogFail("失配前置：直接出队失败");
                    }

                    // 不手动刷新窗口：让窗口拿过期的 after 去请求撤销，主窗体必须核对并拒绝。
                    dialog.UndoButtonForTest.PerformClick();
                    PumpMessages(100);

                    if (!form.Queue.Paths.SequenceEqual(new[] { second })
                        || dialog.RowsForTest.Count != 1
                        || dialog.RowsForTest[0].Path != second
                        || dialog.UndoDepthForTest != 0 || dialog.RedoDepthForTest != 0)
                    {
                        return QueueDialogFail("主窗体没有挡住已被外部出队改变的队列撤销 / 复活了已播条目");
                    }

                    SelectRows(list, 2);
                    playNext.PerformClick();
                    PumpMessages(100);

                    if (!form.Queue.Paths.SequenceEqual(new[] { second, third })
                        || dialog.RowsForTest.Count != 2)
                    {
                        return QueueDialogFail("失配测试后没有恢复 [B, C] 队列前置");
                    }

                    // 移除 C：只剩 B，选择回到上一条 B；▶ 标记与菜单计数立即同步。
                    dialog.SelectRowForTest(1);
                    dialog.RemoveButtonForTest.PerformClick();
                    PumpMessages(100);

                    if (!form.Queue.Paths.SequenceEqual(new[] { second })
                        || dialog.RowsForTest.Count != 1
                        || dialog.SelectedPathForTest != second
                        || !form.MenuPlayNext!.Text.Contains("1 项", StringComparison.Ordinal)
                        || !list.Items[1].SubItems[1].Text.StartsWith("▶ ", StringComparison.Ordinal)
                        || list.Items[0].SubItems[1].Text.StartsWith("▶ ", StringComparison.Ordinal)
                        || list.Items[2].SubItems[1].Text.StartsWith("▶ ", StringComparison.Ordinal))
                    {
                        return QueueDialogFail("窗口移除后队列 / 菜单计数 / 列表 ▶ 标记没一起更新");
                    }

                    // 自然播完第一首：协调器取走 B，QueueChanged → 打开着的窗口应立刻变空，历史清掉。
                    form.Engine.Play();
                    if (!PumpUntil(() => !string.Equals(
                                        form.Engine.CurrentPath, first, StringComparison.OrdinalIgnoreCase), 12000))
                    {
                        return QueueDialogFail("自然播完第一首后没有接着播队列里的 B");
                    }

                    if (!string.Equals(form.Engine.CurrentPath, second, StringComparison.OrdinalIgnoreCase)
                        || form.Queue.Count != 0
                        || dialog.RowsForTest.Count != 0
                        || !dialog.EmptyVisibleForTest
                        || dialog.SelectedPathForTest != null
                        || dialog.UndoDepthForTest != 0 || dialog.RedoDepthForTest != 0)
                    {
                        return QueueDialogFail("队列被自然消费后窗口没有实时清空 / 历史没清 / 清错了路径");
                    }

                    return true;
                }
                finally
                {
                    dialog.CloseButtonForTest.PerformClick();
                    PumpMessages(100);
                }
            }
            finally
            {
                TryDelete(first);
                TryDelete(second);
                TryDelete(third);
            }
        }
    }
}

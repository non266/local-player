// 1.47.0：下一首队列窗口——按真实队序列出、单条上移 / 下移 / 移除 / 清空、外部变化实时刷新。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckPlaybackQueueDialog()
        {
            if (!CheckQueueMoveCore()) return false;
            if (!CheckQueueDialogState()) return false;
            if (!CheckQueueDialogHost()) return false;

            Log(6, "下一首队列窗口正常：按队序列出、上移下移移除清空、路径核对、外部消费后实时清空");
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

            return true;
        }

        /// <summary>窗口本身：按钮启用矩阵、选择跟路径、移除后的选择、清空 / 空状态与外部刷新。</summary>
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

            var state = new List<播放器.Ui.PlaybackQueueRow>
            {
                new("q-a.mp3", "标题甲", "C:\\music\\q-a.mp3"),
                new("q-b.mp3", "标题乙", "C:\\music\\q-b.mp3"),
                new("q-c.mp3", "标题丙", "C:\\music\\q-c.mp3")
            };

            var removed = new List<string>();
            var moves = 0;
            var clears = 0;
            播放器.Ui.PlaybackQueueDialog? dialog = null;

            void Refresh() => dialog!.RefreshRows(state.ToList());

            dialog = new 播放器.Ui.PlaybackQueueDialog(
                state.ToList(),
                path =>
                {
                    removed.Add(path);
                    state.RemoveAll(row => string.Equals(row.Path, path, StringComparison.OrdinalIgnoreCase));
                    Refresh();
                },
                (path, delta) =>
                {
                    moves++;
                    var index = state.FindIndex(row =>
                        string.Equals(row.Path, path, StringComparison.OrdinalIgnoreCase));
                    var target = index + delta;
                    if (index < 0 || target < 0 || target >= state.Count) return;
                    var row = state[index];
                    state.RemoveAt(index);
                    state.Insert(target, row);
                    Refresh();
                },
                () =>
                {
                    clears++;
                    state.Clear();
                    Refresh();
                });

            dialog.Show();
            PumpMessages(150);

            try
            {
                var list = dialog.ListForTest;

                if (list.Items.Count != 3
                    || list.Items[0].SubItems[1].Text != "标题甲"
                    || list.Items[1].SubItems[1].Text != "标题乙"
                    || list.Items[2].SubItems[1].Text != "标题丙"
                    || list.Items[0].SubItems[0].Text != "1"
                    || list.Items[2].SubItems[0].Text != "3"
                    || dialog.SummaryForTest != "共 3 / 20 条 · 队首 → 队尾")
                {
                    return QueueDialogFail("初始行序 / 标题 / 序号 / 计数不对");
                }

                if (dialog.SelectedPathForTest != null
                    || dialog.UpButtonForTest.Enabled
                    || dialog.DownButtonForTest.Enabled
                    || dialog.RemoveButtonForTest.Enabled
                    || !dialog.ClearButtonForTest.Enabled)
                {
                    return QueueDialogFail("无选中时的按钮启用矩阵不对");
                }

                dialog.SelectRowForTest(0);

                if (dialog.SelectedPathForTest != "q-a.mp3"
                    || dialog.UpButtonForTest.Enabled
                    || !dialog.DownButtonForTest.Enabled
                    || !dialog.RemoveButtonForTest.Enabled)
                {
                    return QueueDialogFail("选队首时上移 / 下移 / 移除的启用状态不对");
                }

                dialog.UpButtonForTest.PerformClick();
                PumpMessages(50);

                if (moves != 0) return QueueDialogFail("队首的上移按钮点得动");

                dialog.DownButtonForTest.PerformClick();
                PumpMessages(80);

                if (moves != 1 || !state.Select(row => row.Path).SequenceEqual(
                        new[] { "q-b.mp3", "q-a.mp3", "q-c.mp3" })
                    || dialog.SelectedPathForTest != "q-a.mp3"
                    || list.Items[1].SubItems[1].Text != "标题甲")
                {
                    return QueueDialogFail("下移没有换相邻两位，或选中没跟着同一条路径");
                }

                dialog.UpButtonForTest.PerformClick();
                PumpMessages(80);
                dialog.SelectRowForTest(1);
                dialog.RemoveButtonForTest.PerformClick();
                PumpMessages(80);

                if (!removed.SequenceEqual(new[] { "q-b.mp3" })
                    || !state.Select(row => row.Path).SequenceEqual(new[] { "q-a.mp3", "q-c.mp3" })
                    || dialog.SelectedPathForTest != "q-c.mp3"
                    || list.Items.Count != 2)
                {
                    return QueueDialogFail("移除后没有选原位置的下一条，或删错了路径");
                }

                // 再移除最后一条：没有下一条，选择交给前一条。
                dialog.SelectRowForTest(1);
                dialog.RemoveButtonForTest.PerformClick();
                PumpMessages(80);

                if (dialog.SelectedPathForTest != "q-a.mp3"
                    || !state.Select(row => row.Path).SequenceEqual(new[] { "q-a.mp3" }))
                {
                    return QueueDialogFail("移除最后一条之后没有选前一条");
                }

                // 外部把选中的路径换掉（不是窗口自己移除）：选择必须清掉，不能留着旧路径操作。
                state[0] = new 播放器.Ui.PlaybackQueueRow("q-new.mp3", "新标题", "C:\\music\\q-new.mp3");
                dialog.RefreshRows(state.ToList());
                PumpMessages(50);

                if (dialog.SelectedPathForTest != null
                    || dialog.RemoveButtonForTest.Enabled
                    || !list.Items[0].SubItems[1].Text.Contains("新标题", StringComparison.Ordinal))
                {
                    return QueueDialogFail("外部换掉选中路径后选择没有清掉（或窗口没刷新）");
                }

                dialog.SelectRowForTest(0);
                dialog.RemoveButtonForTest.PerformClick();
                PumpMessages(80);

                if (state.Count != 0 || dialog.RowsForTest.Count != 0
                    || !dialog.EmptyVisibleForTest
                    || dialog.ClearButtonForTest.Enabled
                    || dialog.SelectedPathForTest != null)
                {
                    return QueueDialogFail("移除最后一条后没有进入空状态 / 按钮仍可点");
                }

                // 外部再加两条（窗口没关）：出现空状态回来、计数更新。
                state.Add(new 播放器.Ui.PlaybackQueueRow("q-e.mp3", "标题戊", "C:\\music\\q-e.mp3"));
                state.Add(new 播放器.Ui.PlaybackQueueRow("q-f.mp3", "标题己", "C:\\music\\q-f.mp3"));
                dialog.RefreshRows(state.ToList());
                PumpMessages(50);

                if (dialog.RowsForTest.Count != 2 || dialog.SummaryForTest != "共 2 / 20 条 · 队首 → 队尾"
                    || dialog.EmptyVisibleForTest || !dialog.ClearButtonForTest.Enabled)
                {
                    return QueueDialogFail("窗口开时外部加入队列没有回到可操作状态");
                }

                dialog.ClearButtonForTest.PerformClick();
                PumpMessages(80);

                if (clears != 1 || state.Count != 0 || dialog.RowsForTest.Count != 0
                    || !dialog.EmptyVisibleForTest || dialog.ClearButtonForTest.Enabled)
                {
                    return QueueDialogFail("清空队列没有清掉全部条目 / 没进入空状态");
                }

                return true;
            }
            finally
            {
                dialog.Close();
                PumpMessages(100);
            }
        }

        /// <summary>真实主窗体的接线：菜单入口、队序变化、移除后的选择、自然播完时窗口实时清空。</summary>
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

                    // 把 B 上移到 C 前面；窗口和模型都应是 [B, C]，选中 B 还保留。
                    dialog.SelectRowForTest(1);
                    dialog.UpButtonForTest.PerformClick();
                    PumpMessages(100);

                    if (!form.Queue.Paths.SequenceEqual(new[] { second, third })
                        || dialog.RowsForTest.Count != 2
                        || dialog.RowsForTest[0].Path != second
                        || dialog.SelectedPathForTest != second)
                    {
                        return QueueDialogFail("窗口上移没有改到主窗体的真实队列 / 选中没跟住");
                    }

                    // 协调器换掉选中路径（重新定位）→ 打开着的窗口刷新；旧路径的选择清掉。
                    var replaced = Path.Combine(AppContext.BaseDirectory, "queue-view-replaced.wav");
                    form.Playback.ReplaceQueuedPaths(new Dictionary<string, string>
                    {
                        [second] = replaced
                    });
                    PumpMessages(100);

                    if (!form.Queue.Paths.SequenceEqual(new[] { replaced, third })
                        || dialog.RowsForTest[0].Path != replaced
                        || dialog.SelectedPathForTest != null
                        || dialog.UpButtonForTest.Enabled
                        || dialog.DownButtonForTest.Enabled
                        || dialog.RemoveButtonForTest.Enabled)
                    {
                        return QueueDialogFail("队列路径被换掉后窗口没刷新，或旧路径的选择没清掉");
                    }

                    form.Playback.ReplaceQueuedPaths(new Dictionary<string, string>
                    {
                        [replaced] = second
                    });
                    PumpMessages(100);

                    if (!form.Queue.Paths.SequenceEqual(new[] { second, third })
                        || dialog.RowsForTest[0].Path != second
                        || dialog.SelectedPathForTest != null)
                    {
                        return QueueDialogFail("路径换回后窗口没有刷新，或清掉的选择又冒出来了");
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

                    // 自然播完第一首：协调器取走 B，QueueChanged → 打开着的窗口应立刻变空。
                    if (!PumpUntil(() => !string.Equals(
                                        form.Engine.CurrentPath, first, StringComparison.OrdinalIgnoreCase), 12000))
                    {
                        return QueueDialogFail("自然播完第一首后没有接着播队列里的 B");
                    }

                    if (!string.Equals(form.Engine.CurrentPath, second, StringComparison.OrdinalIgnoreCase)
                        || form.Queue.Count != 0
                        || dialog.RowsForTest.Count != 0
                        || !dialog.EmptyVisibleForTest
                        || dialog.SelectedPathForTest != null)
                    {
                        return QueueDialogFail("队列被自然消费后窗口没有实时清空 / 清错了路径");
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

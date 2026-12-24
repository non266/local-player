using System.Text.Json;

// 1.49.0：快照 v3 —— 下一首队列与筛选词随会话恢复、草稿只改这两样也要触发。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckSessionSnapshotV3Core()
        {
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-session-v3-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                var store = new 播放器.Core.SessionSnapshotStore(root);
                var queueInput = new List<string>
                {
                    @"D:\队列\一.mp3",
                    @"d:\队列\一.MP3"
                };

                for (var i = 0; i < 25; i++)
                    queueInput.Add(@"D:\队列\q" + i + ".mp3");

                var snapshot = new 播放器.Core.SessionSnapshot
                {
                    SavedAtUtc = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc),
                    Paths = new List<string> { @"D:\会话\一.mp3", @"D:\会话\二.mp3" },
                    QueuePaths = queueInput,
                    Filter = "  甲  乙  "
                };

                if (!store.TrySaveDraft(snapshot, out var error) ||
                    !store.TryLoadDraft(out var loaded, out error) || loaded == null)
                {
                    Log(17, "会话 v3：队列 / 筛选词快照写不进去或读不回来（" + error + "）");
                    return false;
                }

                var expectedQueue = new List<string> { @"D:\队列\一.mp3" };
                for (var i = 0; i < 19; i++)
                    expectedQueue.Add(@"D:\队列\q" + i + ".mp3");

                if (loaded.Version != 3 ||
                    !loaded.QueuePaths.SequenceEqual(expectedQueue) ||
                    loaded.QueuePaths.Count != 播放器.Core.PlaybackQueue.Capacity ||
                    loaded.Filter != "甲  乙")
                {
                    Log(17, "会话 v3：队列没有忽略大小写重复 / 封顶 20，或筛选词没有去首尾空白（"
                            + "版本 " + loaded.Version + "，队列 " + loaded.QueuePaths.Count
                            + "，筛选「" + loaded.Filter + "」）");
                    return false;
                }

                var same = new 播放器.Core.SessionSnapshot
                {
                    Paths = new List<string>(loaded.Paths),
                    QueuePaths = new List<string>(loaded.QueuePaths),
                    Filter = " " + loaded.Filter + " "
                };
                var reversed = new 播放器.Core.SessionSnapshot
                {
                    Paths = new List<string>(loaded.Paths),
                    QueuePaths = loaded.QueuePaths.AsEnumerable().Reverse().ToList(),
                    Filter = loaded.Filter
                };
                var differentFilter = new 播放器.Core.SessionSnapshot
                {
                    Paths = new List<string>(loaded.Paths),
                    QueuePaths = new List<string>(loaded.QueuePaths),
                    Filter = loaded.Filter + "丙"
                };
                var differentCaseQueue = new 播放器.Core.SessionSnapshot
                {
                    Paths = new List<string>(loaded.Paths),
                    QueuePaths = new List<string>(loaded.QueuePaths) { [0] = @"d:\队列\一.MP3" },
                    Filter = loaded.Filter
                };

                if (!loaded.StateEqual(same) || loaded.StateEqual(reversed) ||
                    loaded.StateEqual(differentFilter) || !loaded.StateEqual(differentCaseQueue) ||
                    !loaded.PathsEqual(reversed))
                {
                    Log(17, "会话 v3：StateEqual 没有同时纳入队列顺序与筛选词（或误改了 PathsEqual 的语义）");
                    return false;
                }

                // v2 仍要读；即使 JSON 里被塞了新字段，旧版本也不得采信它们。
                File.WriteAllText(store.DraftFilePath,
                    "{\"Version\":2,\"Paths\":[\"D:\\\\旧会话.mp3\"],"
                    + "\"QueuePaths\":[\"D:\\\\不应读.mp3\"],\"Filter\":\"不应读\"}");

                if (!store.TryLoadDraft(out var v2, out error) || v2 == null ||
                    v2.Version != 2 || v2.QueuePaths.Count != 0 || v2.Filter.Length != 0)
                {
                    Log(17, "会话 v3：v2 快照不能读，或把不属于 v2 的队列 / 筛选字段也读进来了（" + error + "）");
                    return false;
                }

                // 版本 4 仍按“不认识”拒绝（现有 Core 测试也保留）。
                File.WriteAllText(store.DraftFilePath,
                    "{\"Version\":4,\"Paths\":[\"D:\\\\未来.mp3\"],\"QueuePaths\":[],\"Filter\":\"\"}");
                if (store.TryLoadDraft(out _, out _))
                {
                    Log(17, "会话 v3：版本 4 的快照被当成可用");
                    return false;
                }

                return true;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }

        private static bool CheckSessionStateV3MainForm(
            播放器.Core.SessionSnapshotStore store, List<string> media)
        {
            DeleteSessionFiles(store);
            var paths = media.Take(4).ToList();
            var queue = new List<string> { media[4], media[3], media[0] };

            var snapshot = new 播放器.Core.SessionSnapshot
            {
                SavedAtUtc = DateTime.UtcNow,
                Paths = paths,
                CurrentIndex = 2,
                QueuePaths = queue,
                Filter = "  track3  "
            };

            if (!store.TrySaveLast(snapshot, out var error))
            {
                Log(17, "会话 v3：主窗体测试用上次快照写不进去（" + error + "）");
                return false;
            }

            var close = new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Discard };
            var recovery = new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Discard };

            using (var form = NewSessionForm(close, recovery))
            {
                form.Show();
                PumpMessages(300);
                form.Queue.Enqueue(media[1]);
                form.ApplyPlaylistFilterForTest("旧筛选词");
                form.LoadLastSessionForTest();
                PumpMessages(350);

                var text = Find(form, "txtPlaylistSearch") as TextBox;
                var list = Find(form, "listViewPlaylist") as ListView;

                if (!PlaylistOf(form).GetPaths().SequenceEqual(paths, StringComparer.OrdinalIgnoreCase) ||
                    !form.Queue.Paths.SequenceEqual(queue, StringComparer.OrdinalIgnoreCase) ||
                    text == null || text.Text != "track3" ||
                    list == null || list.Items.Count != 1 ||
                    PlaylistOf(form).Count != 4 ||
                    form.Engine.HasMedia ||
                    !form.StatusText.Contains("筛选「track3」", StringComparison.Ordinal) ||
                    !form.StatusText.Contains("下一首队列 3 项", StringComparison.Ordinal))
                {
                    Log(17, "会话 v3：载入上次列表没有恢复队列顺序 / 搜索框与筛选显示，或把旧队列带进来了、自动播放了（状态「"
                            + form.StatusText + "」）");
                    return false;
                }

                form.Close();
                PumpMessages(250);
            }

            return true;
        }

        private static bool CheckSessionV2MainFormClears(
            播放器.Core.SessionSnapshotStore store, List<string> media)
        {
            DeleteSessionFiles(store);
            var path = media[0];
            var v2 = JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["Version"] = 2,
                ["Paths"] = new List<string> { path },
                ["CurrentIndex"] = 0
            });
            File.WriteAllText(store.LastFilePath, v2);

            using var form = NewSessionForm(
                new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Discard },
                new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Discard });

            form.Show();
            PumpMessages(300);
            form.Queue.Enqueue(media[1]);
            form.ApplyPlaylistFilterForTest("track1");
            form.LoadLastSessionForTest();
            PumpMessages(300);

            if (form.Queue.Count != 0 || form.StatusText.Contains("已恢复筛选", StringComparison.Ordinal) ||
                Find(form, "txtPlaylistSearch") is not TextBox search || search.Text.Length != 0)
            {
                Log(17, "会话 v3：应用 v2 旧快照没有清掉当前队列 / 筛选词");
                return false;
            }

            form.Close();
            PumpMessages(200);
            return true;
        }

        private static bool CheckSessionOnlyQueueOrFilterDifferencePrompts(
            播放器.Core.SessionSnapshotStore store, List<string> media)
        {
            DeleteSessionFiles(store);
            var paths = media.Take(2).ToList();
            var last = new 播放器.Core.SessionSnapshot
            {
                SavedAtUtc = DateTime.UtcNow,
                Paths = new List<string>(paths),
                QueuePaths = new List<string> { media[0] },
                Filter = "track1"
            };
            var draft = new 播放器.Core.SessionSnapshot
            {
                SavedAtUtc = DateTime.UtcNow,
                Paths = new List<string>(paths),
                QueuePaths = new List<string> { media[1] },
                Filter = "track1"
            };

            if (!store.TrySaveLast(last, out _) || !store.TrySaveDraft(draft, out _))
            {
                Log(17, "会话 v3：只有队列不同的上次 / 草稿写不进去");
                return false;
            }

            var recovery = new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Restore };
            using (var form = NewSessionForm(
                new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Discard }, recovery))
            {
                form.Show();
                PumpMessages(400);

                if (recovery.Calls != 1 ||
                    !form.Queue.Paths.SequenceEqual(new[] { media[1] }, StringComparer.OrdinalIgnoreCase))
                {
                    Log(17, "会话 v3：路径相同但队列不同的草稿被静默丢掉 / 没恢复（询问 "
                            + recovery.Calls + " 次，队列 " + form.Queue.Count + " 项）");
                    return false;
                }

                form.Close();
                PumpMessages(250);
            }

            return true;
        }

        private static bool CheckSessionQueueAndFilterTriggerDraft(
            播放器.Core.SessionSnapshotStore store, List<string> media)
        {
            DeleteSessionFiles(store);
            using var form = NewSessionForm(
                new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Discard },
                new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Discard });

            form.Show();
            PumpMessages(250);
            PlaylistOf(form).AddRange(media.Take(2));

            // 等草稿真的落盘，不用固定猜测“1.5 秒应该够了”（慢机器 / 写入者排队时会假红）。
            var baselineDeadline = DateTime.UtcNow.AddMilliseconds(7000);
            播放器.Core.SessionSnapshot? baseline = null;
            while (DateTime.UtcNow < baselineDeadline)
            {
                if (store.TryLoadDraft(out baseline, out _) && baseline != null &&
                    baseline.Paths.Count == 2 && baseline.QueuePaths.Count == 0 &&
                    baseline.Filter.Length == 0)
                {
                    break;
                }

                PumpMessages(100);
                baseline = null;
            }

            if (baseline == null)
            {
                Log(17, "会话 v3：草稿基线没有按列表变化写出，后面验不了“只改队列 / 筛选”是否触发");
                return false;
            }

            var expectedQueue = new[] { media[0], media[1] };
            var enqueueResult = form.Queue.Enqueue(media[0]);
            form.Queue.Enqueue(media[1]);
            var countAfterEnqueue = form.Queue.Count;
            form.ApplyPlaylistFilterForTest("track2");
            var countAfterFilter = form.Queue.Count;

            var afterDeadline = DateTime.UtcNow.AddMilliseconds(7000);
            播放器.Core.SessionSnapshot? after = null;
            var seenDraftStates = new HashSet<string>(StringComparer.Ordinal);
            while (DateTime.UtcNow < afterDeadline)
            {
                if (store.TryLoadDraft(out after, out _) && after != null)
                {
                    seenDraftStates.Add(
                        after.SavedAtUtc.ToString("HH:mm:ss.fff") + "/" + after.QueuePaths.Count + "/" + after.Filter);

                    if (after.QueuePaths.SequenceEqual(expectedQueue, StringComparer.OrdinalIgnoreCase) &&
                        after.Filter == "track2")
                    {
                        break;
                    }
                }

                PumpMessages(100);
                after = null;
            }

            if (after == null)
            {
                store.TryLoadDraft(out var leftover, out var draftError);
                Log(17, "会话 v3：只改下一首队列 / 筛选词没有触发草稿，或草稿里没带上它们（内存队列 "
                        + form.Queue.Count + "，入队 " + enqueueResult + " / " + countAfterEnqueue
                        + " / 过滤后 " + countAfterFilter
                        + "，工作区筛选「" + form.Workspace.Filter + "」/ 读回队列 "
                        + (leftover?.QueuePaths.Count ?? -1) + "，筛选「" + (leftover?.Filter ?? "null")
                        + "」，" + draftError + "；见到 " + string.Join(" | ", seenDraftStates) + "）");
                return false;
            }

            // 窗口里的成块移动、批量移除与撤销都走原有 Changed 出口：每次都要落到草稿。
            播放器.Core.SessionSnapshot? WaitForDraftQueue(IReadOnlyList<string> expected)
            {
                var deadline = DateTime.UtcNow.AddMilliseconds(7000);

                while (DateTime.UtcNow < deadline)
                {
                    if (store.TryLoadDraft(out var candidate, out _) && candidate != null
                        && candidate.QueuePaths.SequenceEqual(expected, StringComparer.OrdinalIgnoreCase))
                        return candidate;

                    PumpMessages(80);
                }

                return null;
            }

            var queueDialog = form.OpenPlaybackQueueDialogForTest();
            PumpMessages(150);

            try
            {
                if (queueDialog.RowsForTest.Count != 2
                    || !queueDialog.RowsForTest[0].Path.Equals(media[0], StringComparison.OrdinalIgnoreCase)
                    || !queueDialog.RowsForTest[1].Path.Equals(media[1], StringComparison.OrdinalIgnoreCase))
                {
                    Log(17, "会话 v3：队列窗口没有列出待验的 [media0, media1]");
                    return false;
                }

                queueDialog.SelectRowForTest(1);
                queueDialog.UpButtonForTest.PerformClick();

                var movedDraft = WaitForDraftQueue(new[] { media[1], media[0] });
                if (movedDraft == null || !form.Queue.Paths.SequenceEqual(
                        new[] { media[1], media[0] }, StringComparer.OrdinalIgnoreCase))
                {
                    Log(17, "会话 v3：队列窗口成块移动后，草稿没有写出新的队首顺序");
                    return false;
                }

                queueDialog.UndoButtonForTest.PerformClick();
                var undonedDraft = WaitForDraftQueue(expectedQueue);
                if (undonedDraft == null || !form.Queue.Paths.SequenceEqual(
                        expectedQueue, StringComparer.OrdinalIgnoreCase))
                {
                    Log(17, "会话 v3：撤销队列移动后，草稿没有回到原队序");
                    return false;
                }

                queueDialog.SelectRowsForTest(0, 1);
                queueDialog.RemoveButtonForTest.PerformClick();
                var clearedDraft = WaitForDraftQueue(Array.Empty<string>());
                if (clearedDraft == null || form.Queue.Count != 0)
                {
                    Log(17, "会话 v3：窗口批量移除后，草稿没有写出空队列");
                    return false;
                }

                queueDialog.UndoButtonForTest.PerformClick();
                var restoredDraft = WaitForDraftQueue(expectedQueue);
                if (restoredDraft == null || !form.Queue.Paths.SequenceEqual(
                        expectedQueue, StringComparer.OrdinalIgnoreCase))
                {
                    Log(17, "会话 v3：撤销批量移除后，草稿没有恢复完整队序");
                    return false;
                }
            }
            finally
            {
                queueDialog.Close();
                PumpMessages(120);
            }

            form.Close();
            PumpMessages(250);
            return true;
        }
    }
}

// 1.37.0：播放列表会话保护 —— 快照格式、关闭规则、草稿写入。
//
// 这一份只碰 Core；主窗体上的关闭 / 恢复 / 菜单在 Program.PlaylistSession.MainForm.cs。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckSessionSnapshotsCore()
        {
            var root = Path.Combine(AppContext.BaseDirectory, "smoke-session");
            TryDeleteDirectory(root);
            Directory.CreateDirectory(root);

            var store = new 播放器.Core.SessionSnapshotStore(root);

            var paths = new List<string>
            {
                @"D:\音乐\一.mp3",
                "http://example.test/live?token=secret",
                @"D:\音乐\一.mp3"
            };

            var snapshot = new 播放器.Core.SessionSnapshot
            {
                SavedAtUtc = new DateTime(2026, 12, 2, 12, 34, 56, DateTimeKind.Utc),
                PlaylistName = "我的歌单",
                PlaylistModified = true,
                Finalized = true,
                CurrentIndex = 2,
                SortField = 播放器.Core.PlaylistSortField.Name,
                SortDescending = true,
                Paths = paths
            };

            if (!store.TrySaveLast(snapshot, out var error))
            {
                Log(17, "会话快照：写上次快照失败（" + error + "）");
                return false;
            }

            if (!store.TryLoadLast(out var loaded, out error) || loaded == null)
            {
                Log(17, "会话快照：上次快照读不回来（" + error + "）");
                return false;
            }

            if (!loaded.PathsEqual(snapshot) ||
                loaded.PlaylistName != "我的歌单" ||
                !loaded.PlaylistModified ||
                loaded.CurrentIndex != 2 ||
                loaded.SortField != 播放器.Core.PlaylistSortField.Name ||
                !loaded.SortDescending ||
                !loaded.Finalized)
            {
                Log(17, "会话快照：字段往返不对（" + DescribeSnapshot(loaded) + "）");
                return false;
            }

            if (loaded.Paths.Count != 3 || loaded.Paths[1] != paths[1])
            {
                Log(17, "会话快照：路径顺序 / 重复项 / 网络流没有原样保留");
                return false;
            }

            if (!store.TrySaveDraft(snapshot, out error) ||
                !store.TryLoadDraft(out var draft, out error) || draft == null || !draft.PathsEqual(snapshot))
            {
                Log(17, "会话快照：草稿往返不对（" + error + "）");
                return false;
            }

            // 正常关闭与草稿一致时靠这个判定静默丢弃。
            if (!snapshot.PathsEqual(draft) || !loaded.PathsEqual(draft))
            {
                Log(17, "会话快照：PathsEqual 把同一份列表判成了不同");
                return false;
            }

            if (播放器.Core.SessionSnapshot.PathsEqual(
                    new[] { @"D:\A.mp3", @"D:\B.mp3" },
                    new[] { @"D:\B.mp3", @"D:\A.mp3" }) ||
                !播放器.Core.SessionSnapshot.PathsEqual(
                    new[] { @"D:\A.mp3" },
                    new[] { @"d:\a.MP3" }))
            {
                Log(17, "会话快照：PathsEqual 的顺序 / 大小写规则不对");
                return false;
            }

            // 版本不认识 / 坏 JSON / 空路径：一律当作没有，不抛异常。
            File.WriteAllText(store.DraftFilePath, "{\"Version\":2,\"Paths\":[\"x\"]}");
            if (store.TryLoadDraft(out _, out _))
            {
                Log(17, "会话快照：版本 2 的草稿被当成可用");
                return false;
            }

            File.WriteAllText(store.DraftFilePath, "{坏 JSON");
            if (store.TryLoadDraft(out _, out _))
            {
                Log(17, "会话快照：坏 JSON 的草稿被当成可用");
                return false;
            }

            File.WriteAllText(store.DraftFilePath, "{\"Version\":1,\"Paths\":[]}");
            if (store.TryLoadDraft(out _, out _))
            {
                Log(17, "会话快照：空路径的草稿被当成可用");
                return false;
            }

            if (!store.TryDeleteDraft(out error) || File.Exists(store.DraftFilePath))
            {
                Log(17, "会话快照：删除草稿失败（" + error + "）");
                return false;
            }

            // MatchesSavedContent：直接往歌单目录写一个临时文件，读完就删，不经过回收站。
            var libName = "会话比较测试";
            var libFile = Path.Combine(播放器.Core.PlaylistLibrary.EnsureDirectory(), libName + ".m3u8");
            var items = new List<播放器.Core.PlaylistItem>
            {
                new 播放器.Core.PlaylistItem(@"D:\音乐\一.mp3"),
                new 播放器.Core.PlaylistItem(@"D:\音乐\二.mp3")
            };

            try
            {
                播放器.Core.PlaylistFile.Save(libFile, items);
                播放器.Core.PlaylistLibrary.Invalidate();

                if (!播放器.Core.PlaylistLibrary.MatchesSavedContent(
                        libName, new[] { @"D:\音乐\一.mp3", @"D:\音乐\二.mp3" }) ||
                    !播放器.Core.PlaylistLibrary.MatchesSavedContent(
                        libName, new[] { @"d:\音乐\一.MP3", @"D:\音乐\二.mp3" }))
                {
                    Log(17, "会话快照：MatchesSavedContent 把同一份内容判成了不同");
                    return false;
                }

                if (播放器.Core.PlaylistLibrary.MatchesSavedContent(
                        libName, new[] { @"D:\音乐\二.mp3", @"D:\音乐\一.mp3" }) ||
                    播放器.Core.PlaylistLibrary.MatchesSavedContent(
                        libName, new[] { @"D:\音乐\一.mp3" }) ||
                    播放器.Core.PlaylistLibrary.MatchesSavedContent(
                        "不存在的歌单", new[] { @"D:\音乐\一.mp3" }))
                {
                    Log(17, "会话快照：MatchesSavedContent 把不同顺序 / 不同数量 / 不存在的歌单判成了相同");
                    return false;
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(libFile)) File.Delete(libFile);
                }
                catch (Exception)
                {
                    // 清不掉就算了，run 目录会被下一次启动清掉
                }

                播放器.Core.PlaylistLibrary.Invalidate();
            }

            // 上限：超出条数时写失败，不抛。
            var huge = new 播放器.Core.SessionSnapshot
            {
                Paths = Enumerable.Range(0, 播放器.Core.SessionSnapshotStore.MaximumPaths + 1)
                    .Select(i => @"D:\x\" + i + ".mp3")
                    .ToList()
            };

            if (store.TrySaveDraft(huge, out _))
            {
                Log(17, "会话快照：超过上限的列表被写进了草稿");
                return false;
            }

            Log(17, "会话快照 Core 正常：字段 / 顺序 / 重复项 / 网络流往返、PathsEqual 规则、"
                    + "坏 JSON / 版本 2 / 空路径都不当成可用，超上限拒绝写入，"
                    + "MatchesSavedContent 按顺序与内容比较");
            return true;
        }

        private static string DescribeSnapshot(播放器.Core.SessionSnapshot snapshot) =>
            $"名字「{snapshot.PlaylistName}」/ {snapshot.Paths.Count} 项 / 当前项 {snapshot.CurrentIndex} / "
            + $"排序 {snapshot.SortField} {snapshot.SortDescending} / 未保存 {snapshot.PlaylistModified}";

        private static bool CheckSessionDraftWriter()
        {
            var written = new List<播放器.Core.SessionSnapshot>();
            var writer = new 播放器.Core.SessionDraftWriter(
                snapshot =>
                {
                    lock (written) written.Add(snapshot);
                },
                ex => Log(17, "会话草稿写入器：不该有异常（" + ex.Message + "）"));

            var a = new 播放器.Core.SessionSnapshot { Paths = new List<string> { @"D:\a.mp3" } };
            var b = new 播放器.Core.SessionSnapshot { Paths = new List<string> { @"D:\b.mp3" } };
            var c = new 播放器.Core.SessionSnapshot { Paths = new List<string> { @"D:\c.mp3" } };

            writer.Schedule(a);
            writer.Schedule(b);
            writer.StopAndFlush(c);

            lock (written)
            {
                if (written.Count == 0 || !ReferenceEquals(written[^1], c))
                {
                    Log(17, "会话草稿写入器：StopAndFlush 不是最后写最终一份");
                    return false;
                }
            }

            // 停止后不再接受新快照。
            writer.Schedule(a);
            Thread.Sleep(80);

            lock (written)
            {
                if (!ReferenceEquals(written[^1], c))
                {
                    Log(17, "会话草稿写入器：停止之后又写了旧快照");
                    return false;
                }
            }

            writer.Dispose();

            var cancelled = new List<播放器.Core.SessionSnapshot>();
            var writer2 = new 播放器.Core.SessionDraftWriter(snapshot =>
            {
                lock (cancelled) cancelled.Add(snapshot);
            });

            writer2.Schedule(a);
            writer2.CancelPending();
            writer2.StopAndFlush(b);
            writer2.Dispose();

            lock (cancelled)
            {
                if (cancelled.Count == 0 || !ReferenceEquals(cancelled[^1], b))
                {
                    Log(17, "会话草稿写入器：CancelPending 之后最终写入的不是新快照");
                    return false;
                }
            }

            Log(17, "会话草稿写入器正常：突发变化只留最新、StopAndFlush 写最终一份、停止后不再写、CancelPending 生效");
            return true;
        }

        private static bool CheckSessionCloseRules()
        {
            var probe = new 播放器.Core.PlaylistLibraryController();
            var prompter = new FakeClosePrompter();

            probe.SetCurrent("我的歌单", modified: true);

            if (!probe.ShouldAskOnClose(3))
            {
                Log(17, "关闭询问：命名歌单有改动却没被判定为要问");
                return false;
            }

            var saved = 0;
            prompter.Answer = 播放器.Core.PlaylistCloseAnswer.Save;

            if (!probe.ConfirmClose(3, () => { saved++; return true; }, prompter) || saved != 1)
            {
                Log(17, "关闭询问：选「保存」却没有保存（或者没继续关）");
                return false;
            }

            prompter.Answer = 播放器.Core.PlaylistCloseAnswer.Save;

            if (probe.ConfirmClose(3, () => { saved++; return false; }, prompter) || saved != 2)
            {
                Log(17, "关闭询问：保存失败却照样允许关闭");
                return false;
            }

            prompter.Answer = 播放器.Core.PlaylistCloseAnswer.Discard;

            if (!probe.ConfirmClose(3, () => { saved++; return true; }, prompter) || saved != 2)
            {
                Log(17, "关闭询问：选「不保存」却被挡住，或者不该保存却保存了");
                return false;
            }

            prompter.Answer = 播放器.Core.PlaylistCloseAnswer.Cancel;

            if (probe.ConfirmClose(3, () => true, prompter))
            {
                Log(17, "关闭询问：选「取消」却还是允许关闭");
                return false;
            }

            // 干净 / 空列表 / 未命名列表都不该问。
            probe.SetCurrent("我的歌单", modified: false);
            var calls = prompter.Calls;

            if (!probe.ConfirmClose(3, () => true, prompter) || prompter.Calls != calls)
            {
                Log(17, "关闭询问：干净的命名歌单也问了");
                return false;
            }

            probe.SetCurrent(string.Empty, modified: false);

            if (probe.ShouldAskOnClose(3) || !probe.ConfirmClose(3, () => true, prompter))
            {
                Log(17, "关闭询问：未命名列表被拦住了");
                return false;
            }

            probe.SetCurrent("我的歌单", modified: true);

            if (probe.ShouldAskOnClose(0) || !probe.ConfirmClose(0, () => true, prompter))
            {
                Log(17, "关闭询问：空列表被拦住了");
                return false;
            }

            Log(17, "关闭询问规则正常：只问命名歌单 + 有改动 + 非空；保存失败不关，取消不关，"
                    + "干净 / 空 / 未命名都不打断");
            return true;
        }

        private sealed class FakeClosePrompter : 播放器.Core.IPlaylistClosePrompter
        {
            public 播放器.Core.PlaylistCloseAnswer Answer { get; set; } =
                播放器.Core.PlaylistCloseAnswer.Cancel;

            public int Calls { get; private set; }

            public 播放器.Core.PlaylistCloseAnswer Ask(string playlistName, int itemCount)
            {
                Calls++;
                return Answer;
            }
        }

        private sealed class FakeRecoveryPrompter : 播放器.Core.ISessionRecoveryPrompter
        {
            public 播放器.Core.SessionRecoveryAnswer Answer { get; set; } =
                播放器.Core.SessionRecoveryAnswer.Discard;

            public int Calls { get; private set; }

            public 播放器.Core.SessionRecoveryAnswer Ask(
                播放器.Core.SessionSnapshot snapshot, bool currentHasItems)
            {
                Calls++;
                return Answer;
            }
        }
    }
}

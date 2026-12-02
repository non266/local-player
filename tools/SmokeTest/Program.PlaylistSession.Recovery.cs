// 1.37.0：会话保护 —— 异常草稿恢复、上次列表菜单、只 Dispose 清理。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckSessionRecoveryRestore(
            播放器.Core.SessionSnapshotStore store, List<string> media)
        {
            DeleteSessionFiles(store);

            var draftPaths = media.Skip(1).Take(2).ToList();
            var name = "会话恢复测试";

            播放器.Core.PlaylistLibrary.Save(
                name,
                draftPaths.Select(path => new 播放器.Core.PlaylistItem(path)).ToList());

            var last = MakeSessionSnapshot(media.Take(1).ToList(), string.Empty, modified: false);
            var draft = MakeSessionSnapshot(draftPaths, name, modified: true, currentIndex: 1,
                sortField: 播放器.Core.PlaylistSortField.Name);

            if (!store.TrySaveLast(last, out _) || !store.TrySaveDraft(draft, out _))
            {
                Log(17, "会话恢复：测试快照写不进去");
                return false;
            }

            var recovery = new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Restore };
            var close = new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Discard };

            using (var form = NewSessionForm(close, recovery))
            {
                form.Show();
                PumpMessages(400);

                if (recovery.Calls != 1)
                {
                    Log(17, $"会话恢复：差异草稿应该问一次，实际问了 {recovery.Calls} 次");
                    return false;
                }

                var paths = PlaylistOf(form).GetPaths();

                if (!paths.SequenceEqual(draftPaths, StringComparer.OrdinalIgnoreCase))
                {
                    Log(17, "会话恢复：确认恢复之后列表不是草稿里的那几项");
                    return false;
                }

                if (PlaylistsOf(form).CurrentName != name || !PlaylistsOf(form).Modified)
                {
                    Log(17, "会话恢复：歌单关联或「未保存」标记没有按草稿恢复");
                    return false;
                }

                if (form.Engine.HasMedia)
                {
                    Log(17, "会话恢复：恢复列表时自动开始播放了（应当只恢复列表）");
                    return false;
                }

                form.Close();
                PumpMessages(250);
            }

            return true;
        }

        private static bool CheckSessionRecoveryDiscard(
            播放器.Core.SessionSnapshotStore store, List<string> media)
        {
            DeleteSessionFiles(store);

            var draftPaths = media.Skip(1).Take(2).ToList();

            if (!store.TrySaveLast(MakeSessionSnapshot(media.Take(1).ToList(), string.Empty, modified: false), out _) ||
                !store.TrySaveDraft(MakeSessionSnapshot(draftPaths, string.Empty, modified: true), out _))
            {
                Log(17, "会话恢复：丢弃测试快照写不进去");
                return false;
            }

            var recovery = new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Discard };
            var close = new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Discard };

            using (var form = NewSessionForm(close, recovery))
            {
                form.Show();
                PumpMessages(400);

                if (recovery.Calls != 1)
                {
                    Log(17, $"会话恢复：选「否」之前应该问一次，实际问了 {recovery.Calls} 次");
                    return false;
                }

                if (PlaylistOf(form).Count != 0)
                {
                    Log(17, "会话恢复：选了「否」却还是把草稿放进了列表");
                    return false;
                }

                if (File.Exists(store.DraftFilePath))
                {
                    Log(17, "会话恢复：选了「否」之后草稿没有被删掉");
                    return false;
                }

                form.Close();
                PumpMessages(200);
            }

            return true;
        }

        private static bool CheckSessionFinalizedDraftIgnored(
            播放器.Core.SessionSnapshotStore store, List<string> media)
        {
            DeleteSessionFiles(store);

            if (!store.TrySaveDraft(
                    MakeSessionSnapshot(media.Take(2).ToList(), string.Empty, modified: false, finalized: true),
                    out _))
            {
                Log(17, "会话恢复：Finalized 草稿写不进去");
                return false;
            }

            var recovery = new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Restore };
            var close = new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Discard };

            using (var form = NewSessionForm(close, recovery))
            {
                form.Show();
                PumpMessages(300);

                if (recovery.Calls != 0)
                {
                    Log(17, "会话恢复：Finalized 草稿是正常关闭留下的，却又弹了恢复提示");
                    return false;
                }

                if (File.Exists(store.DraftFilePath))
                {
                    Log(17, "会话恢复：Finalized 草稿没有被静默删掉");
                    return false;
                }

                form.Close();
                PumpMessages(200);
            }

            return true;
        }

        private static bool CheckSessionLastListMenu(
            播放器.Core.SessionSnapshotStore store, List<string> media)
        {
            DeleteSessionFiles(store);

            var name = "会话上次列表";
            var paths = media.Take(2).ToList();

            播放器.Core.PlaylistLibrary.Save(
                name,
                paths.Select(path => new 播放器.Core.PlaylistItem(path)).ToList());

            if (!store.TrySaveLast(MakeSessionSnapshot(paths, name, modified: false), out _))
            {
                Log(17, "上次列表：测试快照写不进去");
                return false;
            }

            var recovery = new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Discard };
            var close = new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Discard };

            using (var form = NewSessionForm(close, recovery))
            {
                form.Show();
                PumpMessages(300);

                if (recovery.Calls != 0)
                {
                    Log(17, "上次列表：没有草稿却弹了恢复提示");
                    return false;
                }

                if (form.MenuFilePlaylists is not { } menu)
                {
                    Log(17, "上次列表：找不到「文件 → 播放列表」菜单");
                    return false;
                }

                form.RebuildPlaylistLibraryMenu(menu.DropDownItems);

                var item = menu.DropDownItems.OfType<ToolStripMenuItem>()
                    .FirstOrDefault(entry => entry.Name == "menuLoadLastSession");

                if (item == null || !item.Enabled || !item.Text.Contains("2 项", StringComparison.Ordinal))
                {
                    Log(17, $"上次列表：菜单项不对（{item?.Text ?? "找不到"}，Enabled={item?.Enabled}）");
                    return false;
                }

                form.LoadLastSessionForTest();
                PumpMessages(300);

                if (!PlaylistOf(form).GetPaths().SequenceEqual(paths, StringComparer.OrdinalIgnoreCase))
                {
                    Log(17, "上次列表：载入之后的列表不是上次快照里的两项");
                    return false;
                }

                if (PlaylistsOf(form).CurrentName != name || PlaylistsOf(form).Modified)
                {
                    Log(17, "上次列表：干净快照载入后关联 / 未保存标记不对");
                    return false;
                }

                if (form.Engine.HasMedia)
                {
                    Log(17, "上次列表：载入时自动开始播放了");
                    return false;
                }

                // 磁盘上那份歌单被改成只剩一项：再载入快照要标「未保存」，不能静默覆盖。
                播放器.Core.PlaylistLibrary.Save(
                    name,
                    new List<播放器.Core.PlaylistItem> { new 播放器.Core.PlaylistItem(media[0]) });

                form.LoadLastSessionForTest();
                PumpMessages(250);

                if (!PlaylistsOf(form).Modified)
                {
                    Log(17, "上次列表：磁盘内容与快照不同，载入后却没有标「未保存」");
                    return false;
                }

                form.Close();
                PumpMessages(250);
            }

            return true;
        }

        private static bool CheckSessionDisposeCleanup(
            播放器.Core.SessionSnapshotStore store, List<string> media)
        {
            DeleteSessionFiles(store);

            var form = NewSessionForm(
                new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Discard },
                new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Discard });

            try
            {
                form.Show();
                PumpMessages(250);

                var list = PlaylistOf(form);
                list.Clear();
                list.AddRange(media.Take(2));
                form.FlushSessionDraftForTest();

                if (!File.Exists(store.DraftFilePath))
                {
                    Log(17, "会话清理：只 Dispose 之前没能写出草稿，后面的判据不成立");
                    return false;
                }

                form.Dispose();
                PumpMessages(150);

                if (File.Exists(store.DraftFilePath))
                {
                    Log(17, "会话清理：只 Dispose 没 Close 之后草稿还在（会污染下一个窗体）");
                    return false;
                }
            }
            finally
            {
                if (!form.IsDisposed) form.Dispose();
            }

            return true;
        }

        // -----------------------------------------------------------------
        // 辅助
        // -----------------------------------------------------------------

        private static 播放器.MainForm NewSessionForm(
            FakeClosePrompter close, FakeRecoveryPrompter recovery)
        {
            var form = new 播放器.MainForm(Array.Empty<string>());

            SettingsOf(form).MinimizeToTray = false;
            form.SetClosePrompterForTest(close);
            form.SetRecoveryPrompterForTest(recovery);

            return form;
        }

        private static 播放器.Core.SessionSnapshot MakeSessionSnapshot(
            List<string> paths,
            string name,
            bool modified,
            int currentIndex = -1,
            播放器.Core.PlaylistSortField sortField = 播放器.Core.PlaylistSortField.AddedOrder,
            bool sortDescending = false,
            bool finalized = false) => new 播放器.Core.SessionSnapshot
        {
            SavedAtUtc = DateTime.UtcNow,
            PlaylistName = name,
            PlaylistModified = modified,
            Finalized = finalized,
            CurrentIndex = currentIndex,
            SortField = sortField,
            SortDescending = sortDescending,
            Paths = paths
        };

        private static void DeleteSessionFiles(播放器.Core.SessionSnapshotStore store)
        {
            store.TryDeleteDraft(out _);
            store.TryDeleteLast(out _);
        }

        private static void DeleteLibraryFileDirect(string name)
        {
            var path = 播放器.Core.PlaylistLibrary.ResolvePath(name);

            try
            {
                if (path != null) File.Delete(path);
            }
            catch (Exception)
            {
                // 清不掉就算了，run 目录下一次启动会重建
            }

            播放器.Core.PlaylistLibrary.Invalidate();
        }
    }
}
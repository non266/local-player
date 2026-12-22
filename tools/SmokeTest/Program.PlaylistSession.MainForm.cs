// 1.37.0：播放列表会话保护 —— 主窗体上的关闭、恢复与「载入上次退出时的列表」。
//
// 这里不杀进程：恢复输入直接写 session-last / session-draft 两个文件，
// 然后开一个主窗体看它有没有按规则询问、恢复、清理。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckSessionMainForm(List<string> media)
        {
            if (media.Count < 4)
            {
                Log(17, "会话保护检查：夹具不足（至少需要 4 个媒体文件）");
                return false;
            }

            var store = new 播放器.Core.SessionSnapshotStore(AppSettings.SettingsDirectory);

            // 这一段必须关掉自动恢复，才能确定"当前列表为空"；结束时还原。
            var settings = AppSettings.Load();
            var restoreBefore = settings.RestoreLastPlaylist;
            settings.RestoreLastPlaylist = false;
            settings.Save();

            // 上一次跑到一半被打断时会留下这些歌单；同名再保存会弹「替换播放列表」，
            // 那个框没有假 prompter，整个冒烟就会挂在那里。测试夹具先自己清干净。
            DeleteLibraryFileDirect("会话关闭保存");
            DeleteLibraryFileDirect("会话关闭丢弃");
            DeleteLibraryFileDirect("会话关闭取消");
            DeleteLibraryFileDirect("会话恢复测试");
            DeleteLibraryFileDirect("会话上次列表");

            try
            {
                if (!CheckSessionCloseSave(store, media)) return false;
                if (!CheckSessionCloseDiscard(store, media)) return false;
                if (!CheckSessionCloseCancel(store, media)) return false;
                if (!CheckSessionRecoveryRestore(store, media)) return false;
                if (!CheckSessionRecoveryDiscard(store, media)) return false;
                if (!CheckSessionFinalizedDraftIgnored(store, media)) return false;
                if (!CheckSessionLastListMenu(store, media)) return false;
                if (!CheckSessionMetingTitle(store)) return false;
                if (!CheckSessionStateV3MainForm(store, media)) return false;
                if (!CheckSessionV2MainFormClears(store, media)) return false;
                if (!CheckSessionOnlyQueueOrFilterDifferencePrompts(store, media)) return false;
                if (!CheckSessionQueueAndFilterTriggerDraft(store, media)) return false;
                if (!CheckSessionDisposeCleanup(store, media)) return false;
            }
            finally
            {
                DeleteSessionFiles(store);
                DeleteLibraryFileDirect("会话关闭保存");
                DeleteLibraryFileDirect("会话关闭丢弃");
                DeleteLibraryFileDirect("会话关闭取消");
                DeleteLibraryFileDirect("会话恢复测试");
                DeleteLibraryFileDirect("会话上次列表");

                var after = AppSettings.Load();
                after.RestoreLastPlaylist = restoreBefore;
                after.Save();
            }

            Log(17, "会话保护正常：关闭前只对命名歌单的未保存改动询问；保存写盘、丢弃不改盘、取消不关；"
                    + "普通关闭后下次启动不弹提示；异常草稿可恢复 / 可丢弃；"
                    + "「载入上次退出时的列表」与自动恢复开关无关，载入不自动播放；"
                    + "Meting 条目的标题 / 歌手跨重启保留，窗口标题不再退回代理 URL");
            return true;
        }

        private static bool CheckSessionCloseSave(
            播放器.Core.SessionSnapshotStore store, List<string> media)
        {
            DeleteSessionFiles(store);

            var prompter = new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Save };
            var recovery = new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Discard };

            using (var form = NewSessionForm(prompter, recovery))
            {
                form.Show();
                PumpMessages(250);

                var list = PlaylistOf(form);
                list.Clear();
                list.AddRange(media.Take(2));

                if (!form.SaveCurrentListToPlaylist("会话关闭保存", "已保存歌单"))
                {
                    Log(17, "会话关闭：保存测试歌单失败");
                    return false;
                }

                list.Add(media[2]);
                PumpMessages(200);
                form.FlushSessionDraftForTest();

                if (prompter.Calls != 0)
                {
                    Log(17, "会话关闭：还没关窗就问了");
                    return false;
                }

                form.Close();
                PumpMessages(300);

                if (!form.IsDisposed)
                {
                    Log(17, "会话关闭：点「保存」之后窗口没有关掉");
                    return false;
                }

                var saved = 播放器.Core.PlaylistLibrary.Load("会话关闭保存");

                if (saved.Tracks.Count != 3)
                {
                    Log(17, $"会话关闭：选「保存」之后歌单里是 {saved.Tracks.Count} 项，期望 3 项");
                    return false;
                }

                if (!store.TryLoadLast(out var last, out _) || last == null || last.Paths.Count != 3)
                {
                    Log(17, "会话关闭：正常退出没有写「上次退出时的列表」");
                    return false;
                }

                if (store.TryLoadDraft(out _, out _) || File.Exists(store.DraftFilePath))
                {
                    Log(17, "会话关闭：上次快照写成功之后草稿没有删掉");
                    return false;
                }
            }

            // 正常关闭后的下一次启动：草稿与上次快照一致 → 静默丢弃，不再问。
            var reopenRecovery = new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Restore };
            var reopenClose = new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Discard };

            using (var reopened = NewSessionForm(reopenClose, reopenRecovery))
            {
                reopened.Show();
                PumpMessages(300);

                if (reopenRecovery.Calls != 0)
                {
                    Log(17, "会话关闭：正常关闭之后再次启动却弹了恢复提示");
                    return false;
                }
                reopened.Close();
                PumpMessages(200);
            }

            return true;
        }

        private static bool CheckSessionCloseDiscard(
            播放器.Core.SessionSnapshotStore store, List<string> media)
        {
            DeleteSessionFiles(store);

            var prompter = new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Discard };
            var recovery = new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Discard };

            using (var form = NewSessionForm(prompter, recovery))
            {
                form.Show();
                PumpMessages(250);

                var list = PlaylistOf(form);
                list.Clear();
                list.AddRange(media.Take(2));

                if (!form.SaveCurrentListToPlaylist("会话关闭丢弃", "已保存歌单"))
                {
                    Log(17, "会话关闭：丢弃测试歌单保存失败");
                    return false;
                }

                list.Add(media[2]);
                PumpMessages(200);

                form.Close();
                PumpMessages(300);

                if (!form.IsDisposed)
                {
                    Log(17, "会话关闭：点「不保存」之后窗口没有关掉");
                    return false;
                }

                if (播放器.Core.PlaylistLibrary.Load("会话关闭丢弃").Tracks.Count != 2)
                {
                    Log(17, "会话关闭：选「不保存」却把歌单文件改了");
                    return false;
                }

                if (!store.TryLoadLast(out var last, out _) || last == null ||
                    last.Paths.Count != 3 || !last.PlaylistModified)
                {
                    Log(17, "会话关闭：选「不保存」之后「上次退出时的列表」没有留下当前 3 项");
                    return false;
                }
            }

            return true;
        }

        private static bool CheckSessionCloseCancel(
            播放器.Core.SessionSnapshotStore store, List<string> media)
        {
            DeleteSessionFiles(store);

            var prompter = new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Cancel };
            var recovery = new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Discard };

            using (var form = NewSessionForm(prompter, recovery))
            {
                form.Show();
                PumpMessages(250);

                var list = PlaylistOf(form);
                list.Clear();
                list.AddRange(media.Take(2));

                if (!form.SaveCurrentListToPlaylist("会话关闭取消", "已保存歌单"))
                {
                    Log(17, "会话关闭：取消测试歌单保存失败");
                    return false;
                }

                list.Add(media[2]);
                PumpMessages(200);

                form.Close();
                PumpMessages(250);

                if (form.IsDisposed)
                {
                    Log(17, "会话关闭：选「取消」却还是把窗口关了");
                    return false;
                }

                if (!PlaylistsOf(form).Modified)
                {
                    Log(17, "会话关闭：取消之后未保存标记丢了");
                    return false;
                }

                if (播放器.Core.PlaylistLibrary.Load("会话关闭取消").Tracks.Count != 2)
                {
                    Log(17, "会话关闭：取消之后歌单文件被改了");
                    return false;
                }

                // 清理：改成「不保存」再关一次。
                prompter.Answer = 播放器.Core.PlaylistCloseAnswer.Discard;
                form.Close();
                PumpMessages(250);

                if (!form.IsDisposed)
                {
                    Log(17, "会话关闭：第二次改成「不保存」还是没关掉");
                    return false;
                }
            }

            return true;
        }

        private static bool CheckSessionMetingTitle(
            播放器.Core.SessionSnapshotStore store)
        {
            DeleteSessionFiles(store);

            const string url =
                "http://127.0.0.1/meting/?server=netease&type=url&id=591321";

            var snapshot = new 播放器.Core.SessionSnapshot
            {
                Paths = new List<string> { url },
                CurrentIndex = 0,
                ItemMetadata = new List<播放器.Core.SessionItemMetadata>
                {
                    new 播放器.Core.SessionItemMetadata
                    {
                        Index = 0,
                        Title = "会话标题",
                        Artist = "会话歌手"
                    }
                }
            };

            if (!store.TrySaveLast(snapshot, out var error))
            {
                Log(17, "会话 Meting 标题：测试快照写不进去（" + error + "）");
                return false;
            }

            using var form = NewSessionForm(
                new FakeClosePrompter { Answer = 播放器.Core.PlaylistCloseAnswer.Discard },
                new FakeRecoveryPrompter { Answer = 播放器.Core.SessionRecoveryAnswer.Discard });

            form.Show();
            PumpMessages(300);

            // 抓取侧也要验：列表里真的有一条带标题的 Meting 条目时，草稿必须带元数据；
            // 否则“载入快照”那条断言只能证明读取，证明不了写入。
            PlaylistOf(form).Clear();
            PlaylistOf(form).Add(new PlaylistItem(url, "抓取标题", "抓取歌手"));
            form.FlushSessionDraftForTest();

            if (!store.TryLoadDraft(out var captured, out var captureError) ||
                captured == null ||
                captured.ItemMetadata.Count != 1 ||
                captured.ItemMetadata[0].Title != "抓取标题" ||
                captured.ItemMetadata[0].Artist != "抓取歌手")
            {
                Log(17, "会话 Meting 标题：草稿没有保留标题 / 歌手（" + captureError + "）");
                return false;
            }

            // 当前列表非空时载入上次列表会弹「替换播放列表」确认框；这里清空后再载入。
            PlaylistOf(form).Clear();
            form.LoadLastSessionForTest();
            PumpMessages(250);

            if (PlaylistOf(form).Count != 1 ||
                PlaylistOf(form).Items[0].Title != "会话标题" ||
                PlaylistOf(form).Items[0].Artist != "会话歌手" ||
                PlaylistOf(form).Items[0].DisplayName != "会话标题 - 会话歌手")
            {
                Log(17, "会话 Meting 标题：载入之后标题 / 歌手没有恢复");
                return false;
            }

            var title = form.WindowTitleForTest(url);

            if (!title.Contains("会话标题 - 会话歌手", StringComparison.Ordinal) ||
                title.Contains("?server=", StringComparison.Ordinal))
            {
                Log(17, "会话 Meting 标题：窗口标题仍显示代理 URL（" + title + "）");
                return false;
            }

            form.Close();
            PumpMessages(250);
            return true;
        }

    }
}

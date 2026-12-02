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

            try
            {
                if (!CheckSessionCloseSave(store, media)) return false;
                if (!CheckSessionCloseDiscard(store, media)) return false;
                if (!CheckSessionCloseCancel(store, media)) return false;
                if (!CheckSessionRecoveryRestore(store, media)) return false;
                if (!CheckSessionRecoveryDiscard(store, media)) return false;
                if (!CheckSessionFinalizedDraftIgnored(store, media)) return false;
                if (!CheckSessionLastListMenu(store, media)) return false;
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
                    + "「载入上次退出时的列表」与自动恢复开关无关，载入不自动播放");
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

    }
}
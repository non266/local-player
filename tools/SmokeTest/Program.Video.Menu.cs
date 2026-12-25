// 检查点 13：「关闭字幕」的按文件记忆 + V 开关（整块搬自 Program.Video.Tracks.cs）。
//
// 1.8.0 的 B7 就是这一段抓出来的：字幕一关就"打不开"、菜单第一项永远写着「关闭字幕」。
// 搬迁时只把缩进降了一级（原来在大方法的 try 里），语句一个字没改。

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// 第三～四段：「关闭字幕」要记住（<c>-1</c> 与"没记过"是两件事）、<c>V</c> 关掉之后还能打开。
        /// </summary>
        private static bool CheckSubtitleMemoryAndToggle(string clip)
        {
            // ---- 第三段：「关闭字幕」也要记住（-1 与"没记过"是两件事）----
            using (var form = new 播放器.MainForm(new[] { clip }))
            {
                form.Show();

                if (!PumpUntil(() => form.Engine.HasMedia && form.Engine.GetSubtitleTracks().Count >= 2, 20000))
                {
                    Log(13, "音轨记忆检查：第三段没等到字幕轨");
                    return false;
                }

                var subtitleRoot = FindTopMenuItem(form, "字幕");
                var subtitleMenu = subtitleRoot == null ? null : FindMenuItem(subtitleRoot.DropDownItems, "字幕轨道");
                var off = subtitleMenu == null ? null : FindMenuItem(subtitleMenu.DropDownItems, "关闭字幕");

                if (off == null)
                {
                    Log(13, "音轨记忆检查：字幕菜单里没有「关闭字幕」");
                    return false;
                }

                off.PerformClick();
                PumpMessages(400);

                if (form.Engine.CurrentSubtitleTrack != -1)
                {
                    Log(13, "音轨记忆检查：点了「关闭字幕」之后字幕还开着"
                            + $"（当前 {form.Engine.CurrentSubtitleTrack}）");
                    return false;
                }

                // 关掉之后还要能再打开（用户报过：字幕一关就"打不开"了）。
                // 菜单可能在 TracksChanged 里重建过，所以重新找一遍，别拿旧对象。
                subtitleRoot = FindTopMenuItem(form, "字幕");
                subtitleMenu = subtitleRoot == null ? null : FindMenuItem(subtitleRoot.DropDownItems, "字幕轨道");

                var reopenItems = subtitleMenu?.DropDownItems.OfType<ToolStripMenuItem>()
                    .Where(i => i.Tag is int id && id >= 0).ToList() ?? new List<ToolStripMenuItem>();

                if (reopenItems.Count == 0)
                {
                    Log(13, "字幕重开：关掉字幕之后菜单里没有可选的轨道了"
                            + $"（引擎里还剩 {form.Engine.GetSubtitleTracks().Count} 条；"
                            + $"菜单：{DescribeTrackMenu(subtitleMenu)}）");
                    return false;
                }

                var reopen = reopenItems[0];
                var reopenId = (int)reopen.Tag!;
                reopen.PerformClick();

                if (!PumpUntil(() => form.Engine.CurrentSubtitleTrack == reopenId, 8000))
                {
                    Log(13, "字幕重开：关了字幕之后再也打不开"
                            + $"（点了「{reopen.Text}」，现在 第 {form.Engine.CurrentSubtitleTrack} 条，"
                            + $"期望 {reopenId}；引擎里 {form.Engine.GetSubtitleTracks().Count} 条；"
                            + $"菜单：{DescribeTrackMenu(subtitleMenu)}）");
                    return false;
                }

                // 再关回去：下一段"重新打开还是关的"要用到这份记忆
                subtitleRoot = FindTopMenuItem(form, "字幕");
                subtitleMenu = subtitleRoot == null ? null : FindMenuItem(subtitleRoot.DropDownItems, "字幕轨道");
                var offAgain = subtitleMenu == null ? null : FindMenuItem(subtitleMenu.DropDownItems, "关闭字幕");

                if (offAgain == null)
                {
                    Log(13, "字幕重开：第二次找「关闭字幕」没找到"
                            + $"（菜单：{DescribeTrackMenu(subtitleMenu)}）");
                    return false;
                }

                offAgain.PerformClick();
                PumpMessages(300);

                if (form.Engine.CurrentSubtitleTrack != -1)
                {
                    Log(13, "字幕重开：第二次点「关闭字幕」没关掉"
                            + $"（当前 {form.Engine.CurrentSubtitleTrack}）");
                    return false;
                }

                // ---- V：关掉之后再按一次要能打开（用户报的"字幕关了打不开"）----
                if (FindMenuItem(subtitleRoot!.DropDownItems, "打开字幕") == null)
                {
                    Log(13, "字幕开关：关掉字幕之后，「字幕」菜单第一项还写着「关闭字幕」——"
                            + "再点它一次还是关，用户当然以为坏了");
                    return false;
                }

                form.ToggleSubtitles();
                PumpMessages(400);

                if (form.Engine.CurrentSubtitleTrack != reopenId)
                {
                    Log(13, "字幕开关：按 V 之后字幕没有回到刚才那条"
                            + $"（现在 第 {form.Engine.CurrentSubtitleTrack} 条，期望 {reopenId}）");
                    return false;
                }

                if (FindMenuItem(subtitleRoot.DropDownItems, "关闭字幕") == null)
                {
                    Log(13, "字幕开关：打开之后「字幕」菜单第一项没变回「关闭字幕」");
                    return false;
                }

                // 再按一次 V 关掉：下一段"重新打开还是关的"要用这份记忆
                form.ToggleSubtitles();
                PumpMessages(400);

                if (form.Engine.CurrentSubtitleTrack != -1)
                {
                    Log(13, "字幕开关：再按一次 V 没关掉"
                            + $"（现在 {form.Engine.CurrentSubtitleTrack}）");
                    return false;
                }

                form.Close();
                PumpMessages(300);
            }

            using (var form = new 播放器.MainForm(new[] { clip }))
            {
                form.Show();

                if (!PumpUntil(() => form.Engine.HasMedia && form.Engine.CurrentSubtitleTrack == -1, 20000))
                {
                    Log(13, "字幕记忆：上次特意关掉了字幕，重新打开却又自己选上了"
                            + $"（现在 第 {form.Engine.CurrentSubtitleTrack} 条；HasMedia={form.Engine.HasMedia}）");
                    return false;
                }

                // libvlc 有时会在播放开始后自己选一条字幕：等一会儿再说，别被瞬时值骗了
                PumpMessages(1500);

                if (form.Engine.CurrentSubtitleTrack != -1)
                {
                    Log(13, "字幕记忆：刚恢复成关闭，过一会儿字幕又自己打开了"
                            + $"（现在 第 {form.Engine.CurrentSubtitleTrack} 条；HasMedia={form.Engine.HasMedia}）");
                    return false;
                }

                form.Close();
                PumpMessages(300);
            }

            // ---- 1.51.0：外挂字幕按文件记住，外挂优先；V 临时，改选内嵌才清 ----
            var sidecar = Path.Combine(AppContext.BaseDirectory, "smoke-remembered-side.srt");
            File.WriteAllText(sidecar, "1\n00:00:00,000 --> 00:00:03,000\n외부 자막\n");

            try
            {
                int embeddedCount;
                int? externalId;

                using (var form = new 播放器.MainForm(new[] { clip }))
                {
                    form.Show();

                    if (!PumpUntil(() => form.Engine.HasMedia && form.Engine.GetSubtitleTracks().Count >= 2, 20000))
                    {
                        Log(13, "外挂字幕记忆：第一段没等到内嵌字幕轨");
                        return false;
                    }

                    embeddedCount = form.Engine.GetSubtitleTracks().Count;

                    if (!form.LoadExternalSubtitleForTest(sidecar))
                    {
                        Log(13, "外挂字幕记忆：真实视频加载本地外挂字幕失败");
                        return false;
                    }

                    if (!PumpUntil(() => form.Engine.GetSubtitleTracks().Count > embeddedCount, 8000) ||
                        !form.History.TryGetExternalSubtitle(clip, out var remembered) ||
                        !string.Equals(remembered, Path.GetFullPath(sidecar), StringComparison.OrdinalIgnoreCase))
                    {
                        Log(13, "外挂字幕记忆：加载成功却没有记下完整路径"
                                + $"（轨道 {form.Engine.GetSubtitleTracks().Count}/{embeddedCount}，"
                                + $"记住 {(form.History.TryGetExternalSubtitle(clip, out var diagnostic) ? diagnostic : "null")}）");
                        return false;
                    }

                    if (!PumpUntil(() =>
                        {
                            var id = form.ExternalSubtitleTrackForTest;
                            return id.HasValue && form.Engine.CurrentSubtitleTrack == id.Value;
                        }, 8000))
                    {
                        Log(13, "外挂字幕记忆：加载成功后外挂轨道没有成为当前字幕，或没认出它的 id"
                                + $"（记录 {form.ExternalSubtitleTrackForTest?.ToString() ?? "null"}，"
                                + $"当前 {form.Engine.CurrentSubtitleTrack}）");
                        return false;
                    }

                    externalId = form.ExternalSubtitleTrackForTest;

                    // V 是临时开关：关了再开不能把刚记住的路径删掉。
                    form.ToggleSubtitles();
                    PumpMessages(250);
                    form.ToggleSubtitles();
                    PumpMessages(250);

                    if (form.Engine.CurrentSubtitleTrack != externalId.Value ||
                        !form.History.TryGetExternalSubtitle(clip, out _))
                    {
                        Log(13, "外挂字幕记忆：按 V 临时开关改动或清掉了外挂记忆");
                        return false;
                    }

                    form.Close();
                    PumpMessages(300);
                }

                // 外挂文件暂时不在：不清记忆，退回内嵌 -1（前一段特意关字幕），并说明原因。
                File.Delete(sidecar);

                using (var missing = new 播放器.MainForm(new[] { clip }))
                {
                    missing.Show();

                    if (!PumpUntil(() => missing.Engine.HasMedia && missing.Engine.CurrentSubtitleTrack == -1, 20000))
                    {
                        Log(13, "外挂字幕记忆：记住的外挂文件不在时没有回退内嵌的“关闭字幕”");
                        return false;
                    }

                    PumpMessages(500);

                    var log = (AppLog.FilePath == null || !File.Exists(AppLog.FilePath))
                        ? string.Empty
                        : File.ReadAllText(AppLog.FilePath);

                    if (!missing.History.TryGetExternalSubtitle(clip, out _) ||
                        !log.Contains("记住的外挂字幕不在磁盘上", StringComparison.Ordinal))
                    {
                        Log(13, "外挂字幕记忆：文件暂时不在就删掉了记忆，或日志里没有说明已回退");
                        return false;
                    }

                    missing.Close();
                    PumpMessages(300);
                }

                File.WriteAllText(sidecar, "1\n00:00:00,000 --> 00:00:03,000\n외부 자막\n");

                using (var restored = new 播放器.MainForm(new[] { clip }))
                {
                    restored.Show();

                    if (!PumpUntil(() => restored.Engine.HasMedia &&
                                         restored.Engine.GetSubtitleTracks().Count > embeddedCount, 20000))
                    {
                        Log(13, "外挂字幕记忆：文件回来之后没有再自动加载上次的外挂字幕");
                        return false;
                    }

                    PumpMessages(500);
                    var chosenExternal = restored.ExternalSubtitleTrackForTest;

                    if (!chosenExternal.HasValue ||
                        restored.Engine.CurrentSubtitleTrack != chosenExternal.Value)
                    {
                        Log(13, "外挂字幕记忆：重新加载后当前启用的不是记住的外挂轨道（可能被内嵌 -1 压回）");
                        return false;
                    }

                    var root = FindTopMenuItem(restored, "字幕");
                    var tracks = root == null ? null : FindMenuItem(root.DropDownItems, "字幕轨道");
                    var embedded = tracks?.DropDownItems.OfType<ToolStripMenuItem>()
                        .FirstOrDefault(item => item.Tag is int id && id != chosenExternal.Value);

                    if (embedded == null)
                    {
                        Log(13, "外挂字幕记忆：菜单里找不到可切换的内嵌字幕轨");
                        return false;
                    }

                    var embeddedId = (int)embedded.Tag!;
                    embedded.PerformClick();

                    var cleared = PumpUntil(() => restored.Engine.CurrentSubtitleTrack == embeddedId &&
                                                  !restored.History.TryGetExternalSubtitle(clip, out _), 8000);
                    restored.History.TryGetTracks(clip, out _, out var chosenEmbedded);

                    if (!cleared || chosenEmbedded != embeddedId)
                    {
                        Log(13, "外挂字幕记忆：明确改选内嵌字幕后没有清掉外挂记忆，或没记下内嵌 id");
                        return false;
                    }

                    restored.Close();
                    PumpMessages(300);
                }

                using (var afterChoice = new 播放器.MainForm(new[] { clip }))
                {
                    afterChoice.Show();

                    if (!PumpUntil(() => afterChoice.Engine.HasMedia, 20000))
                    {
                        Log(13, "外挂字幕记忆：改选内嵌后重启没有播起来");
                        return false;
                    }

                    PumpMessages(1200);

                    if (afterChoice.Engine.GetSubtitleTracks().Count > embeddedCount ||
                        !afterChoice.History.TryGetTracks(clip, out _, out var savedSubtitle) ||
                        savedSubtitle == null || savedSubtitle.Value < 0)
                    {
                        Log(13, "外挂字幕记忆：改选内嵌之后外挂又回来了，或内嵌记忆丢了");
                        return false;
                    }

                    // 把这段留下的记忆收回“关闭字幕”，与测试前口径一致，不影响后面的视频检查。
                    afterChoice.History.ClearExternalSubtitle(clip);
                    afterChoice.History.RecordTracks(clip, null, -1);
                    afterChoice.History.Save();
                    afterChoice.Close();
                    PumpMessages(300);
                }

                Log(13, "外挂字幕记忆正常：成功加载才记绝对路径、重开自动恢复且压过内嵌关闭、V 不改记忆、"
                        + "文件暂时不在只回退不删记录、改选内嵌后清掉外挂记忆");
            }
            finally
            {
                TryDelete(sidecar);
            }

            return true;
        }
    }
}

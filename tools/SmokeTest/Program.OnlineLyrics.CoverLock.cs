using System.Drawing;
using 播放器.Core;

// 检查点 16 的新一段（1.39.0）：手选封面锁定。
//
// 用一张带内嵌封面的 mp3 当"本地封面"，再让假 LrcApi 返回另一张封面：
// 手选之后重新加载必须显示手选那张；「改回本地封面」必须回到内嵌封面，且不碰歌词。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckManualCoverEndToEnd()
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "smoke-online-cover-lock");
            TryDeleteDirectory(folder);
            Directory.CreateDirectory(folder);

            var media = Path.Combine(folder, "封面锁定.mp3");
            WriteCoverMp3(media, Color.Blue);

            var localTags = TagReader.Read(media);
            var localCover = localTags.CoverArt;

            if (localCover is not { Length: > 0 } || !LrcApi.LooksLikeImage(localCover))
            {
                Log(16, "手选封面锁定：造出来的本地内嵌封面读不回来");
                return false;
            }

            using var server = new FakeLrcApiServer();

            try
            {
                using var form = new 播放器.MainForm(Array.Empty<string>());

                form.Show();
                PumpMessages(400);

                var settings = SettingsOf(form);
                settings.OnlineLookup = false;
                settings.LrcApiBaseUrl = server.BaseUrl;
                settings.LrcApiToken = string.Empty;

                form.ApplyMetadata(media, TagReader.Read(media), LyricsDocument.Empty);
                PumpMessages(200);

                if (!SessionOf(form).Tags.HasCoverArt ||
                    !SessionOf(form).Tags.CoverArt!.SequenceEqual(localCover))
                {
                    Log(16, "手选封面锁定：加载时没有用上本地内嵌封面");
                    return false;
                }

                var search = form.SearchOnlineCandidatesForTest().GetAwaiter().GetResult();
                var hit = search.Value?.FirstOrDefault(item => item.Id == "2");

                if (!search.Ok || hit == null)
                {
                    Log(16, "手选封面锁定：假服务没有返回可用的第二条候选（" + search.Message + "）");
                    return false;
                }

                if (!form.ApplyOnlineCandidateForTest(media, hit, useLyrics: false, useCover: true)
                        .GetAwaiter().GetResult())
                {
                    Log(16, "手选封面锁定：手选封面没有应用成功（状态栏：「" + form.StatusText + "」）");
                    return false;
                }

                PumpMessages(250);

                var manualCover = SessionOf(form).Tags.CoverArt;

                if (manualCover is not { Length: > 0 } ||
                    manualCover.SequenceEqual(localCover) ||
                    !LrcApi.LooksLikeImage(manualCover))
                {
                    Log(16, "手选封面锁定：应用之后当前封面不是候选那张");
                    return false;
                }

                if (!OnlineCacheOf(form).TryReadCover(
                        media, out var cached, out _, out var manualFlag) ||
                    cached == null ||
                    !manualFlag ||
                    !cached.SequenceEqual(manualCover))
                {
                    Log(16, "手选封面锁定：manual 标记 / 封面没有写进 online-cache");
                    return false;
                }

                // 本地仍然有内嵌封面，但手选缓存必须赢。
                form.ApplyMetadata(media, TagReader.Read(media), LyricsDocument.Empty);
                PumpMessages(250);

                if (SessionOf(form).Tags.CoverArt == null ||
                    !SessionOf(form).Tags.CoverArt.SequenceEqual(manualCover))
                {
                    Log(16, "手选封面锁定：重新加载时本地内嵌封面压过了手选封面");
                    return false;
                }

                form.RefreshOnlineLookupMenu();

                var useLocal = form.MenuOnlineLookupUseLocalCover;

                if (useLocal == null || !useLocal.Enabled ||
                    !useLocal.Text.Contains("手选", StringComparison.Ordinal))
                {
                    Log(16, "手选封面锁定：有手选缓存时「改回本地封面」没有出现 / 不可用");
                    return false;
                }

                if (!form.UseLocalCoverForTest())
                {
                    Log(16, "手选封面锁定：点「改回本地封面」没有走通（状态栏：「" + form.StatusText + "」）");
                    return false;
                }

                PumpMessages(250);

                if (SessionOf(form).Tags.CoverArt == null ||
                    !SessionOf(form).Tags.CoverArt.SequenceEqual(localCover))
                {
                    Log(16, "手选封面锁定：改回本地之后显示的不是内嵌封面");
                    return false;
                }

                if (useLocal.Enabled)
                {
                    Log(16, "手选封面锁定：改回本地之后菜单还写着有手选缓存");
                    return false;
                }

                if (OnlineCacheOf(form).TryReadCover(media, out _, out _))
                {
                    Log(16, "手选封面锁定：改回本地之后手选封面还留在 online-cache");
                    return false;
                }

                // 再加载一次仍是本地；不能一刷新又把刚才清掉的手选捡回来。
                form.ApplyMetadata(media, TagReader.Read(media), LyricsDocument.Empty);
                PumpMessages(200);

                if (SessionOf(form).Tags.CoverArt == null ||
                    !SessionOf(form).Tags.CoverArt.SequenceEqual(localCover))
                {
                    Log(16, "手选封面锁定：改回本地之后再加载又不是本地封面了");
                    return false;
                }

                // 手选存在时不该再为封面联网。
                if (!form.ApplyOnlineCandidateForTest(media, hit, useLyrics: false, useCover: true)
                        .GetAwaiter().GetResult())
                {
                    Log(16, "手选封面锁定：重新手选封面失败");
                    return false;
                }

                // 本地歌词也在，才验得清“没有为封面联网”；否则缺歌词的请求会混进来。
                File.WriteAllText(
                    Path.ChangeExtension(media, ".lrc"),
                    "[00:00.00]本地第一句",
                    new UTF8Encoding(false));

                settings.OnlineLookup = true;
                var before = server.RequestCount;

                form.ApplyMetadata(
                    media,
                    TagReader.Read(media),
                    LyricsDocument.Parse("[00:00.00]本地第一句", "本地歌词"));
                PumpMessages(500);

                if (server.RequestCount > before)
                {
                    Log(16, $"手选封面锁定：手选封面存在时又联网了（{before} → {server.RequestCount}）");
                    return false;
                }

                Log(16, "手选封面锁定正常：手选封面压过本地内嵌封面、写盘带 manual、"
                        + "「改回本地封面」恢复内嵌封面且不碰歌词、下次加载仍是本地、"
                        + "手选存在时不再为封面联网");
                return true;
            }
            catch (Exception ex)
            {
                Log(16, "手选封面锁定检查失败: " + ex.Message);
                return false;
            }
            finally
            {
                TryDeleteDirectory(folder);
            }
        }
    }
}

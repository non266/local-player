using LyricHit = 播放器.Core.LrcApi.LyricHit;

// 在线歌词 / 封面候选手选（1.36.0）：主窗体端到端。
// 从 Program.OnlineLyrics.Candidates.cs 拆出来，保持每个冒烟分部不超过 500 行。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckOnlineCandidateEndToEnd()
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "smoke-online-candidates");
            TryDeleteDirectory(folder);
            Directory.CreateDirectory(folder);

            var media = Path.Combine(folder, "候选测试曲目.wav");
            WriteWav(media, seconds: 2, frequency: 440);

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

                var tags = new MediaTags
                {
                    Title = "测试歌曲",
                    Artist = "测试歌手",
                    Album = "测试专辑"
                };

                form.ApplyMetadata(media, tags, LyricsDocument.Empty);
                PumpMessages(200);

                form.RefreshOnlineLookupMenu();

                var choose = form.MenuOnlineLookupChoose;

                if (choose == null || !choose.Enabled ||
                    !choose.Text.Contains("候选", StringComparison.Ordinal))
                {
                    Log(16, "在线候选：主菜单里没有可用的「从候选里手选…」");
                    return false;
                }

                var search = form.SearchOnlineCandidatesForTest().GetAwaiter().GetResult();

                if (!search.Ok || search.Value == null || search.Value.Count != 2)
                {
                    Log(16, "在线候选：窗体搜索没有拿到两条候选（" + search.Message + "）");
                    return false;
                }

                var wrong = search.Value.FirstOrDefault(hit => hit.Id == "1");
                var right = search.Value.FirstOrDefault(hit => hit.Id == "2");

                if (wrong == null || right == null)
                {
                    Log(16, "在线候选：窗体搜索结果里缺 id 1 / 2");
                    return false;
                }

                if (!form.ApplyOnlineCandidateForTest(media, wrong, useLyrics: true, useCover: false)
                        .GetAwaiter().GetResult())
                {
                    Log(16, "在线候选：手选第一条没有应用成功（状态栏：「" + form.StatusText + "」）");
                    return false;
                }

                PumpMessages(200);

                var firstLyrics = SessionOf(form).Lyrics;

                if (firstLyrics.Lines.Count == 0 ||
                    firstLyrics.Lines[0].Text != "错的那一条" ||
                    !firstLyrics.Source!.Contains("手动选择", StringComparison.Ordinal))
                {
                    Log(16, "在线候选：手选第一条之后，侧栏没有用第一条的歌词 / 来源没写手动选择");
                    return false;
                }

                if (!OnlineCacheOf(form).TryReadLyrics(media, out var cachedWrong) ||
                    cachedWrong == null ||
                    cachedWrong.Lines.Count == 0 ||
                    cachedWrong.Lines[0].Text != "错的那一条" ||
                    cachedWrong.Source == null ||
                    !cachedWrong.Source.Contains("手动选择", StringComparison.Ordinal))
                {
                    Log(16, "在线候选：手选歌词没有写进 online-cache（或来源没写手动选择）");
                    return false;
                }

                if (!form.ApplyOnlineCandidateForTest(media, right, useLyrics: true, useCover: true)
                        .GetAwaiter().GetResult())
                {
                    Log(16, "在线候选：手选第二条 + 封面没有应用成功（状态栏：「" + form.StatusText + "」）");
                    return false;
                }

                PumpMessages(300);

                var secondLyrics = SessionOf(form).Lyrics;
                var secondTags = SessionOf(form).Tags;

                if (secondLyrics.Lines.Count == 0 ||
                    secondLyrics.Lines[0].Text != "在线第一句" ||
                    !secondTags.HasCoverArt ||
                    !LrcApi.LooksLikeImage(secondTags.CoverArt))
                {
                    Log(16, "在线候选：手选第二条之后，歌词或封面没有换成选中的那条");
                    return false;
                }

                if (!OnlineCacheOf(form).TryReadLyrics(media, out var cachedSecond, out var manualFlag) ||
                    cachedSecond == null || !manualFlag)
                {
                    Log(16, "在线候选：手选歌词的 manual 标记没有写进 online-cache");
                    return false;
                }

                if (!OnlineCacheOf(form).TryReadCover(media, out var cachedCover, out _) ||
                    cachedCover == null || !LrcApi.LooksLikeImage(cachedCover))
                {
                    Log(16, "在线候选：手选封面没有写进 online-cache");
                    return false;
                }

                // 只勾歌词：不能顺手把当前封面换掉
                var coverBefore = SessionOf(form).Tags.CoverArt;

                if (!form.ApplyOnlineCandidateForTest(media, right, useLyrics: true, useCover: false)
                        .GetAwaiter().GetResult())
                {
                    Log(16, "在线候选：只换歌词没有应用成功（状态栏：「" + form.StatusText + "」）");
                    return false;
                }

                if (!ReferenceEquals(coverBefore, SessionOf(form).Tags.CoverArt))
                {
                    Log(16, "在线候选：没有勾封面，当前封面却被换掉了");
                    return false;
                }

                // 只有封面、没有歌词的候选：只换封面，歌词保持原样
                var lyricsBeforeCoverOnly = SessionOf(form).Lyrics;
                var coverOnly = new LyricHit(
                    "9", "只有封面", "测试歌手", string.Empty, right.CoverUrl);

                if (SessionOf(form).Tags is MediaTags coverOnlyTags)
                {
                    coverOnlyTags.CoverArt = null;
                    coverOnlyTags.CoverMimeType = null;
                }

                OnlineOf(form).ClearCovers();

                if (!form.ApplyOnlineCandidateForTest(
                        media, coverOnly, useLyrics: false, useCover: true).GetAwaiter().GetResult())
                {
                    Log(16, "在线候选：只有封面的候选没有应用成功（状态栏：「" + form.StatusText + "」）");
                    return false;
                }

                if (!ReferenceEquals(lyricsBeforeCoverOnly, SessionOf(form).Lyrics) ||
                    !SessionOf(form).Tags.HasCoverArt)
                {
                    Log(16, "在线候选：只有封面的候选改到了歌词，或者封面没有应用");
                    return false;
                }

                // 恢复成“手选第二条”的状态，继续验缓存与再次进入
                if (!form.ApplyOnlineCandidateForTest(media, right, useLyrics: true, useCover: true)
                        .GetAwaiter().GetResult())
                {
                    Log(16, "在线候选：恢复手选第二条失败（状态栏：「" + form.StatusText + "」）");
                    return false;
                }

                PumpMessages(200);

                // 同一首再次进入：应当从缓存取，不再联网
                settings.OnlineLookup = true;
                form.ApplyMetadata(media, new MediaTags
                {
                    Title = "测试歌曲",
                    Artist = "测试歌手",
                    Album = "测试专辑"
                }, LyricsDocument.Empty);

                var before = server.RequestCount;
                PumpMessages(500);

                var cachedLyrics = SessionOf(form).Lyrics;

                if (server.RequestCount > before)
                {
                    Log(16, $"在线候选：手选结果再次切回同一首时又联网了（{before} → {server.RequestCount}）");
                    return false;
                }

                if (cachedLyrics.Lines.Count == 0 ||
                    cachedLyrics.Lines[0].Text != "在线第一句" ||
                    !cachedLyrics.Source!.Contains("手动选择", StringComparison.Ordinal))
                {
                    Log(16, "在线候选：再次切回同一首时，没有从缓存取回手选的那条");
                    return false;
                }

                // 封面下载失败：歌词仍保留
                settings.OnlineLookup = false;
                server.ServeCoverImage = false;

                if (SessionOf(form).Tags is MediaTags currentTags)
                {
                    currentTags.CoverArt = null;
                    currentTags.CoverMimeType = null;
                }

                OnlineOf(form).ClearCovers();

                var coverFailed = form.ApplyOnlineCandidateForTest(
                    media, right, useLyrics: true, useCover: true).GetAwaiter().GetResult();

                PumpMessages(200);

                if (!coverFailed || SessionOf(form).Tags.HasCoverArt)
                {
                    Log(16, "在线候选：封面下载失败时，歌词没有保留，或者封面不该被设置");
                    return false;
                }

                if (!form.StatusText.Contains("封面", StringComparison.Ordinal) ||
                    !form.StatusText.Contains("失败", StringComparison.Ordinal))
                {
                    Log(16, "在线候选：封面下载失败没有在状态栏说清楚（「" + form.StatusText + "」）");
                    return false;
                }

                server.ServeCoverImage = true;

                // 1.38.0：手选歌词反过来压过本地；但必须能一键改回本地。
                var localFile = Path.ChangeExtension(media, ".lrc");
                File.WriteAllText(localFile, "[00:00.00]本地第一句");
                var local = LyricsDocument.Parse("[00:00.00]本地第一句", "本地歌词");

                settings.OnlineLookup = true;
                form.ApplyMetadata(media, new MediaTags
                {
                    Title = "测试歌曲",
                    Artist = "测试歌手",
                    Album = "测试专辑"
                }, local);

                PumpMessages(250);

                var manualWins = SessionOf(form).Lyrics;

                if (manualWins.Lines.Count == 0 || manualWins.Lines[0].Text != "在线第一句")
                {
                    Log(16, "在线候选：本地歌词压过了手选缓存（1.38.0 应优先手选）");
                    return false;
                }

                var useLocal = form.MenuOnlineLookupUseLocal;

                if (useLocal == null || !useLocal.Enabled ||
                    !useLocal.Text.Contains("手选", StringComparison.Ordinal))
                {
                    Log(16, "在线候选：有手选缓存时「改回本地歌词」没有出现 / 不可用");
                    return false;
                }

                if (!form.UseLocalLyricsForTest())
                {
                    Log(16, "在线候选：点「改回本地歌词」没有走通（状态栏：「" + form.StatusText + "」）");
                    return false;
                }

                PumpMessages(250);

                var localLyrics = SessionOf(form).Lyrics;

                if (localLyrics.Lines.Count == 0 || localLyrics.Lines[0].Text != "本地第一句")
                {
                    Log(16, "在线候选：改回本地之后显示的不是本地歌词");
                    return false;
                }

                if (useLocal.Enabled)
                {
                    Log(16, "在线候选：改回本地之后菜单还写着有手选缓存");
                    return false;
                }

                if (OnlineCacheOf(form).TryReadLyrics(media, out _))
                {
                    Log(16, "在线候选：改回本地之后手选歌词还留在 online-cache");
                    return false;
                }

                // 再加载一次仍然是本地；不能一刷新又把刚才清掉的手选捡回来。
                form.ApplyMetadata(media, new MediaTags
                {
                    Title = "测试歌曲",
                    Artist = "测试歌手",
                    Album = "测试专辑"
                }, local);

                PumpMessages(200);

                if (SessionOf(form).Lyrics.Lines.Count == 0 ||
                    SessionOf(form).Lyrics.Lines[0].Text != "本地第一句")
                {
                    Log(16, "在线候选：改回本地之后再加载又不是本地歌词了");
                    return false;
                }

                // 这里只是复用同一个窗体检查"没地址"的失败路径；地址在上一段仍有效，
                // 所以先清掉再恢复。
                settings.LrcApiBaseUrl = string.Empty;
                var noAddress = form.SearchOnlineCandidatesForTest().GetAwaiter().GetResult();

                if (noAddress.Ok || !noAddress.Message.Contains("地址", StringComparison.Ordinal))
                {
                    Log(16, "在线候选：没填服务地址时没有拒绝搜索并说明原因");
                    return false;
                }

                settings.LrcApiBaseUrl = server.BaseUrl;
                return true;
            }
            catch (Exception ex)
            {
                Log(16, "在线候选检查失败: " + ex.Message);
                return false;
            }
            finally
            {
                TryDeleteDirectory(folder);
            }
        }
    }
}

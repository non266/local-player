// 在线歌词手动搜索（1.40.0）：查询模型、查询窗口、假服务器收到的查询、主窗体入口。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckOnlineManualSearch()
        {
            if (!CheckOnlineSearchQueryCore()) return false;
            if (!CheckOnlineSearchDialog()) return false;
            if (!CheckOnlineManualSearchEndToEnd()) return false;

            Log(16, "在线歌词手动搜索正常：查询去空格 / 至少一项 / 200 字符与控制字符校验、"
                    + "默认从标签和文件名回退、查询窗口取消不改结果、"
                    + "主菜单入口可用、假服务器收到改过的 title / artist、"
                    + "选中的候选仍按手选缓存应用、没填地址时明确拒绝");
            return true;
        }

        private static bool CheckOnlineSearchQueryCore()
        {
            if (OnlineSearchQuery.TryCreate("   ", "", null, out _, out var emptyError) ||
                !emptyError.Contains("至少", StringComparison.Ordinal))
            {
                Log(16, "手动搜索：三项全空时没有拒绝，或没说清至少填一项");
                return false;
            }

            if (!OnlineSearchQuery.TryCreate(
                    " 海阔天空 ", "  ", " Beyond ", out var query, out var error) ||
                query == null || query.Title != "海阔天空" ||
                query.Album != null || query.Artist != "Beyond" ||
                query.Describe != "海阔天空 / Beyond")
            {
                Log(16, "手动搜索：查询去空格 / 空项处理 / Describe 不对（" + error + "）");
                return false;
            }

            if (OnlineSearchQuery.TryCreate(
                    new string('长', OnlineSearchQuery.MaximumLength + 1), null, null,
                    out _, out _))
            {
                Log(16, "手动搜索：超过 200 字符的查询没有被拒绝");
                return false;
            }

            if (OnlineSearchQuery.TryCreate("a\u0001b", null, null, out _, out _))
            {
                Log(16, "手动搜索：控制字符没有被拒绝");
                return false;
            }

            var fromTags = OnlineSearchQuery.FromTags(
                null, "专辑", "歌手", "文件名");

            if (fromTags.Title != "文件名" || fromTags.Album != "专辑" ||
                fromTags.Artist != "歌手")
            {
                Log(16, "手动搜索：默认查询没有按标签 / 文件名回退");
                return false;
            }

            return true;
        }

        private static bool CheckOnlineSearchDialog()
        {
            using var dialog = new OnlineSearchDialog("测试歌曲", "测试专辑", "测试歌手");

            dialog.Show();
            PumpMessages(150);

            var prefilled = dialog.BuildQueryForTest();

            if (prefilled == null || prefilled.Title != "测试歌曲" ||
                prefilled.Album != "测试专辑" || prefilled.Artist != "测试歌手")
            {
                Log(16, "手动搜索窗口：没有用传入的标签预填查询");
                return false;
            }

            dialog.SetFieldsForTest("  ", "", null);

            if (dialog.BuildQueryForTest() != null ||
                !dialog.ErrorForTest.Contains("至少", StringComparison.Ordinal))
            {
                Log(16, "手动搜索窗口：全空查询没有报错");
                return false;
            }

            dialog.SetFieldsForTest(" 海阔天空 ", "", " Beyond ");

            var built = dialog.BuildQueryForTest();

            if (built == null || built.Title != "海阔天空" ||
                built.Artist != "Beyond" || built.Album != null)
            {
                Log(16, "手动搜索窗口：合法查询没有正确返回");
                return false;
            }

            dialog.CancelForTest();

            if (dialog.ResultForTest != null)
            {
                Log(16, "手动搜索窗口：取消之后仍带出了查询");
                return false;
            }

            return true;
        }

        private static bool CheckOnlineManualSearchEndToEnd()
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "smoke-online-manual");
            TryDeleteDirectory(folder);
            Directory.CreateDirectory(folder);

            var media = Path.Combine(folder, "手动搜索曲目.wav");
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

                form.ApplyMetadata(media, new MediaTags
                {
                    Title = "旧标题",
                    Artist = "旧歌手",
                    Album = "旧专辑"
                }, LyricsDocument.Empty);

                PumpMessages(200);
                form.RefreshOnlineLookupMenu();

                var menu = form.MenuOnlineLookupSearch;

                if (menu == null || !menu.Enabled ||
                    !menu.Text.Contains("歌名", StringComparison.Ordinal))
                {
                    Log(16, "手动搜索：主菜单里没有可用的「按歌名 / 歌手搜索…」");
                    return false;
                }

                if (!OnlineSearchQuery.TryCreate(
                        "海阔天空", null, "Beyond", out var query, out var queryError) ||
                    query == null)
                {
                    Log(16, "手动搜索：准备查询失败：" + queryError);
                    return false;
                }

                var before = server.RequestCount;

                var result = form.SearchOnlineCandidatesForQueryForTest(query)
                    .GetAwaiter().GetResult();

                if (!result.Ok || result.Value == null || result.Value.Count != 2)
                {
                    Log(16, "手动搜索：窗体没有按改过的查询拿到候选（" + result.Message + "）");
                    return false;
                }

                if (server.RequestCount <= before)
                {
                    Log(16, "手动搜索：查询没有真的发出请求");
                    return false;
                }

                var path = server.Paths.LastOrDefault() ?? string.Empty;

                if (!path.Contains("title=" + Uri.EscapeDataString("海阔天空"), StringComparison.Ordinal) ||
                    !path.Contains("artist=" + Uri.EscapeDataString("Beyond"), StringComparison.Ordinal))
                {
                    Log(16, "手动搜索：假服务器收到的不是改过的曲名 / 歌手（" + path + "）");
                    return false;
                }

                var hit = result.Value.FirstOrDefault(item => item.Id == "2");

                if (hit == null)
                {
                    Log(16, "手动搜索：候选里缺 id 2");
                    return false;
                }

                if (!form.ApplyOnlineCandidateForTest(media, hit, useLyrics: true, useCover: false)
                        .GetAwaiter().GetResult())
                {
                    Log(16, "手动搜索：选中候选之后没有应用成功（状态栏：「"
                            + form.StatusText + "」）");
                    return false;
                }

                PumpMessages(200);

                var lyrics = SessionOf(form).Lyrics;

                if (lyrics.Lines.Count == 0 ||
                    lyrics.Lines[0].Text != "在线第一句" ||
                    !lyrics.Source!.Contains("手动选择", StringComparison.Ordinal))
                {
                    Log(16, "手动搜索：候选歌词没有按手选路径应用");
                    return false;
                }

                if (!OnlineCacheOf(form).TryReadLyrics(
                        media, out var cached, out var manual) ||
                    cached == null || !manual)
                {
                    Log(16, "手动搜索：结果没有以 manual 标记写进 online-cache");
                    return false;
                }

                // 视频 / 空列表：手动搜索入口不可用（与 1.36 手选边界一致）。
                var video = Path.Combine(folder, "手动搜索视频.mp4");
                File.WriteAllBytes(video, new byte[] { 0x00, 0x00, 0x00, 0x18 });

                form.ApplyMetadata(video, new MediaTags(), LyricsDocument.Empty);
                PumpMessages(150);
                form.RefreshOnlineLookupMenu();

                if (menu.Enabled)
                {
                    Log(16, "手动搜索：当前是视频，菜单入口却仍可用");
                    return false;
                }

                if (form.TryGetOnlineCandidatePathForTest(out _))
                {
                    Log(16, "手动搜索：当前是视频，查询入口却仍返回可用");
                    return false;
                }

                form.ApplyMetadata(string.Empty, new MediaTags(), LyricsDocument.Empty);
                PumpMessages(150);
                form.RefreshOnlineLookupMenu();

                if (menu.Enabled)
                {
                    Log(16, "手动搜索：没有当前曲目时菜单入口仍可用");
                    return false;
                }

                if (form.TryGetOnlineCandidatePathForTest(out _))
                {
                    Log(16, "手动搜索：没有当前曲目时查询入口却仍返回可用");
                    return false;
                }

                form.ApplyMetadata(media, new MediaTags
                {
                    Title = "旧标题",
                    Artist = "旧歌手",
                    Album = "旧专辑"
                }, LyricsDocument.Empty);
                PumpMessages(150);
                form.RefreshOnlineLookupMenu();

                // 没填地址：要拒绝并说明，不再发请求。
                settings.LrcApiBaseUrl = string.Empty;

                var beforeMissing = server.RequestCount;
                var missing = form.SearchOnlineCandidatesForQueryForTest(query)
                    .GetAwaiter().GetResult();

                if (missing.Ok ||
                    !missing.Message.Contains("地址", StringComparison.Ordinal) ||
                    server.RequestCount != beforeMissing)
                {
                    Log(16, "手动搜索：没填地址时没有拒绝 / 说清原因 / 仍在发请求");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                Log(16, "手动搜索检查失败: " + ex.Message);
                return false;
            }
            finally
            {
                TryDeleteDirectory(folder);
            }
        }
    }
}

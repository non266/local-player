using LyricHit = 播放器.Core.LrcApi.LyricHit;

// 在线歌词 / 封面的“从候选里手选”（1.36.0）。
//
// 自动路径仍然挑最像的一条；这里只验“用户自己选的那一条会不会被应用、写缓存、
// 下次优先取回”，以及取消 / 封面失败 / 本地歌词优先这些边界。

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>第 16 项的候选手选部分；并入现有在线歌词步骤，不新增运行步骤。</summary>
        private static bool CheckOnlineCandidateSelection()
        {
            if (!CheckOnlineCandidatesPure()) return false;
            if (!CheckOnlineCandidateDialog()) return false;
            if (!CheckOnlineCandidateEndToEnd()) return false;
            if (!CheckOnlineManualSearch()) return false;

            Log(16, "在线候选手选正常：候选按标题 / 歌手 / 时间轴排序并标推荐、"
                    + "选哪条就应用哪条（不会又退回自动推荐）、歌词预览与封面复选框默认值正确、"
                    + "手选歌词 / 封面写入 online-cache、再次切回同一首不联网、"
                    + "手选歌词优先于本地且可一键改回、自动缓存不会被标成手选、"
                    + "封面下载失败时歌词仍保留、取消与无歌词 / 无封面候选不会假装成功");
            return true;
        }

        private static bool CheckOnlineCandidatesPure()
        {
            using var server = new FakeLrcApiServer();

            var endpoint = new LrcApi.Endpoint(server.BaseUrl, null);

            var result = LrcApi.SearchCandidatesAsync(endpoint, "测试歌曲", "测试专辑", "测试歌手")
                .GetAwaiter().GetResult();

            if (!result.Ok || result.Value == null || result.Value.Count != 2)
            {
                Log(16, $"在线候选：搜索结果不对（成功 {result.Ok}、条数 {result.Value?.Count}：{result.Message}）");
                return false;
            }

            var hits = result.Value;
            var wrong = hits.FirstOrDefault(hit => hit.Id == "1");
            var right = hits.FirstOrDefault(hit => hit.Id == "2");

            if (wrong == null || right == null)
            {
                Log(16, "在线候选：假服务器返回的候选 id 不是 1 / 2");
                return false;
            }

            if (string.IsNullOrWhiteSpace(right.CoverUrl))
            {
                Log(16, "在线候选：第二条候选没有解析出封面地址");
                return false;
            }

            if (LrcApi.ScoreHit(right, "测试歌曲", "测试歌手") <=
                LrcApi.ScoreHit(wrong, "测试歌曲", "测试歌手"))
            {
                Log(16, "在线候选：带时间轴且歌手匹配的候选没有排在前面");
                return false;
            }

            if (LrcApi.PickBest(hits, "测试歌曲", "测试歌手")?.Id != "2")
            {
                Log(16, "在线候选：自动推荐没有仍然挑中原来那条（PickBest 回归）");
                return false;
            }

            var parsedWrong = LrcApi.ParseHitLyrics(wrong);
            var parsedRight = LrcApi.ParseHitLyrics(right);

            if (parsedWrong == null || parsedRight == null ||
                !parsedWrong.Source!.Contains("手动选择", StringComparison.Ordinal) ||
                !parsedRight.Source!.Contains("手动选择", StringComparison.Ordinal))
            {
                Log(16, "在线候选：候选歌词没有解析出来，或者来源里没有写「手动选择」");
                return false;
            }

            if (parsedWrong.Lines.Count == 0 || parsedWrong.Lines[0].Text != "错的那一条" ||
                parsedRight.Lines.Count == 0 || parsedRight.Lines[0].Text != "在线第一句")
            {
                Log(16, "在线候选：候选歌词内容不对（选错版本时会被测不出来）");
                return false;
            }

            if (LrcApi.ParseHitLyrics(new LyricHit("empty", "空", "空", string.Empty, null)) != null)
            {
                Log(16, "在线候选：空歌词被解析成了一份可用歌词");
                return false;
            }

            var image = LrcApi.DownloadCoverAsync(right.CoverUrl, endpoint).GetAwaiter().GetResult();

            if (!image.Ok || image.Value == null || !LrcApi.LooksLikeImage(image.Value))
            {
                Log(16, "在线候选：候选封面没有下载到图片（" + image.Message + "）");
                return false;
            }

            var htmlCover = LrcApi.DownloadCoverAsync(
                    server.BaseUrl + "/cover.html", endpoint)
                .GetAwaiter().GetResult();

            if (htmlCover.Ok)
            {
                Log(16, "在线候选：HTML 错误页被当成了封面图");
                return false;
            }

            server.ServeCoverImage = false;

            var failed = LrcApi.DownloadCoverAsync(right.CoverUrl, endpoint).GetAwaiter().GetResult();

            if (failed.Ok)
            {
                Log(16, "在线候选：封面图 404 时仍被当成成功");
                return false;
            }

            server.ServeCoverImage = true;

            var badUrl = LrcApi.DownloadCoverAsync("file:///C:/secret.txt", endpoint)
                .GetAwaiter().GetResult();

            if (badUrl.Ok)
            {
                Log(16, "在线候选：非 http(s) 的封面地址没有被拒绝");
                return false;
            }

            server.AlwaysFailLyrics = true;

            var serverError = LrcApi.SearchCandidatesAsync(endpoint, "测试歌曲", null, "测试歌手")
                .GetAwaiter().GetResult();

            if (serverError.Ok || !serverError.Message.Contains("500", StringComparison.Ordinal))
            {
                Log(16, "在线候选：服务端 500 没有被带进候选失败原因（" + serverError.Message + "）");
                return false;
            }

            server.AlwaysFailLyrics = false;

            var before = server.RequestCount;

            var noAddress = LrcApi.SearchCandidatesAsync(
                    new LrcApi.Endpoint(string.Empty, null), "测试歌曲", null, "测试歌手")
                .GetAwaiter().GetResult();

            if (noAddress.Ok ||
                !noAddress.Message.Contains("地址", StringComparison.Ordinal) ||
                server.RequestCount != before)
            {
                Log(16, "在线候选：没填服务地址时不该发请求，且要说清去填地址");
                return false;
            }

            return true;
        }

        private static bool CheckOnlineCandidateDialog()
        {
            var hits = new List<LyricHit>
            {
                new("1", "错版本", "别人", "[00:09.00]错的那一条"),
                new("2", "测试歌曲", "测试歌手",
                    "[00:01.00]在线第一句\n[00:03.00]在线第二句",
                    "http://127.0.0.1:1/cover.png")
            };

            using var dialog = new OnlineCandidateDialog(
                "测试歌曲", "测试歌手", hits, hasCurrentCover: false,
                serviceLabel: "http://127.0.0.1:1", totalCandidates: 2);

            dialog.Show();
            PumpMessages(150);

            if (dialog.CandidatesForTest.Count != 2 || dialog.SelectedForTest?.Id != "1")
            {
                Log(16, "在线候选窗口：默认没有选中排序后的第一条");
                return false;
            }

            if (!dialog.SelectForTest("1") || !dialog.UseLyricsForTest || dialog.UseCoverForTest ||
                !dialog.ApplyEnabledForTest ||
                !dialog.PreviewTextForTest.Contains("错的那一条", StringComparison.Ordinal))
            {
                Log(16, "在线候选窗口：选中无封面候选时，歌词 / 封面复选框或预览不对");
                return false;
            }

            if (!dialog.SelectForTest("2") || !dialog.UseLyricsForTest || !dialog.UseCoverForTest ||
                !dialog.ApplyEnabledForTest ||
                !dialog.PreviewTextForTest.Contains("在线第一句", StringComparison.Ordinal))
            {
                Log(16, "在线候选窗口：当前没有封面时，第二条候选没有默认勾上封面 / 预览没换");
                return false;
            }

            var choice = dialog.BuildChoiceForTest();

            if (choice == null || choice.Hit.Id != "2" || !choice.UseLyrics || !choice.UseCover)
            {
                Log(16, "在线候选窗口：确认时没有带出用户选中的那条 / 两个勾选状态");
                return false;
            }

            using var withCover = new OnlineCandidateDialog(
                "测试歌曲", "测试歌手", hits, hasCurrentCover: true,
                serviceLabel: "http://127.0.0.1:1", totalCandidates: 2);

            if (!withCover.SelectForTest("2") || !withCover.UseLyricsForTest ||
                withCover.UseCoverForTest || !withCover.ApplyEnabledForTest)
            {
                Log(16, "在线候选窗口：当前已有封面时，封面应当可选但不默认勾选");
                return false;
            }

            var coverOnlyHits = new List<LyricHit>
            {
                new("3", "只有封面", "测试歌手", string.Empty, "http://127.0.0.1:1/cover.png")
            };

            using var coverOnly = new OnlineCandidateDialog(
                "测试歌曲", "测试歌手", coverOnlyHits, hasCurrentCover: false,
                serviceLabel: "http://127.0.0.1:1");

            if (coverOnly.UseLyricsForTest || !coverOnly.UseCoverForTest ||
                !coverOnly.ApplyEnabledForTest ||
                !coverOnly.PreviewTextForTest.Contains("没有歌词", StringComparison.Ordinal))
            {
                Log(16, "在线候选窗口：只有封面的候选没有处理成「只用封面」");
                return false;
            }

            var emptyHits = new List<LyricHit>
            {
                new("4", "空候选", "测试歌手", string.Empty, null)
            };

            using var empty = new OnlineCandidateDialog(
                "测试歌曲", "测试歌手", emptyHits, hasCurrentCover: false,
                serviceLabel: "http://127.0.0.1:1");

            if (empty.UseLyricsForTest || empty.UseCoverForTest || empty.ApplyEnabledForTest ||
                empty.BuildChoiceForTest() != null)
            {
                Log(16, "在线候选窗口：既没歌词也没封面的候选不该能确认");
                return false;
            }

            var cancelHits = new List<LyricHit>
            {
                new("5", "取消测试", "测试歌手", "[00:01.00]取消", null)
            };

            using var cancel = new OnlineCandidateDialog(
                "测试歌曲", "测试歌手", cancelHits, hasCurrentCover: false,
                serviceLabel: "http://127.0.0.1:1");

            cancel.SelectForTest("5");
            cancel.CancelForTest();

            if (cancel.ResultForTest != null)
            {
                Log(16, "在线候选窗口：取消之后仍带出了选择");
                return false;
            }

            return true;
        }
    }
}

// 1.43.0：Meting 分享文案 / 短链 / 末尾空 ? 基地址。
//
// 短链测试用假 HttpMessageHandler，不依赖会过期的真实分享链接；
// 真实链接只在播放器_TEST_METING 的手工核对里看。

using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckMetingShortLinks()
        {
            if (!CheckShortLinkText()) return false;
            if (!CheckShortLinkResolver()) return false;
            if (!CheckShortLinkDialog()) return false;

            return true;
        }

        private static bool CheckShortLinkText()
        {
            const string shareText =
                "分享Crescent/yandere/Yabujin的单曲《ionwan2go》https://163cn.tv/BM8E3mt (@网易云音乐)";

            if (!Meting.TryExtractSingleLink(shareText, out var link, out var error) ||
                link != "https://163cn.tv/BM8E3mt" || error.Length != 0)
            {
                Log(41, "Meting 短链：分享文案里没有取出唯一的链接（得到「" + link + "」）");
                return false;
            }

            var twoOk = Meting.TryExtractSingleLink(
                "https://163cn.tv/a https://163cn.tv/b", out _, out error);

            if (twoOk || !error.Contains("多条", StringComparison.Ordinal))
            {
                Log(41, "Meting 短链：两条链接没有被拒绝（ok=" + twoOk
                        + "、error=" + error + "）");
                return false;
            }

            if (!Meting.TryExtractSingleLink(" 591321 ", out var idText, out _) ||
                idText != "591321")
            {
                Log(41, "Meting 短链：纯 ID 被分享文案提取改动");
                return false;
            }

            if (!Meting.IsShortLink("https://163cn.tv/abc") ||
                !Meting.IsShortLink("https://c6.y.qq.com/base/fcgi-bin/u?__=abc") ||
                Meting.IsShortLink("https://music.163.com/song?id=1") ||
                Meting.IsShortLink("https://y.qq.com/n/ryqq/songDetail/abc"))
            {
                Log(41, "Meting 短链：短链形状判断不对");
                return false;
            }

            var yMusic = "https://y.music.163.com/m/song?id=1893657699&fx-wxqd=c";
            var qqPlay = "https://i.y.qq.com/v8/playsong.html?platform=11&songmid=001pp8va3xXsHi";
            var qqPlaylist = "https://i.y.qq.com/n2/m/share/details/taoge.html?id=8037641642";
            var album = "https://i.y.qq.com/n2/m/share/details/album.html?albumId=67428071";

            if (!Meting.TryParseReference(yMusic, MetingServer.Tencent, MetingKind.Playlist,
                    out var musicRef, out error) ||
                musicRef == null || musicRef.Server != MetingServer.Netease ||
                musicRef.Kind != MetingKind.Song || musicRef.Id != "1893657699")
            {
                Log(41, "Meting 短链：y.music.163.com 单曲没有识别（" + error + "）");
                return false;
            }

            if (!Meting.TryParseReference(qqPlay, MetingServer.Netease, MetingKind.Playlist,
                    out var playRef, out error) ||
                playRef == null || playRef.Server != MetingServer.Tencent ||
                playRef.Kind != MetingKind.Song || playRef.Id != "001pp8va3xXsHi")
            {
                Log(41, "Meting 短链：QQ playsong 单曲没有识别（" + error + "）");
                return false;
            }

            if (!Meting.TryParseReference(qqPlaylist, MetingServer.Netease, MetingKind.Song,
                    out var taogeRef, out error) ||
                taogeRef == null || taogeRef.Kind != MetingKind.Playlist ||
                taogeRef.Id != "8037641642")
            {
                Log(41, "Meting 短链：QQ taoge 歌单没有识别（" + error + "）");
                return false;
            }

            if (Meting.TryParseReference(album, MetingServer.Netease, MetingKind.Song,
                    out _, out error) ||
                !error.Contains("专辑", StringComparison.Ordinal))
            {
                Log(41, "Meting 短链：专辑链接没有被明确拒绝");
                return false;
            }

            if (!MetingRequest.TryCreate("http://127.0.0.1:8080/api?", MetingServer.Netease,
                    MetingKind.Song, "591321", out var request, out error) ||
                request == null ||
                request.BuildUrl() != "http://127.0.0.1:8080/api?server=netease&type=song&id=591321")
            {
                Log(41, "Meting 短链：末尾空 ? 基地址没有进入请求（" + error + "）");
                return false;
            }

            return true;
        }

        private static bool CheckShortLinkResolver()
        {
            var success = new FakeShortLinkHandler()
                .Add("https://163cn.tv/abc", 302,
                    "https://y.music.163.com/m/song?id=1893657699&fx-wxqd=c")
                .Add("https://y.music.163.com/m/song?id=1893657699&fx-wxqd=c", 200, null);

            using (var resolver = new MetingShortLinkResolver(success))
            {
                var result = resolver.ResolveAsync("https://163cn.tv/abc", CancellationToken.None)
                    .GetAwaiter().GetResult();

                if (!result.Ok || result.Reference == null ||
                    result.Reference.Server != MetingServer.Netease ||
                    result.Reference.Kind != MetingKind.Song ||
                    result.Reference.Id != "1893657699" ||
                    success.RequestCount != 2)
                {
                    Log(41, "Meting 短链：网易云 302 没有展开成单曲（" + result.Error
                            + "，最后请求 " + success.LastUrl + "）");
                    return false;
                }

                if (success.UserAgents.Count != 2
                    || success.UserAgents.Any(agent =>
                        !string.Equals(agent, Meting.UserAgentShortLink, StringComparison.Ordinal))
                    || !Meting.UserAgentShortLink.Contains("local-player/1.51", StringComparison.Ordinal)
                    || !Meting.UserAgentShortLink.Contains(Meting.RepositoryUrl, StringComparison.Ordinal))
                {
                    Log(41, "Meting 短链：每一跳没有带上含版本与仓库地址的 User-Agent（收到 "
                            + string.Join(" | ", success.UserAgents) + "）");
                    return false;
                }
            }

            var qq = new FakeShortLinkHandler()
                .Add("https://c6.y.qq.com/base/fcgi-bin/u?__=FTBTx0A7qJS6", 302,
                    "https://i.y.qq.com/v8/playsong.html?songmid=001pp8va3xXsHi")
                .Add("https://i.y.qq.com/v8/playsong.html?songmid=001pp8va3xXsHi", 200, null);

            using (var resolver = new MetingShortLinkResolver(qq))
            {
                var result = resolver.ResolveAsync(
                        "https://c6.y.qq.com/base/fcgi-bin/u?__=FTBTx0A7qJS6",
                        CancellationToken.None)
                    .GetAwaiter().GetResult();

                if (!result.Ok || result.Reference == null ||
                    result.Reference.Server != MetingServer.Tencent ||
                    result.Reference.Id != "001pp8va3xXsHi")
                {
                    Log(41, "Meting 短链：QQ 302 没有展开成单曲（" + result.Error + "）");
                    return false;
                }
            }

            var relative = new FakeShortLinkHandler()
                .Add("https://y.qq.com/base/fcgi-bin/u?__=rel", 302,
                    "/n/ryqq/songDetail/abc")
                .Add("https://y.qq.com/n/ryqq/songDetail/abc", 200, null);

            using (var resolver = new MetingShortLinkResolver(relative))
            {
                var result = resolver.ResolveAsync(
                        "https://y.qq.com/base/fcgi-bin/u?__=rel",
                        CancellationToken.None)
                    .GetAwaiter().GetResult();

                if (!result.Ok || result.Reference == null ||
                    result.Reference.Kind != MetingKind.Song ||
                    result.Reference.Id != "abc")
                {
                    Log(41, "Meting 短链：相对 Location 没有跟着当前站点展开（" + result.Error + "）");
                    return false;
                }
            }

            var five = new FakeShortLinkHandler();

            for (var i = 0; i < 4; i++)
            {
                five.Add("https://163cn.tv/r" + i, 302, "https://163cn.tv/r" + (i + 1));
            }

            five.Add("https://163cn.tv/r4", 302, "https://music.163.com/song?id=1");
            five.Add("https://music.163.com/song?id=1", 200, null);

            using (var resolver = new MetingShortLinkResolver(five))
            {
                var result = resolver.ResolveAsync("https://163cn.tv/r0", CancellationToken.None)
                    .GetAwaiter().GetResult();

                if (!result.Ok || five.RequestCount != 6)
                {
                    Log(41, "Meting 短链：5 跳边界没有展开（请求 " + five.RequestCount
                            + " 次，错误：" + result.Error + "）");
                    return false;
                }
            }

            var six = new FakeShortLinkHandler();

            for (var i = 0; i < 5; i++)
            {
                six.Add("https://163cn.tv/s" + i, 302, "https://163cn.tv/s" + (i + 1));
            }

            six.Add("https://163cn.tv/s5", 302, "https://music.163.com/song?id=1");

            using (var resolver = new MetingShortLinkResolver(six))
            {
                var result = resolver.ResolveAsync("https://163cn.tv/s0", CancellationToken.None)
                    .GetAwaiter().GetResult();

                if (result.Ok || !result.Error.Contains("重定向次数", StringComparison.Ordinal))
                {
                    Log(41, "Meting 短链：超过 5 跳没有被拒绝");
                    return false;
                }
            }

            var evil = new FakeShortLinkHandler()
                .Add("https://163cn.tv/evil", 302, "https://evil.example/steal");

            using (var resolver = new MetingShortLinkResolver(evil))
            {
                var result = resolver.ResolveAsync("https://163cn.tv/evil", CancellationToken.None)
                    .GetAwaiter().GetResult();

                if (result.Ok || !result.Error.Contains("不认识的站点", StringComparison.Ordinal))
                {
                    Log(41, "Meting 短链：跳到陌生站点没有停下（" + result.Error + "）");
                    return false;
                }
            }

            var missing = new FakeShortLinkHandler().Add("https://163cn.tv/missing", 302, null);

            using (var resolver = new MetingShortLinkResolver(missing))
            {
                var result = resolver.ResolveAsync("https://163cn.tv/missing", CancellationToken.None)
                    .GetAwaiter().GetResult();

                if (result.Ok || !result.Error.Contains("没有 Location", StringComparison.Ordinal))
                {
                    Log(41, "Meting 短链：没有 Location 的 302 没有被拒绝");
                    return false;
                }
            }

            var badStatus = new FakeShortLinkHandler().Add("https://163cn.tv/404", 404, null);

            using (var resolver = new MetingShortLinkResolver(badStatus))
            {
                var result = resolver.ResolveAsync("https://163cn.tv/404", CancellationToken.None)
                    .GetAwaiter().GetResult();

                if (result.Ok || !result.Error.Contains("HTTP 404", StringComparison.Ordinal))
                {
                    Log(41, "Meting 短链：404 没有被报出来");
                    return false;
                }
            }

            var html = new FakeShortLinkHandler().Add("https://163cn.tv/html", 200, null);

            using (var resolver = new MetingShortLinkResolver(html))
            {
                var result = resolver.ResolveAsync("https://163cn.tv/html", CancellationToken.None)
                    .GetAwaiter().GetResult();

                if (result.Ok || result.Reference != null)
                {
                    Log(41, "Meting 短链：停在推广页的短链被当成了可用链接");
                    return false;
                }
            }

            using (var resolver = new MetingShortLinkResolver(new FakeShortLinkHandler()))
            {
                using var cancelled = new CancellationTokenSource();
                cancelled.Cancel();

                try
                {
                    resolver.ResolveAsync("https://163cn.tv/cancel", cancelled.Token)
                        .GetAwaiter().GetResult();

                    Log(41, "Meting 短链：取消之后仍返回了结果");
                    return false;
                }
                catch (OperationCanceledException)
                {
                    // 期望：用户取消原样抛给窗口
                }
            }

            return true;
        }

        private static bool CheckShortLinkDialog()
        {
            using var server = new FakeMetingServer();
            using var dialog = new MetingDialog(string.Empty);

            dialog.Show();
            PumpMessages(120);

            var calls = 0;

            dialog.SetFieldsForTest(server.MetingBaseUrl + "?", MetingServer.Netease,
                MetingKind.Song, "https://163cn.tv/abc");

            if (calls != 0 || server.RequestCount != 0)
            {
                Log(41, "Meting 短链：只是粘贴短链就联网了");
                return false;
            }

            dialog.ShortLinkResolver = (text, token) =>
            {
                calls++;
                return Task.FromResult(Meting.ParseShortLinkFinal(
                    new Uri("https://music.163.com/song?id=591321")));
            };

            dialog.AcceptRequestForTestAsync().GetAwaiter().GetResult();

            if (calls != 1 || dialog.ResultForTest == null ||
                dialog.ResultForTest.Id != "591321" ||
                dialog.ResultForTest.BuildUrl()
                != server.MetingBaseUrl + "?server=netease&type=song&id=591321")
            {
                Log(41, "Meting 短链：窗口确认后没有生成展开后的请求（calls=" + calls
                        + "、结果=" + (dialog.ResultForTest == null
                            ? "null"
                            : dialog.ResultForTest.Id + "/" + dialog.ResultForTest.BuildUrl())
                        + "、错误=" + dialog.ErrorForTest + "）");
                return false;
            }

            if (server.RequestCount != 0)
            {
                Log(41, "Meting 短链：窗口展开短链时顺手请求了 Meting API");
                return false;
            }

            using var failed = new MetingDialog(string.Empty);
            failed.Show();
            PumpMessages(100);
            failed.SetFieldsForTest(server.MetingBaseUrl, MetingServer.Netease,
                MetingKind.Song, "https://163cn.tv/fail");
            failed.ShortLinkResolver = (text, token) =>
                Task.FromResult(MetingShortLinkResult.Fail("短链展开失败：测试"));

            failed.AcceptRequestForTestAsync().GetAwaiter().GetResult();

            if (failed.ResultForTest != null ||
                !failed.ErrorForTest.Contains("短链展开失败", StringComparison.Ordinal))
            {
                Log(41, "Meting 短链：展开失败之后窗口仍带出了请求");
                return false;
            }

            return true;
        }

        /// <summary>按 URL 返回固定状态 / Location 的假 HTTP handler；请求次数用于断言“没有联网”。</summary>
        private sealed class FakeShortLinkHandler : HttpMessageHandler
        {
            private readonly Dictionary<string, (int Status, string? Location)> _routes =
                new Dictionary<string, (int Status, string? Location)>(StringComparer.Ordinal);

            public int RequestCount { get; private set; }

            public string LastUrl { get; private set; } = string.Empty;

            public List<string> UserAgents { get; } = new List<string>();

            public FakeShortLinkHandler Add(string url, int status, string? location)
            {
                _routes[url] = (status, location);
                return this;
            }

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();

                RequestCount++;

                var url = request.RequestUri?.AbsoluteUri ?? string.Empty;
                LastUrl = url;
                UserAgents.Add(request.Headers.UserAgent.ToString());

                if (!_routes.TryGetValue(url, out var route))
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

                var response = new HttpResponseMessage((HttpStatusCode)route.Status);

                if (route.Location != null)
                    response.Headers.Location = new Uri(route.Location, UriKind.RelativeOrAbsolute);

                return Task.FromResult(response);
            }
        }
    }
}

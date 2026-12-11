// 1.42.0：Meting 封面 / 歌词（纯逻辑 + 假服务器 + 主窗体自动取）。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckMetingMedia()
        {
            if (!CheckMetingMediaPure()) return false;
            if (!CheckMetingMediaHttp()) return false;
            if (!CheckMetingMediaMainForm()) return false;

            return true;
        }

        private static bool CheckMetingMediaPure()
        {
            const string playback =
                "https://api.injahow.cn/meting/?server=netease&type=url&id=591321";

            if (!Meting.TryParsePlaybackUrl(playback, out var media, out var error) ||
                media == null ||
                media.Server != MetingServer.Netease ||
                media.Id != "591321" ||
                !media.LyricsUrl.Contains("type=lrc", StringComparison.Ordinal) ||
                !media.LyricsUrl.Contains("server=netease", StringComparison.Ordinal) ||
                !media.LyricsUrl.Contains("id=591321", StringComparison.Ordinal) ||
                !media.CoverUrl.Contains("type=pic", StringComparison.Ordinal) ||
                !media.CoverUrl.Contains("server=netease", StringComparison.Ordinal) ||
                !media.CoverUrl.Contains("id=591321", StringComparison.Ordinal))
            {
                Log(41, "Meting 媒体：type=url 没有推导出 lrc / pic 地址（" + error + "）");
                return false;
            }

            if (Meting.BuildMediaUrl(playback, "lrc") != media.LyricsUrl ||
                Meting.BuildMediaUrl(playback, "pic") != media.CoverUrl)
            {
                Log(41, "Meting 媒体：BuildMediaUrl 与 TryParsePlaybackUrl 的结果不一致");
                return false;
            }

            var badPlayback = new[]
            {
                "https://api.injahow.cn/meting/?server=netease&type=song&id=591321",
                "https://api.injahow.cn/meting/?server=unknown&type=url&id=591321",
                "https://api.injahow.cn/meting/?server=netease&type=url&id=",
                "https://user:pass@api.injahow.cn/meting/?server=netease&type=url&id=591321",
                "file:///C:/a.mp3",
                "not a url"
            };

            foreach (var bad in badPlayback)
            {
                if (Meting.TryParsePlaybackUrl(bad, out _, out _))
                {
                    Log(41, "Meting 媒体：非法播放地址没有被拒绝（" + bad + "）");
                    return false;
                }
            }

            var lrc = Meting.ParseLyricsText("[00:00.00]第一句\n[00:02.00]第二句\n");

            if (!lrc.Ok || lrc.Value == null || !lrc.Value.IsSynchronized || lrc.Value.Lines.Count != 2 ||
                lrc.Value.Source != "Meting 在线歌词")
            {
                Log(41, "Meting 媒体：LRC 歌词没有解析成带时间轴的两行");
                return false;
            }

            if (!Meting.ParseLyricsText("\uFEFF第一句\n第二句").Ok)
            {
                Log(41, "Meting 媒体：带 BOM 的纯文本歌词没有接受");
                return false;
            }

            foreach (var bad in new[]
                     {
                         "", "<html>not lyrics</html>", "{\"error\":\"unknown song\"}",
                         "{\"foo\":1}"
                     })
            {
                if (Meting.ParseLyricsText(bad).Ok)
                {
                    Log(41, "Meting 媒体：坏歌词没有被拒绝（" + bad + "）");
                    return false;
                }
            }

            var png = Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

            if (!Meting.ParseCoverBytes(png).Ok ||
                Meting.ParseCoverBytes(System.Text.Encoding.UTF8.GetBytes("<html>")).Ok ||
                Meting.ParseCoverBytes(Array.Empty<byte>()).Ok)
            {
                Log(41, "Meting 媒体：图片字节校验不对");
                return false;
            }

            var local1 = @"C:\Music\A.mp3";
            var local2 = @"c:\music\a.mp3";
            var url1 = "https://api.injahow.cn/meting/?server=netease&type=url&id=AbC";
            var url2 = "https://api.injahow.cn/meting/?server=netease&type=url&id=abc";

            if (OnlineCache.KeyFor(local1) != OnlineCache.KeyFor(local2))
            {
                Log(41, "Meting 媒体：本地路径缓存键不再忽略大小写");
                return false;
            }

            if (OnlineCache.KeyFor(url1) == OnlineCache.KeyFor(url2))
            {
                Log(41, "Meting 媒体：URL 缓存键把不同大小写的 ID 撞成了一条");
                return false;
            }

            if (!LookupKey.Comparer.Equals(local1, local2) ||
                LookupKey.Comparer.Equals(url1, url2) ||
                !LookupKey.Comparer.Equals(url1, url1))
            {
                Log(41, "Meting 媒体：LookupKey 比较器对本地路径 / URL 的规则不对");
                return false;
            }

            return true;
        }

        private static bool CheckMetingMediaHttp()
        {
            using var server = new FakeMetingServer();

            var media = MetingMediaFor(server, "591321");

            if (media == null)
            {
                Log(41, "Meting 媒体 HTTP：假服务器播放地址没有解析出来");
                return false;
            }

            var lyrics = Meting.FetchLyricsAsync(media).GetAwaiter().GetResult();
            var cover = Meting.FetchCoverAsync(media).GetAwaiter().GetResult();

            if (!lyrics.Ok || lyrics.Value == null || lyrics.Value.Lines.Count != 2 ||
                !cover.Ok || cover.Value == null || !LrcApi.LooksLikeImage(cover.Value))
            {
                Log(41, "Meting 媒体 HTTP：正常歌词 / 封面没有取到（"
                        + lyrics.Message + " / " + cover.Message + "）");
                return false;
            }

            var fallback = MetingMediaFor(server, "fallback");
            var fallbackCover = fallback == null
                ? null
                : Meting.FetchCoverAsync(fallback).GetAwaiter().GetResult();

            if (fallbackCover == null || !fallbackCover.Ok ||
                server.Paths.All(path => !path.Contains("type=song", StringComparison.Ordinal)))
            {
                Log(41, "Meting 媒体 HTTP：封面 404 后没有按 type=song 取 pic 兜底（"
                        + (fallbackCover?.Message ?? "地址没解析出来") + "）");
                return false;
            }

            var cases = new (string Id, string What)[]
            {
                ("lrc-empty", "空歌词"),
                ("lrc-html", "HTML 歌词"),
                ("lrc-error", "error 歌词"),
                ("lrc-big", "超大歌词"),
                ("lrc-500", "500 歌词"),
                ("pic-html", "HTML 封面"),
                ("pic-bad", "非图片封面"),
                ("pic-big", "超大封面"),
                ("pic-404", "404 封面")
            };

            foreach (var item in cases)
            {
                var bad = MetingMediaFor(server, item.Id);

                if (bad == null)
                {
                    Log(41, "Meting 媒体 HTTP：坏用例的地址没有解析出来（" + item.Id + "）");
                    return false;
                }

                var result = item.Id.StartsWith("pic", StringComparison.Ordinal)
                    ? (object)Meting.FetchCoverAsync(bad).GetAwaiter().GetResult()
                    : Meting.FetchLyricsAsync(bad).GetAwaiter().GetResult();

                var ok = result switch
                {
                    MetingMediaResult<LyricsDocument> l => l.Ok,
                    MetingMediaResult<byte[]> c => c.Ok,
                    _ => false
                };

                if (ok)
                {
                    Log(41, "Meting 媒体 HTTP：" + item.What + "没有被拒绝");
                    return false;
                }
            }

            return true;
        }

        private static bool CheckMetingMediaMainForm()
        {
            using var server = new FakeMetingServer();
            using var form = new 播放器.MainForm(Array.Empty<string>());

            form.Show();
            PumpMessages(300);

            SettingsOf(form).OnlineLookup = true;
            SettingsOf(form).LrcApiBaseUrl = string.Empty;

            var path = MetingPlaybackUrl(server, "591321");
            var other = MetingPlaybackUrl(server, "lrc-slow");

            form.LoadTrackMetadata(path);

            if (!PumpUntil(
                    () => !SessionOf(form).Lyrics.IsEmpty &&
                          SessionOf(form).Tags.HasCoverArt,
                    5000))
            {
                Log(41, "Meting 媒体主窗体：5 秒内没有拿到歌词 / 封面（状态：「"
                        + form.StatusText + "」）");
                return false;
            }

            if (!SessionOf(form).Lyrics.Lines.Any(line => line.Text.Contains("Meting 第一句", StringComparison.Ordinal)) ||
                !SessionOf(form).Lyrics.Source!.Contains("Meting", StringComparison.Ordinal))
            {
                Log(41, "Meting 媒体主窗体：拿到的不是 Meting 歌词（"
                        + (SessionOf(form).Lyrics.Source ?? "无来源") + "）");
                return false;
            }

            var requestsAfterFirst = server.RequestCount;

            if (requestsAfterFirst < 2)
            {
                Log(41, "Meting 媒体主窗体：自动取没有发出歌词 / 封面两个请求（" + requestsAfterFirst + "）");
                return false;
            }

            if (server.Paths.All(p => !p.Contains("type=lrc", StringComparison.Ordinal)) ||
                server.Paths.All(p => !p.Contains("type=pic", StringComparison.Ordinal)))
            {
                Log(41, "Meting 媒体主窗体：请求里没有 type=lrc / type=pic");
                return false;
            }

            // 同一首再加载一次：缓存命中，不应再发请求。
            form.LoadTrackMetadata(path);
            PumpMessages(500);

            if (server.RequestCount != requestsAfterFirst)
            {
                Log(41, "Meting 媒体主窗体：第二次加载仍然联网（"
                        + requestsAfterFirst + " → " + server.RequestCount + "）");
                return false;
            }

            form.RefreshOnlineLookupMenu();

            var menu = form.MenuOnlineLookup;
            var getLyrics = menu?.DropDownItems
                .OfType<ToolStripMenuItem>()
                .FirstOrDefault(item => item.Text.Contains("获取当前曲目的歌词", StringComparison.Ordinal));
            var auto = menu?.DropDownItems
                .OfType<ToolStripMenuItem>()
                .FirstOrDefault(item => item.Text.Contains("自动获取", StringComparison.Ordinal));

            if (getLyrics == null || !getLyrics.Enabled ||
                form.MenuOnlineLookupChoose == null || form.MenuOnlineLookupChoose.Enabled ||
                auto == null || !auto.Text.Contains("Meting", StringComparison.Ordinal))
            {
                Log(41, "Meting 媒体主窗体：Meting 条目的菜单状态不对（没有 LrcApi 时也该能取 / 不该开候选）");
                return false;
            }

            // 普通网络流不能被当成 Meting。
            var beforeOrdinary = server.RequestCount;
            form.LoadTrackMetadata("http://127.0.0.1:1/not-meting.mp3");
            PumpMessages(300);

            if (server.RequestCount != beforeOrdinary)
            {
                Log(41, "Meting 媒体主窗体：普通网络流也发了 Meting 请求");
                return false;
            }

            // 切歌：慢歌词的结果不能盖到新曲上。
            form.LoadTrackMetadata(other);
            form.LoadTrackMetadata(path);

            if (!PumpUntil(
                    () => SessionOf(form).Lyrics.Lines.Any(
                        line => line.Text.Contains("Meting 第一句", StringComparison.Ordinal)),
                    5000))
            {
                Log(41, "Meting 媒体主窗体：切歌之后没有回到新曲的歌词");
                return false;
            }

            if (SessionOf(form).Lyrics.Lines.Any(
                    line => line.Text.Contains("slow lyrics", StringComparison.Ordinal)))
            {
                Log(41, "Meting 媒体主窗体：上一首的慢歌词盖到了新曲上");
                return false;
            }

            // 清空缓存后同一首会重新联网。
            var beforeClear = server.RequestCount;
            form.ClearOnlineCache(confirm: false);
            form.LoadTrackMetadata(path);

            if (!PumpUntil(() => server.RequestCount > beforeClear, 5000))
            {
                Log(41, "Meting 媒体主窗体：清空缓存后没有重新请求");
                return false;
            }

            form.Close();
            PumpMessages(150);

            return true;
        }

        private static MetingMediaReference? MetingMediaFor(FakeMetingServer server, string id)
        {
            var url = MetingPlaybackUrl(server, id);

            return Meting.TryParsePlaybackUrl(url, out var media, out _) ? media : null;
        }

        private static string MetingPlaybackUrl(FakeMetingServer server, string id) =>
            server.MetingBaseUrl + "/?server=netease&type=url&id=" + Uri.EscapeDataString(id);
    }
}

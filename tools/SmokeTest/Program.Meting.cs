// 第 41 项：Meting 在线音乐（1.41.0）。
//
// 自动路径完全不碰外网：FakeMetingServer 演真实的两个坑（JSON 是 text/html、
// 错误仍是 HTTP 200）。设置 播放器_TEST_METING 之后才额外打一次真实接口。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool TestMeting()
        {
            if (!CheckMetingPure()) return false;
            if (!CheckMetingPlaylistMetadata()) return false;
            if (!CheckMetingReferences()) return false;
            if (!CheckMetingShortLinks()) return false;
            if (!CheckMetingFixedQueryHttp()) return false;
            if (!CheckMetingDialog()) return false;
            if (!CheckMetingPreview()) return false;
            if (!CheckMetingIds()) return false;
            if (!CheckMetingMainForm()) return false;
            if (!CheckMetingMedia()) return false;
            if (!CheckMetingLive()) return false;

            Log(41, "Meting 在线音乐正常：地址 / ID / 分享文案与短链校验、末尾空 ? 与固定查询参数、错误脱敏、"
                    + "JSON 错误与 HTML 降级、重复与空链接跳过、结果预览勾选、"
                    + "标题 / 歌手写入列表与 m3u 往返、打开窗口不联网、重复获取不重复加、"
                    + "不自动播放、收藏 ID / 备注与追加 / 覆盖、Meting 歌词 / 封面缓存与切歌取消");
            return true;
        }

        private static bool CheckMetingPure()
        {
            const string baseUrl = "https://api.injahow.cn/meting/";

            if (Meting.NormalizeBaseUrl(baseUrl) != "https://api.injahow.cn/meting")
            {
                Log(41, "Meting：地址归一化不对（尾部斜杠没去掉）");
                return false;
            }

            if (Meting.BuildUrl(baseUrl, MetingServer.Netease, MetingKind.Song, "591321")
                != "https://api.injahow.cn/meting/?server=netease&type=song&id=591321")
            {
                Log(41, "Meting：单曲请求地址拼错了（" 
                        + Meting.BuildUrl(baseUrl, MetingServer.Netease, MetingKind.Song, "591321") + "）");
                return false;
            }

            if (Meting.BuildUrl("https://api.injahow.cn/meting", MetingServer.Tencent,
                    MetingKind.Playlist, "abc_123")
                != "https://api.injahow.cn/meting/?server=tencent&type=playlist&id=abc_123")
            {
                Log(41, "Meting：腾讯歌单地址拼错了");
                return false;
            }

            const string fixedBase = "http://127.0.0.1:8080/api?token=a%2Fb%2Bc";

            if (!Meting.LooksLikeBaseUrl(baseUrl) ||
                !Meting.LooksLikeBaseUrl("api.injahow.cn/meting") ||
                !Meting.LooksLikeBaseUrl("http://127.0.0.1:8080/api?") ||
                !Meting.LooksLikeBaseUrl(fixedBase) ||
                !Meting.LooksLikeBaseUrl("http://127.0.0.1:8080/api?token=a%26server%3Dx") ||
                !Meting.LooksLikeBaseUrl("http://127.0.0.1:8080/api?token=1&extra=2"))
            {
                Log(41, "Meting：服务地址形状判定不对（应接受末尾空 ? 和自己的查询参数）");
                return false;
            }

            foreach (var bad in new[]
                     {
                         "ftp://api.injahow.cn/meting",
                         "https://user:pass@api.injahow.cn/meting",
                         "https://api.injahow.cn/meting?server=netease",
                         "https://api.injahow.cn/meting?Type=pic",
                         "https://api.injahow.cn/meting?id=1",
                         "https://api.injahow.cn/meting?%73erver=x",
                         "https://api.injahow.cn/meting?token=1&",
                         "https://api.injahow.cn/meting?token=1&&x=2",
                         "https://api.injahow.cn/meting?=1",
                         "https://api.injahow.cn/meting?#",
                         "https://api.injahow.cn/meting?token=1#frag"
                     })
            {
                if (Meting.LooksLikeBaseUrl(bad))
                {
                    Log(41, "Meting：坏地址没有被拒绝（" + bad + "）");
                    return false;
                }
            }

            if (Meting.NormalizeBaseUrl("http://127.0.0.1:8080/api/?token=abc/")
                    != "http://127.0.0.1:8080/api?token=abc/" ||
                Meting.NormalizeBaseUrl("http://127.0.0.1:8080/api/?")
                    != "http://127.0.0.1:8080/api?")
            {
                Log(41, "Meting：归一化把路径斜杠 / 查询值末尾斜杠处理错了（"
                        + Meting.NormalizeBaseUrl("http://127.0.0.1:8080/api/?token=abc/") + "）");
                return false;
            }

            if (Meting.BuildUrl(fixedBase, MetingServer.Netease, MetingKind.Song, "591321")
                != "http://127.0.0.1:8080/api?token=a%2Fb%2Bc&server=netease&type=song&id=591321")
            {
                Log(41, "Meting：固定查询参数的地址拼错了（"
                        + Meting.BuildUrl(fixedBase, MetingServer.Netease, MetingKind.Song,
                            "591321") + "）");
                return false;
            }

            if (Meting.BuildUrl("http://127.0.0.1:8080/api?", MetingServer.Netease,
                    MetingKind.Song, "591321")
                != "http://127.0.0.1:8080/api?server=netease&type=song&id=591321")
            {
                Log(41, "Meting：末尾空 ? 的地址拼错了（"
                        + Meting.BuildUrl("http://127.0.0.1:8080/api?", MetingServer.Netease,
                            MetingKind.Song, "591321") + "）");
                return false;
            }

            if (!Meting.TryParsePlaybackUrl(
                    "http://127.0.0.1:8080/api?server=netease&type=url&id=591321",
                    out var apiMedia, out var mediaError) ||
                apiMedia == null ||
                !apiMedia.LyricsUrl.Contains("type=lrc", StringComparison.Ordinal) ||
                !apiMedia.CoverUrl.Contains("type=pic", StringComparison.Ordinal))
            {
                Log(41, "Meting：末尾空 ? 基地址的歌词 / 封面推导失败（" + mediaError + "）");
                return false;
            }

            const string fixedPlayback =
                "http://127.0.0.1:8080/api?token=a%2Fb%2Bc&server=netease&type=url&id=591321&extra=1";

            if (!Meting.TryParsePlaybackUrl(fixedPlayback, out var fixedMedia, out var fixedError) ||
                fixedMedia == null ||
                fixedMedia.LyricsUrl
                    != "http://127.0.0.1:8080/api?token=a%2Fb%2Bc&server=netease&type=lrc&id=591321&extra=1" ||
                fixedMedia.CoverUrl
                    != "http://127.0.0.1:8080/api?token=a%2Fb%2Bc&server=netease&type=pic&id=591321&extra=1" ||
                Meting.BuildMediaVariantUrl(fixedPlayback, "song")
                    != "http://127.0.0.1:8080/api?token=a%2Fb%2Bc&server=netease&type=song&id=591321&extra=1")
            {
                Log(41, "Meting：带固定查询的播放地址推导歌词 / 封面 / type=song 丢参数（"
                        + fixedError + "）");
                return false;
            }

            if (Meting.RedactUrlQueries("连接失败：http://127.0.0.1:8080/api?token=secret#x 结束")
                != "连接失败：http://127.0.0.1:8080/api 结束")
            {
                Log(41, "Meting：错误文本里的 URL 查询参数没有脱敏");
                return false;
            }

            if (MetingFetchResult.Fail("失败 http://example.test/api?token=secret")
                    .Error?.Contains("secret", StringComparison.Ordinal) == true ||
                MetingMediaResult<LyricsDocument>.Fail("失败 http://example.test/api?token=secret")
                    .Message.Contains("secret", StringComparison.Ordinal))
            {
                Log(41, "Meting：错误结果构造时没有统一脱敏");
                return false;
            }

            if (!MetingRequest.TryCreate(baseUrl, MetingServer.Netease, MetingKind.Song,
                    " 591321 ", out var request, out var error) ||
                request == null || request.Id != "591321" ||
                request.BaseUrl != "https://api.injahow.cn/meting" ||
                error.Length != 0)
            {
                Log(41, "Meting：合法请求没有创建出来（" + error + "）");
                return false;
            }

            if (MetingRequest.TryCreate(string.Empty, MetingServer.Netease, MetingKind.Song,
                    "1", out _, out error) ||
                !error.Contains("地址", StringComparison.Ordinal))
            {
                Log(41, "Meting：空地址没有被拒绝，或没有提示去填地址");
                return false;
            }

            if (MetingRequest.TryCreate(baseUrl, MetingServer.Netease, MetingKind.Song,
                    "1 2", out _, out error) ||
                !error.Contains("ID", StringComparison.Ordinal))
            {
                Log(41, "Meting：带空格的 ID 没有被拒绝");
                return false;
            }

            if (MetingRequest.TryCreate(baseUrl, MetingServer.Netease, MetingKind.Song,
                    new string('a', Meting.MaximumIdLength + 1), out _, out _))
            {
                Log(41, "Meting：超长 ID 没有被拒绝");
                return false;
            }

            var duplicateJson = """
                [
                  {"name":"第一首","artist":"甲","url":"http://127.0.0.1/a.mp3"},
                  {"name":"第二首","artist":"乙","url":"http://127.0.0.1/b.mp3"},
                  {"name":"重复","artist":"甲","url":"http://127.0.0.1/a.mp3"},
                  {"name":"空链接","artist":"丙","url":""}
                ]
                """;

            var parsed = Meting.ParseTracks(duplicateJson);

            if (!parsed.Ok || parsed.Tracks.Count != 2 || parsed.Skipped != 2 ||
                parsed.Tracks[0].DisplayName != "第一首 - 甲" ||
                parsed.Tracks[1].Url != "http://127.0.0.1/b.mp3")
            {
                Log(41, $"Meting：解析结果不对（Ok={parsed.Ok}、条数={parsed.Tracks.Count}、"
                        + $"跳过={parsed.Skipped}、错误={parsed.Error}）");
                return false;
            }

            var dirty = Meting.ParseTracks(
                """[{"name":"  换行\n标题  ","artist":" 歌\t手 ","url":"http://127.0.0.1/c.mp3"}]""");

            if (!dirty.Ok || dirty.Tracks.Count != 1 ||
                dirty.Tracks[0].Name != "换行 标题" || dirty.Tracks[0].Artist != "歌 手")
            {
                Log(41, "Meting：曲名 / 歌手里的换行 / 制表符没有清洗");
                return false;
            }

            var withMedia = Meting.ParseTracks(
                """[{"name":"带媒体","artist":"甲","url":"http://127.0.0.1/a.mp3","lrc":"http://127.0.0.1/lrc","pic":"http://127.0.0.1/pic"}]""");

            if (!withMedia.Ok || withMedia.Tracks.Count != 1 ||
                withMedia.Tracks[0].LyricsUrl != "http://127.0.0.1/lrc" ||
                withMedia.Tracks[0].CoverUrl != "http://127.0.0.1/pic")
            {
                Log(41, "Meting：JSON 里的 lrc / pic 没有带进 MetingTrack");
                return false;
            }

            var errorObject = Meting.ParseTracks("""{"error":"unknown song"}""");

            if (errorObject.Ok || errorObject.Error == null ||
                !errorObject.Error.Contains("unknown song", StringComparison.Ordinal))
            {
                Log(41, "Meting：HTTP 200 的 error 对象没有被当成失败");
                return false;
            }

            if (Meting.ParseTracks("<html>not json</html>").Ok ||
                Meting.ParseTracks("[{\"name\":").Ok ||
                Meting.ParseTracks("[]").Tracks.Count != 0)
            {
                Log(41, "Meting：坏 JSON / HTML / 空数组的处理不对");
                return false;
            }

            if (Meting.ParseTracks(
                    """[{"name":"坏链接","artist":"甲","url":"file:///C:/secret.mp3"}]""").Ok)
            {
                Log(41, "Meting：非 http(s) 的播放地址没有被拒绝");
                return false;
            }

            var many = new StringBuilder("[");

            for (var i = 0; i < Meting.MaximumTracks + 1; i++)
            {
                if (i > 0) many.Append(',');
                many.Append("{\"name\":\"n").Append(i)
                    .Append("\",\"artist\":\"a\",\"url\":\"http://127.0.0.1/").Append(i).Append(".mp3\"}");
            }

            many.Append(']');

            var truncated = Meting.ParseTracks(many.ToString());

            if (!truncated.Ok || truncated.Tracks.Count != Meting.MaximumTracks || !truncated.Truncated)
            {
                Log(41, $"Meting：超过 {Meting.MaximumTracks} 项的截断不对"
                        + $"（条数={truncated.Tracks.Count}、Truncated={truncated.Truncated}）");
                return false;
            }

            var item = new PlaylistItem("http://127.0.0.1/a.mp3", "标题", "歌手");

            if (item.Title != "标题" || item.Artist != "歌手" ||
                item.DisplayName != "标题 - 歌手")
            {
                Log(41, "Meting：PlaylistItem 的标题 / 歌手没有正确组合");
                return false;
            }

            var model = new Playlist();
            model.AddRange(new[] { item });

            if (model.Count != 1 || model.Items[0].DisplayName != "标题 - 歌手")
            {
                Log(41, "Meting：带标题的条目没有正确加入播放列表");
                return false;
            }

            var m3u = Path.Combine(AppContext.BaseDirectory, "meting-roundtrip-" + Guid.NewGuid().ToString("N") + ".m3u");

            try
            {
                PlaylistFile.Save(m3u, new[] { item });

                var entries = PlaylistFile.ReadEntries(m3u);

                if (entries.Count != 1 || entries[0].Path != item.FilePath ||
                    entries[0].Title != "标题" || entries[0].Artist != "歌手")
                {
                    Log(41, "Meting：m3u 保存 / 读取没有保留独立的标题 / 歌手");
                    return false;
                }
            }
            finally
            {
                TryDelete(m3u);
            }

            return true;
        }

        /// <summary>
        /// 1.54.0：标题与歌手可逆落盘；旧歌单仍按组合标题显示，绝不猜歌手。
        /// 坏元数据只影响它那一条，跳过扩展行后路径与 EXTINF 标题仍要正常读出来。
        /// </summary>
        private static bool CheckMetingPlaylistMetadata()
        {
            var root = Path.Combine(
                AppContext.BaseDirectory, "meting-meta-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                var item = new PlaylistItem(
                    "http://127.0.0.1/tricky.mp3", "标 - 题,\"甲\"\\", "歌 - 手");
                var own = Path.Combine(root, "own.m3u");
                PlaylistFile.Save(own, new[] { item });

                var ownText = File.ReadAllText(own);
                var ownEntries = PlaylistFile.ReadEntries(own);

                if (!ownText.Contains("#PLAYER-META:", StringComparison.Ordinal) ||
                    ownEntries.Count != 1 ||
                    ownEntries[0].Title != item.Title ||
                    ownEntries[0].Artist != item.Artist ||
                    new PlaylistItem(ownEntries[0].Path, ownEntries[0].Title, ownEntries[0].Artist)
                        .DisplayName != item.DisplayName)
                {
                    Log(41, "Meting：带分隔符 / 引号 / 逗号的标题和歌手没有可逆往返");
                    return false;
                }

                var legacy = Path.Combine(root, "legacy.m3u");
                File.WriteAllText(
                    legacy,
                    "#EXTM3U\n"
                    + "#EXTINF:-1,旧标题 - 旧歌手\n"
                    + "http://127.0.0.1/legacy.mp3\n");

                var old = PlaylistFile.ReadEntries(legacy);

                if (old.Count != 1 || old[0].Title != "旧标题 - 旧歌手" || old[0].Artist != null)
                {
                    Log(41, "Meting：旧歌单只有组合标题时被猜拆了歌手，或原标题丢了");
                    return false;
                }

                var mixed = Path.Combine(root, "mixed.m3u");
                File.WriteAllText(
                    mixed,
                    "#EXTM3U\n"
                    + "#EXTINF:-1,甲 - 乙\n"
                    + "#PLAYER-META:{\"title\":\"甲\",\"artist\":\"乙\"}\n"
                    + "http://127.0.0.1/one.mp3\n"
                    + "#EXTINF:-1,坏行保留\n"
                    + "#PLAYER-META:{not-json}\n"
                    + "http://127.0.0.1/two.mp3\n"
                    + "#PLAYER-META:{\"title\":\"孤儿\",\"artist\":\"谁\"}\n"
                    + "#EXTINF:-1,第三条原文\n"
                    + "#PLAYER-META:{\"title\":\"第三条\",\"artist\":\"歌手\",\"future\":1}\n"
                    + "http://127.0.0.1/three.mp3\n"
                    + "#PLAYER-META:{\"title\":\"被忽略\",\"artist\":\"谁\"}\n"
                    + "http://127.0.0.1/four.mp3\n");

                var entries = PlaylistFile.ReadEntries(mixed);

                if (entries.Count != 4 ||
                    entries[0].Title != "甲" || entries[0].Artist != "乙" ||
                    entries[1].Title != "坏行保留" || entries[1].Artist != null ||
                    entries[2].Title != "第三条" || entries[2].Artist != "歌手" ||
                    entries[3].Title != null || entries[3].Artist != null)
                {
                    Log(41, "Meting：扩展元数据的坏行降级、未知字段兼容或相邻条目绑定不对（"
                            + string.Join(" | ", entries.Select(
                                e => (e.Title ?? "∅") + "/" + (e.Artist ?? "∅"))) + "）");
                    return false;
                }

                var libraryName = "Meting元数据-" + Guid.NewGuid().ToString("N");
                var libraryPath = Path.Combine(PlaylistLibrary.Directory, libraryName + ".m3u8");

                try
                {
                    PlaylistLibrary.Save(libraryName, new[] { item });
                    var loaded = PlaylistLibrary.Load(libraryName);
                    var restored = loaded.Items.FirstOrDefault();

                    if (!loaded.Ok || restored == null ||
                        restored.Title != item.Title || restored.Artist != item.Artist ||
                        restored.DisplayName != item.DisplayName)
                    {
                        Log(41, "Meting：歌单库保存 / 载入没有恢复独立标题与歌手");
                        return false;
                    }
                }
                finally
                {
                    if (File.Exists(libraryPath)) File.Delete(libraryPath);
                    PlaylistUsage.Remove(libraryName);
                    PlaylistLibrary.Invalidate();
                }

                return true;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }

        private static bool CheckMetingFixedQueryHttp()
        {
            using var server = new FakeMetingServer();
            var baseUrl = server.MetingBaseUrl + "?token=smoke-token&extra=1";

            if (!MetingRequest.TryCreate(baseUrl, MetingServer.Netease, MetingKind.Song,
                    "591321", out var request, out var error) || request == null)
            {
                Log(41, "Meting 固定查询 HTTP：请求创建失败（" + error + "）");
                return false;
            }

            var fetched = Meting.FetchAsync(request).GetAwaiter().GetResult();

            if (!fetched.Ok || fetched.Tracks.Count != 1 ||
                server.Paths.All(p => !p.Contains("token=smoke-token", StringComparison.Ordinal)) ||
                server.Paths.All(p => !p.Contains("server=netease", StringComparison.Ordinal)) ||
                server.Paths.All(p => !p.Contains("type=song", StringComparison.Ordinal)))
            {
                Log(41, "Meting 固定查询 HTTP：服务请求没有带上固定参数（" + fetched.Error + "）");
                return false;
            }

            var playback = server.MetingBaseUrl
                           + "/?token=smoke-token&server=netease&type=url&id=591321&extra=1";

            if (!Meting.TryParsePlaybackUrl(playback, out var media, out var mediaError) ||
                media == null ||
                !media.LyricsUrl.Contains("token=smoke-token", StringComparison.Ordinal) ||
                !media.CoverUrl.Contains("token=smoke-token", StringComparison.Ordinal))
            {
                Log(41, "Meting 固定查询 HTTP：歌词 / 封面地址没有保留固定参数（" + mediaError + "）");
                return false;
            }

            var lyrics = Meting.FetchLyricsAsync(media).GetAwaiter().GetResult();
            var cover = Meting.FetchCoverAsync(media).GetAwaiter().GetResult();

            if (!lyrics.Ok || !cover.Ok ||
                server.Paths.All(p => !p.Contains("type=lrc", StringComparison.Ordinal) ||
                                       !p.Contains("token=smoke-token", StringComparison.Ordinal)) ||
                server.Paths.All(p => !p.Contains("type=pic", StringComparison.Ordinal) ||
                                       !p.Contains("token=smoke-token", StringComparison.Ordinal)))
            {
                Log(41, "Meting 固定查询 HTTP：歌词 / 封面请求没有带上固定参数（"
                        + lyrics.Message + " / " + cover.Message + "）");
                return false;
            }

            var fallbackPlayback = server.MetingBaseUrl
                                   + "/?token=smoke-token&server=netease&type=url&id=fallback";

            if (!Meting.TryParsePlaybackUrl(fallbackPlayback, out var fallbackMedia, out mediaError) ||
                fallbackMedia == null)
            {
                Log(41, "Meting 固定查询 HTTP：兜底播放地址解析失败（" + mediaError + "）");
                return false;
            }

            var fallbackCover = Meting.FetchCoverAsync(fallbackMedia).GetAwaiter().GetResult();

            if (!fallbackCover.Ok ||
                server.Paths.All(p => !p.Contains("type=song", StringComparison.Ordinal) ||
                                       !p.Contains("id=fallback", StringComparison.Ordinal) ||
                                       !p.Contains("token=smoke-token", StringComparison.Ordinal)))
            {
                Log(41, "Meting 固定查询 HTTP：type=song 封面兜底没有带上固定参数（"
                        + fallbackCover.Message + "）");
                return false;
            }

            var agents = server.UserAgentSnapshot();

            if (agents.Length < 4
                || agents.Any(agent => !string.Equals(agent, Meting.UserAgentClient, StringComparison.Ordinal))
                        || !Meting.UserAgentClient.Contains("local-player/1.57", StringComparison.Ordinal)
                || !Meting.UserAgentClient.Contains(Meting.RepositoryUrl, StringComparison.Ordinal)
                || agents.Any(agent => agent.Contains("smoke-token", StringComparison.OrdinalIgnoreCase)))
            {
                Log(41, "Meting 固定查询 HTTP：列表 / 歌词 / 封面 / 兜底没有全部带上含版本与仓库地址的 User-Agent（收到 "
                        + string.Join(" | ", agents) + "）");
                return false;
            }

            return true;
        }

        private static bool CheckMetingDialog()
        {
            using var server = new FakeMetingServer();
            using var dialog = new MetingDialog(string.Empty);

            dialog.Show();
            PumpMessages(200);

            foreach (Control control in dialog.Controls)
            {
                if (control.Bounds.Right > dialog.ClientSize.Width ||
                    control.Bounds.Bottom > dialog.ClientSize.Height)
                {
                    Log(41, "Meting 窗口：DPI 布局把控件摆到了客户区外面（" + control.Name + "）");
                    return false;
                }
            }

            if (dialog.ErrorForTest.Length != 0 || dialog.BuildRequestForTest() != null ||
                !dialog.ErrorForTest.Contains("地址", StringComparison.Ordinal))
            {
                Log(41, "Meting 窗口：空地址没有被拒绝，或提示不对");
                return false;
            }

            dialog.UseTestAddressForTest();

            if (dialog.BuildRequestForTest() != null ||
                !dialog.ErrorForTest.Contains("ID", StringComparison.Ordinal))
            {
                Log(41, "Meting 窗口：测试地址按钮没有填入地址，或空 ID 未被拒绝");
                return false;
            }

            dialog.SetFieldsForTest(server.MetingBaseUrl, MetingServer.Netease,
                MetingKind.Song, "591321");

            var request = dialog.BuildRequestForTest();

            if (request == null || request.Kind != MetingKind.Song ||
                !request.BuildUrl().Contains("server=netease", StringComparison.Ordinal) ||
                !request.BuildUrl().Contains("id=591321", StringComparison.Ordinal))
            {
                Log(41, "Meting 窗口：合法单曲没有生成请求");
                return false;
            }

            dialog.SetFieldsForTest(server.MetingBaseUrl + "?", MetingServer.Netease,
                MetingKind.Song, "591321");

            request = dialog.BuildRequestForTest();

            if (request == null ||
                request.BuildUrl() != server.MetingBaseUrl + "?server=netease&type=song&id=591321")
            {
                Log(41, "Meting 窗口：地址末尾的空 ? 没有保留成直接查询");
                return false;
            }

            dialog.SetFieldsForTest(server.MetingBaseUrl + "?token=abc%2Fdef", MetingServer.Netease,
                MetingKind.Song, "591321");

            request = dialog.BuildRequestForTest();

            if (request == null ||
                request.BuildUrl()
                    != server.MetingBaseUrl + "?token=abc%2Fdef&server=netease&type=song&id=591321")
            {
                Log(41, "Meting 窗口：固定查询参数没有带进请求");
                return false;
            }

            dialog.SetFieldsForTest(server.MetingBaseUrl, MetingServer.Tencent,
                MetingKind.Playlist, "abc_123");

            request = dialog.BuildRequestForTest();

            if (request == null || request.Kind != MetingKind.Playlist ||
                request.Server != MetingServer.Tencent)
            {
                Log(41, "Meting 窗口：腾讯 / 歌单选择没有带进请求");
                return false;
            }

            dialog.SetFieldsForTest(server.MetingBaseUrl, MetingServer.Netease,
                MetingKind.Song, "https://music.163.com/#/playlist?id=2619366284");

            request = dialog.BuildRequestForTest();

            if (request == null || request.Kind != MetingKind.Playlist ||
                request.Server != MetingServer.Netease ||
                !dialog.DetectedForTest.Contains("歌单", StringComparison.Ordinal))
            {
                Log(41, "Meting 窗口：粘贴歌单链接没有自动切换到歌单 / 显示识别结果");
                return false;
            }

            dialog.SetFieldsForTest(server.MetingBaseUrl, MetingServer.Netease,
                MetingKind.Song, "https://music.163.com/album?id=1");

            if (dialog.BuildRequestForTest() != null ||
                !dialog.ErrorForTest.Contains("链接", StringComparison.Ordinal))
            {
                Log(41, "Meting 窗口：相册链接没有被拒绝");
                return false;
            }

            dialog.CancelForTest();

            if (dialog.ResultForTest != null)
            {
                Log(41, "Meting 窗口：取消之后仍带出了请求");
                return false;
            }

            if (server.RequestCount != 0)
            {
                Log(41, "Meting 窗口：只是打开 / 填地址就发了网络请求");
                return false;
            }

            return true;
        }

        private static bool CheckMetingMainForm()
        {
            using var server = new FakeMetingServer();
            var song = MetingRequest.TryCreate(server.MetingBaseUrl, MetingServer.Netease,
                MetingKind.Song, "591321", out var songRequest, out var error);

            if (!song || songRequest == null)
            {
                Log(41, "Meting 主窗体：测试请求创建失败（" + error + "）");
                return false;
            }

            var songResult = Meting.FetchAsync(songRequest).GetAwaiter().GetResult();

            var playlistRequest = MetingRequest.TryCreate(server.MetingBaseUrl, MetingServer.Netease,
                MetingKind.Playlist, "2619366284", out var listRequest, out error);

            if (!playlistRequest || listRequest == null)
            {
                Log(41, "Meting 主窗体：歌单请求创建失败（" + error + "）");
                return false;
            }

            var playlistResult = Meting.FetchAsync(listRequest).GetAwaiter().GetResult();

            if (!songResult.Ok || songResult.Tracks.Count != 1 ||
                !playlistResult.Ok || playlistResult.Tracks.Count != 2 ||
                playlistResult.Skipped != 2)
            {
                Log(41, $"Meting 主窗体：假服务器结果不对（单曲 {songResult.Tracks.Count}、"
                        + $"歌单 {playlistResult.Tracks.Count}、跳过 {playlistResult.Skipped}）");
                return false;
            }

            var temp = Path.Combine(AppContext.BaseDirectory,
                "meting-mainform-" + Guid.NewGuid().ToString("N") + ".m3u");

            try
            {
                using var form = new 播放器.MainForm(Array.Empty<string>());

                form.Show();
                PumpMessages(300);

                if (form.MenuMeting == null ||
                    !form.MenuMeting.Text.Contains("Meting", StringComparison.Ordinal))
                {
                    Log(41, "Meting 主窗体：文件菜单里没有「从 Meting 获取」");
                    return false;
                }

                var added = form.ApplyMetingResultForTest(songResult);

                if (added != 1 || form.Playlist.Count != 1 ||
                    form.Playlist.Items[0].Title != "测试单曲" ||
                    form.Playlist.Items[0].Artist != "测试歌手" ||
                    form.Playlist.Items[0].DisplayName != "测试单曲 - 测试歌手")
                {
                    Log(41, "Meting 主窗体：单曲没有带标题 / 歌手加入列表");
                    return false;
                }

                if (form.Engine.HasMedia)
                {
                    Log(41, "Meting 主窗体：加入条目后不该自动播放");
                    return false;
                }

                added = form.ApplyMetingResultForTest(playlistResult);

                if (added != 2 || form.Playlist.Count != 3)
                {
                    Log(41, $"Meting 主窗体：歌单加入数量不对（新增 {added}、总数 {form.Playlist.Count}）");
                    return false;
                }

                if (form.ApplyMetingResultForTest(playlistResult) != 0 ||
                    form.Playlist.Count != 3 ||
                    !form.StatusText.Contains("没有新增", StringComparison.Ordinal))
                {
                    Log(41, "Meting 主窗体：重复获取没有去重，或状态栏没有说明");
                    return false;
                }

                form.Workspace.SetFilter("歌手乙");

                if (!form.Workspace.Matches(form.Playlist.Items[2]))
                {
                    Log(41, "Meting 主窗体：按歌手搜索匹配不到 Meting 条目");
                    return false;
                }

                form.Workspace.SetFilter(string.Empty);

                if (server.RequestCount != 2)
                {
                    Log(41, $"Meting 主窗体：加入条目时发了额外请求（共 {server.RequestCount} 次）");
                    return false;
                }

                if (!form.SavePlaylistToFile(temp))
                {
                    Log(41, "Meting 主窗体：保存 m3u 失败");
                    return false;
                }

                var entries = PlaylistFile.ReadEntries(temp);

                if (entries.Count != 3 ||
                    entries[0].Title != "测试单曲" ||
                    entries[0].Artist != "测试歌手")
                {
                    Log(41, "Meting 主窗体：保存的 m3u 没有保留独立标题 / 歌手");
                    return false;
                }

                form.Playlist.Clear();

                if (!form.LoadPlaylistFromFile(temp, replace: false) ||
                    form.Playlist.Count != 3)
                {
                    Log(41, "Meting 主窗体：重新载入 m3u 失败");
                    return false;
                }

                var restored = form.Playlist.Items.FirstOrDefault(
                    i => string.Equals(i.FilePath, songResult.Tracks[0].Url, StringComparison.OrdinalIgnoreCase));

                if (restored == null ||
                    restored.Title != "测试单曲" ||
                    restored.Artist != "测试歌手" ||
                    restored.DisplayName != "测试单曲 - 测试歌手")
                {
                    Log(41, "Meting 主窗体：重新载入后标题 / 歌手没有恢复（"
                            + (restored == null
                                ? "找不到条目"
                                : restored.Title + " / " + (restored.Artist ?? "∅")) + "）");
                    return false;
                }

                form.Close();
                PumpMessages(150);
            }
            finally
            {
                TryDelete(temp);
            }

            return true;
        }

        private static bool CheckMetingLive()
        {
            var configured = Environment.GetEnvironmentVariable("播放器_TEST_METING");

            if (string.IsNullOrWhiteSpace(configured))
            {
                Log(41, "Meting：没设 播放器_TEST_METING，跳过真实接口那一段"
                        + "（本次只验本地假服务器；要打真服务就设成 1 或它的地址）");
                return true;
            }

            var baseUrl = string.Equals(configured, "1", StringComparison.Ordinal)
                ? Meting.TestBaseUrl
                : configured;

            try
            {
                if (!MetingRequest.TryCreate(baseUrl, MetingServer.Netease, MetingKind.Song,
                        "591321", out var song, out var error) || song == null)
                {
                    Log(41, "Meting 真实接口：单曲请求创建失败（" + error + "）");
                    return false;
                }

                var songResult = Meting.FetchAsync(song).GetAwaiter().GetResult();

                if (!songResult.Ok || songResult.Tracks.Count == 0)
                {
                    Log(41, "Meting 真实接口：单曲没有取到（" + (songResult.Error ?? "0 条") + "）");
                    return false;
                }

                if (!MetingRequest.TryCreate(baseUrl, MetingServer.Netease, MetingKind.Playlist,
                        "2619366284", out var list, out error) || list == null)
                {
                    Log(41, "Meting 真实接口：歌单请求创建失败（" + error + "）");
                    return false;
                }

                var listResult = Meting.FetchAsync(list).GetAwaiter().GetResult();

                if (!listResult.Ok || listResult.Tracks.Count == 0)
                {
                    Log(41, "Meting 真实接口：歌单没有取到（" + (listResult.Error ?? "0 条") + "）");
                    return false;
                }

                if (!Meting.TryParsePlaybackUrl(songResult.Tracks[0].Url, out var media, out var mediaError) ||
                    media == null)
                {
                    Log(41, "Meting 真实接口：播放地址没有解析成 lrc / pic（" + mediaError + "）");
                    return false;
                }

                var lyrics = Meting.FetchLyricsAsync(media).GetAwaiter().GetResult();
                var cover = Meting.FetchCoverAsync(media).GetAwaiter().GetResult();

                if (!lyrics.Ok || lyrics.Value == null || lyrics.Value.IsEmpty)
                {
                    Log(41, "Meting 真实接口：歌词没有取到（" + lyrics.Message + "）");
                    return false;
                }

                if (!cover.Ok || cover.Value == null || !LrcApi.LooksLikeImage(cover.Value))
                {
                    Log(41, "Meting 真实接口：封面没有取到（" + cover.Message + "）");
                    return false;
                }

                Log(41, $"Meting 真实接口正常：单曲 {songResult.Tracks.Count} 项（"
                        + songResult.Tracks[0].DisplayName + "）、歌单 " + listResult.Tracks.Count
                        + " 项；歌词 " + lyrics.Value.Lines.Count + " 行、封面 "
                        + cover.Value.Length + " 字节");
                return true;
            }
            catch (Exception ex)
            {
                Log(41, "Meting 真实接口失败：" + ex.Message);
                return false;
            }
        }
    }
}

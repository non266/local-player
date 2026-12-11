// 1.42.0：Meting 分享链接解析（纯逻辑）。
//
// 不联网：这里只验“链接形状 → 平台 / 类型 / ID”，以及 MetingRequest 是否真的
// 把链接里的平台 / 类型带进最终请求。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckMetingReferences()
        {
            const string baseUrl = "https://api.injahow.cn/meting/";

            var links = new (string Text, MetingServer Server, MetingKind Kind, string Id)[]
            {
                ("https://music.163.com/song?id=591321", MetingServer.Netease, MetingKind.Song, "591321"),
                ("https://music.163.com/#/song?id=591321", MetingServer.Netease, MetingKind.Song, "591321"),
                ("https://music.163.com/playlist?id=2619366284", MetingServer.Netease, MetingKind.Playlist, "2619366284"),
                ("https://music.163.com/#/playlist?id=2619366284", MetingServer.Netease, MetingKind.Playlist, "2619366284"),
                ("https://y.music.163.com/m/song?id=591321", MetingServer.Netease, MetingKind.Song, "591321"),
                ("https://y.music.163.com/m/playlist?id=2619366284", MetingServer.Netease, MetingKind.Playlist, "2619366284"),
                ("https://y.qq.com/n/ryqq/songDetail/003OUlho2HcRHC", MetingServer.Tencent, MetingKind.Song, "003OUlho2HcRHC"),
                ("https://y.qq.com/n/ryqq/playlist/752123456", MetingServer.Tencent, MetingKind.Playlist, "752123456"),
                ("https://y.qq.com/n/yqq/song/003OUlho2HcRHC.html", MetingServer.Tencent, MetingKind.Song, "003OUlho2HcRHC"),
                ("https://y.qq.com/n/yqq/playlist/752123456.html", MetingServer.Tencent, MetingKind.Playlist, "752123456"),
                ("https://i.y.qq.com/v8/playsong.html?songmid=003OUlho2HcRHC", MetingServer.Tencent, MetingKind.Song, "003OUlho2HcRHC"),
                ("https://music.163.com/song?id=abc-123", MetingServer.Netease, MetingKind.Song, "abc-123")
            };

            foreach (var link in links)
            {
                if (!Meting.TryParseReference(
                        link.Text, MetingServer.Netease, MetingKind.Song,
                        out var reference, out var error) ||
                    reference == null ||
                    reference.Server != link.Server ||
                    reference.Kind != link.Kind ||
                    reference.Id != link.Id)
                {
                    Log(41, "Meting 分享链接：" + link.Text + " 没有解析成 "
                            + link.Server + " / " + link.Kind + " / " + link.Id
                            + "（" + (reference?.Describe() ?? error) + "）");
                    return false;
                }
            }

            var fallback = MetingReferenceFallback();
            if (fallback == null)
            {
                Log(41, "Meting 分享链接：纯 ID 没有沿用窗口选择的平台 / 类型");
                return false;
            }

            var bad = new (string Text, string Reason)[]
            {
                ("https://music.163.com/album?id=1", "相册链接"),
                ("https://music.163.com/artist?id=1", "歌手链接"),
                ("https://music.163.com/search?keyword=x", "搜索链接"),
                ("https://163cn.tv/abc", "短链"),
                ("https://c6.y.qq.com/base/fcgi-bin/u?__=abc", "QQ 短链"),
                ("https://example.com/song?id=1", "陌生主机"),
                ("https://music.163.com/song?id=", "空 ID"),
                ("https://music.163.com/song%ZZ", "坏掉的百分号编码"),
                ("ftp://music.163.com/song?id=1", "非 http 协议"),
                ("https://user:pass@music.163.com/song?id=1", "账号口令"),
                ("", "空文本")
            };

            foreach (var item in bad)
            {
                if (Meting.TryParseReference(
                        item.Text, MetingServer.Netease, MetingKind.Song,
                        out _, out var error))
                {
                    Log(41, "Meting 分享链接：" + item.Reason + "没有被拒绝（" + item.Text + "）");
                    return false;
                }

                if (error.Length == 0)
                {
                    Log(41, "Meting 分享链接：" + item.Reason + "没有给出原因");
                    return false;
                }
            }

            if (!Meting.TryParseReference(
                    "https://music.163.com/#/playlist?id=2619366284",
                    MetingServer.Netease, MetingKind.Song, out var playlistReference, out _) ||
                playlistReference == null ||
                playlistReference.Kind != MetingKind.Playlist)
            {
                Log(41, "Meting 分享链接：window 选单曲时歌单链接没有覆盖类型");
                return false;
            }

            if (!MetingRequest.TryCreate(
                    baseUrl, MetingServer.Netease, MetingKind.Song,
                    "https://music.163.com/#/playlist?id=2619366284",
                    out var request, out var requestError) ||
                request == null ||
                request.Kind != MetingKind.Playlist ||
                request.Id != "2619366284" ||
                !request.BuildUrl().Contains("server=netease", StringComparison.Ordinal) ||
                !request.BuildUrl().Contains("type=playlist", StringComparison.Ordinal) ||
                !request.BuildUrl().Contains("id=2619366284", StringComparison.Ordinal))
            {
                Log(41, "Meting 分享链接：MetingRequest 没有把链接里的歌单带进请求（"
                        + requestError + "）");
                return false;
            }

            if (!MetingRequest.TryCreate(
                    baseUrl, MetingServer.Tencent, MetingKind.Playlist, "003OUlho2HcRHC",
                    out var plainRequest, out var plainError) ||
                plainRequest == null ||
                plainRequest.Server != MetingServer.Tencent ||
                plainRequest.Kind != MetingKind.Playlist ||
                plainRequest.Id != "003OUlho2HcRHC")
            {
                Log(41, "Meting 分享链接：纯 ID 的平台 / 类型没有沿用（" + plainError + "）");
                return false;
            }

            if (MetingRequest.TryCreate(
                    baseUrl, MetingServer.Netease, MetingKind.Song,
                    "https://music.163.com/song?id=" + new string('x', Meting.MaximumShareLinkLength + 1),
                    out _, out var longError) ||
                !longError.Contains("太长", StringComparison.Ordinal))
            {
                Log(41, "Meting 分享链接：超长文本没有被拒绝");
                return false;
            }

            return true;
        }

        private static MetingReference? MetingReferenceFallback()
        {
            if (!Meting.TryParseReference(
                    "  abc_123 ", MetingServer.Tencent, MetingKind.Playlist,
                    out var reference, out _))
                return null;

            return reference is { Server: MetingServer.Tencent, Kind: MetingKind.Playlist, Id: "abc_123" }
                ? reference
                : null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

// Meting 在线音乐：把"平台 + 单曲 / 歌单 ID"换成播放地址。
//
// 这一份只放纯逻辑：地址 / ID 校验、URL 组装、JSON 解析、结果形状。
// 网络请求在 Meting.Http.cs。两者拆开是为了让冒烟测试能直接断言
// "HTTP 200 但正文是 {"error":...}" 这种 Meting 的真实行为，而不碰外网。

namespace 播放器.Core
{
    /// <summary>Meting 支持的音乐平台（以测试服务实际接受的值为准）。</summary>
    public enum MetingServer
    {
        Netease,
        Tencent
    }

    /// <summary>取单曲还是整张歌单。</summary>
    public enum MetingKind
    {
        Song,
        Playlist
    }

    /// <summary>Meting 返回的一首歌：名称、歌手、播放地址，以及可选的封面 / 歌词代理地址。</summary>
    public sealed class MetingTrack
    {
        public MetingTrack(string name, string? artist, string url, string? lyricsUrl = null, string? coverUrl = null)
        {
            Name = name ?? string.Empty;
            Artist = string.IsNullOrWhiteSpace(artist) ? null : artist.Trim();
            Url = url ?? string.Empty;
            LyricsUrl = string.IsNullOrWhiteSpace(lyricsUrl) ? null : lyricsUrl.Trim();
            CoverUrl = string.IsNullOrWhiteSpace(coverUrl) ? null : coverUrl.Trim();
        }

        public string Name { get; }

        public string? Artist { get; }

        /// <summary>Meting 的 <c>type=url</c> 播放地址（点播放时由它 302 到平台 CDN）。</summary>
        public string Url { get; }

        /// <summary>服务端返回的 <c>lrc</c> 代理地址；没有或格式不对时为 <c>null</c>。</summary>
        public string? LyricsUrl { get; }

        /// <summary>服务端返回的 <c>pic</c> 代理地址；没有或格式不对时为 <c>null</c>。</summary>
        public string? CoverUrl { get; }

        /// <summary>列表里显示的名字；歌手为空时只显示曲名。</summary>
        public string DisplayName =>
            string.IsNullOrWhiteSpace(Artist) ? Name : Name + " - " + Artist;

        public override string ToString() => DisplayName;
    }

    /// <summary>一次已经校验过的 Meting 请求。</summary>
    public sealed class MetingRequest
    {
        private MetingRequest(string baseUrl, MetingServer server, MetingKind kind, string id)
        {
            BaseUrl = baseUrl;
            Server = server;
            Kind = kind;
            Id = id;
        }

        /// <summary>归一化之后的服务地址（不带尾部斜杠）。</summary>
        public string BaseUrl { get; }

        public MetingServer Server { get; }

        public MetingKind Kind { get; }

        public string Id { get; }

        public string BuildUrl() => Meting.BuildUrl(BaseUrl, Server, Kind, Id);

        /// <summary>
        /// 校验并创建请求。<paramref name="error"/> 是能直接显示给用户的中文原因。
        /// </summary>
        public static bool TryCreate(
            string? baseUrl,
            MetingServer server,
            MetingKind kind,
            string? id,
            out MetingRequest? request,
            out string error)
        {
            request = null;

            var normalizedBase = Meting.NormalizeBaseUrl(baseUrl);

            if (normalizedBase.Length == 0)
            {
                error = "请填写 Meting API 地址（测试可用 " + Meting.TestBaseUrl + "）";
                return false;
            }

            if (!Meting.LooksLikeBaseUrl(normalizedBase))
            {
                error = "Meting API 地址看起来不对：要以 http:// 或 https:// 开头，"
                        + "可以带自己的查询参数；不要带账号口令或 # 后面的内容，"
                        + "查询里也不要写 server / type / id（这三个由程序填写）";
                return false;
            }

            // 1.43.0：分享文案里常常带着标题与平台名，先取出唯一一条链接。
            if (!Meting.TryExtractSingleLink(id, out var linkText, out error))
                return false;

            // 1.42.0：既接受纯 ID，也接受网易云 / QQ 的分享链接；
            // 链接里的平台 / 类型优先于窗口当前选择。
            if (!Meting.TryParseReference(linkText, server, kind, out var reference, out error))
                return false;

            request = new MetingRequest(
                normalizedBase, reference!.Server, reference.Kind, reference.Id);
            error = string.Empty;
            return true;
        }
    }

    /// <summary>一次 Meting 获取的结果；失败时只有 <see cref="Error"/>。</summary>
    public sealed class MetingFetchResult
    {
        private MetingFetchResult(
            IReadOnlyList<MetingTrack>? tracks,
            int skipped,
            bool truncated,
            string? error)
        {
            Tracks = tracks ?? Array.Empty<MetingTrack>();
            Skipped = skipped;
            Truncated = truncated;
            Error = error;
        }

        public IReadOnlyList<MetingTrack> Tracks { get; }

        /// <summary>服务端给了、但因为没有可播放地址 / 重复而被跳过的条数。</summary>
        public int Skipped { get; }

        /// <summary>服务端结果超过条目上限，只取了前 <see cref="Meting.MaximumTracks"/> 条。</summary>
        public bool Truncated { get; }

        /// <summary>失败原因；<c>null</c> 表示这次请求本身成功（可能返回 0 条）。</summary>
        public string? Error { get; }

        public bool Ok => Error == null;

        internal static MetingFetchResult Success(
            IReadOnlyList<MetingTrack> tracks, int skipped, bool truncated) =>
            new MetingFetchResult(tracks, skipped, truncated, null);

        internal static MetingFetchResult Fail(string error, int skipped = 0) =>
            new MetingFetchResult(null, skipped, false, Meting.RedactUrlQueries(error));
    }

    /// <summary>
    /// Meting API 客户端（纯逻辑部分）。
    /// <para>
    /// 测试服务 <see href="https://api.injahow.cn/meting/">api.injahow.cn/meting</see>
    /// 的接口是 <c>?server=netease|tencent&amp;type=song|playlist&amp;id=...</c>；
    /// 成功返回数组，失败**也可能返回 HTTP 200** 的 <c>{"error":"..."}</c>，
    /// 而且单曲 / 歌单的 JSON 有时是 <c>text/html</c>——所以正文一定要按 JSON 解析，
    /// 不能看 Content-Type 或只看状态码。
    /// </para>
    /// </summary>
    public static partial class Meting
    {
        /// <summary>项目公开仓库；Meting 的 User-Agent 用它标识来源，不读设置、不带查询参数。</summary>
        internal const string RepositoryUrl = "https://github.com/non266/local-player";

        /// <summary>User-Agent 里的程序版本；发版时与 csproj 一起更新。</summary>
        internal const string UserAgentVersion = "1.51";

        /// <summary>Meting API、歌词与封面（含 <c>type=song</c> 兜底）共用的来源标记。</summary>
        internal const string UserAgentClient =
            "local-player/" + UserAgentVersion + " (Meting client; " + RepositoryUrl + ")";

        /// <summary>分享短链展开使用的来源标记。</summary>
        internal const string UserAgentShortLink =
            "local-player/" + UserAgentVersion + " (Meting short link; " + RepositoryUrl + ")";

        /// <summary>所有者指定的测试地址；不会自动发请求，只用于提示与「填入测试地址」。</summary>
        public const string TestBaseUrl = "https://api.injahow.cn/meting/";

        /// <summary>单次 JSON 响应上限。</summary>
        public const int MaximumResponseBytes = 4 * 1024 * 1024;

        /// <summary>一次最多取多少条；触顶会明确告诉用户，不静默截断。</summary>
        public const int MaximumTracks = 2000;

        /// <summary>ID 长度上限。</summary>
        public const int MaximumIdLength = 100;

        /// <summary>曲名 / 歌手长度上限。</summary>
        public const int MaximumTitleLength = 200;

        /// <summary>播放地址长度上限（签名参数可能很长）。</summary>
        public const int MaximumUrlLength = 4096;

        /// <summary>服务地址长度上限。</summary>
        public const int MaximumBaseUrlLength = 500;

        public static string ServerValue(MetingServer server) =>
            server == MetingServer.Tencent ? "tencent" : "netease";

        public static string KindValue(MetingKind kind) =>
            kind == MetingKind.Playlist ? "playlist" : "song";

        public static string ServerDisplayName(MetingServer server) =>
            server == MetingServer.Tencent ? "QQ 音乐" : "网易云音乐";

        public static string KindDisplayName(MetingKind kind) =>
            kind == MetingKind.Playlist ? "歌单" : "单曲";

        /// <summary>
        /// 把用户填的地址收拾成内部形式：补协议、去路径尾部斜杠。
        /// <para>这里没有默认值；空串就是空串。</para>
        /// <para>
        /// 只裁 <c>? 之前</c> 的路径：查询值末尾的 <c>/</c> 是值的一部分，不能跟着裁。
        /// </para>
        /// </summary>
        public static string NormalizeBaseUrl(string? baseUrl)
        {
            var text = (baseUrl ?? string.Empty).Trim();

            if (text.Length == 0) return string.Empty;

            if (!text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                !HasExplicitScheme(text))
                text = "https://" + text;

            var question = text.IndexOf('?');

            if (question < 0) return text.TrimEnd('/');

            return text[..question].TrimEnd('/') + text[question..];
        }

        /// <summary>
        /// 开头是不是已经写了某种协议（<c>ftp://</c>、<c>mailto:</c> 这类）。
        /// 只看第一个冒号之前，避免把查询值里的 <c>http://</c> 当成协议。
        /// </summary>
        private static bool HasExplicitScheme(string text)
        {
            var colon = text.IndexOf(':');

            if (colon <= 0 || colon + 2 >= text.Length) return false;
            if (text[colon + 1] != '/' || text[colon + 2] != '/') return false;
            if (!char.IsAsciiLetter(text[0])) return false;

            for (var i = 1; i < colon; i++)
            {
                var ch = text[i];
                if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('+' or '-' or '.'))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// 地址是否像一个能用的 Meting 服务：只接受 http/https，拒绝账号口令与 fragment。
        /// <para>
        /// 允许自带的固定查询参数（<c>http://ip/api?token=…</c>）；空 <c>?</c> 也允许。
        /// 查询里不能再写 <c>server</c> / <c>type</c> / <c>id</c>：这三个由程序追加，
        /// 重复了服务端取哪个值就说不清。和 LrcApi 一样要求主机名是 ASCII 的字母数字 / 点 /
        /// 短横线 / 端口那一套；<c>Uri.TryCreate</c> 会把 "https://这不是地址" 也认成
        /// 一个国际化域名，不能只靠它。
        /// </para>
        /// </summary>
        public static bool LooksLikeBaseUrl(string? baseUrl)
        {
            var text = NormalizeBaseUrl(baseUrl);

            if (text.Length == 0 || text.Length > MaximumBaseUrlLength) return false;
            foreach (var ch in text)
            {
                if (char.IsWhiteSpace(ch)) return false;
            }

            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return false;

            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
            if (uri.Host.Length == 0) return false;
            if (!string.IsNullOrEmpty(uri.UserInfo)) return false;

            if (!string.IsNullOrEmpty(uri.Fragment)) return false;

            // 自己看原始文本：Uri.Query 会重新拼一遍，判断「空 ?」/ 保留参数时不如原文可靠。
            if (text.Contains('#')) return false;

            var question = text.IndexOf('?');

            if (question >= 0 && !MetingQuery.IsValidFixedQuery(text[(question + 1)..]))
                return false;

            foreach (var ch in uri.Host)
            {
                var ok = char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-' or ':' or '[' or ']';

                if (!ok) return false;
            }

            return true;
        }

        /// <summary>
        /// 单曲 / 歌单 ID：去首尾空白，只留 ASCII 字母、数字、<c>-</c>、<c>_</c>。
        /// 不合格返回空串；这里不抛异常。
        /// </summary>
        public static string NormalizeId(string? id)
        {
            var text = (id ?? string.Empty).Trim();

            if (text.Length == 0 || text.Length > MaximumIdLength) return string.Empty;

            foreach (var ch in text)
            {
                var ok = char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_';

                if (!ok) return string.Empty;
            }

            return text;
        }

        /// <summary>
        /// 组装请求地址。无效的地址 / ID 返回空串（调用方应当先用
        /// <see cref="MetingRequest.TryCreate"/> 校验）。
        /// </summary>
        public static string BuildUrl(
            string? baseUrl, MetingServer server, MetingKind kind, string? id)
        {
            var root = NormalizeBaseUrl(baseUrl);
            var cleanId = NormalizeId(id);

            if (root.Length == 0 || !LooksLikeBaseUrl(root) || cleanId.Length == 0)
                return string.Empty;

            var builder = new StringBuilder(root);

            // 无查询：保持 1.41 / 1.42 的 /?server=…；
            // 空 ?：已经就位，直接接 server=…；
            // 有固定参数：接在已有查询后面，不能把别人的参数冲掉。
            var question = root.IndexOf('?');

            if (question < 0)
                builder.Append("/?");
            else if (question < root.Length - 1)
                builder.Append('&');

            builder.Append("server=").Append(ServerValue(server));
            builder.Append("&type=").Append(KindValue(kind));
            builder.Append("&id=").Append(Uri.EscapeDataString(cleanId));

            return builder.ToString();
        }

        private static readonly Regex UrlInText = new Regex(
            "https?://[^\\s\"'<>]+",
            RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>
        /// 把文本里出现的 http(s) 地址的 query / fragment 去掉，只留下 scheme、主机和路径。
        /// <para>
        /// 只用于**错误文本和日志**：地址里的固定查询可能有令牌，网络异常常把完整 URL
        /// 写进异常消息。请求本身仍然带着原参数发出去。
        /// </para>
        /// </summary>
        internal static string RedactUrlQueries(string? text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? string.Empty;

            return UrlInText.Replace(text, match =>
            {
                var value = match.Value;
                var cut = value.IndexOfAny(new[] { '?', '#' });
                return cut < 0 ? value : value[..cut];
            });
        }

        /// <summary>
        /// 解析 Meting 返回的 JSON。根必须是数组；根对象带 <c>error</c> 时把错误带出来。
        /// </summary>
        public static MetingFetchResult ParseTracks(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return MetingFetchResult.Fail("Meting 服务返回了空响应");

            JsonDocument document;

            try
            {
                document = JsonDocument.Parse(
                    json,
                    new JsonDocumentOptions
                    {
                        AllowTrailingCommas = false,
                        MaxDepth = 16
                    });
            }
            catch (JsonException ex)
            {
                return MetingFetchResult.Fail("Meting 返回的不是有效 JSON：" + Shorten(ex.Message, 160));
            }

            using (document)
            {
                var root = document.RootElement;

                if (root.ValueKind == JsonValueKind.Object)
                {
                    if (root.TryGetProperty("error", out var error) &&
                        error.ValueKind == JsonValueKind.String)
                    {
                        return MetingFetchResult.Fail(
                            "Meting 返回错误：" + Shorten(NormalizeText(error.GetString(), 200), 200));
                    }

                    return MetingFetchResult.Fail("Meting 返回的不是单曲 / 歌单数组");
                }

                if (root.ValueKind != JsonValueKind.Array)
                    return MetingFetchResult.Fail("Meting 返回的不是单曲 / 歌单数组");

                var tracks = new List<MetingTrack>();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var skipped = 0;
                var truncated = false;

                foreach (var item in root.EnumerateArray())
                {
                    if (tracks.Count >= MaximumTracks)
                    {
                        truncated = true;
                        continue;
                    }

                    if (item.ValueKind != JsonValueKind.Object)
                    {
                        skipped++;
                        continue;
                    }

                    var name = NormalizeText(ReadString(item, "name"), MaximumTitleLength);
                    var artist = NormalizeText(ReadString(item, "artist"), MaximumTitleLength);
                    var url = NormalizeTrackUrl(ReadString(item, "url"));
                    var lyricsUrl = NormalizeTrackUrl(ReadString(item, "lrc"));
                    var coverUrl = NormalizeTrackUrl(ReadString(item, "pic"));

                    if (url.Length == 0)
                    {
                        skipped++;
                        continue;
                    }

                    if (!seen.Add(url))
                    {
                        skipped++;
                        continue;
                    }

                    if (name.Length == 0) name = "未命名曲目";

                    tracks.Add(new MetingTrack(
                        name, artist, url,
                        lyricsUrl.Length > 0 ? lyricsUrl : null,
                        coverUrl.Length > 0 ? coverUrl : null));
                }

                if (tracks.Count == 0 && skipped > 0)
                {
                    return MetingFetchResult.Fail(
                        "Meting 返回的条目里没有可播放的链接（跳过 " + skipped + " 项）",
                        skipped);
                }

                return MetingFetchResult.Success(tracks, skipped, truncated);
            }
        }

        private static string? ReadString(JsonElement item, string name)
        {
            if (!item.TryGetProperty(name, out var value)) return null;
            if (value.ValueKind != JsonValueKind.String) return null;

            return value.GetString();
        }

        /// <summary>播放地址只接受 http / https，且不能带账号口令。</summary>
        public static string NormalizeTrackUrl(string? url)
        {
            var text = (url ?? string.Empty).Trim();

            if (text.Length == 0 || text.Length > MaximumUrlLength) return string.Empty;

            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) return string.Empty;

            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                return string.Empty;

            if (uri.Host.Length == 0 || !string.IsNullOrEmpty(uri.UserInfo)) return string.Empty;

            return text;
        }

        /// <summary>
        /// 单行化 + 截断：Meting 的曲名可能带换行 / 控制字符，直接写进 m3u 会把歌单撑坏。
        /// </summary>
        public static string NormalizeText(string? text, int maximumLength)
        {
            var source = text ?? string.Empty;
            var builder = new StringBuilder(Math.Min(source.Length, Math.Max(0, maximumLength)));
            var pendingSpace = false;

            foreach (var ch in source)
            {
                if (char.IsControl(ch) || char.IsWhiteSpace(ch))
                {
                    pendingSpace = builder.Length > 0;
                    continue;
                }

                if (pendingSpace && builder.Length > 0) builder.Append(' ');

                pendingSpace = false;
                builder.Append(ch);
            }

            var value = builder.ToString().Trim();

            if (maximumLength <= 0) return string.Empty;
            if (value.Length <= maximumLength) return value;

            return value.Substring(0, maximumLength - 1) + "…";
        }

        private static string Shorten(string? text, int maximumLength)
        {
            var value = (text ?? string.Empty).Trim();

            if (value.Length <= maximumLength) return value;

            return value.Substring(0, maximumLength - 1) + "…";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Text.Json;

// Meting 条目的封面 / 歌词（1.42.0）。
//
// 播放地址是 type=url 的代理；同一平台 / 同一 ID 的图片与歌词分别是 type=pic / type=lrc。
// 这里从播放地址推导出这两个地址，并把歌词 / 图片的字节校验抽成纯逻辑，
// 网络请求在 Meting.Media.Http.cs。不把封面或歌词写进媒体目录。

namespace 播放器.Core
{
    /// <summary>从 <c>type=url</c> 播放地址推导出来的封面 / 歌词地址。</summary>
    public sealed class MetingMediaReference
    {
        internal MetingMediaReference(
            string playbackUrl,
            MetingServer server,
            string id,
            string lyricsUrl,
            string coverUrl)
        {
            PlaybackUrl = playbackUrl;
            Server = server;
            Id = id;
            LyricsUrl = string.IsNullOrWhiteSpace(lyricsUrl) ? string.Empty : lyricsUrl;
            CoverUrl = string.IsNullOrWhiteSpace(coverUrl) ? string.Empty : coverUrl;
        }

        public string PlaybackUrl { get; }

        public MetingServer Server { get; }

        public string Id { get; }

        public string LyricsUrl { get; }

        public string CoverUrl { get; }

        /// <summary>
        /// 用条目自带的 <c>lrc</c> / <c>pic</c> 地址覆盖推导值（只接受 http/https）。
        /// 没有提供或格式不对时保留原来的推导地址。
        /// </summary>
        public MetingMediaReference WithSourceUrls(string? lyricsUrl, string? coverUrl)
        {
            var lyrics = Meting.NormalizeTrackUrl(lyricsUrl);
            var cover = Meting.NormalizeTrackUrl(coverUrl);

            return new MetingMediaReference(
                PlaybackUrl,
                Server,
                Id,
                lyrics.Length > 0 ? lyrics : LyricsUrl,
                cover.Length > 0 ? cover : CoverUrl);
        }
    }

    /// <summary>一次 Meting 媒体请求的结果；失败不抛异常。</summary>
    public sealed class MetingMediaResult<T> where T : class
    {
        private MetingMediaResult(T? value, string message)
        {
            Value = value;
            Message = message;
        }

        public T? Value { get; }

        /// <summary>能直接显示给用户的中文说明。</summary>
        public string Message { get; }

        public bool Ok => Value != null;

        public static MetingMediaResult<T> Success(T value, string message) =>
            new MetingMediaResult<T>(value, message);

        public static MetingMediaResult<T> Fail(string message) =>
            new MetingMediaResult<T>(null, Meting.RedactUrlQueries(message));
    }

    public static partial class Meting
    {
        /// <summary>歌词正文上限。</summary>
        public const int MaximumLyricsBytes = 1 * 1024 * 1024;

        /// <summary>封面字节上限；与在线缓存的单张封面上限一致。</summary>
        public const int MaximumCoverBytes = 4 * 1024 * 1024;

        /// <summary>
        /// 从 <c>type=url</c> 播放地址认出平台 / ID，并算出 <c>type=lrc</c> / <c>type=pic</c> 地址。
        /// <para>不是 Meting 的 <c>type=url</c> 代理（或地址不合法）时返回 false；调用方据此决定不发请求。</para>
        /// </summary>
        public static bool TryParsePlaybackUrl(
            string? playbackUrl, out MetingMediaReference? reference, out string error)
        {
            reference = null;

            var clean = NormalizeTrackUrl(playbackUrl);

            if (clean.Length == 0)
            {
                error = "不是可用的 Meting 播放地址";
                return false;
            }

            if (!Uri.TryCreate(clean, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                uri.Host.Length == 0 ||
                !string.IsNullOrEmpty(uri.UserInfo))
            {
                error = "不是可用的 Meting 播放地址";
                return false;
            }

            Dictionary<string, string> values;

            try
            {
                values = ParseQuery(uri.Query.TrimStart('?'));
            }
            catch (Exception)
            {
                error = "Meting 播放地址里的查询参数解析不了";
                return false;
            }

            if (!values.TryGetValue("type", out var type) ||
                !string.Equals(type, "url", StringComparison.OrdinalIgnoreCase))
            {
                error = "这不是 Meting 的 type=url 播放地址";
                return false;
            }

            if (!values.TryGetValue("server", out var serverText) ||
                !TryParseServer(serverText, out var server))
            {
                error = "Meting 播放地址里的平台不认识";
                return false;
            }

            if (!values.TryGetValue("id", out var rawId))
            {
                error = "Meting 播放地址里没有 ID";
                return false;
            }

            var id = NormalizeId(rawId);

            if (id.Length == 0)
            {
                error = "Meting 播放地址里的 ID 不合法";
                return false;
            }

            var lyricsUrl = BuildMediaUrl(clean, "lrc");
            var coverUrl = BuildMediaUrl(clean, "pic");

            if (lyricsUrl.Length == 0 || coverUrl.Length == 0)
            {
                error = "拼不出 Meting 的歌词 / 封面地址";
                return false;
            }

            reference = new MetingMediaReference(clean, server, id, lyricsUrl, coverUrl);
            error = string.Empty;
            return true;
        }

        /// <summary>
        /// 把播放地址的 <c>type</c> 换成 <paramref name="type"/>（只接受 lrc / pic），
        /// 保留服务地址的 scheme / host / port / path，以及自己的固定查询参数。
        /// </summary>
        public static string BuildMediaUrl(string? playbackUrl, string type)
        {
            if (!string.Equals(type, "lrc", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(type, "pic", StringComparison.OrdinalIgnoreCase))
                return string.Empty;

            return BuildMediaVariantUrl(playbackUrl, type.ToLowerInvariant());
        }

        /// <summary>
        /// 服务内部用：把 Meting 播放地址的 <c>type</c> 换成 <paramref name="type"/>。
        /// <para>
        /// 除了 lrc / pic，还要拼 <c>type=song</c> 做封面兜底。不能经过
        /// <c>UriBuilder.Query</c> 或「只取路径再 BuildUrl」：前者会重写别人的固定参数，
        /// 后者会把 <c>http://ip/api?token=…</c> 变成另一个路径。
        /// </para>
        /// </summary>
        internal static string BuildMediaVariantUrl(string? playbackUrl, string type)
        {
            var clean = NormalizeTrackUrl(playbackUrl);

            if (clean.Length == 0)
                return string.Empty;

            if (!Uri.TryCreate(clean, UriKind.Absolute, out var uri))
                return string.Empty;

            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
                return string.Empty;

            if (uri.Host.Length == 0 || !string.IsNullOrEmpty(uri.UserInfo))
                return string.Empty;

            // Fragment 不属于请求；保留原始路径和查询，不经过 UriBuilder 重排。
            var noFragment = clean;
            var hash = noFragment.IndexOf('#');

            if (hash >= 0) noFragment = noFragment[..hash];

            var question = noFragment.IndexOf('?');
            var query = question >= 0 ? noFragment[(question + 1)..] : string.Empty;
            var pathAndAuthority = question >= 0 ? noFragment[..question] : noFragment;

            Dictionary<string, string> values;

            try
            {
                values = ParseQuery(query);
            }
            catch (Exception)
            {
                return string.Empty;
            }

            if (!values.TryGetValue("server", out var serverText) ||
                !TryParseServer(serverText, out var server))
                return string.Empty;

            if (!values.TryGetValue("id", out var rawId))
                return string.Empty;

            var id = NormalizeId(rawId);

            if (id.Length == 0) return string.Empty;

            var rebuilt = MetingQuery.RebuildWith(
                query, ServerValue(server), type.ToLowerInvariant(), id);

            return pathAndAuthority + "?" + rebuilt;
        }

        /// <summary>
        /// 把 <c>type=lrc</c> 的正文变成 <see cref="LyricsDocument"/>。
        /// HTML、错误 JSON、空正文都返回失败，不把错误页当歌词。
        /// </summary>
        public static MetingMediaResult<LyricsDocument> ParseLyricsText(string? text)
        {
            var trimmed = (text ?? string.Empty).Trim();

            if (trimmed.Length == 0)
                return MetingMediaResult<LyricsDocument>.Fail("Meting 没有返回歌词");

            if (trimmed[0] == '\uFEFF') trimmed = trimmed.TrimStart('\uFEFF').Trim();

            if (trimmed.StartsWith("<", StringComparison.Ordinal))
                return MetingMediaResult<LyricsDocument>.Fail("Meting 返回了 HTML，不是歌词");

            if (trimmed.StartsWith("{", StringComparison.Ordinal))
            {
                try
                {
                    using var json = JsonDocument.Parse(trimmed);
                    var root = json.RootElement;

                    if (root.ValueKind == JsonValueKind.Object &&
                        root.TryGetProperty("error", out var error) &&
                        error.ValueKind == JsonValueKind.String)
                    {
                        return MetingMediaResult<LyricsDocument>.Fail(
                            "Meting 返回错误：" + NormalizeText(error.GetString(), 200));
                    }
                }
                catch (JsonException)
                {
                    return MetingMediaResult<LyricsDocument>.Fail("Meting 返回的不是歌词");
                }

                return MetingMediaResult<LyricsDocument>.Fail("Meting 返回的不是歌词");
            }

            LyricsDocument document;

            try
            {
                document = LyricsDocument.Parse(trimmed, "Meting 在线歌词");
            }
            catch (Exception)
            {
                return MetingMediaResult<LyricsDocument>.Fail("Meting 返回的歌词解析不了");
            }

            if (document.IsEmpty)
                return MetingMediaResult<LyricsDocument>.Fail("Meting 没有返回歌词");

            return MetingMediaResult<LyricsDocument>.Success(
                document,
                document.IsSynchronized ? "Meting 歌词（带时间轴）" : "Meting 歌词（纯文本）");
        }

        /// <summary>校验 <c>type=pic</c> 的字节确实是图片；HTML / 空数据失败。</summary>
        public static MetingMediaResult<byte[]> ParseCoverBytes(byte[]? data)
        {
            if (data is not { Length: > 0 })
                return MetingMediaResult<byte[]>.Fail("Meting 没有返回封面");

            if (!LrcApi.LooksLikeImage(data))
                return MetingMediaResult<byte[]>.Fail("Meting 返回的不是图片");

            return MetingMediaResult<byte[]>.Success(data, "Meting 封面");
        }

        private static bool TryParseServer(string? text, out MetingServer server)
        {
            if (string.Equals(text, "tencent", StringComparison.OrdinalIgnoreCase))
            {
                server = MetingServer.Tencent;
                return true;
            }

            if (string.Equals(text, "netease", StringComparison.OrdinalIgnoreCase))
            {
                server = MetingServer.Netease;
                return true;
            }

            server = MetingServer.Netease;
            return false;
        }
    }
}

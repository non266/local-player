using System;
using System.Collections.Generic;

// Meting 分享链接解析（1.42.0）。
//
// 这里只做本机字符串 / URI 解析：不联网、不发请求，也不改变服务地址。
// 支持纯 ID，以及网易云 / QQ 音乐常见的单曲、歌单分享链接形状；
// 短链（需要额外跟随重定向）明确不支持，让用户展开或直接填 ID。

namespace 播放器.Core
{
    /// <summary>从分享链接或纯 ID 解析出来的「平台 + 类型 + ID」。</summary>
    public sealed class MetingReference
    {
        internal MetingReference(MetingServer server, MetingKind kind, string id)
        {
            Server = server;
            Kind = kind;
            Id = id;
        }

        public MetingServer Server { get; }

        public MetingKind Kind { get; }

        public string Id { get; }

        /// <summary>给窗口 / 状态栏看的识别结果。</summary>
        public string Describe() =>
            Meting.ServerDisplayName(Server) + " · " + Meting.KindDisplayName(Kind) + " · " + Id;

        public override string ToString() => Describe();
    }

    public static partial class Meting
    {
        /// <summary>分享链接长度上限（纯 ID 仍是 <see cref="MaximumIdLength"/>）。</summary>
        public const int MaximumShareLinkLength = 2048;

        private static readonly string[] IdQueryKeys =
        {
            "id", "songid", "songmid", "disstid", "playlistid"
        };

        /// <summary>
        /// 把「纯 ID」或「网易云 / QQ 分享链接」解析成一次 Meting 请求需要的三样东西。
        /// <para>
        /// 纯 ID 沿用调用方已经选好的平台 / 类型；分享链接里的平台 / 类型优先。
        /// 所有失败都返回 false，并把能直接显示给用户的中文原因写进 <paramref name="error"/>。
        /// </para>
        /// </summary>
        public static bool TryParseReference(
            string? text,
            MetingServer fallbackServer,
            MetingKind fallbackKind,
            out MetingReference? reference,
            out string error)
        {
            reference = null;

            var raw = (text ?? string.Empty).Trim();

            if (raw.Length == 0)
            {
                error = "请填写单曲 / 歌单 ID，或粘贴网易云 / QQ 分享链接";
                return false;
            }

            if (raw.Length > MaximumShareLinkLength)
            {
                error = "分享链接太长（最多 " + MaximumShareLinkLength + " 个字符）";
                return false;
            }

            // 纯 ID 不带 ://、/、?、#、. —— 这些字符只要出现一个，就按链接处理。
            if (!LooksLikeLink(raw))
            {
                var plainId = NormalizeId(raw);

                if (plainId.Length == 0)
                {
                    error = "ID 只能包含字母、数字、- 和 _，且不能超过 "
                            + MaximumIdLength + " 个字符";
                    return false;
                }

                reference = new MetingReference(fallbackServer, fallbackKind, plainId);
                error = string.Empty;
                return true;
            }

            var link = raw.Contains("://", StringComparison.Ordinal)
                ? raw
                : "https://" + raw;

            if (link.Length > MaximumShareLinkLength)
            {
                error = "分享链接太长（最多 " + MaximumShareLinkLength + " 个字符）";
                return false;
            }

            if (HasControlOrWhitespace(link) ||
                !Uri.TryCreate(link, UriKind.Absolute, out var uri))
            {
                error = "这条分享链接看起来不完整，或者含有空格 / 控制字符";
                return false;
            }

            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                error = "分享链接只支持 http:// 或 https://";
                return false;
            }

            if (uri.Host.Length == 0 || !string.IsNullOrEmpty(uri.UserInfo))
            {
                error = "分享链接里不能带账号口令";
                return false;
            }

            var host = uri.Host.ToLowerInvariant();

            if (IsShortLinkHost(host))
            {
                error = "这条短链暂时不支持：请展开成完整链接，或直接填单曲 / 歌单 ID";
                return false;
            }

            MetingServer server;

            if (IsHost(host, "music.163.com"))
                server = MetingServer.Netease;
            else if (IsHost(host, "y.qq.com"))
                server = MetingServer.Tencent;
            else
            {
                error = "只支持网易云 / QQ 音乐的单曲与歌单链接，或直接填 ID";
                return false;
            }

            var route = uri.AbsolutePath;
            var query = uri.Query.TrimStart('?');
            var fragment = uri.Fragment.TrimStart('#');

            if (fragment.Length > 0)
            {
                var question = fragment.IndexOf('?');

                if (question >= 0)
                {
                    route += fragment[..question];
                    query = JoinQuery(query, fragment[(question + 1)..]);
                }
                else
                {
                    route += fragment;
                }
            }

            if (IsQqShortRoute(host, route, query))
            {
                error = "这条短链暂时不支持：请展开成完整链接，或直接填单曲 / 歌单 ID";
                return false;
            }

            Dictionary<string, string> values;

            try
            {
                values = ParseQuery(query);
            }
            catch (Exception)
            {
                error = "分享链接里的查询参数解析不了";
                return false;
            }

            var segments = SplitRoute(route);

            // 专辑 / 歌手 / 搜索这类页面也带 id，不能让它们被当成单曲。
            if (IsAlbumLink(segments, values))
            {
                error = "这是专辑链接；Meting 只支持单曲 / 歌单";
                return false;
            }

            var kind = DetectKind(segments, values);

            if (kind == null)
            {
                error = "这条链接里没有找到单曲 / 歌单类型：只认网易云 / QQ 的单曲与歌单链接";
                return false;
            }

            var id = FindId(segments, values);

            if (id.Length == 0)
            {
                error = "这条链接里没有找到单曲 / 歌单 ID";
                return false;
            }

            reference = new MetingReference(server, kind.Value, id);
            error = string.Empty;
            return true;
        }

        private static bool LooksLikeLink(string text) =>
            text.Contains("://", StringComparison.Ordinal) ||
            text.Contains('/') ||
            text.Contains('?') ||
            text.Contains('#') ||
            text.Contains('.');

        private static bool IsHost(string host, string root) =>
            string.Equals(host, root, StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith("." + root, StringComparison.OrdinalIgnoreCase);

        private static bool IsShortLinkHost(string host) =>
            string.Equals(host, "163cn.tv", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".163cn.tv", StringComparison.OrdinalIgnoreCase);

        private static bool IsQqShortRoute(string host, string route, string query)
        {
            if (!IsHost(host, "y.qq.com")) return false;

            var lower = route.ToLowerInvariant();

            return lower.Contains("/base/fcgi-bin/u", StringComparison.Ordinal) ||
                   query.Contains("__=", StringComparison.Ordinal);
        }

        private static string JoinQuery(string first, string second)
        {
            if (first.Length == 0) return second;
            if (second.Length == 0) return first;

            return first + "&" + second;
        }

        private static string[] SplitRoute(string route)
        {
            var raw = route.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var result = new string[raw.Length];

            for (var i = 0; i < raw.Length; i++)
            {
                string segment;

                try
                {
                    segment = Uri.UnescapeDataString(raw[i]);
                }
                catch (Exception)
                {
                    // 坏掉的百分号编码不能让“粘贴一条链接”把窗口弄崩。
                    segment = raw[i];
                }

                if (segment.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
                    segment = segment[..^5];

                result[i] = segment;
            }

            return result;
        }

        private static MetingKind? DetectKind(
            IReadOnlyList<string> segments, IReadOnlyDictionary<string, string> query)
        {
            foreach (var segment in segments)
            {
                if (string.Equals(segment, "playlist", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(segment, "taoge", StringComparison.OrdinalIgnoreCase))
                    return MetingKind.Playlist;

                if (string.Equals(segment, "song", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(segment, "songDetail", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(segment, "playsong", StringComparison.OrdinalIgnoreCase))
                    return MetingKind.Song;
            }

            if (query.ContainsKey("disstid")) return MetingKind.Playlist;
            if (query.ContainsKey("songmid")) return MetingKind.Song;

            return null;
        }

        private static bool IsAlbumLink(
            IReadOnlyList<string> segments, IReadOnlyDictionary<string, string> query)
        {
            foreach (var segment in segments)
            {
                if (string.Equals(segment, "album", StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return query.ContainsKey("albumId") || query.ContainsKey("albumid");
        }

        private static string FindId(
            IReadOnlyList<string> segments, IReadOnlyDictionary<string, string> query)
        {
            foreach (var key in IdQueryKeys)
            {
                if (!query.TryGetValue(key, out var value)) continue;

                var clean = NormalizeId(value);
                if (clean.Length > 0) return clean;
            }

            for (var i = 0; i + 1 < segments.Count; i++)
            {
                if (string.Equals(segments[i], "songDetail", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(segments[i], "song", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(segments[i], "playlist", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(segments[i], "taoge", StringComparison.OrdinalIgnoreCase))
                {
                    var clean = NormalizeId(segments[i + 1]);
                    if (clean.Length > 0) return clean;
                }
            }

            return string.Empty;
        }

        private static Dictionary<string, string> ParseQuery(string query)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var equals = pair.IndexOf('=');
                var key = equals >= 0 ? pair[..equals] : pair;
                var value = equals >= 0 ? pair[(equals + 1)..] : string.Empty;

                key = Uri.UnescapeDataString(key).Trim();

                if (key.Length == 0) continue;

                // 同一个键出现两次时以第一次为准：分享链接的查询参数通常只有一个有效值。
                if (!result.ContainsKey(key)) result[key] = Uri.UnescapeDataString(value).Trim();
            }

            return result;
        }

        private static bool HasControlOrWhitespace(string text)
        {
            foreach (var ch in text)
            {
                if (char.IsControl(ch) || char.IsWhiteSpace(ch)) return true;
            }

            return false;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Text;

namespace 播放器.Core
{
    /// <summary>
    /// Meting 查询串的一段。原始片段原样保留；<see cref="Key"/> 只用于判断保留参数。
    /// </summary>
    internal readonly struct MetingQueryPart
    {
        internal MetingQueryPart(string raw, string key, bool hasEquals)
        {
            Raw = raw;
            Key = key;
            HasEquals = hasEquals;
        }

        internal string Raw { get; }

        internal string Key { get; }

        internal bool HasEquals { get; }
    }

    /// <summary>
    /// Meting 地址查询串的纯逻辑：校验固定参数，并把 <c>server</c> / <c>type</c> / <c>id</c>
    /// 换成平台 / 类型 / 歌曲的值。
    /// <para>
    /// 不重排、不重新编码别人的参数：自建服务可能用 <c>?token=…</c> 之类的固定参数，
    /// 改了顺序 / 编码就可能让服务端认不出来。空段、空键、末尾 <c>&amp;</c> 都当作坏地址。
    /// </para>
    /// </summary>
    internal static class MetingQuery
    {
        internal static bool TryParse(string? rawQuery, out List<MetingQueryPart> parts)
        {
            parts = new List<MetingQueryPart>();

            if (string.IsNullOrEmpty(rawQuery)) return true;

            foreach (var segment in rawQuery.Split('&'))
            {
                if (segment.Length == 0) return false;

                var equals = segment.IndexOf('=');
                var rawKey = equals >= 0 ? segment[..equals] : segment;

                if (rawKey.Length == 0) return false;

                string key;

                try
                {
                    key = Uri.UnescapeDataString(rawKey).Trim();
                }
                catch (UriFormatException)
                {
                    return false;
                }

                if (key.Length == 0) return false;

                parts.Add(new MetingQueryPart(segment, key, equals >= 0));
            }

            return true;
        }

        internal static bool IsReservedKey(string key) =>
            string.Equals(key, "server", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(key, "type", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(key, "id", StringComparison.OrdinalIgnoreCase);

        /// <summary>服务地址自带的固定查询：允许任意非保留参数；空串就是「没有查询」。</summary>
        internal static bool IsValidFixedQuery(string? rawQuery)
        {
            if (!TryParse(rawQuery, out var parts)) return false;

            foreach (var part in parts)
            {
                if (IsReservedKey(part.Key)) return false;
            }

            return true;
        }

        /// <summary>
        /// 把查询里已有的保留参数换成给定值；没有就补在末尾。其它参数保持原始片段、原始顺序。
        /// 媒体地址来自服务端，可能带着空段 / 坏的转义；这里尽量保留能认出的原始片段，
        /// 不因为一个空 <c>&amp;</c> 就把歌词 / 封面的推导整个放弃。
        /// </summary>
        internal static string RebuildWith(string? rawQuery, string server, string type, string id)
        {
            var parts = ParseTolerant(rawQuery);

            var builder = new StringBuilder();
            var serverWritten = false;
            var typeWritten = false;
            var idWritten = false;

            void Append(string raw)
            {
                if (builder.Length > 0) builder.Append('&');
                builder.Append(raw);
            }

            foreach (var part in parts)
            {
                if (string.Equals(part.Key, "server", StringComparison.OrdinalIgnoreCase))
                {
                    if (!serverWritten) Append("server=" + Uri.EscapeDataString(server));
                    serverWritten = true;
                }
                else if (string.Equals(part.Key, "type", StringComparison.OrdinalIgnoreCase))
                {
                    if (!typeWritten) Append("type=" + Uri.EscapeDataString(type));
                    typeWritten = true;
                }
                else if (string.Equals(part.Key, "id", StringComparison.OrdinalIgnoreCase))
                {
                    if (!idWritten) Append("id=" + Uri.EscapeDataString(id));
                    idWritten = true;
                }
                else
                {
                    Append(part.Raw);
                }
            }

            if (!serverWritten) Append("server=" + Uri.EscapeDataString(server));
            if (!typeWritten) Append("type=" + Uri.EscapeDataString(type));
            if (!idWritten) Append("id=" + Uri.EscapeDataString(id));

            return builder.ToString();
        }

        private static List<MetingQueryPart> ParseTolerant(string? rawQuery)
        {
            var parts = new List<MetingQueryPart>();

            if (string.IsNullOrEmpty(rawQuery)) return parts;

            foreach (var segment in rawQuery.Split('&'))
            {
                if (segment.Length == 0) continue;

                var equals = segment.IndexOf('=');
                var rawKey = equals >= 0 ? segment[..equals] : segment;
                string key;

                try
                {
                    key = Uri.UnescapeDataString(rawKey).Trim();
                }
                catch (UriFormatException)
                {
                    key = rawKey.Trim();
                }

                parts.Add(new MetingQueryPart(segment, key, equals >= 0));
            }

            return parts;
        }
    }
}

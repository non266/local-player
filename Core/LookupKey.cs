using System;
using System.Collections.Generic;
using System.IO;

// 在线歌词 / 封面缓存键（1.42.0）。
//
// 1.20.0 起缓存按“曲目路径”做键，本地 Windows 路径不区分大小写，所以统一大写。
// 1.42.0 起 Meting 条目的键是一个 URL；URL 的 path / query 可能区分大小写
// （例如 QQ 的 songmid），不能跟着本地路径一起大写，否则两首不同的歌会命中同一条缓存。
//
// 这里集中回答三件事：这是不是 http(s) 键、缓存键怎么规范化、字典用哪个比较器。

namespace 播放器.Core
{
    public static class LookupKey
    {
        /// <summary>本地路径不区分大小写，URL 区分大小写。</summary>
        public static IEqualityComparer<string> Comparer { get; } = new PathOrUrlComparer();

        /// <summary>这个键是不是一个 http / https URL。</summary>
        public static bool IsHttpUrl(string? key) =>
            Uri.TryCreate(key ?? string.Empty, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
            uri.Host.Length > 0;

        /// <summary>
        /// 规范化缓存键：URL 保留 path / query 的大小写（宿主由 <see cref="Uri"/> 规范化），
        /// 本地路径仍按“完整路径 + 大写”处理，保持 1.20.0 以来的缓存命中行为。
        /// </summary>
        public static string Normalize(string? key)
        {
            var text = key ?? string.Empty;

            if (IsHttpUrl(text) &&
                Uri.TryCreate(text, UriKind.Absolute, out var uri))
                return uri.AbsoluteUri;

            try
            {
                text = Path.GetFullPath(text);
            }
            catch (Exception)
            {
                // 路径都拼不出来就按原样做键（读不到也写不进去，但不会抛）
            }

            return text.ToUpperInvariant();
        }

        private sealed class PathOrUrlComparer : IEqualityComparer<string>
        {
            public bool Equals(string? x, string? y)
            {
                var xUrl = IsHttpUrl(x);
                var yUrl = IsHttpUrl(y);

                if (xUrl != yUrl) return false;

                return xUrl
                    ? string.Equals(x, y, StringComparison.Ordinal)
                    : string.Equals(x, y, StringComparison.OrdinalIgnoreCase);
            }

            public int GetHashCode(string? obj)
            {
                if (obj == null) return 0;

                return IsHttpUrl(obj)
                    ? StringComparer.Ordinal.GetHashCode(obj)
                    : StringComparer.OrdinalIgnoreCase.GetHashCode(obj);
            }
        }
    }
}

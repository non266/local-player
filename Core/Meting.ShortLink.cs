using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

// Meting 分享短链（1.43.0）。
//
// 短链需要真的跟一次重定向，和 Core/Meting.Reference 的本机解析分开：
// Reference 仍然不联网；只有窗口在用户按「获取」且输入是短链时才走这里。
// 这里只跟随重定向、不读正文，也不接受跳去任意站点。

namespace 播放器.Core
{
    /// <summary>一次短链展开的结果。</summary>
    public sealed class MetingShortLinkResult
    {
        private MetingShortLinkResult(string url, MetingReference? reference, string error)
        {
            Url = url;
            Reference = reference;
            Error = error;
        }

        /// <summary>展开后的完整链接；失败时为空。</summary>
        public string Url { get; }

        /// <summary>展开后解析出来的平台 / 类型 / ID；失败时为 <c>null</c>。</summary>
        public MetingReference? Reference { get; }

        /// <summary>失败原因；成功时为空。</summary>
        public string Error { get; }

        public bool Ok => Error.Length == 0;

        internal static MetingShortLinkResult Success(string url, MetingReference reference) =>
            new MetingShortLinkResult(url, reference, string.Empty);

        internal static MetingShortLinkResult Fail(string error) =>
            new MetingShortLinkResult(string.Empty, null, error);
    }

    /// <summary>
    /// 短链展开器。单独成类是为了让冒烟能注入假的 <see cref="HttpMessageHandler"/>，
    /// 不把测试绑在会过期的真实分享链接上。
    /// </summary>
    internal sealed class MetingShortLinkResolver : IDisposable
    {
        private readonly HttpClient _client;
        private readonly bool _disposeHandler;

        internal MetingShortLinkResolver(HttpMessageHandler? handler = null)
        {
            _disposeHandler = handler == null;

            handler ??= new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false
            };

            // 超时由 ResolveAsync 里的 CancellationTokenSource 控制，这里不启用
            // HttpClient 自己的超时，免得“用户取消”和“超时”混成同一个异常。
            _client = new HttpClient(handler, _disposeHandler)
            {
                Timeout = Timeout.InfiniteTimeSpan
            };

            try
            {
                _client.DefaultRequestHeaders.UserAgent.ParseAdd("播放器/1.43 (Meting short link)");
                _client.DefaultRequestHeaders.Accept.ParseAdd("text/html, */*");
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("短链请求头设置失败不影响展开", ex);
            }
        }

        public void Dispose() => _client.Dispose();

        internal async Task<MetingShortLinkResult> ResolveAsync(
            string? text, CancellationToken cancellationToken)
        {
            if (!Meting.TryExtractSingleLink(text, out var link, out var extractError))
                return MetingShortLinkResult.Fail(extractError);

            if (!Meting.TryCreateLinkUri(link, out var current, out var uriError))
                return MetingShortLinkResult.Fail(uriError);

            if (!Meting.IsShortLinkHostUri(current))
                return MetingShortLinkResult.Fail("这不是可展开的网易云 / QQ 分享短链");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Meting.ShortLinkTimeout);

            for (var hop = 0; hop <= Meting.MaximumShortLinkRedirects; hop++)
            {
                HttpResponseMessage response;

                try
                {
                    response = await _client
                        .GetAsync(current, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    // 用户取消 / 关窗：交给窗口决定是否说明。
                    throw;
                }
                catch (OperationCanceledException)
                {
                    return MetingShortLinkResult.Fail(
                        "短链展开超时（" + Meting.ShortLinkTimeout.TotalSeconds + " 秒）");
                }
                catch (HttpRequestException ex)
                {
                    return MetingShortLinkResult.Fail("展开短链失败：" + ex.Message);
                }
                catch (Exception ex)
                {
                    return MetingShortLinkResult.Fail("展开短链失败：" + ex.Message);
                }

                using (response)
                {
                    var status = (int)response.StatusCode;

                    if (status >= 300 && status < 400)
                    {
                        if (hop == Meting.MaximumShortLinkRedirects)
                        {
                            return MetingShortLinkResult.Fail(
                                "短链重定向次数太多（最多 " + Meting.MaximumShortLinkRedirects + " 次）");
                        }

                        var location = response.Headers.Location;

                        if (location == null)
                            return MetingShortLinkResult.Fail("短链返回了重定向，但没有 Location");

                        Uri next;

                        try
                        {
                            next = location.IsAbsoluteUri
                                ? location
                                : new Uri(current, location);
                        }
                        catch (Exception)
                        {
                            return MetingShortLinkResult.Fail("短链返回的重定向地址不完整");
                        }

                        if (!Meting.TryValidateShortLinkUri(next, out var nextError))
                            return MetingShortLinkResult.Fail(nextError);

                        if (!Meting.IsAllowedShortLinkRedirectHost(next.Host))
                        {
                            return MetingShortLinkResult.Fail(
                                "短链跳到了不认识的站点：" + next.Host);
                        }

                        current = next;
                        continue;
                    }

                    if (!response.IsSuccessStatusCode)
                    {
                        return MetingShortLinkResult.Fail(
                            "短链展开失败：HTTP " + status);
                    }

                    return Meting.ParseShortLinkFinal(current);
                }
            }

            return MetingShortLinkResult.Fail("短链没有展开成可用的链接");
        }
    }

    public static partial class Meting
    {
        /// <summary>短链最多跟几跳重定向。</summary>
        public const int MaximumShortLinkRedirects = 5;

        /// <summary>短链展开的等待上限。</summary>
        public static readonly TimeSpan ShortLinkTimeout = TimeSpan.FromSeconds(10);

        private static readonly char[] UrlTrailingPunctuation =
        {
            ')', '）', ']', '】', ',', '，', '。', ';', '；', '"', '\'', '>', '》'
        };

        /// <summary>
        /// 从一条分享文案里取出唯一的 http(s) 链接。
        /// <para>
        /// 没有链接时把原文原样返回（纯 ID 继续走原路径）；有两条以上时返回 false，
        /// 不让程序替用户猜要用哪一条。
        /// </para>
        /// </summary>
        public static bool TryExtractSingleLink(
            string? text, out string link, out string error)
        {
            link = (text ?? string.Empty).Trim();
            error = string.Empty;

            if (link.Length == 0) return true;

            if (link.IndexOf("http://", StringComparison.OrdinalIgnoreCase) < 0 &&
                link.IndexOf("https://", StringComparison.OrdinalIgnoreCase) < 0)
                return true;

            var urls = new List<string>();
            var position = 0;

            while (position < link.Length)
            {
                var start = FindHttpStart(link, position);

                if (start < 0) break;

                var end = start;

                while (end < link.Length && !IsUrlTerminator(link[end])) end++;

                var token = link.Substring(start, end - start).TrimEnd(UrlTrailingPunctuation);

                if (token.Length > 0) urls.Add(token);

                position = Math.Max(end, start + 1);
            }

            if (urls.Count == 0) return true;

            if (urls.Count > 1)
            {
                error = "分享文案里有多条链接，请只保留一条";
                return false;
            }

            link = urls[0];
            return true;
        }

        /// <summary>这段文本是不是一个可展开的短链（不联网）。</summary>
        public static bool IsShortLink(string? text)
        {
            if (!TryCreateLinkUri(text, out var uri, out _)) return false;

            return IsShortLinkHostUri(uri);
        }

        /// <summary>
        /// 用户按「获取」时展开短链。默认走真实网络；测试可另外 new
        /// <see cref="MetingShortLinkResolver"/> 注入假 handler。
        /// </summary>
        public static async Task<MetingShortLinkResult> ResolveShortLinkAsync(
            string? text, CancellationToken cancellationToken = default)
        {
            using var resolver = new MetingShortLinkResolver();

            return await resolver.ResolveAsync(text, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>把链接文本补成绝对 URI；纯 ID 不能走这里。</summary>
        internal static bool TryCreateLinkUri(
            string? text, out Uri uri, out string error)
        {
            uri = null!;
            error = string.Empty;

            var raw = (text ?? string.Empty).Trim();

            if (raw.Length == 0)
            {
                error = "短链为空";
                return false;
            }

            if (raw.Length > MaximumShareLinkLength)
            {
                error = "分享链接太长（最多 " + MaximumShareLinkLength + " 个字符）";
                return false;
            }

            var candidate = raw.Contains("://", StringComparison.Ordinal)
                ? raw
                : "https://" + raw;

            if (HasControlOrWhitespace(candidate) ||
                !Uri.TryCreate(candidate, UriKind.Absolute, out var parsed))
            {
                error = "这条分享链接看起来不完整，或者含有空格 / 控制字符";
                return false;
            }

            if (!TryValidateShortLinkUri(parsed, out error)) return false;

            uri = parsed;
            return true;
        }

        internal static bool IsShortLinkHostUri(Uri uri)
        {
            var host = uri.Host.ToLowerInvariant();

            if (IsHost(host, "163cn.tv")) return true;

            return IsHost(host, "y.qq.com") &&
                   uri.AbsolutePath.StartsWith("/base/fcgi-bin/u", StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsAllowedShortLinkRedirectHost(string host) =>
            IsHost(host, "163cn.tv") ||
            IsHost(host, "music.163.com") ||
            IsHost(host, "y.qq.com");

        internal static bool TryValidateShortLinkUri(Uri uri, out string error)
        {
            error = string.Empty;

            if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            {
                error = "短链只支持 http:// 或 https://";
                return false;
            }

            if (uri.Host.Length == 0)
            {
                error = "短链里没有站点名";
                return false;
            }

            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                error = "短链里不能带账号口令";
                return false;
            }

            if (uri.AbsoluteUri.Length > MaximumShareLinkLength)
            {
                error = "展开后的链接太长（最多 " + MaximumShareLinkLength + " 个字符）";
                return false;
            }

            return true;
        }

        internal static MetingShortLinkResult ParseShortLinkFinal(Uri uri)
        {
            var url = uri.AbsoluteUri;

            if (!TryParseReference(url, MetingServer.Netease, MetingKind.Song,
                    out var reference, out var error) ||
                reference == null)
            {
                if (IsHost(uri.Host, "163cn.tv"))
                    return MetingShortLinkResult.Fail("短链没有跳到音乐平台（可能已失效）");

                if (error.Contains("专辑", StringComparison.Ordinal))
                    return MetingShortLinkResult.Fail(error);

                return MetingShortLinkResult.Fail(
                    "短链没有指向具体的单曲 / 歌单：" + error);
            }

            return MetingShortLinkResult.Success(url, reference);
        }

        private static int FindHttpStart(string text, int start)
        {
            for (var i = Math.Max(0, start); i + 7 <= text.Length; i++)
            {
                if (text[i] != 'h' && text[i] != 'H') continue;

                var span = text.AsSpan(i);

                if (span.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                    span.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    return i;
            }

            return -1;
        }

        private static bool IsUrlTerminator(char ch) =>
            char.IsWhiteSpace(ch) ||
            ch is ')' or '）' or ']' or '】' or ',' or '，' or '。' or ';' or '；'
                or '"' or '\'' or '>' or '》';
    }
}

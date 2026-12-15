using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

// 网络这一层：GET 一次 Meting JSON、限制响应大小、把失败变成人话。

namespace 播放器.Core
{
    public static partial class Meting
    {
        /// <summary>请求超时；歌单可能有几百条，给 15 秒。</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

        private static readonly HttpClient Client = CreateClient();

        private const string UserAgent = "播放器/1.45 (Meting client)";

        /// <summary>
        /// 发一次请求并解析。网络 / 协议层失败都返回 <see cref="MetingFetchResult"/>，
        /// 只有调用方主动取消才抛 <see cref="OperationCanceledException"/>。
        /// </summary>
        public static async Task<MetingFetchResult> FetchAsync(
            MetingRequest request, CancellationToken cancellationToken = default)
        {
            if (request == null) return MetingFetchResult.Fail("Meting 请求为空");

            var url = request.BuildUrl();

            if (url.Length == 0)
                return MetingFetchResult.Fail("Meting API 地址或 ID 无效");

            return await FetchUrlAsync(url, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// 直接按一个已经拼好的地址取并解析 JSON（1.44.0 的 <c>type=song</c> 封面兜底会用，
        /// 它必须保留播放地址里原有的路径和固定查询参数）。
        /// </summary>
        internal static async Task<MetingFetchResult> FetchUrlAsync(
            string? url, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(url))
                return MetingFetchResult.Fail("Meting 请求地址为空");

            try
            {
                using var response = await Client
                    .GetAsync(url!, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    var detail = await DescribeErrorAsync(response, cancellationToken).ConfigureAwait(false);

                    return MetingFetchResult.Fail(
                        "Meting 服务返回 HTTP " + (int)response.StatusCode
                        + (detail == null ? string.Empty : "（" + detail + "）"));
                }

                var length = response.Content.Headers.ContentLength;

                if (length.HasValue && length.Value > MaximumResponseBytes)
                {
                    return MetingFetchResult.Fail(
                        "Meting 响应超过上限 " + (MaximumResponseBytes / (1024 * 1024))
                        + " MiB，已取消：服务端返回的内容太大");
                }

                try
                {
                    // 不直接 ReadAsString：先按上限缓冲，避免一个坏服务把内存撑爆。
                    await response.Content
                        .LoadIntoBufferAsync(MaximumResponseBytes)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException)
                {
                    return MetingFetchResult.Fail(
                        "Meting 响应超过上限 " + (MaximumResponseBytes / (1024 * 1024))
                        + " MiB，或读取失败：" + ex.Message);
                }

                var text = await response.Content
                    .ReadAsStringAsync(cancellationToken)
                    .ConfigureAwait(false);

                return ParseTracks(text);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // 用户换了请求 / 关窗口：交给界面决定是否说明。
                throw;
            }
            catch (TaskCanceledException)
            {
                return MetingFetchResult.Fail("Meting 请求超时（" + Timeout.TotalSeconds + " 秒）");
            }
            catch (HttpRequestException ex)
            {
                return MetingFetchResult.Fail("连接 Meting 服务失败：" + ex.Message);
            }
            catch (Exception ex)
            {
                return MetingFetchResult.Fail("读取 Meting 响应失败：" + ex.Message);
            }
        }

        /// <summary>
        /// 服务端出错时说一句人话。<b>5xx 才读正文</b>；
        /// 返回的是 HTML 时不把整页贴给用户。
        /// </summary>
        private static async Task<string?> DescribeErrorAsync(
            HttpResponseMessage response, CancellationToken cancellationToken)
        {
            var status = (int)response.StatusCode;

            if (status < 500) return null;

            try
            {
                var body = await response.Content
                    .ReadAsStringAsync(cancellationToken)
                    .ConfigureAwait(false);

                foreach (var line in body.Split('\n'))
                {
                    var text = line.Trim();

                    if (text.Length == 0) continue;
                    if (text.StartsWith("<", StringComparison.Ordinal)) break;

                    if (text.Length > 200) text = text[..200] + "…";

                    return text;
                }
            }
            catch (Exception ex)
            {
                // 读不出正文就只报状态码
                AppLog.Swallowed("读不出 Meting 错误正文就只报状态码", ex);
            }

            return null;
        }

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = Timeout };

            try
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
                client.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/plain, */*");
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("Meting 请求头设置失败不影响使用", ex);
            }

            return client;
        }
    }
}

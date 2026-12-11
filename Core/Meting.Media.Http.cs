using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

// Meting 封面 / 歌词的网络层（1.42.0）。
//
// 与 Meting.Http.cs 共用 HttpClient、15 秒超时和“失败变成人话”的约定；
// 这里只多两条：type=lrc 的正文上限 1 MiB、type=pic 的字节上限 4 MiB。

namespace 播放器.Core
{
    public static partial class Meting
    {
        /// <summary>
        /// 取 <paramref name="reference"/> 对应的 <c>type=lrc</c> 歌词。
        /// 网络 / 协议 / 大小 / 内容问题都返回失败，不抛异常；只有调用方取消才抛。
        /// </summary>
        public static async Task<MetingMediaResult<LyricsDocument>> FetchLyricsAsync(
            MetingMediaReference reference, CancellationToken cancellationToken = default)
        {
            if (reference == null)
                return MetingMediaResult<LyricsDocument>.Fail("Meting 媒体地址为空");

            try
            {
                using var response = await Client
                    .GetAsync(reference.LyricsUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                    return MetingMediaResult<LyricsDocument>.Fail(
                        await DescribeMediaFailureAsync(response, "歌词", cancellationToken)
                            .ConfigureAwait(false));

                var length = response.Content.Headers.ContentLength;

                if (length.HasValue && length.Value > MaximumLyricsBytes)
                {
                    return MetingMediaResult<LyricsDocument>.Fail(
                        "Meting 歌词超过上限 " + (MaximumLyricsBytes / 1024) + " KiB");
                }

                try
                {
                    await response.Content
                        .LoadIntoBufferAsync(MaximumLyricsBytes)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException)
                {
                    return MetingMediaResult<LyricsDocument>.Fail(
                        "Meting 歌词超过上限 " + (MaximumLyricsBytes / 1024) + " KiB，或读取失败");
                }

                var text = await response.Content
                    .ReadAsStringAsync(cancellationToken)
                    .ConfigureAwait(false);

                return ParseLyricsText(text);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (TaskCanceledException)
            {
                return MetingMediaResult<LyricsDocument>.Fail(
                    "Meting 歌词请求超时（" + Timeout.TotalSeconds + " 秒）");
            }
            catch (HttpRequestException ex)
            {
                return MetingMediaResult<LyricsDocument>.Fail("连接 Meting 歌词接口失败：" + ex.Message);
            }
            catch (Exception ex)
            {
                return MetingMediaResult<LyricsDocument>.Fail("读取 Meting 歌词失败：" + ex.Message);
            }
        }

        /// <summary>
        /// 取 <paramref name="reference"/> 对应的封面。
        /// 先用条目 / 推导出的 <c>type=pic</c>；失败时再按 <c>type=song</c> 取一次
        /// 服务端返回里的 <c>pic</c>（网易云实测：<c>type=pic&amp;id=歌曲ID</c> 会 404，
        /// 真正的封面 ID 在歌曲 JSON 的 <c>pic</c> 字段里）。
        /// 只接受真正的图片字节；HTML / 空 / 超大 / 非 2xx 都返回失败。
        /// </summary>
        public static async Task<MetingMediaResult<byte[]>> FetchCoverAsync(
            MetingMediaReference reference, CancellationToken cancellationToken = default)
        {
            if (reference == null)
                return MetingMediaResult<byte[]>.Fail("Meting 媒体地址为空");

            var direct = await FetchCoverOnceAsync(
                reference.CoverUrl, cancellationToken).ConfigureAwait(false);

            if (direct.Ok) return direct;

            // 只有“这个封面地址本身没有 / 不是图”才值得再去 type=song 拿一次；
            // 超时 / 连不上时再等一遍另一个 15 秒只会让用户更久看不到结果。
            var shouldFallback =
                direct.Message.Contains("404", StringComparison.Ordinal) ||
                direct.Message.Contains("不是图片", StringComparison.Ordinal) ||
                direct.Message.Contains("没有提供封面地址", StringComparison.Ordinal);

            if (!shouldFallback) return direct;

            var fallbackUrl = await FetchTrackCoverUrlAsync(reference, cancellationToken)
                .ConfigureAwait(false);

            if (string.IsNullOrWhiteSpace(fallbackUrl) ||
                string.Equals(fallbackUrl, reference.CoverUrl, StringComparison.Ordinal))
                return direct;

            var fallback = await FetchCoverOnceAsync(
                fallbackUrl, cancellationToken).ConfigureAwait(false);

            if (fallback.Ok) return fallback;

            return MetingMediaResult<byte[]>.Fail(
                direct.Message + "；按 type=song 取到的封面也没成功（" + fallback.Message + "）");
        }

        private static async Task<MetingMediaResult<byte[]>> FetchCoverOnceAsync(
            string? url, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(url))
                return MetingMediaResult<byte[]>.Fail("Meting 没有提供封面地址");

            try
            {
                using var response = await Client
                    .GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                    return MetingMediaResult<byte[]>.Fail(
                        await DescribeMediaFailureAsync(response, "封面", cancellationToken)
                            .ConfigureAwait(false));

                var length = response.Content.Headers.ContentLength;

                if (length.HasValue && length.Value > MaximumCoverBytes)
                {
                    return MetingMediaResult<byte[]>.Fail(
                        "Meting 封面超过上限 " + (MaximumCoverBytes / (1024 * 1024)) + " MiB");
                }

                try
                {
                    await response.Content
                        .LoadIntoBufferAsync(MaximumCoverBytes)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException)
                {
                    return MetingMediaResult<byte[]>.Fail(
                        "Meting 封面超过上限 " + (MaximumCoverBytes / (1024 * 1024)) + " MiB，或读取失败");
                }

                var bytes = await response.Content
                    .ReadAsByteArrayAsync(cancellationToken)
                    .ConfigureAwait(false);

                return ParseCoverBytes(bytes);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (TaskCanceledException)
            {
                return MetingMediaResult<byte[]>.Fail(
                    "Meting 封面请求超时（" + Timeout.TotalSeconds + " 秒）");
            }
            catch (HttpRequestException ex)
            {
                return MetingMediaResult<byte[]>.Fail("连接 Meting 封面接口失败：" + ex.Message);
            }
            catch (Exception ex)
            {
                return MetingMediaResult<byte[]>.Fail("读取 Meting 封面失败：" + ex.Message);
            }
        }

        /// <summary>
        /// 用 <c>type=song</c> 拿一次歌曲 JSON，取出里面的 <c>pic</c> 地址。
        /// 只用于封面兜底；失败返回 <c>null</c>。
        /// </summary>
        private static async Task<string?> FetchTrackCoverUrlAsync(
            MetingMediaReference reference, CancellationToken cancellationToken)
        {
            try
            {
                if (!Uri.TryCreate(reference.PlaybackUrl, UriKind.Absolute, out var playbackUri))
                    return null;

                var baseUrl = playbackUri.GetLeftPart(UriPartial.Path).TrimEnd('/');

                if (!MetingRequest.TryCreate(
                        baseUrl, reference.Server, MetingKind.Song, reference.Id,
                        out var request, out _) || request == null)
                    return null;

                var result = await FetchAsync(request, cancellationToken).ConfigureAwait(false);

                return result.Ok && result.Tracks.Count > 0
                    ? result.Tracks[0].CoverUrl
                    : null;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static async Task<string> DescribeMediaFailureAsync(
            HttpResponseMessage response, string what, CancellationToken cancellationToken)
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
                return "Meting 没有提供这首歌的" + what + "（HTTP 404）";

            var detail = await DescribeErrorAsync(response, cancellationToken).ConfigureAwait(false);

            return "Meting " + what + "接口返回 HTTP " + (int)response.StatusCode
                   + (string.IsNullOrWhiteSpace(detail) ? string.Empty : "（" + detail + "）");
        }
    }
}

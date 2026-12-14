using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using 播放器.Core;

namespace 播放器
{
    /// <summary>
    /// Meting 条目的封面 / 歌词（1.42.0）。
    /// <para>
    /// 只在播放地址确实是 Meting 的 <c>type=url</c> 代理时触发；普通网络流、视频、
    /// 本地文件不经过这里。结果仍写进现有 <c>online-cache</c>，由
    /// <see cref="OnlineLyricsService"/> 负责内存 / 磁盘与“有没有”的判断。
    /// </para>
    /// </summary>
    public partial class MainForm
    {
        private CancellationTokenSource? _metingMediaLookup;
        private int _metingMediaGeneration;

        /// <summary>这个路径是不是 Meting 的 <c>type=url</c> 播放地址。</summary>
        internal bool IsMetingTrack(string? path) =>
            Meting.TryParsePlaybackUrl(path, out _, out _);

        /// <summary>切歌 / 关窗 / 清缓存时把还在飞的 Meting 查询丢掉。</summary>
        private void CancelMetingMediaLookup()
        {
            var cancellation = Interlocked.Exchange(ref _metingMediaLookup, null);

            if (cancellation == null) return;

            _metingMediaGeneration++;

            try
            {
                cancellation.Cancel();
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("Meting 媒体查询已经取消", ex);
            }
        }

        /// <summary>
        /// 切歌之后看看这一首缺不缺 Meting 的歌词 / 封面：
        /// 缓存里已经有就直接用，没有才发请求。
        /// </summary>
        private void QueueMetingLookup(
            string path, MetingMediaReference media, MediaTags tags, LyricsDocument lyrics)
        {
            // 1.42.0：服务端返回里的 pic 可能是“封面 ID”而不是歌曲 ID（网易云实测），
            // 条目还在内存里时优先用服务端原样的 lrc / pic 地址；m3u 重载后没有这份信息，
            // 再退回推导地址，并在封面失败时用 type=song 取一次 pic。
            var index = _playlist.IndexOfPath(path);
            if (index >= 0)
            {
                var item = _playlist.Items[index];
                media = media.WithSourceUrls(item.MetingLyricsUrl, item.MetingCoverUrl);
            }

            var need = _online.Decide(path, tags, lyrics);

            if (!need.Any)
            {
                // 缓存命中时不要在 ApplyMetadata 的调用栈里再调一次 ApplyMetadata：
                // 侧栏正在换行，重入会把 ListView 的项与行数弄乱。挪到下一个 UI 回合。
                ApplyCachedMetingMediaSoon(path, tags, lyrics);
                return;
            }

            _ = RunMetingLookupAsync(
                path, media, need.Lyrics, need.Cover, silent: true);
        }

        private void ApplyCachedMetingMediaSoon(string path, MediaTags tags, LyricsDocument lyrics)
        {
            if (!IsHandleCreated || IsDisposed)
            {
                ApplyCachedMetingMedia(path, tags, lyrics);
                return;
            }

            var generation = _metingMediaGeneration;

            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed || !IsHandleCreated ||
                        generation != _metingMediaGeneration ||
                        !string.Equals(path, _track.Path, StringComparison.Ordinal))
                        return;

                    ApplyCachedMetingMedia(path, tags, lyrics);
                }));
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("窗体正在销毁，Meting 缓存结果丢掉", ex);
            }
        }

        private void ApplyCachedMetingMedia(string path, MediaTags tags, LyricsDocument lyrics)
        {
            if (!string.Equals(path, _track.Path, StringComparison.Ordinal)) return;

            if (_track.Lyrics.IsEmpty &&
                _online.TryGetLyrics(path, out var cachedLyrics) &&
                cachedLyrics != null)
            {
                ApplyMetingLyrics(
                    path, cachedLyrics,
                    _online.IsLyricsFromDisk(path)
                        ? "Meting 歌词（本地缓存）"
                        : "Meting 歌词（本次运行已取过）");
            }

            if (!_track.Tags.HasCoverArt &&
                _online.TryGetCover(path, out var cachedCover, out var cachedMime) &&
                cachedCover != null)
            {
                ApplyMetingCover(
                    path, cachedCover, cachedMime ?? string.Empty,
                    _online.IsCoverFromDisk(path)
                        ? "Meting 封面（本地缓存）"
                        : "Meting 封面（本次运行已取过）");
            }
        }

        /// <summary>
        /// 真的去 Meting 要歌词 / 封面。两样各自独立：一个失败不影响另一个。
        /// </summary>
        private async Task RunMetingLookupAsync(
            string path,
            MetingMediaReference media,
            bool lyrics,
            bool cover,
            bool silent)
        {
            var cancellation = new CancellationTokenSource();
            var previous = Interlocked.Exchange(ref _metingMediaLookup, cancellation);
            var generation = ++_metingMediaGeneration;

            previous?.Cancel();

            if (!silent)
                SetStatus("正在从 Meting 获取" + (lyrics && cover ? "封面 / 歌词" : lyrics ? "歌词" : "封面") + "…");

            try
            {
                if (lyrics)
                {
                    var result = await Meting.FetchLyricsAsync(media, cancellation.Token);

                    if (IsDisposed || cancellation.IsCancellationRequested ||
                        generation != _metingMediaGeneration ||
                        !string.Equals(path, _track.Path, StringComparison.Ordinal))
                        return;

                    if (result.Ok && result.Value is { } document)
                    {
                        _online.StoreLyrics(path, document);
                        ApplyMetingLyrics(path, document, result.Message);
                    }
                    else
                    {
                        ReportMetingMediaFailure("Meting 歌词：" + result.Message, silent);
                    }
                }

                if (cover)
                {
                    var result = await Meting.FetchCoverAsync(media, cancellation.Token);

                    if (IsDisposed || cancellation.IsCancellationRequested ||
                        generation != _metingMediaGeneration ||
                        !string.Equals(path, _track.Path, StringComparison.Ordinal))
                        return;

                    if (result.Ok && result.Value is { } image)
                    {
                        var mime = LrcApi.ImageMimeType(image);
                        _online.StoreCover(path, image, mime);
                        ApplyMetingCover(path, image, mime, result.Message);
                    }
                    else
                    {
                        ReportMetingMediaFailure("Meting 封面：" + result.Message, silent);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // 切歌 / 关窗 / 新请求：不报错，也不改界面。
            }
            catch (Exception ex)
            {
                var safe = Meting.RedactUrlQueries(ex.ToString());

                if (!IsDisposed && generation == _metingMediaGeneration)
                    ReportMetingMediaFailure(
                        "Meting 封面 / 歌词失败：" + Meting.RedactUrlQueries(ex.Message), silent);

                AppLog.Warn("Meting 封面 / 歌词失败：" + safe);
            }
            finally
            {
                if (ReferenceEquals(_metingMediaLookup, cancellation))
                    _metingMediaLookup = null;

                cancellation.Dispose();
            }
        }

        private void ReportMetingMediaFailure(string message, bool silent)
        {
            if (silent)
            {
                if (_online.ShouldReport(message)) SetStatus(message);
                return;
            }

            SetStatus(message);
        }

        private void ApplyMetingLyrics(string path, LyricsDocument document, string message)
        {
            if (!string.Equals(path, _track.Path, StringComparison.Ordinal)) return;

            _track.SetLyrics(document);

            sidebarPanel.ShowTrack(
                _track.Path, _track.Tags, _track.ShiftedLyrics,
                BuildInfoRows(_track.Path, _track.Tags));

            UpdateLyricsPosition();
            RefreshDesktopLyricsContent();

            SetStatus($"{message}：{document.Lines.Count} 行");
        }

        private void ApplyMetingCover(string path, byte[] data, string mime, string message)
        {
            if (!string.Equals(path, _track.Path, StringComparison.Ordinal)) return;

            _track.ApplyCover(data, mime);
            ApplyMetadata(_track.Path, _track.Tags, _track.Lyrics, allowOnlineLookup: false);
            SetStatus($"{message}：{FormatSize(data.Length)}");
        }
    }
}

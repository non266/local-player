using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using 播放器.Core;
using 播放器.Ui;

namespace 播放器
{
    /// <summary>
    /// 「文件 → 从 Meting 获取在线音乐…」（1.41.0）。
    /// <para>
    /// 窗口只收集请求；这里负责异步联网、把结果整批加入当前列表，并把
    /// "新增 / 已在列表里 / 没有播放地址 / 超过上限"一次说清。不自动播放，
    /// 也不提前请求音频地址（点播放时才由 libvlc 去跟 302）。
    /// </para>
    /// </summary>
    public partial class MainForm
    {
        private ToolStripMenuItem? _menuMeting;
        private CancellationTokenSource? _metingFetch;
        private int _metingGeneration;

        /// <summary>只读入口：文件菜单里的「从 Meting 获取在线音乐」。</summary>
        internal ToolStripMenuItem? MenuMeting => _menuMeting;

        private void ConfigureMetingMenu()
        {
            if (_menuMeting != null) return;

            var menu = new ToolStripMenuItem("从 Meting 获取在线音乐(&M)…")
            {
                Name = "menuMeting",
                ToolTipText = "用 Meting API 取回单曲 / 歌单的播放地址；先预览勾选，不下载文件"
            };

            menu.Click += (s, e) => OnMetingMenuClick();

            _menuMeting = menu;

            // 放在「最近地址」之后；没有它时放在「打开网络串流…」之后。
            var anchor = _menuRecentStreams ?? menuFileOpenUrl;
            var index = menuFile.DropDownItems.IndexOf(anchor);

            menuFile.DropDownItems.Insert(Math.Max(0, index + 1), menu);

            // 窗口正在关闭时把在飞请求取消，别让结果回来碰已经销毁的控件。
            FormClosing += (s, e) =>
            {
                CancelMetingFetch();
                CancelMetingMediaLookup();
            };
        }

        private async void OnMetingMenuClick()
        {
            try
            {
                var request = MetingDialog.Show(this, _palette, _settings.MetingBaseUrl);

                if (request == null) return;

                // 用户确认过的有效地址就记住；失败时下次不用重填。
                _settings.MetingBaseUrl = request.BaseUrl;

                await FetchAndPreviewMetingAsync(request);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                    SetStatus("Meting 获取失败：" + Meting.RedactUrlQueries(ex.Message));

                AppLog.Swallowed("Meting 获取流程失败：" + Meting.RedactUrlQueries(ex.ToString()));
            }
        }

        private async Task FetchAndPreviewMetingAsync(MetingRequest request)
        {
            var cancellation = new CancellationTokenSource();
            var previous = Interlocked.Exchange(ref _metingFetch, cancellation);
            var generation = ++_metingGeneration;

            previous?.Cancel();

            SetStatus("正在从 Meting 获取" + Meting.KindDisplayName(request.Kind) + "…");

            try
            {
                var result = await Meting.FetchAsync(request, cancellation.Token);

                if (IsDisposed || cancellation.IsCancellationRequested || generation != _metingGeneration)
                    return;

                ShowMetingResult(result);
            }
            catch (OperationCanceledException)
            {
                // 被新请求 / 关窗口取消：不报错，也不改列表。
            }
            catch (Exception ex)
            {
                if (!IsDisposed && generation == _metingGeneration)
                    SetStatus("Meting 获取失败：" + Meting.RedactUrlQueries(ex.Message));

                AppLog.Warn("Meting 获取失败：" + Meting.RedactUrlQueries(ex.ToString()));
            }
            finally
            {
                if (ReferenceEquals(_metingFetch, cancellation)) _metingFetch = null;

                cancellation.Dispose();
            }
        }

        private void CancelMetingFetch()
        {
            var cancellation = Interlocked.Exchange(ref _metingFetch, null);

            if (cancellation == null) return;

            _metingGeneration++;
            cancellation.Cancel();
        }

        /// <summary>
        /// 获取成功后先预览、再只加入用户勾选的条目。
        /// 返回真正新增的条数；取消返回 0 且不改列表。
        /// </summary>
        internal int ShowMetingResult(MetingFetchResult result)
        {
            if (result == null)
            {
                SetStatus("Meting 获取失败：结果为空");
                return 0;
            }

            if (!result.Ok)
            {
                SetStatus("Meting 获取失败：" + result.Error);
                AppLog.Warn("Meting 获取失败：" + result.Error);
                return 0;
            }

            if (result.Tracks.Count == 0)
            {
                SetStatus("Meting 没有返回可播放的单曲 / 歌单");
                return 0;
            }

            var existing = _playlist.Items
                .Select(item => item.FilePath)
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .ToList();

            var selected = MetingResultDialog.Show(this, _palette, result, existing);

            if (selected == null)
            {
                SetStatus($"已取消加入（Meting 返回 {result.Tracks.Count} 项，列表没有变）");
                return 0;
            }

            return ApplyMetingTracks(selected, result.Skipped, result.Truncated);
        }

        /// <summary>
        /// 把用户勾选的 Meting 曲目加入列表。返回真正新增的条数。
        /// <para>测试直接调它，避免在 UI 线程上同步等待异步 HTTP 或打开模态窗口。</para>
        /// </summary>
        internal int ApplyMetingTracks(
            IReadOnlyList<MetingTrack> tracks, int skipped = 0, bool truncated = false)
        {
            if (tracks == null || tracks.Count == 0)
            {
                SetStatus("Meting 没有选中任何曲目，列表没有变");
                return 0;
            }

            var items = tracks
                .Select(track => new PlaylistItem(
                    track.Url, track.Name, track.Artist, track.LyricsUrl, track.CoverUrl))
                .ToList();

            var added = _playlist.AddRangeDistinct(items);
            var duplicate = items.Count - added.Count;

            var parts = new List<string> { $"所选 {items.Count} 项" };

            if (added.Count == 0)
            {
                parts.Add("没有新增条目（都在当前列表里了）");
            }
            else
            {
                parts.Add($"已从 Meting 加入 {added.Count} 项");
                parts.Add("第一项：" + _playlist.Items[added[0]].DisplayName);
            }

            if (duplicate > 0) parts.Add($"{duplicate} 项已在列表里");
            if (skipped > 0) parts.Add($"{skipped} 项没有播放地址，已跳过");

            if (truncated)
            {
                parts.Add($"服务端返回超过 {Meting.MaximumTracks} 项，只取了前 {Meting.MaximumTracks} 项");
            }

            SetStatus(string.Join("；", parts));

            AppLog.Info($"Meting 加入：选中 {items.Count} 项、新增 {added.Count} 项、"
                        + $"重复 {duplicate} 项、跳过 {skipped} 项"
                        + (truncated ? "、已截断" : string.Empty));

            return added.Count;
        }

        /// <summary>冒烟用：不经过异步 UI / 预览窗口，直接把整批结果走同一条加入路径。</summary>
        internal int ApplyMetingResultForTest(MetingFetchResult result)
        {
            if (result == null) return 0;
            return ApplyMetingTracks(result.Tracks, result.Skipped, result.Truncated);
        }
    }
}

using System.Text;
using 播放器.Core;

// 检查点 16 的新一段（1.38.0）：手选歌词缓存标记。
//
// 关键判据：手选写进磁盘的 manual 标记能跨实例读回；老缓存没有这个字段按 false；
// 清歌词只清歌词与标记，封面不受影响。界面上的"压过本地 / 改回本地"在
// Program.OnlineLyrics.Candidates.EndToEnd.cs 里用真窗体验。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckManualLyricsCacheCore()
        {
            var root = Path.Combine(AppContext.BaseDirectory, "smoke-online-manual-cache");
            TryDeleteDirectory(root);
            Directory.CreateDirectory(root);

            try
            {
                var cache = new OnlineCache(root);
                var media = Path.Combine(root, "song.flac");
                File.WriteAllBytes(media, new byte[] { 1, 2, 3 });

                var manual = LyricsDocument.Parse("[00:00.01]手选第一句", "LrcApi 在线歌词 · 手动选择");
                cache.WriteLyrics(media, manual, manual: true);

                if (!cache.TryReadLyrics(media, out var read, out var manualFlag) ||
                    read == null ||
                    read.Lines.Count == 0 ||
                    read.Lines[0].Text != "手选第一句" ||
                    !manualFlag)
                {
                    Log(16, "手选歌词缓存：manual 标记没有写进磁盘 / 没有读回来");
                    return false;
                }

                // 新实例也要能从磁盘读回来：进程重启后靠的就是这一条。
                var service = new OnlineLyricsService(_ => false, cache);

                if (!service.TryGetManualLyrics(media, out var fromDisk) ||
                    fromDisk == null ||
                    fromDisk.Lines[0].Text != "手选第一句")
                {
                    Log(16, "手选歌词缓存：新实例从磁盘读不到手选歌词");
                    return false;
                }

                // 自动缓存（默认 manual:false）不能被当成手选。
                var automatic = Path.Combine(root, "automatic.flac");
                File.WriteAllBytes(automatic, new byte[] { 4 });
                service.StoreLyrics(automatic,
                    LyricsDocument.Parse("[00:00.02]自动第一句", "LrcApi 在线歌词"));

                if (service.HasManualLyrics(automatic))
                {
                    Log(16, "手选歌词缓存：自动获取的歌词被标成了手选");
                    return false;
                }

                // 老缓存没有 manual 字段：按 false 读。
                var legacy = Path.Combine(root, "legacy.flac");
                File.WriteAllBytes(legacy, new byte[] { 5 });

                var legacyFolder = Path.Combine(root, "lyrics");
                Directory.CreateDirectory(legacyFolder);
                File.WriteAllText(
                    Path.Combine(legacyFolder, OnlineCache.KeyFor(legacy) + ".json"),
                    "{\"v\":1,\"kind\":\"lyrics\",\"source\":\"旧缓存\",\"text\":\"[00:00.03]旧歌词\"}",
                    new UTF8Encoding(false));

                if (!cache.TryReadLyrics(legacy, out var legacyDocument, out var legacyManual) ||
                    legacyDocument == null ||
                    legacyManual)
                {
                    Log(16, "手选歌词缓存：老缓存没有 manual 字段时没有按本地优先读");
                    return false;
                }

                // 清歌词条目只清歌词与手选标记，封面那份不动。
                service.StoreCover(media, new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }, "image/jpeg");
                service.ClearLyricsEntry(media);

                if (service.HasManualLyrics(media) ||
                    service.HasLyrics(media) ||
                    !service.HasCover(media))
                {
                    Log(16, "手选歌词缓存：ClearLyricsEntry 清掉了封面，或手选标记没清干净");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                Log(16, "手选歌词缓存检查失败: " + ex.Message);
                return false;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }
    }
}

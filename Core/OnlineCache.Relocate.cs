using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace 播放器.Core
{
    /// <summary>手选在线缓存随重新定位迁移的计数（自动条目、缩略图不参与）。</summary>
    public sealed class OnlineCacheRelocationResult
    {
        public int LyricsMoved { get; internal set; }

        public int CoversMoved { get; internal set; }

        /// <summary>目标已有手选条目：保留目标、源也保留，不覆盖任何一方。</summary>
        public int Conflicts { get; internal set; }

        /// <summary>复制或验证失败；源条目原样保留。</summary>
        public int Failed { get; internal set; }

        public int Moved => LyricsMoved + CoversMoved;
    }

    public sealed partial class OnlineCache
    {
        /// <summary>
        /// 只把 <c>manual</c> 歌词 / 封面随重新定位迁到新键（1.49.0）。
        /// <para>
        /// 目标是空或自动条目时，原子写目标成功后才删旧源；目标已有手选条目时不覆盖，
        /// 两边都留着。自动条目、缩略图和任何网络请求都不在这里。
        /// </para>
        /// </summary>
        public OnlineCacheRelocationResult RelocateManualEntries(
            IReadOnlyList<KeyValuePair<string, string>> replacements)
        {
            var result = new OnlineCacheRelocationResult();
            if (replacements == null || replacements.Count == 0) return result;

            lock (_sync)
            {
                foreach (var replacement in replacements)
                {
                    var oldPath = replacement.Key;
                    var newPath = replacement.Value;

                    if (string.IsNullOrWhiteSpace(oldPath) || string.IsNullOrWhiteSpace(newPath) ||
                        string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    MoveManualEntry(LyricsFile(oldPath), LyricsFile(newPath), "lyrics", ref result, lyrics: true);
                    MoveManualEntry(CoverFile(oldPath), CoverFile(newPath), "cover", ref result, lyrics: false);
                }
            }

            return result;
        }

        private void MoveManualEntry(
            string oldFile, string newFile, string expectedKind,
            ref OnlineCacheRelocationResult result, bool lyrics)
        {
            var source = ReadEntry(oldFile, expectedKind);
            if (source == null || !source.Manual) return;
            if (!IsValidRelocatableEntry(source, expectedKind)) return;

            var target = ReadEntry(newFile, expectedKind);
            if (target != null && target.Manual)
            {
                result.Conflicts++;
                return;
            }

            try
            {
                SafeFile.WriteAllText(newFile, JsonSerializer.Serialize(source, JsonOptions));
            }
            catch (Exception ex)
            {
                result.Failed++;
                AppLog.Swallowed("在线缓存：重新定位时复制手选条目失败，旧条目保留", ex);
                return;
            }

            try
            {
                if (File.Exists(oldFile)) File.Delete(oldFile);
            }
            catch (Exception ex)
            {
                // 目标已经写成功了；旧源删不掉只多占一条，再读也是目标里的内容。
                AppLog.Swallowed("在线缓存：重新定位后旧的手选条目删不掉", ex);
            }

            if (lyrics) result.LyricsMoved++;
            else result.CoversMoved++;
        }

        private static bool IsValidRelocatableEntry(CacheEntry entry, string expectedKind)
        {
            try
            {
                if (string.Equals(expectedKind, "lyrics", StringComparison.Ordinal))
                {
                    var parsed = LyricsDocument.Parse(entry.Text ?? string.Empty, entry.Source);
                    return !parsed.IsEmpty;
                }

                if (string.IsNullOrWhiteSpace(entry.Data)) return false;

                var bytes = Convert.FromBase64String(entry.Data);
                return LrcApi.LooksLikeImage(bytes);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace 播放器.Core
{
    /// <summary>播放历史随重新定位迁移的结果；失败时内存与磁盘都保持迁移前状态。</summary>
    public sealed class PlaybackHistoryRelocationResult
    {
        public bool Ok { get; internal set; } = true;

        public string Error { get; internal set; } = string.Empty;

        /// <summary>没有目标记录、整条搬到新路径的条数。</summary>
        public int Moved { get; internal set; }

        /// <summary>目标已有记录、按规则合并的条数。</summary>
        public int Merged { get; internal set; }

        /// <summary>输入映射里找不到源记录的次数（不代表失败）。</summary>
        public int Missing { get; internal set; }

        internal static PlaybackHistoryRelocationResult Fail(string error) =>
            new PlaybackHistoryRelocationResult { Ok = false, Error = error };
    }

    public sealed partial class PlaybackHistory
    {
        /// <summary>
        /// 按有序的旧→新路径对迁移播放记录（1.49.0）。
        /// <para>
        /// 调用方已按播放列表索引排序并处理了“同一条旧路径的第一份映射”。
        /// 在副本上完成所有合并，等当前在飞的写入收尾后只原子写一次；写成功才替换内存。
        /// 这样失败不会把旧记录删掉或只迁一半。
        /// </para>
        /// </summary>
        public PlaybackHistoryRelocationResult RelocatePaths(
            IReadOnlyList<KeyValuePair<string, string>> replacements)
        {
            var result = new PlaybackHistoryRelocationResult();
            if (replacements == null || replacements.Count == 0) return result;

            var working = new Dictionary<string, PlaybackRecord>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in _records)
                working[pair.Key] = CloneRecord(pair.Value);

            foreach (var replacement in replacements)
            {
                var oldPath = replacement.Key;
                var newPath = replacement.Value;

                if (string.IsNullOrWhiteSpace(oldPath) || string.IsNullOrWhiteSpace(newPath) ||
                    string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!working.TryGetValue(oldPath, out var source))
                {
                    result.Missing++;
                    continue;
                }

                if (working.TryGetValue(newPath, out var target))
                {
                    MergeInto(target, source);
                    target.FilePath = newPath;
                    working.Remove(oldPath);
                    result.Merged++;
                }
                else
                {
                    source.FilePath = newPath;
                    working.Remove(oldPath);
                    working[newPath] = source;
                    result.Moved++;
                }
            }

            if (result.Moved == 0 && result.Merged == 0) return result;

            // 后台写入拿着的是更旧的快照；它若晚一步落地会把刚迁移的记录盖回旧路径。
            // 有界等待（不比退出时那条最长等待更长），等不到就明确失败，不并发硬写。
            var deadline = Environment.TickCount64 + SaveWriteWaitMilliseconds;
            while (Volatile.Read(ref _writeInFlight) != 0 && Environment.TickCount64 < deadline)
                Thread.Sleep(5);

            if (Volatile.Read(ref _writeInFlight) != 0)
                return PlaybackHistoryRelocationResult.Fail("播放历史仍在写入，本次没有迁移");

            string json;
            try
            {
                json = SerializeSnapshot(working.Values);
            }
            catch (Exception ex)
            {
                AppLog.Warn("播放历史重新定位：序列化失败，记录保持原样：" + ex.Message);
                return PlaybackHistoryRelocationResult.Fail("播放历史序列化失败");
            }

            try
            {
                BeforeWriteGate?.Invoke();
                SafeFile.WriteAllText(FilePath, json);
            }
            catch (Exception ex)
            {
                AppLog.Warn("播放历史重新定位：写不进去，记录保持原样：" + ex.Message);
                return PlaybackHistoryRelocationResult.Fail("播放历史写入失败");
            }

            _records.Clear();
            foreach (var pair in working)
                _records[pair.Key] = pair.Value;

            _dirty = false;
            return result;
        }

        /// <summary>
        /// 目标已有记录时的合并（1.49.0）：
        /// 播放态取最近播过的一组；每一项调整独立按组处理，源组不是默认值才覆盖目标。
        /// 只用于迁移副本，不保留两边各一条同路径记录。
        /// </summary>
        private static void MergeInto(PlaybackRecord target, PlaybackRecord source)
        {
            if (source.LastPlayedUtc > target.LastPlayedUtc)
            {
                target.PositionSeconds = source.PositionSeconds;
                target.DurationSeconds = source.DurationSeconds;
                target.LastPlayedUtc = source.LastPlayedUtc;
            }

            if (source.AudioDelayMilliseconds != 0 || source.SubtitleDelayMilliseconds != 0)
            {
                target.AudioDelayMilliseconds = source.AudioDelayMilliseconds;
                target.SubtitleDelayMilliseconds = source.SubtitleDelayMilliseconds;
            }

            if (source.LyricsOffsetMilliseconds != 0)
                target.LyricsOffsetMilliseconds = source.LyricsOffsetMilliseconds;

            if (ScreenRotations.Parse(source.Rotation) != ScreenRotation.None)
                target.Rotation = source.Rotation;

            if (source.AudioTrackId != null || source.SubtitleTrackId != null)
            {
                target.AudioTrackId = source.AudioTrackId;
                target.SubtitleTrackId = source.SubtitleTrackId;
            }

            if (source.Rate.HasValue)
                target.Rate = source.Rate;

            if (!string.IsNullOrWhiteSpace(source.ExternalSubtitlePath))
                target.ExternalSubtitlePath = source.ExternalSubtitlePath;
        }

        private static PlaybackRecord CloneRecord(PlaybackRecord record) => new PlaybackRecord
        {
            FilePath = record.FilePath,
            PositionSeconds = record.PositionSeconds,
            DurationSeconds = record.DurationSeconds,
            LastPlayedUtc = record.LastPlayedUtc,
            AudioDelayMilliseconds = record.AudioDelayMilliseconds,
            SubtitleDelayMilliseconds = record.SubtitleDelayMilliseconds,
            LyricsOffsetMilliseconds = record.LyricsOffsetMilliseconds,
            Rotation = record.Rotation,
            AudioTrackId = record.AudioTrackId,
            SubtitleTrackId = record.SubtitleTrackId,
            Rate = record.Rate,
            ExternalSubtitlePath = record.ExternalSubtitlePath
        };
    }
}

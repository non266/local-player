using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace 播放器.Core
{
    /// <summary>
    /// 播放统计的记账主人：只累计真正处于“正在播放”的本地文件会话。
    /// <para>
    /// 门槛 = min(30 秒, 时长 ÷ 2)，时长未知按 30 秒；达到门槛才第一次记播放次数，
    /// 并把这次会话已经听过的时长一起补入。暂停 / 恢复保持同一会话，seek / 倍速 / A-B 不另起。
    /// 用单调时钟采样真实经过的播放时间，不拿播放位置差值猜。
    /// </para>
    /// </summary>
    public sealed class ListeningStatsService
    {
        private static readonly long FlushIntervalTicks = 15 * Stopwatch.Frequency;
        private static readonly long MaximumSampleTicks = Stopwatch.Frequency;

        private readonly ListeningStats _stats;
        private readonly Func<long> _ticks;
        private readonly Func<DateTime> _utcNow;
        private readonly long _frequency;
        private readonly List<ListeningSlice> _pending = new();

        private Session? _session;
        private long _lastTick;
        private DateTime _lastUtc;
        private bool _lastTickValid;
        private bool _lastPlaying;
        private string? _lastPath;
        private long _lastSaveTick;

        public ListeningStatsService(
            ListeningStats? stats = null,
            Func<long>? monotonicTicks = null,
            Func<DateTime>? utcNow = null,
            long? monotonicFrequency = null)
        {
            _stats = stats ?? new ListeningStats();
            _ticks = monotonicTicks ?? Stopwatch.GetTimestamp;
            _utcNow = utcNow ?? (() => DateTime.UtcNow);
            _frequency = monotonicFrequency ?? Stopwatch.Frequency;
            _lastSaveTick = _ticks();
        }

        public ListeningStats Stats => _stats;

        public bool IsEnabled => !_stats.IsReadOnly;

        public event EventHandler? Changed;

        /// <summary>
        /// 每 200ms 或引擎状态变化时调用。<paramref name="path"/> 是引擎当前文件或网络地址，
        /// 只有本地文件路径才进入统计；<paramref name="durationMs"/> 未知传 0。
        /// </summary>
        public void Sample(
            string? path,
            string? title,
            string? artist,
            bool playing,
            long durationMs)
        {
            if (_stats.IsReadOnly) return;

            var nowTick = _ticks();
            var nowUtc = AsUtc(_utcNow());
            var local = ListeningStats.IsLocalFilePath(path);

            // 先把上一拍到这一拍之间、仍属于旧会话的播放时间补上。
            if (_session != null && _lastTickValid && _lastPlaying && _lastPath != null &&
                SamePath(_lastPath, _session.Path))
            {
                var elapsed = ElapsedMilliseconds(_lastTick, nowTick);
                if (elapsed > 0) AddInterval(_session, _lastUtc, elapsed);
            }

            var samePath = _session != null && local && SamePath(path, _session.Path);

            if (_session != null && (!local || !samePath))
                EndSessionCore();

            if (local && playing && path != null)
            {
                if (_session == null)
                {
                    _session = new Session
                    {
                        Path = path,
                        Title = title,
                        Artist = artist,
                        DurationMs = durationMs,
                        StartUtc = nowUtc,
                        StartLocalDate = DateOnly.FromDateTime(
                            TimeZoneInfo.ConvertTimeFromUtc(nowUtc, TimeZoneInfo.Local))
                    };
                }
                else
                {
                    _session.Title = title;
                    _session.Artist = artist;
                    _session.DurationMs = durationMs;
                }
            }

            _lastTick = nowTick;
            _lastUtc = nowUtc;
            _lastTickValid = true;
            _lastPlaying = local && playing && _session != null;
            _lastPath = local ? path : null;

            SavePeriodically(nowTick);
        }

        /// <summary>自然播完 / 停止 / 出错 / Replay 之前结束当前会话。</summary>
        public void EndSession()
        {
            if (_stats.IsReadOnly) return;

            var nowTick = _ticks();
            var nowUtc = AsUtc(_utcNow());

            if (_session != null && _lastTickValid && _lastPlaying && _lastPath != null &&
                SamePath(_lastPath, _session.Path))
            {
                var elapsed = ElapsedMilliseconds(_lastTick, nowTick);
                if (elapsed > 0) AddInterval(_session, _lastUtc, elapsed);
            }

            _lastTick = nowTick;
            _lastUtc = nowUtc;
            _lastTickValid = true;
            _lastPlaying = false;
            _lastPath = null;
            EndSessionCore();
        }

        /// <summary>清空统计文件成功后才重置内存；正在播放的这首从清空后重新按门槛累计。</summary>
        public bool Clear(out string error)
        {
            if (!_stats.TryClear(out error)) return false;

            _session = null;
            _pending.Clear();
            _lastTickValid = false;
            _lastPlaying = false;
            _lastPath = null;
            _lastSaveTick = _ticks();
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }

        /// <summary>正常退出：结束当前会话并同步落盘。</summary>
        public void Flush()
        {
            if (_stats.IsReadOnly) return;
            EndSession();
            _stats.Save();
        }

        private void AddInterval(Session session, DateTime startUtc, long elapsedMs)
        {
            session.ListenedMs += elapsedMs;
            var slices = SplitByLocalDate(startUtc, elapsedMs);

            if (session.Committed)
            {
                _stats.RecordListening(
                    session.Path, session.Title, session.Artist, session.StartUtc,
                    session.StartLocalDate, slices, countPlay: false);
                return;
            }

            foreach (var slice in slices)
            {
                if (slice.Milliseconds <= 0) continue;

                var found = false;
                for (var i = 0; i < _pending.Count; i++)
                {
                    if (_pending[i].Date != slice.Date) continue;
                    _pending[i] = new ListeningSlice(slice.Date, _pending[i].Milliseconds + slice.Milliseconds);
                    found = true;
                    break;
                }

                if (!found) _pending.Add(slice);
            }

            if (session.ListenedMs < ThresholdMilliseconds(session.DurationMs)) return;

            _stats.RecordListening(
                session.Path, session.Title, session.Artist, session.StartUtc,
                session.StartLocalDate, _pending, countPlay: true);
            _pending.Clear();
            session.Committed = true;
            _lastSaveTick = _ticks();
            _stats.SaveInBackground();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void EndSessionCore()
        {
            var session = _session;
            _session = null;
            _pending.Clear();

            if (session == null) return;

            if (session.Committed)
            {
                _stats.SaveInBackground();
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        private void SavePeriodically(long nowTick)
        {
            if (_session?.Committed != true) return;
            if (nowTick - _lastSaveTick < FlushIntervalTicks) return;

            if (_stats.SaveInBackground()) _lastSaveTick = nowTick;
        }

        private long ElapsedMilliseconds(long fromTick, long toTick)
        {
            if (toTick <= fromTick || _frequency <= 0) return 0;
            var delta = toTick - fromTick;
            if (delta > MaximumSampleTicks) delta = MaximumSampleTicks;
            return Math.Max(0, delta * 1000 / _frequency);
        }

        private static long ThresholdMilliseconds(long durationMs)
        {
            if (durationMs <= 0) return 30_000;
            return Math.Max(1, Math.Min(30_000, durationMs / 2));
        }

        private static List<ListeningSlice> SplitByLocalDate(DateTime startUtc, long elapsedMs)
        {
            var slices = new List<ListeningSlice>();
            if (elapsedMs <= 0) return slices;

            var cursor = startUtc;
            var end = startUtc.AddMilliseconds(elapsedMs);
            var guard = 0;

            while (cursor < end && guard++ < 32)
            {
                var local = TimeZoneInfo.ConvertTimeFromUtc(cursor, TimeZoneInfo.Local);
                var date = DateOnly.FromDateTime(local);
                var nextLocalMidnight = date.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
                DateTime boundary;

                try
                {
                    boundary = TimeZoneInfo.ConvertTimeToUtc(nextLocalMidnight, TimeZoneInfo.Local);
                }
                catch (ArgumentException)
                {
                    boundary = end;
                }

                var sliceEnd = boundary < end ? boundary : end;
                var milliseconds = (long)Math.Round((sliceEnd - cursor).TotalMilliseconds);
                if (milliseconds > 0) slices.Add(new ListeningSlice(date, milliseconds));
                cursor = sliceEnd;
            }

            return slices;
        }

        private static DateTime AsUtc(DateTime value) =>
            value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();

        private static bool SamePath(string? first, string? second) =>
            string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

        private sealed class Session
        {
            public string Path = string.Empty;
            public string? Title;
            public string? Artist;
            public long DurationMs;
            public DateTime StartUtc;
            public DateOnly StartLocalDate;
            public long ListenedMs;
            public bool Committed;
        }
    }
}

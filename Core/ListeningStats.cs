using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace 播放器.Core
{
    public sealed class ListeningDayRecord
    {
        public DateOnly Date { get; init; }

        public long Milliseconds { get; set; }

        public int Plays { get; set; }
    }

    public sealed class ListeningTrackRecord
    {
        public string Path { get; init; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        public string Artist { get; set; } = string.Empty;

        public long Milliseconds { get; set; }

        public int Plays { get; set; }

        public DateTime LastPlayedUtc { get; set; }
    }

    public readonly record struct ListeningSlice(DateOnly Date, long Milliseconds);

    /// <summary>
    /// 聆听统计的数据与落盘。它和 history.json 完全分开：历史记录负责续播与按文件调整，
    /// 这里只累计“实际听了多久、有效播放了几次”。明细有上限，全部累计不随明细淘汰而减少。
    /// </summary>
    public sealed class ListeningStats
    {
        public const string FileName = "listening-stats.json";
        public const int MaximumTracks = 5000;
        public const int MaximumDays = 3650;
        public const int MaximumBytes = 8 * 1024 * 1024;
        public const int MaximumTitleLength = 512;
        public const int MaximumArtistLength = 256;
        private const int SaveWriteWaitMilliseconds = 2000;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly List<ListeningDayRecord> _days = new();
        private readonly List<ListeningTrackRecord> _tracks = new();
        private readonly Dictionary<DateOnly, ListeningDayRecord> _dayIndex = new();
        private readonly Dictionary<string, ListeningTrackRecord> _trackIndex =
            new(StringComparer.OrdinalIgnoreCase);

        private int _dirty;
        private int _writeInFlight;

        public ListeningStats(string? filePath = null)
        {
            FilePath = string.IsNullOrWhiteSpace(filePath)
                ? Path.Combine(AppSettings.SettingsDirectory, FileName)
                : Path.GetFullPath(filePath);

            Load();
        }

        public string FilePath { get; }

        public string LoadError { get; private set; } = string.Empty;

        public bool IsReadOnly => LoadError.Length > 0;

        public long TotalMilliseconds { get; private set; }

        public int TotalPlays { get; private set; }

        public IReadOnlyList<ListeningDayRecord> Days => _days;

        public IReadOnlyList<ListeningTrackRecord> Tracks => _tracks;

        public string LastSaveError { get; private set; } = string.Empty;

        /// <summary>测试用的门闩：让一次后台写入停在落盘前，摆出并发 / 失败时序。</summary>
        internal Action? BeforeWriteGate { get; set; }

        public static bool IsLocalFilePath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (path.Contains("://", StringComparison.Ordinal)) return false;

            try
            {
                return Path.IsPathFullyQualified(path);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// 记一段已经确认有效的播放。第一次达到门槛时 <paramref name="countPlay"/> 为真，
        /// 把会话开始以来攒着的全部分段一起记入；之后每个采样只追加新的分段。
        /// 任何写入失败都不影响调用方播放，这里只改内存并置脏。
        /// </summary>
        public void RecordListening(
            string path,
            string? title,
            string? artist,
            DateTime startedUtc,
            DateOnly startedLocalDate,
            IReadOnlyList<ListeningSlice> slices,
            bool countPlay)
        {
            if (IsReadOnly || !IsLocalFilePath(path)) return;

            long added = 0;
            foreach (var slice in slices)
            {
                if (slice.Milliseconds > 0) added += slice.Milliseconds;
            }

            if (added == 0 && !countPlay) return;

            TotalMilliseconds += added;
            if (countPlay) TotalPlays++;

            if (countPlay) EnsureDay(startedLocalDate).Plays++;

            foreach (var slice in slices)
            {
                if (slice.Milliseconds <= 0) continue;
                EnsureDay(slice.Date).Milliseconds += slice.Milliseconds;
            }

            if (!_trackIndex.TryGetValue(path, out var track))
            {
                if (_tracks.Count >= MaximumTracks)
                {
                    var oldest = _tracks
                        .OrderBy(t => t.LastPlayedUtc)
                        .ThenBy(t => t.Path, StringComparer.OrdinalIgnoreCase)
                        .First();
                    _tracks.Remove(oldest);
                    _trackIndex.Remove(oldest.Path);
                }

                track = new ListeningTrackRecord { Path = path };
                _tracks.Add(track);
                _trackIndex[path] = track;
            }

            track.Milliseconds += added;
            if (countPlay) track.Plays++;
            if (startedUtc > track.LastPlayedUtc) track.LastPlayedUtc = startedUtc;

            var cleanTitle = NormalizeText(title, MaximumTitleLength);
            var cleanArtist = NormalizeText(artist, MaximumArtistLength);
            if (cleanTitle.Length > 0) track.Title = cleanTitle;
            if (cleanArtist.Length > 0) track.Artist = cleanArtist;
            if (track.Title.Length == 0) track.Title = Path.GetFileNameWithoutExtension(path);

            while (_days.Count > MaximumDays)
            {
                var oldest = _days.OrderBy(d => d.Date).First();
                _days.Remove(oldest);
                _dayIndex.Remove(oldest.Date);
            }

            Interlocked.Exchange(ref _dirty, 1);
        }

        /// <summary>清空全部统计。同步写空文件成功后才清内存；写失败保持原样。</summary>
        public bool TryClear(out string error)
        {
            error = string.Empty;

            if (IsReadOnly)
            {
                error = "播放统计当前只读：" + LoadError;
                return false;
            }

            if (!WaitForWrite(out error)) return false;

            try
            {
                var empty = new Stored
                {
                    Version = 1,
                    Totals = new StoredTotals(),
                    Days = new List<StoredDay>(),
                    Tracks = new List<StoredTrack>()
                };

                SafeFile.WriteAllText(FilePath, JsonSerializer.Serialize(empty, JsonOptions));

                _days.Clear();
                _tracks.Clear();
                _dayIndex.Clear();
                _trackIndex.Clear();
                TotalMilliseconds = 0;
                TotalPlays = 0;
                Interlocked.Exchange(ref _dirty, 0);
                LastSaveError = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                error = "清空播放统计失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>后台写一次当前快照；已有写入在飞时返回 false，由下一次节拍再试。</summary>
        public bool SaveInBackground()
        {
            if (IsReadOnly) return false;
            if (Volatile.Read(ref _dirty) == 0) return true;
            if (Interlocked.CompareExchange(ref _writeInFlight, 1, 0) != 0) return false;

            string json;

            try
            {
                json = SerializeCurrent();
                Interlocked.Exchange(ref _dirty, 0);
            }
            catch (Exception ex)
            {
                LastSaveError = "保存播放统计失败：" + ex.Message;
                Interlocked.Exchange(ref _writeInFlight, 0);
                return false;
            }

            var path = FilePath;

            Task.Run(() =>
            {
                try
                {
                    BeforeWriteGate?.Invoke();
                    SafeFile.WriteAllText(path, json);
                    LastSaveError = string.Empty;
                }
                catch (Exception ex)
                {
                    LastSaveError = "保存播放统计失败：" + ex.Message;
                    Interlocked.Exchange(ref _dirty, 1);
                }
                finally
                {
                    Interlocked.Exchange(ref _writeInFlight, 0);
                }
            });

            return true;
        }

        /// <summary>退出前同步写。先等在飞的后台写落地，避免旧快照盖回新数据。</summary>
        public void Save()
        {
            if (IsReadOnly) return;
            if (!WaitForWrite(out _)) return;
            if (Volatile.Read(ref _dirty) == 0) return;

            try
            {
                BeforeWriteGate?.Invoke();
                SafeFile.WriteAllText(FilePath, SerializeCurrent());
                Interlocked.Exchange(ref _dirty, 0);
                LastSaveError = string.Empty;
            }
            catch (Exception ex)
            {
                LastSaveError = "保存播放统计失败：" + ex.Message;
            }
        }

        private bool WaitForWrite(out string error)
        {
            error = string.Empty;
            var deadline = Environment.TickCount64 + SaveWriteWaitMilliseconds;

            while (Volatile.Read(ref _writeInFlight) != 0 && Environment.TickCount64 < deadline)
                Thread.Sleep(5);

            if (Volatile.Read(ref _writeInFlight) == 0) return true;

            error = "播放统计正在写入，请稍后再试";
            return false;
        }

        private ListeningDayRecord EnsureDay(DateOnly date)
        {
            if (_dayIndex.TryGetValue(date, out var day)) return day;

            day = new ListeningDayRecord { Date = date };
            _days.Add(day);
            _dayIndex[date] = day;
            return day;
        }

        private static string NormalizeText(string? value, int maximum)
        {
            var text = (value ?? string.Empty).Trim();
            if (text.Length > maximum) text = text[..maximum];
            return text;
        }

        private string SerializeCurrent() => JsonSerializer.Serialize(new Stored
        {
            Version = 1,
            Totals = new StoredTotals { Milliseconds = TotalMilliseconds, Plays = TotalPlays },
            Days = _days.OrderBy(d => d.Date).Select(d => new StoredDay
            {
                Date = d.Date,
                Milliseconds = d.Milliseconds,
                Plays = d.Plays
            }).ToList(),
            Tracks = _tracks.OrderByDescending(t => t.LastPlayedUtc)
                .ThenBy(t => t.Path, StringComparer.OrdinalIgnoreCase)
                .Select(t => new StoredTrack
                {
                    Path = t.Path,
                    Title = t.Title,
                    Artist = t.Artist,
                    Milliseconds = t.Milliseconds,
                    Plays = t.Plays,
                    LastPlayedUtc = t.LastPlayedUtc
                }).ToList()
        }, JsonOptions);

        private void Load()
        {
            if (!File.Exists(FilePath)) return;

            try
            {
                var info = new FileInfo(FilePath);
                if (info.Length > MaximumBytes)
                {
                    LoadError = $"播放统计文件超过 {MaximumBytes / 1024 / 1024} MiB，本次只读";
                    return;
                }

                if (!TryParse(File.ReadAllText(FilePath), out var days, out var tracks,
                        out var totalMs, out var totalPlays, out var error))
                {
                    LoadError = "播放统计：" + error;
                    return;
                }

                _days.AddRange(days);
                _tracks.AddRange(tracks);
                _dayIndex.Clear();
                _trackIndex.Clear();
                foreach (var day in _days) _dayIndex[day.Date] = day;
                foreach (var track in _tracks) _trackIndex[track.Path] = track;
                TotalMilliseconds = totalMs;
                TotalPlays = totalPlays;
            }
            catch (Exception ex)
            {
                LoadError = "读取播放统计失败：" + ex.Message;
            }
        }

        private static bool TryParse(
            string? json,
            out List<ListeningDayRecord> days,
            out List<ListeningTrackRecord> tracks,
            out long totalMilliseconds,
            out int totalPlays,
            out string error)
        {
            days = new List<ListeningDayRecord>();
            tracks = new List<ListeningTrackRecord>();
            totalMilliseconds = 0;
            totalPlays = 0;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "文件是空的";
                return false;
            }

            Stored? stored;

            try
            {
                stored = JsonSerializer.Deserialize<Stored>(json, JsonOptions);
            }
            catch (JsonException ex)
            {
                error = "不是有效 JSON：" + ex.Message;
                return false;
            }

            if (stored == null)
            {
                error = "文件没有内容";
                return false;
            }

            if (stored.Version != 1)
            {
                error = $"不支持的版本 {stored.Version}（当前只认 1）";
                return false;
            }

            if (stored.Totals == null || stored.Days == null || stored.Tracks == null)
            {
                error = "缺少 totals / days / tracks";
                return false;
            }

            if (stored.Totals.Milliseconds < 0 || stored.Totals.Plays < 0)
            {
                error = "全部累计不能为负数";
                return false;
            }

            if (stored.Days.Count > MaximumDays || stored.Tracks.Count > MaximumTracks)
            {
                error = "明细超过上限";
                return false;
            }

            totalMilliseconds = stored.Totals.Milliseconds;
            totalPlays = stored.Totals.Plays;
            var dates = new HashSet<DateOnly>();

            foreach (var day in stored.Days)
            {
                if (day == null || day.Milliseconds < 0 || day.Plays < 0 || !dates.Add(day.Date))
                {
                    error = "每日统计有负数、空记录或重复日期";
                    return false;
                }

                days.Add(new ListeningDayRecord
                {
                    Date = day.Date,
                    Milliseconds = day.Milliseconds,
                    Plays = day.Plays
                });
            }

            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var track in stored.Tracks)
            {
                var trackPath = track?.Path;

                if (track == null || trackPath == null || !IsLocalFilePath(trackPath) ||
                    track.Milliseconds < 0 || track.Plays < 0)
                {
                    error = "曲目统计有负值、无效路径或空记录";
                    return false;
                }

                if (!paths.Add(trackPath))
                {
                    error = "曲目统计里有重复路径";
                    return false;
                }

                tracks.Add(new ListeningTrackRecord
                {
                    Path = trackPath,
                    Title = NormalizeText(track.Title, MaximumTitleLength),
                    Artist = NormalizeText(track.Artist, MaximumArtistLength),
                    Milliseconds = track.Milliseconds,
                    Plays = track.Plays,
                    LastPlayedUtc = track.LastPlayedUtc == default
                        ? default
                        : track.LastPlayedUtc.Kind == DateTimeKind.Utc
                            ? track.LastPlayedUtc
                            : track.LastPlayedUtc.ToUniversalTime()
                });
            }

            return true;
        }

        private sealed class Stored
        {
            [JsonPropertyName("v")] public int Version { get; set; }

            [JsonPropertyName("totals")] public StoredTotals? Totals { get; set; }

            [JsonPropertyName("days")] public List<StoredDay>? Days { get; set; }

            [JsonPropertyName("tracks")] public List<StoredTrack>? Tracks { get; set; }
        }

        private sealed class StoredTotals
        {
            [JsonPropertyName("ms")] public long Milliseconds { get; set; }

            [JsonPropertyName("plays")] public int Plays { get; set; }
        }

        private sealed class StoredDay
        {
            [JsonPropertyName("date")] public DateOnly Date { get; set; }

            [JsonPropertyName("ms")] public long Milliseconds { get; set; }

            [JsonPropertyName("plays")] public int Plays { get; set; }
        }

        private sealed class StoredTrack
        {
            [JsonPropertyName("path")] public string? Path { get; set; }

            [JsonPropertyName("title")] public string? Title { get; set; }

            [JsonPropertyName("artist")] public string? Artist { get; set; }

            [JsonPropertyName("ms")] public long Milliseconds { get; set; }

            [JsonPropertyName("plays")] public int Plays { get; set; }

            [JsonPropertyName("lastPlayedUtc")] public DateTime LastPlayedUtc { get; set; }
        }
    }
}

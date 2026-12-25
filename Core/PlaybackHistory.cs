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
    /// <summary>单个文件的播放记录。</summary>
    public sealed class PlaybackRecord
    {
        public string FilePath { get; set; } = string.Empty;

        public double PositionSeconds { get; set; }

        public double DurationSeconds { get; set; }

        public DateTime LastPlayedUtc { get; set; }

        /// <summary>这个文件上次用的音频延迟（毫秒）——同一个片源每次都要重调很烦，所以记住。</summary>
        public long AudioDelayMilliseconds { get; set; }

        /// <summary>这个文件上次用的字幕延迟（毫秒）。</summary>
        public long SubtitleDelayMilliseconds { get; set; }

        /// <summary>
        /// 这个文件上次用的歌词偏移（毫秒，正值 = 歌词提前）。
        /// <para>和音画 / 字幕延迟一样按文件记：同一首歌的不同版本、不同来源的歌词，
        /// 差得往往不是同一个数。</para>
        /// </summary>
        public long LyricsOffsetMilliseconds { get; set; }

        /// <summary>
        /// 这个文件上次用的画面旋转 / 翻转（<see cref="ScreenRotations.ToStorage"/> 写的那串字；
        /// 空 = 不旋转）。
        /// <para><b>只增字段</b>：老 <c>history.json</c> 里没有它，读出来就是空串 = 不旋转，
        /// 不影响别的记录。</para>
        /// </summary>
        public string Rotation { get; set; } = string.Empty;

        /// <summary>
        /// 这个文件上次选的音轨 id（libvlc 的轨道 id；<c>null</c> = 没记过）。
        /// <para><b>只增字段</b>：老记录读出来是 <c>null</c>，不影响别的字段；
        /// 不写空值（<see cref="JsonIgnoreCondition.WhenWritingNull"/>），老文件不会因为这个字段膨胀。</para>
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? AudioTrackId { get; set; }

        /// <summary>
        /// 这个文件上次选的字幕轨 id：<c>null</c> = 没记过；<c>-1</c> = 用户特意关掉了字幕；
        /// 正数 = libvlc 的轨道 id。
        /// <para><b>"没记过"和"记过关掉"必须分得开</b>：否则上次特意关掉字幕的片子，
        /// 下次会被自动选上一条（用户会以为"我关了它又自己开了"）。</para>
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? SubtitleTrackId { get; set; }

        /// <summary>
        /// 这个文件上次明确设置的播放倍速；<c>null</c> = 跟随全局默认。
        /// <para>1.0 也是有效覆盖，所以必须用可空值而不是拿 0 / 1 当“没记过”。</para>
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public float? Rate { get; set; }

        /// <summary>
        /// 这个文件上次成功加载的本地外挂字幕完整路径；<c>null</c> = 没有外挂记忆。
        /// 只存路径，不存字幕内容；网络路径不记。
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? ExternalSubtitlePath { get; set; }
    }

    /// <summary>
    /// 播放历史：记住每个文件播到哪儿，并据此提供"最近播放"列表。
    /// <para>
    /// 单独存一个 <c>history.json</c>，不塞进 settings.json —— 记录会随播放不断增长，
    /// 混在一起会让设置文件变得又大又难读。
    /// </para>
    /// </summary>
    public sealed partial class PlaybackHistory
    {
        /// <summary>刚开头几秒不值得续播，否则每次打开都像卡住。</summary>
        private const int MinimumResumeSeconds = 15;

        /// <summary>距离结尾这么近就当作已经看完，下次从头播。</summary>
        private const int TailGuardSeconds = 20;

        /// <summary>最多保留多少条记录（超出后淘汰最旧的）。</summary>
        private const int MaximumRecords = 2000;

        /// <summary>"最近播放"菜单里显示多少条。</summary>
        public const int RecentCount = 15;

        private readonly Dictionary<string, PlaybackRecord> _records =
            new Dictionary<string, PlaybackRecord>(StringComparer.OrdinalIgnoreCase);

        private bool _dirty;

        /// <summary>是否已有一个后台写入在跑，避免每次计时都排队一次。</summary>
        private int _writeInFlight;

        /// <summary>退出时那条同步写最多等在飞写入多久（毫秒）；等不到也照写。</summary>
        private const int SaveWriteWaitMilliseconds = 2000;

        /// <summary>
        /// 测试用的门闩：<b>真正写文件之前</b>会调它一次（生产代码从不设置它）。
        /// <para>
        /// 冒烟靠它在"写入已经排上、还没落盘"的那一小段里塞进一次新的改动，
        /// 检查"写到不脏为止"是真的（第 8 步 <c>CheckHistoryWriteBehind</c>）。
        /// 没有这个门闩，那一小段时序在测试里根本摆不出来。
        /// </para>
        /// </summary>
        internal Action? BeforeWriteGate { get; set; }

        /// <summary>
        /// 读取历史失败时留下的说明，正常时为 <c>null</c>。
        /// <para>以前这里损坏是"悄悄从空的开始"，用户不会知道所有续播位置都没了。</para>
        /// </summary>
        public string? LoadWarning { get; private set; }

        /// <summary>历史文件路径。</summary>
        public static string FilePath =>
            Path.Combine(AppSettings.SettingsDirectory, "history.json");

        /// <summary>
        /// 最近播放过的文件，按时间由新到旧。
        /// <para>
        /// 跳过"没播过、只是被记下了某个调整"的空壳记录：调一下歌词偏移也会给文件建一条记录，
        /// 让它混进"最近播放"里就成了凭空多出来的条目。
        /// </para>
        /// </summary>
        public IReadOnlyList<string> Recent =>
            _records.Values
                .Where(r => r.LastPlayedUtc != default)
                .OrderByDescending(r => r.LastPlayedUtc)
                .Take(RecentCount)
                .Select(r => r.FilePath)
                .ToList();

        /// <summary>已记录的文件数量。</summary>
        public int Count => _records.Count;

        /// <summary>
        /// 记录一次播放位置。只更新内存，落盘由 <see cref="Save"/> 负责。
        /// </summary>
        public void Record(string filePath, TimeSpan position, TimeSpan duration)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;

            // 网络流没有稳定标识，记了也没意义。
            // 网络流与光盘都没有"同一个文件"这回事（换个盘还是同一个盘符），
            // 记了只会把别的盘的位置套到这张盘上。
            if (MediaFormats.IsLocationUri(filePath)) return;

            if (!_records.TryGetValue(filePath, out var record))
            {
                record = new PlaybackRecord { FilePath = filePath };
                _records[filePath] = record;
            }

            record.PositionSeconds = Math.Max(0, position.TotalSeconds);
            if (duration > TimeSpan.Zero)
                record.DurationSeconds = duration.TotalSeconds;

            Touch(record);
        }

        /// <summary>
        /// 记下"这个文件播过"，但<b>不碰播到哪儿</b>。
        /// <para>
        /// 给「记住播放进度」<b>关着</b>的时候用：那个开关的意思是"别记我播到哪儿"，
        /// 不是"别记我听过什么"。以前两者共用一个开关，关掉之后「文件 → 最近播放」永远是空的
        /// ——看着就像那个菜单坏了（1.9.0 修，见 docs/1.9.0计划.md 的 B8）。
        /// </para>
        /// <para>和 <see cref="Record"/> 一样：空路径与网络流不记。</para>
        /// </summary>
        public void MarkPlayed(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            // 网络流与光盘都没有"同一个文件"这回事（换个盘还是同一个盘符），
            // 记了只会把别的盘的位置套到这张盘上。
            if (MediaFormats.IsLocationUri(filePath)) return;

            if (!_records.TryGetValue(filePath, out var record))
            {
                record = new PlaybackRecord { FilePath = filePath };
                _records[filePath] = record;
            }

            Touch(record);
        }

        /// <summary>
        /// 把"最近播过的时间"往前推一格。
        /// <para>
        /// <c>DateTime.UtcNow</c> 的精度可能只有十几毫秒，连续记录会撞上同一时刻，
        /// 导致"最近播放"排序不稳定。这里强制单调递增。
        /// </para>
        /// </summary>
        private void Touch(PlaybackRecord record)
        {
            var now = DateTime.UtcNow;
            if (record.LastPlayedUtc >= now)
                now = record.LastPlayedUtc.AddMilliseconds(1);

            record.LastPlayedUtc = now;
            _dirty = true;
        }

        /// <summary>
        /// 取出可用的续播位置。位置太靠前、太靠后，或没记录过，都返回 false。
        /// </summary>
        public bool TryGetResumePosition(string filePath, out TimeSpan position)
        {
            position = TimeSpan.Zero;
            if (string.IsNullOrWhiteSpace(filePath)) return false;
            if (!_records.TryGetValue(filePath, out var record)) return false;

            var seconds = record.PositionSeconds;
            if (seconds < MinimumResumeSeconds) return false;

            // 已经播到结尾附近：当作看完，下次从头开始。
            if (record.DurationSeconds > 0 &&
                seconds > record.DurationSeconds - TailGuardSeconds)
                return false;

            position = TimeSpan.FromSeconds(seconds);
            return true;
        }

        /// <summary>取某个文件上次播放的时间；没有记录返回 <c>null</c>。</summary>
        public DateTime? GetLastPlayed(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return null;
            return _records.TryGetValue(filePath, out var record) ? record.LastPlayedUtc : null;
        }

        /// <summary>
        /// 记住某个文件的音画 / 字幕延迟。
        /// <para>刻意不改 <see cref="PlaybackRecord.LastPlayedUtc"/>：调延迟不等于播过这个文件，
        /// 否则"最近播放"的顺序会被调参操作搅乱。</para>
        /// </summary>
        public void RecordDelays(string filePath, long audioDelayMilliseconds, long subtitleDelayMilliseconds)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            // 网络流与光盘都没有"同一个文件"这回事（换个盘还是同一个盘符），
            // 记了只会把别的盘的位置套到这张盘上。
            if (MediaFormats.IsLocationUri(filePath)) return;

            if (!_records.TryGetValue(filePath, out var record))
            {
                record = new PlaybackRecord { FilePath = filePath };
                _records[filePath] = record;
            }

            if (record.AudioDelayMilliseconds == audioDelayMilliseconds &&
                record.SubtitleDelayMilliseconds == subtitleDelayMilliseconds)
                return;

            record.AudioDelayMilliseconds = audioDelayMilliseconds;
            record.SubtitleDelayMilliseconds = subtitleDelayMilliseconds;
            _dirty = true;
        }

        /// <summary>取某个文件上次用的延迟；没有记录时返回 false 并给出 0。</summary>
        public bool TryGetDelays(
            string filePath, out long audioDelayMilliseconds, out long subtitleDelayMilliseconds)
        {
            audioDelayMilliseconds = 0;
            subtitleDelayMilliseconds = 0;

            if (string.IsNullOrWhiteSpace(filePath)) return false;
            if (!_records.TryGetValue(filePath, out var record)) return false;

            audioDelayMilliseconds = record.AudioDelayMilliseconds;
            subtitleDelayMilliseconds = record.SubtitleDelayMilliseconds;

            return audioDelayMilliseconds != 0 || subtitleDelayMilliseconds != 0;
        }

        /// <summary>
        /// 记住某个文件的歌词偏移（毫秒，正值 = 歌词提前）。
        /// <para>和 <see cref="RecordDelays"/> 一样刻意不动 <see cref="PlaybackRecord.LastPlayedUtc"/>：
        /// 调歌词不影响"最近播放"的顺序。</para>
        /// </summary>
        public void RecordLyricsOffset(string filePath, long milliseconds)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            // 网络流与光盘都没有"同一个文件"这回事（换个盘还是同一个盘符），
            // 记了只会把别的盘的位置套到这张盘上。
            if (MediaFormats.IsLocationUri(filePath)) return;

            if (!_records.TryGetValue(filePath, out var record))
            {
                record = new PlaybackRecord { FilePath = filePath };
                _records[filePath] = record;
            }

            if (record.LyricsOffsetMilliseconds == milliseconds) return;

            record.LyricsOffsetMilliseconds = milliseconds;
            _dirty = true;
        }

        /// <summary>取某个文件上次用的歌词偏移；没有记录或为 0 时返回 false。</summary>
        public bool TryGetLyricsOffset(string filePath, out long milliseconds)
        {
            milliseconds = 0;

            if (string.IsNullOrWhiteSpace(filePath)) return false;
            if (!_records.TryGetValue(filePath, out var record)) return false;

            milliseconds = record.LyricsOffsetMilliseconds;
            return milliseconds != 0;
        }

        /// <summary>
        /// 记住某个文件的画面旋转 / 翻转。
        /// <para>和 <see cref="RecordDelays"/> 一样刻意不动 <see cref="PlaybackRecord.LastPlayedUtc"/>：
        /// 转个画面不等于"重新看过这个文件"，否则"最近播放"的顺序会被它搅乱。</para>
        /// </summary>
        public void RecordRotation(string filePath, ScreenRotation rotation)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            // 网络流与光盘都没有"同一个文件"这回事（换个盘还是同一个盘符），
            // 记了只会把别的盘的位置套到这张盘上。
            if (MediaFormats.IsLocationUri(filePath)) return;

            if (!_records.TryGetValue(filePath, out var record))
            {
                record = new PlaybackRecord { FilePath = filePath };
                _records[filePath] = record;
            }

            var value = ScreenRotations.ToStorage(rotation);
            if (string.Equals(record.Rotation, value, StringComparison.Ordinal)) return;

            record.Rotation = value;
            _dirty = true;
        }

        /// <summary>取某个文件上次用的画面旋转；没记过时给"不旋转"。</summary>
        public bool TryGetRotation(string filePath, out ScreenRotation rotation)
        {
            rotation = ScreenRotation.None;

            if (string.IsNullOrWhiteSpace(filePath)) return false;
            if (!_records.TryGetValue(filePath, out var record)) return false;

            rotation = ScreenRotations.Parse(record.Rotation);
            return rotation != ScreenRotation.None;
        }

        /// <summary>
        /// 记住某个文件上次选的音轨 / 字幕轨（字幕传 <c>-1</c> 表示"用户特意关掉了字幕"）。
        /// <para>和 <see cref="RecordRotation"/> 一样：刻意不动 <see cref="PlaybackRecord.LastPlayedUtc"/>、
        /// 跳过网络流（流没有稳定的"同一个文件"）。两样都传 <c>null</c> 时什么都不做。</para>
        /// </summary>
        public void RecordTracks(string filePath, int? audioTrackId, int? subtitleTrackId)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            // 网络流与光盘都没有"同一个文件"这回事（换个盘还是同一个盘符），
            // 记了只会把别的盘的位置套到这张盘上。
            if (MediaFormats.IsLocationUri(filePath)) return;
            if (audioTrackId == null && subtitleTrackId == null) return;

            if (!_records.TryGetValue(filePath, out var record))
            {
                record = new PlaybackRecord { FilePath = filePath };
                _records[filePath] = record;
            }

            if (record.AudioTrackId == audioTrackId && record.SubtitleTrackId == subtitleTrackId) return;

            record.AudioTrackId = audioTrackId;
            record.SubtitleTrackId = subtitleTrackId;
            _dirty = true;
        }

        /// <summary>取某个文件上次选的音轨 / 字幕轨；两样都没记过时返回 <c>false</c>。</summary>
        public bool TryGetTracks(string filePath, out int? audioTrackId, out int? subtitleTrackId)
        {
            audioTrackId = null;
            subtitleTrackId = null;

            if (string.IsNullOrWhiteSpace(filePath)) return false;
            if (!_records.TryGetValue(filePath, out var record)) return false;

            audioTrackId = record.AudioTrackId;
            subtitleTrackId = record.SubtitleTrackId;

            return audioTrackId != null || subtitleTrackId != null;
        }

        /// <summary>引擎实际接受的速度范围；历史里的坏值 / 越界值当作没记过。</summary>
        public static bool IsValidRememberedRate(float rate) =>
            !float.IsNaN(rate) && !float.IsInfinity(rate) && rate >= 0.25f && rate <= 4.0f;

        /// <summary>
        /// 记住某个文件明确设置的倍速。和延迟 / 旋转一样不改 <see cref="PlaybackRecord.LastPlayedUtc"/>；
        /// 网络流与光盘不记，显式 1.0 也照记。
        /// </summary>
        public void RecordRate(string filePath, float rate)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            if (MediaFormats.IsLocationUri(filePath)) return;
            if (!IsValidRememberedRate(rate)) return;

            if (!_records.TryGetValue(filePath, out var record))
            {
                record = new PlaybackRecord { FilePath = filePath };
                _records[filePath] = record;
            }

            if (record.Rate.HasValue && Math.Abs(record.Rate.Value - rate) < 0.0001f) return;

            record.Rate = rate;
            _dirty = true;
        }

        /// <summary>取这个文件的倍速覆盖；没记过或是坏值时返回 false。</summary>
        public bool TryGetRate(string filePath, out float rate)
        {
            rate = 0;

            if (string.IsNullOrWhiteSpace(filePath)) return false;
            if (!_records.TryGetValue(filePath, out var record)) return false;
            if (!record.Rate.HasValue || !IsValidRememberedRate(record.Rate.Value)) return false;

            rate = record.Rate.Value;
            return true;
        }

        /// <summary>忘掉一个文件的倍速覆盖，让它重新跟随全局默认；其它记忆不变。</summary>
        public bool ClearRate(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return false;
            if (!_records.TryGetValue(filePath, out var record) || !record.Rate.HasValue) return false;

            record.Rate = null;
            _dirty = true;
            return true;
        }

        /// <summary>
        /// 记住成功加载过的本地外挂字幕路径。只接受绝对、本地、现有字幕格式的路径；
        /// 不检查磁盘也不改动字幕文件，调用方负责只在真正加载成功后调用。
        /// </summary>
        public bool RecordExternalSubtitle(string filePath, string? subtitlePath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(subtitlePath)) return false;
            if (MediaFormats.IsLocationUri(filePath)) return false;

            string full;

            try
            {
                if (!Path.IsPathRooted(subtitlePath)) return false;
                full = Path.GetFullPath(subtitlePath);
            }
            catch (Exception)
            {
                return false;
            }

            if (MediaFormats.IsNetworkPath(full) || !MediaFormats.IsSubtitleFile(full)) return false;

            if (!_records.TryGetValue(filePath, out var record))
            {
                record = new PlaybackRecord { FilePath = filePath };
                _records[filePath] = record;
            }

            if (string.Equals(record.ExternalSubtitlePath, full, StringComparison.OrdinalIgnoreCase)) return false;

            record.ExternalSubtitlePath = full;
            _dirty = true;
            return true;
        }

        /// <summary>取记住的外挂字幕完整路径；没记过时返回 false。</summary>
        public bool TryGetExternalSubtitle(string filePath, out string? subtitlePath)
        {
            subtitlePath = null;

            if (string.IsNullOrWhiteSpace(filePath)) return false;
            if (!_records.TryGetValue(filePath, out var record)) return false;
            if (string.IsNullOrWhiteSpace(record.ExternalSubtitlePath)) return false;

            subtitlePath = record.ExternalSubtitlePath;
            return true;
        }

        /// <summary>清掉一个文件的外挂字幕记忆；其它记忆不变。</summary>
        public bool ClearExternalSubtitle(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return false;
            if (!_records.TryGetValue(filePath, out var record) ||
                string.IsNullOrWhiteSpace(record.ExternalSubtitlePath))
                return false;

            record.ExternalSubtitlePath = null;
            _dirty = true;
            return true;
        }

        /// <summary>只清掉播放进度，保留"最近播放"。</summary>
        public void ClearPositions()
        {
            foreach (var record in _records.Values)
            {
                record.PositionSeconds = 0;
                record.DurationSeconds = 0;
            }

            _dirty = true;
        }

        /// <summary>
        /// 清空"最近播放"与续播进度。
        /// <para>
        /// <b>但保留按文件记下的那些调整</b>（音画 / 字幕延迟、歌词偏移）：那些是用户一项项调出来的，
        /// 不是历史记录，跟着"最近播放"一起被清掉属于无声的数据丢失。
        /// 只为这类调整而建的空壳记录会保留（它们已经不会出现在最近播放里，见 <see cref="Recent"/>）。
        /// </para>
        /// </summary>
        public void Clear()
        {
            if (_records.Count == 0) return;

            var keep = new List<PlaybackRecord>();

            foreach (var record in _records.Values)
            {
                if (record.AudioDelayMilliseconds == 0 &&
                    record.SubtitleDelayMilliseconds == 0 &&
                    record.LyricsOffsetMilliseconds == 0 &&
                    record.AudioTrackId == null &&
                    record.SubtitleTrackId == null &&
                    record.Rate == null &&
                    record.ExternalSubtitlePath == null)
                {
                    continue;
                }

                record.PositionSeconds = 0;
                record.DurationSeconds = 0;
                record.LastPlayedUtc = default;

                keep.Add(record);
            }

            _records.Clear();

            foreach (var record in keep)
                _records[record.FilePath] = record;

            _dirty = true;
        }

        /// <summary>移除单条记录。</summary>
        public void Forget(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            if (!_records.Remove(filePath)) return;

            _dirty = true;
        }


        /// <summary>从磁盘读取历史；文件缺失或损坏时返回空历史。</summary>
        public static PlaybackHistory Load()
        {
            var history = new PlaybackHistory();

            var path = FilePath;
            if (!File.Exists(path)) return history;

            try
            {
                var json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json)) return history;

                var payload = JsonSerializer.Deserialize<List<PlaybackRecord>>(json);
                if (payload == null) return history;

                foreach (var record in payload)
                {
                    if (string.IsNullOrWhiteSpace(record.FilePath)) continue;
                    history._records[record.FilePath] = record;
                }
            }
            catch (Exception)
            {
                // 历史损坏就从空的开始，但先留一份备份并告诉用户，
                // 否则"续播位置全没了"这件事是完全无声的。
                history._records.Clear();

                var backup = SafeFile.TryBackupCorrupt(path);
                history.LoadWarning = backup == null
                    ? "播放历史已损坏，本次从空白开始（原文件无法备份）。"
                    : "播放历史已损坏，已备份为 " + Path.GetFileName(backup) + "，本次从空白开始。";
            }

            return history;
        }

        /// <summary>超出上限时淘汰最旧的记录。</summary>
        private void Prune()
        {
            if (_records.Count <= MaximumRecords) return;

            var stale = _records.Values
                .OrderByDescending(r => r.LastPlayedUtc)
                .Skip(MaximumRecords)
                .Select(r => r.FilePath)
                .ToList();

            foreach (var path in stale)
                _records.Remove(path);
        }
    }
}

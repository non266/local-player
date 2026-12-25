using System;
using System.Threading;
using System.Threading.Tasks;

namespace 播放器.Core
{
    /// <summary>某个文件上次用的那几样调整（延迟是毫秒；没有记录时都是"没调过"）。</summary>
    public readonly struct TrackAdjustments
    {
        public TrackAdjustments(
            long audioDelayMilliseconds,
            long subtitleDelayMilliseconds,
            long lyricsOffsetMilliseconds,
            ScreenRotation rotation = ScreenRotation.None,
            int? audioTrackId = null,
            int? subtitleTrackId = null,
            float? rate = null,
            string? externalSubtitlePath = null)
        {
            AudioDelayMilliseconds = audioDelayMilliseconds;
            SubtitleDelayMilliseconds = subtitleDelayMilliseconds;
            LyricsOffsetMilliseconds = lyricsOffsetMilliseconds;
            Rotation = rotation;
            AudioTrackId = audioTrackId;
            SubtitleTrackId = subtitleTrackId;
            Rate = rate;
            ExternalSubtitlePath = externalSubtitlePath;
        }

        /// <summary>音画延迟：正值 = 声音延后。</summary>
        public long AudioDelayMilliseconds { get; }

        /// <summary>字幕延迟：正值 = 字幕延后。</summary>
        public long SubtitleDelayMilliseconds { get; }

        /// <summary>歌词偏移：正值 = 歌词提前（和 LRC 的 <c>[offset:]</c> 同号）。</summary>
        public long LyricsOffsetMilliseconds { get; }

        /// <summary>画面旋转 / 翻转（按文件记住；<see cref="ScreenRotation.None"/> = 没转过）。</summary>
        public ScreenRotation Rotation { get; }

        /// <summary>上次选的音轨 id；<c>null</c> = 没记过。</summary>
        public int? AudioTrackId { get; }

        /// <summary>上次选的字幕轨 id；<c>null</c> = 没记过，<c>-1</c> = 特意关掉了字幕。</summary>
        public int? SubtitleTrackId { get; }

        /// <summary>上次明确设置的倍速；<c>null</c> = 跟随全局默认，<c>1.0</c> 是有效覆盖。</summary>
        public float? Rate { get; }

        /// <summary>上次成功加载的本地外挂字幕完整路径；<c>null</c> = 没有记忆。</summary>
        public string? ExternalSubtitlePath { get; }

        /// <summary>几样都是"没调过"。</summary>
        public bool IsEmpty =>
            AudioDelayMilliseconds == 0 &&
            SubtitleDelayMilliseconds == 0 &&
            LyricsOffsetMilliseconds == 0 &&
            Rotation == ScreenRotation.None &&
            AudioTrackId == null &&
            SubtitleTrackId == null &&
            Rate == null &&
            ExternalSubtitlePath == null;
    }

    /// <summary>
    /// 按文件记住的"调整"：音画延迟、字幕延迟、歌词偏移。
    /// <para>
    /// 它们和播放进度存在同一个 <c>history.json</c>（见 <see cref="PlaybackHistory"/>），
    /// 但<b>性质不一样</b>：进度是"看过哪儿"，每秒都在变、定期落盘就行；
    /// 调整是用户一项项调出来的，改一次就该立刻落地——用户可能马上切歌、马上关程序。
    /// 这个类就是那条规矩的唯一落点：所有"记住某个文件的调整"都从它走，
    /// 免得哪条链路漏了落盘（歌词偏移一开始就落盘，两个延迟却要等定时器）。
    /// </para>
    /// <para>
    /// 只管"记什么、什么时候落盘"，具体存储仍然是 <see cref="PlaybackHistory"/>，
    /// 文件格式不变。
    /// </para>
    /// </summary>
    public sealed class PerFileAdjustments
    {
        private readonly PlaybackHistory _history;

        public PerFileAdjustments(PlaybackHistory history) =>
            _history = history ?? throw new ArgumentNullException(nameof(history));

        /// <summary>
        /// 取某个文件上次用的几样调整。没记过、或者路径不可记（网络流 / 空路径）时都是"没调过"——
        /// 读不会凭空建记录，所以"最近播放"不会被读操作污染。
        /// </summary>
        public TrackAdjustments Get(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return default;

            _history.TryGetDelays(path, out var audio, out var subtitle);
            _history.TryGetLyricsOffset(path, out var offset);
            _history.TryGetRotation(path, out var rotation);
            _history.TryGetTracks(path, out var audioTrackId, out var subtitleTrackId);
            var hasRate = _history.TryGetRate(path, out var rate);
            _history.TryGetExternalSubtitle(path, out var externalSubtitlePath);

            return new TrackAdjustments(audio, subtitle, offset, rotation, audioTrackId, subtitleTrackId,
                hasRate ? rate : null, externalSubtitlePath);
        }

        /// <summary>记住这个文件的音画 / 字幕延迟，并立刻落盘（一次都不许丢，见 <see cref="SaveEagerly"/>）。</summary>
        public void RecordDelays(string? path, long audioDelayMilliseconds, long subtitleDelayMilliseconds)
        {
            if (string.IsNullOrWhiteSpace(path)) return;

            _history.RecordDelays(path, audioDelayMilliseconds, subtitleDelayMilliseconds);
            SaveEagerly();
        }

        /// <summary>记住这个文件的歌词偏移，并立刻落盘（一次都不许丢，见 <see cref="SaveEagerly"/>）。</summary>
        public void RecordLyricsOffset(string? path, long milliseconds)
        {
            if (string.IsNullOrWhiteSpace(path)) return;

            _history.RecordLyricsOffset(path, milliseconds);
            SaveEagerly();
        }

        /// <summary>
        /// 记住这个文件的画面旋转 / 翻转，并立刻落盘（转个画面是按文件记的，换片要能自己回来）。
        /// </summary>
        public void RecordRotation(string? path, ScreenRotation rotation)
        {
            if (string.IsNullOrWhiteSpace(path)) return;

            _history.RecordRotation(path, rotation);
            SaveEagerly();
        }

        /// <summary>
        /// 记住这个文件选的音轨 / 字幕轨（1.7.0 F3），并立刻落盘。
        /// <para>字幕传 <c>-1</c> 表示"用户特意关掉了字幕"——与"没记过"（<c>null</c>）是两件事。</para>
        /// </summary>
        public void RecordTracks(
            string? path,
            int? audioTrackId,
            int? subtitleTrackId,
            bool clearExternalSubtitle = false)
        {
            if (string.IsNullOrWhiteSpace(path)) return;

            _history.RecordTracks(path, audioTrackId, subtitleTrackId);
            if (clearExternalSubtitle) _history.ClearExternalSubtitle(path);
            SaveEagerly();
        }

        /// <summary>记下这个文件明确设置的倍速并立即落盘。</summary>
        public void RecordRate(string? path, float rate)
        {
            if (string.IsNullOrWhiteSpace(path)) return;

            _history.RecordRate(path, rate);
            SaveEagerly();
        }

        /// <summary>忘记这个文件的倍速覆盖；全局默认和其它记忆保持不变。</summary>
        public void ForgetRate(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;

            _history.ClearRate(path);
            SaveEagerly();
        }

        /// <summary>
        /// 记下这个文件成功加载的本地外挂字幕路径并立即落盘。内嵌字幕 id 保留为下次
        /// 外挂文件不在时的回退，不拿外挂字幕当次产生的易变轨道 id 覆盖它。
        /// </summary>
        public void RecordExternalSubtitle(string? path, string? subtitlePath)
        {
            if (string.IsNullOrWhiteSpace(path)) return;

            _history.RecordExternalSubtitle(path, subtitlePath);
            SaveEagerly();
        }

        /// <summary>只清这个文件的外挂字幕记忆，保留音轨与内嵌字幕记忆。</summary>
        public void ClearExternalSubtitle(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;

            _history.ClearExternalSubtitle(path);
            SaveEagerly();
        }

        /// <summary>
        /// "改一次就落盘"这条承诺的落实处。
        /// <para>
        /// 直接排一次后台写入；要是**已经有一次写入在飞**（<see cref="PlaybackHistory.SaveInBackground"/>
        /// 返回 <c>false</c>，改动只留在内存里），就在后台补一次——不能只等"下一次调用"：
        /// <b>关掉「记住播放进度」之后，按文件的调整只剩这一条落盘路径</b>
        /// （定时落盘与退出落盘都以那个开关为前提），而用户很可能调完就关程序。
        /// </para>
        /// <para>
        /// 补写用的是**这个实例**（也就是持有这次改动的那个）：历史是"一个实例一份内存副本、
        /// 共写同一个文件"，让写入任务自己复查 <c>_dirty</c> 而重写会把别的实例的旧快照冲出去。
        /// 补几次还排不上（比如磁盘卡住）就退回同步写一次——它会先等在飞那次落地。
        /// </para>
        /// </summary>
        private void SaveEagerly()
        {
            if (_history.SaveInBackground()) return;

            Task.Run(() =>
            {
                for (var attempt = 0; attempt < 20; attempt++)
                {
                    Thread.Sleep(50);

                    if (_history.SaveInBackground()) return;
                }

                _history.Save();
            });
        }
    }
}

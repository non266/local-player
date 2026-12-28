using System;
using System.IO;

namespace 播放器.Core
{
    /// <summary>
    /// 播放列表中的一项。时长在后台扫描到之前为未知。
    /// </summary>
    public sealed class PlaylistItem
    {
        private readonly string? _title;
        private readonly string? _artist;
        private readonly string? _metingLyricsUrl;
        private readonly string? _metingCoverUrl;

        public PlaylistItem(string filePath)
            : this(filePath, null, null, null, null)
        {
        }

        /// <summary>
        /// 带显示标题 / 歌手的条目（1.41.0，Meting 在线音乐用）。
        /// <para>
        /// 标题只用于显示与写 m3u，不改路径；本地文件仍传 <c>null</c>，保持"按文件名显示"的
        /// 老行为。1.54.0 起 m3u 同时写组合 <c>#EXTINF</c> 与可选的独立标题 / 歌手扩展行；
        /// 旧歌单只有组合标题时，重新载入后歌手仍为空。
        /// </para>
        /// <para>
        /// 1.42.0：Meting 结果可能自带 <c>lrc</c> / <c>pic</c> 代理地址。它们只活在
        /// 本次运行的内存条目里，不写 m3u；重新载入时仍可按播放地址重新推导 / 回退。
        /// </para>
        /// </summary>
        internal PlaylistItem(
            string filePath,
            string? title,
            string? artist,
            string? metingLyricsUrl = null,
            string? metingCoverUrl = null)
        {
            FilePath = filePath ?? throw new ArgumentNullException(nameof(filePath));

            _title = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
            _artist = string.IsNullOrWhiteSpace(artist) ? null : artist.Trim();
            _metingLyricsUrl = string.IsNullOrWhiteSpace(metingLyricsUrl) ? null : metingLyricsUrl.Trim();
            _metingCoverUrl = string.IsNullOrWhiteSpace(metingCoverUrl) ? null : metingCoverUrl.Trim();
        }

        /// <summary>本地绝对路径或网络流地址。</summary>
        public string FilePath { get; }

        /// <summary>显示标题（1.41.0 起网络条目可以自带）；本地文件为 <c>null</c>。</summary>
        public string? Title => _title;

        /// <summary>显示歌手（1.41.0 起网络条目可以自带）；未知时为 <c>null</c>。</summary>
        public string? Artist => _artist;

        /// <summary>Meting 结果自带的歌词代理地址（1.42.0）；只在本次运行内有效。</summary>
        internal string? MetingLyricsUrl => _metingLyricsUrl;

        /// <summary>Meting 结果自带的封面代理地址（1.42.0）；只在本次运行内有效。</summary>
        internal string? MetingCoverUrl => _metingCoverUrl;

        /// <summary>加入列表时的序号。排序之后仍然保留，用于"恢复原始顺序"。</summary>
        public int AddedOrder { get; set; }

        /// <summary>是否为网络流。</summary>
        public bool IsStream => MediaFormats.IsStreamUri(FilePath);

        /// <summary>
        /// 是否为光盘 / 设备位置（<c>dvdsimple:///L:</c> 这类 MRL）。
        /// <para>它既不是文件也不是网络流：不读标签、不扫时长、不记进度，但能播。</para>
        /// </summary>
        public bool IsDisc => MediaFormats.IsDiscLocation(FilePath);

        /// <summary>网络流或光盘：凡是"不是本地文件"的媒体。</summary>
        public bool IsLocation => IsStream || IsDisc;

        /// <summary>带扩展名的文件名。</summary>
        public string FileName
        {
            get
            {
                // 光盘没有文件名：按 MRL 反推一个能显示的名字（否则会得到 "L:"）
                if (IsDisc) return OpticalDisc.DescribeLocation(FilePath);
                if (IsStream) return FilePath;
                try
                {
                    return Path.GetFileName(FilePath);
                }
                catch (ArgumentException)
                {
                    return FilePath;
                }
            }
        }

        /// <summary>不带扩展名的文件名，作为列表中的显示标题。</summary>
        public string DisplayName
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(_title))
                {
                    return string.IsNullOrWhiteSpace(_artist)
                        ? _title!
                        : _title + " - " + _artist;
                }

                var name = FileName;
                var ext = Path.GetExtension(name);
                return string.IsNullOrEmpty(ext) ? name : name.Substring(0, name.Length - ext.Length);
            }
        }

        /// <summary>媒体时长；未知时为 <c>null</c>。</summary>
        public TimeSpan? Duration { get; set; }

        /// <summary>列表里显示的时长文本。</summary>
        public string DurationText =>
            Duration.HasValue ? TimeFormatter.Format(Duration.Value) : "--:--";

        /// <summary>该项是否已被标记为无法播放（文件缺失或解码失败）。</summary>
        public bool HasError { get; set; }

        /// <summary>无法播放的原因。</summary>
        public string? ErrorMessage { get; set; }

        /// <summary>
        /// 是否排在「下一首播放」队列里（列表标题前显示 <c>▶</c>）。
        /// <para>
        /// <b>不写 m3u / 设置</b>：那块标记跟着 <see cref="PlaybackQueue"/> 走，是本次运行的显示标记；
        /// 队列随会话快照 v3 恢复后由主窗体重新打上 <c>▶</c>，不是播放列表持久字段。
        /// </para>
        /// </summary>
        public bool Queued { get; set; }

        public override string ToString() => DisplayName;
    }
}

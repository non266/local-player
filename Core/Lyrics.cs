using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace 播放器.Core
{
    /// <summary>
    /// 增强 LRC 里的一个词/段：自带起止时间。
    /// <para>
    /// <see cref="Text"/> 拼起来就是所在行的可见文字（不含行内时间标签）。
    /// 起止时间都已应用 <c>[offset:]</c> 和整行平移，且 End 不小于 Start。
    /// </para>
    /// </summary>
    public sealed class LyricWord
    {
        public LyricWord(TimeSpan start, TimeSpan end, string text)
        {
            Start = start;
            End = end;
            Text = text;
        }

        public TimeSpan Start { get; }

        public TimeSpan End { get; }

        public string Text { get; }
    }

    /// <summary>一行歌词。</summary>
    public sealed class LyricLine
    {
        public LyricLine(TimeSpan time, string text, IReadOnlyList<LyricWord>? words = null)
        {
            Time = time;
            Text = text;
            Words = words ?? Array.Empty<LyricWord>();
        }

        /// <summary>这一行开始显示的时间点。</summary>
        public TimeSpan Time { get; }

        /// <summary>歌词正文。</summary>
        public string Text { get; }

        /// <summary>
        /// 增强 LRC 的逐词时间；标准 LRC / SYLT / 纯文本时为空。
        /// <para>第二行（译文或下一句）即使自带词时间，桌面歌词也只用当前主句这一份。</para>
        /// </summary>
        public IReadOnlyList<LyricWord> Words { get; }

        public override string ToString() => $"[{Time:hh\\:mm\\:ss\\.fff}] {Text}";
    }

    /// <summary>
    /// 一份歌词：可能带时间轴（LRC / SYLT），也可能是纯文本。
    /// <para>
    /// 纯文本歌词整段显示，不做高亮；带时间轴时按 <see cref="LineIndexAt"/> 定位当前行。
    /// </para>
    /// </summary>
    public sealed class LyricsDocument
    {
        /// <summary>时间戳：<c>[mm:ss.xx]</c>、<c>[mm:ss.xxx]</c>、<c>[hh:mm:ss.xx]</c> 都认。</summary>
        private static readonly Regex TimeTag = new(
            @"\[\s*(?:(\d{1,3}):)?(\d{1,2}):(\d{1,2})(?:[.:](\d{1,3}))?\s*\]",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>增强 LRC 的行内词/字时间：<c>&lt;mm:ss.xx&gt;</c>，格式与行首时间戳一致。</summary>
        private static readonly Regex InlineTimeTag = new(
            @"<\s*(?:(\d{1,3}):)?(\d{1,2}):(\d{1,2})(?:[.:](\d{1,3}))?\s*>",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>元数据标签：<c>[ti:歌名]</c>、<c>[offset:+500]</c> 之类。</summary>
        private static readonly Regex MetaTag = new(
            @"^\s*\[([a-zA-Z#]+)\s*:\s*([^\]]*)\]\s*$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>空歌词。</summary>
        public static LyricsDocument Empty { get; } = new(
            Array.Empty<LyricLine>(), string.Empty, TimeSpan.Zero, null, null, null, null, null);

        private readonly LyricLine[] _lines;

        private LyricsDocument(
            LyricLine[] lines,
            string plainText,
            TimeSpan offset,
            string? title,
            string? artist,
            string? album,
            string? createdBy,
            string? source)
        {
            _lines = lines;
            PlainText = plainText;
            Offset = offset;
            Title = title;
            Artist = artist;
            Album = album;
            CreatedBy = createdBy;
            Source = source;
        }

        /// <summary>按时间排序后的歌词行；纯文本歌词时为空。</summary>
        public IReadOnlyList<LyricLine> Lines => _lines;

        /// <summary>不带时间轴的歌词全文；带时间轴时为空。</summary>
        public string PlainText { get; }

        /// <summary>文件里声明的整体时间偏移（<c>[offset:]</c>），已经应用到各行时间上。</summary>
        public TimeSpan Offset { get; }

        /// <summary>LRC 头部信息。</summary>
        public string? Title { get; }

        public string? Artist { get; }

        public string? Album { get; }

        /// <summary>LRC 里的 <c>[by:]</c>，即歌词制作者。</summary>
        public string? CreatedBy { get; }

        /// <summary>歌词来源的说明文字，用于在界面上告诉用户这是哪儿来的。</summary>
        public string? Source { get; }

        /// <summary>是否带时间轴。</summary>
        public bool IsSynchronized => _lines.Length > 0;

        /// <summary>既没有时间轴也没有正文。</summary>
        public bool IsEmpty => _lines.Length == 0 && string.IsNullOrWhiteSpace(PlainText);

        /// <summary>
        /// 把解析结果重新写成一段 LRC 文本（带时间轴的那份；纯文本歌词原样返回）。
        /// <para>
        /// 1.20.0 的在线缓存用它落盘：时间轴已经应用过 <c>[offset:]</c>，这里写的是
        /// <b>生效之后</b>的时刻，再 <see cref="Parse"/> 回来时间轴完全一致
        /// （毫秒精度，逐行往返不丢）。
        /// </para>
        /// </summary>
        public string ToLrcText()
        {
            if (_lines.Length == 0) return PlainText;

            var builder = new StringBuilder();

            foreach (var line in _lines)
            {
                var time = line.Time < TimeSpan.Zero ? TimeSpan.Zero : line.Time;

                builder.Append('[');
                AppendClock(builder, time);
                builder.Append(']');

                if (line.Words.Count > 0)
                {
                    for (var i = 0; i < line.Words.Count; i++)
                    {
                        var word = line.Words[i];
                        builder.Append('<');
                        AppendClock(builder, word.Start < TimeSpan.Zero ? TimeSpan.Zero : word.Start);
                        builder.Append('>').Append(word.Text);

                        // 解析器默认拿下一段开始当本段结束。只有下一个标签能表达时原样延续；
                        // 中间段短于下一段开始（或最后一段是零时长）时，补一个结束标签，
                        // 否则缓存往返会把这段的结束时间改成下一段开始。
                        var end = word.End < word.Start ? word.Start : word.End;
                        var isLast = i == line.Words.Count - 1;

                        if (isLast || end < line.Words[i + 1].Start)
                        {
                            builder.Append('<');
                            AppendClock(builder, end < TimeSpan.Zero ? TimeSpan.Zero : end);
                            builder.Append('>');
                        }
                    }
                }
                else
                {
                    builder.Append(line.Text);
                }

                builder.Append('\n');
            }

            return builder.ToString();
        }

        /// <summary>
        /// 用合并后的带时间轴行构造文档（在线逐字歌词与行级歌词合并时用）。
        /// 元数据沿用 <paramref name="metadata"/>，正文一定带时间轴，所以 PlainText 为空。
        /// </summary>
        internal static LyricsDocument FromTimedLines(
            IEnumerable<LyricLine> lines, LyricsDocument metadata, string? source = null)
        {
            var array = lines.ToArray();
            if (array.Length == 0) return Empty;

            return new LyricsDocument(
                array,
                string.Empty,
                metadata.Offset,
                metadata.Title,
                metadata.Artist,
                metadata.Album,
                metadata.CreatedBy,
                source ?? metadata.Source);
        }

        /// <summary>写一个不带括号的时间值（<c>mm:ss.fff</c>，满一小时带小时段）。</summary>
        private static void AppendClock(StringBuilder builder, TimeSpan time)
        {
            if (time.TotalHours >= 1)
            {
                builder.Append((int)time.TotalHours).Append(':')
                    .Append(time.Minutes.ToString("00", CultureInfo.InvariantCulture)).Append(':');
            }
            else
            {
                builder.Append(((int)time.TotalMinutes).ToString("00", CultureInfo.InvariantCulture)).Append(':');
            }

            builder.Append(time.Seconds.ToString("00", CultureInfo.InvariantCulture)).Append('.')
                .Append(time.Milliseconds.ToString("000", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// 解析歌词文本。
        /// <para>
        /// 带时间戳的行按时间收集，不带时间戳的行在完全没有时间戳时当作纯文本歌词。
        /// <c>[offset:]</c> 的语义与常见 LRC 播放器一致：**正值表示歌词提前显示**，
        /// 所以最终时间是「时间戳 − offset」。
        /// </para>
        /// </summary>
        public static LyricsDocument Parse(string? text, string? source = null)
        {
            if (string.IsNullOrWhiteSpace(text)) return Empty;

            var entries = new List<EntryBuilder>();
            var plain = new List<string>();
            var offset = TimeSpan.Zero;

            string? title = null, artist = null, album = null, createdBy = null;

            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r').Trim();
                if (line.Length == 0)
                {
                    plain.Add(string.Empty);
                    continue;
                }

                // 一行可以挂多个时间戳，例如 [00:01.00][00:05.00]副歌
                var cursor = 0;
                var stamps = new List<TimeSpan>();

                while (true)
                {
                    while (cursor < line.Length && line[cursor] == ' ') cursor++;

                    var match = TimeTag.Match(line, cursor);
                    if (!match.Success || match.Index != cursor) break;

                    stamps.Add(ToTimeSpan(match));
                    cursor = match.Index + match.Length;
                }

                if (stamps.Count > 0)
                {
                    var content = line[cursor..].Trim();
                    var parsed = ParseInlineTiming(content, stamps[0]);

                    foreach (var stamp in stamps)
                    {
                        // 多个行首时间戳意味着同一段文字要重复出现；行内时间是绝对时刻，
                        // 没法同时属于两份不同位置的副本，所以只清理标签、不启用词时间。
                        entries.Add(new EntryBuilder(
                            stamp, parsed.Text, stamps.Count == 1 ? parsed.Words : null));
                    }

                    continue;
                }

                var meta = MetaTag.Match(line);
                if (meta.Success)
                {
                    var key = meta.Groups[1].Value.ToLowerInvariant();
                    var value = meta.Groups[2].Value.Trim();

                    switch (key)
                    {
                        case "offset":
                            if (int.TryParse(
                                    value.TrimStart('+'),
                                    NumberStyles.Integer,
                                    CultureInfo.InvariantCulture,
                                    out var milliseconds))
                                offset = TimeSpan.FromMilliseconds(milliseconds);
                            break;
                        case "ti":
                            title ??= value;
                            break;
                        case "ar":
                            artist ??= value;
                            break;
                        case "al":
                            album ??= value;
                            break;
                        case "by":
                            createdBy ??= value;
                            break;
                    }

                    continue;
                }

                plain.Add(line);
            }

            if (entries.Count == 0)
            {
                var body = string.Join("\n", plain).Trim();
                return body.Length == 0
                    ? Empty
                    : new LyricsDocument(Array.Empty<LyricLine>(), body, offset, title, artist, album, createdBy, source);
            }

            if (offset != TimeSpan.Zero)
            {
                for (var i = 0; i < entries.Count; i++)
                {
                    var time = entries[i].Time - offset;
                    if (time < TimeSpan.Zero) time = TimeSpan.Zero;
                    entries[i].Time = time;

                    if (entries[i].Words == null) continue;

                    foreach (var word in entries[i].Words!)
                    {
                        var start = word.Start - offset;
                        if (start < time) start = time;

                        word.Start = start;

                        if (word.ExplicitEnd is TimeSpan explicitEnd)
                        {
                            var end = explicitEnd - offset;
                            word.ExplicitEnd = end < start ? start : end;
                        }
                    }
                }
            }

            // OrderBy 是稳定排序，同一时间戳的多行不会被打乱
            var sorted = entries.OrderBy(e => e.Time).ToArray();
            var lines = new LyricLine[sorted.Length];

            for (var i = 0; i < sorted.Length; i++)
            {
                var entry = sorted[i];

                if (entry.Words == null || entry.Words.Count == 0)
                {
                    lines[i] = new LyricLine(entry.Time, entry.Text);
                    continue;
                }

                // “下一句”是下一组不同时间戳的开始；同一时间戳的译文不算。
                TimeSpan? nextLineTime = null;

                for (var j = i + 1; j < sorted.Length; j++)
                {
                    if (sorted[j].Time > entry.Time)
                    {
                        nextLineTime = sorted[j].Time;
                        break;
                    }
                }

                var words = new LyricWord[entry.Words.Count];

                for (var k = 0; k < entry.Words.Count; k++)
                {
                    var word = entry.Words[k];
                    TimeSpan? end = word.ExplicitEnd;

                    if (end == null)
                    {
                        if (k + 1 < entry.Words.Count) end = entry.Words[k + 1].Start;
                        else end = nextLineTime ?? word.Start;
                    }

                    var endValue = end.Value < word.Start ? word.Start : end.Value;
                    words[k] = new LyricWord(word.Start, endValue, word.Text);
                }

                lines[i] = new LyricLine(entry.Time, entry.Text, words);
            }

            return new LyricsDocument(lines, string.Empty, offset, title, artist, album, createdBy, source);
        }

        private sealed class EntryBuilder
        {
            public EntryBuilder(TimeSpan time, string text, List<WordBuilder>? words)
            {
                Time = time;
                Text = text;
                Words = words;
            }

            public TimeSpan Time { get; set; }

            public string Text { get; }

            public List<WordBuilder>? Words { get; }
        }

        private sealed class WordBuilder
        {
            public TimeSpan Start { get; set; }

            public TimeSpan? ExplicitEnd { get; set; }

            public string Text { get; set; } = string.Empty;
        }

        private sealed class InlineParse
        {
            public InlineParse(string text, List<WordBuilder>? words)
            {
                Text = text;
                Words = words;
            }

            public string Text { get; }

            public List<WordBuilder>? Words { get; }
        }

        /// <summary>
        /// 把一个带时间的行拆成“可见文字 + 词段时间”。
        /// <para>
        /// 只有合法行内时间标签才会被拿掉；其他尖括号原样保留。标签时间倒退或
        /// 一片文字都没有时仍返回清理后的文字，但不给词时间（退回整行口径）。
        /// </para>
        /// </summary>
        private static InlineParse ParseInlineTiming(string content, TimeSpan lineTime)
        {
            var matches = InlineTimeTag.Matches(content);
            if (matches.Count == 0) return new InlineParse(content, null);

            var raw = new StringBuilder();
            var segments = new List<(TimeSpan Start, string Text)>();

            // 第一个标签之前的文字按整行开始时间起算（有些文件不给第一个词单独打标签）。
            var prefix = content[..matches[0].Index];
            segments.Add((lineTime, prefix));
            raw.Append(prefix);

            var previousStamp = TimeSpan.MinValue;
            var descending = false;

            for (var i = 0; i < matches.Count; i++)
            {
                var stamp = ToTimeSpan(matches[i]);
                if (i > 0 && stamp < previousStamp) descending = true;
                previousStamp = stamp;

                var start = matches[i].Index + matches[i].Length;
                var end = i + 1 < matches.Count ? matches[i + 1].Index : content.Length;
                var text = content[start..end];

                segments.Add((stamp, text));
                raw.Append(text);
            }

            var visible = raw.ToString().Trim();
            if (visible.Length == 0) return new InlineParse(string.Empty, new List<WordBuilder>());
            if (descending) return new InlineParse(visible, null);

            // 去掉整体两端空白，但保留词与词之间的空格；按原串下标和双端裁剪对齐。
            var rawText = raw.ToString();
            var keepStart = 0;
            while (keepStart < rawText.Length && char.IsWhiteSpace(rawText[keepStart])) keepStart++;

            var keepEnd = rawText.Length;
            while (keepEnd > keepStart && char.IsWhiteSpace(rawText[keepEnd - 1])) keepEnd--;

            var words = new List<WordBuilder>();
            var offset = 0;

            for (var i = 0; i < segments.Count; i++)
            {
                var segmentStart = offset;
                var segmentEnd = segmentStart + segments[i].Text.Length;
                offset = segmentEnd;

                var from = Math.Max(segmentStart, keepStart);
                var to = Math.Min(segmentEnd, keepEnd);
                if (to <= from) continue;

                var start = segments[i].Start < lineTime ? lineTime : segments[i].Start;
                TimeSpan? explicitEnd = null;

                if (i + 1 < segments.Count)
                {
                    var next = segments[i + 1].Start < lineTime ? lineTime : segments[i + 1].Start;
                    explicitEnd = next < start ? start : next;
                }

                words.Add(new WordBuilder
                {
                    Start = start,
                    ExplicitEnd = explicitEnd,
                    Text = rawText.Substring(from, to - from)
                });
            }

            // 裁剪/贴齐行首之后仍必须单调；万一不成立，宁可整行近似也不画倒着走的效果。
            for (var i = 1; i < words.Count; i++)
            {
                if (words[i].Start < words[i - 1].Start) return new InlineParse(visible, null);
            }

            return new InlineParse(visible, words);
        }

        /// <summary>
        /// 返回一份"整行时间都平移过"的副本，用于歌词与声音对不上时的手动微调。
        /// <para>
        /// 参数与解析 <c>[offset:]</c> 时同号：<b>正值 = 歌词提前</b>（时间戳减掉偏移）。
        /// 提前到 0 之前的时间戳会被压到 0——和解析 <c>[offset:]</c> 时的处理一致：
        /// 让时间变成负数的话，界面上的时间码会显示成 <c>-00:00:00.5</c>，反而更费解。
        /// </para>
        /// <para>纯文本歌词没有时间轴，原样返回。</para>
        /// </summary>
        public LyricsDocument Shifted(TimeSpan offset)
        {
            if (offset == TimeSpan.Zero || _lines.Length == 0) return this;

            var shifted = new LyricLine[_lines.Length];

            for (var i = 0; i < _lines.Length; i++)
            {
                var time = _lines[i].Time - offset;
                if (time < TimeSpan.Zero) time = TimeSpan.Zero;

                var source = _lines[i].Words;
                LyricWord[]? words = null;

                if (source.Count > 0)
                {
                    words = new LyricWord[source.Count];

                    for (var k = 0; k < source.Count; k++)
                    {
                        var start = source[k].Start - offset;
                        if (start < time) start = time;

                        var end = source[k].End - offset;
                        if (end < start) end = start;

                        words[k] = new LyricWord(start, end, source[k].Text);
                    }
                }

                shifted[i] = new LyricLine(time, _lines[i].Text, words);
            }

            return new LyricsDocument(shifted, PlainText, Offset, Title, Artist, Album, CreatedBy, Source);
        }

        /// <summary>
        /// 返回给定播放位置应该高亮的那一行下标；位置在第一行之前时返回 <c>-1</c>。
        /// <para>
        /// <b>同一个时间戳上的多行算"同一句"</b>（双语 LRC 就是两行：原文 + 译文），
        /// 返回的是这一组里的<b>第一行</b>。以前返回的是最后一行，于是译文成了"当前句"、
        /// 原文永远是暗的，而译文那一行也永远显示不出"当前"的样子——
        /// 两行里总有一行轮不到（见 <see cref="CompanionOf"/>）。
        /// </para>
        /// </summary>
        public int LineIndexAt(TimeSpan position)
        {
            if (_lines.Length == 0) return -1;

            var low = 0;
            var high = _lines.Length - 1;
            var result = -1;

            while (low <= high)
            {
                var middle = (low + high) / 2;

                if (_lines[middle].Time <= position)
                {
                    result = middle;
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            // 退回这一组的第一行（同一时间戳的多行是同一句）
            while (result > 0 && _lines[result - 1].Time == _lines[result].Time) result--;

            return result;
        }

        /// <summary>
        /// 第 <paramref name="index"/> 行的"同时间戳下一行"——双语歌词里通常是**译文**；
        /// 没有（下一行是别的时间戳，或已经是最后一行）时返回 <c>null</c>。
        /// </summary>
        public LyricLine? CompanionOf(int index)
        {
            if (index < 0 || index + 1 >= _lines.Length) return null;

            return _lines[index + 1].Time == _lines[index].Time ? _lines[index + 1] : null;
        }

        /// <summary>
        /// 跳过同一时间戳上的所有行之后，"下一句"的下标；没有下一句时返回 <c>-1</c>。
        /// <para>桌面歌词的"第三行"要用它：不能把译文当成"下一句"。</para>
        /// </summary>
        public int NextGroupStart(int index)
        {
            if (index < 0) return -1;

            var time = _lines[index].Time;

            for (var i = index + 1; i < _lines.Length; i++)
            {
                if (_lines[i].Time > time) return i;
            }

            return -1;
        }

        /// <summary>
        /// 解析 <c>[mm:ss.xx]</c> 时间戳。
        /// <para>
        /// 必须显式用 <see cref="CultureInfo.InvariantCulture"/>：默认重载走当前区域设置，
        /// 而正则里的 <c>\d</c> 在 .NET 下会匹配非 ASCII 数字（例如阿拉伯-印度数字），
        /// 同一个歌词文件在不同区域设置下可能解析成功也可能直接抛异常。
        /// </para>
        /// </summary>
        private static TimeSpan ToTimeSpan(Match match)
        {
            var hours = match.Groups[1].Success
                ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)
                : 0;
            var minutes = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            var seconds = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);

            var milliseconds = 0;
            if (match.Groups[4].Success)
            {
                // 1 位是十分之一秒，2 位是百分之一秒，3 位是毫秒
                var fraction = match.Groups[4].Value;
                milliseconds = fraction.Length switch
                {
                    1 => int.Parse(fraction, CultureInfo.InvariantCulture) * 100,
                    2 => int.Parse(fraction, CultureInfo.InvariantCulture) * 10,
                    _ => int.Parse(fraction[..3], CultureInfo.InvariantCulture)
                };
            }

            return new TimeSpan(0, hours, minutes, seconds, milliseconds);
        }
    }

    /// <summary>
    /// 按优先级寻找歌词：同目录 .lrc → 内嵌歌词 → 同目录 .txt。
    /// <para>
    /// 同一批来源里，**带时间轴的优先于纯文本**——毕竟能高亮滚动体验更好；
    /// 同类之间再按上面的顺序取（外挂 .lrc 用户可以自己改，所以排在前面）。
    /// </para>
    /// </summary>
    public static class LyricsLoader
    {
        /// <summary>内嵌歌词在界面上的来源说明。</summary>
        public const string EmbeddedSource = "内嵌歌词";

        /// <summary>为指定媒体文件寻找歌词；找不到时返回 <see cref="LyricsDocument.Empty"/>。</summary>
        public static LyricsDocument Load(string mediaPath, MediaTags? tags)
        {
            var sidecar = TryLoadFile(FindSidecar(mediaPath, ".lrc", tags));
            var embedded = tags is { HasLyrics: true }
                ? LyricsDocument.Parse(tags.Lyrics, EmbeddedSource)
                : null;

            if (sidecar is { IsSynchronized: true }) return sidecar;
            if (embedded is { IsSynchronized: true }) return embedded;
            if (sidecar is { IsEmpty: false }) return sidecar;
            if (embedded is { IsEmpty: false }) return embedded;

            // 最后才看同名的 .txt——有些抓轨资源只附一个纯文本歌词
            return TryLoadFile(FindSidecar(mediaPath, ".txt", tags)) ?? LyricsDocument.Empty;
        }

        private static LyricsDocument? TryLoadFile(string? path)
        {
            if (path == null) return null;

            try
            {
                var text = LegacyText.DecodeFile(File.ReadAllBytes(path));
                var document = LyricsDocument.Parse(text, Path.GetFileName(path));
                return document.IsEmpty ? null : document;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// 找同名的外挂歌词：先试与媒体同名的文件，再试 <c>艺术家 - 曲名</c> 命名。
        /// </summary>
        private static string? FindSidecar(string mediaPath, string extension, MediaTags? tags)
        {
            var folder = Path.GetDirectoryName(mediaPath);
            if (string.IsNullOrEmpty(folder)) return null;

            var baseName = Path.GetFileNameWithoutExtension(mediaPath);

            var direct = Path.Combine(folder, baseName + extension);
            if (File.Exists(direct)) return direct;

            if (tags is { Artist.Length: > 0, Title.Length: > 0 })
            {
                var named = Path.Combine(folder, $"{tags.Artist} - {tags.Title}{extension}");
                if (File.Exists(named)) return named;
            }

            return null;
        }
    }
}

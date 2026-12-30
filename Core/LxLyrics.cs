using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace 播放器.Core
{
    /// <summary>
    /// LX Music 逐字歌词（LrcApi 的 <c>lxlyric</c> 字段）：
    /// <c>[mm:ss.xxx]&lt;行内偏移毫秒,时长毫秒&gt;歌词文字</c>。
    /// <para>
    /// 偏移以该行开始时间为 0；这里把它转成 1.55 已有的增强 LRC 词时间，
    /// 再与行级 LRC 合并。空 / 坏 / 没有词时间时原样退回行级歌词。
    /// </para>
    /// </summary>
    public static class LxLyrics
    {
        private static readonly Regex LineHead = new(
            @"^\s*\[\s*(?:(\d{1,3}):)?(\d{1,2}):(\d{1,2})(?:[.:](\d{1,3}))?\s*\]\s*(.*)$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly Regex WordTag = new(
            @"<\s*(-?\d+)\s*,\s*(-?\d+)\s*>",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        /// <summary>是否至少有一行带可用的逐字 / 逐词时间。</summary>
        public static bool HasWordTiming(string? lxLyrics)
        {
            var document = LyricsDocument.Parse(ConvertToEnhancedLrc(lxLyrics));
            return document.Lines.Any(line => line.Words.Count > 0);
        }

        /// <summary>
        /// 把 LX 逐字歌词写成增强 LRC 文本。每个词段同时写开始与结束标签，这样已有解析器
        /// 能保留显式时长；遇到时间倒退 / 重叠 / 坏数字的行只保留可见文字（不造词时间）。
        /// </summary>
        public static string ConvertToEnhancedLrc(string? lxLyrics)
        {
            if (string.IsNullOrWhiteSpace(lxLyrics)) return string.Empty;

            var output = new StringBuilder();

            foreach (var raw in lxLyrics.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                var line = raw.TrimEnd();
                if (line.Length == 0) continue;

                var head = LineHead.Match(line);
                if (!head.Success) continue;
                if (!TryParseClock(head, out var lineTime)) continue;

                var content = head.Groups[5].Value;
                if (string.IsNullOrWhiteSpace(content)) continue;

                var tags = WordTag.Matches(content);
                if (tags.Count == 0)
                {
                    AppendLineHead(output, lineTime);
                    output.Append(content.Trim()).Append('\n');
                    continue;
                }

                var prefix = content[..tags[0].Index];
                var body = new StringBuilder();
                var valid = true;
                var previousEnd = TimeSpan.Zero;
                var hasPrevious = false;

                for (var i = 0; i < tags.Count; i++)
                {
                    var match = tags[i];
                    if (!long.TryParse(match.Groups[1].Value, NumberStyles.Integer,
                            CultureInfo.InvariantCulture, out var offsetMs) ||
                        !long.TryParse(match.Groups[2].Value, NumberStyles.Integer,
                            CultureInfo.InvariantCulture, out var durationMs) ||
                        offsetMs < 0 || durationMs < 0)
                    {
                        valid = false;
                        break;
                    }

                    TimeSpan start, end;
                    try
                    {
                        start = lineTime + TimeSpan.FromMilliseconds(offsetMs);
                        end = start + TimeSpan.FromMilliseconds(durationMs);
                    }
                    catch (OverflowException)
                    {
                        valid = false;
                        break;
                    }

                    if (hasPrevious && start < previousEnd)
                    {
                        valid = false;
                        break;
                    }

                    var textStart = match.Index + match.Length;
                    var textEnd = i + 1 < tags.Count ? tags[i + 1].Index : content.Length;
                    var text = content[textStart..textEnd];

                    body.Append('<');
                    AppendClock(body, start);
                    body.Append('>').Append(text).Append('<');
                    AppendClock(body, end);
                    body.Append('>');

                    previousEnd = end;
                    hasPrevious = true;
                }

                if (valid)
                {
                    AppendLineHead(output, lineTime);
                    if (!string.IsNullOrWhiteSpace(prefix)) output.Append(prefix);
                    output.Append(body).Append('\n');
                }
                else
                {
                    var visible = StripWordTags(content).Trim();
                    if (visible.Length == 0) continue;

                    AppendLineHead(output, lineTime);
                    output.Append(visible).Append('\n');
                }
            }

            return output.ToString();
        }

        /// <summary>去掉逐字时间标签后的可见文字，供候选预览与「只有 lxlyric」的候选使用。</summary>
        public static string ToPlainText(string? lxLyrics)
        {
            if (string.IsNullOrWhiteSpace(lxLyrics)) return string.Empty;

            var lines = new List<string>();

            foreach (var raw in lxLyrics.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                var line = raw.TrimEnd();
                if (line.Length == 0) continue;

                var head = LineHead.Match(line);
                if (!head.Success)
                {
                    lines.Add(StripWordTags(line).Trim());
                    continue;
                }

                var visible = StripWordTags(head.Groups[5].Value).Trim();
                if (visible.Length > 0) lines.Add(visible);
            }

            return string.Join("\n", lines);
        }

        /// <summary>
        /// 把行级歌词与 LX 逐字歌词合成一个文档：
        /// 同一毫秒时间戳下逐字行优先，文字相同的行级主句去掉，译文等额外行保留在其后；
        /// 没有逐字覆盖的时间戳保持原样。时间戳不做模糊匹配。
        /// </summary>
        public static LyricsDocument Combine(string? lineLrc, string? lxLyrics, string? source = null)
        {
            var baseDoc = LyricsDocument.Parse(lineLrc, source);

            // 行级文本本身已经带词时间（例如增强 LRC 缓存）时不再混入第二个词时间来源。
            if (baseDoc.Lines.Any(line => line.Words.Count > 0)) return baseDoc;

            var enhanced = ConvertToEnhancedLrc(lxLyrics);
            if (enhanced.Length == 0) return baseDoc;

            var lxDoc = LyricsDocument.Parse(enhanced, source);
            if (baseDoc.Offset != TimeSpan.Zero) lxDoc = lxDoc.Shifted(baseDoc.Offset);

            var wordLines = lxDoc.Lines.Where(line => line.Words.Count > 0).ToList();

            if (wordLines.Count == 0)
            {
                // 纯行级歌词优先于没有逐字数据的 LX 行；只有完全没有行级歌词时才单独用 LX。
                return baseDoc.IsEmpty ? lxDoc : baseDoc;
            }

            if (!baseDoc.IsSynchronized)
            {
                // 行级歌词是纯文本或为空时，带时间的逐字版本更有用；文本仍以逐字版本为准。
                return lxDoc;
            }

            var wordsByTime = new Dictionary<TimeSpan, List<string>>();

            foreach (var line in wordLines)
            {
                if (!wordsByTime.TryGetValue(line.Time, out var texts))
                {
                    texts = new List<string>();
                    wordsByTime[line.Time] = texts;
                }

                texts.Add(NormalizeForCompare(line.Text));
            }

            var entries = new List<(LyricLine Line, int Kind, int Order)>();
            var order = 0;

            foreach (var line in wordLines)
                entries.Add((line, 0, order++));

            foreach (var line in baseDoc.Lines)
            {
                if (wordsByTime.TryGetValue(line.Time, out var texts) &&
                    texts.Contains(NormalizeForCompare(line.Text)))
                {
                    continue;
                }

                entries.Add((line, 1, order++));
            }

            var merged = entries
                .OrderBy(entry => entry.Line.Time)
                .ThenBy(entry => entry.Kind)
                .ThenBy(entry => entry.Order)
                .Select(entry => entry.Line)
                .ToArray();

            return LyricsDocument.FromTimedLines(merged, baseDoc, source ?? baseDoc.Source);
        }

        private static string NormalizeForCompare(string text)
        {
            var builder = new StringBuilder(text.Length);

            foreach (var ch in text)
            {
                if (!char.IsWhiteSpace(ch)) builder.Append(char.ToLowerInvariant(ch));
            }

            return builder.ToString();
        }

        private static string StripWordTags(string text) => WordTag.Replace(text, string.Empty);

        private static void AppendLineHead(StringBuilder builder, TimeSpan time)
        {
            builder.Append('[');
            AppendClock(builder, time);
            builder.Append(']');
        }

        private static void AppendClock(StringBuilder builder, TimeSpan time)
        {
            if (time < TimeSpan.Zero) time = TimeSpan.Zero;

            builder.Append(((int)time.TotalHours).ToString("00", CultureInfo.InvariantCulture))
                .Append(':')
                .Append(time.Minutes.ToString("00", CultureInfo.InvariantCulture))
                .Append(':')
                .Append(time.Seconds.ToString("00", CultureInfo.InvariantCulture))
                .Append('.')
                .Append(time.Milliseconds.ToString("000", CultureInfo.InvariantCulture));
        }

        private static bool TryParseClock(Match match, out TimeSpan time)
        {
            time = TimeSpan.Zero;

            var hours = 0;
            if (match.Groups[1].Success &&
                !int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out hours))
            {
                return false;
            }

            if (!int.TryParse(match.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out var minutes) ||
                !int.TryParse(match.Groups[3].Value, NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out var seconds))
            {
                return false;
            }

            var milliseconds = 0;
            if (match.Groups[4].Success)
            {
                var fraction = match.Groups[4].Value;
                milliseconds = fraction.Length switch
                {
                    1 => int.Parse(fraction, CultureInfo.InvariantCulture) * 100,
                    2 => int.Parse(fraction, CultureInfo.InvariantCulture) * 10,
                    _ => int.Parse(fraction[..3], CultureInfo.InvariantCulture)
                };
            }

            try
            {
                time = new TimeSpan(0, hours, minutes, seconds, milliseconds);
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                return false;
            }
        }
    }
}

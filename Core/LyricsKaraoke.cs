using System;

namespace 播放器.Core
{
    /// <summary>
    /// 桌面歌词卡拉 OK 扫色的纯时间计算：给定“现在放到哪”，返回主句已经唱到第几个字符。
    /// <para>
    /// 这里不依赖界面、计时器或引擎，方便单独验证。有增强 LRC 的词时间就按词算；
    /// 只有整行时间时，用本句开始到下一组开始做<b>整行近似</b>——不假装知道词的时间。
    /// </para>
    /// </summary>
    public static class LyricsKaraoke
    {
        /// <summary>
        /// 返回已唱进度：整数部分是完整唱完的字符数，小数部分是在下一个字符里的比例。
        /// <para>
        /// 返回 <c>null</c> 表示这一句现在不该扫色：没有带时间轴的歌词、位置还没到本句、
        /// 本句没有可见文字、或既没有词时间也没有下一组可作整行近似的边界。
        /// </para>
        /// </summary>
        public static double? FillAt(LyricsDocument? document, int lineIndex, TimeSpan position)
        {
            if (document == null || !document.IsSynchronized) return null;

            var lines = document.Lines;
            if (lineIndex < 0 || lineIndex >= lines.Count) return null;

            var line = lines[lineIndex];
            if (position < line.Time) return null;

            var length = line.Text.Length;
            if (length == 0) return null;

            if (line.Words.Count > 0)
            {
                double filled = 0;

                foreach (var word in line.Words)
                {
                    var wordLength = word.Text.Length;
                    if (wordLength == 0) continue;

                    if (position < word.Start) return Math.Min(length, filled);

                    var duration = word.End - word.Start;

                    // 没有结束时间信息的最后一段：到开始时间就算唱完，不编造时长。
                    if (duration <= TimeSpan.Zero || position >= word.End)
                    {
                        filled += wordLength;
                        continue;
                    }

                    var fraction = (position - word.Start).TotalMilliseconds / duration.TotalMilliseconds;
                    if (fraction < 0) fraction = 0;
                    if (fraction > 1) fraction = 1;

                    return Math.Min(length, filled + fraction * wordLength);
                }

                return Math.Min(length, filled);
            }

            var next = document.NextGroupStart(lineIndex);
            if (next < 0) return null;

            var end = lines[next].Time;
            var span = end - line.Time;
            if (span <= TimeSpan.Zero) return null;

            var progress = (position - line.Time).TotalMilliseconds / span.TotalMilliseconds;
            if (progress < 0) progress = 0;
            if (progress > 1) progress = 1;

            return progress * length;
        }
    }
}

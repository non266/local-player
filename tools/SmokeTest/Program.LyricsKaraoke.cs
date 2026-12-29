// 增强 LRC（词级时间）与卡拉 OK 纯时间模型。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckEnhancedLyricParsing()
        {
            // 行内时间、词间空格、末尾结束标签、下一句边界、最后一句不编造时长
            var document = LyricsDocument.Parse(
                "[00:01.00]<00:01.00>Hello <00:01.50>world<00:02.00>\n" +
                "[00:03.00]下一句\n" +
                "[00:05.00]<00:05.00>最后<00:05.50>一段\n",
                "enhanced.lrc");

            if (document.Lines.Count != 3 ||
                document.Lines[0].Text != "Hello world" ||
                document.Lines[0].Words.Count != 2)
            {
                Log(9, $"增强 LRC 解析不正确：行数 {document.Lines.Count}，首句「{document.Lines[0].Text}」，"
                        + $"词数 {document.Lines[0].Words.Count}");
                return false;
            }

            var first = document.Lines[0].Words;

            if (first[0].Text != "Hello " || first[0].Start != TimeSpan.FromSeconds(1) ||
                first[0].End != TimeSpan.FromSeconds(1.5) ||
                first[1].Text != "world" || first[1].Start != TimeSpan.FromSeconds(1.5) ||
                first[1].End != TimeSpan.FromSeconds(2) ||
                string.Concat(first.Select(w => w.Text)) != document.Lines[0].Text)
            {
                Log(9, "增强 LRC 的词时间或文字拼接不对（Hello / world）");
                return false;
            }

            if (document.Lines[1].Words.Count != 0)
            {
                Log(9, "标准 LRC 行不应带词时间");
                return false;
            }

            var last = document.Lines[2].Words;
            if (last.Count != 2 || last[1].Start != TimeSpan.FromMilliseconds(5500) ||
                last[1].End != last[1].Start)
            {
                Log(9, "最后一句的末词没有按“没有结束信息就到开始时间为止”处理");
                return false;
            }

            // 首个词没有标签：按行开始时间起算；末词结束时间取下一行
            var prefix = LyricsDocument.Parse(
                "[00:01.00]你好 <00:01.20>世界\n[00:02.00]下一句\n");
            var prefixWords = prefix.Lines[0].Words;

            if (prefix.Lines[0].Text != "你好 世界" || prefixWords.Count != 2 ||
                prefixWords[0].Start != TimeSpan.FromSeconds(1) ||
                prefixWords[0].End != TimeSpan.FromMilliseconds(1200) ||
                prefixWords[0].Text != "你好 " ||
                prefixWords[1].End != TimeSpan.FromSeconds(2))
            {
                Log(9, $"增强 LRC 首个无标签词 / 下一行结束边界不正确（{prefix.Lines[0].Text}）");
                return false;
            }

            // 中间空标签是前一个词的明确结束：甲在 1.3 结束，而不是等到乙的 1.6
            var marker = LyricsDocument.Parse(
                "[00:01.00]<00:01.00>甲<00:01.30><00:01.60>乙<00:02.00>\n");
            var markerWords = marker.Lines[0].Words;

            if (markerWords.Count != 2 || markerWords[0].End != TimeSpan.FromMilliseconds(1300) ||
                markerWords[1].Start != TimeSpan.FromMilliseconds(1600) ||
                markerWords[1].End != TimeSpan.FromSeconds(2))
            {
                Log(9, "增强 LRC 的中间空标签没有成为前一个词的结束边界");
                return false;
            }

            // 倒着走的时间：仍清理标签文字，但不启用词时间（后面退回整行近似）
            var descending = LyricsDocument.Parse(
                "[00:01.00]<00:02.00>甲<00:01.50>乙\n[00:03.00]后\n");
            if (descending.Lines[0].Text != "甲乙" || descending.Lines[0].Words.Count != 0 ||
                LyricsKaraoke.FillAt(descending, 0, TimeSpan.FromSeconds(2)) == null)
            {
                Log(9, "倒序的增强 LRC 时间没有降级成整行口径或没清掉标签");
                return false;
            }

            // 不合法的尖括号原样保留，合法标签能被清掉
            var malformed = LyricsDocument.Parse(
                "[00:01.00]<00:01.00>1 < 2 和 <不是时间> 完\n[00:03.00]后\n");
            if (malformed.Lines[0].Text != "1 < 2 和 <不是时间> 完" ||
                malformed.Lines[0].Words.Count != 1 ||
                malformed.Lines[0].Words[0].End != TimeSpan.FromSeconds(3))
            {
                Log(9, $"增强 LRC 对不合法尖括号太粗暴：文字「{malformed.Lines[0].Text}」");
                return false;
            }

            // 多个行首时间戳：两行都保留干净文字，但不启用词时间
            var repeated = LyricsDocument.Parse(
                "[00:01.00][00:05.00]<00:01.00>重复<00:02.00>\n");
            if (repeated.Lines.Count != 2 ||
                repeated.Lines.Any(l => l.Text != "重复" || l.Words.Count != 0))
            {
                Log(9, "多行首时间戳的增强 LRC 没有保留干净文字或误用了词时间");
                return false;
            }

            // 普通 LRC 里出现尖括号文字时不能被误伤
            var plainTag = LyricsDocument.Parse("[00:01.00]普通<不是时间>歌词\n[00:03.00]第二句\n");
            if (plainTag.Lines[0].Text != "普通<不是时间>歌词" || plainTag.Lines[0].Words.Count != 0)
            {
                Log(9, "普通 LRC 里的尖括号文字被误改");
                return false;
            }

            // [offset:] 同时平移到行时间和词时间
            var offset = LyricsDocument.Parse(
                "[offset:500]\n[00:01.00]<00:01.00>甲<00:01.60>乙<00:02.00>\n[00:03.00]后\n");
            var offsetWords = offset.Lines[0].Words;

            if (offset.Lines[0].Time != TimeSpan.FromMilliseconds(500) ||
                offset.Lines[1].Time != TimeSpan.FromMilliseconds(2500) ||
                offsetWords.Count != 2 ||
                offsetWords[0].Start != TimeSpan.FromMilliseconds(500) ||
                offsetWords[0].End != TimeSpan.FromMilliseconds(1100) ||
                offsetWords[1].Start != TimeSpan.FromMilliseconds(1100) ||
                offsetWords[1].End != TimeSpan.FromMilliseconds(1500))
            {
                Log(9, "增强 LRC 的 [offset:] 没有同时平移词时间");
                return false;
            }

            // 手动歌词偏移：整行和词一起平移，过低压到 0，且不早于所在行
            var shifted = document.Shifted(TimeSpan.FromMilliseconds(700));
            var shiftedWords = shifted.Lines[0].Words;
            if (shifted.Lines[0].Time != TimeSpan.FromMilliseconds(300) ||
                shiftedWords[0].Start != TimeSpan.FromMilliseconds(300) ||
                shiftedWords[0].End != TimeSpan.FromMilliseconds(800) ||
                shiftedWords[1].End != TimeSpan.FromMilliseconds(1300))
            {
                Log(9, "歌词偏移没有同时平移词时间");
                return false;
            }

            var clamped = document.Shifted(TimeSpan.FromSeconds(10));
            if (clamped.Lines.Any(l => l.Time < TimeSpan.Zero) ||
                clamped.Lines.SelectMany(l => l.Words).Any(w =>
                    w.Start < TimeSpan.Zero || w.End < w.Start))
            {
                Log(9, "歌词偏移压到 0 后出现了负时间或倒序词");
                return false;
            }

            // 写回缓存再读：时间、文字、词级时间都不能丢
            var roundTrip = LyricsDocument.Parse(document.ToLrcText(), "cache");
            if (!SameLyrics(document, roundTrip) || !document.ToLrcText().Contains("<00:01.000>"))
            {
                Log(9, "增强 LRC 写回再解析丢了文字或词时间");
                return false;
            }

            // ---- 纯扫色进度 ----
            var at = (double milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

            var quarter = LyricsKaraoke.FillAt(document, 0, at(1250));
            var middle = LyricsKaraoke.FillAt(document, 0, at(1500));
            var later = LyricsKaraoke.FillAt(document, 0, at(1750));
            var full = LyricsKaraoke.FillAt(document, 0, at(2000));

            if (LyricsKaraoke.FillAt(document, 0, at(999)) != null ||
                LyricsKaraoke.FillAt(document, 0, at(1000)) != 0 ||
                quarter == null || Math.Abs(quarter.Value - 3) > 0.0001 ||
                middle == null || Math.Abs(middle.Value - 6) > 0.0001 ||
                later == null || Math.Abs(later.Value - 8.5) > 0.0001 ||
                full == null || Math.Abs(full.Value - 11) > 0.0001)
            {
                Log(9, "逐词扫色进度不对（词前 / 词中 / 词间 / 词后）");
                return false;
            }

            var beforeInstant = LyricsKaraoke.FillAt(document, 2, at(5400));
            var instant = LyricsKaraoke.FillAt(document, 2, at(5500));

            if (beforeInstant == null || Math.Abs(beforeInstant.Value - 1.6) > 0.0001 ||
                instant == null || Math.Abs(instant.Value - 4) > 0.0001)
            {
                Log(9, "零时长词没有在开始时间整词唱完，或它前面的词进度不对");
                return false;
            }

            // 标准 LRC：本句开始 → 下一组开始的整行近似；最后一句没有下一组就不扫
            var plain = LyricsDocument.Parse(
                "[00:01.00]甲甲甲甲\n[00:01.00]译文\n[00:03.00]乙乙\n[00:05.00]丙丙\n");
            var half = LyricsKaraoke.FillAt(plain, 0, at(2000));
            var nextHalf = LyricsKaraoke.FillAt(plain, 2, at(4000));

            if (half == null || Math.Abs(half.Value - 2) > 0.0001 ||
                nextHalf == null || Math.Abs(nextHalf.Value - 1) > 0.0001 ||
                LyricsKaraoke.FillAt(plain, 3, at(5500)) != null)
            {
                Log(9, "整行近似：双语同时间戳下一组、半程进度或最后一句不扫的处理不对");
                return false;
            }

            if (LyricsKaraoke.FillAt(LyricsDocument.Empty, 0, at(1000)) != null ||
                LyricsKaraoke.FillAt(plain, 0, at(500)) != null ||
                LyricsKaraoke.FillAt(plain, -1, at(2000)) != null)
            {
                Log(9, "空歌词 / 未到本句 / 非法行下标不该有扫色进度");
                return false;
            }

            // ---- 颜色与外观规范化 ----
            if (DesktopLyricsColors.NormalizeRgb("#a1b2c3") != "#A1B2C3" ||
                DesktopLyricsColors.NormalizeRgb("bada55") != "#BADA55" ||
                DesktopLyricsColors.NormalizeRgb("red") != string.Empty ||
                DesktopLyricsColors.NormalizeRgb("#12345") != string.Empty ||
                DesktopLyricsColors.NormalizeRgb("#GGGGGG") != string.Empty ||
                DesktopLyricsColors.NormalizeRgb(null) != string.Empty ||
                DesktopLyricsColors.NormalizeNextColor("FOLLOW") != "follow" ||
                DesktopLyricsColors.NormalizeNextColor("bada55") != "#BADA55" ||
                DesktopLyricsColors.NormalizeNextColor("oops") != "follow" ||
                DesktopLyricsColors.NormalizeKaraokeColor("AUTO") != "auto" ||
                DesktopLyricsColors.NormalizeKaraokeColor("c0ffee") != "#C0FFEE" ||
                DesktopLyricsColors.NormalizeKaraokeColor("oops") != "auto")
            {
                Log(9, "自定义颜色的规范化或非法值回退不对");
                return false;
            }

            var accent = 0x0A84FF;
            foreach (var preset in DesktopLyricsColors.All)
            {
                var main = DesktopLyricsColors.PresetRgb(preset, accent);
                var highlight = DesktopLyricsColors.AutoHighlightRgb(main, accent);

                if (DesktopLyricsColors.RgbDistance(main, highlight) < 160)
                {
                    Log(9, $"自动已唱色与主句（{preset}）区分不够：{main:X6} → {highlight:X6}");
                    return false;
                }
            }

            if (DesktopLyricsColors.AutoHighlightRgb(0xFFFFFF, 0x0A84FF) != 0x0A84FF)
            {
                Log(9, "自动已唱色没有优先选与白字不同的主题强调色");
                return false;
            }

            var bad = new DesktopLyricsAppearance
            {
                FontSize = 999,
                Opacity = -3,
                Color = (DesktopLyricsColor)999,
                CustomColor = "oops",
                NextColor = "oops",
                NextFontPercent = 1,
                LineGap = 999,
                OutlineWidth = 0,
                PlateMode = "???",
                PlateOpacity = 1000,
                KaraokeColor = "oops"
            };
            bad.Normalize();

            if (bad.FontSize != DesktopLyricsDefaults.MaximumFontSize ||
                bad.Opacity != DesktopLyricsDefaults.MinimumOpacity ||
                bad.Color != DesktopLyricsColor.Theme ||
                bad.CustomColor.Length != 0 ||
                bad.NextColor != DesktopLyricsDefaults.FollowMainColor ||
                bad.NextFontPercent != DesktopLyricsDefaults.MinimumNextFontPercent ||
                bad.LineGap != DesktopLyricsDefaults.MaximumLineGap ||
                bad.OutlineWidth != DesktopLyricsDefaults.MinimumOutlineWidth ||
                bad.PlateMode != DesktopLyricsDefaults.PlateHover ||
                bad.PlateOpacity != DesktopLyricsDefaults.MaximumPlateOpacity ||
                !bad.Karaoke ||
                bad.KaraokeColor != DesktopLyricsDefaults.AutoKaraokeColor)
            {
                Log(9, "外观快照没有把坏值钳到合法范围或回退到正确默认");
                return false;
            }

            Log(9, "增强 LRC 与扫色模型正常：词时间与空格 / 结束标签 / 下一行边界、无标签词、"
                    + "倒序与非法标签降级、多行首时间戳、[offset:] 与手动偏移、写回往返、"
                    + "逐词进度与整行近似、最后一句不编造、颜色规范化与自动已唱色区分、坏外观值回退");
            return true;
        }

        private static bool SameLyrics(LyricsDocument first, LyricsDocument second)
        {
            if (first.Lines.Count != second.Lines.Count) return false;

            for (var i = 0; i < first.Lines.Count; i++)
            {
                var a = first.Lines[i];
                var b = second.Lines[i];

                if (a.Time != b.Time || a.Text != b.Text || a.Words.Count != b.Words.Count)
                    return false;

                for (var k = 0; k < a.Words.Count; k++)
                {
                    if (a.Words[k].Start != b.Words[k].Start ||
                        a.Words[k].End != b.Words[k].End ||
                        a.Words[k].Text != b.Words[k].Text)
                        return false;
                }
            }

            return true;
        }
    }
}

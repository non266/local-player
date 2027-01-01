using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace 播放器.Ui
{
    /// <summary>卡拉 OK 排版的最小可断单位；下标指向原始歌词里的 UTF-16 位置。</summary>
    internal sealed class KaraokeTextUnit
    {
        public KaraokeTextUnit(string text, int start, int end)
        {
            Text = text;
            Start = start;
            End = end;
        }

        public string Text { get; }

        public int Start { get; }

        public int End { get; }
    }

    /// <summary>
    /// 把歌词拆成字素簇与拉丁词 / 数字组的组合：中日韩文字与标点按字素簇可断，
    /// 连续拉丁字母 / 数字不拆，空白合成一组。超出宽度的单个词再退回字素簇。
    /// 这里只做分组，不负责量宽、折行或绘制。
    /// </summary>
    internal static class KaraokeTextUnits
    {
        private static bool IsWhitespaceCluster(string text) =>
            text.Length > 0 && char.IsWhiteSpace(text[0]);

        private static bool IsWordCluster(string text)
        {
            foreach (var ch in text)
            {
                if (char.IsLetterOrDigit(ch) && ch < '\u2E80') return true;
            }

            return false;
        }

        public static List<KaraokeTextUnit> Build(
            string text,
            Func<string, float> measureWidth,
            float maximum)
        {
            var clusters = new List<KaraokeTextUnit>();
            var enumerator = StringInfo.GetTextElementEnumerator(text);

            while (enumerator.MoveNext())
            {
                var element = (string)enumerator.Current;
                clusters.Add(new KaraokeTextUnit(element, enumerator.ElementIndex, enumerator.ElementIndex + element.Length));
            }

            var groups = new List<KaraokeTextUnit>();

            for (var i = 0; i < clusters.Count;)
            {
                var first = clusters[i];

                if (IsWhitespaceCluster(first.Text))
                {
                    var builder = new StringBuilder();
                    var end = first.End;

                    while (i < clusters.Count && IsWhitespaceCluster(clusters[i].Text))
                    {
                        builder.Append(clusters[i].Text);
                        end = clusters[i].End;
                        i++;
                    }

                    groups.Add(new KaraokeTextUnit(builder.ToString(), first.Start, end));
                    continue;
                }

                if (IsWordCluster(first.Text))
                {
                    var builder = new StringBuilder();
                    var end = first.End;

                    while (i < clusters.Count && IsWordCluster(clusters[i].Text))
                    {
                        builder.Append(clusters[i].Text);
                        end = clusters[i].End;
                        i++;
                    }

                    groups.Add(new KaraokeTextUnit(builder.ToString(), first.Start, end));
                    continue;
                }

                groups.Add(first);
                i++;
            }

            var units = new List<KaraokeTextUnit>();

            foreach (var group in groups)
            {
                if (!IsWhitespaceCluster(group.Text) &&
                    measureWidth(group.Text) > maximum &&
                    group.Text.Length > 1)
                {
                    var inner = StringInfo.GetTextElementEnumerator(group.Text);

                    while (inner.MoveNext())
                    {
                        var element = (string)inner.Current;
                        units.Add(new KaraokeTextUnit(
                            element, group.Start + inner.ElementIndex, group.Start + inner.ElementIndex + element.Length));
                    }

                    continue;
                }

                units.Add(group);
            }

            return units;
        }

        public static bool IsWhitespace(KaraokeTextUnit unit) => IsWhitespaceCluster(unit.Text);
    }
}

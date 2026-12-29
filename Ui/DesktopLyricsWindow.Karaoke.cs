using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using 播放器.Core;

// 卡拉 OK 扫色：活动主句按字素簇 / 词边界折行，静态层缓存，逐帧只画已唱覆盖。

namespace 播放器.Ui
{
    internal sealed partial class DesktopLyricsWindow
    {
        /// <summary>当前主句在文档里的下标；无时间轴 / 未播放时为 -1。</summary>
        private int _currentLineIndex = -1;

        /// <summary>卡拉 OK 开启时主句自己排出的视觉行；关闭时为 null（走原有整段绘制）。</summary>
        private List<KaraokeRow>? _mainRows;

        private double _karaokeFill;
        private bool _karaokeActive;

        /// <summary>完整静态画面（底、描边、未唱文字、第二行、控制条）的缓存。</summary>
        private Bitmap? _staticFrame;

        /// <summary>当前句是否真的有一段可播放的扫色（供主窗体决定是否开帧计时器）。</summary>
        internal bool HasActiveKaraokeFrame => _karaoke && _karaokeActive && _mainRows != null;

        /// <summary>冒烟测试：完整静态画面重建了几次（逐帧刷新不应增加它）。</summary>
        internal int StaticFrameBuildCountForTest { get; private set; }

        internal bool KaraokeActiveForTest => _karaokeActive;

        internal int KaraokeRowCountForTest => _mainRows?.Count ?? 0;

        /// <summary>冒烟测试：主句每一视觉行覆盖的可见文字字符区间（UTF-16 下标）。</summary>
        internal IReadOnlyList<(int Start, int End)> KaraokeRowRangesForTest
        {
            get
            {
                var ranges = new List<(int Start, int End)>();
                if (_mainRows != null)
                {
                    foreach (var row in _mainRows) ranges.Add((row.Start, row.End));
                }

                return ranges;
            }
        }

        private sealed class KaraokeRow
        {
            public KaraokeRow(string text, float width, float height, int start, int end)
            {
                Text = text;
                Width = width;
                Height = height;
                Start = start;
                End = end;
            }

            public string Text { get; }

            public float Width { get; }

            public float Height { get; }

            /// <summary>在本句可见文字里的 UTF-16 起止下标。</summary>
            public int Start { get; }

            public int End { get; }
        }

        private sealed class KaraokeUnit
        {
            public KaraokeUnit(string text, int start, int end)
            {
                Text = text;
                Start = start;
                End = end;
            }

            public string Text { get; }

            public int Start { get; }

            public int End { get; }
        }

        /// <summary>量一段不换行的自然宽度 / 行高；与真正绘制共用同一套字体和排版参数。</summary>
        private SizeF MeasureNatural(string text, Font font) =>
            text.Length == 0 ? SizeF.Empty : Measure(text, font, 1_000_000);

        private static bool IsWhitespaceCluster(string text) =>
            text.Length > 0 && char.IsWhiteSpace(text[0]);

        /// <summary>
        /// 拉丁字母 / 数字这一类的单词不拆；中日韩文字与标点每个字素簇都可以断行。
        /// </summary>
        private static bool IsWordCluster(string text)
        {
            foreach (var ch in text)
            {
                if (char.IsLetterOrDigit(ch) && ch < '\u2E80') return true;
            }

            return false;
        }

        private List<KaraokeUnit> BuildKaraokeUnits(string text, Font font, int maximum)
        {
            var clusters = new List<KaraokeUnit>();
            var enumerator = StringInfo.GetTextElementEnumerator(text);

            while (enumerator.MoveNext())
            {
                var element = (string)enumerator.Current;
                clusters.Add(new KaraokeUnit(element, enumerator.ElementIndex, enumerator.ElementIndex + element.Length));
            }

            var groups = new List<KaraokeUnit>();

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

                    groups.Add(new KaraokeUnit(builder.ToString(), first.Start, end));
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

                    groups.Add(new KaraokeUnit(builder.ToString(), first.Start, end));
                    continue;
                }

                groups.Add(first);
                i++;
            }

            // 一个特别长的单词比整行还宽时，允许退到字素簇逐个折行，别让它撑出屏幕。
            var units = new List<KaraokeUnit>();

            foreach (var group in groups)
            {
                if (!IsWhitespaceCluster(group.Text) &&
                    MeasureNatural(group.Text, font).Width > maximum &&
                    group.Text.Length > 1)
                {
                    var inner = StringInfo.GetTextElementEnumerator(group.Text);

                    while (inner.MoveNext())
                    {
                        var element = (string)inner.Current;
                        units.Add(new KaraokeUnit(
                            element, group.Start + inner.ElementIndex, group.Start + inner.ElementIndex + element.Length));
                    }

                    continue;
                }

                units.Add(group);
            }

            return units;
        }

        /// <summary>把主句排成视觉行；宽度上限 = 现有最大内容宽度，换行时丢弃行首空白。</summary>
        private List<KaraokeRow> BuildKaraokeRows(string text, Font font, int maximum)
        {
            var rows = new List<KaraokeRow>();
            if (text.Length == 0) return rows;

            var rowText = string.Empty;
            var rowStart = -1;
            var rowEnd = -1;

            void Flush()
            {
                if (rowText.Length == 0) return;

                var size = MeasureNatural(rowText, font);
                rows.Add(new KaraokeRow(rowText, size.Width, size.Height, rowStart, rowEnd));
                rowText = string.Empty;
                rowStart = rowEnd = -1;
            }

            foreach (var unit in BuildKaraokeUnits(text, font, maximum))
            {
                if (rowText.Length == 0)
                {
                    if (IsWhitespaceCluster(unit.Text)) continue;
                    rowText = unit.Text;
                    rowStart = unit.Start;
                    rowEnd = unit.End;
                    continue;
                }

                var candidate = rowText + unit.Text;

                if (MeasureNatural(candidate, font).Width > maximum)
                {
                    Flush();
                    if (IsWhitespaceCluster(unit.Text)) continue;
                    rowText = unit.Text;
                    rowStart = unit.Start;
                    rowEnd = unit.End;
                    continue;
                }

                rowText = candidate;
                rowEnd = unit.End;
            }

            Flush();
            return rows;
        }

        /// <summary>主句每行的总高度（供 ApplyContent 算窗口尺寸）。</summary>
        private float MeasureKaraokeRows(List<KaraokeRow> rows, out float width)
        {
            width = 0;
            var height = 0f;

            foreach (var row in rows)
            {
                width = Math.Max(width, row.Width);
                height += row.Height;
            }

            return height;
        }

        /// <summary>
        /// 重新算当前句有没有可画的扫色。位置 / 文本 / 设置没变时调用方不会重建静态层。
        /// </summary>
        private bool PrepareKaraoke()
        {
            _karaokeFill = 0;
            _karaokeActive = false;

            if (!_karaoke || _mainRows == null || _currentLineIndex < 0 ||
                !_document.IsSynchronized)
                return false;

            var fill = LyricsKaraoke.FillAt(_document, _currentLineIndex, _position);
            if (fill == null) return false;

            _karaokeFill = fill.Value;
            _karaokeActive = true;
            return true;
        }

        /// <summary>按行画主句的描边 + 未唱颜色（与旧路径同一套颜色 / 描边规则）。</summary>
        private void DrawOutlinedRows(Graphics g, List<KaraokeRow> rows, float left, float top, float boxWidth)
        {
            var rowTop = top;

            foreach (var row in rows)
            {
                DrawOutlined(
                    g, row.Text, MainFont,
                    new RectangleF(left, rowTop, boxWidth, row.Height + Slice), MainColor);
                rowTop += row.Height;
            }
        }

        /// <summary>该行已经唱到的水平位置（相对行文字左边缘；按字素簇，不拆代理对）。</summary>
        private float MeasureRowPrefix(KaraokeRow row, double localCharacters)
        {
            if (localCharacters <= 0) return 0;

            var text = row.Text;
            var enumerator = StringInfo.GetTextElementEnumerator(text);
            var width = 0f;

            while (enumerator.MoveNext())
            {
                var element = (string)enumerator.Current;
                var start = enumerator.ElementIndex;
                var end = start + element.Length;

                if (localCharacters >= end)
                {
                    width = MeasureNatural(text.Substring(0, end), MainFont).Width;
                    continue;
                }

                if (localCharacters > start)
                {
                    var before = MeasureNatural(text.Substring(0, start), MainFont).Width;
                    var after = MeasureNatural(text.Substring(0, end), MainFont).Width;
                    var fraction = (localCharacters - start) / (end - start);
                    return before + (float)fraction * (after - before);
                }

                break;
            }

            return width;
        }

        /// <summary>
        /// 只画已唱覆盖：静态层里已有完整主色文字和描边，这里把已唱范围裁出来用已唱色
        /// 重画同一行。裁切是对同一份排版做水平裁切，所以不会拆散字形或丢掉字距。
        /// </summary>
        private void DrawKaraokeOverlay(Graphics g)
        {
            if (!_karaokeActive || _mainRows == null) return;

            var width = Math.Max(1, ClientSize.Width);
            var height = Math.Max(1, ClientSize.Height);
            var left = (float)PaddingX;
            var boxWidth = Math.Max(1f, width - PaddingX * 2f);
            var rowTop = (float)PaddingY;

            using var brush = new SolidBrush(_karaokeColor);

            foreach (var row in _mainRows)
            {
                if (_karaokeFill <= row.Start) break;

                var rowHeight = row.Height + Slice;
                var right = left + boxWidth;

                if (_karaokeFill < row.End)
                    right = left + (boxWidth - row.Width) / 2f + MeasureRowPrefix(row, _karaokeFill - row.Start);

                var clipWidth = right - left;

                if (clipWidth > 0.01f)
                {
                    var state = g.Save();

                    try
                    {
                        g.SetClip(new RectangleF(left, rowTop, clipWidth, height - rowTop), CombineMode.Intersect);
                        g.DrawString(
                            row.Text, MainFont, brush,
                            new RectangleF(left, rowTop, boxWidth, rowHeight), _format);
                    }
                    finally
                    {
                        g.Restore(state);
                    }
                }

                rowTop += row.Height;
            }
        }

        /// <summary>静态画面画好后保存一份；每帧先复制它，再只重画扫色覆盖。</summary>
        private void CacheStaticFrame(Bitmap surface)
        {
            StaticFrameBuildCountForTest++;
            _staticFrame?.Dispose();
            _staticFrame = surface.Clone(
                new Rectangle(0, 0, surface.Width, surface.Height), PixelFormat.Format32bppArgb);
        }

        /// <summary>同一句内位置推进：进度变了才复制静态层、画覆盖、推送。</summary>
        private void UpdateKaraokeFrame()
        {
            if (!_karaoke || _mainRows == null || _currentLineIndex < 0 ||
                !_document.IsSynchronized)
                return;

            var fill = LyricsKaraoke.FillAt(_document, _currentLineIndex, _position);
            var active = fill.HasValue;

            if (active != _karaokeActive)
            {
                // 激活状态变化（例如歌词重新载入）没有文本变化也会发生：退回整帧重建最稳。
                Render();
                return;
            }

            if (!active || Math.Abs(fill!.Value - _karaokeFill) < 0.0001) return;
            if (_surface == null || _staticFrame == null) return;

            _karaokeFill = fill.Value;

            using (var g = Graphics.FromImage(_surface))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImageUnscaled(_staticFrame, 0, 0);
                g.CompositingMode = CompositingMode.SourceOver;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                DrawKaraokeOverlay(g);
            }

            Push();
        }

        private void DisposeKaraokeCaches()
        {
            _staticFrame?.Dispose();
            _staticFrame = null;
            _mainRows = null;
        }
    }
}

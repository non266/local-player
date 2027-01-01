using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

namespace 播放器.Ui
{
    internal sealed partial class LyricsView
    {
        private const TextFormatFlags RowFlags =
            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.Left;

        private sealed class LyricsRow
        {
            public string Text = string.Empty;
            public int Start;
            public int End;
            public int Top;
            public int Height;
            public float WidthRegular;
            public float WidthActive;
        }

        private Size MeasureNatural(string text, Font font) =>
            string.IsNullOrEmpty(text)
                ? Size.Empty
                : TextRenderer.MeasureText(
                    text, font, new Size(1_000_000, 1_000_000), RowFlags);

        private List<LyricsRow> BuildRows(string text, int maximum)
        {
            var rows = new List<LyricsRow>();
            if (text.Length == 0) return rows;

            var activeFont = ActiveFont;
            var rowText = string.Empty;
            var rowStart = -1;
            var rowEnd = -1;
            var top = 0;

            void Flush()
            {
                if (rowText.Length == 0) return;

                var regular = MeasureNatural(rowText, Font);
                var active = MeasureNatural(rowText, activeFont);
                var height = Math.Max(1, Math.Max(regular.Height, active.Height));

                rows.Add(new LyricsRow
                {
                    Text = rowText,
                    Start = rowStart,
                    End = rowEnd,
                    Top = top,
                    Height = height,
                    WidthRegular = regular.Width,
                    WidthActive = active.Width
                });

                top += height;
                rowText = string.Empty;
                rowStart = rowEnd = -1;
            }

            foreach (var unit in KaraokeTextUnits.Build(
                         text, value => MeasureNatural(value, activeFont).Width, maximum))
            {
                if (rowText.Length == 0)
                {
                    if (KaraokeTextUnits.IsWhitespace(unit)) continue;
                    rowText = unit.Text;
                    rowStart = unit.Start;
                    rowEnd = unit.End;
                    continue;
                }

                var candidate = rowText + unit.Text;

                if (MeasureNatural(candidate, activeFont).Width > maximum)
                {
                    Flush();
                    if (KaraokeTextUnits.IsWhitespace(unit)) continue;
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

        private static float RowWidth(LyricsRow row, bool active) =>
            active ? row.WidthActive : row.WidthRegular;

        private void DrawRow(
            Graphics g,
            LyricsRow row,
            Font font,
            bool activeMetrics,
            int width,
            int y,
            Color color)
        {
            var rowWidth = Math.Max(1f, RowWidth(row, activeMetrics));
            var left = Padding.Left + (width - rowWidth) / 2f;

            TextRenderer.DrawText(
                g,
                row.Text,
                font,
                new Rectangle(
                    (int)Math.Floor(left),
                    y,
                    Math.Max(1, (int)Math.Ceiling(rowWidth) + 1),
                    row.Height),
                color,
                RowFlags);
        }

        private float MeasureRowPrefix(LyricsRow row, double localCharacters)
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
                    width = MeasureNatural(text.Substring(0, end), ActiveFont).Width;
                    continue;
                }

                if (localCharacters > start)
                {
                    var before = MeasureNatural(text.Substring(0, start), ActiveFont).Width;
                    var after = MeasureNatural(text.Substring(0, end), ActiveFont).Width;
                    var fraction = (localCharacters - start) / (end - start);
                    return before + (float)fraction * (after - before);
                }

                break;
            }

            return width;
        }

        private void DrawKaraokeOverlay(Graphics g, LyricsRow row, int width, int y, double fill)
        {
            if (fill <= row.Start) return;

            var rowWidth = Math.Max(1f, row.WidthActive);
            var left = Padding.Left + (width - rowWidth) / 2f;
            var right = left + rowWidth;

            if (fill < row.End)
                right = left + MeasureRowPrefix(row, fill - row.Start);

            var clipWidth = right - left;
            if (clipWidth <= 0.01f) return;

            TextRenderer.DrawText(
                g,
                row.Text,
                ActiveFont,
                new Rectangle(
                    (int)Math.Floor(left),
                    y,
                    Math.Max(1, (int)Math.Ceiling(clipWidth)),
                    row.Height),
                _sungColor,
                RowFlags);
        }

        private void DrawSynchronizedKaraoke(Graphics g)
        {
            var lines = _document.Lines;
            var width = Math.Max(1, _layoutWidth);

            for (var i = 0; i < _boxes.Count; i++)
            {
                var box = _boxes[i];
                var y = box.Top - _scroll;

                if (y > ClientSize.Height || y + box.Height < 0) continue;
                if (box.Index >= lines.Count || box.Rows == null || box.Rows.Count == 0) continue;

                var isActive = IsActiveLine(i);
                var isHover = i == _hoverIndex;
                var rect = new Rectangle(Padding.Left, (int)Math.Round(y), width, box.Height);

                if (isActive)
                {
                    var highlight = new RectangleF(rect.X + 2, rect.Y + 1, rect.Width - 4, rect.Height - 2);
                    using var brush = new SolidBrush(_activeBackColor);
                    using var path = GdiHelpers.RoundedRect(highlight, 6f * DpiScale);
                    g.FillPath(brush, path);
                }

                var color = isActive ? _activeColor : isHover ? _hoverColor : _idleColor;
                var font = isActive ? ActiveFont : Font;
                var activeMetrics = isActive;

                foreach (var row in box.Rows)
                {
                    DrawRow(g, row, font, activeMetrics, width, rect.Y + row.Top, color);
                }

                if (ShouldSweepLine(i) && _karaokeFill is double fill)
                {
                    foreach (var row in box.Rows)
                    {
                        if (fill <= row.Start) break;
                        DrawKaraokeOverlay(g, row, width, rect.Y + row.Top, fill);
                    }
                }
            }
        }

        internal int? SidebarLyricsSweptIndexForTest =>
            _karaokeEnabled && _karaokeFill != null && _activeIndex >= 0 ? _activeIndex : null;

        private bool ShouldSweepLine(int i) =>
            _karaokeEnabled && _karaokeFill != null && i == _activeIndex;

        internal IReadOnlyList<int> SidebarLyricsSweptIndexesForTest
        {
            get
            {
                var result = new List<int>();
                for (var i = 0; i < _boxes.Count; i++)
                {
                    if (ShouldSweepLine(i)) result.Add(_boxes[i].Index);
                }

                return result;
            }
        }

        internal float SidebarLyricsFontSizeForTest => Font.Size;

        internal IReadOnlyList<(int Start, int End)> SidebarLyricsActiveRowRangesForTest
        {
            get
            {
                EnsureLayout();
                var result = new List<(int Start, int End)>();

                foreach (var box in _boxes)
                {
                    if (box.Index != _activeIndex || box.Rows == null) continue;
                    foreach (var row in box.Rows) result.Add((row.Start, row.End));
                    break;
                }

                return result;
            }
        }
    }
}

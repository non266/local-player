using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 桌面歌词的外观面板：文字、颜色、底板、行距 / 描边 / 第二行比例，以及卡拉 OK 扫色。
    /// <para>
    /// 所见即所得：调每一项时通过回调把一份新的外观快照推给主窗体，屏幕上真正的歌词窗口
    /// 就是预览；这里的预览板只是缩小版参考。拖动过程中不改设置，所以取消只需让主窗体
    /// 按已保存的设置重推一次，不存在“回滚漏了某个字段”。
    /// </para>
    /// </summary>
    internal sealed class DesktopLyricsAppearanceDialog : Form
    {
        private const int DesignWidth = 560;
        private const int DesignHeight = 660;
        private const int ContentHeightDesign = 608;

        private const int RowLeft = 16;
        private const int CaptionWidth = 110;
        private const int ControlLeft = 130;
        private const int SliderWidth = 290;
        private const int ValueLeft = 430;

        private readonly Action<DesktopLyricsAppearance> _onChanged;
        private readonly string? _fontFamily;
        private readonly ThemePalette _palette;
        private DesktopLyricsAppearance _appearance;

        private readonly Panel _scroll = new Panel();
        private readonly Panel _preview = new Panel();

        private readonly FlatSlider _sizeSlider = new FlatSlider();
        private readonly FlatSlider _opacitySlider = new FlatSlider();
        private readonly FlatSlider _nextPercentSlider = new FlatSlider();
        private readonly FlatSlider _gapSlider = new FlatSlider();
        private readonly FlatSlider _outlineSlider = new FlatSlider();
        private readonly FlatSlider _plateOpacitySlider = new FlatSlider();

        private readonly Label _sizeValue = new Label();
        private readonly Label _opacityValue = new Label();
        private readonly Label _nextPercentValue = new Label();
        private readonly Label _gapValue = new Label();
        private readonly Label _outlineValue = new Label();
        private readonly Label _plateOpacityValue = new Label();

        private readonly ComboBox _mainPreset = new ComboBox();
        private readonly ComboBox _nextPreset = new ComboBox();
        private readonly ComboBox _karaokePreset = new ComboBox();

        private readonly Button _mainPick = new Button();
        private readonly Button _nextPick = new Button();
        private readonly Button _karaokePick = new Button();

        private readonly Label _mainNow = new Label();
        private readonly Label _nextNow = new Label();
        private readonly Label _karaokeNow = new Label();

        private readonly CheckBox _karaokeCheck = new CheckBox();
        private readonly CheckBox _plateCheck = new CheckBox();

        private readonly Button _resetButton = new Button();
        private readonly Button _okButton = new Button();
        private readonly Button _cancelButton = new Button();

        private readonly List<(Control Control, Rectangle DesignBounds)> _contentLayout =
            new List<(Control, Rectangle)>();

        private readonly List<(Control Control, Rectangle DesignBounds)> _bottomLayout =
            new List<(Control, Rectangle)>();

        private readonly DesktopLyricsColor[] _otherColors;

        private Font? _previewFont;
        private float _previewFontSize;
        private Font? _previewSecondFont;
        private float _previewSecondFontSize;

        private bool _loading;

        internal DesktopLyricsAppearanceDialog(
            DesktopLyricsAppearance appearance,
            string? fontFamily,
            ThemePalette palette,
            Action<DesktopLyricsAppearance> onChanged)
        {
            _appearance = appearance.Clone();
            _appearance.Normalize();
            _fontFamily = fontFamily;
            _palette = palette;
            _onChanged = onChanged;

            // 第二行 / 已唱颜色的预设里没有“跟随主题”：主题色会随主题变，
            // 这里选的是固定的不透明颜色；要跟主题就用“跟随主句”或“自动”。
            var others = new List<DesktopLyricsColor>();
            foreach (var color in DesktopLyricsColors.All)
            {
                if (color != DesktopLyricsColor.Theme) others.Add(color);
            }

            _otherColors = others.ToArray();

            Text = "桌面歌词外观";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            BuildLayout();
            ApplyDpiLayout();
            ApplyPalette(palette);

            RefreshControls();
        }

        public static bool Show(
            IWin32Window owner,
            ThemePalette palette,
            DesktopLyricsAppearance appearance,
            string? fontFamily,
            Action<DesktopLyricsAppearance> onChanged)
        {
            using var dialog = new DesktopLyricsAppearanceDialog(
                appearance, fontFamily, palette, onChanged);

            return dialog.ShowDialog(owner) == DialogResult.OK;
        }

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        // ---- 布局 -------------------------------------------------------------

        private void BuildLayout()
        {
            _scroll.AutoScroll = true;
            _scroll.TabStop = false;
            Controls.Add(_scroll);

            var top = 14;

            BuildSliderRow(top, "字号", _sizeSlider, _sizeValue,
                DesktopLyricsDefaults.MinimumFontSize, DesktopLyricsDefaults.MaximumFontSize,
                DesktopLyricsDefaults.FontSizeStep, "磅");
            top += 40;

            BuildSliderRow(top, "浓度", _opacitySlider, _opacityValue,
                DesktopLyricsDefaults.MinimumOpacity, DesktopLyricsDefaults.MaximumOpacity,
                DesktopLyricsDefaults.OpacityStep, "%");
            top += 40;

            BuildSliderRow(top, "第二行比例", _nextPercentSlider, _nextPercentValue,
                DesktopLyricsDefaults.MinimumNextFontPercent, DesktopLyricsDefaults.MaximumNextFontPercent,
                DesktopLyricsDefaults.NextFontPercentStep, "%");
            top += 40;

            BuildSliderRow(top, "行距", _gapSlider, _gapValue,
                DesktopLyricsDefaults.MinimumLineGap, DesktopLyricsDefaults.MaximumLineGap,
                1, "px");
            top += 40;

            BuildSliderRow(top, "描边粗细", _outlineSlider, _outlineValue,
                DesktopLyricsDefaults.MinimumOutlineWidth, DesktopLyricsDefaults.MaximumOutlineWidth,
                1, "px");
            top += 40;

            BuildSliderRow(top, "底板浓度", _plateOpacitySlider, _plateOpacityValue,
                DesktopLyricsDefaults.MinimumPlateOpacity, DesktopLyricsDefaults.MaximumPlateOpacity,
                DesktopLyricsDefaults.PlateOpacityStep, "%");
            top += 40;

            // 颜色：主句（预设 / 自定义）、第二行（跟随主句 / 预设 / 自定义）、已唱（自动 / 预设 / 自定义）
            BuildColorRow(top, "主句颜色", _mainPreset, _mainNow, _mainPick, OnMainPresetChanged, PickMainColor);
            top += 36;

            BuildColorRow(top, "第二行颜色", _nextPreset, _nextNow, _nextPick, OnNextPresetChanged, PickNextColor);
            top += 36;

            BuildColorRow(top, "已唱颜色", _karaokePreset, _karaokeNow, _karaokePick,
                OnKaraokePresetChanged, PickKaraokeColor);
            top += 42;

            _karaokeCheck.Text = "卡拉 OK 染色（逐字优先）";
            _karaokeCheck.FlatStyle = FlatStyle.Flat;
            _karaokeCheck.CheckedChanged += (s, e) => OnKaraokeCheckedChanged();
            PlaceContent(_karaokeCheck, RowLeft, top, 280, 24);

            _plateCheck.Text = "始终显示底板（锁定时保留）";
            _plateCheck.FlatStyle = FlatStyle.Flat;
            _plateCheck.CheckedChanged += (s, e) => OnPlateCheckedChanged();
            PlaceContent(_plateCheck, 300, top, 226, 24);

            top += 30;

            var previewHint = new Label
            {
                Text = "预览（屏幕上的真实歌词窗口会实时跟着变）",
                TextAlign = ContentAlignment.MiddleLeft
            };
            PlaceContent(previewHint, RowLeft, top, 510, 20);
            top += 24;

            _preview.BorderStyle = BorderStyle.FixedSingle;
            _preview.Paint += (s, e) => DrawPreview(e.Graphics);
            PlaceContent(_preview, RowLeft, top, 510, 100);

            // 按钮留着给键盘 / 高 DPI 用；放在滚动面板之外，内容再长也不会把“确定”滚走。
            PlaceBottom(_resetButton, 16, ContentHeightDesign + 11, 100, 30);
            _resetButton.Text = "恢复默认";
            _resetButton.Click += (s, e) => ResetToDefaults();

            PlaceBottom(_okButton, 350, ContentHeightDesign + 11, 90, 30);
            _okButton.Text = "确定";
            _okButton.DialogResult = DialogResult.OK;

            PlaceBottom(_cancelButton, 452, ContentHeightDesign + 11, 90, 30);
            _cancelButton.Text = "取消";
            _cancelButton.DialogResult = DialogResult.Cancel;

            AcceptButton = _okButton;
            CancelButton = _cancelButton;
        }

        private void BuildSliderRow(
            int top, string caption, FlatSlider slider, Label valueLabel,
            int minimum, int maximum, int step, string unit)
        {
            var name = new Label
            {
                Text = caption,
                TextAlign = ContentAlignment.MiddleLeft
            };
            PlaceContent(name, RowLeft, top + 7, CaptionWidth, 20);

            slider.Minimum = minimum;
            slider.Maximum = maximum;
            slider.KeyboardEnabled = true;
            slider.KeyboardStep = step;
            slider.AccessibleName = caption;
            slider.AccessibleDescription = $"范围 {minimum} 到 {maximum}，用方向键调整";
            slider.Scroll += (s, e) => OnSliderChanged();
            PlaceContent(slider, ControlLeft, top, SliderWidth, 30);

            valueLabel.TextAlign = ContentAlignment.MiddleRight;
            valueLabel.Tag = unit;
            PlaceContent(valueLabel, ValueLeft, top + 7, 96, 20);
        }

        private void BuildColorRow(
            int top, string caption, ComboBox preset, Label now, Button pick,
            EventHandler presetChanged, Action pickAction)
        {
            var name = new Label
            {
                Text = caption,
                TextAlign = ContentAlignment.MiddleLeft
            };
            PlaceContent(name, RowLeft, top + 4, CaptionWidth, 20);

            preset.DropDownStyle = ComboBoxStyle.DropDownList;
            preset.FlatStyle = FlatStyle.Flat;
            preset.AccessibleName = caption;
            preset.SelectedIndexChanged += presetChanged;
            PlaceContent(preset, ControlLeft, top, 190, 26);

            now.TextAlign = ContentAlignment.MiddleLeft;
            now.AutoEllipsis = true;
            PlaceContent(now, 326, top + 4, 100, 20);

            pick.Text = "自定义…";
            pick.Click += (s, e) => pickAction();
            PlaceContent(pick, 432, top, 94, 26);
        }

        private void PlaceContent(Control control, int x, int y, int width, int height)
        {
            var design = new Rectangle(x, y, width, height);
            _contentLayout.Add((control, design));
            control.Bounds = design;
            _scroll.Controls.Add(control);
        }

        private void PlaceBottom(Control control, int x, int y, int width, int height)
        {
            var design = new Rectangle(x, y, width, height);
            _bottomLayout.Add((control, design));
            control.Bounds = design;
            Controls.Add(control);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyDpiLayout();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            ApplyDpiLayout();
        }

        private void ApplyDpiLayout()
        {
            var width = Scaled(DesignWidth);
            _scroll.Bounds = new Rectangle(0, 0, width, Scaled(ContentHeightDesign));

            var contentBottom = 0;

            foreach (var (control, design) in _contentLayout)
            {
                control.Bounds = new Rectangle(
                    Scaled(design.X), Scaled(design.Y),
                    Math.Max(1, Scaled(design.Width)), Math.Max(1, Scaled(design.Height)));
                contentBottom = Math.Max(contentBottom, control.Bottom);
            }

            _scroll.AutoScrollMinSize = new Size(0, contentBottom + Scaled(10));

            foreach (var (control, design) in _bottomLayout)
            {
                control.Bounds = new Rectangle(
                    Scaled(design.X), Scaled(design.Y),
                    Math.Max(1, Scaled(design.Width)), Math.Max(1, Scaled(design.Height)));
            }

            ClientSize = new Size(width, Scaled(DesignHeight));
        }

        // ---- 快照与控件同步 ---------------------------------------------------

        internal void OnSliderChanged()
        {
            if (_loading) return;

            _appearance.FontSize = _sizeSlider.Value;
            _appearance.Opacity = _opacitySlider.Value;
            _appearance.NextFontPercent = _nextPercentSlider.Value;
            _appearance.LineGap = _gapSlider.Value;
            _appearance.OutlineWidth = _outlineSlider.Value;
            _appearance.PlateOpacity = _plateOpacitySlider.Value;

            RefreshControls();
            Publish();
        }

        private void OnMainPresetChanged(object? sender, EventArgs e)
        {
            if (_loading || _mainPreset.SelectedIndex < 0) return;

            _appearance.Color = DesktopLyricsColors.All[_mainPreset.SelectedIndex];
            _appearance.CustomColor = string.Empty;
            RefreshControls();
            Publish();
        }

        private void OnNextPresetChanged(object? sender, EventArgs e)
        {
            if (_loading || _nextPreset.SelectedIndex < 0) return;

            _appearance.NextColor = _nextPreset.SelectedIndex == 0
                ? DesktopLyricsDefaults.FollowMainColor
                : RgbText(_otherColors[_nextPreset.SelectedIndex - 1]);

            RefreshControls();
            Publish();
        }

        private void OnKaraokePresetChanged(object? sender, EventArgs e)
        {
            if (_loading || _karaokePreset.SelectedIndex < 0) return;

            _appearance.KaraokeColor = _karaokePreset.SelectedIndex == 0
                ? DesktopLyricsDefaults.AutoKaraokeColor
                : RgbText(_otherColors[_karaokePreset.SelectedIndex - 1]);

            RefreshControls();
            Publish();
        }

        private void OnKaraokeCheckedChanged()
        {
            if (_loading) return;

            _appearance.Karaoke = _karaokeCheck.Checked;
            RefreshControls();
            Publish();
        }

        private void OnPlateCheckedChanged()
        {
            if (_loading) return;

            _appearance.PlateMode = _plateCheck.Checked
                ? DesktopLyricsDefaults.PlateAlways
                : DesktopLyricsDefaults.PlateHover;
            RefreshControls();
            Publish();
        }

        private void PickMainColor()
        {
            var color = PickColor(CurrentMainColor());
            if (color == null) return;

            ApplyCustomMainColor(color.Value);
        }

        private void PickNextColor()
        {
            var color = PickColor(CurrentNextColor());
            if (color == null) return;

            ApplyCustomNextColor(color.Value);
        }

        private void PickKaraokeColor()
        {
            var color = PickColor(CurrentKaraokeColor());
            if (color == null) return;

            ApplyCustomKaraokeColor(color.Value);
        }

        private Color? PickColor(Color initial)
        {
            using var dialog = new ColorDialog
            {
                Color = initial,
                FullOpen = true,
                AnyColor = true
            };

            return dialog.ShowDialog(this) == DialogResult.OK ? dialog.Color : null;
        }

        internal void ApplyCustomMainColor(Color color)
        {
            _appearance.CustomColor = RgbText(color);
            RefreshControls();
            Publish();
        }

        internal void ApplyCustomNextColor(Color color)
        {
            _appearance.NextColor = RgbText(color);
            RefreshControls();
            Publish();
        }

        internal void ApplyCustomKaraokeColor(Color color)
        {
            _appearance.KaraokeColor = RgbText(color);
            RefreshControls();
            Publish();
        }

        private static string RgbText(DesktopLyricsColor color) =>
            $"#{DesktopLyricsColors.PresetRgb(color, 0):X6}";

        private static string RgbText(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

        private int IndexOfPreset(DesktopLyricsColor color)
        {
            for (var i = 0; i < DesktopLyricsColors.All.Count; i++)
            {
                if (DesktopLyricsColors.All[i] == color) return i;
            }

            return -1;
        }

        private int IndexOfOtherRgb(string rgb)
        {
            for (var i = 0; i < _otherColors.Length; i++)
            {
                if (string.Equals(
                        DesktopLyricsColors.NormalizeRgb(rgb), RgbText(_otherColors[i]),
                        StringComparison.OrdinalIgnoreCase))
                    return i + 1;
            }

            return -1;
        }

        private void RefreshControls()
        {
            _loading = true;
            try
            {
                _sizeSlider.Value = _appearance.FontSize;
                _opacitySlider.Value = _appearance.Opacity;
                _nextPercentSlider.Value = _appearance.NextFontPercent;
                _gapSlider.Value = _appearance.LineGap;
                _outlineSlider.Value = _appearance.OutlineWidth;
                _plateOpacitySlider.Value = _appearance.PlateOpacity;

                if (_mainPreset.Items.Count == 0)
                {
                    foreach (var color in DesktopLyricsColors.All) _mainPreset.Items.Add(DesktopLyricsColors.DisplayName(color));

                    _nextPreset.Items.Add("跟随主句");
                    _karaokePreset.Items.Add("自动");
                    foreach (var color in _otherColors)
                    {
                        _nextPreset.Items.Add(DesktopLyricsColors.DisplayName(color));
                        _karaokePreset.Items.Add(DesktopLyricsColors.DisplayName(color));
                    }
                }

                _sizeValue.Text = _appearance.FontSize + " 磅";
                _opacityValue.Text = _appearance.Opacity + "%";
                _nextPercentValue.Text = _appearance.NextFontPercent + "%";
                _gapValue.Text = _appearance.LineGap + " px";
                _outlineValue.Text = _appearance.OutlineWidth + " px";
                _plateOpacityValue.Text = _appearance.PlateOpacity + "%";

                _mainPreset.SelectedIndex = _appearance.CustomColor.Length == 0
                    ? IndexOfPreset(_appearance.Color)
                    : -1;
                _nextPreset.SelectedIndex = _appearance.NextColor == DesktopLyricsDefaults.FollowMainColor
                    ? 0
                    : IndexOfOtherRgb(_appearance.NextColor);
                _karaokePreset.SelectedIndex = _appearance.KaraokeColor == DesktopLyricsDefaults.AutoKaraokeColor
                    ? 0
                    : IndexOfOtherRgb(_appearance.KaraokeColor);

                _mainNow.Text = _appearance.CustomColor.Length > 0
                    ? "自定义 " + _appearance.CustomColor
                    : DesktopLyricsColors.DisplayName(_appearance.Color);
                _nextNow.Text = _appearance.NextColor == DesktopLyricsDefaults.FollowMainColor
                    ? "跟随主句"
                    : _appearance.NextColor;
                _karaokeNow.Text = _appearance.KaraokeColor == DesktopLyricsDefaults.AutoKaraokeColor
                    ? "自动"
                    : _appearance.KaraokeColor;

                _karaokeCheck.Checked = _appearance.Karaoke;
                _plateCheck.Checked = _appearance.PlateMode == DesktopLyricsDefaults.PlateAlways;

                RebuildPreviewFonts();
                _preview.Invalidate();
            }
            finally
            {
                _loading = false;
            }
        }

        private void Publish()
        {
            _onChanged(_appearance.Clone());
        }

        internal void ResetToDefaults()
        {
            _appearance = new DesktopLyricsAppearance();
            _appearance.Normalize();
            RefreshControls();
            Publish();
        }

        // ---- 当前解析出来的颜色（给取色对话框做初值） -----------------------------

        private int ThemeRgb => ((_palette.Accent.R << 16) | (_palette.Accent.G << 8) | _palette.Accent.B) & 0xFFFFFF;

        private int CurrentMainRgb =>
            DesktopLyricsColors.ParseRgb(_appearance.CustomColor)
            ?? DesktopLyricsColors.PresetRgb(_appearance.Color, ThemeRgb);

        private int CurrentNextRgb =>
            _appearance.NextColor == DesktopLyricsDefaults.FollowMainColor
                ? CurrentMainRgb
                : DesktopLyricsColors.ParseRgb(_appearance.NextColor) ?? CurrentMainRgb;

        private int CurrentKaraokeRgb =>
            DesktopLyricsColors.ParseRgb(_appearance.KaraokeColor)
            ?? DesktopLyricsColors.AutoHighlightRgb(CurrentMainRgb, ThemeRgb);

        private Color CurrentMainColor() => FromRgb(CurrentMainRgb);

        private Color CurrentNextColor() => FromRgb(CurrentNextRgb);

        private Color CurrentKaraokeColor() => FromRgb(CurrentKaraokeRgb);

        private static Color FromRgb(int rgb) =>
            Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

        // ---- 预览 -------------------------------------------------------------

        private Font RebuildMainPreviewFont()
        {
            var size = Math.Clamp(_appearance.FontSize * 0.45f, 10f, 24f);

            if (_previewFont != null && Math.Abs(_previewFontSize - size) < 0.01f) return _previewFont;

            _previewFont?.Dispose();
            _previewFont = UiFonts.Resolve(_fontFamily, size, FontStyle.Bold);
            _previewFontSize = size;
            return _previewFont;
        }

        private Font RebuildSecondPreviewFont()
        {
            var size = Math.Clamp(
                _appearance.FontSize * 0.45f * _appearance.NextFontPercent / 100f, 6f, 24f);

            if (_previewSecondFont != null && Math.Abs(_previewSecondFontSize - size) < 0.01f)
                return _previewSecondFont;

            _previewSecondFont?.Dispose();
            _previewSecondFont = UiFonts.Resolve(_fontFamily, size, FontStyle.Regular);
            _previewSecondFontSize = size;
            return _previewSecondFont;
        }

        private void RebuildPreviewFonts()
        {
            RebuildMainPreviewFont();
            RebuildSecondPreviewFont();
        }

        private void DrawPreview(Graphics g)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var width = Math.Max(1, _preview.ClientSize.Width);
            var height = Math.Max(1, _preview.ClientSize.Height);

            g.Clear(_preview.BackColor);

            // 底板：选“始终”时预览里也一直有；否则用悬停时的那一块演示。
            var plateAlpha = (int)Math.Round(_appearance.PlateOpacity * 255 / 100.0);
            if (_appearance.PlateMode == DesktopLyricsDefaults.PlateAlways && plateAlpha > 0)
            {
                using var path = GdiHelpers.RoundedRect(
                    new RectangleF(1, 1, width - 2, height - 2), Scaled(6));
                using var brush = new SolidBrush(Color.FromArgb(plateAlpha, 0x12, 0x12, 0x18));
                g.FillPath(brush, path);
            }

            var format = (StringFormat)StringFormat.GenericTypographic.Clone();
            format.Alignment = StringAlignment.Center;
            format.LineAlignment = StringAlignment.Near;
            format.FormatFlags &= ~StringFormatFlags.LineLimit;

            try
            {
                var mainFont = RebuildMainPreviewFont();
                var secondFont = RebuildSecondPreviewFont();
                var mainText = "歌词示例 Lyrics 123";
                var secondText = "第二行预览 Next line";

                var mainWidth = g.MeasureString(mainText, mainFont, new PointF(0, 0), format).Width;
                var secondWidth = g.MeasureString(secondText, secondFont, new PointF(0, 0), format).Width;
                var mainRect = new RectangleF(4, 6, width - 8, mainFont.GetHeight(g) + 4);
                var secondRect = new RectangleF(
                    4, mainRect.Bottom + Math.Min(12, 4 + _appearance.LineGap), width - 8,
                    secondFont.GetHeight(g) + 4);

                var mainColor = CurrentMainColor();
                var secondColor = FromRgb(CurrentNextRgb);
                var karaokeColor = CurrentKaraokeColor();
                var outline = Color.FromArgb(190, 0, 0, 0);
                var radius = Math.Clamp(_appearance.OutlineWidth, 1, 4);

                DrawPreviewOutline(g, format, mainText, mainFont, mainRect, outline, radius);
                DrawPreviewOutline(g, format, secondText, secondFont, secondRect, outline, radius);

                using (var brush = new SolidBrush(mainColor))
                    g.DrawString(mainText, mainFont, brush, mainRect, format);

                using (var brush = new SolidBrush(secondColor))
                    g.DrawString(secondText, secondFont, brush, secondRect, format);

                // 用半行演示扫色：已唱部分是强调色，唱到哪儿看真正的歌词窗口。
                var state = g.Save();
                try
                {
                    var clipWidth = mainWidth * 0.45f;
                    g.SetClip(
                        new RectangleF(mainRect.Left + (mainRect.Width - mainWidth) / 2f, mainRect.Top,
                            Math.Max(0, clipWidth), mainRect.Height),
                        CombineMode.Intersect);
                    using var highlight = new SolidBrush(karaokeColor);
                    g.DrawString(mainText, mainFont, highlight, mainRect, format);
                }
                finally
                {
                    g.Restore(state);
                }
            }
            finally
            {
                format.Dispose();
            }
        }

        private static void DrawPreviewOutline(
            Graphics g, StringFormat format, string text, Font font, RectangleF rect, Color color, int radius)
        {
            using var brush = new SolidBrush(color);

            for (var dx = -radius; dx <= radius; dx++)
            {
                for (var dy = -radius; dy <= radius; dy++)
                {
                    if (dx == 0 && dy == 0) continue;

                    g.DrawString(
                        text, font, brush,
                        new RectangleF(rect.X + dx, rect.Y + dy, rect.Width, rect.Height), format);
                }
            }
        }

        // ---- 主题 -------------------------------------------------------------

        private void ApplyPalette(ThemePalette palette)
        {
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;
            _scroll.BackColor = palette.WindowBack;
            _preview.BackColor = palette.ListBack;

            foreach (var (control, _) in _contentLayout)
            {
                switch (control)
                {
                    case FlatSlider slider:
                        slider.BackColor = palette.WindowBack;
                        slider.TrackColor = palette.TrackBack;
                        slider.FillColor = palette.Accent;
                        slider.ThumbColor = palette.Accent;
                        break;

                    case Button button:
                        button.FlatStyle = FlatStyle.Flat;
                        button.BackColor = palette.MenuBack;
                        button.ForeColor = palette.MenuFore;
                        button.FlatAppearance.BorderColor = palette.MenuBorder;
                        break;

                    case Label label:
                        label.ForeColor = palette.ListFore;
                        break;

                    case ComboBox combo:
                        combo.BackColor = palette.MenuBack;
                        combo.ForeColor = palette.MenuFore;
                        break;

                    case CheckBox check:
                        check.BackColor = palette.WindowBack;
                        check.ForeColor = palette.ListFore;
                        break;

                    case Panel panel:
                        panel.BackColor = palette.ListBack;
                        break;
                }
            }

            foreach (var (control, _) in _bottomLayout)
            {
                if (control is not Button button) continue;

                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.MenuBack;
                button.ForeColor = palette.MenuFore;
                button.FlatAppearance.BorderColor = palette.MenuBorder;
            }

            _preview.Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _previewFont?.Dispose();
                _previewFont = null;
                _previewSecondFont?.Dispose();
                _previewSecondFont = null;
            }

            base.Dispose(disposing);
        }
    }
}

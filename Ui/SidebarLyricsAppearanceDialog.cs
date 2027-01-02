using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 侧栏歌词的字号、行距与卡拉 OK 开关。窗口里用真实的 LyricsView 做固定示例预览；
    /// 取消不改设置，恢复默认也只改这个窗口的草稿。
    /// </summary>
    internal sealed class SidebarLyricsAppearanceDialog : Form
    {
        private const int DesignWidth = 600;

        private readonly string _fontFamily;
        private readonly ThemePalette _palette;
        private readonly SidebarLyricsAppearance _draft;

        private readonly LyricsView _preview = new LyricsView();
        private readonly FlatSlider _sizeSlider = new FlatSlider();
        private readonly FlatSlider _gapSlider = new FlatSlider();
        private readonly Label _sizeValue = new Label();
        private readonly Label _gapValue = new Label();
        private readonly Label _sizeCaption = new Label();
        private readonly Label _gapCaption = new Label();
        private readonly Label _hint = new Label();
        private readonly Label _karaokeHint = new Label();
        private readonly CheckBox _karaokeBox = new CheckBox();
        private readonly Button _activeColorButton = new Button();
        private readonly Button _idleColorButton = new Button();
        private readonly Button _karaokeColorButton = new Button();
        private readonly Button _activeFollowButton = new Button();
        private readonly Button _idleFollowButton = new Button();
        private readonly Button _karaokeFollowButton = new Button();
        private readonly Label _colorWarning = new Label();
        private readonly Button _resetButton = new Button();
        private readonly Button _okButton = new Button();
        private readonly Button _cancelButton = new Button();

        private readonly List<(Control Control, Rectangle DesignBounds)> _layout =
            new List<(Control, Rectangle)>();

        private bool _loading;

        internal SidebarLyricsAppearanceDialog(
            SidebarLyricsAppearance current,
            ThemePalette palette,
            string? fontFamily)
        {
            _draft = current.Normalized();
            _palette = palette;
            _fontFamily = fontFamily ?? string.Empty;

            Text = "侧栏歌词外观";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = UiFonts.Sidebar;
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            BuildLayout();
            LoadFromDraft();
            ApplyPalette();
            ApplyDpiLayout();
        }

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        private void Place(Control control, int x, int y, int width, int height)
        {
            var bounds = control.AutoSize ? new Rectangle(x, y, 0, 0) : new Rectangle(x, y, width, height);
            _layout.Add((control, bounds));
            control.Bounds = bounds;
            Controls.Add(control);
        }

        private void BuildLayout()
        {
            _hint.AutoSize = true;
            _hint.Text = "只影响侧栏歌词页；字号沿用现有歌词字体族，桌面歌词另有自己的外观设置。";
            Place(_hint, 20, 14, 0, 0);

            _preview.Location = new Point(20, 46);
            _preview.Size = new Size(552, 170);
            _preview.TabIndex = 0;
            _preview.AccessibleName = "侧栏歌词外观预览";
            _preview.ApplyPalette(_palette);
            Place(_preview, 20, 46, 552, 170);

            _sizeCaption.AutoSize = true;
            _sizeCaption.Text = "字号";
            Place(_sizeCaption, 20, 236, 0, 0);

            _sizeSlider.Minimum = SidebarLyricsAppearance.MinimumFontSize;
            _sizeSlider.Maximum = SidebarLyricsAppearance.MaximumFontSize;
            _sizeSlider.KeyboardEnabled = true;
            _sizeSlider.KeyboardStep = 1;
            _sizeSlider.ShowHoverTip = true;
            _sizeSlider.HoverTipFormatter = value => value + " 磅";
            _sizeSlider.AccessibleName = "侧栏歌词字号";
            _sizeSlider.AccessibleDescription =
                $"范围 {SidebarLyricsAppearance.MinimumFontSize} 到 {SidebarLyricsAppearance.MaximumFontSize} 磅";
            _sizeSlider.Scroll += (s, e) =>
            {
                if (_loading) return;
                _draft.FontSize = _sizeSlider.Value;
                UpdatePreview();
            };
            Place(_sizeSlider, 92, 228, 386, 32);

            _sizeValue.AutoSize = false;
            _sizeValue.TextAlign = ContentAlignment.MiddleRight;
            Place(_sizeValue, 488, 232, 84, 24);

            _gapCaption.AutoSize = true;
            _gapCaption.Text = "行距";
            Place(_gapCaption, 20, 280, 0, 0);

            _gapSlider.Minimum = SidebarLyricsAppearance.MinimumLineGap;
            _gapSlider.Maximum = SidebarLyricsAppearance.MaximumLineGap;
            _gapSlider.KeyboardEnabled = true;
            _gapSlider.KeyboardStep = 1;
            _gapSlider.ShowHoverTip = true;
            _gapSlider.HoverTipFormatter = value => value + " 像素";
            _gapSlider.AccessibleName = "侧栏歌词行距";
            _gapSlider.AccessibleDescription =
                $"范围 {SidebarLyricsAppearance.MinimumLineGap} 到 {SidebarLyricsAppearance.MaximumLineGap} 设计像素";
            _gapSlider.Scroll += (s, e) =>
            {
                if (_loading) return;
                _draft.LineGap = _gapSlider.Value;
                UpdatePreview();
            };
            Place(_gapSlider, 92, 272, 386, 32);

            _gapValue.AutoSize = false;
            _gapValue.TextAlign = ContentAlignment.MiddleRight;
            Place(_gapValue, 488, 276, 84, 24);

            _karaokeBox.AutoSize = true;
            _karaokeBox.Text = "卡拉 OK 扫色";
            _karaokeBox.CheckedChanged += (s, e) =>
            {
                if (_loading) return;
                _draft.Karaoke = _karaokeBox.Checked;
                UpdatePreview();
            };
            Place(_karaokeBox, 20, 322, 0, 0);

            _karaokeHint.AutoSize = true;
            _karaokeHint.Text = "有逐字时间按字 / 词填色；只有整行时间按本句到下一句扫过；译文不扫。";
            Place(_karaokeHint, 40, 350, 0, 0);

            BuildColorRow(
                "当前句", 378,
                _activeColorButton, _activeFollowButton,
                "侧栏歌词当前句颜色", PickActiveColor,
                "恢复当前句跟随主题", () =>
                {
                    _draft.ActiveColor = SidebarLyricsAppearance.FollowTheme;
                    UpdatePreview();
                });

            BuildColorRow(
                "普通句", 416,
                _idleColorButton, _idleFollowButton,
                "侧栏歌词普通句颜色", PickIdleColor,
                "恢复普通句跟随主题", () =>
                {
                    _draft.IdleColor = SidebarLyricsAppearance.FollowTheme;
                    UpdatePreview();
                });

            BuildColorRow(
                "已唱部分", 454,
                _karaokeColorButton, _karaokeFollowButton,
                "侧栏歌词已唱颜色", PickKaraokeColor,
                "恢复已唱颜色自动对比", () =>
                {
                    _draft.KaraokeColor = SidebarLyricsAppearance.AutoKaraoke;
                    UpdatePreview();
                });

            _colorWarning.AutoSize = false;
            _colorWarning.TextAlign = ContentAlignment.MiddleLeft;
            Place(_colorWarning, 20, 494, 560, 40);

            _resetButton.Text = "恢复默认";
            _resetButton.Click += (s, e) => RestoreDefaults();
            Place(_resetButton, 20, 544, 110, 30);

            _okButton.Text = "确定";
            _okButton.DialogResult = DialogResult.OK;
            Place(_okButton, 376, 544, 86, 30);

            _cancelButton.Text = "取消";
            _cancelButton.DialogResult = DialogResult.Cancel;
            Place(_cancelButton, 472, 544, 86, 30);

            AcceptButton = _okButton;
            CancelButton = _cancelButton;
        }

        private void BuildColorRow(
            string caption,
            int y,
            Button pick,
            Button follow,
            string accessibleName,
            Action pickAction,
            string followAccessibleName,
            Action followAction)
        {
            var label = new Label { AutoSize = true, Text = caption };
            Place(label, 20, y + 6, 0, 0);

            pick.AccessibleName = accessibleName;
            pick.Click += (s, e) => pickAction();
            Place(pick, 120, y, 180, 30);

            follow.AccessibleName = followAccessibleName;
            follow.Click += (s, e) =>
            {
                if (_loading) return;
                followAction();
            };
            Place(follow, 310, y, 110, 30);
        }

        private void ApplyDpiLayout()
        {
            var bottom = 0;

            foreach (var (control, design) in _layout)
            {
                var x = Scaled(design.X);
                var y = Scaled(design.Y);

                if (control.AutoSize)
                {
                    control.Location = new Point(x, y);
                }
                else
                {
                    control.Bounds = new Rectangle(
                        x, y,
                        Math.Max(1, Scaled(design.Width)),
                        Math.Max(1, Scaled(design.Height)));
                }

                bottom = Math.Max(bottom, control.Bottom);
            }

            ClientSize = new Size(Scaled(DesignWidth), Math.Max(Scaled(160), bottom + Scaled(16)));
        }

        private void LoadFromDraft()
        {
            _loading = true;

            try
            {
                _sizeSlider.Value = _draft.FontSize;
                _gapSlider.Value = _draft.LineGap;
                _karaokeBox.Checked = _draft.Karaoke;
                UpdateValueLabels();
                UpdatePreview();
            }
            finally
            {
                _loading = false;
            }
        }

        private void RestoreDefaults()
        {
            _draft.FontSize = SidebarLyricsAppearance.DefaultFontSize;
            _draft.LineGap = SidebarLyricsAppearance.DefaultLineGap;
            _draft.Karaoke = SidebarLyricsAppearance.DefaultKaraoke;
            _draft.ActiveColor = SidebarLyricsAppearance.FollowTheme;
            _draft.IdleColor = SidebarLyricsAppearance.FollowTheme;
            _draft.KaraokeColor = SidebarLyricsAppearance.AutoKaraoke;
            LoadFromDraft();
        }

        private void UpdateValueLabels()
        {
            _sizeValue.Text = _draft.FontSize + " 磅";
            _gapValue.Text = _draft.LineGap + " 像素";
        }

        private void UpdatePreview()
        {
            UpdateValueLabels();
            UpdateColorButtons();
            _preview.ApplyAppearance(_draft, _fontFamily);
            _preview.SetDocument(SampleDocument());
            _preview.UpdatePosition(TimeSpan.FromSeconds(1.35));
            _preview.Invalidate();
        }

        private static Color ColorFromSetting(string? value, Color fallback)
        {
            return DesktopLyricsColors.ParseRgb(value) is int rgb
                ? Color.FromArgb((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF)
                : fallback;
        }

        private static string RgbText(Color color) =>
            $"#{color.R:X2}{color.G:X2}{color.B:X2}";

        private void PickActiveColor() => PickCustomColor(
            "当前句颜色", ColorFromSetting(_draft.ActiveColor, _palette.Accent),
            rgb =>
            {
                _draft.ActiveColor = rgb;
                UpdatePreview();
            });

        private void PickIdleColor() => PickCustomColor(
            "普通句颜色", ColorFromSetting(_draft.IdleColor, _palette.ListFore),
            rgb =>
            {
                _draft.IdleColor = rgb;
                UpdatePreview();
            });

        private void PickKaraokeColor()
        {
            if (!_draft.Karaoke) return;

            PickCustomColor(
                "已唱颜色", ColorFromSetting(_draft.KaraokeColor, Color.White),
                rgb =>
                {
                    _draft.KaraokeColor = rgb;
                    UpdatePreview();
                });
        }

        private void PickCustomColor(string title, Color current, Action<string> apply)
        {
            using var dialog = new ColorDialog
            {
                Color = current,
                FullOpen = true,
                AllowFullOpen = true
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            apply(RgbText(dialog.Color));
        }

        private void UpdateColorButtons()
        {
            var active = ColorFromSetting(_draft.ActiveColor, _palette.Accent);
            var idle = ColorFromSetting(_draft.IdleColor, _palette.ListFore);
            var autoSung = Color.FromArgb(DesktopLyricsColors.AutoHighlightRgb(
                (active.R << 16) | (active.G << 8) | active.B,
                (_palette.PlayingFore.R << 16) | (_palette.PlayingFore.G << 8) | _palette.PlayingFore.B));
            var sung = string.Equals(
                _draft.KaraokeColor,
                SidebarLyricsAppearance.AutoKaraoke,
                StringComparison.OrdinalIgnoreCase)
                ? autoSung
                : ColorFromSetting(_draft.KaraokeColor, Color.White);

            StyleColorButton(
                _activeColorButton, _activeFollowButton,
                _draft.ActiveColor, active, "跟随主题", "恢复跟随");
            StyleColorButton(
                _idleColorButton, _idleFollowButton,
                _draft.IdleColor, idle, "跟随主题", "恢复跟随");
            StyleColorButton(
                _karaokeColorButton, _karaokeFollowButton,
                _draft.KaraokeColor, sung, "自动对比", "恢复自动");

            _karaokeColorButton.Enabled = _draft.Karaoke;
            _karaokeFollowButton.Enabled = _draft.Karaoke && !string.Equals(
                _draft.KaraokeColor,
                SidebarLyricsAppearance.AutoKaraoke,
                StringComparison.OrdinalIgnoreCase);
            _colorWarning.Text = BuildColorWarning(active, idle, sung);
        }

        private static void StyleColorButton(
            Button pick,
            Button follow,
            string setting,
            Color effective,
            string followLabel,
            string resetLabel)
        {
            var custom = !string.IsNullOrEmpty(setting) &&
                         !string.Equals(setting, SidebarLyricsAppearance.AutoKaraoke, StringComparison.OrdinalIgnoreCase);
            pick.Text = custom ? setting.ToUpperInvariant() : followLabel + "（选择颜色…）";
            pick.BackColor = effective;
            pick.ForeColor = ContrastRatio(effective, Color.Black) >= ContrastRatio(effective, Color.White)
                ? Color.Black
                : Color.White;
            follow.Text = resetLabel;
            follow.Enabled = custom;
        }

        private string BuildColorWarning(Color active, Color idle, Color sung)
        {
            var list = new List<string>();
            var background = _palette.PanelBack;

            if (ContrastRatio(idle, background) < 4.5)
                list.Add("普通句与面板背景对比偏低，可能看不清");
            if (ContrastRatio(active, background) < 3.0)
                list.Add("当前句与面板背景对比偏低，可能看不清");
            if (_draft.Karaoke && ContrastRatio(sung, active) < 3.0)
                list.Add("已唱色与当前句颜色太接近，扫色进度可能看不出来");
            if (active.ToArgb() == idle.ToArgb())
                list.Add("当前句与普通句颜色相同，只能靠加粗区分");

            return list.Count == 0 ? string.Empty : string.Join("；", list) + "。";
        }

        private static double ContrastRatio(Color first, Color second)
        {
            static double Channel(int value)
            {
                var c = value / 255.0;
                return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }

            var a = 0.2126 * Channel(first.R) + 0.7152 * Channel(first.G) + 0.0722 * Channel(first.B);
            var b = 0.2126 * Channel(second.R) + 0.7152 * Channel(second.G) + 0.0722 * Channel(second.B);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        }

        private static LyricsDocument SampleDocument() => LyricsDocument.Parse(
            "[00:00.00]<0,220>故<220,220>事<440,220>的<660,220>小<880,220>黄<1100,220>花\n" +
            "[00:00.00]The little yellow flower\n" +
            "[00:03.00]<0,300>从<300,300>出<600,300>生<900,300>那<1200,300>年<1500,300>就<1800,300>飘<2100,300>着\n" +
            "[00:03.00]From the year I was born\n" +
            "[00:06.00]吹着前奏望着天空\n");

        private void ApplyPalette()
        {
            BackColor = _palette.WindowBack;
            ForeColor = _palette.ListFore;

            _preview.ApplyPalette(_palette);

            foreach (Control control in Controls)
            {
                switch (control)
                {
                    case FlatSlider slider:
                        slider.BackColor = _palette.WindowBack;
                        slider.TrackColor = _palette.TrackBack;
                        slider.FillColor = _palette.Accent;
                        slider.ThumbColor = _palette.Accent;
                        break;

                    case Button button:
                        button.FlatStyle = FlatStyle.Flat;
                        button.BackColor = _palette.MenuBack;
                        button.ForeColor = _palette.MenuFore;
                        button.FlatAppearance.BorderColor = _palette.MenuBorder;
                        break;

                    case Label label:
                        label.ForeColor = _palette.ListFore;
                        break;

                    case CheckBox box:
                        box.ForeColor = _palette.ListFore;
                        box.FlatStyle = FlatStyle.Flat;
                        break;
                }
            }

            if (_colorWarning != null) _colorWarning.ForeColor = _palette.PlayingFore;
            UpdateColorButtons();
        }

        public static SidebarLyricsAppearance? Show(
            IWin32Window owner,
            SidebarLyricsAppearance current,
            ThemePalette palette,
            string? fontFamily)
        {
            using var dialog = new SidebarLyricsAppearanceDialog(current, palette, fontFamily);
            return dialog.ShowDialog(owner) == DialogResult.OK ? dialog._draft.Clone() : null;
        }

        internal SidebarLyricsAppearance CurrentForTest => _draft.Clone();

        internal LyricsView PreviewForTest => _preview;

        internal void RestoreDefaultsForTest() => RestoreDefaults();

        internal void SetColorsForTest(string active, string idle, string karaoke)
        {
            _draft.ActiveColor = active;
            _draft.IdleColor = idle;
            _draft.KaraokeColor = karaoke;
            LoadFromDraft();
        }

        internal string ColorWarningForTest => _colorWarning.Text;
    }
}

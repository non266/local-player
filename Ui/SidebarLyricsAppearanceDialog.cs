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

            _resetButton.Text = "恢复默认";
            _resetButton.Click += (s, e) => RestoreDefaults();
            Place(_resetButton, 20, 398, 110, 30);

            _okButton.Text = "确定";
            _okButton.DialogResult = DialogResult.OK;
            Place(_okButton, 376, 398, 86, 30);

            _cancelButton.Text = "取消";
            _cancelButton.DialogResult = DialogResult.Cancel;
            Place(_cancelButton, 472, 398, 86, 30);

            AcceptButton = _okButton;
            CancelButton = _cancelButton;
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
            _preview.ApplyAppearance(_draft, _fontFamily);
            _preview.SetDocument(SampleDocument());
            _preview.UpdatePosition(TimeSpan.FromSeconds(1.35));
            _preview.Invalidate();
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
    }
}

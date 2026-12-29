using System;

namespace 播放器.Core
{
    /// <summary>
    /// 桌面歌词外观与扫色的一份完整快照。
    /// <para>
    /// 对话框拿它做实时预览、确定时整份写回，取消时设置本身从未被改过；
    /// 主窗体正式应用设置也先转成它，避免预览与正式应用各写一套字段映射。
    /// </para>
    /// </summary>
    public sealed class DesktopLyricsAppearance
    {
        public int FontSize { get; set; } = DesktopLyricsDefaults.FontSize;

        public int Opacity { get; set; } = DesktopLyricsDefaults.Opacity;

        public DesktopLyricsColor Color { get; set; } = DesktopLyricsColor.Theme;

        public string CustomColor { get; set; } = string.Empty;

        public string NextColor { get; set; } = DesktopLyricsDefaults.FollowMainColor;

        public int NextFontPercent { get; set; } = DesktopLyricsDefaults.NextFontPercent;

        public int LineGap { get; set; } = DesktopLyricsDefaults.LineGap;

        public int OutlineWidth { get; set; } = DesktopLyricsDefaults.OutlineWidth;

        public string PlateMode { get; set; } = DesktopLyricsDefaults.PlateHover;

        public int PlateOpacity { get; set; } = DesktopLyricsDefaults.PlateOpacity;

        public bool Karaoke { get; set; } = DesktopLyricsDefaults.Karaoke;

        public string KaraokeColor { get; set; } = DesktopLyricsDefaults.AutoKaraokeColor;

        /// <summary>把可能被手改坏的字段钳回合法范围；不合法的颜色退回各自的默认语义。</summary>
        public void Normalize()
        {
            FontSize = Math.Clamp(
                FontSize, DesktopLyricsDefaults.MinimumFontSize, DesktopLyricsDefaults.MaximumFontSize);
            Opacity = Math.Clamp(
                Opacity, DesktopLyricsDefaults.MinimumOpacity, DesktopLyricsDefaults.MaximumOpacity);

            if (!Enum.IsDefined(typeof(DesktopLyricsColor), Color))
                Color = DesktopLyricsColor.Theme;

            CustomColor = DesktopLyricsColors.NormalizeRgb(CustomColor);
            NextColor = DesktopLyricsColors.NormalizeNextColor(NextColor);
            KaraokeColor = DesktopLyricsColors.NormalizeKaraokeColor(KaraokeColor);

            NextFontPercent = Math.Clamp(
                NextFontPercent,
                DesktopLyricsDefaults.MinimumNextFontPercent,
                DesktopLyricsDefaults.MaximumNextFontPercent);
            LineGap = Math.Clamp(
                LineGap, DesktopLyricsDefaults.MinimumLineGap, DesktopLyricsDefaults.MaximumLineGap);
            OutlineWidth = Math.Clamp(
                OutlineWidth, DesktopLyricsDefaults.MinimumOutlineWidth, DesktopLyricsDefaults.MaximumOutlineWidth);
            PlateOpacity = Math.Clamp(
                PlateOpacity,
                DesktopLyricsDefaults.MinimumPlateOpacity,
                DesktopLyricsDefaults.MaximumPlateOpacity);

            PlateMode = string.Equals(
                PlateMode?.Trim(), DesktopLyricsDefaults.PlateAlways, StringComparison.OrdinalIgnoreCase)
                ? DesktopLyricsDefaults.PlateAlways
                : DesktopLyricsDefaults.PlateHover;
        }

        public static DesktopLyricsAppearance FromSettings(AppSettings settings)
        {
            var appearance = new DesktopLyricsAppearance
            {
                FontSize = settings.DesktopLyricsFontSize,
                Opacity = settings.DesktopLyricsOpacity,
                Color = settings.DesktopLyricsColor,
                CustomColor = settings.DesktopLyricsCustomColor,
                NextColor = settings.DesktopLyricsNextColor,
                NextFontPercent = settings.DesktopLyricsNextFontPercent,
                LineGap = settings.DesktopLyricsLineGap,
                OutlineWidth = settings.DesktopLyricsOutlineWidth,
                PlateMode = settings.DesktopLyricsPlateMode,
                PlateOpacity = settings.DesktopLyricsPlateOpacity,
                Karaoke = settings.DesktopLyricsKaraoke,
                KaraokeColor = settings.DesktopLyricsKaraokeColor
            };

            appearance.Normalize();
            return appearance;
        }

        /// <summary>把本快照的 12 个字段写回设置（不负责保存文件）。</summary>
        public void ApplyTo(AppSettings settings)
        {
            settings.DesktopLyricsFontSize = FontSize;
            settings.DesktopLyricsOpacity = Opacity;
            settings.DesktopLyricsColor = Color;
            settings.DesktopLyricsCustomColor = CustomColor;
            settings.DesktopLyricsNextColor = NextColor;
            settings.DesktopLyricsNextFontPercent = NextFontPercent;
            settings.DesktopLyricsLineGap = LineGap;
            settings.DesktopLyricsOutlineWidth = OutlineWidth;
            settings.DesktopLyricsPlateMode = PlateMode;
            settings.DesktopLyricsPlateOpacity = PlateOpacity;
            settings.DesktopLyricsKaraoke = Karaoke;
            settings.DesktopLyricsKaraokeColor = KaraokeColor;
        }

        public DesktopLyricsAppearance Clone()
        {
            var clone = (DesktopLyricsAppearance)MemberwiseClone();
            return clone;
        }
    }
}

using System;

namespace 播放器.Core
{
    /// <summary>
    /// 侧栏歌词的可读性设置。字号和行距只影响侧栏歌词页，卡拉 OK 只影响当前主句。
    /// </summary>
    public sealed class SidebarLyricsAppearance
    {
        public const int MinimumFontSize = 8;
        public const int MaximumFontSize = 24;
        public const int DefaultFontSize = 10;

        public const int MinimumLineGap = 0;
        public const int MaximumLineGap = 24;
        public const int DefaultLineGap = 10;

        public const bool DefaultKaraoke = true;

        public const string FollowTheme = "";
        public const string AutoKaraoke = "auto";

        public int FontSize { get; set; } = DefaultFontSize;

        public int LineGap { get; set; } = DefaultLineGap;

        public bool Karaoke { get; set; } = DefaultKaraoke;

        public string ActiveColor { get; set; } = FollowTheme;

        public string IdleColor { get; set; } = FollowTheme;

        public string KaraokeColor { get; set; } = AutoKaraoke;

        public static int NormalizeFontSize(int value) =>
            Math.Clamp(value, MinimumFontSize, MaximumFontSize);

        public static int NormalizeLineGap(int value) =>
            Math.Clamp(value, MinimumLineGap, MaximumLineGap);

        public static string NormalizeActiveColor(string? value) =>
            DesktopLyricsColors.NormalizeRgb(value);

        public static string NormalizeIdleColor(string? value) =>
            DesktopLyricsColors.NormalizeRgb(value);

        public static string NormalizeKaraokeColor(string? value) =>
            DesktopLyricsColors.NormalizeKaraokeColor(value);

        public static SidebarLyricsAppearance FromSettings(AppSettings settings) => new()
        {
            FontSize = NormalizeFontSize(settings.SidebarLyricsFontSize),
            LineGap = NormalizeLineGap(settings.SidebarLyricsLineGap),
            Karaoke = settings.SidebarLyricsKaraoke,
            ActiveColor = NormalizeActiveColor(settings.SidebarLyricsActiveColor),
            IdleColor = NormalizeIdleColor(settings.SidebarLyricsIdleColor),
            KaraokeColor = NormalizeKaraokeColor(settings.SidebarLyricsKaraokeColor)
        };

        public void ApplyTo(AppSettings settings)
        {
            settings.SidebarLyricsFontSize = NormalizeFontSize(FontSize);
            settings.SidebarLyricsLineGap = NormalizeLineGap(LineGap);
            settings.SidebarLyricsKaraoke = Karaoke;
            settings.SidebarLyricsActiveColor = NormalizeActiveColor(ActiveColor);
            settings.SidebarLyricsIdleColor = NormalizeIdleColor(IdleColor);
            settings.SidebarLyricsKaraokeColor = NormalizeKaraokeColor(KaraokeColor);
        }

        public SidebarLyricsAppearance Normalized() => new()
        {
            FontSize = NormalizeFontSize(FontSize),
            LineGap = NormalizeLineGap(LineGap),
            Karaoke = Karaoke,
            ActiveColor = NormalizeActiveColor(ActiveColor),
            IdleColor = NormalizeIdleColor(IdleColor),
            KaraokeColor = NormalizeKaraokeColor(KaraokeColor)
        };

        public SidebarLyricsAppearance Clone() => Normalized();
    }
}

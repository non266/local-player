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

        public int FontSize { get; set; } = DefaultFontSize;

        public int LineGap { get; set; } = DefaultLineGap;

        public bool Karaoke { get; set; } = DefaultKaraoke;

        public static int NormalizeFontSize(int value) =>
            Math.Clamp(value, MinimumFontSize, MaximumFontSize);

        public static int NormalizeLineGap(int value) =>
            Math.Clamp(value, MinimumLineGap, MaximumLineGap);

        public static SidebarLyricsAppearance FromSettings(AppSettings settings) => new()
        {
            FontSize = NormalizeFontSize(settings.SidebarLyricsFontSize),
            LineGap = NormalizeLineGap(settings.SidebarLyricsLineGap),
            Karaoke = settings.SidebarLyricsKaraoke
        };

        public void ApplyTo(AppSettings settings)
        {
            settings.SidebarLyricsFontSize = NormalizeFontSize(FontSize);
            settings.SidebarLyricsLineGap = NormalizeLineGap(LineGap);
            settings.SidebarLyricsKaraoke = Karaoke;
        }

        public SidebarLyricsAppearance Normalized() => new()
        {
            FontSize = NormalizeFontSize(FontSize),
            LineGap = NormalizeLineGap(LineGap),
            Karaoke = Karaoke
        };

        public SidebarLyricsAppearance Clone() => Normalized();
    }
}

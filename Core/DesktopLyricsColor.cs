using System.Collections.Generic;
using System.Globalization;

namespace 播放器.Core
{
    /// <summary>
    /// 桌面歌词的文字配色。
    /// <para>
    /// 用枚举而不是直接存一个 ARGB 整数：设置文件是纯文本，用户可能手改，
    /// 存名字的话改错了只是退回默认色，存数字改错了会得到一块看不见的文字。
    /// </para>
    /// </summary>
    public enum DesktopLyricsColor
    {
        /// <summary>跟随当前主题的强调色。</summary>
        Theme = 0,

        White = 1,
        Yellow = 2,
        Cyan = 3,
        Green = 4,
        Pink = 5
    }

    /// <summary>桌面歌词配色的登记处。</summary>
    public static class DesktopLyricsColors
    {
        /// <summary>“自动已唱色”和主句颜色至少要差这么多（RGB 三分量绝对差之和）。</summary>
        private const int MinimumAutoHighlightDistance = 160;

        /// <summary>菜单里展示的顺序。</summary>
        public static IReadOnlyList<DesktopLyricsColor> All { get; } = new[]
        {
            DesktopLyricsColor.Theme,
            DesktopLyricsColor.White,
            DesktopLyricsColor.Yellow,
            DesktopLyricsColor.Cyan,
            DesktopLyricsColor.Green,
            DesktopLyricsColor.Pink
        };

        /// <summary>菜单里显示的名字。</summary>
        public static string DisplayName(DesktopLyricsColor color) => color switch
        {
            DesktopLyricsColor.White => "白色",
            DesktopLyricsColor.Yellow => "暖黄",
            DesktopLyricsColor.Cyan => "青色",
            DesktopLyricsColor.Green => "绿色",
            DesktopLyricsColor.Pink => "粉色",
            _ => "跟随主题"
        };

        /// <summary>预设配色的最终 RGB（0xRRGGBB）；跟随主题时就是传入的主题强调色。</summary>
        public static int PresetRgb(DesktopLyricsColor color, int themeAccentRgb) => color switch
        {
            DesktopLyricsColor.White => 0xFFFFFF,
            DesktopLyricsColor.Yellow => 0xFFD52F,
            DesktopLyricsColor.Cyan => 0x4CE0FF,
            DesktopLyricsColor.Green => 0x86E04C,
            DesktopLyricsColor.Pink => 0xFF8AC8,
            _ => themeAccentRgb & 0xFFFFFF
        };

        /// <summary>
        /// 把 <c>#RRGGBB</c> 规范成大写十六进制；空、格式不对、非十六进制都返回空串。
        /// <para>不带 <c>#</c> 的六位十六进制也接受，写回时统一带 <c>#</c>。</para>
        /// </summary>
        public static string NormalizeRgb(string? value)
        {
            var text = (value ?? string.Empty).Trim();
            if (text.StartsWith("#", System.StringComparison.Ordinal)) text = text[1..];
            if (text.Length != 6) return string.Empty;

            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                var hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return string.Empty;
            }

            return "#" + text.ToUpperInvariant();
        }

        /// <summary>从规范化的 <c>#RRGGBB</c> 取出不透明 RGB（0xRRGGBB）；非法返回 <c>null</c>。</summary>
        public static int? ParseRgb(string? value)
        {
            var normalized = NormalizeRgb(value);
            if (normalized.Length == 0) return null;

            return int.TryParse(
                normalized[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)
                ? rgb
                : null;
        }

        /// <summary>第二行颜色：<c>follow</c> 或一个合法 <c>#RRGGBB</c>；其余退回 <c>follow</c>。</summary>
        public static string NormalizeNextColor(string? value)
        {
            var text = (value ?? string.Empty).Trim();
            if (string.Equals(text, DesktopLyricsDefaults.FollowMainColor, System.StringComparison.OrdinalIgnoreCase))
                return DesktopLyricsDefaults.FollowMainColor;

            var rgb = NormalizeRgb(text);
            return rgb.Length > 0 ? rgb : DesktopLyricsDefaults.FollowMainColor;
        }

        /// <summary>已唱颜色：<c>auto</c> 或一个合法 <c>#RRGGBB</c>；其余退回 <c>auto</c>。</summary>
        public static string NormalizeKaraokeColor(string? value)
        {
            var text = (value ?? string.Empty).Trim();
            if (string.Equals(text, DesktopLyricsDefaults.AutoKaraokeColor, System.StringComparison.OrdinalIgnoreCase))
                return DesktopLyricsDefaults.AutoKaraokeColor;

            var rgb = NormalizeRgb(text);
            return rgb.Length > 0 ? rgb : DesktopLyricsDefaults.AutoKaraokeColor;
        }

        /// <summary>两个 0xRRGGBB 颜色的分量差之和（越大越容易区分）。</summary>
        public static int RgbDistance(int first, int second)
        {
            var r = System.Math.Abs(((first >> 16) & 0xFF) - ((second >> 16) & 0xFF));
            var g = System.Math.Abs(((first >> 8) & 0xFF) - ((second >> 8) & 0xFF));
            var b = System.Math.Abs((first & 0xFF) - (second & 0xFF));
            return r + g + b;
        }

        /// <summary>
        /// 自动已唱色：依次尝试主题强调色、白、黑，取第一个与主句颜色差得够开的；
        /// 都不够开时用白。只负责挑一个“看得出在扫”的默认色，用户可自选颜色覆盖。
        /// </summary>
        public static int AutoHighlightRgb(int mainRgb, int themeAccentRgb)
        {
            if (RgbDistance(mainRgb, themeAccentRgb) >= MinimumAutoHighlightDistance)
                return themeAccentRgb;

            if (RgbDistance(mainRgb, 0xFFFFFF) >= MinimumAutoHighlightDistance)
                return 0xFFFFFF;

            if (RgbDistance(mainRgb, 0x000000) >= MinimumAutoHighlightDistance)
                return 0x000000;

            return 0xFFFFFF;
        }
    }
}

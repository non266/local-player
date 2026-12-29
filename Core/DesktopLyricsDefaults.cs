namespace 播放器.Core
{
    /// <summary>
    /// 桌面歌词的可调范围与默认值。
    /// <para>
    /// 放在这里而不是放进窗口类：<see cref="AppSettings"/> 要用它做默认值与钳制，
    /// 而设置类不该反过来依赖界面类型；两边各写一份迟早会走偏。
    /// </para>
    /// </summary>
    public static class DesktopLyricsDefaults
    {
        public const int MinimumFontSize = 12;
        public const int MaximumFontSize = 96;
        public const int FontSize = 30;
        public const int FontSizeStep = 2;

        public const int MinimumOpacity = 20;
        public const int MaximumOpacity = 100;

        /// <summary>
        /// 默认不做成完全不透明。
        /// <para>
        /// 桌面歌词是盖在别的程序之上的，全不透明时下面那块内容完全被吃掉；
        /// 留一点点透明度，既能看清字，也能看出"这里盖了一层"。
        /// </para>
        /// </summary>
        public const int Opacity = 88;

        public const int OpacityStep = 5;

        // ---- 外观增强（1.55.0）------------------------------------------------

        /// <summary>底板：只在悬停 / 拖动时显示（默认，等同 1.54 及以前的行为）。</summary>
        public const string PlateHover = "hover";

        /// <summary>底板：桌面歌词显示期间始终显示（锁定时也保留）。</summary>
        public const string PlateAlways = "always";

        public const int PlateOpacity = 80;
        public const int MinimumPlateOpacity = 0;
        public const int MaximumPlateOpacity = 100;
        public const int PlateOpacityStep = 5;

        /// <summary>第二行颜色里“跟随主句”的存储值。</summary>
        public const string FollowMainColor = "follow";

        /// <summary>卡拉 OK 已唱颜色里“自动选一个能和主色区分的颜色”的存储值。</summary>
        public const string AutoKaraokeColor = "auto";

        public const int NextFontPercent = 62;
        public const int MinimumNextFontPercent = 40;
        public const int MaximumNextFontPercent = 100;
        public const int NextFontPercentStep = 2;

        public const int LineGap = 6;
        public const int MinimumLineGap = 0;
        public const int MaximumLineGap = 24;

        public const int OutlineWidth = 2;
        public const int MinimumOutlineWidth = 1;
        public const int MaximumOutlineWidth = 4;

        public const bool Karaoke = true;
    }
}

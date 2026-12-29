// 桌面歌词 1.55.0：外观增强（底板 / 独立配色 / 尺寸参数）与卡拉 OK 扫色的窗口级检查。

using System.Globalization;

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckDesktopLyricsAppearanceAndKaraoke(
            播放器.MainForm form, DesktopLyricsWindow window, LyricsDocument lyrics)
        {
            var savedCursor = Cursor.Position;
            var savedFontSize = window.FontSize;
            var savedColor = window.ColorChoice;
            var savedCustom = window.CustomTextColor;
            var savedNext = window.NextLineColor;
            var savedNextPercent = window.NextFontPercent;
            var savedGap = window.LineGapDesign;
            var savedOutline = window.OutlineWidthDesign;
            var savedPlate = window.PlateAlways;
            var savedPlateOpacity = window.PlateOpacityPercent;
            var savedKaraoke = window.Karaoke;
            var savedKaraokeColor = window.KaraokeColor;
            var savedShowNext = window.ShowNextLine;
            var savedShowControls = window.ShowControls;
            var savedLocked = window.Locked;
            var savedTranslation = window.SecondLineIsTranslation;

            bool Fail(string message)
            {
                Log(15, "桌面歌词外观 / 卡拉 OK 检查：" + message);
                return false;
            }

            int AlphaAt(double xRatio, double yRatio)
            {
                if (window.RenderedSurface is not Bitmap surface) return -1;

                var x = Math.Clamp((int)(surface.Width * xRatio), 0, surface.Width - 1);
                var y = Math.Clamp((int)(surface.Height * yRatio), 0, surface.Height - 1);
                return surface.GetPixel(x, y).A;
            }

            (int Count, int MinX, int MaxX, int MinY, int MaxY) CountColor(Func<Color, bool> match)
            {
                var count = 0;
                var minX = int.MaxValue;
                var maxX = -1;
                var minY = int.MaxValue;
                var maxY = -1;

                if (window.RenderedSurface is Bitmap surface)
                {
                    for (var y = 0; y < surface.Height; y++)
                    {
                        for (var x = 0; x < surface.Width; x++)
                        {
                            if (!match(surface.GetPixel(x, y))) continue;

                            count++;
                            minX = Math.Min(minX, x);
                            maxX = Math.Max(maxX, x);
                            minY = Math.Min(minY, y);
                            maxY = Math.Max(maxY, y);
                        }
                    }

                }

                return (count, minX, maxX, minY, maxY);
            }

            static bool Red(Color c) => c.R > 200 && c.G < 60 && c.B < 60;
            static bool Green(Color c) => c.G > 200 && c.R < 60 && c.B < 60;
            static bool Blue(Color c) => c.B > 200 && c.R < 60 && c.G < 60;

            void MoveCursorAway()
            {
                var area = Screen.FromControl(window).WorkingArea;
                var leftHalf = window.Left - area.Left < area.Width / 2;
                var topHalf = window.Top - area.Top < area.Height / 2;

                Cursor.Position = new Point(
                    leftHalf ? area.Right - 5 : area.Left + 5,
                    topHalf ? area.Bottom - 5 : area.Top + 5);
            }

            string Clock(TimeSpan time) =>
                "<" + time.ToString(@"mm\:ss\.fff", CultureInfo.InvariantCulture) + ">";

            bool Checked(ToolStripItemCollection items, string text, bool expected) =>
                FindMenuItem(items, text) is { } item && item.Checked == expected;

            bool AllHosts(string text, bool expected) =>
                Checked(form.MenuDesktopLyrics.DropDownItems, text, expected) &&
                Checked(form.TrayDesktopLyrics.DropDownItems, text, expected) &&
                Checked(window.ContextMenuStrip!.Items, text, expected);

            const string karaokeMenuText = "卡拉 OK 染色（逐字优先，只有整行时间时整行扫过）";
            const string plateMenuText = "始终显示底板";

            try
            {
                // ---- 外观对话框预览 / 取消 / 确定这条线（不动真模态框，调它用的同一批入口）----
                var settingsBefore = DesktopLyricsAppearance.FromSettings(SettingsOf(form));
                var preview = settingsBefore.Clone();
                preview.FontSize = 42;
                preview.PlateMode = DesktopLyricsDefaults.PlateAlways;
                preview.PlateOpacity = 35;
                preview.Karaoke = false;
                preview.CustomColor = "#123456";
                preview.NextColor = "#ABCDEF";
                preview.NextFontPercent = 80;
                preview.LineGap = 12;
                preview.OutlineWidth = 3;
                preview.KaraokeColor = "#654321";

                form.PreviewDesktopLyricsAppearance(preview);
                PumpMessages(150);

                if (window.FontSize != 42 || !window.PlateAlways || window.Karaoke ||
                    !window.CustomTextColor.HasValue ||
                    window.CustomTextColor.Value.R != 0x12 || window.CustomTextColor.Value.G != 0x34 ||
                    window.CustomTextColor.Value.B != 0x56 ||
                    !window.NextLineColor.HasValue ||
                    window.NextLineColor.Value.R != 0xAB || window.NextLineColor.Value.G != 0xCD ||
                    window.NextLineColor.Value.B != 0xEF ||
                    window.NextFontPercent != 80 || window.LineGapDesign != 12 ||
                    window.OutlineWidthDesign != 3 || window.PlateOpacityPercent != 35 ||
                    window.KaraokeColor.R != 0x65 || window.KaraokeColor.G != 0x43 ||
                    window.KaraokeColor.B != 0x21)
                {
                    return Fail("外观预览没有把整份快照（字号 / 底板 / 开关 / 三组颜色 / 比例 / 间距 / 描边）推给窗口");
                }

                var settingsNow = SettingsOf(form);
                if (settingsNow.DesktopLyricsFontSize != settingsBefore.FontSize ||
                    settingsNow.DesktopLyricsPlateMode != settingsBefore.PlateMode ||
                    settingsNow.DesktopLyricsCustomColor != settingsBefore.CustomColor ||
                    settingsNow.DesktopLyricsKaraoke != settingsBefore.Karaoke)
                {
                    return Fail("外观预览改了设置本身（取消就无法完整还原）");
                }

                form.CancelDesktopLyricsAppearancePreview();
                PumpMessages(150);

                if (window.FontSize != settingsBefore.FontSize ||
                    window.PlateAlways != (settingsBefore.PlateMode == DesktopLyricsDefaults.PlateAlways) ||
                    window.Karaoke != settingsBefore.Karaoke ||
                    window.CustomTextColor.HasValue != (settingsBefore.CustomColor.Length > 0))
                {
                    return Fail("取消外观预览后窗口没有恢复成已保存设置");
                }

                form.PreviewDesktopLyricsAppearance(preview);
                form.CommitDesktopLyricsAppearance(preview);
                PumpMessages(150);
                settingsNow = SettingsOf(form);

                if (settingsNow.DesktopLyricsFontSize != 42 ||
                    settingsNow.DesktopLyricsPlateMode != DesktopLyricsDefaults.PlateAlways ||
                    settingsNow.DesktopLyricsPlateOpacity != 35 ||
                    settingsNow.DesktopLyricsCustomColor != "#123456" ||
                    settingsNow.DesktopLyricsNextColor != "#ABCDEF" ||
                    settingsNow.DesktopLyricsNextFontPercent != 80 ||
                    settingsNow.DesktopLyricsLineGap != 12 ||
                    settingsNow.DesktopLyricsOutlineWidth != 3 ||
                    settingsNow.DesktopLyricsKaraoke ||
                    settingsNow.DesktopLyricsKaraokeColor != "#654321")
                {
                    return Fail("外观“确定”没有把快照全字段写回设置");
                }

                // 三套菜单的勾选状态必须同步：关闭卡拉 OK / 常驻底板，且自定义颜色与预设互斥。
                if (!AllHosts(karaokeMenuText, false) || !AllHosts(plateMenuText, true))
                {
                    return Fail("确定外观后三套菜单里的卡拉 OK / 底板勾选没有同步");
                }

                foreach (var menu in new[]
                         {
                             form.MenuDesktopLyrics.DropDownItems,
                             form.TrayDesktopLyrics.DropDownItems,
                             window.ContextMenuStrip!.Items
                         })
                {
                    var colorMenu = FindMenuItem(menu, "文字颜色");
                    if (colorMenu == null ||
                        !Checked(colorMenu.DropDownItems, "自定义颜色…", true) ||
                        !Checked(colorMenu.DropDownItems, "跟随主题", false))
                    {
                        return Fail("自定义颜色生效时菜单没有勾「自定义颜色…」或预设没有取消勾选");
                    }
                }

                form.SetDesktopLyricsKaraoke(true);
                form.SetDesktopLyricsPlateAlways(false);
                PumpMessages(120);

                if (!AllHosts(karaokeMenuText, true) || !AllHosts(plateMenuText, false))
                {
                    return Fail("菜单切换卡拉 OK / 底板后三套勾选或直接入口没有同步");
                }

                form.CommitDesktopLyricsAppearance(settingsBefore);
                PumpMessages(150);

                // 先换成短的双语样本，稳定后续尺寸 / 颜色测量。
                window.ShowNextLine = true;
                window.ShowControls = false;
                window.SecondLineIsTranslation = true;
                window.Karaoke = false;
                window.PlateAlways = false;
                window.PlateOpacityPercent = 40;
                window.FontSize = 30;
                window.NextFontPercent = 62;
                window.LineGapDesign = 6;
                window.OutlineWidthDesign = 2;
                window.CustomTextColor = null;
                window.NextLineColor = null;
                window.ColorChoice = DesktopLyricsColor.White;

                var shortDoc = LyricsDocument.Parse(
                    "[00:01.00]MAIN MAIN MAIN\n[00:03.00]NEXT NEXT NEXT\n[00:05.00]END\n");

                window.SetTrack("外观检查", shortDoc);
                window.UpdatePosition(TimeSpan.FromMilliseconds(1500));
                MoveCursorAway();
                PumpMessages(350);

                // ---- 底板：默认只在悬停显示；常驻在空闲与锁定时都留着 ----
                window.PlateAlways = false;
                PumpMessages(120);

                if (AlphaAt(0.98, 0.5) > 1)
                {
                    return Fail("底板设为只悬停时，空闲状态下边缘不是透明的");
                }

                window.PlateAlways = true;
                PumpMessages(120);
                var alwaysAlpha = AlphaAt(0.98, 0.5);

                if (alwaysAlpha < 90 || alwaysAlpha > 115)
                {
                    return Fail($"常驻底板在 40% 时边缘 alpha={alwaysAlpha}（期望约 102）");
                }

                window.Locked = true;
                PumpMessages(150);
                var lockedAlpha = AlphaAt(0.98, 0.5);

                if (lockedAlpha < 90)
                {
                    return Fail($"锁定后常驻底板没有保留（边缘 alpha={lockedAlpha}）");
                }

                window.Locked = false;
                PumpMessages(120);

                // 悬停时底板加亮（40% + 约 31/255）
                for (var attempt = 0; attempt < 4 && !window.Hovering; attempt++)
                {
                    Cursor.Position = window.PointToScreen(new Point(window.Width / 2, window.Height / 2));
                    PumpMessages(250);
                }

                if (!window.Hovering)
                {
                    Journal("第15步：底板悬停加亮这一段跳过（光标没能停在歌词窗口上）");
                }
                else
                {
                    var hoveredAlpha = AlphaAt(0.98, 0.5);

                    if (hoveredAlpha <= alwaysAlpha)
                    {
                        return Fail($"常驻底板悬停时没有加亮（{alwaysAlpha} → {hoveredAlpha}）");
                    }

                    // 100% 不透明时没法继续加亮，改成描边；描边必须画在填充之上才看得见。
                    window.PlateOpacityPercent = 100;
                    PumpMessages(200);

                    if (window.Hovering)
                    {
                        if (window.RenderedSurface is not Bitmap opaquePlate)
                            return Fail("100% 底板悬停时读不到位图");

                        var ringPixel = opaquePlate.GetPixel(opaquePlate.Width - 1, opaquePlate.Height / 2);

                        if (ringPixel.R + ringPixel.G + ringPixel.B < 200)
                        {
                            return Fail("100% 底板的悬停描边被底板填充盖住了（边缘像素仍是暗色）");
                        }
                    }
                }

                MoveCursorAway();
                PumpMessages(300);

                // ---- 自定义主色 / 第二行独立色 ----
                window.PlateAlways = false;
                window.Karaoke = false;
                window.ShowNextLine = true;
                window.ShowControls = false;
                window.CustomTextColor = Color.FromArgb(255, 255, 0, 0);
                window.NextLineColor = Color.FromArgb(255, 0, 0, 255);
                window.SetTrack("颜色检查", shortDoc);
                window.UpdatePosition(TimeSpan.FromMilliseconds(1500));
                PumpMessages(120);

                var redCustom = CountColor(Red);
                var blueCustom = CountColor(Blue);

                if (redCustom.Count < 20 || blueCustom.Count < 20)
                {
                    return Fail($"自定义主色 / 第二行色没有画出来（红 {redCustom.Count}，蓝 {blueCustom.Count}）");
                }

                window.NextLineColor = null;
                window.CustomTextColor = null;
                window.ColorChoice = DesktopLyricsColor.White;
                PumpMessages(100);

                if (CountColor(Blue).Count != 0)
                {
                    return Fail("第二行改回跟随主句后还留着独立颜色");
                }

                // ---- 第二行比例 / 行距 / 描边 / 钳制 ----
                window.NextFontPercent = 62;
                window.LineGapDesign = 6;
                window.OutlineWidthDesign = 2;
                PumpMessages(80);
                var baseHeight = window.Height;

                window.NextFontPercent = 100;
                PumpMessages(80);
                if (window.Height <= baseHeight) return Fail($"第二行比例调到 100% 窗口没有变高（{baseHeight}）");
                window.NextFontPercent = 62;

                window.LineGapDesign = 24;
                PumpMessages(80);
                if (window.Height <= baseHeight) return Fail($"行距调到 24 窗口没有变高（{baseHeight} → {window.Height}）");
                window.LineGapDesign = 6;

                window.OutlineWidthDesign = 1;
                PumpMessages(80);
                var thinHeight = window.Height;
                window.OutlineWidthDesign = 4;
                PumpMessages(80);
                if (window.Height <= thinHeight)
                {
                    return Fail($"描边从 1 调到 4 时内边距没有变大（{thinHeight} → {window.Height}）");
                }

                window.OutlineWidthDesign = 0;
                if (window.OutlineWidthDesign != DesktopLyricsDefaults.MinimumOutlineWidth)
                    return Fail("描边下限没有钳到 1");
                window.OutlineWidthDesign = 99;
                if (window.OutlineWidthDesign != DesktopLyricsDefaults.MaximumOutlineWidth)
                    return Fail("描边上限没有钳到 4");
                window.OutlineWidthDesign = 2;

                window.NextFontPercent = 1;
                if (window.NextFontPercent != DesktopLyricsDefaults.MinimumNextFontPercent)
                    return Fail("第二行比例下限没有钳住");
                window.NextFontPercent = 999;
                if (window.NextFontPercent != DesktopLyricsDefaults.MaximumNextFontPercent)
                    return Fail("第二行比例上限没有钳住");
                window.NextFontPercent = 62;

                window.LineGapDesign = -5;
                if (window.LineGapDesign != DesktopLyricsDefaults.MinimumLineGap)
                    return Fail("行距下限没有钳到 0");
                window.LineGapDesign = 99;
                if (window.LineGapDesign != DesktopLyricsDefaults.MaximumLineGap)
                    return Fail("行距上限没有钳到 24");
                window.LineGapDesign = 6;

                window.PlateOpacityPercent = -5;
                if (window.PlateOpacityPercent != DesktopLyricsDefaults.MinimumPlateOpacity)
                    return Fail("底板浓度下限没有钳到 0");
                window.PlateOpacityPercent = 200;
                if (window.PlateOpacityPercent != DesktopLyricsDefaults.MaximumPlateOpacity)
                    return Fail("底板浓度上限没有钳到 100");
                window.PlateOpacityPercent = 80;

                // ---- 逐字：关闭时不动；开启后已唱色从左往右推进 ----
                window.ShowNextLine = false;
                window.ShowControls = false;
                window.CustomTextColor = Color.FromArgb(255, 255, 0, 0);
                window.NextLineColor = null;
                window.KaraokeColor = Color.FromArgb(255, 0, 255, 0);

                var wordDoc = LyricsDocument.Parse(
                    "[00:01.00]<00:01.00>ABCDE<00:02.00>FGHIJ<00:03.00>KLMNO<00:04.00>\n[00:06.00]下一句\n");

                window.Karaoke = false;
                window.SetTrack("逐字检查", wordDoc);
                window.UpdatePosition(TimeSpan.FromMilliseconds(1500));
                PumpMessages(150);

                var offSurface = window.RenderedSurface;
                var offGreen = CountColor(Green).Count;
                var offRed = CountColor(Red).Count;

                if (window.KaraokeActiveForTest || offGreen != 0 || offRed < 20)
                {
                    return Fail($"关闭卡拉 OK 时仍在染色（绿 {offGreen}、红 {offRed}、活动 {window.KaraokeActiveForTest}）");
                }

                window.UpdatePosition(TimeSpan.FromMilliseconds(2500));
                PumpMessages(80);

                if (!ReferenceEquals(offSurface, window.RenderedSurface))
                {
                    return Fail("关闭卡拉 OK 时，同一句内推进位置仍重建了画面");
                }

                window.Karaoke = true;
                window.UpdatePosition(TimeSpan.FromMilliseconds(1500));
                PumpMessages(150);

                var partial = CountColor(Green);
                var partialRed = CountColor(Red);

                if (!window.KaraokeActiveForTest || partial.Count < 5 || partialRed.Count < 20 ||
                    partial.MaxX >= partialRed.MaxX)
                {
                    return Fail($"逐字半程扫色不对（绿 {partial.Count}，红 {partialRed.Count}，"
                            + $"绿最右 {partial.MaxX} / 红最右 {partialRed.MaxX}，"
                            + $"行数 {window.KaraokeRowCountForTest}，活动 {window.KaraokeActiveForTest}）");
                }

                var staticBuilds = window.StaticFrameBuildCountForTest;
                window.UpdatePosition(TimeSpan.FromMilliseconds(2500));
                PumpMessages(100);
                var more = CountColor(Green);
                var moreRed = CountColor(Red);

                if (more.Count <= partial.Count || moreRed.Count >= partialRed.Count ||
                    window.StaticFrameBuildCountForTest != staticBuilds)
                {
                    return Fail("逐字推进后已唱色没有增加、未唱色没有减少，或同一句内刷新重建了静态层");
                }

                window.UpdatePosition(TimeSpan.FromMilliseconds(4000));
                PumpMessages(100);
                var fullGreen = CountColor(Green);
                var fullRed = CountColor(Red);

                if (fullGreen.Count <= more.Count || fullRed.Count != 0)
                {
                    return Fail($"唱完整句后应只剩已唱色（绿 {fullGreen.Count}，红 {fullRed.Count}）");
                }

                // 回拖进度：已唱范围跟着缩回去，不是只往前走
                window.UpdatePosition(TimeSpan.FromMilliseconds(1250));
                PumpMessages(100);
                if (CountColor(Green).Count >= fullGreen.Count || !window.KaraokeActiveForTest)
                {
                    return Fail("进度回拖后扫色没有跟着退回去");
                }

                // ---- 自动换行的长句：按行推进，不是把整句当一行裁 ----
                window.FontSize = 60;
                window.ShowNextLine = false;
                window.ShowControls = false;
                window.CustomTextColor = Color.FromArgb(255, 255, 0, 0);
                window.KaraokeColor = Color.FromArgb(255, 0, 255, 0);
                window.Karaoke = true;

                var builder = new StringBuilder("[00:01.00]");
                const int longWordCount = 44;
                for (var i = 0; i < longWordCount; i++)
                    builder.Append(Clock(TimeSpan.FromMilliseconds(1000 + i * 100))).Append('字');
                builder.Append(Clock(TimeSpan.FromMilliseconds(1000 + longWordCount * 100)));
                builder.Append("\n[00:07.00]下一句\n");

                var longWords = LyricsDocument.Parse(builder.ToString(), "长句逐字");
                window.SetTrack("长句逐字", longWords);
                window.UpdatePosition(TimeSpan.FromMilliseconds(1000));
                PumpMessages(180);

                var ranges = window.KaraokeRowRangesForTest;

                if (window.KaraokeRowCountForTest < 2 || ranges.Count < 2)
                {
                    return Fail($"长句没有排成多行（行数 {window.KaraokeRowCountForTest}、窗口宽 {window.Width}）");
                }

                window.UpdatePosition(TimeSpan.FromMilliseconds(1000 + ranges[0].End * 100));
                PumpMessages(120);
                var firstRowOnly = CountColor(Green);

                window.UpdatePosition(TimeSpan.FromMilliseconds(1000 + longWordCount * 100));
                PumpMessages(120);
                var allRows = CountColor(Green);

                if (firstRowOnly.Count < 20 || allRows.Count <= firstRowOnly.Count ||
                    allRows.MaxY <= firstRowOnly.MaxY + 5)
                {
                    return Fail($"跨行扫色没有从第一行继续到后面的行（首行底 {firstRowOnly.MaxY}，"
                            + $"全句底 {allRows.MaxY}，行数 {ranges.Count}）");
                }

                // ---- 标准 LRC：整行近似；第二行不跟着扫；最后一句不编造扫色 ----
                window.FontSize = 30;
                window.ShowNextLine = true;
                window.ShowControls = false;
                window.NextFontPercent = 62;
                window.CustomTextColor = Color.FromArgb(255, 255, 0, 0);
                window.NextLineColor = Color.FromArgb(255, 0, 0, 255);
                window.KaraokeColor = Color.FromArgb(255, 0, 255, 0);
                window.Karaoke = true;

                var fallbackDoc = LyricsDocument.Parse(
                    "[00:01.00]主句很长很长\n[00:03.00]第二行很长很长\n[00:05.00]最后一句\n");
                window.SetTrack("整行检查", fallbackDoc);
                window.UpdatePosition(TimeSpan.FromMilliseconds(1000));
                PumpMessages(150);
                var blueBefore = CountColor(Blue).Count;
                var greenBefore = CountColor(Green).Count;

                window.UpdatePosition(TimeSpan.FromMilliseconds(2500));
                PumpMessages(120);
                var blueAfter = CountColor(Blue).Count;
                var greenAfter = CountColor(Green).Count;

                if (greenBefore != 0 || greenAfter < 20 || blueBefore < 20 || blueAfter != blueBefore)
                {
                    return Fail($"整行近似 / 第二行不染色不对（绿 {greenBefore}→{greenAfter}，"
                            + $"蓝 {blueBefore}→{blueAfter}）");
                }

                window.UpdatePosition(TimeSpan.FromMilliseconds(5500));
                PumpMessages(120);

                if (window.KaraokeActiveForTest || CountColor(Green).Count != 0)
                {
                    return Fail("最后一句没有下一组时间，却仍然在整行扫色");
                }

                // ---- 帧计时器的纯判定：五个条件缺一不可 ----
                if (!播放器.MainForm.ShouldRunDesktopLyricsKaraoke(true, true, true, true, true))
                {
                    return Fail("帧计时器判定：五个条件都满足却说不该跑");
                }

                if (播放器.MainForm.ShouldRunDesktopLyricsKaraoke(false, true, true, true, true) ||
                    播放器.MainForm.ShouldRunDesktopLyricsKaraoke(true, false, true, true, true) ||
                    播放器.MainForm.ShouldRunDesktopLyricsKaraoke(true, true, false, true, true) ||
                    播放器.MainForm.ShouldRunDesktopLyricsKaraoke(true, true, true, false, true) ||
                    播放器.MainForm.ShouldRunDesktopLyricsKaraoke(true, true, true, true, false))
                {
                    return Fail("帧计时器判定：隐藏 / 关闭样式 / 无媒体 / 暂停 / 无可扫进度任一条件不成立时仍说该跑");
                }

                Log(15, "桌面歌词外观增强正常：常驻底板空闲 / 锁定都保留、悬停加亮，自定义主色与第二行独立色生效，"
                        + "第二行比例 / 行距 / 描边改变尺寸且上下限钳制正确");
                Log(15, "桌面歌词卡拉 OK 正常：关闭时不重画不染色；逐字从词中推进到全句并随回拖后退；"
                        + "自动换行长句按行继续扫；标准 LRC 整行近似且第二行不动、最后一句不编造；"
                        + "帧计时器五个条件缺一不可");
                return true;
            }
            finally
            {
                // 完整还原，后面的关窗 / 字体 / 主题 / 锚点检查继续按原状态跑。
                window.ShowControls = savedShowControls;
                window.Karaoke = savedKaraoke;
                window.KaraokeColor = savedKaraokeColor;
                window.PlateAlways = savedPlate;
                window.PlateOpacityPercent = savedPlateOpacity;
                window.NextFontPercent = savedNextPercent;
                window.LineGapDesign = savedGap;
                window.OutlineWidthDesign = savedOutline;
                window.NextLineColor = savedNext;
                window.CustomTextColor = savedCustom;
                window.ColorChoice = savedColor;
                window.FontSize = savedFontSize;
                window.ShowNextLine = savedShowNext;
                window.SecondLineIsTranslation = savedTranslation;
                window.Locked = savedLocked;
                window.SetTrack("测试曲名", lyrics);
                window.UpdatePosition(lyrics.Lines[0].Time);
                PumpMessages(150);
                Cursor.Position = savedCursor;
            }
        }

        /// <summary>
        /// 主窗体帧计时器：真播放 / 暂停 / 关闭开关 / 隐藏窗口时按条件启停。
        /// <para>用一段 12 秒的合成 WAV 做真实引擎时间驱动，不靠墙钟等待某一句的动画帧。</para>
        /// </summary>
        private static bool CheckDesktopLyricsFrameTimer(播放器.MainForm form)
        {
            var wav = Path.Combine(AppContext.BaseDirectory, "desktop-lyrics-timer.wav");

            try
            {
                TryDelete(wav);
                WriteWav(wav, seconds: 12, frequency: 440);
                form.Engine.Open(wav);
                form.Engine.Play();

                if (!PumpUntil(() => form.Engine.IsPlaying, 8000))
                {
                    Journal("第15步：帧计时器真播放段跳过（这台环境里 WAV 没播起来）");
                    return true;
                }

                // 等异步元数据加载落定，免得它把手工设的例句又换掉。
                PumpMessages(700);

                var window = form.DesktopLyricsWindow;
                if (window == null || !window.Visible) return false;

                form.SetDesktopLyricsKaraoke(true);
                window.SetTrack(
                    "帧计时器",
                    LyricsDocument.Parse(
                        "[00:00.00]<00:00.00>计时开始<00:20.00>继续\n[00:40.00]下一句\n"));
                window.UpdatePosition(TimeSpan.FromMilliseconds(form.Engine.Time));
                PumpMessages(350);

                if (!window.HasActiveKaraokeFrame || !form.DesktopLyricsFrameTimerRunningForTest)
                {
                    Log(15, "桌面歌词帧计时器检查：正在播放且当前句可扫色时没有跑起来"
                            + $"（活动 {window.HasActiveKaraokeFrame}，计时器 {form.DesktopLyricsFrameTimerRunningForTest}）");
                    form.Engine.Stop();
                    return false;
                }

                form.Engine.Pause();
                PumpUntil(() => !form.Engine.IsPlaying, 3000);
                PumpMessages(350);

                if (form.DesktopLyricsFrameTimerRunningForTest)
                {
                    Log(15, "桌面歌词帧计时器检查：暂停之后计时器还在跑");
                    form.Engine.Stop();
                    return false;
                }

                form.Engine.Play();
                PumpUntil(() => form.Engine.IsPlaying, 4000);
                PumpMessages(350);

                if (!form.DesktopLyricsFrameTimerRunningForTest)
                {
                    Log(15, "桌面歌词帧计时器检查：继续播放之后计时器没有恢复");
                    form.Engine.Stop();
                    return false;
                }

                form.SetDesktopLyricsKaraoke(false);
                PumpMessages(200);

                if (form.DesktopLyricsFrameTimerRunningForTest)
                {
                    Log(15, "桌面歌词帧计时器检查：关掉卡拉 OK 之后计时器还在跑");
                    form.Engine.Stop();
                    return false;
                }

                form.SetDesktopLyricsKaraoke(true);
                PumpMessages(250);

                if (!form.DesktopLyricsFrameTimerRunningForTest)
                {
                    Log(15, "桌面歌词帧计时器检查：重新开启卡拉 OK 之后计时器没有恢复");
                    form.Engine.Stop();
                    return false;
                }

                form.SetDesktopLyricsEnabled(false, announce: false);
                PumpMessages(200);

                if (form.DesktopLyricsFrameTimerRunningForTest)
                {
                    Log(15, "桌面歌词帧计时器检查：隐藏桌面歌词之后计时器还在跑");
                    form.Engine.Stop();
                    return false;
                }

                form.SetDesktopLyricsEnabled(true, announce: false);
                PumpMessages(250);

                if (!form.DesktopLyricsFrameTimerRunningForTest)
                {
                    Log(15, "桌面歌词帧计时器检查：重新显示桌面歌词之后计时器没有恢复");
                    form.Engine.Stop();
                    return false;
                }

                form.Engine.Stop();
                PumpMessages(150);

                if (form.DesktopLyricsFrameTimerRunningForTest)
                {
                    Log(15, "桌面歌词帧计时器检查：停止播放之后计时器还在跑");
                    return false;
                }

                Log(15, "桌面歌词帧计时器正常：真实播放时跑起来，暂停 / 关闭卡拉 OK / 隐藏窗口 / 停止后立即停表，"
                        + "继续播放 / 重新开启 / 重新显示后恢复");
                return true;
            }
            catch (Exception ex)
            {
                Log(15, "桌面歌词帧计时器检查失败: " + ex.Message);
                return false;
            }
            finally
            {
                try { form.Engine.Stop(); } catch (Exception) { }
                TryDelete(wav);
            }
        }
    }
}

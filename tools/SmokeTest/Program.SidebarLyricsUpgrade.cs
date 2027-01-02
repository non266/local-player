using System.Globalization;
using System.Security.Cryptography;
using 播放器.Core;
using 播放器.Ui;

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckSidebarLyricsSettings()
        {
            var defaults = new AppSettings();

            if (defaults.SidebarLyricsFontSize != 10 || defaults.SidebarLyricsLineGap != 10 ||
                !defaults.SidebarLyricsKaraoke || defaults.SidebarLyricsActiveColor.Length != 0 ||
                defaults.SidebarLyricsIdleColor.Length != 0 || defaults.SidebarLyricsKaraokeColor != "auto")
            {
                Log(8, "侧栏歌词新设置的默认值不对（期望 10 / 10 / 开）");
                return false;
            }

            var raw = new AppSettings
            {
                SidebarLyricsFontSize = 99,
                SidebarLyricsLineGap = -5,
                SidebarLyricsKaraoke = false,
                SidebarLyricsActiveColor = "not-a-color",
                SidebarLyricsIdleColor = "#abcdef",
                SidebarLyricsKaraokeColor = "not-a-color"
            };
            var loaded = AppSettings.FromJson(raw.ToJson());

            if (loaded.SidebarLyricsFontSize != 24 || loaded.SidebarLyricsLineGap != 0 ||
                loaded.SidebarLyricsKaraoke || loaded.SidebarLyricsActiveColor.Length != 0 ||
                loaded.SidebarLyricsIdleColor != "#ABCDEF" || loaded.SidebarLyricsKaraokeColor != "auto")
            {
                Log(8, $"侧栏歌词设置没有夹到范围（{loaded.SidebarLyricsFontSize} / {loaded.SidebarLyricsLineGap}）");
                return false;
            }

            var old = new AppSettings { SidebarLyricsFontSize = 10, SidebarLyricsLineGap = 10 };
            var snap = SidebarLyricsAppearance.FromSettings(loaded);
            snap.ApplyTo(old);

            if (old.SidebarLyricsFontSize != 24 || old.SidebarLyricsLineGap != 0 || old.SidebarLyricsKaraoke)
            {
                Log(8, "侧栏歌词外观快照没有写回设置");
                return false;
            }

            var colored = new SidebarLyricsAppearance
            {
                ActiveColor = "#112233", IdleColor = "#445566", KaraokeColor = "#778899"
            };
            colored.ApplyTo(old);
            if (old.SidebarLyricsActiveColor != "#112233" || old.SidebarLyricsIdleColor != "#445566" ||
                old.SidebarLyricsKaraokeColor != "#778899")
            {
                Log(8, "侧栏歌词自定义颜色没有随快照写回设置");
                return false;
            }

            Log(8, "侧栏歌词设置正常：缺省 10 磅 / 10 像素 / 扫色开，越界值夹回范围并随快照写回");
            return true;
        }

        private static bool CheckSidebarLyricsView()
        {
            var document = LyricsDocument.Parse(
                "[00:00.00]<0,300>故<300,300>事<600,300>的<900,300>小<1200,300>黄<1500,300>花\n" +
                "[00:00.00]The little yellow flower\n" +
                "[00:04.00]下一句\n" +
                "[00:08.00]最后一句\n");

            using var view = new LyricsView { Size = new Size(360, 360) };
            view.ApplyPalette(Themes.Light);

            var custom = new SidebarLyricsAppearance
            {
                FontSize = 14, LineGap = 18, Karaoke = true,
                ActiveColor = "#112233", IdleColor = "#445566", KaraokeColor = "#778899"
            };
            view.ApplyAppearance(custom, null);
            if (view.SidebarLyricsActiveColorForTest.ToArgb() != Color.FromArgb(0x11, 0x22, 0x33).ToArgb() ||
                view.SidebarLyricsIdleColorForTest.ToArgb() != Color.FromArgb(0x44, 0x55, 0x66).ToArgb() ||
                view.SidebarLyricsSungColorForTest.ToArgb() != Color.FromArgb(0x77, 0x88, 0x99).ToArgb() ||
                view.SidebarLyricsActiveBackColorForTest.A != 38 ||
                view.SidebarLyricsActiveBackColorForTest.R != 0x11)
            {
                Log(9, "侧栏歌词三个自定义颜色或当前句底色没有应用到控件");
                return false;
            }

            view.ApplyPalette(Themes.Light);
            if (view.SidebarLyricsActiveColorForTest.ToArgb() != Color.FromArgb(0x11, 0x22, 0x33).ToArgb())
            {
                Log(9, "换主题时侧栏歌词自定义颜色被跟随主题覆盖");
                return false;
            }

            view.ApplyAppearance(new SidebarLyricsAppearance(), null);
            var idleRgb = (Themes.Light.ListFore.R << 16) | (Themes.Light.ListFore.G << 8) | Themes.Light.ListFore.B;
            var accentRgb = (Themes.Light.Accent.R << 16) | (Themes.Light.Accent.G << 8) | Themes.Light.Accent.B;
            var playRgb = (Themes.Light.PlayingFore.R << 16) | (Themes.Light.PlayingFore.G << 8) | Themes.Light.PlayingFore.B;
            var autoSung = DesktopLyricsColors.AutoHighlightRgb(accentRgb, playRgb);
            if (view.SidebarLyricsActiveColorForTest.ToArgb() != Themes.Light.Accent.ToArgb() ||
                view.SidebarLyricsIdleColorForTest.ToArgb() != Themes.Light.ListFore.ToArgb() ||
                ((view.SidebarLyricsSungColorForTest.R << 16) |
                 (view.SidebarLyricsSungColorForTest.G << 8) | view.SidebarLyricsSungColorForTest.B) != autoSung ||
                idleRgb == 0 || accentRgb == 0)
            {
                Log(9, "侧栏歌词恢复跟随后没有采用当前主题色与自动对比色");
                return false;
            }

            var appearance = new SidebarLyricsAppearance { FontSize = 14, LineGap = 18, Karaoke = true };
            view.ApplyAppearance(appearance, null);
            view.ApplyAppearance(appearance, null);

            if (Math.Abs(view.SidebarLyricsFontSizeForTest - 14f) > 0.01f)
            {
                Log(9, $"侧栏歌词字号重复应用后变了（现在 {view.SidebarLyricsFontSizeForTest}）");
                return false;
            }

            if (view.SidebarLyricsLineGapForTest != 18)
            {
                Log(9, "侧栏歌词行距没有写进控件");
                return false;
            }

            view.SetDocument(document);
            view.UpdatePosition(TimeSpan.FromSeconds(1.0));
            PumpMessages(80);

            if (view.SidebarLyricsFillForTest == null || view.SidebarLyricsSweptIndexForTest != 0)
            {
                Log(9, "侧栏歌词当前主句没有扫色进度");
                return false;
            }

            var swept = view.SidebarLyricsSweptIndexesForTest;
            if (swept.Count != 1 || swept[0] != 0)
            {
                Log(9, "侧栏歌词扫色不应把同一时间戳的译文 / 伴随行也算进去");
                return false;
            }

            if (!view.HasActiveKaraokeFrame)
            {
                Log(9, "侧栏歌词当前可扫时却报没有活动帧");
                return false;
            }

            var highlighted = view.HighlightedIndexes;
            if (highlighted.Count != 2 || highlighted[0] != 0 || highlighted[1] != 1)
            {
                Log(9, "侧栏双语歌词的高亮组不对");
                return false;
            }

            var first = RenderHash(view);
            view.UpdatePosition(TimeSpan.FromSeconds(1.45));
            PumpMessages(30);
            var second = RenderHash(view);

            if (first == second)
            {
                Log(9, "侧栏歌词同一句里位置推进后画面没有变化（扫色没有画出来）");
                return false;
            }

            view.UpdatePosition(TimeSpan.FromSeconds(8.5));
            PumpMessages(30);

            if (view.SidebarLyricsFillForTest != null || view.HasActiveKaraokeFrame)
            {
                Log(9, "侧栏歌词没有下一组的最后一句仍在扫色");
                return false;
            }

            view.ApplyAppearance(new SidebarLyricsAppearance { FontSize = 14, LineGap = 18, Karaoke = false }, null);
            view.SetDocument(document);
            view.UpdatePosition(TimeSpan.FromSeconds(0.7));
            PumpMessages(30);

            var offFirst = RenderHash(view);
            view.UpdatePosition(TimeSpan.FromSeconds(1.4));
            PumpMessages(30);
            var offSecond = RenderHash(view);

            if (view.SidebarLyricsFillForTest != null || view.HasActiveKaraokeFrame || offFirst != offSecond)
            {
                Log(9, "关闭侧栏扫色之后仍改画面或报告活动帧");
                return false;
            }

            var plainTimed = LyricsDocument.Parse("[00:00.00]整行一\n[00:04.00]整行二\n");
            view.ApplyAppearance(appearance, null);
            view.SetDocument(plainTimed);
            view.UpdatePosition(TimeSpan.FromSeconds(1));
            PumpMessages(30);

            if (view.SidebarLyricsFillForTest == null)
            {
                Log(9, "侧栏只有整行时间的当前句没有走整行近似");
                return false;
            }

            if (!CheckSidebarLyricsRows())
                return false;

            using var dialog = new SidebarLyricsAppearanceDialog(
                new SidebarLyricsAppearance { FontSize = 18, LineGap = 22, Karaoke = false },
                Themes.Light,
                null);

            var draft = dialog.CurrentForTest;
            if (draft.FontSize != 18 || draft.LineGap != 22 || draft.Karaoke ||
                Math.Abs(dialog.PreviewForTest.SidebarLyricsFontSizeForTest - 18f) > 0.01f ||
                dialog.PreviewForTest.SidebarLyricsKaraokeForTest)
            {
                Log(9, "侧栏歌词外观窗口没有按当前设置初始化预览");
                return false;
            }

            dialog.RestoreDefaultsForTest();
            var reset = dialog.CurrentForTest;
            if (reset.FontSize != 10 || reset.LineGap != 10 || !reset.Karaoke ||
                Math.Abs(dialog.PreviewForTest.SidebarLyricsFontSizeForTest - 10f) > 0.01f ||
                !dialog.PreviewForTest.SidebarLyricsKaraokeForTest ||
                reset.ActiveColor.Length != 0 || reset.IdleColor.Length != 0 || reset.KaraokeColor != "auto")
            {
                Log(9, "侧栏歌词外观窗口的恢复默认没有回到 10 / 10 / 开");
                return false;
            }

            dialog.SetColorsForTest("#000000", "#000000", "#000000");
            if (dialog.CurrentForTest.ActiveColor != "#000000" ||
                dialog.PreviewForTest.SidebarLyricsIdleColorForTest.ToArgb() != Color.Black.ToArgb() ||
                dialog.PreviewForTest.SidebarLyricsSungColorForTest.ToArgb() != Color.Black.ToArgb() ||
                dialog.ColorWarningForTest.Length == 0)
            {
                Log(9, "侧栏歌词颜色窗口没有同步预览或没有提示低对比 / 同色");
                return false;
            }

            Log(9, "侧栏歌词外观正常：字号不累乘、行距生效、逐字与整行扫色可见、译文不扫、最后一句不扫、关闭后不重画；三种自定义颜色与主题跟随、主句底色、自动对比和低对比提示正常");
            return true;
        }

        private static bool CheckSidebarLyricsRows()
        {
            var text = string.Concat(Enumerable.Repeat("🌼e\u0301", 36));
            var document = LyricsDocument.Parse("[00:00.00]" + text);
            using var view = new LyricsView { Size = new Size(190, 360) };
            view.ApplyPalette(Themes.Light);
            view.ApplyAppearance(new SidebarLyricsAppearance { FontSize = 14, LineGap = 10, Karaoke = true }, null);
            view.SetDocument(document);
            view.UpdatePosition(TimeSpan.FromMilliseconds(500));
            PumpMessages(40);

            var ranges = view.SidebarLyricsActiveRowRangesForTest;
            if (ranges.Count < 2)
            {
                Log(9, $"侧栏长句没有折成多行（只有 {ranges.Count} 行）");
                return false;
            }

            foreach (var (start, end) in ranges)
            {
                if (end > 0 && end < text.Length &&
                    char.IsHighSurrogate(text[end - 1]) && char.IsLowSurrogate(text[end]))
                {
                    Log(9, $"侧栏卡拉 OK 折行把代理对从中间切开了（边界 {end}）");
                    return false;
                }

                if (start > 0 &&
                    char.GetUnicodeCategory(text[start]) is UnicodeCategory.NonSpacingMark or
                        UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
                {
                    Log(9, $"侧栏卡拉 OK 折行把组合字符和基字符分开了（边界 {start}）");
                    return false;
                }
            }

            return true;
        }

        private static string RenderHash(LyricsView view)
        {
            using var bitmap = new Bitmap(view.Width, view.Height);
            view.DrawToBitmap(bitmap, new Rectangle(0, 0, view.Width, view.Height));
            using var stream = new MemoryStream();
            bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
        }

        /// <summary>
        /// 本轮新增：真实播放时侧栏歌词自己就能驱动那条共用的 33ms 计时器，
        /// 暂停 / 切页 / 关扫色 / 停止即停，恢复后重新启动（不靠桌面歌词在跑）。
        /// </summary>
        private static bool CheckSidebarLyricsFrameTimer(播放器.MainForm form)
        {
            var wav = Path.Combine(AppContext.BaseDirectory, "sidebar-lyrics-timer.wav");
            var oldAppearance = SidebarLyricsAppearance.FromSettings(form.Settings);
            var oldDesktopKaraoke = form.Settings.DesktopLyricsKaraoke;
            var oldDesktopEnabled = form.Settings.DesktopLyricsEnabled;
            var oldShowSidebar = form.Settings.ShowSidebar;
            var oldWindowMode = form.Settings.WindowMode;

            try
            {
                TryDelete(wav);
                WriteWav(wav, seconds: 12, frequency: 440);

                form.SetDesktopLyricsKaraoke(false);
                form.SetDesktopLyricsEnabled(false, announce: false);
                form.SetWindowMode(WindowModes.Video);
                PumpMessages(120);
                SetMenuChecked(FindViewMenuItem(form, "显示侧栏"), true);
                PumpMessages(150);

                var sidebar = Find(form, "sidebarPanel") as SidebarPanel;
                if (sidebar == null)
                {
                    Log(15, "侧栏歌词帧计时器检查：找不到侧栏面板");
                    return false;
                }

                sidebar.ActiveTab = SidebarTab.Lyrics;
                form.ApplySidebarLyricsAppearance(
                    new SidebarLyricsAppearance { FontSize = 12, LineGap = 10, Karaoke = true });
                sidebar.SetLyrics(LyricsDocument.Parse(
                    "[00:00.00]<00:00.00>开始<00:30.00>继续\n[00:40.00]下一句\n"));

                form.Engine.Open(wav);
                form.Engine.Play();

                if (!PumpUntil(() => form.Engine.IsPlaying, 8000))
                {
                    Log(15, "侧栏歌词帧计时器检查：合成 WAV 没播起来");
                    return false;
                }

                PumpMessages(450);

                if (!sidebar.HasActiveLyricsKaraokeFrame || !form.LyricsFrameTimerRunningForTest)
                {
                    Log(15, "侧栏歌词帧计时器：正在播放且可见可扫时没有跑起来"
                            + $"（可扫 {sidebar.HasActiveLyricsKaraokeFrame}，计时器 {form.LyricsFrameTimerRunningForTest}）");
                    return false;
                }

                form.Engine.Pause();
                PumpUntil(() => !form.Engine.IsPlaying, 3000);
                PumpMessages(350);

                if (form.LyricsFrameTimerRunningForTest)
                {
                    Log(15, "侧栏歌词帧计时器：暂停之后还在跑");
                    return false;
                }

                form.Engine.Play();
                PumpUntil(() => form.Engine.IsPlaying, 4000);
                PumpMessages(350);

                if (!form.LyricsFrameTimerRunningForTest)
                {
                    Log(15, "侧栏歌词帧计时器：继续播放之后没有恢复");
                    return false;
                }

                sidebar.ActiveTab = SidebarTab.Cover;
                PumpMessages(250);

                if (form.LyricsFrameTimerRunningForTest)
                {
                    Log(15, "侧栏歌词帧计时器：切到别的页之后还在跑");
                    return false;
                }

                sidebar.ActiveTab = SidebarTab.Lyrics;
                PumpMessages(250);

                if (!form.LyricsFrameTimerRunningForTest)
                {
                    Log(15, "侧栏歌词帧计时器：切回歌词页之后没有恢复");
                    return false;
                }

                form.ApplySidebarLyricsAppearance(
                    new SidebarLyricsAppearance { FontSize = 12, LineGap = 10, Karaoke = false });
                PumpMessages(200);

                if (form.LyricsFrameTimerRunningForTest)
                {
                    Log(15, "侧栏歌词帧计时器：关掉侧栏扫色之后还在跑");
                    return false;
                }

                form.ApplySidebarLyricsAppearance(
                    new SidebarLyricsAppearance { FontSize = 12, LineGap = 10, Karaoke = true });
                PumpMessages(250);

                if (!form.LyricsFrameTimerRunningForTest)
                {
                    Log(15, "侧栏歌词帧计时器：重新开启侧栏扫色之后没有恢复");
                    return false;
                }

                form.Engine.Stop();
                PumpMessages(200);

                if (form.LyricsFrameTimerRunningForTest)
                {
                    Log(15, "侧栏歌词帧计时器：停止播放之后还在跑");
                    return false;
                }

                Log(15, "侧栏歌词帧计时器正常：不需要桌面歌词在跑；暂停 / 切页 / 关扫色 / 停止即停，恢复后重新启动");
                return true;
            }
            catch (Exception ex)
            {
                Log(15, "侧栏歌词帧计时器检查失败: " + ex.Message);
                return false;
            }
            finally
            {
                try { form.Engine.Stop(); } catch (Exception) { }
                form.ApplySidebarLyricsAppearance(oldAppearance);
                form.SetDesktopLyricsKaraoke(oldDesktopKaraoke);
                form.SetDesktopLyricsEnabled(oldDesktopEnabled, announce: false);
                if (!oldShowSidebar) SetMenuChecked(FindViewMenuItem(form, "显示侧栏"), false);
                form.SetWindowMode(oldWindowMode);
                TryDelete(wav);
            }
        }
    }
}

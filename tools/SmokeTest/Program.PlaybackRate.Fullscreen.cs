// 检查点 13：1.46.0 全屏浮条上的倍速显示。
//
// 复用已有的全屏进度条夹具：先让画面以 1.25 倍进全屏，确认浮条标签就是 1.25×；
// 再让浮条空闲收起后按快捷键，确认它会因为改速重新出现；到边界也点亮并显示当前值。
// 最上面一段只造浮条量版式，不需要真的进全屏。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckFullscreenRateLabelLayout()
        {
            using var bar = new FullscreenProgressBar();
            var screen = new Rectangle(0, 0, 1920, 1080);

            foreach (var dpi in new[] { 96, 120 })
            {
                bar.FitTo(screen, dpi);
                bar.UpdateRate(1.25f);

                if (bar.RateText != "倍速 1.25×")
                {
                    Log(13, $"全屏倍速：标签文字是「{bar.RateText}」，期望「倍速 1.25×」");
                    return false;
                }

                var label = bar.RateLabelBounds;
                var transport = bar.Transport.Bounds;

                if (label.Width <= 0 ||
                    label.Left < transport.Right ||
                    label.Right > bar.ClientSize.Width ||
                    label.Top < 0 || label.Bottom > bar.ClientSize.Height)
                {
                    Log(13, $"全屏倍速：{dpi} DPI 下倍速标签越界或压住播放按钮"
                            + $"（标签 {label}，按钮 {transport}，客户区 {bar.ClientSize}）");
                    return false;
                }
            }

            bar.ApplyPalette(Themes.Light);

            if (bar.RateLabelForeColor != Themes.Light.TransportFore)
            {
                Log(13, "全屏倍速：浅色主题下标签颜色没有跟随 TransportFore");
                return false;
            }

            bar.ApplyPalette(Themes.Dark);

            if (bar.RateLabelForeColor != Themes.Dark.TransportFore)
            {
                Log(13, "全屏倍速：深色主题下标签颜色没有跟随 TransportFore");
                return false;
            }

            return true;
        }

        /// <summary>进全屏之前先把速度设成 1.25，验"进全屏时显示的是当前速度，不是写死 1×"。</summary>
        private static bool PrepareFullscreenRateForTest(播放器.MainForm form)
        {
            if (!CheckFullscreenRateLabelLayout()) return false;

            if (!form.ProcessShortcut(Keys.Control | Keys.D0) ||
                form.LastCommand != PlayerCommandId.RateReset ||
                !form.ProcessShortcut(Keys.Control | Keys.Up) ||
                form.LastCommand != PlayerCommandId.RateUp ||
                Math.Abs(form.Engine.Rate - 1.25f) > 0.02f)
            {
                Log(13, "全屏倍速：进全屏前把速度设成 1.25 失败"
                        + $"（速度 {form.Engine.Rate}，LastCommand={form.LastCommand?.ToString() ?? "没有"}）");
                return false;
            }

            return true;
        }

        /// <summary>全屏进度条已经在舞台上时调用：核对初始值、自动点亮、实时刷新与边界反馈。</summary>
        private static bool CheckFullscreenRateFeedback(播放器.MainForm form, FullscreenProgressBar bar)
        {
            if (bar.RateText != "倍速 1.25×")
            {
                Log(13, $"全屏倍速：以 1.25 倍进全屏后，浮条上写的是「{bar.RateText}」"
                        + "（说明它没有读当前速度，或者硬编码了 1×）");
                return false;
            }

            // 空闲收起，再按一个真实快捷键：浮条应自动回来，并显示新速度。
            bar.ForceIdleForTest();

            if (bar.Visible)
            {
                Log(13, "全屏倍速：验证自动点亮前，浮条没有被空闲计时收起");
                return false;
            }

            if (!form.ProcessShortcut(Keys.Control | Keys.Down) ||
                form.LastCommand != PlayerCommandId.RateDown)
            {
                Log(13, "全屏倍速：浮条收起后按 Ctrl+↓ 没有执行「减速一档」");
                return false;
            }

            PumpMessages(80);

            if (!bar.Visible)
            {
                Log(13, "全屏倍速：按快捷键改了速度，收起中的浮条没有自动亮起来");
                return false;
            }

            if (bar.RateText != "倍速 1×" || Math.Abs(form.Engine.Rate - 1.0f) > 0.02f)
            {
                Log(13, $"全屏倍速：按 Ctrl+↓ 后浮条写「{bar.RateText}」、引擎速度 {form.Engine.Rate}，"
                        + "期望「倍速 1×」/ 1.0");
                return false;
            }

            // 已经显示的浮条上连续改速，标签必须跟着变。
            foreach (var expected in new[] { 1.25f, 1.5f, 2.0f })
            {
                if (!form.ProcessShortcut(Keys.Control | Keys.Up) ||
                    form.LastCommand != PlayerCommandId.RateUp ||
                    Math.Abs(form.Engine.Rate - expected) > 0.02f)
                {
                    Log(13, $"全屏倍速：连续按 Ctrl+↑ 没有到 {expected} 倍（现在 {form.Engine.Rate}）");
                    return false;
                }
            }

            if (bar.RateText != "倍速 2×")
            {
                Log(13, $"全屏倍速：改到 2 倍后浮条标签还是「{bar.RateText}」");
                return false;
            }

            // 到顶：不改变速度，但也要点亮浮条显示当前值；边界说明仍在状态栏。
            bar.ForceIdleForTest();

            if (bar.Visible)
            {
                Log(13, "全屏倍速：验上边界前，浮条没有被空闲计时收起");
                return false;
            }

            if (!form.ProcessShortcut(Keys.Control | Keys.Up) ||
                form.LastCommand != PlayerCommandId.RateUp ||
                Math.Abs(form.Engine.Rate - 2.0f) > 0.02f)
            {
                Log(13, "全屏倍速：2 倍时再按 Ctrl+↑ 没有进入命令 / 速度被改了");
                return false;
            }

            PumpMessages(80);

            if (!bar.Visible || bar.RateText != "倍速 2×" ||
                !form.StatusText.Contains("没有更高的预设速度（当前 2 倍）", StringComparison.Ordinal))
            {
                Log(13, "全屏倍速：到上边界按 Ctrl+↑ 之后，浮条可见性 / 标签 / 状态栏说明不对"
                        + $"（可见={bar.Visible}，标签「{bar.RateText}」，状态「{form.StatusText}」）");
                return false;
            }

            if (!form.ProcessShortcut(Keys.Control | Keys.D0) ||
                form.LastCommand != PlayerCommandId.RateReset ||
                Math.Abs(form.Engine.Rate - 1.0f) > 0.02f ||
                bar.RateText != "倍速 1×")
            {
                Log(13, "全屏倍速：Ctrl+0 之后没有恢复 1×，或浮条标签没跟着变");
                return false;
            }

            Log(13, "全屏倍速正常：浮条显示当前倍速，进全屏读的是当前值，收起的浮条会被改速命令点亮，"
                    + "连续改速 / 到上边界标签跟着变，Ctrl+0 回到 1×");
            return true;
        }
    }
}

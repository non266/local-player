using System;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器
{
    /// <summary>
    /// 倍速这块的界面规则（1.46.0；1.51.0 加“忘记此文件的倍速”）：六个预设 + 顶部四个动作，
    /// 以及加 / 减 / 恢复命令的落地。引擎和设置仍只通过 <see cref="SetRate"/> 这一个写入口。
    /// </summary>
    public partial class MainForm : Form
    {
        private ToolStripMenuItem? _menuRateUp;
        private ToolStripMenuItem? _menuRateDown;
        private ToolStripMenuItem? _menuRateReset;
        private ToolStripMenuItem? _menuRateForget;

        private (ToolStripMenuItem Item, float Rate)[] _ratePresets = Array.Empty<(ToolStripMenuItem, float)>();

        /// <summary>测试用：四个倍速动作菜单项（加载后一定存在）。</summary>
        internal ToolStripMenuItem? MenuRateUp => _menuRateUp;

        internal ToolStripMenuItem? MenuRateDown => _menuRateDown;

        internal ToolStripMenuItem? MenuRateReset => _menuRateReset;

        /// <summary>测试用：「忘记此文件的倍速」。</summary>
        internal ToolStripMenuItem? MenuRateForget => _menuRateForget;

        /// <summary>测试用：「播放速度」子菜单（四个动作 + 六个预设都在里面）。</summary>
        internal ToolStripMenuItem RateMenu => menuRate;

        /// <summary>测试用：状态栏右侧那个倍速小标签现在的文字。</summary>
        internal string RateStatusLabelText => lblRate.Text ?? string.Empty;

        /// <summary>测试用：六个预设菜单项的数量（应与 <see cref="PlaybackRate.Presets"/> 一致）。</summary>
        internal int RatePresetMenuCount => _ratePresets.Length;

        /// <summary>测试用：现在有几个预设被勾中（正常应恰好一个）。</summary>
        internal int CheckedRatePresetCount
        {
            get
            {
                var count = 0;

                foreach (var (item, _) in _ratePresets)
                {
                    if (item.Checked) count++;
                }

                return count;
            }
        }

        /// <summary>测试用：某个预设档位当前是不是被勾选。</summary>
        internal bool IsRatePresetChecked(float rate)
        {
            foreach (var (item, preset) in _ratePresets)
            {
                if (Math.Abs(rate - preset) <= PlaybackRate.Tolerance) return item.Checked;
            }

            return false;
        }

        /// <summary>
        /// 建四个动作菜单项，插在「播放速度」六个预设的最上面，并把六个预设接上点击。
        /// <para>
        /// 预设仍留在 Designer 里、仍是单选设置；这里只用 <see cref="PlaybackRate.Presets"/>
        /// 把它们的值对上一次，免得菜单和快捷键各拿一份档位表。
        /// </para>
        /// </summary>
        private void ConfigurePlaybackRateMenu()
        {
            _menuRateUp = new ToolStripMenuItem("加速一档") { Name = "menuRateUp" };
            _menuRateDown = new ToolStripMenuItem("减速一档") { Name = "menuRateDown" };
            _menuRateReset = new ToolStripMenuItem("恢复正常速度") { Name = "menuRateReset" };
            _menuRateForget = new ToolStripMenuItem("忘记此文件的倍速") { Name = "menuRateForget" };

            menuRate.DropDownItems.Insert(0, _menuRateUp);
            menuRate.DropDownItems.Insert(1, _menuRateDown);
            menuRate.DropDownItems.Insert(2, _menuRateReset);
            menuRate.DropDownItems.Insert(3, _menuRateForget);
            menuRate.DropDownItems.Insert(4, new ToolStripSeparator());

            _menuRateForget.Click += (s, e) => ForgetCurrentRate();
            menuRate.DropDownOpening += (s, e) => RefreshForgetRateMenuState();
            RefreshForgetRateMenuState();

            var items = new[]
            {
                menuRateHalf,
                menuRate075,
                menuRateNormal,
                menuRate125,
                menuRate150,
                menuRate200
            };

            var presets = PlaybackRate.Presets;
            var count = Math.Min(items.Length, presets.Count);
            _ratePresets = new (ToolStripMenuItem, float)[count];

            for (var i = 0; i < count; i++)
            {
                var value = presets[i];
                _ratePresets[i] = (items[i], value);
                items[i].Click += (s, e) => SetRate(value);
            }
        }

        private void SetRate(float rate)
        {
            _engine.Rate = rate;
            _settings.Rate = _engine.Rate;
            RememberRateForCurrentFile(_engine.Rate);
            ApplyRateToMenu(_engine.Rate);
            RefreshForgetRateMenuState();
            SetStatus("播放速度：" + _engine.Rate.ToString("0.##") + " 倍");

            // 全屏时状态栏收起来；每一下倍速操作都让底部浮条亮起来显示新速度。
            _surfaces?.ShowRateFeedback(_engine.Rate);
        }

        private void ApplyRateToMenu(float rate)
        {
            foreach (var (item, preset) in _ratePresets)
                item.Checked = Math.Abs(rate - preset) <= PlaybackRate.Tolerance;

            lblRate.Text = rate.ToString("0.##") + "x";
        }

        /// <summary>加 / 减一档；到边界不改任何状态，只说明当前已没有下一档。</summary>
        private void StepRate(bool faster)
        {
            var current = _engine.Rate;

            if (faster)
            {
                if (PlaybackRate.TryFaster(current, out var fasterRate))
                {
                    SetRate(fasterRate);
                    return;
                }
            }
            else if (PlaybackRate.TrySlower(current, out var slowerRate))
            {
                SetRate(slowerRate);
                return;
            }

            SetStatus("没有" + (faster ? "更高" : "更低") + "的预设速度（当前 "
                      + current.ToString("0.##") + " 倍）");

            // 没有改速度也点亮浮条：全屏按下边界键时至少能看到当前值，不是毫无反应。
            _surfaces?.ShowRateFeedback(current);
        }

        private void ResetRate() => SetRate(PlaybackRate.Normal);

        /// <summary>全局默认速度必须是引擎能接受的值；历史里损坏的设置不阻止打开媒体。</summary>
        private float DefaultRate()
        {
            var rate = _settings.Rate;
            if (float.IsNaN(rate) || float.IsInfinity(rate) || rate <= 0) return PlaybackRate.Normal;
            return Math.Clamp(rate, 0.25f, 4.0f);
        }

        /// <summary>这个文件现在该用的速度：有效的文件覆盖优先，否则全局默认。不写历史、不改默认。</summary>
        private float EffectiveRateForPath(string? path)
        {
            if (!string.IsNullOrWhiteSpace(path) &&
                Adjustments.Get(path).Rate is float remembered &&
                PlaybackHistory.IsValidRememberedRate(remembered))
                return remembered;

            return DefaultRate();
        }

        /// <summary>
        /// 打开媒体前应用有效速度（由 Opening 在 Open 之前调用）。自动恢复绝不能走
        /// <see cref="SetRate"/>：那样会把老文件的覆盖值当成新的全局默认，也会立刻写一条新记忆。
        /// </summary>
        private void ApplyRateForOpening(string path)
        {
            var rate = EffectiveRateForPath(path);
            _engine.Rate = rate;
            ApplyRateToMenu(rate);
            RefreshForgetRateMenuState();
        }

        private bool CanRememberRatePath(string? path) =>
            !string.IsNullOrWhiteSpace(path) &&
            _engine.HasMedia &&
            !MediaFormats.IsLocationUri(path);

        /// <summary>用户在播放中明确改速：当前可记文件存一份覆盖，同时仍更新全局默认。</summary>
        private void RememberRateForCurrentFile(float rate)
        {
            var path = _track.Path;
            if (CanRememberRatePath(path)) Adjustments.RecordRate(path, rate);
        }

        private bool HasCurrentFileRateOverride()
        {
            var path = _track.Path;
            if (!CanRememberRatePath(path)) return false;
            return Adjustments.Get(path).Rate.HasValue;
        }

        private void RefreshForgetRateMenuState()
        {
            if (_menuRateForget != null) _menuRateForget.Enabled = HasCurrentFileRateOverride();
        }

        /// <summary>只删这个文件的覆盖，回到全局默认；不改默认，也不碰别的按文件记忆。</summary>
        private void ForgetCurrentRate()
        {
            var path = _track.Path;
            if (!CanRememberRatePath(path) || !Adjustments.Get(path).Rate.HasValue) return;

            Adjustments.ForgetRate(path);

            var fallback = DefaultRate();
            _engine.Rate = fallback;
            ApplyRateToMenu(fallback);
            RefreshForgetRateMenuState();
            SetStatus("已让此文件跟随默认播放速度（" + fallback.ToString("0.##") + " 倍）");
            _surfaces?.ShowRateFeedback(fallback);
        }
    }
}

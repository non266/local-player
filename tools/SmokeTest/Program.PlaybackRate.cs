// 检查点 22 / 36：1.46.0 倍速快捷键。
//
// 规则（六档、容差、不环绕）是纯函数，先单独断言；命令目录再核对 36 条 / 37 个键；
// 真窗体上走真实 ProcessCmdKey / 菜单 / 菜单勾选 / 状态栏，最后验一条自定义键。
// 全屏浮条显示另见 Program.PlaybackRate.Fullscreen.cs，仍挂在第 13 项里。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckPlaybackRateRules()
        {
            var expected = new[] { 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 2.0f };
            var presets = PlaybackRate.Presets;

            if (presets.Count != expected.Length)
            {
                Log(22, $"倍速规则：档位应有 {expected.Length} 个，现在是 {presets.Count} 个");
                return false;
            }

            for (var i = 0; i < expected.Length; i++)
            {
                if (Math.Abs(presets[i] - expected[i]) > 0.0001f)
                {
                    Log(22, $"倍速规则：第 {i + 1} 档是 {presets[i]}，期望 {expected[i]}");
                    return false;
                }
            }

            for (var i = 0; i < expected.Length; i++)
            {
                var current = expected[i];

                var hasNext = i < expected.Length - 1;
                var moved = PlaybackRate.TryFaster(current, out var faster);

                if (moved != hasNext || Math.Abs(faster - (hasNext ? expected[i + 1] : current)) > 0.0001f)
                {
                    Log(22, $"倍速规则：从 {current} 加速得到 {faster}（moved={moved}），"
                            + $"期望 {(hasNext ? expected[i + 1].ToString() : current + " / 无动作")}");
                    return false;
                }

                var hasPrevious = i > 0;
                moved = PlaybackRate.TrySlower(current, out var slower);

                if (moved != hasPrevious || Math.Abs(slower - (hasPrevious ? expected[i - 1] : current)) > 0.0001f)
                {
                    Log(22, $"倍速规则：从 {current} 减速得到 {slower}（moved={moved}），"
                            + $"期望 {(hasPrevious ? expected[i - 1].ToString() : current + " / 无动作")}");
                    return false;
                }
            }

            var steps = new (float Current, bool UpMoved, float UpNext, bool DownMoved, float DownNext)[]
            {
                (0.25f, true, 0.5f, false, 0.25f),
                (0.6f, true, 0.75f, true, 0.5f),
                (1.1f, true, 1.25f, true, 1.0f),
                (1.245f, true, 1.5f, true, 1.0f),
                (1.76f, true, 2.0f, true, 1.5f),
                (2.1f, false, 2.1f, true, 2.0f),
                (3.0f, false, 3.0f, true, 2.0f),
                (4.0f, false, 4.0f, true, 2.0f)
            };

            foreach (var step in steps)
            {
                var upMoved = PlaybackRate.TryFaster(step.Current, out var up);
                var downMoved = PlaybackRate.TrySlower(step.Current, out var down);

                if (upMoved != step.UpMoved || Math.Abs(up - step.UpNext) > 0.0001f ||
                    downMoved != step.DownMoved || Math.Abs(down - step.DownNext) > 0.0001f)
                {
                    Log(22, $"倍速规则：当前 {step.Current} 的加减档是 {up} / {down}（{upMoved} / {downMoved}），"
                            + $"期望 {step.UpNext} / {step.DownNext}（{step.UpMoved} / {step.DownMoved}）");
                    return false;
                }
            }

            if (PlaybackRate.Normal != 1.0f ||
                !PlaybackRate.IsPreset(1.245f) || !PlaybackRate.IsPreset(1.0f) ||
                PlaybackRate.IsPreset(1.261f) || PlaybackRate.IsPreset(1.1f))
            {
                Log(22, "倍速规则：正常速度或档位识别不对（容差没有按 0.01 算）");
                return false;
            }

            Log(22, "倍速规则正常：六档顺序、相邻加减、边界无动作、不环绕、非档位落到相邻档，容差 0.01");
            return true;
        }

        private static bool CheckPlaybackRateCatalog()
        {
            var all = PlayerCommandCatalog.Defaults;
            var shortcutCount = all.Sum(definition => definition.DefaultShortcuts.Count);

            if (all.Count != 36 || shortcutCount != 37)
            {
                Log(22, $"倍速命令：命令目录应是 36 条 / 37 个默认键，现在是 {all.Count} 条 / {shortcutCount} 个键");
                return false;
            }

            var expected = new (PlayerCommandId Id, string Help, Keys Key, string Display)[]
            {
                (PlayerCommandId.RateUp, "播放速度加一档", Keys.Control | Keys.Up, "Ctrl+↑"),
                (PlayerCommandId.RateDown, "播放速度减一档", Keys.Control | Keys.Down, "Ctrl+↓"),
                (PlayerCommandId.RateReset, "恢复正常速度（1.0 倍）", Keys.Control | Keys.D0, "Ctrl+0")
            };

            foreach (var (id, help, key, display) in expected)
            {
                var matching = all.Where(definition => definition.Id == id).ToList();

                if (matching.Count != 1)
                {
                    Log(22, $"倍速命令：目录里「{id}」出现了 {matching.Count} 次");
                    return false;
                }

                var definition = matching[0];

                if (definition.Category != "播放控制" || !definition.ShowInHelp ||
                    definition.HelpText != help || definition.Checkable)
                {
                    Log(22, $"倍速命令：「{id}」的分组 / 帮助 / 勾选态不对"
                            + $"（{definition.Category} / {definition.HelpText} / checkable={definition.Checkable}）");
                    return false;
                }

                if (definition.DefaultShortcuts.Count != 1 || definition.DefaultShortcuts[0] != key ||
                    definition.MenuDisplay != display)
                {
                    Log(22, $"倍速命令：「{id}」的默认键 / 菜单显示不对"
                            + $"（{definition.Display} / {definition.MenuDisplay}）");
                    return false;
                }

                if (!PlayerCommandCatalog.TryMap(key, out var mapped) || mapped != id ||
                    ShortcutKeyText.Format(key) != display ||
                    !ShortcutKeyText.TryParse(display, out var parsed) || parsed != key)
                {
                    Log(22, $"倍速命令：「{display}」没有正确往返，或按下后映射到的不是「{id}」");
                    return false;
                }

                var blocked = new CommandAvailability(false, false, false, false, false, false);

                if (!PlayerCommandCatalog.CanExecute(id, blocked))
                {
                    Log(22, $"倍速命令：「{id}」在没媒体时被挡住，但六个预设菜单项一直可用");
                    return false;
                }
            }

            var effective = new Dictionary<PlayerCommandId, Keys[]>();

            foreach (var definition in all)
                effective[definition.Id] = definition.DefaultShortcuts.ToArray();

            if (ShortcutBinding.Validate(effective).Count != 0)
            {
                Log(22, "倍速命令：三组新默认键与原有出厂键 / 保留键撞车了");
                return false;
            }

            effective[PlayerCommandId.RateUp] = new[] { Keys.Space };

            if (ShortcutBinding.Validate(effective).Count == 0)
            {
                Log(22, "倍速命令：RateUp 撞上 Space，快捷键校验却没有报");
                return false;
            }

            effective[PlayerCommandId.RateUp] = new[] { Keys.F1 };

            if (ShortcutBinding.Validate(effective).Count == 0)
            {
                Log(22, "倍速命令：RateUp 撞上保留键 F1，快捷键校验却没有报");
                return false;
            }

            var cleared = ShortcutBinding.Resolve(new List<string> { "RateUp=" }, out var warnings);

            if (warnings.Count != 0 || !cleared.TryGetValue(PlayerCommandId.RateUp, out var clearedKeys) ||
                clearedKeys.Length != 0)
            {
                Log(22, "倍速命令：「RateUp=」没有解成「这条命令暂时没有键」");
                return false;
            }

            Log(22, "倍速命令正常：36 条命令 / 37 个键，三组默认键与菜单显示正确，"
                    + "始终可用，撞车 / 保留键 / 清空仍走现有校验");
            return true;
        }

        private static bool CheckPlaybackRateInMainForm()
        {
            var wav = Path.Combine(AppContext.BaseDirectory, "playback-rate.wav");

            try
            {
                WriteWav(wav, seconds: 30, frequency: 440);

                using var form = new 播放器.MainForm(Array.Empty<string>());
                form.Show();
                PumpMessages(250);

                if (!CheckPlaybackRateMenu(form)) return false;

                // ---- 没媒体：命令仍然可用，并立即写进设置 / 标签 / 菜单勾选 ----
                if (!form.ProcessShortcut(Keys.Control | Keys.D0) ||
                    form.LastCommand != PlayerCommandId.RateReset)
                {
                    Log(22, "倍速快捷键：没媒体时 Ctrl+0 没有走到「恢复正常速度」"
                            + $"（LastCommand={(form.LastCommand?.ToString() ?? "没有")}）");
                    return false;
                }

                if (!CheckPlaybackRateState(form, 1.0f, "1x", "播放速度：1 倍", "没媒体 Ctrl+0"))
                    return false;

                var upBefore = form.CommandExecutionCount(PlayerCommandId.RateUp);

                if (!form.ProcessShortcut(Keys.Control | Keys.Up) ||
                    form.LastCommand != PlayerCommandId.RateUp ||
                    form.CommandExecutionCount(PlayerCommandId.RateUp) != upBefore + 1)
                {
                    Log(22, "倍速快捷键：没媒体时 Ctrl+↑ 没有走到「加速一档」"
                            + $"（LastCommand={(form.LastCommand?.ToString() ?? "没有")}）");
                    return false;
                }

                if (!CheckPlaybackRateState(form, 1.25f, "1.25x", "播放速度：1.25 倍", "没媒体 Ctrl+↑"))
                    return false;

                if (!form.ProcessShortcut(Keys.Control | Keys.Down) ||
                    form.LastCommand != PlayerCommandId.RateDown)
                {
                    Log(22, "倍速快捷键：没媒体时 Ctrl+↓ 没有走到「减速一档」");
                    return false;
                }

                if (!CheckPlaybackRateState(form, 1.0f, "1x", "播放速度：1 倍", "没媒体 Ctrl+↓"))
                    return false;

                // ---- 菜单动作：点「加速一档」和按键是同一条命令 ----
                var menuUpBefore = form.CommandExecutionCount(PlayerCommandId.RateUp);

                if (!ClickMenuItem(form.MenuRateUp!) ||
                    form.LastCommand != PlayerCommandId.RateUp ||
                    form.CommandExecutionCount(PlayerCommandId.RateUp) != menuUpBefore + 1)
                {
                    Log(22, "倍速菜单：点「加速一档」没有走「加速一档」命令");
                    return false;
                }

                if (!CheckPlaybackRateState(form, 1.25f, "1.25x", "播放速度：1.25 倍", "菜单加速一档"))
                    return false;

                if (!form.ProcessShortcut(Keys.Control | Keys.D0)) return false;

                // ---- 有媒体：从 1.0 连续按到 2.0，再按一次不环绕 ----
                form.AddPathsForTest(new[] { wav });
                PumpMessages(120);

                if (!SendShortcut(form, Keys.Space) ||
                    !PumpUntil(() => form.Engine.HasMedia && form.Engine.IsPlaying, 15000))
                {
                    Log(22, "倍速快捷键：测试音频没有播起来");
                    return false;
                }

                if (!form.ProcessShortcut(Keys.Control | Keys.D0) ||
                    !CheckPlaybackRateState(form, 1.0f, "1x", "播放速度：1 倍", "有媒体归位"))
                {
                    return false;
                }

                foreach (var rate in new[] { 1.25f, 1.5f, 2.0f })
                {
                    if (!form.ProcessShortcut(Keys.Control | Keys.Up) ||
                        form.LastCommand != PlayerCommandId.RateUp ||
                        !CheckPlaybackRateState(form, rate, rate.ToString("0.##") + "x",
                            "播放速度：" + rate.ToString("0.##") + " 倍", "加速到 " + rate))
                    {
                        return false;
                    }
                }

                var atMaxBefore = form.CommandExecutionCount(PlayerCommandId.RateUp);

                if (!form.ProcessShortcut(Keys.Control | Keys.Up) ||
                    form.LastCommand != PlayerCommandId.RateUp ||
                    form.CommandExecutionCount(PlayerCommandId.RateUp) != atMaxBefore + 1)
                {
                    Log(22, "倍速快捷键：2.0 倍再按 Ctrl+↑ 没有进入命令（应该说明到顶，而不是按不动）");
                    return false;
                }

                if (!CheckPlaybackRateState(form, 2.0f, "2x", "没有更高的预设速度（当前 2 倍）", "上边界"))
                    return false;

                // ---- 从 2.0 连续按到 0.5，再按一次不环绕 ----
                foreach (var rate in new[] { 1.5f, 1.25f, 1.0f, 0.75f, 0.5f })
                {
                    if (!form.ProcessShortcut(Keys.Control | Keys.Down) ||
                        form.LastCommand != PlayerCommandId.RateDown ||
                        !CheckPlaybackRateState(form, rate, rate.ToString("0.##") + "x",
                            "播放速度：" + rate.ToString("0.##") + " 倍", "减速到 " + rate))
                    {
                        return false;
                    }
                }

                var atMinBefore = form.CommandExecutionCount(PlayerCommandId.RateDown);

                if (!form.ProcessShortcut(Keys.Control | Keys.Down) ||
                    form.LastCommand != PlayerCommandId.RateDown ||
                    form.CommandExecutionCount(PlayerCommandId.RateDown) != atMinBefore + 1)
                {
                    Log(22, "倍速快捷键：0.5 倍再按 Ctrl+↓ 没有进入命令（应该说明到底，而不是按不动）");
                    return false;
                }

                if (!CheckPlaybackRateState(form, 0.5f, "0.5x", "没有更低的预设速度（当前 0.5 倍）", "下边界"))
                    return false;

                // Ctrl+0 随时回到 1.0（上面是 0.5，不是已经正常）。
                if (!form.ProcessShortcut(Keys.Control | Keys.D0) ||
                    form.LastCommand != PlayerCommandId.RateReset ||
                    !CheckPlaybackRateState(form, 1.0f, "1x", "播放速度：1 倍", "恢复 1.0"))
                {
                    return false;
                }

                Log(22, "倍速快捷键正常：没媒体也能设；有媒体时三键改引擎 / 设置 / 状态栏 / 标签 / 六档勾选，"
                        + "菜单动作同一条命令，连续调到 2.0 / 0.5 后无动作且不环绕");
                return true;
            }
            finally
            {
                TryDelete(wav);
            }
        }

        private static bool CheckPlaybackRateMenu(播放器.MainForm form)
        {
            if (form.MenuRateUp == null || form.MenuRateDown == null || form.MenuRateReset == null ||
                form.RatePresetMenuCount != PlaybackRate.Presets.Count ||
                form.RateMenu.DropDownItems.Count != 3 + 1 + form.RatePresetMenuCount)
            {
                Log(22, "倍速菜单：「播放速度」子菜单不是 3 个动作 + 分隔线 + 6 个预设"
                        + $"（动作 {form.MenuRateUp != null}/{form.MenuRateDown != null}/{form.MenuRateReset != null}，"
                        + $"预设 {form.RatePresetMenuCount}，总项 {form.RateMenu.DropDownItems.Count}）");
                return false;
            }

            var items = form.RateMenu.DropDownItems;

            if (!ReferenceEquals(items[0], form.MenuRateUp) ||
                !ReferenceEquals(items[1], form.MenuRateDown) ||
                !ReferenceEquals(items[2], form.MenuRateReset) ||
                items[3] is not ToolStripSeparator ||
                items[4] is not ToolStripMenuItem firstPreset ||
                firstPreset.Text != "0.5 倍")
            {
                Log(22, "倍速菜单：动作没有排在最上面，或分隔线 / 原六个预设的顺序被改掉了");
                return false;
            }

            var expected = new (ToolStripMenuItem Item, string Text, string Key)[]
            {
                (form.MenuRateUp!, "加速一档", "Ctrl+↑"),
                (form.MenuRateDown!, "减速一档", "Ctrl+↓"),
                (form.MenuRateReset!, "恢复正常速度", "Ctrl+0")
            };

            foreach (var (item, text, key) in expected)
            {
                if (item.Text != text || item.ShortcutKeyDisplayString != key || item.CheckOnClick ||
                    !item.Enabled || !form.CommandBindings.Any(binding => ReferenceEquals(binding.Item, item)))
                {
                    Log(22, $"倍速菜单：「{text}」的文字 / 键串 / 可用性 / 命令绑定不对"
                            + $"（{item.Text} / {item.ShortcutKeyDisplayString} / 可点={item.Enabled}）");
                    return false;
                }
            }

            var help = form.BuildShortcutsText();

            foreach (var needle in new[]
                     {
                         "Ctrl+↑", "Ctrl+↓", "Ctrl+0",
                         "播放速度加一档", "播放速度减一档", "恢复正常速度（1.0 倍）"
                     })
            {
                if (!help.Contains(needle, StringComparison.Ordinal))
                {
                    Log(22, $"倍速菜单：F1 说明里没有「{needle}」");
                    return false;
                }
            }

            return true;
        }

        private static bool CheckPlaybackRateState(
            播放器.MainForm form, float expected, string label, string statusFragment, string context)
        {
            if (Math.Abs(form.Engine.Rate - expected) > 0.02f ||
                Math.Abs(form.Settings.Rate - expected) > 0.02f)
            {
                Log(22, $"倍速检查（{context}）：引擎 / 设置里的速度是 "
                        + $"{form.Engine.Rate} / {form.Settings.Rate}，期望 {expected}");
                return false;
            }

            if (form.RateStatusLabelText != label)
            {
                Log(22, $"倍速检查（{context}）：状态栏倍速标签是「{form.RateStatusLabelText}」，期望「{label}」");
                return false;
            }

            if (form.CheckedRatePresetCount != 1 || !form.IsRatePresetChecked(expected))
            {
                Log(22, $"倍速检查（{context}）：应该是 {expected} 这一档被勾中、恰好一个勾；"
                        + $"现在 {form.CheckedRatePresetCount} 个勾、{expected} 档"
                        + $"{(form.IsRatePresetChecked(expected) ? "已勾" : "未勾")}");
                return false;
            }

            if (!form.StatusText.Contains(statusFragment, StringComparison.Ordinal))
            {
                Log(22, $"倍速检查（{context}）：状态栏是「{form.StatusText}」，找不到「{statusFragment}」");
                return false;
            }

            return true;
        }

        /// <summary>改 RateUp 这条新命令的键：菜单提示 / F1 跟着变，新键执行、旧键不再映射。</summary>
        private static bool CheckPlaybackRateShortcutOverride()
        {
            var setup = AppSettings.Load();
            setup.ShortcutOverrides = new List<string> { "RateUp=Ctrl+Shift+Up" };
            setup.Save();

            using var form = new 播放器.MainForm(Array.Empty<string>());
            form.Show();
            PumpMessages(200);

            var item = form.MenuRateUp;

            if (item == null || item.ShortcutKeyDisplayString != "Ctrl+Shift+↑")
            {
                Log(36, "倍速改键：把 RateUp 改成 Ctrl+Shift+↑ 之后，菜单上写着「"
                        + (item?.ShortcutKeyDisplayString ?? "（没有绑定）") + "」");
                return false;
            }

            if (!form.BuildShortcutsText().Contains("Ctrl+Shift+↑", StringComparison.Ordinal))
            {
                Log(36, "倍速改键：F1 说明里没有新的 Ctrl+Shift+↑");
                return false;
            }

            if (!form.ProcessShortcut(Keys.Control | Keys.D0) ||
                !form.ProcessShortcut(Keys.Control | Keys.Shift | Keys.Up) ||
                form.LastCommand != PlayerCommandId.RateUp ||
                Math.Abs(form.Engine.Rate - 1.25f) > 0.02f)
            {
                Log(36, "倍速改键：按新键 Ctrl+Shift+↑ 没有执行「加速一档」"
                        + $"（LastCommand={(form.LastCommand?.ToString() ?? "没有")}，速度 {form.Engine.Rate}）");
                return false;
            }

            if (PlayerCommandCatalog.TryMap(Keys.Control | Keys.Up, out _) ||
                form.ProcessShortcut(Keys.Control | Keys.Up))
            {
                Log(36, "倍速改键：RateUp 改到 Ctrl+Shift+↑ 之后，旧键 Ctrl+↑ 还在动作");
                return false;
            }

            return true;
        }
    }
}

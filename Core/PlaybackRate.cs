using System;
using System.Collections.Generic;

namespace 播放器.Core
{
    /// <summary>
    /// 倍速档位：菜单里的六个单一选项与「加速 / 减速」快捷键共用这一份有序表。
    /// <para>
    /// 这里只回答"下一档是谁"，不碰引擎、不碰界面。只选相邻一档，不环绕、不跨档；
    /// 当前值可能来自旧设置里的任意数值，此时落到它上 / 下的第一档，不擅自归整。
    /// </para>
    /// <para>
    /// 比较用 0.01 的容差：VLC 报回来的速率可能带很小的浮点误差，菜单勾选（1.45.0 起）
    /// 用的也是这个容差。不这样的话，停在 1.25 倍时按「加速」可能被当成"不在档上"。
    /// </para>
    /// </summary>
    public static class PlaybackRate
    {
        /// <summary>正常速度（恢复命令的目标）。</summary>
        public const float Normal = 1.0f;

        /// <summary>与引擎报回来的速率比较时允许的误差。</summary>
        public const float Tolerance = 0.01f;

        private static readonly float[] _presets = { 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 2.0f };

        /// <summary>菜单里的六个档位，按从慢到快排序。</summary>
        public static IReadOnlyList<float> Presets => _presets;

        /// <summary>
        /// 加速一档：取严格大于当前值（计入容差）的第一档。
        /// 已是最高档或当前值在最高档之上时返回假，<paramref name="next"/> 保持当前值。
        /// </summary>
        public static bool TryFaster(float current, out float next)
        {
            foreach (var preset in _presets)
            {
                if (preset > current + Tolerance)
                {
                    next = preset;
                    return true;
                }
            }

            next = current;
            return false;
        }

        /// <summary>
        /// 减速一档：取严格小于当前值（计入容差）的第一档。
        /// 已是最低档或当前值在最低档之下时返回假，<paramref name="next"/> 保持当前值。
        /// </summary>
        public static bool TrySlower(float current, out float next)
        {
            for (var i = _presets.Length - 1; i >= 0; i--)
            {
                var preset = _presets[i];

                if (preset < current - Tolerance)
                {
                    next = preset;
                    return true;
                }
            }

            next = current;
            return false;
        }

        /// <summary>这个速率是不是六个档位之一（计入容差）。菜单勾选与测试都用它。</summary>
        public static bool IsPreset(float rate)
        {
            foreach (var preset in _presets)
            {
                if (Math.Abs(rate - preset) <= Tolerance) return true;
            }

            return false;
        }
    }
}

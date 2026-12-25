using 播放器.Core;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// 1.51.0：随机“上一个”的轨迹是对象身份、可回退、回退后新开一项才截前向支路；
        /// 删除 / 失败 / 容量与游标都由纯逻辑固定住，不依赖随机种子或真实播放。
        /// </summary>
        private static bool CheckPlaybackTrailRules()
        {
            var a = new PlaylistItem("trail-a.wav");
            var b = new PlaylistItem("trail-b.wav");
            var c = new PlaylistItem("trail-c.wav");
            var d = new PlaylistItem("trail-d.wav");
            // 同一路径的另一行：轨迹不能靠路径合并它们。
            var duplicate = new PlaylistItem("trail-a.wav");
            var trail = new PlaybackTrail();

            trail.Reset(a);
            trail.Record(b);
            trail.Record(c);

            if (trail.Count != 3 || trail.Cursor != 2 || !ReferenceEquals(trail.Current, c))
            {
                Log(6, "随机上一首轨迹：连续记录三首后游标不对（期望在第三首 c）");
                return false;
            }

            if (!trail.TryPeekPrevious(out var previous) || !ReferenceEquals(previous, b))
            {
                Log(6, "随机上一首轨迹：第一格回退不是刚听过的 b");
                return false;
            }

            if (!trail.MoveBack() || !ReferenceEquals(trail.Current, b) || !trail.CanGoBack ||
                !trail.TryPeekPrevious(out previous) || !ReferenceEquals(previous, a))
            {
                Log(6, "随机上一首轨迹：回退一格后没有继续指向更早的 a");
                return false;
            }

            // 回退到 b 后打开 d：b 前面的 a 保留，c 的旧前向支路丢掉。
            trail.Record(d);
            var snapshot = trail.Snapshot();

            if (snapshot.Count != 3 || !ReferenceEquals(snapshot[0], a) ||
                !ReferenceEquals(snapshot[1], b) || !ReferenceEquals(snapshot[2], d) ||
                trail.Cursor != 2)
            {
                Log(6, "随机上一首轨迹：回退后打开新项没有截掉旧前向支路或接错了位置");
                return false;
            }

            trail.Record(d);

            if (trail.Count != 3)
            {
                Log(6, "随机上一首轨迹：相邻同一项被记了两次");
                return false;
            }

            trail.Record(duplicate);

            if (trail.Count != 4 || trail.IndexOf(duplicate) != 3)
            {
                Log(6, "随机上一首轨迹：同路径的另一行被当成了同一项");
                return false;
            }

            trail.Remove(b);

            if (trail.Count != 3 || !ReferenceEquals(trail.Current, duplicate) ||
                trail.IndexOf(b) >= 0)
            {
                Log(6, "随机上一首轨迹：删除历史项后没有移走它，或当前项游标跑错");
                return false;
            }

            // 当前项被删除时丢掉它和它后面的前向支路，留它之前的。
            trail.MoveBack();
            trail.Remove(d);

            if (trail.Count != 1 || !ReferenceEquals(trail.Current, a) || trail.Cursor != 0)
            {
                Log(6, "随机上一首轨迹：删掉当前项后游标没有落到幸存的历史项");
                return false;
            }

            // 上限：只留最近 Capacity 项，游标落在最新项。
            var capped = new PlaybackTrail();
            var first = new PlaylistItem("first.wav");
            capped.Reset(first);

            for (var i = 0; i < PlaybackTrail.Capacity + 5; i++)
                capped.Record(new PlaylistItem($"cap-{i}.wav"));

            if (capped.Count != PlaybackTrail.Capacity || capped.Cursor != PlaybackTrail.Capacity - 1 ||
                capped.Snapshot().Any(item => ReferenceEquals(item, first)))
            {
                Log(6, "随机上一首轨迹：超过上限后没有只留最近 100 项，或游标不再指最新项");
                return false;
            }

            // RetainOnly 只留仍在当前列表里的，且已失效的当前项后面不保留旧前向支路。
            var prune = new PlaybackTrail();
            prune.Reset(a);
            prune.Record(b);
            prune.Record(c);
            prune.Record(d);
            prune.MoveBack();
            prune.RetainOnly(item => ReferenceEquals(item, a) || ReferenceEquals(item, c) ||
                                     ReferenceEquals(item, d));

            if (prune.Count != 3 || !ReferenceEquals(prune.Current, c) || prune.Cursor != 1)
            {
                Log(6, "随机上一首轨迹：列表剪枝后幸存历史 / 当前项的位置不对");
                return false;
            }

            prune.RetainOnly(item => ReferenceEquals(item, a));

            if (prune.Count != 1 || !ReferenceEquals(prune.Current, a) || prune.CanGoBack)
            {
                Log(6, "随机上一首轨迹：只剩一项时仍声称还能继续回退");
                return false;
            }

            return true;
        }
    }
}

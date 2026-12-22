using System;
using System.Collections.Generic;

namespace 播放器.Core
{
    /// <summary>
    /// 一次播放列表会话的快照（1.37.0）。
    /// <para>
    /// 存的是<b>列表本身</b>，不是"播放到哪一秒"：路径顺序、当前项、排序依据、
    /// 当前歌单名与「未保存」标记。播放位置仍由 <c>history.json</c> 管，两者不混在一起。
    /// </para>
    /// <para>
    /// 这个类型只描述数据，不碰磁盘；读写在 <see cref="SessionSnapshotStore"/> 里。
    /// </para>
    /// </summary>
    public sealed class SessionSnapshot
    {
        /// <summary>
        /// 当前格式版本。1 = 只有路径；2 = 增加稀疏的标题 / 歌手元数据；
        /// 3 = 再带下一首队列路径与播放列表筛选词（1.49.0）。
        /// 读取时接受 1 / 2 / 3，写只写 3；更高版本按“不认识”忽略。
        /// </summary>
        public const int CurrentVersion = 3;

        public int Version { get; set; } = CurrentVersion;

        /// <summary>
        /// 只给带显示标题的条目（Meting / 网络流）保存标题与歌手。
        /// <para>
        /// 稀疏列表：只为需要显示的条目记一条，不复制整份路径；<see cref="Paths"/>
        /// 仍是顺序与身份的唯一来源。
        /// </para>
        /// </summary>
        public List<SessionItemMetadata> ItemMetadata { get; set; } = new List<SessionItemMetadata>();

        /// <summary>快照生成时间（UTC），恢复提示里显示给用户看。</summary>
        public DateTime SavedAtUtc { get; set; }

        /// <summary>当前列表对应的歌单名；空表示还没存成歌单。</summary>
        public string PlaylistName { get; set; } = string.Empty;

        /// <summary>
        /// 写这份草稿的进程令牌（<see cref="SessionProcessToken.Current"/>）。
        /// <para>
        /// 同一个进程里可能同时有多个主窗体（冒烟就是这样），它们写的草稿不该被另一个窗体
        /// 当成"上次崩溃的现场"。进程令牌每次进程启动都不同，所以真正的崩溃重启仍能恢复。
        /// </para>
        /// </summary>
        public string ProcessToken { get; set; } = string.Empty;

        /// <summary>保存时相对当前歌单有没有未保存的改动。</summary>
        public bool PlaylistModified { get; set; }

        /// <summary>
        /// 这份草稿是不是「关闭流程已经走完」时写的。
        /// <para>
        /// 正常关闭会把它置真；下次启动看到真就直接删掉，不再弹恢复提示。
        /// 异常退出留下的草稿是假，才需要比较 / 询问。这样即使关闭后删草稿失败，
        /// 也不会把一次正常关闭误报成崩溃。
        /// </para>
        /// </summary>
        public bool Finalized { get; set; }

        /// <summary>当前项索引；-1 表示没有。</summary>
        public int CurrentIndex { get; set; } = -1;

        /// <summary>保存时的排序依据（列表顺序已经按它排好，恢复时不再重排）。</summary>
        public PlaylistSortField SortField { get; set; }

        public bool SortDescending { get; set; }

        /// <summary>
        /// 下一首播放队列（队首→队尾，最多 20 条；1.49.0）。空数组表示没有队列；
        /// v1/v2 读出来是空数组，应用时清掉当前队列。
        /// </summary>
        public List<string> QueuePaths { get; set; } = new List<string>();

        /// <summary>播放列表筛选词（去首尾空白后的原字符串；1.49.0）。空串表示不筛。</summary>
        public string Filter { get; set; } = string.Empty;

        /// <summary>列表路径，原顺序、不去重。</summary>
        public List<string> Paths { get; set; } = new List<string>();

        public bool HasContent => Paths != null && Paths.Count > 0;

        /// <summary>
        /// 两份快照的路径序列是否相同（顺序、数量、重复项都要相同；路径不区分大小写）。
        /// <para>
        /// 只比路径是有意的：上次快照与草稿的索引 / 时间可能差几毫秒，那不值得再弹一次
        /// 恢复提示；名字与「未保存」标记变了也不影响"列表是不是同一份"。
        /// </para>
        /// </summary>
        public bool PathsEqual(SessionSnapshot? other) =>
            other != null && PathsEqual(Paths, other.Paths);

        /// <summary>
        /// 可恢复的整份会话状态是否相同：路径序列、队列顺序和筛选词都要一样。
        /// 草稿是否应被当作“已恢复 / 正常关闭”不能只看路径——只改了队列或筛词也必须提示。
        /// </summary>
        public bool StateEqual(SessionSnapshot? other) =>
            other != null &&
            PathsEqual(other) &&
            QueuePathsEqual(QueuePaths, other.QueuePaths) &&
            string.Equals(
                (Filter ?? string.Empty).Trim(),
                (other.Filter ?? string.Empty).Trim(),
                StringComparison.Ordinal);

        /// <summary>队列序列比较：顺序、数量、路径不区分大小写；null 当空表。</summary>
        public static bool QueuePathsEqual(
            IReadOnlyList<string>? left, IReadOnlyList<string>? right)
        {
            var a = left ?? Array.Empty<string>();
            var b = right ?? Array.Empty<string>();

            if (a.Count != b.Count) return false;

            for (var i = 0; i < a.Count; i++)
            {
                if (!string.Equals(a[i]?.Trim(), b[i]?.Trim(), StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            return true;
        }

        /// <summary>路径序列比较（null 当空表）。</summary>
        public static bool PathsEqual(IReadOnlyList<string>? left, IReadOnlyList<string>? right)
        {
            var a = left ?? Array.Empty<string>();
            var b = right ?? Array.Empty<string>();

            if (a.Count != b.Count) return false;

            for (var i = 0; i < a.Count; i++)
            {
                if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase)) return false;
            }

            return true;
        }
    }

    /// <summary>
    /// 会话快照里一条“只用于显示”的元数据。索引对应 <see cref="SessionSnapshot.Paths"/>，
    /// 标题 / 歌手为空时不需要写这一条。
    /// </summary>
    public sealed class SessionItemMetadata
    {
        public const int MaximumTitleLength = 512;
        public const int MaximumArtistLength = 256;

        public int Index { get; set; }

        public string Title { get; set; } = string.Empty;

        public string Artist { get; set; } = string.Empty;
    }

    /// <summary>
    /// 当前进程的会话令牌。每次启动生成一次，只用来区分"同一进程里的另一个主窗体"
    /// 与"上次进程崩溃留下的草稿"。
    /// </summary>
    public static class SessionProcessToken
    {
        private static int _activeWindows;

        public static string Current { get; } = Guid.NewGuid().ToString("N");

        /// <summary>当前进程里还活着的主窗体数（只用于区分"另一个窗体"与"上次崩溃"）。</summary>
        public static int ActiveWindowCount => System.Threading.Volatile.Read(ref _activeWindows);

        public static void EnterWindow() => System.Threading.Interlocked.Increment(ref _activeWindows);

        public static void LeaveWindow() => System.Threading.Interlocked.Decrement(ref _activeWindows);
    }

    /// <summary>异常退出后，对「要不要恢复草稿」的回答。</summary>
    public enum SessionRecoveryAnswer
    {
        /// <summary>丢弃草稿，保留当前列表。</summary>
        Discard,

        /// <summary>用草稿替换当前列表。</summary>
        Restore
    }

    /// <summary>
    /// 恢复草稿的询问。窗体弹真的 MessageBox，测试给一个假的就能把两支都走一遍。
    /// </summary>
    public interface ISessionRecoveryPrompter
    {
        SessionRecoveryAnswer Ask(SessionSnapshot snapshot, bool currentHasItems);
    }
}

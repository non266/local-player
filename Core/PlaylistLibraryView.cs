using System;
using System.Collections.Generic;
using System.Linq;

namespace 播放器.Core
{
    /// <summary>歌单窗口的排序方式（1.39.0）。</summary>
    public enum PlaylistSort
    {
        Custom,
        NameAsc,
        NameDesc,
        TracksDesc,
        ModifiedDesc,
        UsedDesc,
        SizeDesc
    }

    /// <summary>
    /// 歌单窗口的纯视图逻辑：过滤与排序，<b>不碰磁盘、不碰控件</b>。
    /// <para>
    /// 这样"搜出来的顺序对不对"可以脱离窗口直接推演；窗口只负责把结果画成行。
    /// 排序永远只影响显示，**不写 <c>歌单顺序.txt</c>、不改 m3u8**。
    /// </para>
    /// </summary>
    public static class PlaylistLibraryView
    {
        /// <summary>
        /// 按歌单名过滤：空格分隔多关键字，全部命中才算；不区分大小写。
        /// 空 / 全空白查询返回原样（保持传入顺序）。
        /// </summary>
        public static IReadOnlyList<SavedPlaylist> Filter(
            IEnumerable<SavedPlaylist> source, string? query)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            var all = source.ToList();
            var terms = (query ?? string.Empty)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Where(term => !string.IsNullOrWhiteSpace(term))
                .ToList();

            if (terms.Count == 0) return all;

            return all.Where(playlist => terms.All(term =>
                playlist.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase))).ToList();
        }

        /// <summary>
        /// 排序。<paramref name="lastUsed"/> 只在 <see cref="PlaylistSort.UsedDesc"/> 时使用；
        /// 返回 <c>null</c> 表示这份歌单从没被载入 / 保存过，回退到最后修改时间。
        /// </summary>
        public static IReadOnlyList<SavedPlaylist> Sort(
            IEnumerable<SavedPlaylist> source,
            PlaylistSort sort,
            Func<string, DateTime?>? lastUsed = null)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            var list = source.ToList();

            if (sort == PlaylistSort.Custom) return list;

            list.Sort((left, right) =>
            {
                var primary = sort switch
                {
                    PlaylistSort.NameAsc => PlaylistLibrary.CompareNatural(left.Name, right.Name),
                    PlaylistSort.NameDesc => PlaylistLibrary.CompareNatural(right.Name, left.Name),
                    PlaylistSort.TracksDesc => CompareTracks(left, right),
                    PlaylistSort.ModifiedDesc => right.ModifiedUtc.CompareTo(left.ModifiedUtc),
                    PlaylistSort.SizeDesc => right.Size.CompareTo(left.Size),
                    PlaylistSort.UsedDesc => UsedAt(right, lastUsed).CompareTo(UsedAt(left, lastUsed)),
                    _ => 0
                };

                if (primary != 0) return primary;

                // 同值时按自然名称，保证每次打开的顺序稳定（List.Sort 不是稳定排序）。
                var byName = PlaylistLibrary.CompareNatural(left.Name, right.Name);
                return byName != 0 ? byName : string.CompareOrdinal(left.Name, right.Name);
            });

            return list;
        }

        /// <summary>过滤 + 排序（窗口每次刷新走这一个出口）。</summary>
        public static IReadOnlyList<SavedPlaylist> Apply(
            IEnumerable<SavedPlaylist> source,
            string? query,
            PlaylistSort sort,
            Func<string, DateTime?>? lastUsed = null) =>
            Sort(Filter(source, query), sort, lastUsed);

        /// <summary>把设置文件里的字符串读回枚举；不认识的一律当自定义顺序。</summary>
        public static PlaylistSort ParseSort(string? value) =>
            Enum.TryParse<PlaylistSort>(value, ignoreCase: true, out var sort)
                ? sort
                : PlaylistSort.Custom;

        /// <summary>给下拉框 / 文档用的展示名。</summary>
        public static string DescribeSort(PlaylistSort sort) => sort switch
        {
            PlaylistSort.NameAsc => "名称 A→Z",
            PlaylistSort.NameDesc => "名称 Z→A",
            PlaylistSort.TracksDesc => "曲目数（多→少）",
            PlaylistSort.ModifiedDesc => "最后修改（新→旧）",
            PlaylistSort.UsedDesc => "最近使用（新→旧）",
            PlaylistSort.SizeDesc => "大小（大→小）",
            _ => "自定义顺序"
        };

        private static int CompareTracks(SavedPlaylist left, SavedPlaylist right)
        {
            var leftKnown = left.TrackCount >= 0;
            var rightKnown = right.TrackCount >= 0;

            // 读不出条目数的永远排最后，不管升 / 降。
            if (leftKnown != rightKnown) return leftKnown ? -1 : 1;
            if (!leftKnown) return 0;

            return right.TrackCount.CompareTo(left.TrackCount);
        }

        private static DateTime UsedAt(SavedPlaylist playlist, Func<string, DateTime?>? lastUsed) =>
            lastUsed?.Invoke(playlist.Name) ?? playlist.ModifiedUtc;
    }
}

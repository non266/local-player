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
    /// 歌单窗口的纯视图逻辑：过滤、排序与分组计数，<b>不碰磁盘、不碰控件</b>。
    /// <para>
    /// 这样"搜出来的顺序对不对"可以脱离窗口直接推演；窗口只负责把结果画成行。
    /// 排序永远只影响显示，**不写 <c>歌单顺序.txt</c>、不改 m3u8**。
    /// </para>
    /// </summary>
    public static class PlaylistLibraryView
    {
        /// <summary>
        /// 按歌单名 / 分组 / 标签过滤：空格分隔多关键字，全部命中才算；不区分大小写。
        /// 空 / 全空白查询返回原样（保持传入顺序）。
        /// <para>
        /// <paramref name="folder"/> 为 <c>null</c> 表示全部分组，空字符串表示未分组，
        /// 非空表示该分组及其后代。<paramref name="tag"/> 为 <c>null</c> 表示全部标签。
        /// </para>
        /// </summary>
        public static IReadOnlyList<SavedPlaylist> Filter(
            IEnumerable<SavedPlaylist> source, string? query,
            string? folder = null, string? tag = null)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            var all = source.ToList();
            var terms = (query ?? string.Empty)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Where(term => !string.IsNullOrWhiteSpace(term))
                .ToList();

            var wantedFolder = folder == null ? null : NormalizeFolderFilter(folder);
            var wantedTag = string.IsNullOrWhiteSpace(tag) ? null : NormalizeTagFilter(tag);

            return all.Where(playlist =>
                FolderMatches(playlist, wantedFolder) &&
                TagMatches(playlist, wantedTag) &&
                (terms.Count == 0 || terms.All(term => TermMatches(playlist, term)))).ToList();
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
            Func<string, DateTime?>? lastUsed = null,
            string? folder = null,
            string? tag = null) =>
            Sort(Filter(source, query, folder, tag), sort, lastUsed);

        /// <summary>一个歌单库分组及其歌单数（父分组包含后代）。</summary>
        public sealed class PlaylistFolderCount
        {
            internal PlaylistFolderCount(string path, int count)
            {
                Path = path;
                Count = count;
            }

            /// <summary>分组路径，例如 <c>电影/原声</c>。</summary>
            public string Path { get; }

            /// <summary>属于该分组或其后代的歌单数。</summary>
            public int Count { get; }
        }

        /// <summary>
        /// 列出所有非空分组（含祖先路径），父分组计数包含后代。
        /// 计数是歌单库总数，不随搜索 / 标签筛选变化；顺序为父在前、同层自然顺序。
        /// </summary>
        public static IReadOnlyList<PlaylistFolderCount> FolderCounts(
            IEnumerable<SavedPlaylist> source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            var counts = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);

            foreach (var playlist in source)
            {
                var folder = NormalizeFolderFilter(playlist.Folder);

                if (string.IsNullOrEmpty(folder)) continue;

                var parts = folder.Split('/');
                var prefix = string.Empty;

                foreach (var part in parts)
                {
                    prefix = prefix.Length == 0 ? part : prefix + "/" + part;

                    counts.TryGetValue(prefix, out var count);
                    counts[prefix] = count + 1;
                }
            }

            var result = counts
                .Select(pair => new PlaylistFolderCount(pair.Key, pair.Value))
                .ToList();

            result.Sort((left, right) =>
            {
                var byDepth = DepthOf(left.Path).CompareTo(DepthOf(right.Path));
                if (byDepth != 0) return byDepth;

                var byName = PlaylistLibrary.CompareNatural(left.Path, right.Path);
                return byName != 0 ? byName : string.CompareOrdinal(left.Path, right.Path);
            });

            return result;
        }

        /// <summary>没有分组的歌单数。</summary>
        public static int CountUnfiled(IEnumerable<SavedPlaylist> source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            return source.Count(playlist => string.IsNullOrEmpty(NormalizeFolderFilter(playlist.Folder)));
        }

        private static int DepthOf(string path) => path.Split('/').Length;

        private static string NormalizeFolderFilter(string? folder) =>
            (folder ?? string.Empty).Replace('\\', '/').Trim().Trim('/');

        private static string NormalizeTagFilter(string? tag) => (tag ?? string.Empty).Trim();

        private static bool FolderMatches(SavedPlaylist playlist, string? wantedFolder)
        {
            if (wantedFolder == null) return true;

            var folder = NormalizeFolderFilter(playlist.Folder);

            if (wantedFolder.Length == 0) return folder.Length == 0;

            return string.Equals(folder, wantedFolder, StringComparison.CurrentCultureIgnoreCase) ||
                   folder.StartsWith(wantedFolder + "/", StringComparison.CurrentCultureIgnoreCase);
        }

        private static bool TagMatches(SavedPlaylist playlist, string? wantedTag)
        {
            if (wantedTag == null) return true;

            return playlist.Tags.Any(tag =>
                string.Equals(tag, wantedTag, StringComparison.CurrentCultureIgnoreCase));
        }

        private static bool TermMatches(SavedPlaylist playlist, string term)
        {
            if (playlist.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)) return true;

            if (!string.IsNullOrEmpty(playlist.Folder) &&
                playlist.Folder.Contains(term, StringComparison.CurrentCultureIgnoreCase))
                return true;

            return playlist.Tags.Any(tag =>
                tag.Contains(term, StringComparison.CurrentCultureIgnoreCase));
        }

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

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace 播放器.Core
{
    /// <summary>播放书签库可点击列头的排序字段。</summary>
    public enum BookmarkLibrarySortField
    {
        FileName,
        Path,
        Time,
        Note
    }

    /// <summary>
    /// 播放书签库的纯视图逻辑：过滤、排序与文件数。<b>不碰控件、不碰磁盘</b>，
    /// 也不改传入的快照。搜索 / 排序只影响显示，书签的顺序与内容始终由存储决定。
    /// </summary>
    public static class BookmarkLibraryView
    {
        /// <summary>
        /// 空白分隔多个关键字，全部命中才算；每个词都可在该行的文件名、完整路径或备注中
        /// 找到（不区分当前文化的大小写）。空查询返回全部，保持传入顺序。
        /// </summary>
        public static IReadOnlyList<PlaybackBookmarkLibraryEntry> Filter(
            IEnumerable<PlaybackBookmarkLibraryEntry> source, string? query)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            var all = source.ToList();
            var terms = (query ?? string.Empty)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Where(term => !string.IsNullOrWhiteSpace(term))
                .ToList();

            if (terms.Count == 0) return all;

            return all.Where(entry =>
            {
                var haystack = FileNameOf(entry.FilePath) + "\n" + entry.FilePath + "\n" + entry.Bookmark.Note;
                return terms.All(term => haystack.Contains(term, StringComparison.CurrentCultureIgnoreCase));
            }).ToList();
        }

        /// <summary>
        /// 按字段升降序排列。主字段同值时保留固定的「路径 → 时间 → ID」次序，
        /// 所以同一份快照无论点几次列头都得到确定的排列。
        /// </summary>
        public static IReadOnlyList<PlaybackBookmarkLibraryEntry> Sort(
            IEnumerable<PlaybackBookmarkLibraryEntry> source,
            BookmarkLibrarySortField field, bool descending)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            var rows = source.ToList();
            rows.Sort((left, right) =>
            {
                var primary = field switch
                {
                    BookmarkLibrarySortField.FileName =>
                        PlaylistLibrary.CompareNatural(FileNameOf(left.FilePath), FileNameOf(right.FilePath)),
                    BookmarkLibrarySortField.Path =>
                        PlaylistLibrary.CompareNatural(left.FilePath, right.FilePath),
                    BookmarkLibrarySortField.Time => left.Bookmark.PositionMs.CompareTo(right.Bookmark.PositionMs),
                    BookmarkLibrarySortField.Note =>
                        StringComparer.CurrentCultureIgnoreCase.Compare(left.Bookmark.Note, right.Bookmark.Note),
                    _ => 0
                };

                if (primary != 0) return descending ? -primary : primary;
                return CompareTie(left, right);
            });

            return rows;
        }

        /// <summary>窗口刷新时走这一个出口：先过滤，再排序。</summary>
        public static IReadOnlyList<PlaybackBookmarkLibraryEntry> Apply(
            IEnumerable<PlaybackBookmarkLibraryEntry> source,
            string? query,
            BookmarkLibrarySortField field,
            bool descending) =>
            Sort(Filter(source, query), field, descending);

        /// <summary>当前快照涉及的不同本地文件数（路径不区分大小写）。</summary>
        public static int CountFiles(IEnumerable<PlaybackBookmarkLibraryEntry> source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));

            return source
                .Select(entry => entry.FilePath)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();
        }

        private static string FileNameOf(string path)
        {
            var name = Path.GetFileName(path);
            return name.Length == 0 ? path : name;
        }

        private static int CompareTie(PlaybackBookmarkLibraryEntry left, PlaybackBookmarkLibraryEntry right)
        {
            var byPath = PlaylistLibrary.CompareNatural(left.FilePath, right.FilePath);
            if (byPath != 0) return byPath;

            var byPathOrdinal = string.Compare(left.FilePath, right.FilePath, StringComparison.Ordinal);
            if (byPathOrdinal != 0) return byPathOrdinal;

            var byTime = left.Bookmark.PositionMs.CompareTo(right.Bookmark.PositionMs);
            return byTime != 0
                ? byTime
                : string.Compare(left.Bookmark.Id, right.Bookmark.Id, StringComparison.Ordinal);
        }
    }
}

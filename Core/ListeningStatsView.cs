using System;
using System.Collections.Generic;
using System.Linq;

namespace 播放器.Core
{
    public enum ListeningTrackSort
    {
        LastPlayed,
        Title,
        Artist,
        Plays,
        Duration,
        Path
    }

    /// <summary>统计窗口的曲目筛选 / 排序纯逻辑：空格分隔的多关键字必须全部命中。</summary>
    public static class ListeningStatsView
    {
        public static IReadOnlyList<ListeningTrackRecord> Tracks(
            IEnumerable<ListeningTrackRecord> source,
            string? query,
            ListeningTrackSort sort,
            bool descending)
        {
            var terms = (query ?? string.Empty)
                .Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim())
                .Where(t => t.Length > 0)
                .ToArray();

            IEnumerable<ListeningTrackRecord> filtered = source ?? Array.Empty<ListeningTrackRecord>();

            if (terms.Length > 0)
            {
                filtered = filtered.Where(track =>
                    terms.All(term =>
                        Contains(track.Title, term) ||
                        Contains(track.Artist, term) ||
                        Contains(track.Path, term)));
            }

            IOrderedEnumerable<ListeningTrackRecord> ordered = sort switch
            {
                ListeningTrackSort.Title => descending
                    ? filtered.OrderByDescending(t => t.Title, StringComparer.CurrentCultureIgnoreCase)
                    : filtered.OrderBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase),
                ListeningTrackSort.Artist => descending
                    ? filtered.OrderByDescending(t => t.Artist, StringComparer.CurrentCultureIgnoreCase)
                    : filtered.OrderBy(t => t.Artist, StringComparer.CurrentCultureIgnoreCase),
                ListeningTrackSort.Plays => descending
                    ? filtered.OrderByDescending(t => t.Plays)
                    : filtered.OrderBy(t => t.Plays),
                ListeningTrackSort.Duration => descending
                    ? filtered.OrderByDescending(t => t.Milliseconds)
                    : filtered.OrderBy(t => t.Milliseconds),
                ListeningTrackSort.Path => descending
                    ? filtered.OrderByDescending(t => t.Path, StringComparer.CurrentCultureIgnoreCase)
                    : filtered.OrderBy(t => t.Path, StringComparer.CurrentCultureIgnoreCase),
                _ => descending
                    ? filtered.OrderByDescending(t => t.LastPlayedUtc)
                    : filtered.OrderBy(t => t.LastPlayedUtc)
            };

            return ordered
                .ThenBy(t => t.Path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static bool Contains(string? value, string term) =>
            !string.IsNullOrEmpty(value) &&
            value.Contains(term, StringComparison.CurrentCultureIgnoreCase);
    }
}

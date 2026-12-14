using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

// 丢失媒体重新定位（1.44.0）。
//
// 只动"本地、找不到的媒体"：网络位置（UNC / 映射盘）不在这里探，流和光盘也不碰。
// 匹配只认完整文件名，而且必须是所选文件夹里唯一的一份——同名两份宁可让人换窄文件夹，
// 也不能悄悄选一个错的替进去。这里只算路径，不删 / 不移动任何文件。

namespace 播放器.Core
{
    /// <summary>一个文件夹里同名文件的情况。</summary>
    public enum RelocationMatchKind
    {
        NotFound,
        Unique,
        Ambiguous
    }

    /// <summary>列表里一个找不到的本地媒体。</summary>
    public sealed class MissingMediaItem
    {
        internal MissingMediaItem(int index, string oldPath, string fileName)
        {
            Index = index;
            OldPath = oldPath;
            FileName = fileName;
        }

        public int Index { get; }

        public string OldPath { get; }

        public string FileName { get; }
    }

    /// <summary>检查丢失项的结果：本地缺失项 + 没参与检查的非本地条目数。</summary>
    public sealed class MissingMediaScan
    {
        internal MissingMediaScan(
            IReadOnlyList<MissingMediaItem> items, int skippedNonLocal, bool cancelled)
        {
            Items = items;
            SkippedNonLocal = skippedNonLocal;
            Cancelled = cancelled;
        }

        public IReadOnlyList<MissingMediaItem> Items { get; }

        /// <summary>网络位置 / 流 / 光盘 / 空路径：本轮没检查的条数。</summary>
        public int SkippedNonLocal { get; }

        /// <summary>检查中途被取消（<see cref="Items"/> 可能不完整）。</summary>
        public bool Cancelled { get; }
    }

    /// <summary>一次递归扫描候选文件夹的结果。</summary>
    public sealed class RelocationFolderScan
    {
        internal RelocationFolderScan(
            IReadOnlyList<string> files,
            bool truncated,
            bool cancelled,
            string? error)
        {
            Files = files;
            Truncated = truncated;
            Cancelled = cancelled;
            Error = error;
        }

        public IReadOnlyList<string> Files { get; }

        /// <summary>触到了层数 / 文件数上限，结果不完整。</summary>
        public bool Truncated { get; }

        public bool Cancelled { get; }

        /// <summary>根文件夹打不开 / 不是本地文件夹时的原因。</summary>
        public string? Error { get; }

        public bool Complete => Error == null && !Truncated && !Cancelled;
    }

    /// <summary>一个缺失项在候选文件夹里的匹配结果。</summary>
    public sealed class RelocationCandidate
    {
        internal RelocationCandidate(
            MissingMediaItem missing, RelocationMatchKind kind, string? newPath, int matchCount)
        {
            Missing = missing;
            Kind = kind;
            NewPath = newPath;
            MatchCount = matchCount;
        }

        public MissingMediaItem Missing { get; }

        public RelocationMatchKind Kind { get; }

        /// <summary>唯一匹配时是找到的路径；其余情况为 <c>null</c>。</summary>
        public string? NewPath { get; }

        public int MatchCount { get; }

        public bool CanApply => Kind == RelocationMatchKind.Unique && !string.IsNullOrWhiteSpace(NewPath);
    }

    public static class PlaylistRelocation
    {
        /// <summary>
        /// 找出本地找不到的条目。<paramref name="exists"/> 可注入（测试用）；默认是
        /// <see cref="File.Exists(string)"/>。网络路径在调用它之前就被跳过，绝不对 SMB 同步探查。
        /// </summary>
        public static MissingMediaScan FindMissing(
            IReadOnlyList<PlaylistItem> items,
            Func<string, bool>? exists = null,
            CancellationToken token = default)
        {
            var missing = new List<MissingMediaItem>();
            var skipped = 0;
            var probe = exists ?? File.Exists;

            if (items != null)
            {
                for (var i = 0; i < items.Count; i++)
                {
                    if (token.IsCancellationRequested)
                        return new MissingMediaScan(missing, skipped, true);

                    var path = items[i]?.FilePath;

                    if (string.IsNullOrWhiteSpace(path) ||
                        MediaFormats.IsLocationUri(path) ||
                        MediaFormats.IsNetworkPath(path))
                    {
                        skipped++;
                        continue;
                    }

                    bool present;

                    try
                    {
                        present = probe(path!);
                    }
                    catch (Exception)
                    {
                        present = false;
                    }

                    if (present) continue;

                    missing.Add(new MissingMediaItem(i, path!, FileNameOf(path!)));
                }
            }

            return new MissingMediaScan(missing, skipped, false);
        }

        /// <summary>
        /// 后台扫描一个本地文件夹里的媒体文件（不建索引、不跟目录联接 / 符号链接）。
        /// <b>阻塞调用</b>：窗口负责放到线程池上，并可以取消。
        /// </summary>
        public static RelocationFolderScan ScanFolder(
            string? folder, CancellationToken token, Action<int>? progress = null)
        {
            if (string.IsNullOrWhiteSpace(folder))
                return new RelocationFolderScan(Array.Empty<string>(), false, false, "没有选择文件夹");

            if (MediaFormats.IsNetworkPath(folder))
            {
                return new RelocationFolderScan(
                    Array.Empty<string>(), false, false, "只支持本地文件夹，不搜索网络位置");
            }

            try
            {
                if (!Directory.Exists(folder))
                {
                    return new RelocationFolderScan(
                        Array.Empty<string>(), false, false, "文件夹不存在或当前不可用");
                }
            }
            catch (Exception)
            {
                return new RelocationFolderScan(
                    Array.Empty<string>(), false, false, "文件夹不可用");
            }

            var found = 0;
            var result = MediaScanner.Walk(
                folder,
                MediaScanLimits.LocalBounded(),
                token,
                _ =>
                {
                    found++;
                    progress?.Invoke(found);
                });

            return new RelocationFolderScan(result.Files, result.Truncated, result.Cancelled, null);
        }

        /// <summary>把缺失项与扫描到的文件按完整文件名（不区分大小写）匹配。</summary>
        public static IReadOnlyList<RelocationCandidate> Match(
            IReadOnlyList<MissingMediaItem> missing, IReadOnlyList<string> candidateFiles)
        {
            var byName = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            if (candidateFiles != null)
            {
                foreach (var file in candidateFiles)
                {
                    if (string.IsNullOrWhiteSpace(file)) continue;

                    var name = FileNameOf(file);
                    if (name.Length == 0) continue;

                    if (!byName.TryGetValue(name, out var list))
                    {
                        list = new List<string>();
                        byName[name] = list;
                    }

                    list.Add(file);
                }
            }

            var result = new List<RelocationCandidate>();

            if (missing != null)
            {
                foreach (var item in missing)
                {
                    if (item.FileName.Length == 0 ||
                        !byName.TryGetValue(item.FileName, out var matches) ||
                        matches.Count == 0)
                    {
                        result.Add(new RelocationCandidate(
                            item, RelocationMatchKind.NotFound, null, 0));
                        continue;
                    }

                    result.Add(matches.Count == 1
                        ? new RelocationCandidate(
                            item, RelocationMatchKind.Unique, matches[0], 1)
                        : new RelocationCandidate(
                            item, RelocationMatchKind.Ambiguous, null, matches.Count));
                }
            }

            return result;
        }

        private static string FileNameOf(string path)
        {
            try
            {
                return Path.GetFileName(path) ?? string.Empty;
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }
    }
}

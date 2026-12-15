using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

// 丢失媒体重新定位（1.44.0；1.45.0 起支持多个搜索文件夹与同名多份人工选择）。
//
// 只动"本地、找不到的媒体"：网络位置（UNC / 映射盘）不在这里探，流和光盘也不碰。
// 匹配只认完整文件名：唯一的一份自动带上；同名多份只列出全部路径，必须由人明确选一份，
// 程序不会按大小 / 时间 / 顺序猜。这里只算路径，不删 / 不移动任何文件。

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
            MissingMediaItem missing,
            RelocationMatchKind kind,
            IReadOnlyList<string> matches,
            string? newPath)
        {
            Missing = missing;
            Kind = kind;
            Matches = matches ?? Array.Empty<string>();
            NewPath = newPath;
        }

        public MissingMediaItem Missing { get; }

        public RelocationMatchKind Kind { get; }

        /// <summary>这个文件名在所有已加入搜索范围里的全部匹配路径（按路径排序）。</summary>
        public IReadOnlyList<string> Matches { get; }

        /// <summary>
        /// 唯一匹配时是找到的路径；同名多份在人工选择之前为 <c>null</c>，选择后是选中的那条。
        /// </summary>
        public string? NewPath { get; }

        public int MatchCount => Matches.Count;

        public bool CanApply =>
            Kind != RelocationMatchKind.NotFound && !string.IsNullOrWhiteSpace(NewPath);

        /// <summary>
        /// 同名多份里人工指定一份。只接受 <see cref="Matches"/> 里已有的路径（不区分大小写），
        /// 否则返回 <c>null</c>；不自动挑第一项，也不原地修改这个对象。
        /// </summary>
        public RelocationCandidate? WithChoice(string? newPath)
        {
            if (Kind != RelocationMatchKind.Ambiguous || string.IsNullOrWhiteSpace(newPath))
            {
                return null;
            }

            var matched = Matches.FirstOrDefault(path =>
                string.Equals(path, newPath, StringComparison.OrdinalIgnoreCase));

            if (matched == null) return null;

            return new RelocationCandidate(Missing, Kind, Matches, matched);
        }
    }

    /// <summary>候选文件的可读信息：只用于让人辨认，不参与匹配。</summary>
    public sealed class RelocationFileDetails
    {
        internal RelocationFileDetails(string path, long size, DateTime lastWriteTimeUtc)
        {
            Path = path;
            Size = size;
            LastWriteTimeUtc = lastWriteTimeUtc;
        }

        public string Path { get; }

        public long Size { get; }

        public DateTime LastWriteTimeUtc { get; }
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
            string? folder, CancellationToken token, Action<int>? progress = null) =>
            ScanRoot(folder, RelocationScope.MaxFiles, token, progress);

        /// <summary>
        /// 按「搜索范围还剩多少文件额度」扫描一个新根。仍限 32 层、不跟重解析点；
        /// 超过 <paramref name="remainingFiles"/> 就截断并留下已经找到的文件。
        /// </summary>
        public static RelocationFolderScan ScanRoot(
            string? folder, int remainingFiles, CancellationToken token, Action<int>? progress = null)
        {
            if (string.IsNullOrWhiteSpace(folder))
                return new RelocationFolderScan(Array.Empty<string>(), false, false, "没有选择文件夹");

            if (remainingFiles <= 0)
            {
                return new RelocationFolderScan(
                    Array.Empty<string>(), false, false,
                    "搜索范围已达到 " + RelocationScope.MaxFiles.ToString("N0") + " 个媒体文件上限");
            }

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
            var limits = MediaScanLimits.LocalBounded();
            limits.MaxFiles = Math.Min(RelocationScope.MaxFiles, remainingFiles);
            var result = MediaScanner.Walk(
                folder,
                limits,
                token,
                _ =>
                {
                    found++;
                    progress?.Invoke(found);
                });

            return new RelocationFolderScan(result.Files, result.Truncated, result.Cancelled, null);
        }

        /// <summary>
        /// 读一个候选文件的大小 / 修改时间。读不到（不存在、无权限、路径坏了）返回 <c>null</c>；
        /// 调用方不能让这件事阻止用户选择，最终应用前仍会重新核对存在性。
        /// </summary>
        public static RelocationFileDetails? TryReadFileDetails(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;

            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) return null;
                return new RelocationFileDetails(path, info.Length, info.LastWriteTimeUtc);
            }
            catch (Exception)
            {
                return null;
            }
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
                            item,
                            RelocationMatchKind.NotFound,
                            Array.Empty<string>(),
                            null));
                        continue;
                    }

                    matches.Sort(StringComparer.OrdinalIgnoreCase);

                    result.Add(matches.Count == 1
                        ? new RelocationCandidate(
                            item,
                            RelocationMatchKind.Unique,
                            new[] { matches[0] },
                            matches[0])
                        : new RelocationCandidate(
                            item,
                            RelocationMatchKind.Ambiguous,
                            matches,
                            null));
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

using System;
using System.Collections.Generic;
using System.IO;

// 重新定位的搜索范围（1.45.0）。
//
// 一次窗口会话里可以加入多个本地文件夹，但总文件数仍与 1.44.0 单次扫描一样有界：
// 最多 200,000 个媒体文件。根目录彼此不能重叠——同一路径、子目录、父目录都拒绝，
// 这样"只扫新加的根、保留旧根的结果"才不会重复计数或漏扫。
//
// 这里只做路径层面的判断，不解析目录联接 / 符号链接；扫描本身也不跟进它们。

namespace 播放器.Core
{
    public enum RelocationRootStatus
    {
        Accepted,
        Missing,
        Invalid,
        Network,
        NotLocal,
        AlreadyCovered,
        ContainsExisting,
        NoBudget
    }

    /// <summary>一次「还能不能把这个文件夹加入范围」的检查结果。</summary>
    public sealed class RelocationRootCheck
    {
        internal RelocationRootCheck(
            RelocationRootStatus status, string? root, string? message, int remainingFiles)
        {
            Status = status;
            Root = root;
            Message = message;
            RemainingFiles = remainingFiles;
        }

        public RelocationRootStatus Status { get; }

        /// <summary>规范化后的完整路径；路径本身无效时为 <c>null</c>。</summary>
        public string? Root { get; }

        /// <summary>可以直接显示给用户的拒绝原因；可接受时为空。</summary>
        public string? Message { get; }

        public int RemainingFiles { get; }

        public bool IsAccepted => Status == RelocationRootStatus.Accepted;
    }

    /// <summary>
    /// 当前重新定位窗口里的搜索范围。只活在窗口中，不落盘、不进入设置。
    /// </summary>
    public sealed class RelocationScope
    {
        /// <summary>所有已加入根目录合计的媒体文件上限。</summary>
        public const int MaxFiles = 200_000;

        private readonly int _maxFiles;
        private readonly List<string> _roots = new List<string>();
        private readonly HashSet<string> _rootSet =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _files = new List<string>();
        private readonly HashSet<string> _fileSet =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public RelocationScope() : this(MaxFiles)
        {
        }

        public RelocationScope(int maxFiles)
        {
            if (maxFiles <= 0) throw new ArgumentOutOfRangeException(nameof(maxFiles));
            _maxFiles = maxFiles;
        }

        public IReadOnlyList<string> Roots => _roots;

        public IReadOnlyList<string> Files => _files;

        public int FileCount => _files.Count;

        public int RemainingFiles => Math.Max(0, _maxFiles - _files.Count);

        /// <summary>
        /// 检查一个新文件夹：必须是存在的本地目录，不能与已有根目录相同 / 互相包含，
        /// 且总文件数还没到上限。不扫描、不改状态。
        /// </summary>
        public RelocationRootCheck CheckAdd(string? folder)
        {
            if (string.IsNullOrWhiteSpace(folder))
            {
                return Reject(RelocationRootStatus.Invalid, null, "文件夹路径无效");
            }

            var trimmed = folder!.Trim();

            if (MediaFormats.IsNetworkPath(trimmed))
            {
                return Reject(
                    RelocationRootStatus.Network, null, "只支持本地文件夹，不搜索网络位置");
            }

            if (MediaFormats.IsLocationUri(trimmed))
            {
                return Reject(RelocationRootStatus.NotLocal, null, "只支持本地文件夹");
            }

            string full;

            try
            {
                full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed));
            }
            catch (Exception)
            {
                return Reject(RelocationRootStatus.Invalid, null, "文件夹路径无效");
            }

            if (MediaFormats.IsNetworkPath(full))
            {
                return Reject(
                    RelocationRootStatus.Network, null, "只支持本地文件夹，不搜索网络位置");
            }

            bool exists;

            try
            {
                exists = Directory.Exists(full);
            }
            catch (Exception)
            {
                exists = false;
            }

            if (!exists)
            {
                return Reject(
                    RelocationRootStatus.Missing, full, "文件夹不存在或当前不可用");
            }

            if (_rootSet.Contains(full))
            {
                return Reject(
                    RelocationRootStatus.AlreadyCovered, full, "这个文件夹已在搜索范围里");
            }

            foreach (var existing in _roots)
            {
                if (IsSameOrUnder(full, existing))
                {
                    return Reject(
                        RelocationRootStatus.AlreadyCovered,
                        full,
                        "这个文件夹已在搜索范围里（在已添加的文件夹下）");
                }

                if (IsSameOrUnder(existing, full))
                {
                    return Reject(
                        RelocationRootStatus.ContainsExisting,
                        full,
                        "这个文件夹包含已添加的文件夹；请先点「清除范围」再添加更宽的文件夹");
                }
            }

            if (RemainingFiles <= 0)
            {
                return Reject(
                    RelocationRootStatus.NoBudget,
                    full,
                    "搜索范围已达到 " + _maxFiles.ToString("N0")
                    + " 个媒体文件上限，请先清除或换更窄的文件夹");
            }

            return new RelocationRootCheck(
                RelocationRootStatus.Accepted, full, null, RemainingFiles);
        }

        /// <summary>
        /// 提交一个已经完整扫描成功的新根。空结果、重复根、已满或路径不再可用时不加入。
        /// </summary>
        public bool TryAdd(string? root, IReadOnlyList<string>? files)
        {
            var check = CheckAdd(root);

            if (!check.IsAccepted || check.Root == null || files == null || files.Count == 0)
            {
                return false;
            }

            var seen = new HashSet<string>(_fileSet, StringComparer.OrdinalIgnoreCase);
            var fresh = new List<string>();

            foreach (var file in files)
            {
                if (string.IsNullOrWhiteSpace(file) || !seen.Add(file))
                {
                    continue;
                }

                fresh.Add(file);

                if (_files.Count + fresh.Count > _maxFiles)
                {
                    return false;
                }
            }

            if (fresh.Count == 0) return false;

            _roots.Add(check.Root);
            _rootSet.Add(check.Root);

            foreach (var file in fresh)
            {
                _files.Add(file);
                _fileSet.Add(file);
            }

            return true;
        }

        public void Clear()
        {
            _roots.Clear();
            _rootSet.Clear();
            _files.Clear();
            _fileSet.Clear();
        }

        private RelocationRootCheck Reject(
            RelocationRootStatus status, string? root, string message) =>
            new RelocationRootCheck(status, root, message, RemainingFiles);

        private static bool IsSameOrUnder(string path, string ancestor)
        {
            if (string.Equals(path, ancestor, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var prefix = Path.EndsInDirectorySeparator(ancestor)
                ? ancestor
                : ancestor + Path.DirectorySeparatorChar;

            return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }
    }
}

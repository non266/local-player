using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace 播放器.Core
{
    /// <summary>
    /// 一份歌单的旧版本（1.38.0）。
    /// <para>
    /// 保存的是覆盖前的<b>原始 m3u8 字节</b>，不是重新生成的条目表：相对路径、BOM、注释
    /// 都必须原样回去，否则恢复出来的歌单会指向别的位置。
    /// </para>
    /// </summary>
    internal sealed class PlaylistVersion
    {
        internal PlaylistVersion(
            string filePath,
            DateTime capturedAtUtc,
            DateTime contentModifiedUtc,
            long size,
            int itemCount)
        {
            FilePath = filePath;
            CapturedAtUtc = capturedAtUtc;
            ContentModifiedUtc = contentModifiedUtc;
            Size = size;
            ItemCount = itemCount;
        }

        /// <summary>历史文件（<c>.snapshot</c>）的完整路径。</summary>
        public string FilePath { get; }

        /// <summary>留版时间（UTC），用于排序与 90 天清理。</summary>
        public DateTime CapturedAtUtc { get; }

        /// <summary>被留档的那一版歌单自己的最后写入时间（UTC）。</summary>
        public DateTime ContentModifiedUtc { get; }

        public DateTime CapturedLocal => CapturedAtUtc.ToLocalTime();

        public DateTime ContentModifiedLocal => ContentModifiedUtc.ToLocalTime();

        public long Size { get; }

        public int ItemCount { get; }
    }

    /// <summary>
    /// 歌单覆盖保存的历史版本（1.38.0）。
    /// <para>
    /// 目录在 <c>数据目录\播放列表历史\&lt;歌单名&gt;\</c>，每版一个 <c>.snapshot</c>，
    /// 保留 <b>20 版 / 90 天</b>。写不进去就抛错，让调用方<b>不要覆盖</b>原歌单——
    /// 这是我们能给的唯一保证：宁可这次保存失败，也不能把用户的歌单换成一份找不回来的内容。
    /// </para>
    /// <para>
    /// 用扩展名 <c>.snapshot</c> 而不是 <c>.m3u8</c>：历史目录不能被歌单库当成歌单列出来，
    /// 也不能让人双击后按历史目录去解析相对路径。
    /// </para>
    /// </summary>
    internal static class PlaylistVersionStore
    {
        /// <summary>每份歌单最多保留多少个旧版。</summary>
        public const int MaximumVersions = 20;

        /// <summary>旧版保留多少天。</summary>
        public const int RetentionDays = 90;

        private const string FolderName = "播放列表历史";
        private const string Extension = ".snapshot";
        private const string TempPrefix = "tmp-";

        private static readonly object Gate = new object();

        /// <summary>
        /// 测试专用：把历史根指到别处（只在本进程冒烟里用）。
        /// 生产代码永远走 <see cref="AppSettings.SettingsDirectory"/>。
        /// </summary>
        internal static string? RootOverrideForTest { get; set; }

        internal static string RootDirectory =>
            Path.Combine(RootOverrideForTest ?? AppSettings.SettingsDirectory, FolderName);

        // =====================================================================
        // 捕获
        // =====================================================================

        /// <summary>
        /// 覆盖保存前留一版；目标不存在时什么都不做。
        /// <para>任何失败都抛出去：调用方必须停止覆盖。</para>
        /// </summary>
        internal static void CaptureBeforeOverwrite(string playlistPath) =>
            CaptureBeforeOverwrite(playlistPath, DateTime.UtcNow);

        internal static void CaptureBeforeOverwrite(string playlistPath, DateTime capturedAtUtc)
        {
            lock (Gate) CaptureCore(playlistPath, capturedAtUtc.ToUniversalTime());
        }

        private static void CaptureCore(string playlistPath, DateTime capturedAtUtc)
        {
            var full = Path.GetFullPath(playlistPath);

            if (!File.Exists(full)) return;

            var name = Path.GetFileNameWithoutExtension(full);
            var directory = PlaylistDirectory(name);

            Directory.CreateDirectory(directory);

            var bytes = File.ReadAllBytes(full);
            if (bytes.Length == 0) return;

            // 先清过期 / 超额版本，再判断"这份内容是不是最新一版"。
            // 否则重复保存会一直跳过清理，90 天 / 20 版只在打开历史时才生效。
            PruneCore(directory, capturedAtUtc);

            var existing = Enumerate(directory).ToList();

            // 同一份内容重复保存（例如按了两次保存）不堆版本。
            if (existing.Count > 0)
            {
                try
                {
                    if (File.ReadAllBytes(existing[0].FilePath).AsSpan().SequenceEqual(bytes))
                        return;
                }
                catch (Exception ex)
                {
                    // 最新一版读不出来就不能判断重复，继续留一版，不挡保存。
                    AppLog.Swallowed("最新历史版本读不出来，照常再留一版。", ex);
                }
            }

            var temp = Path.Combine(directory, TempPrefix + Guid.NewGuid().ToString("N") + Extension);
            var final = Path.Combine(directory, "version-" + Guid.NewGuid().ToString("N") + Extension);

            try
            {
                File.WriteAllBytes(temp, bytes);

                // 创建时间 = 留版时间；最后写入时间 = 原歌单的内容时间。
                // 读版本列表时这两件事都要用：前者排序 / 90 天，后者给用户看。
                File.SetCreationTimeUtc(temp, capturedAtUtc);
                File.SetLastWriteTimeUtc(temp, File.GetLastWriteTimeUtc(full));

                File.Move(temp, final);
            }
            catch (Exception)
            {
                TryDelete(temp);
                TryDelete(final);
                throw;
            }

            // 清理失败只记日志：这一版已经安全落盘，不能因为删旧版失败就让保存失败。
            try
            {
                PruneCore(directory, capturedAtUtc);
            }
            catch (Exception ex)
            {
                AppLog.Warn("歌单历史清理失败：" + ex.Message);
            }
        }

        // =====================================================================
        // 列出
        // =====================================================================

        /// <summary>列出这份歌单的旧版，最新的在前；会顺带清掉过期 / 超额的版本。</summary>
        internal static IReadOnlyList<PlaylistVersion> List(string playlistName) =>
            List(playlistName, DateTime.UtcNow);

        internal static IReadOnlyList<PlaylistVersion> List(string playlistName, DateTime nowUtc)
        {
            lock (Gate)
            {
                var directory = PlaylistDirectory(playlistName);

                if (!Directory.Exists(directory)) return Array.Empty<PlaylistVersion>();

                try
                {
                    PruneCore(directory, nowUtc.ToUniversalTime());
                }
                catch (Exception ex)
                {
                    AppLog.Warn("歌单历史清理失败：" + ex.Message);
                }

                return Enumerate(directory);
            }
        }

        /// <summary>历史版本数（菜单标签用；会顺带清掉过期 / 超额的版本）。</summary>
        internal static int Count(string playlistName) => List(playlistName).Count;

        // =====================================================================
        // 恢复 / 删除
        // =====================================================================

        /// <summary>
        /// 把选中的历史版写回当前歌单。写之前先把当前磁盘版留一档，所以恢复本身也能回退。
        /// </summary>
        internal static bool Restore(string playlistName, string versionPath, out string error)
        {
            error = string.Empty;

            lock (Gate)
            {
                var target = PlaylistLibrary.ResolvePath(playlistName);

                if (target == null)
                {
                    error = $"找不到歌单「{playlistName}」。";
                    return false;
                }

                var fullVersion = Path.GetFullPath(versionPath);

                if (!IsUnderRoot(fullVersion) || !File.Exists(fullVersion))
                {
                    error = "这个历史版本已经不在了。";
                    return false;
                }

                byte[] bytes;

                try
                {
                    bytes = File.ReadAllBytes(fullVersion);
                }
                catch (Exception ex)
                {
                    error = "读不出这个历史版本：" + ex.Message;
                    return false;
                }

                if (!LooksLikePlaylist(bytes))
                {
                    error = "这个文件不是可恢复的歌单（缺少 #EXTM3U 头，或内容为空）。";
                    return false;
                }

                try
                {
                    if (File.Exists(target)) CaptureCore(target, DateTime.UtcNow);
                }
                catch (Exception ex)
                {
                    error = "当前版本没法先留档，未恢复：" + ex.Message;
                    return false;
                }

                try
                {
                    SafeFile.WriteAllBytes(target, bytes);
                }
                catch (Exception ex)
                {
                    error = "写回歌单失败：" + ex.Message;
                    return false;
                }

                PlaylistLibrary.Invalidate();
                return true;
            }
        }

        /// <summary>删掉一个历史版本；只接受历史根目录下的 <c>.snapshot</c>。</summary>
        internal static bool Delete(string versionPath)
        {
            lock (Gate)
            {
                try
                {
                    var full = Path.GetFullPath(versionPath);

                    if (!IsUnderRoot(full) ||
                        !string.Equals(Path.GetExtension(full), Extension, StringComparison.OrdinalIgnoreCase) ||
                        !File.Exists(full))
                    {
                        return false;
                    }

                    File.Delete(full);
                    return true;
                }
                catch (Exception ex)
                {
                    AppLog.Warn("删历史版本失败：" + ex.Message);
                    return false;
                }
            }
        }

        // =====================================================================
        // 改名 / 新建谱系
        // =====================================================================

        /// <summary>歌单改名后把历史目录一起搬过去；失败只记日志，不阻止改名。</summary>
        internal static void Rename(string oldName, string newName)
        {
            lock (Gate)
            {
                try
                {
                    var oldDirectory = PlaylistDirectory(oldName);
                    var newDirectory = PlaylistDirectory(newName);

                    if (!Directory.Exists(oldDirectory)) return;

                    Directory.CreateDirectory(newDirectory);

                    foreach (var file in Directory.EnumerateFiles(oldDirectory, "*" + Extension))
                    {
                        var destination = Path.Combine(newDirectory, Path.GetFileName(file));
                        File.Move(file, destination, overwrite: false);
                    }

                    TryDeleteEmptyDirectory(oldDirectory);
                }
                catch (Exception ex)
                {
                    // 历史没搬过去只影响可回退性，不该让改名失败。
                    AppLog.Warn("歌单历史改名失败：" + ex.Message);
                }
            }
        }

        /// <summary>同名歌单被重新创建：旧谱系作废，避免新歌单看到上一次的历史。</summary>
        internal static void Reset(string playlistName)
        {
            lock (Gate)
            {
                try
                {
                    var directory = PlaylistDirectory(playlistName);
                    if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
                }
                catch (Exception ex)
                {
                    AppLog.Warn("清空歌单历史失败：" + ex.Message);
                }
            }
        }

        // =====================================================================
        // 内部
        // =====================================================================

        private static string PlaylistDirectory(string playlistName)
        {
            var name = (playlistName ?? string.Empty).Trim();

            if (name.Length == 0) throw new ArgumentException("歌单名不能为空。", nameof(playlistName));

            // 名字来自 SavedName 校验过的歌单库；这里再挡一次路径分隔符，
            // 免得将来有人直接从菜单 / 设置里拼一个名字进来。
            if (!string.Equals(Path.GetFileName(name), name, StringComparison.Ordinal))
                throw new ArgumentException("歌单名不能包含路径分隔符。", nameof(playlistName));

            return Path.Combine(RootDirectory, name);
        }

        private static bool IsUnderRoot(string filePath)
        {
            var root = Path.GetFullPath(RootDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            return Path.GetFullPath(filePath).StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }

        private static List<PlaylistVersion> Enumerate(string directory)
        {
            var result = new List<PlaylistVersion>();

            IEnumerable<string> files;

            try
            {
                files = Directory.EnumerateFiles(directory, "*" + Extension, SearchOption.TopDirectoryOnly);
            }
            catch (Exception)
            {
                return result;
            }

            foreach (var file in files)
            {
                try
                {
                    var info = new FileInfo(file);
                    if (!info.Exists || info.Length == 0) continue;

                    result.Add(new PlaylistVersion(
                        info.FullName,
                        info.CreationTimeUtc,
                        info.LastWriteTimeUtc,
                        info.Length,
                        CountEntries(info.FullName)));
                }
                catch (Exception)
                {
                    // 单个历史文件坏掉不影响别的版本。
                }
            }

            result.Sort((left, right) => right.CapturedAtUtc.CompareTo(left.CapturedAtUtc));
            return result;
        }

        private static void PruneCore(string directory, DateTime nowUtc)
        {
            var versions = Enumerate(directory);

            if (versions.Count == 0) return;

            var expired = nowUtc.AddDays(-RetentionDays);

            for (var index = 0; index < versions.Count; index++)
            {
                var version = versions[index];

                if (index < MaximumVersions && version.CapturedAtUtc >= expired) continue;

                TryDelete(version.FilePath);
            }
        }

        private static int CountEntries(string path)
        {
            try
            {
                var count = 0;

                foreach (var raw in File.ReadLines(path))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                    count++;
                }

                return count;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        private static bool LooksLikePlaylist(byte[] bytes)
        {
            if (bytes.Length == 0) return false;

            string text;

            try
            {
                text = new UTF8Encoding(false, false).GetString(bytes);
            }
            catch (Exception)
            {
                return false;
            }

            using var reader = new StringReader(text);
            var first = reader.ReadLine();

            if (first == null) return false;

            return first.TrimStart('\uFEFF').Trim()
                .StartsWith("#EXTM3U", StringComparison.Ordinal);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("删历史版本失败，下次清理再试。", ex);
            }
        }

        private static void TryDeleteEmptyDirectory(string directory)
        {
            try
            {
                if (Directory.Exists(directory) && !Directory.EnumerateFileSystemEntries(directory).Any())
                    Directory.Delete(directory);
            }
            catch (Exception)
            {
                // 空目录留着无妨。
            }
        }
    }
}

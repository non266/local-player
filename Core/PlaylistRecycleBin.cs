using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace 播放器.Core
{
    /// <summary>
    /// 一份被删除的歌单（1.34.0 起是「撤销删除」用的快照，1.35.0 起落盘到回收站）。
    /// <para>
    /// 歌单删除的是磁盘上的 m3u8：只记名字 + 条目数不够，恢复必须把**原文一个字不改**地放回去。
    /// 所以回收站里保存的是原始字节与最后修改时间；这里不再把字节常驻内存，恢复时从回收记录读。
    /// </para>
    /// </summary>
    public sealed class DeletedPlaylist
    {
        internal DeletedPlaylist(
            string id,
            string name,
            string extension,
            long size,
            int itemCount,
            DateTime deletedAtUtc,
            DateTime lastWriteTimeUtc)
        {
            Id = id;
            Name = name;
            Extension = NormalizeExtension(extension);
            Size = size;
            ItemCount = itemCount;
            DeletedAtUtc = deletedAtUtc;
            LastWriteTimeUtc = lastWriteTimeUtc;
        }

        /// <summary>回收记录目录名（只在回收站根目录下，不含路径分隔符）。</summary>
        public string Id { get; }

        /// <summary>歌单名（不含扩展名）。</summary>
        public string Name { get; }

        /// <summary>原文件的扩展名（保持 .m3u / .m3u8）。</summary>
        public string Extension { get; }

        /// <summary>删除前的文件字节数。</summary>
        public long Size { get; }

        /// <summary>删除前的条目数（读不出来时为 0，只用于显示）。</summary>
        public int ItemCount { get; }

        /// <summary>删除时间（UTC）。</summary>
        public DateTime DeletedAtUtc { get; }

        /// <summary>删除时间（本地时间，给界面显示）。</summary>
        public DateTime DeletedLocal => DeletedAtUtc.ToLocalTime();

        /// <summary>删除前的最后修改时间（UTC）；恢复时尽力写回。</summary>
        public DateTime LastWriteTimeUtc { get; }

        /// <summary>删除前的歌单库分组（1.40.0）；旧记录没有时为空。</summary>
        public string Folder { get; internal set; } = string.Empty;

        /// <summary>删除前的歌单库标签（1.40.0）；旧记录没有时为空。</summary>
        public IReadOnlyList<string> Tags { get; internal set; } = Array.Empty<string>();

        /// <summary>回收记录所在目录（只在 Core 内用；不交给界面拼路径）。</summary>
        internal string DirectoryPath { get; set; } = string.Empty;

        internal static string NormalizeExtension(string? extension)
        {
            var value = (extension ?? string.Empty).Trim();

            if (string.Equals(value, ".m3u", StringComparison.OrdinalIgnoreCase)) return ".m3u";
            if (string.Equals(value, ".m3u8", StringComparison.OrdinalIgnoreCase)) return ".m3u8";

            return ".m3u8";
        }
    }

    /// <summary>
    /// 歌单回收站（1.35.0）：删除前把原始 m3u8 落到数据目录，关掉程序 / 重启后仍能恢复。
    /// <para>
    /// 目录是 <c>数据目录\回收站\歌单\&lt;id&gt;\</c>，一条记录一个目录：
    /// <c>meta.json</c> + 原始文件。保留 <b>30 天 / 最多 100 条</b>；恢复**绝不覆盖同名歌单**。
    /// </para>
    /// <para>
    /// 写入顺序是“先写回收记录、再删原文件”：写不进去就不删，避免出现“删了但无法撤销”。
    /// 崩溃窗口只可能留下“源与记录并存”的孤儿记录；此时恢复会因同名拒绝，用户可永久删除记录。
    /// </para>
    /// </summary>
    public static class PlaylistRecycleBin
    {
        /// <summary>数据目录下的回收站目录名。</summary>
        public const string FolderName = "回收站";

        /// <summary>回收站里的歌单子目录名。</summary>
        public const string PlaylistFolderName = "歌单";

        /// <summary>保留天数。</summary>
        public const int RetentionDays = 30;

        /// <summary>最多保留多少条记录。</summary>
        public const int MaximumEntries = 100;

        private const string MetaFileName = "meta.json";
        private const string PayloadStem = "playlist";
        private const string TempPrefix = "tmp-";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        /// <summary>回收站根目录（不保证存在）。</summary>
        public static string RootDirectory =>
            Path.Combine(AppSettings.SettingsDirectory, FolderName, PlaylistFolderName);

        private sealed class RecordMetadata
        {
            public string Name { get; set; } = string.Empty;

            public string Extension { get; set; } = ".m3u8";

            public DateTime DeletedAtUtc { get; set; }

            public DateTime LastWriteTimeUtc { get; set; }

            public long Size { get; set; }

            public int ItemCount { get; set; }

            /// <summary>1.40.0：删除前的虚拟分组；旧记录默认空。</summary>
            public string Folder { get; set; } = string.Empty;

            /// <summary>1.40.0：删除前的标签；旧记录默认空。</summary>
            public List<string> Tags { get; set; } = new List<string>();
        }

        // ---- 删除 / 捕获 -----------------------------------------------------

        /// <summary>
        /// 删除一份歌单，并把原始文件放进回收站。
        /// <para>读不出来、回收站写不进去、原文件删不掉，都会返回失败；失败时尽量不改变歌单库。</para>
        /// </summary>
        public static bool Capture(string name, out DeletedPlaylist? deleted, out string error) =>
            Capture(name, DateTime.UtcNow, out deleted, out error);

        /// <summary>测试用：显式给一个删除时间，验 30 天清理。</summary>
        internal static bool Capture(
            string name, DateTime deletedAtUtc, out DeletedPlaylist? deleted, out string error)
        {
            deleted = null;
            error = string.Empty;
            deletedAtUtc = deletedAtUtc.ToUniversalTime();

            var source = PlaylistLibrary.ResolvePath(name);
            if (source == null)
            {
                error = $"找不到歌单「{name}」。";
                return false;
            }

            byte[] contents;
            DateTime modified;
            int itemCount;
            var folder = PlaylistOrganizer.FolderOf(name);
            var tags = PlaylistOrganizer.TagsOf(name);

            try
            {
                contents = File.ReadAllBytes(source);
                modified = File.GetLastWriteTimeUtc(source);
                itemCount = CountEntries(source);
            }
            catch (Exception ex)
            {
                error = "读取失败，未删除：" + ex.Message;
                return false;
            }

            if (!TryEnsureRoot(out error)) return false;

            var id = MakeId(deletedAtUtc);
            var finalDirectory = Path.Combine(RootDirectory, id);
            var tempDirectory = Path.Combine(
                RootDirectory, TempPrefix + Guid.NewGuid().ToString("N"));

            try
            {
                Directory.CreateDirectory(tempDirectory);

                var extension = DeletedPlaylist.NormalizeExtension(Path.GetExtension(source));
                var payload = Path.Combine(tempDirectory, PayloadStem + extension);
                File.WriteAllBytes(payload, contents);

                var meta = new RecordMetadata
                {
                    Name = Path.GetFileNameWithoutExtension(source),
                    Extension = extension,
                    DeletedAtUtc = deletedAtUtc,
                    LastWriteTimeUtc = modified,
                    Size = contents.LongLength,
                    ItemCount = itemCount,
                    Folder = folder,
                    Tags = tags.ToList()
                };

                File.WriteAllText(
                    Path.Combine(tempDirectory, MetaFileName),
                    JsonSerializer.Serialize(meta, JsonOptions),
                    new UTF8Encoding(false));

                // 临时目录改名成最终目录：中途崩不会把半截记录当成可恢复记录。
                Directory.Move(tempDirectory, finalDirectory);
            }
            catch (Exception ex)
            {
                TryDeleteDirectory(tempDirectory);
                TryDeleteDirectory(finalDirectory);
                error = "回收站写入失败，未删除：" + ex.Message;
                return false;
            }

            try
            {
                File.Delete(source);
            }
            catch (Exception ex)
            {
                // 原文件没删掉：这条记录作废，别让用户看到“删了”但其实还在。
                TryDeleteDirectory(finalDirectory);
                error = "删除失败：" + ex.Message;
                return false;
            }

            PlaylistLibrary.Invalidate();

            // 1.39.0：删掉的歌单不再算“最近使用”。
            PlaylistUsage.Remove(Path.GetFileNameWithoutExtension(source));

            // 1.40.0：分组 / 标签也一起清掉；回收记录里已经留了一份，恢复时写回。
            PlaylistOrganizer.Remove(Path.GetFileNameWithoutExtension(source));

            deleted = new DeletedPlaylist(
                id,
                Path.GetFileNameWithoutExtension(source),
                DeletedPlaylist.NormalizeExtension(Path.GetExtension(source)),
                contents.LongLength,
                itemCount,
                deletedAtUtc,
                modified)
            {
                DirectoryPath = finalDirectory,
                Folder = folder,
                Tags = tags
            };

            return true;
        }

        // ---- 列出 ------------------------------------------------------------

        /// <summary>列出回收站里还能恢复的歌单，删除时间新的在前。损坏记录会跳过并记日志。</summary>
        public static IReadOnlyList<DeletedPlaylist> List()
        {
            var result = new List<DeletedPlaylist>();
            var root = RootDirectory;

            if (!Directory.Exists(root)) return result;

            IEnumerable<string> directories;

            try
            {
                directories = Directory.EnumerateDirectories(root);
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("枚举歌单回收站失败", ex);
                return result;
            }

            foreach (var directory in directories)
            {
                var leaf = Path.GetFileName(directory);

                if (leaf.StartsWith(TempPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteAbandonedTemp(directory);
                    continue;
                }

                if (!TryLoad(directory, out var record, out var reason))
                {
                    AppLog.Swallowed("跳过一条坏掉的歌单回收记录：" + directory + "（" + reason + "）");
                    continue;
                }

                result.Add(record!);
            }

            return result
                .OrderByDescending(record => record.DeletedAtUtc)
                .ThenBy(record => record.Id, StringComparer.Ordinal)
                .ToList();
        }

        // ---- 恢复 / 清理 -----------------------------------------------------

        /// <summary>
        /// 把一份回收记录按原字节放回歌单库。同名已存在时**拒绝覆盖**，失败项留在回收站可重试。
        /// </summary>
        public static bool Restore(DeletedPlaylist deleted, out string name, out string error)
        {
            if (deleted == null) throw new ArgumentNullException(nameof(deleted));

            name = string.Empty;
            error = string.Empty;

            if (!TryValidateRecordPath(deleted.Id, deleted.DirectoryPath, out error)) return false;

            if (!TryLoad(deleted.DirectoryPath, out var record, out error) || record == null)
            {
                error = error.Length > 0 ? error : "回收记录已经不在回收站里。";
                return false;
            }

            if (!PlaylistLibrary.TryNormalizeName(record.Name, out var clean, out error)) return false;

            if (PlaylistLibrary.ResolvePath(clean) != null)
            {
                error = $"已经有一个叫「{clean}」的歌单了，恢复会覆盖它，已取消。";
                return false;
            }

            var extension = DeletedPlaylist.NormalizeExtension(record.Extension);
            var destination = Path.Combine(PlaylistLibrary.EnsureDirectory(), clean + extension);

            if (File.Exists(destination))
            {
                error = $"文件「{Path.GetFileName(destination)}」已经存在，恢复会覆盖它，已取消。";
                return false;
            }

            byte[] contents;

            try
            {
                contents = File.ReadAllBytes(PayloadPath(record.DirectoryPath, extension));
            }
            catch (Exception ex)
            {
                error = "读取回收记录失败：" + ex.Message;
                return false;
            }

            if (contents.LongLength != record.Size)
            {
                error = "回收记录不完整（大小对不上），没有恢复。";
                return false;
            }

            try
            {
                SafeFile.WriteAllBytes(destination, contents);
            }
            catch (Exception ex)
            {
                error = "恢复失败：" + ex.Message;
                return false;
            }

            try
            {
                if (record.LastWriteTimeUtc > DateTime.MinValue)
                    File.SetLastWriteTimeUtc(destination, record.LastWriteTimeUtc);
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("恢复歌单最后修改时间失败（内容已恢复）", ex);
            }

            // 内容已经回来了；记录删不掉只记日志（下次恢复会因同名冲突失败，用户可永久删除）。
            TryDeleteDirectory(record.DirectoryPath);
            PlaylistLibrary.Invalidate();

            // 1.40.0：分组 / 标签也写回；写失败只记日志，歌单内容仍然算恢复成功。
            PlaylistOrganizer.Restore(clean, record.Folder, record.Tags);

            name = clean;
            return true;
        }

        /// <summary>永久删除一条回收记录。</summary>
        public static bool Purge(DeletedPlaylist deleted, out string error)
        {
            if (deleted == null) throw new ArgumentNullException(nameof(deleted));

            error = string.Empty;

            if (!TryValidateRecordPath(deleted.Id, deleted.DirectoryPath, out error)) return false;

            if (!Directory.Exists(deleted.DirectoryPath)) return true;

            try
            {
                Directory.Delete(deleted.DirectoryPath, true);
                PlaylistLibrary.Invalidate();
                return true;
            }
            catch (Exception ex)
            {
                error = "删除回收记录失败：" + ex.Message;
                return false;
            }
        }

        /// <summary>清空回收站（包括损坏 / 临时目录）。返回成功删掉的目录数。</summary>
        public static int PurgeAll(out string error)
        {
            error = string.Empty;
            var root = RootDirectory;

            if (!Directory.Exists(root)) return 0;

            var deleted = 0;
            var failures = new List<string>();

            IEnumerable<string> directories;

            try
            {
                directories = Directory.EnumerateDirectories(root).ToList();
            }
            catch (Exception ex)
            {
                error = "枚举回收站失败：" + ex.Message;
                return 0;
            }

            foreach (var directory in directories)
            {
                try
                {
                    Directory.Delete(directory, true);
                    deleted++;
                }
                catch (Exception ex)
                {
                    failures.Add($"{Path.GetFileName(directory)}：{ex.Message}");
                }
            }

            if (failures.Count > 0) error = string.Join("；", failures);

            PlaylistLibrary.Invalidate();
            return deleted;
        }

        /// <summary>按 30 天 / 100 条清理，返回（过期删除数，超额删除数）。</summary>
        public static (int Expired, int Overflow) Prune(DateTime nowUtc) =>
            Prune(nowUtc, RetentionDays, MaximumEntries);

        /// <summary>测试用：显式给保留规则。</summary>
        internal static (int Expired, int Overflow) Prune(
            DateTime nowUtc, int retentionDays, int maximumEntries)
        {
            var records = List();
            var expired = 0;
            var overflow = 0;
            var cutoff = nowUtc - TimeSpan.FromDays(Math.Max(0, retentionDays));

            var remaining = new List<DeletedPlaylist>(records.Count);

            foreach (var record in records)
            {
                if (record.DeletedAtUtc <= cutoff)
                {
                    if (Purge(record, out _)) expired++;
                    continue;
                }

                remaining.Add(record);
            }

            var max = Math.Max(0, maximumEntries);
            var excess = Math.Max(0, remaining.Count - max);

            for (var i = 0; i < excess; i++)
            {
                // List() 是新的在前，所以超额时删末尾（最旧）。
                if (Purge(remaining[remaining.Count - 1 - i], out _)) overflow++;
            }

            return (expired, overflow);
        }

        // ---- 内部 ------------------------------------------------------------

        private static bool TryEnsureRoot(out string error)
        {
            error = string.Empty;

            try
            {
                Directory.CreateDirectory(RootDirectory);
                return true;
            }
            catch (Exception ex)
            {
                error = "回收站目录建不出来：" + ex.Message;
                return false;
            }
        }

        private static int CountEntries(string path)
        {
            try
            {
                return PlaylistFile.ReadPaths(path).Count;
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("统计删除歌单条目数失败（不影响删除）", ex);
                return 0;
            }
        }

        private static string MakeId(DateTime deletedAtUtc) =>
            deletedAtUtc.ToUniversalTime().ToString("yyyyMMdd-HHmmss-fff")
            + "-"
            + Guid.NewGuid().ToString("N").Substring(0, 8);

        private static string PayloadPath(string directory, string extension) =>
            Path.Combine(directory, PayloadStem + extension);

        private static bool TryLoad(
            string directory, out DeletedPlaylist? record, out string error)
        {
            record = null;
            error = string.Empty;

            var id = Path.GetFileName(directory);

            if (!TryValidateRecordPath(id, directory, out error)) return false;

            RecordMetadata? meta;

            try
            {
                var metaPath = Path.Combine(directory, MetaFileName);

                if (!File.Exists(metaPath))
                {
                    error = "没有 meta.json";
                    return false;
                }

                meta = JsonSerializer.Deserialize<RecordMetadata>(
                    File.ReadAllText(metaPath), JsonOptions);
            }
            catch (Exception ex)
            {
                error = "meta.json 读不出来：" + ex.Message;
                return false;
            }

            if (meta == null || string.IsNullOrWhiteSpace(meta.Name))
            {
                error = "meta.json 里没有歌单名";
                return false;
            }

            var extension = DeletedPlaylist.NormalizeExtension(meta.Extension);
            var payload = PayloadPath(directory, extension);

            if (!File.Exists(payload))
            {
                error = "原始歌单文件不在";
                return false;
            }

            long size;

            try
            {
                size = new FileInfo(payload).Length;
            }
            catch (Exception ex)
            {
                error = "读不到原始歌单大小：" + ex.Message;
                return false;
            }

            if (meta.Size < 0 || size != meta.Size)
            {
                error = "原始歌单大小与记录不一致";
                return false;
            }

            record = new DeletedPlaylist(
                id,
                meta.Name,
                extension,
                size,
                Math.Max(0, meta.ItemCount),
                meta.DeletedAtUtc,
                meta.LastWriteTimeUtc)
            {
                DirectoryPath = directory,
                Folder = meta.Folder ?? string.Empty,
                Tags = meta.Tags?.ToArray() ?? Array.Empty<string>()
            };

            return true;
        }

        private static bool TryValidateRecordPath(
            string? id, string? directory, out string error)
        {
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(id)
                || id.IndexOfAny(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0
                || id == "."
                || id == "..")
            {
                error = "回收记录名不合法。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(directory))
            {
                error = "回收记录路径为空。";
                return false;
            }

            try
            {
                var root = Path.GetFullPath(RootDirectory)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var full = Path.GetFullPath(directory)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var parent = Path.GetDirectoryName(full);

                if (!string.Equals(parent, root, StringComparison.OrdinalIgnoreCase))
                {
                    error = "回收记录不在回收站根目录下。";
                    return false;
                }

                if (!string.Equals(Path.GetFileName(full), id, StringComparison.Ordinal))
                {
                    error = "回收记录目录名对不上。";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = "回收记录路径不合法：" + ex.Message;
                return false;
            }
        }

        private static void TryDeleteDirectory(string directory)
        {
            try
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("清理回收站目录失败：" + directory, ex);
            }
        }

        private static void TryDeleteAbandonedTemp(string directory)
        {
            try
            {
                if (Directory.GetLastWriteTimeUtc(directory) < DateTime.UtcNow - TimeSpan.FromDays(1))
                    Directory.Delete(directory, true);
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("清理回收站临时目录失败：" + directory, ex);
            }
        }
    }
}

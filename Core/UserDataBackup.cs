using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace 播放器.Core
{
    /// <summary>用户数据备份的类别与固定名称。</summary>
    public static class UserDataBackupComponents
    {
        public const string Settings = "settings";
        public const string Playlists = "playlists";
        public const string History = "history";
        public const string Bookmarks = "bookmarks";
        public const string Meting = "meting";
        public const string Equalizer = "equalizer";
        public const string Stats = "stats";

        public static readonly IReadOnlyList<string> All = new[]
        {
            Settings, Playlists, History, Bookmarks, Meting, Equalizer, Stats
        };

        public static string DisplayName(string id) => id switch
        {
            Settings => "设置与字体",
            Playlists => "歌单库",
            History => "播放历史",
            Bookmarks => "播放书签",
            Meting => "Meting 收藏",
            Equalizer => "均衡器自定义预设",
            Stats => "聆听统计",
            _ => id
        };
    }

    public sealed class UserDataBackupManifest
    {
        public string Format { get; set; } = UserDataBackup.FormatId;
        public int Version { get; set; } = UserDataBackup.FormatVersion;
        public string AppVersion { get; set; } = string.Empty;
        public DateTime CreatedUtc { get; set; }
        public List<UserDataBackupComponent> Components { get; set; } = new();
    }

    public sealed class UserDataBackupComponent
    {
        public string Id { get; set; } = string.Empty;
        public List<UserDataBackupFile> Files { get; set; } = new();
    }

    public sealed class UserDataBackupFile
    {
        public string Path { get; set; } = string.Empty;
        public long Length { get; set; }
        public string Sha256 { get; set; } = string.Empty;
    }

    public sealed class UserDataBackupPreview
    {
        public UserDataBackupManifest Manifest { get; } = new();
        public string FilePath { get; set; } = string.Empty;
        public long ArchiveBytes { get; set; }
        public int FileCount => Manifest.Components.Sum(c => c.Files.Count);
        public long TotalBytes => Manifest.Components.Sum(c => c.Files.Sum(f => f.Length));
    }

    /// <summary>
    /// 可携带的用户数据备份。现有各数据文件保持原格式，本类只定义外层容器。
    /// 清单和路径校验是唯一入口；调用方不解释 ZIP 内路径。
    /// </summary>
    public static class UserDataBackup
    {
        public const string FormatId = "local-player-user-data-backup";
        public const int FormatVersion = 1;
        public const string ManifestEntryName = "manifest.json";
        public const string PayloadPrefix = "payload/";

        public const long MaximumArchiveBytes = 512L * 1024 * 1024;
        public const long MaximumTotalBytes = 1024L * 1024 * 1024;
        public const long MaximumFileBytes = 256L * 1024 * 1024;
        public const int MaximumEntries = 10_000;

        public const string BackupFolderName = "备份";
        public const string RestoreWorkFolderName = "恢复暂存";
        public const string SafetyPrefix = "恢复前-";

        internal static readonly string[] SecretPropertyNames =
        {
            "LrcApiToken", "RecentStreams", "MetingBaseUrl"
        };

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        };

        public static string BackupDirectory(string dataDirectory) =>
            Path.Combine(Path.GetFullPath(dataDirectory), BackupFolderName);

        internal static string NormalizeLogicalPath(string value)
        {
            var path = (value ?? string.Empty).Replace('\\', '/').Trim();
            if (path.Length == 0 || path.StartsWith("/", StringComparison.Ordinal) ||
                path.Contains(':') || path.Split('/').Any(part =>
                    part.Length == 0 || part == "." || part == ".." ||
                    part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            {
                throw new InvalidDataException("备份包含不安全的文件路径。");
            }

            return path;
        }

        public static bool IsKnownComponent(string id) =>
            UserDataBackupComponents.All.Contains(id, StringComparer.Ordinal);

        /// <summary>列出当前数据目录里实际存在、可被备份的类别。</summary>
        public static IReadOnlyList<string> AvailableComponents(string dataDirectory)
        {
            var root = Path.GetFullPath(dataDirectory);
            return UserDataBackupComponents.All.Where(id =>
                GetCurrentManagedPaths(root, id).Any()).ToList();
        }

        internal static IEnumerable<string> GetCurrentManagedPaths(string root, string id)
        {
            return id switch
            {
                UserDataBackupComponents.Settings => ExistingFile(root, "settings.json")
                    .Concat(ListRelativeFiles(root, "设置方案", "*.json"))
                    .Concat(ListRelativeFiles(root, "fonts", "*")),
                UserDataBackupComponents.Playlists => ListRelativeFiles(root, "播放列表", "*")
                    .Concat(ExistingFile(root, "歌单库最近使用.json"))
                    .Concat(ExistingFile(root, "歌单库整理.json")),
                UserDataBackupComponents.History => ExistingFile(root, "history.json"),
                UserDataBackupComponents.Bookmarks => ExistingFile(root, "bookmarks.json"),
                UserDataBackupComponents.Meting => ExistingFile(root, "Meting ID.json"),
                UserDataBackupComponents.Equalizer => ExistingFile(root, "equalizer-presets.json"),
                UserDataBackupComponents.Stats => ExistingFile(root, "listening-stats.json"),
                _ => Array.Empty<string>()
            };
        }

        private static IEnumerable<string> ExistingFile(string root, string relative)
        {
            return File.Exists(Path.Combine(root, relative))
                ? new[] { relative.Replace('\\', '/') }
                : Array.Empty<string>();
        }

        private static IEnumerable<string> ListRelativeFiles(string root, string folder, string pattern)
        {
            var directory = Path.Combine(root, folder);
            if (!Directory.Exists(directory)) return Array.Empty<string>();

            return Directory.EnumerateFiles(directory, pattern, SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'));
        }

        /// <summary>
        /// 创建备份。设置和方案会脱敏；其他数据保存原始字节。调用方必须提供已确认的覆盖目标。
        /// </summary>
        public static bool TryCreate(
            string dataDirectory,
            IEnumerable<string> requestedComponents,
            string destinationPath,
            string appVersion,
            out string error)
        {
            error = string.Empty;
            try
            {
                var root = Path.GetFullPath(dataDirectory);
                var destination = Path.GetFullPath(destinationPath);
                var selected = requestedComponents.Distinct(StringComparer.Ordinal).ToList();
                if (selected.Count == 0)
                {
                    error = "至少选择一个要备份的类别。";
                    return false;
                }

                if (selected.Any(id => !IsKnownComponent(id)))
                {
                    error = "备份类别不认识。";
                    return false;
                }

                if (!IsAllowedDestination(root, destination))
                {
                    error = "备份只能写到数据目录之外的普通位置，或数据目录下的「备份」文件夹。";
                    return false;
                }

                var available = new HashSet<string>(AvailableComponents(root), StringComparer.Ordinal);
                if (selected.Any(id => !available.Contains(id)))
                {
                    error = "所选类别里有的当前没有可备份的数据。";
                    return false;
                }

                var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                var componentPaths = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                foreach (var id in selected)
                {
                    var paths = new List<string>();
                    foreach (var path in GetCurrentManagedPaths(root, id))
                    {
                        var bytes = ReadStable(Path.Combine(root, path));
                        if (id == UserDataBackupComponents.Settings &&
                            (path == "settings.json" || path.StartsWith("设置方案/", StringComparison.OrdinalIgnoreCase)))
                        {
                            bytes = SanitizeSettings(bytes);
                        }

                        files[path] = bytes;
                        paths.Add(path);
                    }

                    componentPaths[id] = paths;
                }

                if (files.Count == 0)
                {
                    error = "所选类别里没有可备份的文件。";
                    return false;
                }

                if (files.Count > MaximumEntries - 1)
                {
                    error = "文件数超过备份上限。";
                    return false;
                }

                long total = 0;
                foreach (var pair in files)
                {
                    if (pair.Value.LongLength > MaximumFileBytes)
                    {
                        error = $"文件超过单个上限：{pair.Key}";
                        return false;
                    }

                    total += pair.Value.LongLength;
                    if (total > MaximumTotalBytes)
                    {
                        error = "备份内容超过解压后的大小上限。";
                        return false;
                    }
                }

                var manifest = new UserDataBackupManifest
                {
                    AppVersion = appVersion ?? string.Empty,
                    CreatedUtc = DateTime.UtcNow
                };
                foreach (var id in selected)
                {
                    var component = new UserDataBackupComponent { Id = id };
                    foreach (var path in componentPaths[id].OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                    {
                        component.Files.Add(new UserDataBackupFile
                        {
                            Path = path,
                            Length = files[path].LongLength,
                            Sha256 = HashBytes(files[path])
                        });
                    }

                    manifest.Components.Add(component);
                }

                var directory = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
                    {
                        var manifestEntry = archive.CreateEntry(ManifestEntryName, CompressionLevel.Optimal);
                        using (var output = manifestEntry.Open())
                        {
                            var json = JsonSerializer.SerializeToUtf8Bytes(manifest, JsonOptions);
                            output.Write(json, 0, json.Length);
                        }

                        foreach (var pair in files.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
                        {
                            var entry = archive.CreateEntry(PayloadPrefix + pair.Key, CompressionLevel.Optimal);
                            using var output = entry.Open();
                            output.Write(pair.Value, 0, pair.Value.Length);
                        }
                    }

                    if (new FileInfo(temp).Length > MaximumArchiveBytes)
                    {
                        error = "备份压缩包超过大小上限。";
                        File.Delete(temp);
                        return false;
                    }

                    File.Move(temp, destination, overwrite: true);
                    return true;
                }
                catch
                {
                    TryDeleteFile(temp);
                    throw;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool IsAllowedDestination(string root, string destination)
        {
            var backupRoot = Path.Combine(root, BackupFolderName) + Path.DirectorySeparatorChar;
            if (destination.StartsWith(backupRoot, StringComparison.OrdinalIgnoreCase) &&
                !destination.EndsWith(Path.DirectorySeparatorChar))
                return true;

            return !destination.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                       StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(destination, root.TrimEnd(Path.DirectorySeparatorChar),
                       StringComparison.OrdinalIgnoreCase);
        }

        private static byte[] ReadStable(string path)
        {
            IOException? last = null;
            for (var attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    var before = new FileInfo(path);
                    if (!before.Exists) throw new FileNotFoundException("文件不存在。", path);
                    var bytes = File.ReadAllBytes(path);
                    var after = new FileInfo(path);
                    if (after.Exists && before.Length == bytes.LongLength && after.Length == before.Length &&
                        after.LastWriteTimeUtc == before.LastWriteTimeUtc)
                        return bytes;
                    last = new IOException("读取期间文件发生了变化：" + path);
                }
                catch (IOException ex)
                {
                    last = ex;
                }
            }

            throw last ?? new IOException("文件无法读取：" + path);
        }

        internal static byte[] SanitizeSettings(byte[] original)
        {
            var node = JsonNode.Parse(original) as JsonObject ??
                       throw new InvalidDataException("设置文件不是 JSON 对象，不能安全排除凭据。");
            RemoveSecrets(node);
            return JsonSerializer.SerializeToUtf8Bytes(node, JsonOptions);
        }

        internal static void RemoveSecrets(JsonObject root)
        {
            foreach (var name in SecretPropertyNames)
            {
                var key = root.Select(p => p.Key)
                    .FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
                if (key != null) root.Remove(key);
            }
        }

        internal static string HashBytes(byte[] bytes) =>
            Convert.ToHexString(SHA256.HashData(bytes));

        public static bool TryInspect(string path, out UserDataBackupPreview preview, out string error)
        {
            preview = new UserDataBackupPreview();
            error = string.Empty;
            try
            {
                var full = Path.GetFullPath(path);
                var info = new FileInfo(full);
                if (!info.Exists)
                {
                    error = "找不到备份文件。";
                    return false;
                }

                if (info.Length > MaximumArchiveBytes)
                {
                    error = "备份文件超过大小上限。";
                    return false;
                }

                using var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                if (archive.Entries.Count > MaximumEntries)
                {
                    error = "备份里的条目数超过上限。";
                    return false;
                }

                var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                long total = 0;
                foreach (var entry in archive.Entries)
                {
                    if (!entries.TryAdd(entry.FullName, entry))
                    {
                        error = "备份里有重名条目。";
                        return false;
                    }
                }

                if (!entries.TryGetValue(ManifestEntryName, out var manifestEntry))
                {
                    error = "备份缺少清单。";
                    return false;
                }

                if (manifestEntry.Length > 4 * 1024 * 1024)
                {
                    error = "备份清单异常过大。";
                    return false;
                }

                UserDataBackupManifest? manifest;
                using (var manifestStream = manifestEntry.Open())
                {
                    manifest = JsonSerializer.Deserialize<UserDataBackupManifest>(manifestStream, JsonOptions);
                }

                if (manifest == null ||
                    !string.Equals(manifest.Format, FormatId, StringComparison.Ordinal))
                {
                    error = "这不是本程序的用户数据备份。";
                    return false;
                }

                if (manifest.Version != FormatVersion)
                {
                    error = manifest.Version > FormatVersion
                        ? "备份来自更新的版本，本程序还不能读取。"
                        : "备份格式版本不支持。";
                    return false;
                }

                if (manifest.Components == null || manifest.Components.Count == 0 ||
                    manifest.Components.Count > UserDataBackupComponents.All.Count)
                {
                    error = "备份清单没有有效类别。";
                    return false;
                }

                var seenComponents = new HashSet<string>(StringComparer.Ordinal);
                var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var component in manifest.Components)
                {
                    if (component == null || !IsKnownComponent(component.Id) ||
                        !seenComponents.Add(component.Id) || component.Files == null)
                    {
                        error = "备份清单的类别重复或不认识。";
                        return false;
                    }

                    foreach (var file in component.Files)
                    {
                        var logical = NormalizeLogicalPath(file.Path);
                        if (!string.Equals(logical, file.Path, StringComparison.Ordinal) ||
                            !seenPaths.Add(logical) || file.Length < 0 ||
                            file.Length > MaximumFileBytes || !IsSha256(file.Sha256))
                        {
                            error = "备份清单里有重复、越界或校验值无效的文件。";
                            return false;
                        }

                        var payloadName = PayloadPrefix + logical;
                        if (!entries.TryGetValue(payloadName, out var payload) ||
                            payload.Length != file.Length)
                        {
                            error = "备份清单与载荷不一致。";
                            return false;
                        }

                        total += file.Length;
                        if (total > MaximumTotalBytes)
                        {
                            error = "备份解压后超过大小上限。";
                            return false;
                        }

                        using var input = payload.Open();
                        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                        var buffer = new byte[81920];
                        long read = 0;
                        int count;
                        while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            read += count;
                            if (read > file.Length) break;
                            hash.AppendData(buffer, 0, count);
                        }

                        if (read != file.Length ||
                            !string.Equals(Convert.ToHexString(hash.GetHashAndReset()), file.Sha256,
                                StringComparison.OrdinalIgnoreCase))
                        {
                            error = "备份里的文件校验失败。";
                            return false;
                        }
                    }
                }

                if (entries.Count != seenPaths.Count + 1 ||
                    entries.Keys.Any(name => name != ManifestEntryName &&
                                             !name.StartsWith(PayloadPrefix, StringComparison.Ordinal)))
                {
                    error = "备份里有清单之外的文件。";
                    return false;
                }

                preview.Manifest.Format = manifest.Format;
                preview.Manifest.Version = manifest.Version;
                preview.Manifest.AppVersion = manifest.AppVersion ?? string.Empty;
                preview.Manifest.CreatedUtc = manifest.CreatedUtc;
                preview.Manifest.Components = manifest.Components;
                preview.FilePath = full;
                preview.ArchiveBytes = info.Length;

                if (preview.TotalBytes > MaximumTotalBytes)
                {
                    error = "备份解压后超过大小上限。";
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool IsSha256(string value) =>
            value != null && value.Length == 64 && value.All(Uri.IsHexDigit);

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception)
            {
                // 临时文件清理失败不覆盖原始错误。
            }
        }
    }
}

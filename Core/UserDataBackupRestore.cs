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
    public sealed class UserDataRestoreResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public string SafetyBackupPath { get; set; } = string.Empty;
        public DateTime Utc { get; set; }
    }

    /// <summary>
    /// 恢复先在数据目录里暂存，真正替换只在下次启动、用户数据加载之前执行。
    /// 原始回滚副本只服务于当前事务，成功后销毁；自动安全备份不带凭据。
    /// </summary>
    public static class UserDataBackupRestore
    {
        public const string ResultFileName = "恢复结果.json";
        private const string PlanFileName = "plan.json";
        private const string StagedFolderName = "files";
        private const string CommittedMarker = "committed";

        private sealed class RestorePlan
        {
            public int Version { get; set; } = 1;
            public List<string> Components { get; set; } = new();
            public List<UserDataBackupFile> Files { get; set; } = new();
        }

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        };

        private static string WorkRoot(string root) =>
            Path.Combine(root, UserDataBackup.RestoreWorkFolderName);

        private static string PendingRoot(string root) => Path.Combine(WorkRoot(root), "pending");

        private static string RollbackRoot(string root) => Path.Combine(WorkRoot(root), "rollback");

        private static string ApplyingMarker(string root) => Path.Combine(WorkRoot(root), "applying");

        public static bool HasPending(string dataDirectory) =>
            Directory.Exists(PendingRoot(Path.GetFullPath(dataDirectory))) ||
            File.Exists(ApplyingMarker(Path.GetFullPath(dataDirectory)));

        public static bool TryStage(
            string backupPath,
            string dataDirectory,
            IEnumerable<string> selectedComponents,
            out string error)
        {
            error = string.Empty;
            var root = Path.GetFullPath(dataDirectory);
            string? temporary = null;
            try
            {
                if (HasPending(root))
                {
                    error = "已经有一份等待下次启动恢复的数据，请先取消它。";
                    return false;
                }

                if (!UserDataBackup.TryInspect(backupPath, out var preview, out error)) return false;
                var selected = selectedComponents.Distinct(StringComparer.Ordinal).ToList();
                var included = new HashSet<string>(
                    preview.Manifest.Components.Select(c => c.Id), StringComparer.Ordinal);
                if (selected.Count == 0 || selected.Any(id => !included.Contains(id)))
                {
                    error = "请选择备份里实际包含的类别。";
                    return false;
                }

                Directory.CreateDirectory(WorkRoot(root));
                temporary = Path.Combine(WorkRoot(root), "new-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(temporary);
                var stagedFiles = Path.Combine(temporary, StagedFolderName);
                Directory.CreateDirectory(stagedFiles);

                using (var stream = new FileStream(
                           preview.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    var entries = archive.Entries.ToDictionary(e => e.FullName, StringComparer.OrdinalIgnoreCase);
                    long total = 0;
                    var stagedPlan = new List<UserDataBackupFile>();
                    foreach (var component in preview.Manifest.Components.Where(c => selected.Contains(c.Id)))
                    {
                        foreach (var file in component.Files)
                        {
                            total += file.Length;
                            if (total > UserDataBackup.MaximumTotalBytes ||
                                !entries.TryGetValue(UserDataBackup.PayloadPrefix + file.Path, out var entry))
                                throw new InvalidDataException("暂存时备份内容不完整。");

                            var destination = Path.Combine(
                                stagedFiles, file.Path.Replace('/', Path.DirectorySeparatorChar));
                            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                            using var input = entry.Open();
                            using var output = new FileStream(
                                destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                            var buffer = new byte[81920];
                            long read = 0;
                            int count;
                            while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                read += count;
                                if (read > file.Length) break;
                                hash.AppendData(buffer, 0, count);
                                output.Write(buffer, 0, count);
                            }

                            output.Flush(true);
                            if (read != file.Length ||
                                !string.Equals(Convert.ToHexString(hash.GetHashAndReset()), file.Sha256,
                                    StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("暂存时文件校验失败。");
                            stagedPlan.Add(file);
                        }
                    }

                    WriteJson(Path.Combine(temporary, PlanFileName),
                        new RestorePlan { Components = selected, Files = stagedPlan });
                }

                Directory.Move(temporary, PendingRoot(root));
                temporary = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                if (temporary != null) TryDeleteDirectory(temporary);
            }
        }

        /// <summary>只在还没有进入替换阶段时允许取消。</summary>
        public static bool TryCancelPending(string dataDirectory, out string error)
        {
            error = string.Empty;
            var root = Path.GetFullPath(dataDirectory);
            if (File.Exists(ApplyingMarker(root)))
            {
                error = "恢复已经开始应用，不能在这里取消。";
                return false;
            }

            try
            {
                if (Directory.Exists(PendingRoot(root))) TryDeleteDirectory(PendingRoot(root));
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error = ex.Message;
                return false;
            }
        }

        public static UserDataRestoreResult ApplyPendingOnStartup(string dataDirectory, string appVersion)
        {
            var root = Path.GetFullPath(dataDirectory);
            var result = new UserDataRestoreResult { Utc = DateTime.UtcNow };
            var work = WorkRoot(root);
            var marker = ApplyingMarker(root);

            if (File.Exists(marker))
            {
                if (File.Exists(Path.Combine(work, CommittedMarker)))
                {
                    CleanTransaction(root);
                    result.Success = true;
                    result.Message = "上次恢复已经应用到数据；本次直接使用恢复后的内容。";
                    Finish(root, result, notify: true);
                    return result;
                }

                var rollback = TryRollback(root, out var rollbackError);
                if (!rollback)
                {
                    result.Message = "上次恢复中断，而且自动回滚没有完成。原始副本保留在「" +
                                     WorkRoot(root) + "」，请勿删除并先手动保留数据。原因：" + rollbackError;
                    Finish(root, result, notify: true);
                    return result;
                }

                CleanTransaction(root);
                result.Message = "上次恢复在执行中断，已还原恢复前的数据；没有应用这份备份。";
                Finish(root, result, notify: true);
                return result;
            }

            var pending = PendingRoot(root);
            if (!Directory.Exists(pending))
            {
                result.Message = string.Empty;
                return result;
            }

            RestorePlan? plan = null;
            try
            {
                plan = JsonSerializer.Deserialize<RestorePlan>(
                    File.ReadAllText(Path.Combine(pending, PlanFileName), Encoding.UTF8), JsonOptions);
                if (plan == null || plan.Version != 1 || plan.Components == null || plan.Files == null ||
                    plan.Components.Count == 0 || plan.Components.Any(id => !UserDataBackup.IsKnownComponent(id)) ||
                    !ValidateStaged(pending, plan))
                    throw new InvalidDataException("待恢复数据不完整或校验失败。");

                var safety = Path.Combine(
                    UserDataBackup.BackupDirectory(root),
                    UserDataBackup.SafetyPrefix + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".zip");
                if (!UserDataBackup.TryCreate(
                        root, plan.Components, safety, appVersion, out var backupError))
                {
                    TryDeleteDirectory(pending);
                    result.Message = "未能创建恢复前的自动安全备份，原数据没有改动：" + backupError;
                    Finish(root, result, notify: true);
                    return result;
                }

                result.SafetyBackupPath = safety;
                TrimSafetyBackups(root);
                PrepareRollback(root, plan.Components);
                File.WriteAllText(marker, "applying", new UTF8Encoding(false));
                ApplyStaged(root, pending, plan.Components);
                File.WriteAllText(Path.Combine(work, CommittedMarker), "committed", new UTF8Encoding(false));
                CleanTransaction(root);
                result.Success = true;
                result.Message = "已恢复所选数据。恢复前的原始数据已保存在：" + safety;
                Finish(root, result, notify: true);
                return result;
            }
            catch (Exception ex)
            {
                if (!File.Exists(marker))
                {
                    TryDeleteDirectory(pending);
                    result.Message = "恢复未开始，原数据没有改动：" + ex.Message;
                    Finish(root, result, notify: true);
                    return result;
                }

                var rolled = TryRollback(root, out var rollbackError);
                if (rolled)
                {
                    CleanTransaction(root);
                    result.Message = "恢复失败，已还原恢复前的全部数据：" + ex.Message;
                    Finish(root, result, notify: true);
                    return result;
                }

                result.Message = "恢复和自动回滚都没有完成。原始副本保留在「" + work +
                                 "」，请勿删除并先保留数据。恢复错误：" + ex.Message + "；回滚错误：" + rollbackError;
                Finish(root, result, notify: true);
                return result;
            }
        }

        private static bool ValidateStaged(string pending, RestorePlan plan)
        {
            var files = Path.Combine(pending, StagedFolderName);
            if (!Directory.Exists(files)) return false;
            // 启动时再算一遍实际字节的哈希，避免只信任暂存后可能被破坏的文件。
            foreach (var file in plan.Files)
            {
                var logical = UserDataBackup.NormalizeLogicalPath(file.Path);
                if (!string.Equals(logical, file.Path, StringComparison.Ordinal) ||
                    file.Length < 0 || file.Length > UserDataBackup.MaximumFileBytes) return false;
                var source = Path.Combine(files, logical.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(source) || new FileInfo(source).Length != file.Length) return false;
                using var input = File.OpenRead(source);
                var hash = Convert.ToHexString(SHA256.HashData(input));
                if (!string.Equals(hash, file.Sha256, StringComparison.OrdinalIgnoreCase)) return false;
            }

            return plan.Files.Count > 0;
        }

        private static IReadOnlyList<string> Targets(string id) => id switch
        {
            UserDataBackupComponents.Settings => new[] { "settings.json", "设置方案", "fonts" },
            UserDataBackupComponents.Playlists => new[] { "播放列表", "歌单库最近使用.json", "歌单库整理.json" },
            UserDataBackupComponents.History => new[] { "history.json" },
            UserDataBackupComponents.Bookmarks => new[] { "bookmarks.json" },
            UserDataBackupComponents.Meting => new[] { "Meting ID.json" },
            UserDataBackupComponents.Equalizer => new[] { "equalizer-presets.json" },
            UserDataBackupComponents.Stats => new[] { "listening-stats.json" },
            _ => Array.Empty<string>()
        };

        private static IEnumerable<string> AllRollbackTargets(IEnumerable<string> components) =>
            components.SelectMany(Targets).Distinct(StringComparer.OrdinalIgnoreCase);

        private static void PrepareRollback(string root, IEnumerable<string> components)
        {
            var rollback = RollbackRoot(root);
            if (Directory.Exists(rollback)) TryDeleteDirectory(rollback);
            Directory.CreateDirectory(rollback);
            foreach (var target in AllRollbackTargets(components))
            {
                var source = Path.Combine(root, target);
                var destination = Path.Combine(rollback, target);
                if (Directory.Exists(source)) CopyDirectory(source, destination);
                else if (File.Exists(source))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    File.Copy(source, destination, overwrite: true);
                }
            }

            File.WriteAllLines(
                Path.Combine(WorkRoot(root), "targets.txt"),
                AllRollbackTargets(components),
                new UTF8Encoding(false));
        }

        private static bool TryRollback(string root, out string error)
        {
            error = string.Empty;
            var rollback = RollbackRoot(root);
            try
            {
                if (!Directory.Exists(rollback))
                {
                    error = "找不到原始回滚副本。";
                    return false;
                }

                var marker = ApplyingMarker(root);
                // 标记旁保留目标清单，避免只按当前版本猜测要还原哪些路径。
                var targetsFile = Path.Combine(WorkRoot(root), "targets.txt");
                var targets = File.Exists(targetsFile)
                    ? File.ReadAllLines(targetsFile, Encoding.UTF8)
                    : AllRollbackTargets(UserDataBackupComponents.All);
                foreach (var target in targets)
                {
                    var current = Path.Combine(root, target);
                    if (Directory.Exists(current)) TryDeleteDirectory(current);
                    else if (File.Exists(current)) File.Delete(current);

                    var saved = Path.Combine(rollback, target);
                    if (Directory.Exists(saved)) CopyDirectory(saved, current);
                    else if (File.Exists(saved))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(current)!);
                        File.Copy(saved, current, overwrite: true);
                    }
                }

                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                error = ex.Message;
                return false;
            }
        }

        private static void ApplyStaged(string root, string pending, IEnumerable<string> components)
        {
            var files = Path.Combine(pending, StagedFolderName);
            var secretOriginals = ReadLocalSecrets(root);
            foreach (var id in components)
            {
                foreach (var target in Targets(id))
                {
                    var source = Path.Combine(files, target);
                    var destination = Path.Combine(root, target);
                    if (Directory.Exists(source))
                    {
                        if (Directory.Exists(destination)) TryDeleteDirectory(destination);
                        else if (File.Exists(destination)) File.Delete(destination);
                        CopyDirectory(source, destination);
                    }
                    else if (File.Exists(source))
                    {
                        if (Directory.Exists(destination)) TryDeleteDirectory(destination);
                        SafeFile.WriteAllBytes(destination, File.ReadAllBytes(source));
                    }
                    else
                    {
                        if (Directory.Exists(destination)) TryDeleteDirectory(destination);
                        else if (File.Exists(destination)) File.Delete(destination);
                    }
                }
            }

            if (components.Contains(UserDataBackupComponents.Settings))
                RestoreLocalSecrets(root, secretOriginals);
        }

        private static JsonObject? ReadLocalSecrets(string root)
        {
            var path = Path.Combine(root, "settings.json");
            if (!File.Exists(path)) return null;
            var current = JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)) as JsonObject;
            if (current == null) return null;
            var preserved = new JsonObject();
            foreach (var name in UserDataBackup.SecretPropertyNames)
            {
                var pair = current.FirstOrDefault(p =>
                    string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase));
                if (pair.Key != null) preserved[name] = pair.Value?.DeepClone();
            }

            return preserved;
        }

        private static void RestoreLocalSecrets(string root, JsonObject? preserved)
        {
            if (preserved == null) return;
            var path = Path.Combine(root, "settings.json");
            var restored = JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)) as JsonObject ??
                           throw new InvalidDataException("备份里的设置不是 JSON 对象。");
            UserDataBackup.RemoveSecrets(restored);
            foreach (var pair in preserved) restored[pair.Key] = pair.Value?.DeepClone();
            SafeFile.WriteAllText(path, restored.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        }

        private static void CleanTransaction(string root)
        {
            var work = WorkRoot(root);
            TryDeleteDirectoryQuietly(PendingRoot(root));
            TryDeleteDirectoryQuietly(RollbackRoot(root));
            TryDeleteDirectoryQuietly(work);
        }

        private static void TrimSafetyBackups(string root)
        {
            try
            {
                var old = new DirectoryInfo(UserDataBackup.BackupDirectory(root))
                    .GetFiles(UserDataBackup.SafetyPrefix + "*.zip")
                    .OrderByDescending(f => f.CreationTimeUtc).Skip(3).ToList();
                foreach (var file in old) file.Delete();
            }
            catch (Exception)
            {
                // 旧自动备份删不掉不影响本次恢复。
            }
        }

        private static void Finish(string root, UserDataRestoreResult result, bool notify)
        {
            if (!notify) return;
            try
            {
                WriteJson(Path.Combine(root, ResultFileName), result);
            }
            catch (Exception)
            {
                // 报告失败时至少保留已经写好的结果文件或日志。
            }
        }

        /// <summary>启动后取走并删除一次性的恢复结果。</summary>
        public static UserDataRestoreResult? ConsumeResult(string dataDirectory)
        {
            var path = Path.Combine(Path.GetFullPath(dataDirectory), ResultFileName);
            try
            {
                if (!File.Exists(path)) return null;
                var result = JsonSerializer.Deserialize<UserDataRestoreResult>(
                    File.ReadAllText(path, Encoding.UTF8), JsonOptions);
                File.Delete(path);
                return result;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(source, file);
                var target = Path.Combine(destination, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: true);
            }
        }

        private static void WriteJson<T>(string path, T value)
        {
            File.WriteAllText(path, JsonSerializer.Serialize(value, JsonOptions), new UTF8Encoding(false));
        }

        private static void TryDeleteDirectory(string path)
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }

        private static void TryDeleteDirectoryQuietly(string path)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            }
            catch (Exception)
            {
                // 清理是提交或回滚完成后的收尾，不把已经成功的结果改判为失败。
            }
        }
    }
}

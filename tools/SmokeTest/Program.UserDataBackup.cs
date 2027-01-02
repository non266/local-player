using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using 播放器.Core;
using 播放器.Ui;

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckUserDataBackup()
        {
            var folder = Path.Combine(Path.GetTempPath(), "lp158-backup-" + Guid.NewGuid().ToString("N"));
            var root = Path.Combine(folder, "data");
            Directory.CreateDirectory(root);
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "设置方案"));
                Directory.CreateDirectory(Path.Combine(root, "fonts"));
                Directory.CreateDirectory(Path.Combine(root, "播放列表"));
                var backupPath = Path.Combine(folder, "all.zip");
                const string token = "SECRET-TOKEN-158";
                const string stream = "SECRET-STREAM-158";
                const string meting = "http://127.0.0.1/api?SECRET-QUERY-158";
                File.WriteAllText(Path.Combine(root, "settings.json"),
                    "{\"Volume\":33,\"LrcApiToken\":\"" + token + "\",\"RecentStreams\":[\"" + stream +
                    "\"],\"MetingBaseUrl\":\"" + meting + "\"}", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(root, "设置方案", "工作.json"),
                    "{\"Volume\":44,\"LrcApiToken\":\"" + token + "\"}", new UTF8Encoding(false));
                File.WriteAllBytes(Path.Combine(root, "fonts", "demo.ttf"), new byte[] { 1, 2, 3, 4 });
                File.WriteAllText(Path.Combine(root, "播放列表", "收藏.m3u8"), "#EXTM3U\nC:\\demo.wav\n", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(root, "歌单库整理.json"), "{\"version\":1,\"playlists\":{}}", new UTF8Encoding(false));
                var original = new Dictionary<string, byte[]>();
                foreach (var name in new[]
                         {
                             "history.json", "bookmarks.json", "Meting ID.json",
                             "equalizer-presets.json", "listening-stats.json"
                         })
                {
                    original[name] = Encoding.UTF8.GetBytes("{\"kind\":\"" + name + "\",\"marker\":158}");
                    File.WriteAllBytes(Path.Combine(root, name), original[name]);
                }

                var before = Bytes(root, "设置方案\\工作.json");
                if (UserDataBackup.TryCreate(root, UserDataBackupComponents.All,
                        Path.Combine(root, "outside.zip"), "1.58.0", out _))
                {
                    Log(8, "备份可以写到数据目录内不是「备份」的位置");
                    return false;
                }

                if (!UserDataBackup.TryCreate(root, UserDataBackupComponents.All, backupPath, "1.58.0", out var error))
                {
                    Log(8, "创建全类别备份失败：" + error);
                    return false;
                }

                if (!UserDataBackup.TryInspect(backupPath, out var preview, out error) ||
                    preview.Manifest.Components.Count != 7 || preview.FileCount < 10)
                {
                    Log(8, "备份校验或类别计数不对：" + error);
                    return false;
                }

                using (var streamReader = File.OpenRead(backupPath))
                using (var archive = new ZipArchive(streamReader, ZipArchiveMode.Read))
                {
                    var allText = new StringBuilder();
                    foreach (var entry in archive.Entries)
                    {
                        if (!entry.FullName.StartsWith("payload/", StringComparison.Ordinal) ||
                            entry.FullName.EndsWith(".ttf", StringComparison.Ordinal)) continue;
                        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                        allText.Append(reader.ReadToEnd());
                    }

                    var combined = allText.ToString();
                    if (combined.Contains(token, StringComparison.Ordinal) ||
                        combined.Contains(stream, StringComparison.Ordinal) ||
                        combined.Contains("SECRET-QUERY-158", StringComparison.Ordinal))
                    {
                        Log(8, "备份的设置或方案仍包含令牌 / 最近串流 / Meting 查询地址");
                        return false;
                    }

                    var settingEntry = archive.GetEntry("payload/settings.json");
                    var profileEntry = archive.GetEntry("payload/设置方案/工作.json");
                    if (settingEntry == null || profileEntry == null)
                    {
                        Log(8, "脱敏后的当前设置或方案没有进备份");
                        return false;
                    }
                }

                // 当前数据被改坏，仅选设置、书签和均衡器恢复；其余类别必须原样。
                File.WriteAllText(Path.Combine(root, "settings.json"),
                    "{\"Volume\":77,\"LrcApiToken\":\"NEW-LOCAL-TOKEN\",\"RecentStreams\":[\"local-stream\"]," +
                    "\"MetingBaseUrl\":\"http://localhost/new\"}", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(root, "设置方案", "额外.json"), "{\"Volume\":88}", new UTF8Encoding(false));
                var currentHistory = Encoding.UTF8.GetBytes("current-history-158");
                File.WriteAllBytes(Path.Combine(root, "history.json"), currentHistory);
                File.WriteAllBytes(Path.Combine(root, "bookmarks.json"), Encoding.UTF8.GetBytes("current-bookmarks"));
                File.WriteAllBytes(Path.Combine(root, "equalizer-presets.json"), Encoding.UTF8.GetBytes("current-eq"));

                var selected = new[]
                {
                    UserDataBackupComponents.Settings, UserDataBackupComponents.Bookmarks,
                    UserDataBackupComponents.Equalizer
                };
                if (!UserDataBackupRestore.TryStage(backupPath, root, selected, out error) ||
                    !UserDataBackupRestore.HasPending(root))
                {
                    Log(8, "选择类别暂存恢复失败：" + error);
                    return false;
                }

                var restored = UserDataBackupRestore.ApplyPendingOnStartup(root, "1.58.0");
                if (!restored.Success || string.IsNullOrEmpty(restored.SafetyBackupPath) ||
                    !File.Exists(restored.SafetyBackupPath) || UserDataBackupRestore.HasPending(root))
                {
                    Log(8, "下次启动恢复失败或没有留底：" + restored.Message);
                    return false;
                }

                var settings = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "settings.json")))!.AsObject();
                if ((int?)settings["Volume"] != 33 ||
                    (string?)settings["LrcApiToken"] != "NEW-LOCAL-TOKEN" ||
                    (string?)settings["RecentStreams"]?[0] != "local-stream" ||
                    (string?)settings["MetingBaseUrl"] != "http://localhost/new")
                {
                    Log(8, "恢复设置时没有还原备份内容或覆盖了本机凭据：" + settings.ToJsonString());
                    return false;
                }

                if (File.Exists(Path.Combine(root, "设置方案", "额外.json")) ||
                    File.Exists(Path.Combine(root, "设置方案", "工作.json")) == false ||
                    !Bytes(root, "bookmarks.json").SequenceEqual(original["bookmarks.json"]) ||
                    !Bytes(root, "equalizer-presets.json").SequenceEqual(original["equalizer-presets.json"]) ||
                    !Bytes(root, "history.json").SequenceEqual(currentHistory))
                {
                    Log(8, "恢复没有按类别整体替换，或动了未选中的历史");
                    return false;
                }

                if (!UserDataBackup.TryInspect(restored.SafetyBackupPath, out _, out error))
                {
                    Log(8, "自动安全备份本身不可读：" + error);
                    return false;
                }

                if (UserDataBackupRestore.ConsumeResult(root) == null ||
                    UserDataBackupRestore.ConsumeResult(root) != null)
                {
                    Log(8, "恢复结果没有做到只报告一次");
                    return false;
                }

                if (!CheckBackupRejections(folder, backupPath, original["history.json"]))
                    return false;

                if (!CheckRestoreSafetyFailure(folder))
                    return false;

                if (!CheckInterruptedRestoreRollback(folder))
                    return false;

                if (!CheckRollbackAfterPartialApply(folder))
                    return false;

                using (var dialog = new UserDataBackupDialog(Themes.Light))
                {
                    if (!dialog.MenuInfoForTest.HasBackupList || dialog.MenuInfoForTest.RestoreEnabled)
                    {
                        Log(8, "备份与恢复窗口的初始状态或类别列表不对");
                        return false;
                    }
                }

                Log(8, "用户数据备份正常：七类往返、设置与方案脱敏、本机凭据保留、按类别替换、自动留底与一次性结果");
                return true;
            }
            catch (Exception ex)
            {
                Log(8, "用户数据备份测试失败：" + ex);
                return false;
            }
            finally
            {
                try { Directory.Delete(folder, recursive: true); } catch { }
            }
        }

        private static bool CheckBackupRejections(string folder, string goodBackup, byte[] history)
        {
            var root = Path.Combine(folder, "reject-data");
            Directory.CreateDirectory(root);
            File.WriteAllBytes(Path.Combine(root, "history.json"), history);
            var bad = Path.Combine(folder, "bad.zip");
            var sha = Convert.ToHexString(SHA256.HashData(history));
            MakeBackupZip(bad, "{\"format\":\"local-player-user-data-backup\",\"version\":1," +
                "\"components\":[{\"id\":\"history\",\"files\":[{\"path\":\"../escape.txt\",\"length\":1," +
                "\"sha256\":\"" + new string('0', 64) + "\"}]}]}", null, Array.Empty<byte>());
            if (UserDataBackup.TryInspect(bad, out _, out _) ||
                UserDataBackupRestore.TryStage(bad, root, new[] { "history" }, out _) ||
                UserDataBackupRestore.HasPending(root))
            {
                Log(8, "带路径穿越的备份没有被整份拒绝");
                return false;
            }

            MakeBackupZip(bad, "{\"format\":\"local-player-user-data-backup\",\"version\":1," +
                "\"components\":[{\"id\":\"history\",\"files\":[{\"path\":\"history.json\",\"length\":1," +
                "\"sha256\":\"" + new string('0', 64) + "\"}]}]}", "payload/history.json", new byte[] { 1 });
            if (UserDataBackup.TryInspect(bad, out _, out _) ||
                UserDataBackupRestore.TryStage(bad, root, new[] { "history" }, out _))
            {
                Log(8, "哈希不匹配的备份没有被拒绝");
                return false;
            }

            var truncated = Path.Combine(folder, "truncated.zip");
            File.WriteAllBytes(truncated, File.ReadAllBytes(goodBackup).Take(120).ToArray());
            if (UserDataBackup.TryInspect(truncated, out _, out _) ||
                UserDataBackupRestore.HasPending(root))
            {
                Log(8, "截断的备份没有被拒绝");
                return false;
            }

            // 暂存后故意改坏实际文件；启动时不能把坏内容写进活动数据。
            var good = Path.Combine(folder, "stage.zip");
            var source = Path.Combine(folder, "stage-data");
            Directory.CreateDirectory(source);
            File.WriteAllBytes(Path.Combine(source, "history.json"), history);
            UserDataBackup.TryCreate(source, new[] { "history" }, good, "1.58.0", out _);
            if (!UserDataBackupRestore.TryStage(good, source, new[] { "history" }, out _))
                return false;
            var staged = Path.Combine(source, "恢复暂存", "pending", "files", "history.json");
            File.WriteAllBytes(staged, new byte[] { 9, 9, 9 });
            var result = UserDataBackupRestore.ApplyPendingOnStartup(source, "1.58.0");
            if (result.Success || !Bytes(source, "history.json").SequenceEqual(history) ||
                UserDataBackupRestore.HasPending(source))
            {
                Log(8, "暂存文件被改坏后仍应用了恢复或动了原数据");
                return false;
            }

            UserDataBackupRestore.ConsumeResult(source);
            return true;
        }

        private static bool CheckRestoreSafetyFailure(string folder)
        {
            var root = Path.Combine(folder, "locked-data");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "settings.json"), "{\"Volume\":10}");
            File.WriteAllText(Path.Combine(root, "history.json"), "old");
            var backup = Path.Combine(folder, "locked.zip");
            if (!UserDataBackup.TryCreate(root, new[] { "history" }, backup, "1.58.0", out _))
                return false;
            File.WriteAllText(Path.Combine(root, "history.json"), "changed");
            if (!UserDataBackupRestore.TryStage(backup, root, new[] { "history" }, out _))
                return false;

            bool applied;
            bool pending;
            using (var hold = new FileStream(Path.Combine(root, "history.json"),
                       FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var result = UserDataBackupRestore.ApplyPendingOnStartup(root, "1.58.0");
                applied = result.Success;
                pending = UserDataBackupRestore.HasPending(root);
            }

            if (applied || File.ReadAllText(Path.Combine(root, "history.json")) != "changed" || pending)
            {
                Log(8, "自动安全备份写不出时仍然开始恢复，或原数据被改动");
                return false;
            }

            UserDataBackupRestore.ConsumeResult(root);
            return true;
        }

        private static bool CheckInterruptedRestoreRollback(string folder)
        {
            var root = Path.Combine(folder, "rollback-data");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "history.json"), "before");
            var backup = Path.Combine(folder, "rollback.zip");
            if (!UserDataBackup.TryCreate(root, new[] { "history" }, backup, "1.58.0", out _) ||
                !UserDataBackupRestore.TryStage(backup, root, new[] { "history" }, out _))
                return false;
            var work = Path.Combine(root, "恢复暂存");
            Directory.CreateDirectory(Path.Combine(work, "rollback"));
            File.WriteAllText(Path.Combine(work, "rollback", "history.json"), "before");
            File.WriteAllText(Path.Combine(work, "targets.txt"), "history.json");
            File.WriteAllText(Path.Combine(root, "history.json"), "half-restored");
            File.WriteAllText(Path.Combine(work, "applying"), "applying");
            var result = UserDataBackupRestore.ApplyPendingOnStartup(root, "1.58.0");
            if (result.Success || File.ReadAllText(Path.Combine(root, "history.json")) != "before" ||
                UserDataBackupRestore.HasPending(root))
            {
                Log(8, "上次恢复中断后没有先还原原始数据：" + result.Message);
                return false;
            }

            UserDataBackupRestore.ConsumeResult(root);
            return true;
        }

        private static bool CheckRollbackAfterPartialApply(string folder)
        {
            var root = Path.Combine(folder, "partial-data");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "settings.json"), "{\"Volume\":10}");
            File.WriteAllText(Path.Combine(root, "history.json"), "old");
            var backup = Path.Combine(folder, "partial.zip");
            if (!UserDataBackup.TryCreate(root, new[]
                {
                    UserDataBackupComponents.Settings, UserDataBackupComponents.History
                }, backup, "1.58.0", out _) ||
                !UserDataBackupRestore.TryStage(backup, root, new[]
                {
                    UserDataBackupComponents.Settings, UserDataBackupComponents.History
                }, out _))
                return false;

            File.WriteAllText(Path.Combine(root, "settings.json"), "{\"Volume\":77}");
            File.WriteAllText(Path.Combine(root, "history.json"), "changed");
            var pending = Path.Combine(root, "恢复暂存", "pending");
            var staged = Path.Combine(pending, "files", "settings.json");
            var garbage = Encoding.UTF8.GetBytes("not json, but hashes match");
            File.WriteAllBytes(staged, garbage);
            var planPath = Path.Combine(pending, "plan.json");
            var plan = JsonNode.Parse(File.ReadAllText(planPath))!.AsObject();
            var settingFile = plan["files"]!.AsArray()
                .Select(n => n!.AsObject())
                .First(n => (string?)n["path"] == "settings.json");
            settingFile["length"] = garbage.Length;
            settingFile["sha256"] = Convert.ToHexString(SHA256.HashData(garbage));
            File.WriteAllText(planPath, plan.ToJsonString());

            var result = UserDataBackupRestore.ApplyPendingOnStartup(root, "1.58.0");
            if (result.Success ||
                File.ReadAllText(Path.Combine(root, "settings.json")) != "{\"Volume\":77}" ||
                File.ReadAllText(Path.Combine(root, "history.json")) != "changed" ||
                UserDataBackupRestore.HasPending(root))
            {
                Log(8, "替换中途失败后没有还原全部已替换文件：" + result.Message);
                return false;
            }

            UserDataBackupRestore.ConsumeResult(root);
            return true;
        }

        private static void MakeBackupZip(
            string path, string manifest, string? payloadName, byte[] payload)
        {
            if (File.Exists(path)) File.Delete(path);
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
            var entry = archive.CreateEntry("manifest.json");
            using (var output = entry.Open()) output.Write(Encoding.UTF8.GetBytes(manifest));
            if (payloadName != null)
            {
                var file = archive.CreateEntry(payloadName);
                using var output = file.Open();
                output.Write(payload);
            }
        }

        private static byte[] Bytes(string root, string relative) =>
            File.ReadAllBytes(Path.Combine(root, relative));
    }
}

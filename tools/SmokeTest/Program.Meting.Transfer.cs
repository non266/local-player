using System.Text.Json;

// 1.49.0：Meting 收藏多选删除、v1 四字段导出导入与覆盖 / 保留策略。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckMetingIdTransferCore()
        {
            MetingIds.ResetForTest();
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-meting-transfer-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                MetingIds.Save(MetingServer.Netease, MetingKind.Song, "111", "最初");
                MetingIds.Save(MetingServer.Tencent, MetingKind.Playlist, "222", "第二");
                MetingIds.Save(MetingServer.Netease, MetingKind.Playlist, "333", "");
                var exported = Path.Combine(root, "ids.json");
                var beforeExport = MetingIds.List().Select(item =>
                    item.Server + "|" + item.Kind + "|" + item.Id + "|" + item.Note).ToArray();

                var exportResult = MetingIds.ExportTo(exported);
                if (!exportResult.Ok || exportResult.Exported != 3 || !File.Exists(exported))
                {
                    Log(41, "Meting 导入导出：导出没有成功，或导出条数不对");
                    return false;
                }

                var exportText = File.ReadAllText(exported);
                using (var document = JsonDocument.Parse(exportText))
                {
                    var rootElement = document.RootElement;
                    if (!rootElement.TryGetProperty("v", out var version) || version.GetInt32() != 1 ||
                        !rootElement.TryGetProperty("entries", out var entries) ||
                        entries.GetArrayLength() != 3)
                    {
                        Log(41, "Meting 导入导出：导出文件不是 v1 / entries 形状");
                        return false;
                    }

                    foreach (var entry in entries.EnumerateArray())
                    {
                        var fields = entry.EnumerateObject().Select(property => property.Name)
                            .OrderBy(name => name, StringComparer.Ordinal).ToArray();
                        if (!fields.SequenceEqual(new[] { "id", "kind", "note", "server" }))
                        {
                            Log(41, "Meting 导入导出：导出条目多带或少带了字段（" + string.Join(",", fields) + "）");
                            return false;
                        }
                    }
                }

                if (exportText.Contains(SettingsBaseUrlToken, StringComparison.OrdinalIgnoreCase) ||
                    exportText.Contains("token", StringComparison.OrdinalIgnoreCase))
                {
                    Log(41, "Meting 导入导出：导出文件里出现了 API 地址 / token");
                    return false;
                }

                var originalLive = File.ReadAllText(MetingIds.FilePath);
                var blockedExport = MetingIds.ExportTo(MetingIds.FilePath);
                if (blockedExport.Ok || File.ReadAllText(MetingIds.FilePath) != originalLive)
                {
                    Log(41, "Meting 导入导出：竟然允许导出到正在使用的 Meting ID.json");
                    return false;
                }

                // 空库导入：顺序与内容完全往返；再次导入只保留、不重复新增。
                MetingIds.ResetForTest();
                var preview = MetingIds.PreviewImport(exported);
                if (!preview.Ok || preview.Valid != 3 || preview.New != 3 || preview.Existing != 0 ||
                    preview.Invalid != 0 || preview.Duplicates != 0)
                {
                    Log(41, "Meting 导入导出：空库预览的计数不对");
                    return false;
                }

                var imported = MetingIds.ImportFrom(exported, MetingIdImportConflictPolicy.KeepExisting);
                var afterImport = MetingIds.List().Select(item =>
                    item.Server + "|" + item.Kind + "|" + item.Id + "|" + item.Note).ToArray();
                if (!imported.Ok || imported.Added != 3 || imported.Updated != 0 ||
                    imported.Unchanged != 0 || !afterImport.SequenceEqual(beforeExport))
                {
                    Log(41, "Meting 导入导出：空库导入没有按原顺序恢复全部记录");
                    return false;
                }

                var liveAfterImport = File.ReadAllText(MetingIds.FilePath);
                var again = MetingIds.ImportFrom(exported, MetingIdImportConflictPolicy.KeepExisting);
                if (!again.Ok || again.Added != 0 || again.Updated != 0 || again.Unchanged != 3 ||
                    MetingIds.List().Count != 3 || File.ReadAllText(MetingIds.FilePath) != liveAfterImport)
                {
                    Log(41, "Meting 导入导出：相同文件重复导入又新增了一遍，或改写了文件");
                    return false;
                }

                // 导入文件的个别坏记录、重复键；已有看 Keep/Overwrite 两种策略。
                var localOnly = Path.Combine(root, "local-only.json");
                var transferText =
                    "{\"v\":1,\"entries\":["
                    + "{\"server\":\"netease\",\"kind\":\"song\",\"id\":\"111\",\"note\":\"导入的新备注\"},"
                    + "{\"server\":\"netease\",\"kind\":\"song\",\"id\":\"900\",\"note\":\"第一次\"},"
                    + "{\"server\":\"netease\",\"kind\":\"song\",\"id\":\"900\",\"note\":\"最后的备注\"},"
                    + "{\"server\":\"bad\",\"kind\":\"song\",\"id\":\"901\",\"note\":\"坏平台\"},"
                    + "{\"server\":\"tencent\",\"kind\":\"playlist\",\"id\":\"222\",\"note\":\"存在的备注\"}"
                    + "]}";
                File.WriteAllText(localOnly, transferText);

                var mixedPreview = MetingIds.PreviewImport(localOnly);
                if (!mixedPreview.Ok || mixedPreview.Valid != 3 || mixedPreview.Existing != 2 ||
                    mixedPreview.New != 1 || mixedPreview.Invalid != 1 || mixedPreview.Duplicates != 1)
                {
                    Log(41, "Meting 导入导出：混合文件的预览计数不对（应 3 有效 / 2 已有 / 1 新 / 1 无效 / 1 重复）");
                    return false;
                }

                var keep = MetingIds.ImportFrom(localOnly, MetingIdImportConflictPolicy.KeepExisting);
                if (!keep.Ok || keep.Added != 1 || keep.Updated != 0 || keep.Unchanged != 2 ||
                    keep.Invalid != 1 || keep.Duplicates != 1 ||
                    MetingIds.List().First(item => item.Id == "111").Note != "最初" ||
                    MetingIds.List().First(item => item.Id == "900").Note != "最后的备注")
                {
                    Log(41, "Meting 导入导出：保留已有策略覆盖了本机备注，或新记录备注不是文件最后一个重复值");
                    return false;
                }

                var indexBeforeOverwrite = MetingIds.List().ToList().FindIndex(item => item.Id == "111");
                var overwrite = MetingIds.ImportFrom(localOnly, MetingIdImportConflictPolicy.OverwriteExisting);
                if (!overwrite.Ok || overwrite.Added != 0 || overwrite.Updated != 2 ||
                    overwrite.Unchanged != 1 ||
                    MetingIds.List().First(item => item.Id == "111").Note != "导入的新备注" ||
                    MetingIds.List().First(item => item.Id == "222").Note != "存在的备注" ||
                    MetingIds.List().ToList().FindIndex(item => item.Id == "111") != indexBeforeOverwrite)
                {
                    Log(41, "Meting 导入导出：覆盖策略没有只改备注 / 保持原位置，或 Unchanged 计数不对");
                    return false;
                }

                // 超过 500 条整次拒绝，不截断；原文件不变。
                var beforeOverflow = File.ReadAllText(MetingIds.FilePath);
                var overflowEntries = new List<object>();
                for (var i = 0; i < MetingIds.MaximumEntries; i++)
                {
                    overflowEntries.Add(new
                    {
                        server = "netease",
                        kind = "song",
                        id = "bulk-" + i,
                        note = "超限"
                    });
                }

                var overflowFile = Path.Combine(root, "overflow.json");
                File.WriteAllText(overflowFile, JsonSerializer.Serialize(new { v = 1, entries = overflowEntries }));
                var overflowPreview = MetingIds.PreviewImport(overflowFile);
                var overflow = MetingIds.ImportFrom(overflowFile, MetingIdImportConflictPolicy.KeepExisting);
                if (!overflowPreview.Ok || overflowPreview.New != MetingIds.MaximumEntries ||
                    overflow.Ok || !overflow.Error.Contains("上限", StringComparison.Ordinal) ||
                    MetingIds.List().Count != 4 || File.ReadAllText(MetingIds.FilePath) != beforeOverflow)
                {
                    Log(41, "Meting 导入导出：超过 500 条的导入没有整次拒绝 / 截断写盘");
                    return false;
                }

                // 坏版本、全无效、超大小、找不到：只报错，不动收藏。
                var badVersion = Path.Combine(root, "bad-version.json");
                File.WriteAllText(badVersion, "{\"v\":9,\"entries\":[]}");
                var allInvalid = Path.Combine(root, "all-invalid.json");
                File.WriteAllText(allInvalid, "{\"v\":1,\"entries\":[{\"server\":\"bad\",\"kind\":\"song\",\"id\":\"1\",\"note\":\"x\"}]}");
                var tooLarge = Path.Combine(root, "too-large.json");
                File.WriteAllBytes(tooLarge, new byte[1024 * 1024 + 1]);
                var afterErrors = File.ReadAllText(MetingIds.FilePath);

                var badVersionResult = MetingIds.ImportFrom(badVersion, MetingIdImportConflictPolicy.KeepExisting);
                var allInvalidResult = MetingIds.ImportFrom(allInvalid, MetingIdImportConflictPolicy.KeepExisting);
                var tooLargeResult = MetingIds.ImportFrom(tooLarge, MetingIdImportConflictPolicy.KeepExisting);
                var missingResult = MetingIds.ImportFrom(
                    Path.Combine(root, "missing.json"), MetingIdImportConflictPolicy.KeepExisting);
                var blocker = Path.Combine(root, "export-path-blocker");
                File.WriteAllText(blocker, "not a directory");
                var missingFolderResult = MetingIds.ExportTo(Path.Combine(blocker, "ids.json"));
                var fileUnchanged = File.ReadAllText(MetingIds.FilePath) == afterErrors;

                if (badVersionResult.Ok || allInvalidResult.Ok || tooLargeResult.Ok ||
                    missingResult.Ok || missingFolderResult.Ok || !fileUnchanged)
                {
                    Log(41, "Meting 导入导出：坏版本 / 全无效 / 超大小 / 找不到 / 写不进去时仍报成功或改了收藏（"
                            + "bad=" + badVersionResult.Ok + "，allInvalid=" + allInvalidResult.Ok
                            + "，large=" + tooLargeResult.Ok + "，missing=" + missingResult.Ok
                            + "，exportMissingFolder=" + missingFolderResult.Ok
                            + "，fileUnchanged=" + fileUnchanged + "）");
                    return false;
                }

                // 多选删除：精确删，不认识的或已不在的只计 Absent；文件坏时一条不许动。
                var toDelete = new[]
                {
                    new MetingSavedId(MetingServer.Netease, MetingKind.Song, "111", "ignored"),
                    new MetingSavedId(MetingServer.Tencent, MetingKind.Playlist, "222", "ignored"),
                    new MetingSavedId(MetingServer.Netease, MetingKind.Song, "111", "duplicate"),
                    new MetingSavedId(MetingServer.Netease, MetingKind.Song, "missing", "ignored")
                };
                var deleted = MetingIds.DeleteMany(toDelete);
                if (!deleted.Ok || deleted.Deleted != 2 || deleted.Absent != 1 ||
                    MetingIds.List().Any(item => item.Id == "111" || item.Id == "222"))
                {
                    Log(41, "Meting 导入导出：多选删除删多了 / 少了，或重复 / 缺失身份计数不对");
                    return false;
                }

                // 批量删除 / 导入的原子写失败：内存与磁盘都不能变。
                var beforeWriteFail = File.ReadAllText(MetingIds.FilePath);
                var idsAfterDelete = MetingIds.List().Select(item => item.Id).ToArray();
                MetingIds.BeforeWriteForTest = () => throw new IOException("注入的 Meting 收藏写入失败");
                var failedDelete = MetingIds.DeleteMany(new[]
                {
                    new MetingSavedId(MetingServer.Netease, MetingKind.Playlist, "333", "ignored")
                });
                var failedImport = MetingIds.ImportFrom(localOnly, MetingIdImportConflictPolicy.KeepExisting);
                MetingIds.BeforeWriteForTest = null;

                if (failedDelete.Ok || failedImport.Ok ||
                    !MetingIds.List().Select(item => item.Id).SequenceEqual(idsAfterDelete) ||
                    File.ReadAllText(MetingIds.FilePath) != beforeWriteFail)
                {
                    Log(41, "Meting 导入导出：批量删除 / 导入写失败时改了内存或磁盘");
                    return false;
                }

                var corrupt = "{\"v\":1,\"entries\":\"not-array\"}";
                File.WriteAllText(MetingIds.FilePath, corrupt);
                MetingIds.ReloadForTest();
                var refused = MetingIds.DeleteMany(new[]
                {
                    new MetingSavedId(MetingServer.Netease, MetingKind.Playlist, "333", "ignored")
                });
                if (refused.Ok || File.ReadAllText(MetingIds.FilePath) != corrupt)
                {
                    Log(41, "Meting 导入导出：收藏文件读坏时批量删除仍改写了原文件");
                    return false;
                }

                return true;
            }
            finally
            {
                MetingIds.ResetForTest();
                TryDeleteDirectory(root);
            }
        }

        // 只用于确认导出正文里没有正在用的 API 地址；本身不是真实 base URL。
        private const string SettingsBaseUrlToken = "MetingBaseUrl";

        private static bool CheckMetingIdBatchDialog()
        {
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-meting-transfer-ui-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                MetingIds.ResetForTest();
                MetingIds.Save(MetingServer.Netease, MetingKind.Song, "111", "最初");
                MetingIds.Save(MetingServer.Netease, MetingKind.Playlist, "222", "第二");
                MetingIds.Save(MetingServer.Tencent, MetingKind.Song, "333", "第三");
                MetingIds.Save(MetingServer.Tencent, MetingKind.Playlist, "444", "第四");
                var exported = Path.Combine(root, "from-dialog.json");

                using (var manager = new MetingIdsDialog())
                {
                    manager.Show();
                    PumpMessages(100);

                    if (!manager.LayoutOkForTest())
                    {
                        Log(41, "Meting ID 多选：管理窗口的搜索框 / 列表 / 标签 / 按钮重叠、越界或裁字");
                        return false;
                    }

                    if (!manager.ImportEnabledForTest || !manager.ExportEnabledForTest)
                    {
                        Log(41, "Meting ID 多选：有记录且文件可读时导入 / 导出仍禁用");
                        return false;
                    }

                    manager.SelectRowsForTest(0, 1, 2);
                    if (manager.UseEnabledForTest || manager.EditEnabledForTest ||
                        !manager.DeleteEnabledForTest)
                    {
                        Log(41, "Meting ID 多选：选中多条后回填 / 改备注仍可用，或删除不可用");
                        return false;
                    }

                    if (!manager.DeleteSelectedForTest() || manager.RowCountForTest != 1 ||
                        MetingIds.List().Count != 1 || MetingIds.List()[0].Id != "111")
                    {
                        Log(41, "Meting ID 多选：批量删除没有只删掉选中的三条");
                        return false;
                    }

                    if (!manager.ExportToPathForTest(exported) || !File.Exists(exported) ||
                        !manager.NoticeForTest.Contains("已导出全部 1 条", StringComparison.Ordinal))
                    {
                        Log(41, "Meting ID 多选：窗口导出没有写出文件或没有显示条数");
                        return false;
                    }
                }

                // 用同一身份和一条新记录测试导入；文件里还混了一条无效记录。
                var transfer = "{\"v\":1,\"entries\":["
                               + "{\"server\":\"netease\",\"kind\":\"song\",\"id\":\"111\",\"note\":\"导入的备注\"},"
                               + "{\"server\":\"tencent\",\"kind\":\"playlist\",\"id\":\"900\",\"note\":\"新来的\"},"
                               + "{\"server\":\"bad\",\"kind\":\"song\",\"id\":\"901\",\"note\":\"坏记录\"}"
                               + "]}";
                File.WriteAllText(exported, transfer);
                MetingIds.UpdateNote(MetingServer.Netease, MetingKind.Song, "111", "本机备注");
                var beforeKeep = File.ReadAllText(MetingIds.FilePath);
                var promptExisting = -1;

                using (var manager = new MetingIdsDialog())
                {
                    manager.Show();
                    PumpMessages(100);
                    manager.SetImportConflictPromptForTest(preview =>
                    {
                        promptExisting = preview.Existing;
                        return MetingIdImportConflictPolicy.KeepExisting;
                    });

                    if (!manager.ImportFromPathForTest(exported) ||
                        promptExisting != 1 ||
                        MetingIds.List().Count != 2 ||
                        MetingIds.List().First(item => item.Id == "111").Note != "本机备注" ||
                        MetingIds.List().First(item => item.Id == "900").Note != "新来的" ||
                        !manager.NoticeForTest.Contains("新增 1 条", StringComparison.Ordinal) ||
                        !manager.NoticeForTest.Contains("保留已有 1 条", StringComparison.Ordinal))
                    {
                        Log(41, "Meting ID 多选：导入“保留已有”覆盖了本机备注、少了新记录，或计数提示不对");
                        return false;
                    }

                    manager.SetImportConflictPromptForTest(_ => MetingIdImportConflictPolicy.OverwriteExisting);
                    if (!manager.ImportFromPathForTest(exported) ||
                        MetingIds.List().First(item => item.Id == "111").Note != "导入的备注" ||
                        !manager.NoticeForTest.Contains("更新备注 1 条", StringComparison.Ordinal))
                    {
                        Log(41, "Meting ID 多选：导入“覆盖已有”没有更新备注或提示不对");
                        return false;
                    }

                    var beforeCancel = File.ReadAllText(MetingIds.FilePath);
                    manager.SetImportConflictPromptForTest(_ => null);
                    if (manager.ImportFromPathForTest(exported) ||
                        File.ReadAllText(MetingIds.FilePath) != beforeCancel)
                    {
                        Log(41, "Meting ID 多选：取消冲突询问后仍执行了导入");
                        return false;
                    }
                }

                MetingIds.ResetForTest();
                using (var empty = new MetingIdsDialog())
                {
                    empty.Show();
                    PumpMessages(80);
                    if (!empty.ImportEnabledForTest || empty.ExportEnabledForTest)
                    {
                        Log(41, "Meting ID 多选：空收藏时应能导入，不能导出");
                        return false;
                    }
                }

                return true;
            }
            finally
            {
                MetingIds.ResetForTest();
                TryDeleteDirectory(root);
            }
        }
    }
}

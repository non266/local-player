using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace 播放器.Core
{
    /// <summary>导入时遇到本机已有的身份：保留本机备注，或用导入备注覆盖。</summary>
    public enum MetingIdImportConflictPolicy
    {
        KeepExisting,
        OverwriteExisting
    }

    /// <summary>
    /// Meting 收藏批量操作 / 导入导出的一次结果（1.49.0）。
    /// 字段按操作使用：删除看 Deleted/Absent，导出看 Exported，导入看 Valid/Existing/New/...
    /// </summary>
    public sealed class MetingIdBatchResult
    {
        public bool Ok { get; internal set; } = true;

        public string Error { get; internal set; } = string.Empty;

        public int Deleted { get; internal set; }

        public int Absent { get; internal set; }

        public int Exported { get; internal set; }

        /// <summary>导入文件里有效、去重后的记录数（预览和实际导入都有）。</summary>
        public int Valid { get; internal set; }

        public int Existing { get; internal set; }

        public int New { get; internal set; }

        public int Added { get; internal set; }

        public int Updated { get; internal set; }

        public int Unchanged { get; internal set; }

        public int Invalid { get; internal set; }

        public int Duplicates { get; internal set; }

        internal static MetingIdBatchResult Success() => new MetingIdBatchResult();

        internal static MetingIdBatchResult Fail(string error) =>
            new MetingIdBatchResult { Ok = false, Error = error };
    }

    public static partial class MetingIds
    {
        /// <summary>
        /// 一次原子删除多条收藏（1.49.0）。已不在的身份只计数，不阻碍其余删除；
        /// 整体文件读不出来时拒绝，写失败时内存与磁盘都不变。
        /// </summary>
        public static MetingIdBatchResult DeleteMany(IEnumerable<MetingSavedId?>? entries)
        {
            lock (Sync)
            {
                EnsureLoaded();
                if (_loadError != null) return ImportBlockedByLoadError();

                var result = MetingIdBatchResult.Success();
                if (entries == null) return result;

                var identities = new List<(MetingServer Server, MetingKind Kind, string Id)>();
                var seen = new HashSet<string>(StringComparer.Ordinal);

                foreach (var item in entries)
                {
                    if (item == null) continue;
                    if (!TryValidateIdentity(item.Server, item.Kind, item.Id, out var cleanId, out _))
                        continue;

                    var key = ServerValue(item.Server) + "\0" + KindValue(item.Kind) + "\0" + cleanId;
                    if (!seen.Add(key)) continue;
                    identities.Add((item.Server, item.Kind, cleanId));
                }

                if (identities.Count == 0) return result;

                var copy = Copy(Entries);

                foreach (var identity in identities)
                {
                    var removed = copy.RemoveAll(entry => SameKey(entry, identity.Server, identity.Kind, identity.Id));
                    if (removed > 0) result.Deleted += removed;
                    else result.Absent++;
                }

                if (result.Deleted == 0) return result;

                if (!TryPersist(copy, out var error))
                    return MetingIdBatchResult.Fail(error);

                Entries.Clear();
                Entries.AddRange(copy);
                _loadWarning = string.Empty;
                return result;
            }
        }

        /// <summary>
        /// 把全部有效收藏写成与 live 文件相同的 v1 四字段格式（1.49.0）。
        /// 不导出 API 地址 / token / 分享链接，也不覆盖正在使用的 <c>Meting ID.json</c>。
        /// </summary>
        public static MetingIdBatchResult ExportTo(string path)
        {
            lock (Sync)
            {
                EnsureLoaded();
                if (_loadError != null) return ImportBlockedByLoadError();
                if (string.IsNullOrWhiteSpace(path)) return MetingIdBatchResult.Fail("导出路径为空");
                if (Entries.Count == 0) return MetingIdBatchResult.Fail("没有可导出的已保存 ID");

                try
                {
                    if (string.Equals(
                            Path.GetFullPath(path),
                            Path.GetFullPath(FilePath),
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return MetingIdBatchResult.Fail("不能导出到正在使用的 Meting ID.json，请另选文件");
                    }
                }
                catch (Exception ex)
                {
                    return MetingIdBatchResult.Fail("导出路径无效：" + ex.Message);
                }

                try
                {
                    var document = new Document
                    {
                        Version = 1,
                        Entries = Entries.Select(Clone).ToList()
                    };
                    SafeFile.WriteAllText(path, JsonSerializer.Serialize(document, JsonOptions));
                }
                catch (Exception ex)
                {
                    return MetingIdBatchResult.Fail("导出已保存的 ID 失败：" + ex.Message);
                }

                return new MetingIdBatchResult { Exported = Entries.Count };
            }
        }

        /// <summary>
        /// 只解析导入文件并与当前收藏比较，不改内存或磁盘。窗口先看它有没有 Existing，
        /// 再让用户决定覆盖还是保留本机备注。
        /// </summary>
        public static MetingIdBatchResult PreviewImport(string path)
        {
            lock (Sync)
            {
                EnsureLoaded();
                if (_loadError != null) return ImportBlockedByLoadError();

                var parsed = ParseImportFile(path, out var imported);
                if (!parsed.Ok) return parsed;

                foreach (var item in imported)
                {
                    TryReadServer(item.Server, out var server);
                    TryReadKind(item.Kind, out var kind);
                    if (Find(server, kind, item.Id) != null) parsed.Existing++;
                    else parsed.New++;
                }

                return parsed;
            }
        }

        /// <summary>
        /// 从 v1 文件导入（1.49.0）。同名身份按策略保留或覆盖备注，不动位置；
        /// 新键按文件顺序插到最前。超 500 条整次拒绝，绝不截断；写失败不变。
        /// </summary>
        public static MetingIdBatchResult ImportFrom(string path, MetingIdImportConflictPolicy policy)
        {
            lock (Sync)
            {
                EnsureLoaded();
                if (_loadError != null) return ImportBlockedByLoadError();

                var result = ParseImportFile(path, out var imported);
                if (!result.Ok) return result;

                var copy = Copy(Entries);
                var newEntries = new List<Entry>();

                foreach (var item in imported)
                {
                    TryReadServer(item.Server, out var server);
                    TryReadKind(item.Kind, out var kind);
                    var target = Find(copy, server, kind, item.Id);

                    if (target == null)
                    {
                        newEntries.Add(Clone(item));
                        continue;
                    }

                    result.Existing++;
                    var overwrite = policy == MetingIdImportConflictPolicy.OverwriteExisting;
                    if (overwrite && !string.Equals(target.Note, item.Note, StringComparison.Ordinal))
                    {
                        target.Note = item.Note;
                        result.Updated++;
                    }
                    else
                    {
                        result.Unchanged++;
                    }
                }

                result.New = newEntries.Count;
                result.Valid = imported.Count;

                if (newEntries.Count > 0 && copy.Count + newEntries.Count > MaximumEntries)
                {
                    return MetingIdBatchResult.Fail(
                        "导入后会超过已保存 ID 的上限（" + MaximumEntries + " 条）；本次没有导入，请先删除一些再试");
                }

                if (newEntries.Count > 0)
                {
                    // 文件内已经是去重后的顺序；整批放到最前，保持导出顺序。
                    copy.InsertRange(0, newEntries);
                    result.Added = newEntries.Count;
                }

                if (result.Added == 0 && result.Updated == 0) return result;

                if (!TryPersist(copy, out var error))
                    return MetingIdBatchResult.Fail(error);

                Entries.Clear();
                Entries.AddRange(copy);
                _loadWarning = string.Empty;
                return result;
            }
        }

        private static MetingIdBatchResult ImportBlockedByLoadError() =>
            MetingIdBatchResult.Fail("已保存的 ID 文件当前读不出来，原文件没有改动：" + _loadError);

        private static MetingIdBatchResult ParseImportFile(string path, out List<Entry> imported)
        {
            imported = new List<Entry>();
            var result = MetingIdBatchResult.Success();

            if (string.IsNullOrWhiteSpace(path))
                return MetingIdBatchResult.Fail("没有选择要导入的文件");

            Document? document;

            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) return MetingIdBatchResult.Fail("要导入的文件不存在");
                if (info.Length > MaximumFileBytes)
                    return MetingIdBatchResult.Fail("导入文件超过 1024 KiB，无法读取");

                var json = File.ReadAllText(path);
                document = JsonSerializer.Deserialize<Document>(json, JsonOptions);
            }
            catch (Exception ex)
            {
                return MetingIdBatchResult.Fail("读取导入文件失败：" + ex.Message);
            }

            if (document == null) return MetingIdBatchResult.Fail("导入文件内容为空");
            if (document.Version != 1) return MetingIdBatchResult.Fail("不认识这个导入文件版本（只支持 v1）");
            if (document.Entries == null) return MetingIdBatchResult.Fail("导入文件里没有 entries 列表");
            if (document.Entries.Count > MaximumEntries)
                return MetingIdBatchResult.Fail("导入文件超过 " + MaximumEntries + " 条上限");

            var byKey = new Dictionary<string, Entry>(StringComparer.Ordinal);

            foreach (var item in document.Entries)
            {
                if (item == null ||
                    !TryReadServer(item.Server, out var server) ||
                    !TryReadKind(item.Kind, out var kind))
                {
                    result.Invalid++;
                    continue;
                }

                var id = Meting.NormalizeId(item.Id);
                if (id.Length == 0 ||
                    !TryNormalizeNote(item.Note, out var note, out _))
                {
                    result.Invalid++;
                    continue;
                }

                var key = ServerValue(server) + "\0" + KindValue(kind) + "\0" + id;

                if (byKey.TryGetValue(key, out var duplicate))
                {
                    duplicate.Note = note;
                    result.Duplicates++;
                    continue;
                }

                var entry = new Entry
                {
                    Server = ServerValue(server),
                    Kind = KindValue(kind),
                    Id = id,
                    Note = note
                };
                byKey[key] = entry;
                imported.Add(entry);
            }

            result.Valid = imported.Count;

            if (imported.Count == 0)
            {
                return MetingIdBatchResult.Fail(
                    result.Invalid > 0
                        ? "导入文件里没有有效记录（跳过 " + result.Invalid + " 条）"
                        : "导入文件里没有有效记录");
            }

            return result;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace 播放器.Core
{
    /// <summary>读取书签备份文本的结果；整份格式不对时 Entries 为空，Error 可直接显示。</summary>
    public sealed class PlaybackBookmarkBackupParseResult
    {
        private PlaybackBookmarkBackupParseResult(
            bool ok, string error, IReadOnlyList<PlaybackBookmarkLibraryEntry> entries,
            int skippedCount, int repairedIdCount)
        {
            Ok = ok;
            Error = error;
            Entries = entries;
            SkippedCount = skippedCount;
            RepairedIdCount = repairedIdCount;
        }

        public bool Ok { get; }

        public string Error { get; }

        public IReadOnlyList<PlaybackBookmarkLibraryEntry> Entries { get; }

        public int SkippedCount { get; }

        public int RepairedIdCount { get; }

        internal static PlaybackBookmarkBackupParseResult Success(
            IReadOnlyList<PlaybackBookmarkLibraryEntry> entries, int skippedCount, int repairedIdCount) =>
            new(true, string.Empty, entries, skippedCount, repairedIdCount);

        internal static PlaybackBookmarkBackupParseResult Fail(string error) =>
            new(false, error, Array.Empty<PlaybackBookmarkLibraryEntry>(), 0, 0);
    }

    /// <summary>导入合并的结果；整批失败时内存与磁盘都保持导入前。</summary>
    public sealed class PlaybackBookmarkImportResult
    {
        private PlaybackBookmarkImportResult(
            bool ok, string error, int addedCount, int duplicateCount, int reassignedIdCount)
        {
            Ok = ok;
            Error = error;
            AddedCount = addedCount;
            DuplicateCount = duplicateCount;
            ReassignedIdCount = reassignedIdCount;
        }

        public bool Ok { get; }

        public string Error { get; }

        /// <summary>真正加进库里的条数。</summary>
        public int AddedCount { get; }

        /// <summary>因为路径 + 毫秒 + 备注相同而跳过的条数。</summary>
        public int DuplicateCount { get; }

        /// <summary>撞了已有 ID、由合并补新 ID 的条数。</summary>
        public int ReassignedIdCount { get; }

        internal static PlaybackBookmarkImportResult Success(
            int addedCount, int duplicateCount, int reassignedIdCount) =>
            new(true, string.Empty, addedCount, duplicateCount, reassignedIdCount);

        internal static PlaybackBookmarkImportResult Fail(string error) =>
            new(false, error, 0, 0, 0);
    }

    /// <summary>撤销一次书签库删除的结果；失败时原删除快照仍可再试。</summary>
    public sealed class PlaybackBookmarkRestoreResult
    {
        private PlaybackBookmarkRestoreResult(bool ok, string error, int restoredCount)
        {
            Ok = ok;
            Error = error;
            RestoredCount = restoredCount;
        }

        public bool Ok { get; }

        public string Error { get; }

        public int RestoredCount { get; }

        internal static PlaybackBookmarkRestoreResult Success(int restoredCount) =>
            new(true, string.Empty, restoredCount);

        internal static PlaybackBookmarkRestoreResult Fail(string error) =>
            new(false, error, 0);
    }

    public sealed partial class PlaybackBookmarks
    {
        private const int MaximumIdLength = 64;

        /// <summary>与落盘文件同样的 v1 JSON 文本（固定顺序），用于导出备份。</summary>
        public string ToBackupJson() => SerializeFiles(CloneFiles());

        /// <summary>
        /// 解析一份书签备份文本。与 Load 共用同一套结构 / 版本 / 记录校验；
        /// 坏记录跳过并计数，整份读不出来时返回失败。
        /// </summary>
        public static PlaybackBookmarkBackupParseResult ParseBackup(string? json)
        {
            if (!TryParseStorage(json, out var files, out var skipped, out var repairedIds,
                    out var error))
            {
                return PlaybackBookmarkBackupParseResult.Fail(error);
            }

            var entries = new List<PlaybackBookmarkLibraryEntry>();

            foreach (var pair in files
                         .Where(pair => pair.Value.Count > 0)
                         .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            {
                foreach (var entry in pair.Value
                             .OrderBy(item => item.PositionMs)
                             .ThenBy(item => item.Id, StringComparer.Ordinal))
                {
                    entries.Add(new PlaybackBookmarkLibraryEntry(
                        pair.Key, new PlaybackBookmark(entry.Id, entry.PositionMs, entry.Note)));
                }
            }

            return PlaybackBookmarkBackupParseResult.Success(entries, skipped, repairedIds);
        }

        /// <summary>
        /// 追加式合并导入：不覆盖、不删除现有书签；路径 + 毫秒 + 备注已存在就跳过，
        /// 缺失 / 非法 / 撞键的 ID 补新 ID。任一上限会超出时整批拒绝，只原子写一次。
        /// </summary>
        public PlaybackBookmarkImportResult ImportMany(
            IReadOnlyList<PlaybackBookmarkLibraryEntry>? entries)
        {
            if (entries == null || entries.Count == 0)
                return PlaybackBookmarkImportResult.Success(0, 0, 0);

            if (LoadError != null) return PlaybackBookmarkImportResult.Fail(ReadOnlyFailure());

            var working = CloneFiles();
            var contentKeys = new HashSet<string>(StringComparer.Ordinal);

            foreach (var pair in _files)
            {
                foreach (var item in pair.Value)
                    contentKeys.Add(ContentKey(pair.Key, item.PositionMs, item.Note));
            }

            var total = _files.Values.Sum(list => list.Count);
            var added = 0;
            var duplicates = 0;
            var reassigned = 0;

            foreach (var entry in entries)
            {
                if (entry == null) return PlaybackBookmarkImportResult.Fail("导入数据里有无效记录");

                if (!TryNormalizeLocalPath(entry.FilePath, out var fullPath, out var pathError))
                    return PlaybackBookmarkImportResult.Fail(pathError);

                if (entry.Bookmark == null || entry.Bookmark.PositionMs < 0)
                    return PlaybackBookmarkImportResult.Fail("导入数据里有无效记录");

                if (!TryNormalizeNote(entry.Bookmark.Note, out var cleanNote, out var noteError))
                    return PlaybackBookmarkImportResult.Fail("导入数据里有无效备注：" + noteError);

                var key = ContentKey(fullPath, entry.Bookmark.PositionMs, cleanNote);
                if (!contentKeys.Add(key))
                {
                    duplicates++;
                    continue;
                }

                if (!working.TryGetValue(fullPath, out var list))
                {
                    list = new List<BookmarkEntry>();
                    working[fullPath] = list;
                }

                if (list.Count >= MaximumBookmarksPerFile)
                {
                    return PlaybackBookmarkImportResult.Fail(
                        $"导入后这个文件会超过每文件 {MaximumBookmarksPerFile} 条书签上限，整次没有导入");
                }

                if (total >= MaximumTotalBookmarks)
                {
                    return PlaybackBookmarkImportResult.Fail(
                        $"导入后会超过全部 {MaximumTotalBookmarks} 条书签上限，整次没有导入");
                }

                var id = (entry.Bookmark.Id ?? string.Empty).Trim();
                if (id.Length == 0 || id.Length > MaximumIdLength ||
                    list.Any(item => string.Equals(item.Id, id, StringComparison.Ordinal)))
                {
                    do
                    {
                        id = Guid.NewGuid().ToString("N");
                    } while (list.Any(item => string.Equals(item.Id, id, StringComparison.Ordinal)));

                    reassigned++;
                }

                list.Add(new BookmarkEntry
                {
                    Id = id,
                    PositionMs = entry.Bookmark.PositionMs,
                    Note = cleanNote
                });

                total++;
                added++;
            }

            if (added == 0)
                return PlaybackBookmarkImportResult.Success(0, duplicates, reassigned);

            if (!TryPersist(working, out var writeError))
                return PlaybackBookmarkImportResult.Fail(writeError);

            _files = working;
            return PlaybackBookmarkImportResult.Success(added, duplicates, reassigned);
        }

        /// <summary>
        /// 撤销用：原样恢复被删的 ID / 时间 / 备注。只要有一条 key 已存在、任一上限会超出
        /// 或写盘失败，就整批拒绝，原内存与磁盘不动。
        /// </summary>
        public PlaybackBookmarkRestoreResult RestoreMany(
            IReadOnlyList<PlaybackBookmarkLibraryEntry>? entries)
        {
            if (entries == null || entries.Count == 0)
                return PlaybackBookmarkRestoreResult.Success(0);

            if (LoadError != null) return PlaybackBookmarkRestoreResult.Fail(ReadOnlyFailure());

            var working = CloneFiles();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var total = working.Values.Sum(list => list.Count);

            foreach (var entry in entries)
            {
                if (entry == null ||
                    !TryNormalizeLocalPath(entry.FilePath, out var fullPath, out _) ||
                    entry.Bookmark == null ||
                    entry.Bookmark.PositionMs < 0 ||
                    string.IsNullOrWhiteSpace(entry.Bookmark.Id) ||
                    entry.Bookmark.Id.Length > MaximumIdLength ||
                    !TryNormalizeNote(entry.Bookmark.Note, out var cleanNote, out _))
                {
                    return PlaybackBookmarkRestoreResult.Fail("要撤销的书签记录无效，撤销没有执行");
                }

                if (!seen.Add(fullPath.ToUpperInvariant() + "\0" + entry.Bookmark.Id))
                    return PlaybackBookmarkRestoreResult.Fail("要撤销的书签有重复项，撤销没有执行");

                if (!working.TryGetValue(fullPath, out var list))
                {
                    list = new List<BookmarkEntry>();
                    working[fullPath] = list;
                }

                if (list.Any(item => string.Equals(item.Id, entry.Bookmark.Id, StringComparison.Ordinal)))
                {
                    return PlaybackBookmarkRestoreResult.Fail(
                        "要撤销的书签已经在库里（可能被重新添加或改写过），撤销没有执行");
                }

                if (list.Count >= MaximumBookmarksPerFile)
                {
                    return PlaybackBookmarkRestoreResult.Fail(
                        $"这个文件已经有 {MaximumBookmarksPerFile} 条书签，撤销会超过上限，整次没有恢复");
                }

                if (total >= MaximumTotalBookmarks)
                {
                    return PlaybackBookmarkRestoreResult.Fail(
                        $"播放书签已经有 {MaximumTotalBookmarks} 条，撤销会超过上限，整次没有恢复");
                }

                list.Add(new BookmarkEntry
                {
                    Id = entry.Bookmark.Id,
                    PositionMs = entry.Bookmark.PositionMs,
                    Note = cleanNote
                });

                total++;
            }

            if (!TryPersist(working, out var writeError))
                return PlaybackBookmarkRestoreResult.Fail(writeError);

            _files = working;
            return PlaybackBookmarkRestoreResult.Success(entries.Count);
        }

        private static string ContentKey(string fullPath, long positionMs, string note) =>
            fullPath.ToUpperInvariant() + "\0" + positionMs + "\0" + note;

        /// <summary>Load 与 ParseBackup 共用的 v1 文档解析与记录规范化。</summary>
        private static bool TryParseStorage(
            string? json,
            out Dictionary<string, List<BookmarkEntry>> files,
            out int skipped,
            out int repairedIds,
            out string error)
        {
            files = new Dictionary<string, List<BookmarkEntry>>(StringComparer.OrdinalIgnoreCase);
            skipped = 0;
            repairedIds = 0;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "文件内容为空";
                return false;
            }

            StorageDocument? document;

            try
            {
                document = JsonSerializer.Deserialize<StorageDocument>(json, JsonOptions);
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or ArgumentException)
            {
                error = "读取失败：" + ex.Message;
                return false;
            }

            if (document == null)
            {
                error = "文件内容为空";
                return false;
            }

            if (document.Version != 1)
            {
                error = "不认识这个文件版本（只支持 v1）";
                return false;
            }

            if (document.Files == null)
            {
                error = "文件里没有 files 列表";
                return false;
            }

            foreach (var file in document.Files)
            {
                if (file == null ||
                    !TryNormalizeLocalPath(file.Path, out var fullPath, out _) ||
                    file.Bookmarks == null)
                {
                    skipped++;
                    continue;
                }

                if (!files.TryGetValue(fullPath, out var list))
                {
                    list = new List<BookmarkEntry>();
                    files[fullPath] = list;
                }

                var usedIds = new HashSet<string>(list.Select(item => item.Id), StringComparer.Ordinal);

                foreach (var entry in file.Bookmarks)
                {
                    if (entry == null ||
                        entry.PositionMs < 0 ||
                        !TryNormalizeNote(entry.Note, out var cleanNote, out _))
                    {
                        skipped++;
                        continue;
                    }

                    var id = (entry.Id ?? string.Empty).Trim();
                    if (id.Length == 0 || id.Length > MaximumIdLength || !usedIds.Add(id))
                    {
                        do
                        {
                            id = Guid.NewGuid().ToString("N");
                        } while (!usedIds.Add(id));

                        repairedIds++;
                    }

                    list.Add(new BookmarkEntry
                    {
                        Id = id,
                        PositionMs = entry.PositionMs,
                        Note = cleanNote
                    });
                }
            }

            return true;
        }
    }
}

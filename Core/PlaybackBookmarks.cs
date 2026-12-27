using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace 播放器.Core
{
    /// <summary>某个本地文件上的一个播放书签。时间和备注都不可变；改备注会生成新的快照。</summary>
    public sealed class PlaybackBookmark
    {
        internal PlaybackBookmark(string id, long positionMs, string note)
        {
            Id = id;
            PositionMs = positionMs;
            Note = note;
        }

        /// <summary>只在这个文件的记录里唯一；改名 / 删除按它找，不按列表行号。</summary>
        public string Id { get; }

        /// <summary>从文件开头算起的毫秒数。</summary>
        public long PositionMs { get; }

        /// <summary>规范化后的单行备注；可以是空串。</summary>
        public string Note { get; }
    }

    /// <summary>添加 / 改备注 / 删除的结果。失败时 Error 可以直接显示。</summary>
    public sealed class PlaybackBookmarkResult
    {
        private PlaybackBookmarkResult(bool ok, string error, PlaybackBookmark? bookmark)
        {
            Ok = ok;
            Error = error;
            Bookmark = bookmark;
        }

        public bool Ok { get; }

        public string Error { get; }

        public PlaybackBookmark? Bookmark { get; }

        internal static PlaybackBookmarkResult Success(PlaybackBookmark? bookmark = null) =>
            new PlaybackBookmarkResult(true, string.Empty, bookmark);

        internal static PlaybackBookmarkResult Fail(string error) =>
            new PlaybackBookmarkResult(false, error, null);
    }

    /// <summary>书签在全部文件中的身份：完整路径 + 该文件内的稳定 ID，不能只看 ID。</summary>
    public readonly record struct PlaybackBookmarkKey(string Path, string Id);

    /// <summary>书签库里的一行：某个本地文件上的一条书签。</summary>
    public sealed class PlaybackBookmarkLibraryEntry
    {
        internal PlaybackBookmarkLibraryEntry(string filePath, PlaybackBookmark bookmark)
        {
            FilePath = filePath;
            Bookmark = bookmark;
        }

        /// <summary>规范化后的完整本地路径。</summary>
        public string FilePath { get; }

        public PlaybackBookmark Bookmark { get; }

        public PlaybackBookmarkKey Key => new PlaybackBookmarkKey(FilePath, Bookmark.Id);
    }

    /// <summary>批量删除的结果；失败时内存和磁盘都保持原样。</summary>
    public sealed class PlaybackBookmarkBatchDeleteResult
    {
        private PlaybackBookmarkBatchDeleteResult(bool ok, string error, int deletedCount, int emptiedFiles)
        {
            Ok = ok;
            Error = error;
            DeletedCount = deletedCount;
            EmptiedFiles = emptiedFiles;
        }

        public bool Ok { get; }

        public string Error { get; }

        public int DeletedCount { get; }

        /// <summary>删掉最后一条后被清掉的空文件组数。</summary>
        public int EmptiedFiles { get; }

        internal static PlaybackBookmarkBatchDeleteResult Success(int deletedCount, int emptiedFiles) =>
            new PlaybackBookmarkBatchDeleteResult(true, string.Empty, deletedCount, emptiedFiles);

        internal static PlaybackBookmarkBatchDeleteResult Fail(string error) =>
            new PlaybackBookmarkBatchDeleteResult(false, error, 0, 0);
    }

    /// <summary>重新定位后迁移书签的结果；失败时内存和磁盘都保持迁移前。</summary>
    public sealed class PlaybackBookmarksRelocationResult
    {
        public bool Ok { get; internal set; } = true;

        public string Error { get; internal set; } = string.Empty;

        /// <summary>迁到原本没有书签的路径的文件数。</summary>
        public int MovedFiles { get; internal set; }

        /// <summary>迁到已有书签的路径并合并的文件数。</summary>
        public int MergedFiles { get; internal set; }

        /// <summary>随之搬过去的书签条数；同位置、同备注也不去重。</summary>
        public int BookmarkCount { get; internal set; }

        /// <summary>输入里有映射、但没有书签可迁的旧路径数。</summary>
        public int MissingFiles { get; internal set; }

        internal static PlaybackBookmarksRelocationResult Fail(string error) =>
            new PlaybackBookmarksRelocationResult { Ok = false, Error = error };
    }

    /// <summary>
    /// 按文件保存的播放书签（1.52.0）。
    /// <para>
    /// 单独存 <c>bookmarks.json</c>，不并进 <c>history.json</c>：历史每几秒写一次、只留 2000 条，
    /// 而且「清除最近播放」不应该删掉用户亲手写下的备注。这里没有后台写：只有用户添加、改备注、
    /// 删除或成功重新定位时才立即写；每次先在副本上应用，写盘成功才换内存。
    /// </para>
    /// </summary>
    public sealed class PlaybackBookmarks
    {
        public const string FileName = "bookmarks.json";

        public const int MaximumBookmarksPerFile = 100;

        public const int MaximumTotalBookmarks = 5000;

        public const int MaximumNoteLength = 200;

        public const int MaximumFileBytes = 8 * 1024 * 1024;

        private sealed class BookmarkEntry
        {
            [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;

            [JsonPropertyName("ms")] public long PositionMs { get; set; }

            [JsonPropertyName("note")] public string Note { get; set; } = string.Empty;
        }

        private sealed class FileEntry
        {
            [JsonPropertyName("path")] public string? Path { get; set; }

            [JsonPropertyName("bookmarks")] public List<BookmarkEntry>? Bookmarks { get; set; }
        }

        private sealed class StorageDocument
        {
            [JsonPropertyName("v")] public int Version { get; set; } = 1;

            [JsonPropertyName("files")] public List<FileEntry>? Files { get; set; }
        }

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private Dictionary<string, List<BookmarkEntry>> _files =
            new Dictionary<string, List<BookmarkEntry>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>数据目录里的书签文件；默认跟随便携模式 / 自定义数据目录。</summary>
        public static string DefaultFilePath => System.IO.Path.Combine(AppSettings.SettingsDirectory, FileName);

        public PlaybackBookmarks(string? filePath = null)
        {
            FilePath = System.IO.Path.GetFullPath(filePath ?? DefaultFilePath);
            Load();
        }

        public string FilePath { get; }

        /// <summary>整体读不出来、版本不认识或超过读取上限时的原因；这时绝不覆盖原文件。</summary>
        public string? LoadError { get; private set; }

        /// <summary>可以继续使用、但读取时忽略了坏记录或补过 ID 的说明。</summary>
        public string LoadWarning { get; private set; } = string.Empty;

        public bool IsReadOnly => LoadError != null;

        /// <summary>测试用：真正写盘前调用一次；抛异常就验证“写失败连内存也不改”。</summary>
        internal Action? BeforeWriteForTest { get; set; }

        /// <summary>只取某个文件的快照，按位置升序；没有或路径不合法时返回空表。</summary>
        public IReadOnlyList<PlaybackBookmark> List(string? path)
        {
            if (!TryNormalizeLocalPath(path, out var fullPath, out _)) return Array.Empty<PlaybackBookmark>();
            if (!_files.TryGetValue(fullPath, out var list) || list.Count == 0)
                return Array.Empty<PlaybackBookmark>();

            return list
                .OrderBy(item => item.PositionMs)
                .ThenBy(item => item.Id, StringComparer.Ordinal)
                .Select(item => new PlaybackBookmark(item.Id, item.PositionMs, item.Note))
                .ToArray();
        }

        /// <summary>
        /// 全部非空文件组的只读快照，按路径、位置、ID 稳定排列。供跨文件书签库使用；
        /// 不查询文件是否存在、不写盘，也不把空文件组列成行。
        /// </summary>
        public IReadOnlyList<PlaybackBookmarkLibraryEntry> ListAll()
        {
            var rows = new List<PlaybackBookmarkLibraryEntry>();

            foreach (var pair in _files
                         .Where(pair => pair.Value.Count > 0)
                         .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase))
            {
                foreach (var entry in pair.Value
                             .OrderBy(item => item.PositionMs)
                             .ThenBy(item => item.Id, StringComparer.Ordinal))
                {
                    rows.Add(new PlaybackBookmarkLibraryEntry(
                        pair.Key, new PlaybackBookmark(entry.Id, entry.PositionMs, entry.Note)));
                }
            }

            return rows.ToArray();
        }

        /// <summary>
        /// 本地书签只认带盘符的完整路径。网络流 / 光盘位置和 UNC 不记；映射网络盘看起来是盘符，
        /// 这里不查盘也不问系统，按普通本地路径处理。
        /// </summary>
        public static bool TryNormalizeLocalPath(string? path, out string fullPath, out string error)
        {
            fullPath = string.Empty;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(path))
            {
                error = "文件路径为空";
                return false;
            }

            if (path.StartsWith(@"\\", StringComparison.Ordinal) ||
                path.StartsWith("//", StringComparison.Ordinal) ||
                MediaFormats.IsLocationUri(path))
            {
                error = "只记本地文件的书签，网络位置、网络流和光盘不记";
                return false;
            }

            if (path.Length < 3 || !char.IsLetter(path[0]) || path[1] != ':' ||
                (path[2] != '\\' && path[2] != '/'))
            {
                error = "只记带盘符的本地完整路径";
                return false;
            }

            try
            {
                fullPath = System.IO.Path.GetFullPath(path);
                return true;
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                error = "文件路径不合法：" + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 备注可选，去掉首尾空白、把换行等控制字符压成一个空格；最多 200 个字符。
        /// 空串是有效备注。超过上限直接拒绝，不替用户悄悄截断。
        /// </summary>
        public static bool TryNormalizeNote(string? note, out string normalized, out string error)
        {
            normalized = string.Empty;
            error = string.Empty;

            if (!string.IsNullOrEmpty(note))
            {
                var builder = new StringBuilder(note.Length);

                foreach (var c in note)
                {
                    if (char.IsControl(c))
                    {
                        if (builder.Length > 0 && builder[^1] != ' ') builder.Append(' ');
                    }
                    else
                    {
                        builder.Append(c);
                    }
                }

                normalized = builder.ToString().Trim();
            }

            if (normalized.Length > MaximumNoteLength)
            {
                error = $"备注最多 {MaximumNoteLength} 个字符";
                return false;
            }

            return true;
        }

        /// <summary>在当前文件新增一条书签；成功才写盘并更新内存。</summary>
        public PlaybackBookmarkResult Add(string? path, long positionMs, string? note)
        {
            if (!TryNormalizeLocalPath(path, out var fullPath, out var pathError))
                return PlaybackBookmarkResult.Fail(pathError);

            if (positionMs < 0)
                return PlaybackBookmarkResult.Fail("播放位置不能小于 0");

            if (!TryNormalizeNote(note, out var cleanNote, out var noteError))
                return PlaybackBookmarkResult.Fail(noteError);

            if (LoadError != null)
                return PlaybackBookmarkResult.Fail(ReadOnlyFailure());

            var count = _files.Values.Sum(list => list.Count);
            if (count >= MaximumTotalBookmarks)
                return PlaybackBookmarkResult.Fail(
                    $"播放书签已经有 {MaximumTotalBookmarks} 条，先删除一些再添加");

            var working = CloneFiles();
            if (!working.TryGetValue(fullPath, out var list))
            {
                list = new List<BookmarkEntry>();
                working[fullPath] = list;
            }

            if (list.Count >= MaximumBookmarksPerFile)
                return PlaybackBookmarkResult.Fail(
                    $"这个文件已经有 {MaximumBookmarksPerFile} 条书签，先删除一些再添加");

            var entry = new BookmarkEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                PositionMs = positionMs,
                Note = cleanNote
            };

            list.Add(entry);

            if (!TryPersist(working, out var writeError))
                return PlaybackBookmarkResult.Fail(writeError);

            _files = working;
            return PlaybackBookmarkResult.Success(ToModel(entry));
        }

        /// <summary>只改某个书签的备注，不改时间；ID 找不到或写失败时原样保留。</summary>
        public PlaybackBookmarkResult UpdateNote(string? path, string? id, string? note)
        {
            if (!TryNormalizeLocalPath(path, out var fullPath, out var pathError))
                return PlaybackBookmarkResult.Fail(pathError);

            if (!TryNormalizeNote(note, out var cleanNote, out var noteError))
                return PlaybackBookmarkResult.Fail(noteError);

            if (LoadError != null)
                return PlaybackBookmarkResult.Fail(ReadOnlyFailure());

            if (!_files.TryGetValue(fullPath, out var source) || source.All(item => item.Id != id))
                return PlaybackBookmarkResult.Fail("找不到这条书签，可能已经被删除");

            var working = CloneFiles();
            var list = working[fullPath];
            var index = list.FindIndex(item => item.Id == id);
            var old = list[index];

            list[index] = new BookmarkEntry
            {
                Id = old.Id,
                PositionMs = old.PositionMs,
                Note = cleanNote
            };

            if (!TryPersist(working, out var writeError))
                return PlaybackBookmarkResult.Fail(writeError);

            _files = working;
            return PlaybackBookmarkResult.Success(ToModel(list[index]));
        }

        /// <summary>删除一个书签；成功后清掉空文件组。写失败时磁盘与内存都还原。</summary>
        public PlaybackBookmarkResult Delete(string? path, string? id)
        {
            if (!TryNormalizeLocalPath(path, out var fullPath, out var pathError))
                return PlaybackBookmarkResult.Fail(pathError);

            if (LoadError != null)
                return PlaybackBookmarkResult.Fail(ReadOnlyFailure());

            if (!_files.TryGetValue(fullPath, out var source) || source.All(item => item.Id != id))
                return PlaybackBookmarkResult.Fail("找不到这条书签，可能已经被删除");

            var working = CloneFiles();
            var list = working[fullPath];
            list.RemoveAll(item => item.Id == id);
            if (list.Count == 0) working.Remove(fullPath);

            if (!TryPersist(working, out var writeError))
                return PlaybackBookmarkResult.Fail(writeError);

            _files = working;
            return PlaybackBookmarkResult.Success();
        }

        /// <summary>
        /// 一次删除选中的一条或多条书签。先规范化并按路径 + ID 去重；只要有一条找不到，
        /// 整次拒绝（不能删一半）。全部有效才在副本上一次修改、只原子写一次；写成功才换内存。
        /// 空选择视为无事可做，不写盘。
        /// </summary>
        public PlaybackBookmarkBatchDeleteResult DeleteMany(IEnumerable<PlaybackBookmarkKey>? keys)
        {
            if (keys == null) return PlaybackBookmarkBatchDeleteResult.Success(0, 0);

            var requested = new List<PlaybackBookmarkKey>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var key in keys)
            {
                if (!TryNormalizeLocalPath(key.Path, out var fullPath, out var pathError))
                    return PlaybackBookmarkBatchDeleteResult.Fail(pathError);

                if (string.IsNullOrWhiteSpace(key.Id))
                    return PlaybackBookmarkBatchDeleteResult.Fail("有一条书签没有 ID，不能删除");

                if (seen.Add(fullPath + "\0" + key.Id))
                    requested.Add(new PlaybackBookmarkKey(fullPath, key.Id));
            }

            if (requested.Count == 0) return PlaybackBookmarkBatchDeleteResult.Success(0, 0);

            if (LoadError != null)
                return PlaybackBookmarkBatchDeleteResult.Fail(ReadOnlyFailure());

            var working = CloneFiles();
            var deleted = 0;
            var emptiedFiles = 0;

            foreach (var key in requested)
            {
                if (!working.TryGetValue(key.Path, out var list) ||
                    list.All(item => item.Id != key.Id))
                {
                    return PlaybackBookmarkBatchDeleteResult.Fail(
                        "有书签已经不在库里，可能刚被删除；请刷新后再试，这次没有删除任何书签");
                }

                list.RemoveAll(item => item.Id == key.Id);
                deleted++;

                if (list.Count == 0)
                {
                    working.Remove(key.Path);
                    emptiedFiles++;
                }
            }

            if (!TryPersist(working, out var writeError))
                return PlaybackBookmarkBatchDeleteResult.Fail(writeError);

            _files = working;
            return PlaybackBookmarkBatchDeleteResult.Success(deleted, emptiedFiles);
        }

        /// <summary>
        /// 按本次真正接受的新旧路径对迁移书签。目标已有书签就合并且一条不丢；撞 ID 的后来者补新 ID。
        /// 所有改动在副本上完成，只写一次；失败时旧路径、旧书签和磁盘都保持原样。
        /// </summary>
        public PlaybackBookmarksRelocationResult RelocatePaths(
            IReadOnlyList<KeyValuePair<string, string>>? replacements)
        {
            var result = new PlaybackBookmarksRelocationResult();
            if (replacements == null || replacements.Count == 0) return result;

            if (LoadError != null)
                return PlaybackBookmarksRelocationResult.Fail(ReadOnlyFailure());

            var working = CloneFiles();

            foreach (var replacement in replacements)
            {
                if (!TryNormalizeLocalPath(replacement.Key, out var oldPath, out _) ||
                    !TryNormalizeLocalPath(replacement.Value, out var newPath, out _))
                {
                    continue;
                }

                if (string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase)) continue;

                if (!working.TryGetValue(oldPath, out var source))
                {
                    result.MissingFiles++;
                    continue;
                }

                result.BookmarkCount += source.Count;

                if (working.TryGetValue(newPath, out var target))
                {
                    var usedIds = new HashSet<string>(target.Select(item => item.Id), StringComparer.Ordinal);

                    foreach (var entry in source)
                    {
                        var id = entry.Id;
                        if (string.IsNullOrWhiteSpace(id) || !usedIds.Add(id))
                        {
                            do
                            {
                                id = Guid.NewGuid().ToString("N");
                            } while (!usedIds.Add(id));
                        }

                        target.Add(new BookmarkEntry
                        {
                            Id = id,
                            PositionMs = entry.PositionMs,
                            Note = entry.Note
                        });
                    }

                    working.Remove(oldPath);
                    result.MergedFiles++;
                }
                else
                {
                    working[newPath] = source;
                    working.Remove(oldPath);
                    result.MovedFiles++;
                }
            }

            if (result.MovedFiles == 0 && result.MergedFiles == 0) return result;

            if (!TryPersist(working, out var writeError))
                return PlaybackBookmarksRelocationResult.Fail(writeError);

            _files = working;
            return result;
        }

        private string ReadOnlyFailure() => "播放书签当前是只读的：" + LoadError;

        private static PlaybackBookmark ToModel(BookmarkEntry entry) =>
            new PlaybackBookmark(entry.Id, entry.PositionMs, entry.Note);

        private Dictionary<string, List<BookmarkEntry>> CloneFiles()
        {
            var copy = new Dictionary<string, List<BookmarkEntry>>(StringComparer.OrdinalIgnoreCase);

            foreach (var pair in _files)
            {
                copy[pair.Key] = pair.Value.Select(item => new BookmarkEntry
                {
                    Id = item.Id,
                    PositionMs = item.PositionMs,
                    Note = item.Note
                }).ToList();
            }

            return copy;
        }

        private bool TryPersist(Dictionary<string, List<BookmarkEntry>> working, out string error)
        {
            error = string.Empty;

            try
            {
                foreach (var pair in working)
                {
                    pair.Value.Sort((left, right) =>
                    {
                        var byTime = left.PositionMs.CompareTo(right.PositionMs);
                        return byTime != 0 ? byTime : string.CompareOrdinal(left.Id, right.Id);
                    });
                }

                var document = new StorageDocument
                {
                    Version = 1,
                    Files = working
                        .OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                        .Select(pair => new FileEntry
                        {
                            Path = pair.Key,
                            Bookmarks = pair.Value.Select(item => new BookmarkEntry
                            {
                                Id = item.Id,
                                PositionMs = item.PositionMs,
                                Note = item.Note
                            }).ToList()
                        })
                        .ToList()
                };

                var json = JsonSerializer.Serialize(document, JsonOptions);
                BeforeWriteForTest?.Invoke();
                SafeFile.WriteAllText(FilePath, json);
                return true;
            }
            catch (Exception ex)
            {
                error = "保存播放书签失败：" + ex.Message;
                AppLog.Warn("播放书签：写不进去，内存和磁盘保持原样：" + ex.Message);
                return false;
            }
        }

        private void Load()
        {
            LoadError = null;
            LoadWarning = string.Empty;
            _files = new Dictionary<string, List<BookmarkEntry>>(StringComparer.OrdinalIgnoreCase);

            try
            {
                if (!File.Exists(FilePath)) return;

                var info = new FileInfo(FilePath);
                if (info.Length > MaximumFileBytes)
                {
                    LoadError = $"文件超过 {MaximumFileBytes / 1024 / 1024} MiB，无法读取";
                    return;
                }

                var json = File.ReadAllText(FilePath);
                var document = JsonSerializer.Deserialize<StorageDocument>(json, JsonOptions);

                if (document == null)
                {
                    LoadError = "文件内容为空";
                    return;
                }

                if (document.Version != 1)
                {
                    LoadError = "不认识这个文件版本（只支持 v1）";
                    return;
                }

                if (document.Files == null)
                {
                    LoadError = "文件里没有 files 列表";
                    return;
                }

                var working = new Dictionary<string, List<BookmarkEntry>>(StringComparer.OrdinalIgnoreCase);
                var skipped = 0;
                var repairedIds = 0;

                foreach (var file in document.Files)
                {
                    if (file == null ||
                        !TryNormalizeLocalPath(file.Path, out var fullPath, out _) ||
                        file.Bookmarks == null)
                    {
                        skipped++;
                        continue;
                    }

                    if (!working.TryGetValue(fullPath, out var list))
                    {
                        list = new List<BookmarkEntry>();
                        working[fullPath] = list;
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
                        if (id.Length == 0 || id.Length > 64 || !usedIds.Add(id))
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

                _files = working;

                if (skipped > 0 || repairedIds > 0)
                {
                    var parts = new List<string>();
                    if (skipped > 0) parts.Add($"忽略了 {skipped} 条无效记录");
                    if (repairedIds > 0) parts.Add($"给 {repairedIds} 条缺失或重复 ID 的记录补了新 ID");

                    LoadWarning = "播放书签：" + string.Join("，", parts);
                    AppLog.Warn(LoadWarning);
                }
            }
            catch (Exception ex)
            {
                _files.Clear();
                LoadError = "读取失败：" + ex.Message;
                AppLog.Warn("播放书签：读不出来，原文件保持不动：" + ex.Message);
            }
        }
    }
}

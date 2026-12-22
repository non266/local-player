using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace 播放器.Core
{
    /// <summary>
    /// 会话快照的读写（1.37.0）。
    /// <para>
    /// 两个文件都在数据目录根下：
    /// <c>session-last.json</c> 是上次正常退出时的列表（供菜单手动载入），
    /// <c>session-draft.json</c> 是运行中滚动落盘的草稿（供异常退出恢复）。
    /// 它们不参与设置方案，也不进 <c>settings.json</c>。
    /// </para>
    /// <para>
    /// 所有失败都只返回 <c>false</c> + 原因，不抛给界面：会话保护是安全网，
    /// 它坏了不该挡着程序启动或关闭。
    /// </para>
    /// </summary>
    public sealed class SessionSnapshotStore
    {
        /// <summary>单份快照最多记多少条。超出时忽略，避免坏文件把内存撑爆。</summary>
        public const int MaximumPaths = 200_000;

        /// <summary>单份快照文件最大字节数。</summary>
        public const long MaximumFileBytes = 32L * 1024 * 1024;

        public const string LastFileName = "session-last.json";
        public const string DraftFileName = "session-draft.json";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            // 给程序自己读的，不缩进：50,000 条路径时省一半字节。
            WriteIndented = false,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Converters = { new JsonStringEnumConverter() }
        };

        public SessionSnapshotStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory)) throw new ArgumentException("目录不能为空。", nameof(directory));

            Directory = Path.GetFullPath(directory);
        }

        public string Directory { get; }

        public string LastFilePath => Path.Combine(Directory, LastFileName);

        public string DraftFilePath => Path.Combine(Directory, DraftFileName);

        public bool TrySaveLast(SessionSnapshot snapshot, out string error) =>
            TrySave(LastFilePath, snapshot, out error);

        public bool TrySaveDraft(SessionSnapshot snapshot, out string error) =>
            TrySave(DraftFilePath, snapshot, out error);

        public bool TryLoadLast(out SessionSnapshot? snapshot, out string error) =>
            TryLoad(LastFilePath, out snapshot, out error);

        public bool TryLoadDraft(out SessionSnapshot? snapshot, out string error) =>
            TryLoad(DraftFilePath, out snapshot, out error);

        /// <summary>删除草稿；文件本来就不存在也算成功。</summary>
        public bool TryDeleteDraft(out string error) => TryDelete(DraftFilePath, out error);

        /// <summary>删除上次快照；文件本来就不存在也算成功。</summary>
        public bool TryDeleteLast(out string error) => TryDelete(LastFilePath, out error);

        private static bool TryDelete(string filePath, out string error)
        {
            error = string.Empty;

            try
            {
                if (File.Exists(filePath)) File.Delete(filePath);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private bool TrySave(string filePath, SessionSnapshot? snapshot, out string error)
        {
            error = string.Empty;

            if (snapshot == null)
            {
                error = "快照为空。";
                return false;
            }

            var paths = NormalizePaths(snapshot.Paths);
            if (paths.Count == 0)
            {
                error = "列表为空，不写会话快照。";
                return false;
            }

            if (paths.Count > MaximumPaths)
            {
                error = $"列表有 {paths.Count} 项，超过会话快照上限 {MaximumPaths} 项。";
                return false;
            }

            var savedAt = snapshot.SavedAtUtc == default ? DateTime.UtcNow : snapshot.SavedAtUtc.ToUniversalTime();
            var metadata = NormalizeMetadata(snapshot.ItemMetadata, paths);

            var copy = new SessionSnapshot
            {
                Version = SessionSnapshot.CurrentVersion,
                SavedAtUtc = savedAt,
                PlaylistName = (snapshot.PlaylistName ?? string.Empty).Trim(),
                ProcessToken = snapshot.ProcessToken ?? string.Empty,
                PlaylistModified = snapshot.PlaylistModified,
                Finalized = snapshot.Finalized,
                CurrentIndex = snapshot.CurrentIndex,
                SortField = NormalizeSortField(snapshot.SortField),
                SortDescending = snapshot.SortDescending,
                QueuePaths = NormalizeQueuePaths(snapshot.QueuePaths),
                Filter = NormalizeFilter(snapshot.Filter),
                Paths = paths,
                ItemMetadata = metadata
            };

            string json;
            try
            {
                json = JsonSerializer.Serialize(copy, JsonOptions);

                // 标题 / 歌手只是显示信息；万一把文件撑过上限，先丢掉它保住列表本身。
                if (metadata.Count > 0 &&
                    System.Text.Encoding.UTF8.GetByteCount(json) > MaximumFileBytes)
                {
                    copy.ItemMetadata = new List<SessionItemMetadata>();
                    json = JsonSerializer.Serialize(copy, JsonOptions);
                }
            }
            catch (Exception ex)
            {
                error = "序列化失败：" + ex.Message;
                return false;
            }

            if (System.Text.Encoding.UTF8.GetByteCount(json) > MaximumFileBytes)
            {
                error = $"会话快照超过 {MaximumFileBytes / (1024 * 1024)} MiB，已跳过。";
                return false;
            }

            try
            {
                // SafeFile：临时文件 + flush + 改名覆盖，进程被杀不会留下半截 JSON。
                SafeFile.WriteAllText(filePath, json);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private bool TryLoad(string filePath, out SessionSnapshot? snapshot, out string error)
        {
            snapshot = null;
            error = string.Empty;

            try
            {
                if (!File.Exists(filePath)) return false;

                var info = new FileInfo(filePath);
                if (info.Length > MaximumFileBytes)
                {
                    error = $"会话快照超过 {MaximumFileBytes / (1024 * 1024)} MiB，已忽略。";
                    return false;
                }

                var json = File.ReadAllText(filePath);
                if (string.IsNullOrWhiteSpace(json))
                {
                    error = "会话快照是空文件。";
                    return false;
                }

                var parsed = JsonSerializer.Deserialize<SessionSnapshot>(json, JsonOptions);
                if (parsed == null)
                {
                    error = "会话快照读不出来。";
                    return false;
                }

                if (parsed.Version != 1 && parsed.Version != 2 && parsed.Version != 3)
                {
                    error = $"会话快照版本 {parsed.Version} 不认识（当前 {SessionSnapshot.CurrentVersion}）。";
                    return false;
                }

                var paths = NormalizePaths(parsed.Paths);
                if (paths.Count == 0)
                {
                    error = "会话快照里没有路径。";
                    return false;
                }

                if (paths.Count > MaximumPaths)
                {
                    error = $"会话快照有 {paths.Count} 项，超过上限 {MaximumPaths} 项。";
                    return false;
                }

                var savedAt = parsed.SavedAtUtc == default
                    ? info.LastWriteTimeUtc
                    : parsed.SavedAtUtc.ToUniversalTime();

                snapshot = new SessionSnapshot
                {
                    Version = parsed.Version,
                    SavedAtUtc = savedAt,
                    PlaylistName = (parsed.PlaylistName ?? string.Empty).Trim(),
                    ProcessToken = parsed.ProcessToken ?? string.Empty,
                    PlaylistModified = parsed.PlaylistModified,
                    Finalized = parsed.Finalized,
                    CurrentIndex = parsed.CurrentIndex >= 0 && parsed.CurrentIndex < paths.Count
                        ? parsed.CurrentIndex
                        : -1,
                    SortField = NormalizeSortField(parsed.SortField),
                    SortDescending = parsed.SortDescending,
                    QueuePaths = parsed.Version >= 3
                        ? NormalizeQueuePaths(parsed.QueuePaths)
                        : new List<string>(),
                    Filter = parsed.Version >= 3 ? NormalizeFilter(parsed.Filter) : string.Empty,
                    Paths = paths,
                    ItemMetadata = parsed.Version >= 2
                        ? NormalizeMetadata(parsed.ItemMetadata, paths)
                        : new List<SessionItemMetadata>()
                };

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static List<SessionItemMetadata> NormalizeMetadata(
            IReadOnlyList<SessionItemMetadata>? source, IReadOnlyList<string> paths)
        {
            var result = new List<SessionItemMetadata>();
            if (source == null) return result;

            var seen = new HashSet<int>();

            foreach (var item in source)
            {
                if (item == null) continue;
                if (item.Index < 0 || item.Index >= paths.Count) continue;

                var title = NormalizeMetadataText(item.Title, SessionItemMetadata.MaximumTitleLength);

                // 没有标题就没法改善显示（DisplayName 会退回文件名 / URL），
                // 不把只有歌手的空壳写进会话文件。
                if (title.Length == 0) continue;
                if (!seen.Add(item.Index)) continue;

                var artist = NormalizeMetadataText(item.Artist, SessionItemMetadata.MaximumArtistLength);

                result.Add(new SessionItemMetadata
                {
                    Index = item.Index,
                    Title = title,
                    Artist = artist
                });
            }

            result.Sort((left, right) => left.Index.CompareTo(right.Index));
            return result;
        }

        private static string NormalizeMetadataText(string? text, int maximumLength)
        {
            var value = (text ?? string.Empty).Trim();

            if (value.Length == 0) return string.Empty;
            if (value.Length > maximumLength) value = value[..maximumLength].TrimEnd();

            return value;
        }

        private static string NormalizeFilter(string? value) => (value ?? string.Empty).Trim();

        private static List<string> NormalizeQueuePaths(IReadOnlyList<string>? source)
        {
            // 用真实的队列规则归一化：丢空串、不区分大小写去重、保留第一次出现、封顶 20。
            // 这里只处理字符串，不查磁盘（恢复快照不能因为离线路径卡启动）。
            var queue = new PlaybackQueue();
            if (source == null) return new List<string>();

            foreach (var path in source)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                if (queue.Enqueue(path.Trim()) != QueueAddResult.Added) continue;
            }

            return new List<string>(queue.Paths);
        }

        private static List<string> NormalizePaths(IReadOnlyList<string>? source)
        {
            var result = new List<string>();

            if (source == null) return result;

            foreach (var path in source)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                result.Add(path.Trim());
            }

            return result;
        }

        private static PlaylistSortField NormalizeSortField(PlaylistSortField field) =>
            Enum.IsDefined(typeof(PlaylistSortField), field) ? field : PlaylistSortField.AddedOrder;
    }
}

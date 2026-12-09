using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace 播放器.Core
{
    /// <summary>
    /// 一份歌单在“歌单库整理”里的目标状态：分组 + 标签。
    /// <para>只用于批量改元数据，不碰 m3u8 文件本身。</para>
    /// </summary>
    public sealed class PlaylistOrganization
    {
        public PlaylistOrganization(string name, string folder, IReadOnlyList<string>? tags)
        {
            Name = name ?? string.Empty;
            Folder = folder ?? string.Empty;
            Tags = tags?.ToArray() ?? Array.Empty<string>();
        }

        public string Name { get; }

        public string Folder { get; }

        public IReadOnlyList<string> Tags { get; }
    }

    /// <summary>
    /// 歌单库的分组与标签（1.40.0）。
    /// <para>
    /// 存在数据目录的 <c>歌单库整理.json</c>，<b>不是设置字段</b>：不参与
    /// <c>settings.json</c> / 设置方案，删掉就回到全部未分组、无标签。
    /// 分组是<b>虚拟分组</b>，不会移动磁盘上的 m3u8；标签也只是歌单库里的元数据。
    /// </para>
    /// <para>
    /// 按歌单名（不区分大小写）存。改名时跟着搬、删除时清掉、从回收站恢复时写回；
    /// 读坏文件只记日志，不影响歌单本身。
    /// </para>
    /// </summary>
    public static class PlaylistOrganizer
    {
        /// <summary>数据目录里的文件名。</summary>
        public const string FileName = "歌单库整理.json";

        /// <summary>每份歌单最多的标签数。</summary>
        public const int MaximumTags = 12;

        /// <summary>单个标签的最大长度。</summary>
        public const int MaximumTagLength = 24;

        /// <summary>分组最多几层。</summary>
        public const int MaximumFolderDepth = 6;

        /// <summary>分组路径的最大长度。</summary>
        public const int MaximumFolderLength = 120;

        /// <summary>界面上的“全部”节点文字；不能拿来当分组名。</summary>
        public const string AllFolderLabel = "全部歌单";

        /// <summary>界面上的“未分组”节点文字；不能拿来当分组名。</summary>
        public const string UnfiledFolderLabel = "未分组";

        private static readonly char[] InvalidFolderChars = { '<', '>', ':', '"', '|', '?', '*' };
        private static readonly char[] TagSeparators = { ',', '，', ';', '；', '\r', '\n' };

        private sealed class Entry
        {
            [JsonPropertyName("folder")]
            public string Folder { get; set; } = string.Empty;

            [JsonPropertyName("tags")]
            public List<string> Tags { get; set; } = new List<string>();
        }

        private sealed class Document
        {
            [JsonPropertyName("v")]
            public int Version { get; set; } = 1;

            [JsonPropertyName("entries")]
            public Dictionary<string, Entry>? Entries { get; set; }
        }

        private static readonly object Sync = new object();

        private static readonly Dictionary<string, Entry> Entries =
            new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        private static bool _loaded;

        /// <summary>文件路径（跟着数据目录 / 便携模式走）。</summary>
        public static string FilePath => Path.Combine(AppSettings.SettingsDirectory, FileName);

        // =====================================================================
        // 读取
        // =====================================================================

        /// <summary>把当前分组 / 标签填进已经列出来的歌单；没有记录的保持空。</summary>
        public static void ApplyTo(IEnumerable<SavedPlaylist> playlists)
        {
            if (playlists == null) throw new ArgumentNullException(nameof(playlists));

            lock (Sync)
            {
                EnsureLoaded();

                foreach (var playlist in playlists)
                {
                    if (playlist == null) continue;

                    if (Entries.TryGetValue(playlist.Name, out var entry))
                    {
                        playlist.Folder = entry.Folder ?? string.Empty;
                        playlist.Tags = entry.Tags?.ToArray() ?? Array.Empty<string>();
                    }
                    else
                    {
                        playlist.Folder = string.Empty;
                        playlist.Tags = Array.Empty<string>();
                    }
                }
            }
        }

        /// <summary>一份歌单的分组；没有记录时返回空字符串（未分组）。</summary>
        public static string FolderOf(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return string.Empty;

            lock (Sync)
            {
                EnsureLoaded();
                return Entries.TryGetValue(name.Trim(), out var entry)
                    ? entry.Folder ?? string.Empty
                    : string.Empty;
            }
        }

        /// <summary>一份歌单的标签；没有记录时返回空数组。</summary>
        public static IReadOnlyList<string> TagsOf(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return Array.Empty<string>();

            lock (Sync)
            {
                EnsureLoaded();
                return Entries.TryGetValue(name.Trim(), out var entry)
                    ? entry.Tags?.ToArray() ?? Array.Empty<string>()
                    : Array.Empty<string>();
            }
        }

        // =====================================================================
        // 归一化
        // =====================================================================

        /// <summary>
        /// 把用户输入的分组归一化成 <c>a/b</c> 形式；空输入表示未分组。
        /// 非法字符、<c>.</c> / <c>..</c>、超深、超长、保留名都返回失败。
        /// </summary>
        public static bool TryNormalizeFolder(string? raw, out string folder, out string error)
        {
            folder = string.Empty;
            error = string.Empty;

            var text = (raw ?? string.Empty).Trim();

            if (text.Length == 0) return true;

            text = text.Replace('\\', '/');

            var segments = new List<string>();

            foreach (var part in text.Split('/'))
            {
                var segment = part.Trim();

                if (segment.Length == 0) continue;

                if (segment == "." || segment == "..")
                {
                    error = "分组名里不能有「.」或「..」。";
                    return false;
                }

                if (segment.IndexOfAny(InvalidFolderChars) >= 0)
                {
                    error = "分组名里不能有 < > : \" | ? *。";
                    return false;
                }

                if (segment.Any(char.IsControl))
                {
                    error = "分组名里不能有控制字符。";
                    return false;
                }

                segments.Add(segment);
            }

            if (segments.Count == 0) return true;

            if (segments.Count > MaximumFolderDepth)
            {
                error = $"分组最多 {MaximumFolderDepth} 层。";
                return false;
            }

            folder = string.Join("/", segments);

            if (folder.Length > MaximumFolderLength)
            {
                error = $"分组名最多 {MaximumFolderLength} 个字符。";
                folder = string.Empty;
                return false;
            }

            if (string.Equals(folder, AllFolderLabel, StringComparison.CurrentCultureIgnoreCase) ||
                string.Equals(folder, UnfiledFolderLabel, StringComparison.CurrentCultureIgnoreCase))
            {
                error = $"「{folder}」是保留名，不能当分组名。";
                folder = string.Empty;
                return false;
            }

            return true;
        }

        /// <summary>
        /// 把用户输入的标签串解析成标签列表。逗号 / 分号 / 换行分隔；
        /// 空项丢弃、不去重失败、超限报错。
        /// </summary>
        public static bool TryParseTags(string? raw, out IReadOnlyList<string> tags, out string error)
        {
            tags = Array.Empty<string>();
            error = string.Empty;

            var parts = (raw ?? string.Empty).Split(TagSeparators, StringSplitOptions.None);

            return TryNormalizeTags(parts, out tags, out error);
        }

        /// <summary>校验一组已经拆好的标签；供文件加载与批量整理复用。</summary>
        public static bool TryNormalizeTags(
            IEnumerable<string>? source, out IReadOnlyList<string> tags, out string error)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);

            error = string.Empty;

            foreach (var raw in source ?? Array.Empty<string>())
            {
                var tag = CollapseWhitespace((raw ?? string.Empty).Trim());

                if (tag.Length == 0) continue;

                if (tag.Length > MaximumTagLength)
                {
                    tags = Array.Empty<string>();
                    error = $"单个标签最多 {MaximumTagLength} 个字符。";
                    return false;
                }

                if (tag.IndexOfAny(TagSeparators) >= 0 || tag.Any(char.IsControl))
                {
                    tags = Array.Empty<string>();
                    error = "标签里不能有逗号、分号或控制字符。";
                    return false;
                }

                if (!seen.Add(tag)) continue;

                result.Add(tag);

                if (result.Count > MaximumTags)
                {
                    tags = Array.Empty<string>();
                    error = $"每份歌单最多 {MaximumTags} 个标签。";
                    return false;
                }
            }

            tags = result;
            return true;
        }

        private static string CollapseWhitespace(string text)
        {
            if (text.Length == 0) return text;

            return string.Join(" ", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }

        // =====================================================================
        // 批量更新
        // =====================================================================

        /// <summary>
        /// 一次更新多份歌单的分组 / 标签。先在内存里组好新表，写盘成功才替换；
        /// 写失败时内存与文件都不变，返回 <c>false</c>。
        /// </summary>
        public static bool UpdateMany(IReadOnlyList<PlaylistOrganization>? changes, out string error)
        {
            error = string.Empty;

            if (changes == null || changes.Count == 0) return true;

            lock (Sync)
            {
                EnsureLoaded();

                var next = new Dictionary<string, Entry>(Entries, StringComparer.OrdinalIgnoreCase);

                foreach (var change in changes)
                {
                    if (change == null || string.IsNullOrWhiteSpace(change.Name))
                    {
                        error = "要整理哪一份歌单没有写清楚。";
                        return false;
                    }

                    if (!TryNormalizeFolder(change.Folder, out var folder, out error)) return false;

                    if (!TryNormalizeTags(change.Tags, out var tags, out error)) return false;

                    if (folder.Length == 0 && tags.Count == 0)
                    {
                        next.Remove(change.Name.Trim());
                        continue;
                    }

                    next[change.Name.Trim()] = new Entry
                    {
                        Folder = folder,
                        Tags = tags.ToList()
                    };
                }

                if (SameEntries(Entries, next)) return true;

                try
                {
                    Save(next);
                }
                catch (Exception ex)
                {
                    error = "歌单分组 / 标签没有写进去：" + ex.Message;
                    return false;
                }

                Entries.Clear();

                foreach (var pair in next) Entries[pair.Key] = pair.Value;

                return true;
            }
        }

        // =====================================================================
        // 生命周期
        // =====================================================================

        /// <summary>歌单改名成功后把分组 / 标签跟着搬过去；搬失败只记日志。</summary>
        public static void Rename(string? oldName, string? newName)
        {
            if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName)) return;

            var from = oldName.Trim();
            var to = newName.Trim();

            if (string.Equals(from, to, StringComparison.Ordinal)) return;

            lock (Sync)
            {
                EnsureLoaded();

                if (!Entries.TryGetValue(from, out var entry)) return;

                Entries.Remove(from);
                Entries[to] = entry;
                TrySaveBestEffort();
            }
        }

        /// <summary>歌单删除成功后把分组 / 标签清掉；清失败只记日志。</summary>
        public static void Remove(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;

            lock (Sync)
            {
                EnsureLoaded();

                if (!Entries.Remove(name.Trim())) return;

                TrySaveBestEffort();
            }
        }

        /// <summary>从回收站恢复时写回分组 / 标签；写失败只记日志，不挡内容恢复。</summary>
        public static void Restore(string? name, string? folder, IReadOnlyList<string>? tags)
        {
            if (string.IsNullOrWhiteSpace(name)) return;

            lock (Sync)
            {
                EnsureLoaded();

                if (!TryNormalizeFolder(folder, out var cleanFolder, out _))
                    cleanFolder = string.Empty;

                if (!TryNormalizeTags(tags, out var cleanTags, out _))
                    cleanTags = Array.Empty<string>();

                if (cleanFolder.Length == 0 && cleanTags.Count == 0)
                {
                    if (!Entries.Remove(name.Trim())) return;
                }
                else
                {
                    Entries[name.Trim()] = new Entry
                    {
                        Folder = cleanFolder,
                        Tags = cleanTags.ToList()
                    };
                }

                TrySaveBestEffort();
            }
        }

        // =====================================================================
        // 测试隔离
        // =====================================================================

        /// <summary>测试隔离：清空内存和文件。</summary>
        public static void ResetForTest()
        {
            lock (Sync)
            {
                _loaded = true;
                Entries.Clear();

                try
                {
                    if (File.Exists(FilePath)) File.Delete(FilePath);
                }
                catch (Exception ex)
                {
                    AppLog.Swallowed("清歌单整理测试文件失败", ex);
                }
            }
        }

        /// <summary>测试用：下一次访问重新读盘。</summary>
        public static void ReloadForTest()
        {
            lock (Sync)
            {
                _loaded = false;
                Entries.Clear();
            }
        }

        // =====================================================================
        // 内部
        // =====================================================================

        private static void EnsureLoaded()
        {
            if (_loaded) return;

            _loaded = true;

            try
            {
                if (!File.Exists(FilePath)) return;

                var document = JsonSerializer.Deserialize<Document>(
                    File.ReadAllText(FilePath), JsonOptions);

                if (document == null) return;

                // 未来版本不认识的格式：当空记录，不拿半懂的数据去改文件。
                if (document.Version > 1)
                {
                    AppLog.Warn($"歌单整理：文件版本 {document.Version} 比程序新，按空记录处理");
                    return;
                }

                if (document.Entries == null) return;

                foreach (var pair in document.Entries)
                {
                    if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null) continue;

                    if (!TryNormalizeFolder(pair.Value.Folder, out var folder, out _))
                        folder = string.Empty;

                    if (!TryNormalizeTags(pair.Value.Tags, out var tags, out _))
                        tags = Array.Empty<string>();

                    Entries[pair.Key.Trim()] = new Entry
                    {
                        Folder = folder,
                        Tags = tags.ToList()
                    };
                }
            }
            catch (Exception ex)
            {
                // 坏文件当没有：不删它，下次整理成功时会重写一份。
                AppLog.Warn("歌单整理：读不出来，按空记录处理：" + ex.Message);
            }
        }

        private static void TrySaveBestEffort()
        {
            try
            {
                Save(Entries);
            }
            catch (Exception ex)
            {
                AppLog.Warn("歌单整理：写不进去，本次只在内存里记着：" + ex.Message);
            }
        }

        private static void Save(Dictionary<string, Entry> entries)
        {
            var document = new Document
            {
                Version = 1,
                Entries = entries.ToDictionary(
                    pair => pair.Key,
                    pair => new Entry
                    {
                        Folder = pair.Value.Folder ?? string.Empty,
                        Tags = (pair.Value.Tags ?? new List<string>()).ToList()
                    },
                    StringComparer.OrdinalIgnoreCase)
            };

            SafeFile.WriteAllText(FilePath, JsonSerializer.Serialize(document, JsonOptions));
        }

        private static bool SameEntries(
            Dictionary<string, Entry> left, Dictionary<string, Entry> right)
        {
            if (left.Count != right.Count) return false;

            foreach (var pair in left)
            {
                if (!right.TryGetValue(pair.Key, out var other)) return false;

                if (!string.Equals(pair.Value.Folder ?? string.Empty, other.Folder ?? string.Empty,
                        StringComparison.CurrentCultureIgnoreCase))
                    return false;

                var leftTags = pair.Value.Tags ?? new List<string>();
                var rightTags = other.Tags ?? new List<string>();

                if (leftTags.Count != rightTags.Count) return false;

                for (var i = 0; i < leftTags.Count; i++)
                {
                    if (!string.Equals(leftTags[i], rightTags[i],
                            StringComparison.CurrentCultureIgnoreCase))
                        return false;
                }
            }

            return true;
        }
    }
}

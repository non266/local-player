using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace 播放器.Core
{
    /// <summary>
    /// 歌单库的“最近使用”与排序偏好（1.39.0）。
    /// <para>
    /// 放在数据目录的 <c>歌单库最近使用.json</c>，<b>不是设置字段</b>：它只影响歌单窗口怎么排，
    /// 不参与 <c>settings.json</c> / 设置方案，删掉就回到“自定义顺序 + 最后修改时间”。
    /// </para>
    /// <para>
    /// 记录的是**成功载入 / 保存**的时间，不是文件访问时间；从没使用过的歌单在排序时
    /// 回退到最后修改时间。写失败只记日志，绝不挡载入 / 保存。
    /// </para>
    /// </summary>
    public static class PlaylistUsage
    {
        /// <summary>数据目录里的文件名。</summary>
        public const string FileName = "歌单库最近使用.json";

        /// <summary>最多记多少份歌单；超过按最久未用删。</summary>
        public const int MaximumEntries = 500;

        private sealed class Document
        {
            [JsonPropertyName("v")] public int Version { get; set; } = 1;

            [JsonPropertyName("sort")] public string? Sort { get; set; }

            [JsonPropertyName("lastUsedUtc")]
            public Dictionary<string, DateTime> LastUsedUtc { get; set; } = new Dictionary<string, DateTime>();
        }

        private static readonly object Sync = new object();
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        private static readonly Dictionary<string, DateTime> LastUsed =
            new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        private static bool _loaded;
        private static PlaylistSort _sort = PlaylistSort.Custom;

        /// <summary>文件路径（跟着数据目录 / 便携模式走）。</summary>
        public static string FilePath => Path.Combine(AppSettings.SettingsDirectory, FileName);

        /// <summary>窗口关闭重开后保留的排序方式。</summary>
        public static PlaylistSort Sort
        {
            get
            {
                lock (Sync)
                {
                    EnsureLoaded();
                    return _sort;
                }
            }
        }

        /// <summary>记一次“真的用了这份歌单”（成功载入 / 保存之后调用）。</summary>
        public static void Touch(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;

            lock (Sync)
            {
                EnsureLoaded();
                LastUsed[name] = DateTime.UtcNow;
                Save();
            }
        }

        /// <summary>这份歌单上次成功载入 / 保存的时间；没有记录返回 <c>null</c>。</summary>
        public static DateTime? LastUsedUtc(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;

            lock (Sync)
            {
                EnsureLoaded();
                return LastUsed.TryGetValue(name, out var found) ? found : null;
            }
        }

        /// <summary>换排序方式并落盘；和当前一样就不写盘。</summary>
        public static void SetSort(PlaylistSort sort)
        {
            lock (Sync)
            {
                EnsureLoaded();
                if (_sort == sort) return;

                _sort = sort;
                Save();
            }
        }

        /// <summary>歌单改名成功后把使用记录跟着搬过去。</summary>
        public static void Rename(string oldName, string newName)
        {
            if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName)) return;
            if (string.Equals(oldName, newName, StringComparison.OrdinalIgnoreCase)) return;

            lock (Sync)
            {
                EnsureLoaded();

                if (!LastUsed.TryGetValue(oldName, out var usedAt)) return;

                LastUsed.Remove(oldName);
                if (!LastUsed.TryGetValue(newName, out var existing) || usedAt > existing)
                    LastUsed[newName] = usedAt;

                Save();
            }
        }

        /// <summary>歌单删除成功后把使用记录去掉。</summary>
        public static void Remove(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return;

            lock (Sync)
            {
                EnsureLoaded();
                if (!LastUsed.Remove(name)) return;

                Save();
            }
        }

        /// <summary>测试隔离：清空内存和文件。</summary>
        public static void ResetForTest()
        {
            lock (Sync)
            {
                _loaded = true;
                _sort = PlaylistSort.Custom;
                LastUsed.Clear();

                try
                {
                    if (File.Exists(FilePath)) File.Delete(FilePath);
                }
                catch (Exception ex)
                {
                    AppLog.Swallowed("清歌单最近使用测试文件失败", ex);
                }
            }
        }

        /// <summary>测试用：直接摆一条最近使用时间，避免靠真实时钟造成同毫秒。</summary>
        public static void SetLastUsedForTest(string name, DateTime utc)
        {
            if (string.IsNullOrWhiteSpace(name)) return;

            lock (Sync)
            {
                EnsureLoaded();
                LastUsed[name] = utc.ToUniversalTime();
                Save();
            }
        }

        /// <summary>测试用：一次塞一批，避免为 500 条上限逐个写盘。</summary>
        internal static void FillForTest(IEnumerable<KeyValuePair<string, DateTime>> entries)
        {
            lock (Sync)
            {
                EnsureLoaded();

                foreach (var pair in entries)
                {
                    if (string.IsNullOrWhiteSpace(pair.Key)) continue;
                    LastUsed[pair.Key] = pair.Value.ToUniversalTime();
                }

                Save();
            }
        }

        /// <summary>测试用：当前记了多少条（上限裁剪之后）。</summary>
        internal static int CountForTest
        {
            get
            {
                lock (Sync)
                {
                    EnsureLoaded();
                    return LastUsed.Count;
                }
            }
        }

        /// <summary>测试用：下一次访问重新读盘。</summary>
        public static void ReloadForTest()
        {
            lock (Sync)
            {
                _loaded = false;
                _sort = PlaylistSort.Custom;
                LastUsed.Clear();
            }
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;

            _loaded = true;

            try
            {
                if (!File.Exists(FilePath)) return;

                var json = File.ReadAllText(FilePath);
                var document = JsonSerializer.Deserialize<Document>(json, JsonOptions);
                if (document == null) return;

                _sort = PlaylistLibraryView.ParseSort(document.Sort);

                if (document.LastUsedUtc == null) return;

                foreach (var pair in document.LastUsedUtc)
                {
                    if (string.IsNullOrWhiteSpace(pair.Key)) continue;
                    LastUsed[pair.Key] = pair.Value.ToUniversalTime();
                }
            }
            catch (Exception ex)
            {
                // 坏文件当没有：下次 Touch / SetSort 会用空记录重写一份。
                AppLog.Warn("歌单最近使用：读不出来，按空记录处理：" + ex.Message);
            }
        }

        private static void Save()
        {
            try
            {
                Prune();

                var document = new Document
                {
                    Version = 1,
                    Sort = _sort.ToString(),
                    LastUsedUtc = LastUsed.ToDictionary(
                        pair => pair.Key,
                        pair => pair.Value,
                        StringComparer.OrdinalIgnoreCase)
                };

                SafeFile.WriteAllText(FilePath, JsonSerializer.Serialize(document, JsonOptions));
            }
            catch (Exception ex)
            {
                // 写不进去不该影响载入 / 保存：内存里的顺序本次仍然有效。
                AppLog.Warn("歌单最近使用：写不进去，本次只在内存里记着：" + ex.Message);
            }
        }

        private static void Prune()
        {
            if (LastUsed.Count <= MaximumEntries) return;

            var remove = LastUsed
                .OrderBy(pair => pair.Value)
                .Take(LastUsed.Count - MaximumEntries)
                .Select(pair => pair.Key)
                .ToList();

            foreach (var name in remove) LastUsed.Remove(name);
        }
    }
}

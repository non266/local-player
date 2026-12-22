using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace 播放器.Core
{
    /// <summary>一条已保存的 Meting ID（1.48.0）：平台 + 类型 + ID + 可选备注。</summary>
    public sealed class MetingSavedId
    {
        internal MetingSavedId(MetingServer server, MetingKind kind, string id, string note)
        {
            Server = server;
            Kind = kind;
            Id = id;
            Note = note;
        }

        public MetingServer Server { get; }

        public MetingKind Kind { get; }

        public string Id { get; }

        public string Note { get; }

        public string Describe() =>
            Meting.ServerDisplayName(Server) + " · " + Meting.KindDisplayName(Kind) + " · " + Id;

        public override string ToString() => Describe();
    }

    /// <summary>收藏库一次修改的结果；失败时 <see cref="Error"/> 能直接显示。</summary>
    public sealed class MetingIdResult
    {
        private MetingIdResult(bool ok, string error, MetingSavedId? entry, bool created)
        {
            Ok = ok;
            Error = error;
            Entry = entry;
            Created = created;
        }

        public bool Ok { get; }

        public string Error { get; }

        public MetingSavedId? Entry { get; }

        /// <summary>这次保存是不是新建了记录；更新备注时为假。</summary>
        public bool Created { get; }

        internal static MetingIdResult Success(MetingSavedId? entry = null, bool created = false) =>
            new MetingIdResult(true, string.Empty, entry, created);

        internal static MetingIdResult Fail(string error) =>
            new MetingIdResult(false, error, null, false);
    }

    /// <summary>
    /// Meting ID 收藏（1.48.0）。
    /// <para>
    /// 存在数据目录的 <c>Meting ID.json</c>，不是设置字段：不参与 settings.json / 设置方案。
    /// 只保存平台、类型、规范化 ID 和备注；API 地址（可能带 token）、分享链接和 Meting
    /// 返回的播放地址都不入库。同一平台 + 类型 + ID 只有一条，重复保存只更新备注。
    /// </para>
    /// <para>
    /// 写盘前先在副本上修改，现有原子写成功之后才替换内存快照；失败不会出现内存与磁盘
    /// 各是一半的情况。文件整体读不出来 / 版本不认识时保持原文件不动，修改操作一律失败；
    /// 个别无效记录在读取时跳过并说明，不牵连其余记录。
    /// </para>
    /// </summary>
    public static partial class MetingIds
    {
        public const string FileName = "Meting ID.json";

        public const int MaximumEntries = 500;

        public const int MaximumNoteLength = 200;

        /// <summary>合理文件大小上限；正常 500 条远小于它。</summary>
        internal const long MaximumFileBytes = 1024 * 1024;

        private sealed class Entry
        {
            [JsonPropertyName("server")] public string Server { get; set; } = string.Empty;

            [JsonPropertyName("kind")] public string Kind { get; set; } = string.Empty;

            [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;

            [JsonPropertyName("note")] public string Note { get; set; } = string.Empty;
        }

        private sealed class Document
        {
            [JsonPropertyName("v")] public int Version { get; set; } = 1;

            [JsonPropertyName("entries")] public List<Entry>? Entries { get; set; }
        }

        private static readonly object Sync = new object();
        private static readonly List<Entry> Entries = new List<Entry>();
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        private static bool _loaded;
        private static string? _loadError;
        private static string _loadWarning = string.Empty;

        /// <summary>测试用：在真正写 live 文件前触发，可注入失败验证原子回滚。</summary>
        internal static Action? BeforeWriteForTest { get; set; }

        /// <summary>文件路径（跟着数据目录 / 便携模式走）。</summary>
        public static string FilePath => Path.Combine(AppSettings.SettingsDirectory, FileName);

        /// <summary>整体读不出来时的原因；正常或文件不存在时为 <c>null</c>。</summary>
        public static string? LoadError
        {
            get
            {
                lock (Sync)
                {
                    EnsureLoaded();
                    return _loadError;
                }
            }
        }

        /// <summary>读取时跳过了多少条无效记录；没有跳过时为空串。</summary>
        public static string LoadWarning
        {
            get
            {
                lock (Sync)
                {
                    EnsureLoaded();
                    return _loadWarning;
                }
            }
        }

        /// <summary>按保存顺序列出所有收藏，返回独立快照。</summary>
        public static IReadOnlyList<MetingSavedId> List()
        {
            lock (Sync)
            {
                EnsureLoaded();
                return Snapshot();
            }
        }

        /// <summary>只在备注、ID、平台名和类型名里做本机字面搜索。</summary>
        public static IReadOnlyList<MetingSavedId> Search(string? query)
        {
            var text = (query ?? string.Empty).Trim();

            lock (Sync)
            {
                EnsureLoaded();

                if (text.Length == 0) return Snapshot();

                return Entries
                    .Where(entry =>
                        Contains(entry.Note, text) ||
                        Contains(entry.Id, text) ||
                        Contains(entry.Server, text) ||
                        Contains(entry.Kind, text) ||
                        Contains(ServerDisplayName(entry.Server), text) ||
                        Contains(KindDisplayName(entry.Kind), text))
                    .Select(ToModel)
                    .ToArray();
            }
        }

        /// <summary>新建或在同键记录上更新备注。空备注允许。</summary>
        public static MetingIdResult Save(
            MetingServer server, MetingKind kind, string? id, string? note)
        {
            lock (Sync)
            {
                EnsureLoaded();
                if (!TryValidateIdentity(server, kind, id, out var cleanId, out var error))
                    return MetingIdResult.Fail(error);
                if (!TryNormalizeNote(note, out var cleanNote, out error))
                    return MetingIdResult.Fail(error);
                if (_loadError != null) return ReadOnlyFailure();

                var copy = Copy(Entries);
                var target = Find(copy, server, kind, cleanId);
                var created = target == null;

                if (target != null)
                {
                    target.Note = cleanNote;
                }
                else
                {
                    if (copy.Count >= MaximumEntries)
                    {
                        return MetingIdResult.Fail(
                            $"已保存的 ID 已达上限（{MaximumEntries} 条）；请先删除不用的记录，本次没有新增");
                    }

                    copy.Insert(0, new Entry
                    {
                        Server = ServerValue(server),
                        Kind = KindValue(kind),
                        Id = cleanId,
                        Note = cleanNote
                    });
                }

                if (!TryPersist(copy, out error)) return MetingIdResult.Fail(error);

                Entries.Clear();
                Entries.AddRange(copy);
                _loadWarning = string.Empty;
                return MetingIdResult.Success(
                    new MetingSavedId(server, kind, cleanId, cleanNote), created);
            }
        }

        /// <summary>只改备注，不改身份，也不改变它在列表里的位置。</summary>
        public static MetingIdResult UpdateNote(
            MetingServer server, MetingKind kind, string? id, string? note)
        {
            lock (Sync)
            {
                EnsureLoaded();
                if (!TryValidateIdentity(server, kind, id, out var cleanId, out var error))
                    return MetingIdResult.Fail(error);
                if (!TryNormalizeNote(note, out var cleanNote, out error))
                    return MetingIdResult.Fail(error);
                if (_loadError != null) return ReadOnlyFailure();

                var existing = Find(server, kind, cleanId);
                if (existing == null) return MetingIdResult.Fail("这条已保存的 ID 已经不在了");

                var copy = Copy(Entries);
                var target = Find(copy, server, kind, cleanId);
                target!.Note = cleanNote;

                if (!TryPersist(copy, out error)) return MetingIdResult.Fail(error);

                Entries.Clear();
                Entries.AddRange(copy);
                _loadWarning = string.Empty;
                return MetingIdResult.Success(
                    new MetingSavedId(server, kind, cleanId, cleanNote));
            }
        }

        /// <summary>删除一条收藏；取消由窗口负责，这里只改收藏库。</summary>
        public static MetingIdResult Delete(MetingServer server, MetingKind kind, string? id)
        {
            lock (Sync)
            {
                EnsureLoaded();
                if (!TryValidateIdentity(server, kind, id, out var cleanId, out var error))
                    return MetingIdResult.Fail(error);
                if (_loadError != null) return ReadOnlyFailure();

                var existing = Find(server, kind, cleanId);
                if (existing == null) return MetingIdResult.Fail("这条已保存的 ID 已经不在了");

                var copy = Copy(Entries);
                copy.RemoveAll(entry => SameKey(entry, server, kind, cleanId));

                if (!TryPersist(copy, out error)) return MetingIdResult.Fail(error);

                Entries.Clear();
                Entries.AddRange(copy);
                _loadWarning = string.Empty;
                return MetingIdResult.Success();
            }
        }

        /// <summary>备注规范化（1.48.0）：单行、去首尾空白；换行 / 制表符折叠为一个空格；超长报错。</summary>
        internal static bool TryNormalizeNote(string? note, out string normalized, out string error)
        {
            normalized = string.Empty;
            error = string.Empty;

            var raw = note ?? string.Empty;
            var builder = new System.Text.StringBuilder(raw.Length);

            foreach (var ch in raw)
            {
                if (ch is '\r' or '\n' or '\t' or '\u2028' or '\u2029')
                {
                    if (builder.Length > 0 && builder[^1] != ' ') builder.Append(' ');
                    continue;
                }

                if (char.IsControl(ch))
                {
                    error = "备注是单行文字，不能包含控制字符";
                    return false;
                }

                builder.Append(ch);
            }

            normalized = builder.ToString().Trim();

            if (normalized.Length > MaximumNoteLength)
            {
                error = $"备注太长（最多 {MaximumNoteLength} 个字符）";
                normalized = string.Empty;
                return false;
            }

            return true;
        }

        /// <summary>测试隔离：清空内存和文件，之后仍可正常保存。</summary>
        public static void ResetForTest()
        {
            lock (Sync)
            {
                _loaded = true;
                _loadError = null;
                _loadWarning = string.Empty;
                BeforeWriteForTest = null;
                Entries.Clear();

                try
                {
                    if (File.Exists(FilePath)) File.Delete(FilePath);
                }
                catch (Exception ex)
                {
                    AppLog.Swallowed("清空 Meting 收藏测试文件失败", ex);
                }
            }
        }

        /// <summary>测试用：下一次访问重新读盘（不删除文件）。</summary>
        public static void ReloadForTest()
        {
            lock (Sync)
            {
                _loaded = false;
                _loadError = null;
                _loadWarning = string.Empty;
                Entries.Clear();
            }
        }

        private static void EnsureLoaded()
        {
            if (_loaded && _loadError == null) return;

            _loaded = true;
            _loadError = null;
            _loadWarning = string.Empty;
            Entries.Clear();

            try
            {
                var file = FilePath;
                if (!File.Exists(file)) return;

                var info = new FileInfo(file);
                if (info.Length > MaximumFileBytes)
                {
                    _loadError = $"文件超过 {MaximumFileBytes / 1024} KiB，无法读取";
                    return;
                }

                var json = File.ReadAllText(file);
                var document = JsonSerializer.Deserialize<Document>(json, JsonOptions);

                if (document == null)
                {
                    _loadError = "文件内容为空";
                    return;
                }

                if (document.Version != 1)
                {
                    _loadError = "不认识这个文件版本（只支持 v1）";
                    return;
                }

                if (document.Entries == null)
                {
                    _loadError = "文件里没有 entries 列表";
                    return;
                }

                if (document.Entries.Count > MaximumEntries)
                {
                    _loadError = $"记录超过 {MaximumEntries} 条上限";
                    return;
                }

                var skipped = 0;

                foreach (var item in document.Entries)
                {
                    if (item == null ||
                        !TryReadServer(item.Server, out var server) ||
                        !TryReadKind(item.Kind, out var kind))
                    {
                        skipped++;
                        continue;
                    }

                    var id = Meting.NormalizeId(item.Id);
                    if (id.Length == 0 ||
                        !TryNormalizeNote(item.Note, out var note, out _))
                    {
                        skipped++;
                        continue;
                    }

                    var existing = Find(server, kind, id);
                    if (existing != null)
                    {
                        // 手工编辑留下的重复键：保留第一条的位置，后面的备注覆盖过来。
                        existing.Note = note;
                        skipped++;
                        continue;
                    }

                    Entries.Add(new Entry
                    {
                        Server = ServerValue(server),
                        Kind = KindValue(kind),
                        Id = id,
                        Note = note
                    });
                }

                if (Entries.Count == 0 && skipped > 0)
                {
                    _loadError = $"文件里没有有效记录（跳过 {skipped} 条）";
                    Entries.Clear();
                    return;
                }

                if (skipped > 0) _loadWarning = $"已忽略 {skipped} 条无效或重复记录";
            }
            catch (Exception ex)
            {
                _loadError = "读取失败：" + ex.Message;
                Entries.Clear();
                AppLog.Warn("Meting ID 收藏：读不出来，原文件保持不动：" + ex.Message);
            }
        }

        private static bool TryPersist(List<Entry> copy, out string error)
        {
            error = string.Empty;

            try
            {
                var document = new Document
                {
                    Version = 1,
                    Entries = copy.Select(Clone).ToList()
                };

                BeforeWriteForTest?.Invoke();
                SafeFile.WriteAllText(FilePath, JsonSerializer.Serialize(document, JsonOptions));
                return true;
            }
            catch (Exception ex)
            {
                error = "保存已收藏的 ID 失败：" + ex.Message;
                AppLog.Warn("Meting ID 收藏：写不进去，内存和磁盘保持原样：" + ex.Message);
                return false;
            }
        }

        private static MetingIdResult ReadOnlyFailure() =>
            MetingIdResult.Fail("已保存的 ID 文件当前读不出来，原文件没有改动：" + _loadError);

        private static bool TryValidateIdentity(
            MetingServer server, MetingKind kind, string? id,
            out string cleanId, out string error)
        {
            cleanId = Meting.NormalizeId(id);
            error = string.Empty;

            if (server != MetingServer.Netease && server != MetingServer.Tencent)
            {
                error = "不认识的音乐平台";
                return false;
            }

            if (kind != MetingKind.Song && kind != MetingKind.Playlist)
            {
                error = "不认识的 Meting 类型";
                return false;
            }

            if (cleanId.Length == 0)
            {
                error = "ID 只能包含字母、数字、- 和 _，且不能超过 "
                        + Meting.MaximumIdLength + " 个字符";
                return false;
            }

            return true;
        }

        private static IReadOnlyList<MetingSavedId> Snapshot() =>
            Entries.Select(ToModel).ToArray();

        private static MetingSavedId ToModel(Entry entry)
        {
            TryReadServer(entry.Server, out var server);
            TryReadKind(entry.Kind, out var kind);
            return new MetingSavedId(server, kind, entry.Id, entry.Note ?? string.Empty);
        }

        private static Entry? Find(MetingServer server, MetingKind kind, string id) =>
            Entries.FirstOrDefault(entry => SameKey(entry, server, kind, id));

        private static Entry? Find(List<Entry> entries, MetingServer server, MetingKind kind, string id) =>
            entries.FirstOrDefault(entry => SameKey(entry, server, kind, id));

        private static bool SameKey(Entry entry, MetingServer server, MetingKind kind, string id) =>
            string.Equals(entry.Server, ServerValue(server), StringComparison.Ordinal) &&
            string.Equals(entry.Kind, KindValue(kind), StringComparison.Ordinal) &&
            string.Equals(entry.Id, id, StringComparison.Ordinal);

        private static string ServerValue(MetingServer server) => Meting.ServerValue(server);

        private static string KindValue(MetingKind kind) => Meting.KindValue(kind);

        private static string ServerDisplayName(string value) =>
            TryReadServer(value, out var server) ? Meting.ServerDisplayName(server) : value;

        private static string KindDisplayName(string value) =>
            TryReadKind(value, out var kind) ? Meting.KindDisplayName(kind) : value;

        private static bool TryReadServer(string? value, out MetingServer server)
        {
            if (string.Equals(value, "netease", StringComparison.Ordinal))
            {
                server = MetingServer.Netease;
                return true;
            }

            if (string.Equals(value, "tencent", StringComparison.Ordinal))
            {
                server = MetingServer.Tencent;
                return true;
            }

            server = MetingServer.Netease;
            return false;
        }

        private static bool TryReadKind(string? value, out MetingKind kind)
        {
            if (string.Equals(value, "song", StringComparison.Ordinal))
            {
                kind = MetingKind.Song;
                return true;
            }

            if (string.Equals(value, "playlist", StringComparison.Ordinal))
            {
                kind = MetingKind.Playlist;
                return true;
            }

            kind = MetingKind.Song;
            return false;
        }

        private static bool Contains(string? source, string text) =>
            (source ?? string.Empty).IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;

        private static List<Entry> Copy(List<Entry> source) => source.Select(Clone).ToList();

        private static Entry Clone(Entry entry) => new Entry
        {
            Server = entry.Server,
            Kind = entry.Kind,
            Id = entry.Id,
            Note = entry.Note
        };
    }
}

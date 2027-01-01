using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace 播放器.Core
{
    /// <summary>一套用户命名的均衡器曲线（只存曲线，不存是否启用）。</summary>
    public sealed class EqualizerCustomPreset
    {
        public string Id { get; init; } = string.Empty;

        public string Name { get; init; } = string.Empty;

        public float Preamp { get; init; }

        public float[] Amps { get; init; } = new float[EqualizerCatalog.BandCount];

        public DateTime UpdatedUtc { get; init; }

        public string StateName => EqualizerPresetStore.CustomPrefix + Id;

        public EqualizerPreset ToCatalogPreset() => new(StateName, Name, Preamp, Amps);

        public bool SameCurve(float preamp, float[] amps)
        {
            if (Math.Abs(preamp - Preamp) > 0.0001f) return false;
            if (amps == null || amps.Length != Amps.Length) return false;

            for (var i = 0; i < amps.Length; i++)
            {
                if (Math.Abs(amps[i] - Amps[i]) > 0.0001f) return false;
            }

            return true;
        }
    }

    /// <summary>
    /// 自定义均衡器预设库。文件独立于 settings.json：设置方案只带当前曲线，
    /// 重置均衡器或换方案不会删掉用户攒下来的预置。写操作全有或全无，失败不改内存。
    /// </summary>
    public sealed class EqualizerPresetStore
    {
        public const string FileName = "equalizer-presets.json";
        public const string CustomPrefix = "custom:";
        public const int MaximumPresets = 50;
        public const int MaximumNameLength = 40;
        public const int MaximumBytes = 8 * 1024 * 1024;
        public const float MinimumGain = -20f;
        public const float MaximumGain = 20f;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true
        };

        private List<EqualizerCustomPreset> _presets = new();

        public EqualizerPresetStore(string? filePath = null)
        {
            FilePath = string.IsNullOrWhiteSpace(filePath)
                ? Path.Combine(AppSettings.SettingsDirectory, FileName)
                : Path.GetFullPath(filePath);

            Load();
        }

        public string FilePath { get; }

        public string LoadError { get; private set; } = string.Empty;

        public string LoadWarning { get; private set; } = string.Empty;

        public bool IsReadOnly => LoadError.Length > 0;

        public IReadOnlyList<EqualizerCustomPreset> Presets => _presets;

        public EqualizerCustomPreset? Find(string? stateName)
        {
            if (string.IsNullOrWhiteSpace(stateName) ||
                !stateName.StartsWith(CustomPrefix, StringComparison.OrdinalIgnoreCase))
                return null;

            var id = stateName[CustomPrefix.Length..];
            return _presets.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        public EqualizerCustomPreset? FindById(string? id) =>
            string.IsNullOrWhiteSpace(id)
                ? null
                : _presets.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

        public bool Save(
            string? name,
            float preamp,
            float[]? amps,
            out EqualizerCustomPreset? preset,
            out string error)
        {
            preset = null;

            if (_presets.Count >= MaximumPresets)
            {
                error = $"自定义均衡器预设最多 {MaximumPresets} 套";
                return false;
            }

            if (!TryNormalizeName(name, out var cleanName, out error)) return false;
            if (!ValidateCurve(preamp, amps, out error)) return false;

            if (NameTaken(cleanName, null))
            {
                error = $"已有名为「{cleanName}」的预置（或与 VLC 自带预置重名）";
                return false;
            }

            var created = new EqualizerCustomPreset
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = cleanName,
                Preamp = preamp,
                Amps = CopyBands(amps!),
                UpdatedUtc = DateTime.UtcNow
            };

            var next = new List<EqualizerCustomPreset>(_presets) { created };
            if (!Commit(next, out error)) return false;

            preset = created;
            error = string.Empty;
            return true;
        }

        public bool Rename(string? id, string? name, out string error)
        {
            var existing = FindById(id);
            if (existing == null)
            {
                error = "找不到要改名的均衡器预置";
                return false;
            }

            if (!TryNormalizeName(name, out var cleanName, out error)) return false;
            if (NameTaken(cleanName, existing.Id))
            {
                error = $"已有名为「{cleanName}」的预置（或与 VLC 自带预置重名）";
                return false;
            }

            if (string.Equals(cleanName, existing.Name, StringComparison.Ordinal))
            {
                error = string.Empty;
                return true;
            }

            var next = _presets.Select(p => p.Id == existing.Id
                ? new EqualizerCustomPreset
                {
                    Id = p.Id,
                    Name = cleanName,
                    Preamp = p.Preamp,
                    Amps = CopyBands(p.Amps),
                    UpdatedUtc = DateTime.UtcNow
                }
                : p).ToList();

            return Commit(next, out error);
        }

        public bool Delete(string? id, out string error)
        {
            var existing = FindById(id);
            if (existing == null)
            {
                error = "找不到要删除的均衡器预置";
                return false;
            }

            var next = _presets.Where(p => p.Id != existing.Id).ToList();
            return Commit(next, out error);
        }

        /// <summary>导出全部自定义预置，仍是本程序使用的 v1 文件形状。</summary>
        public bool ExportTo(string path, out string error)
        {
            try
            {
                var target = Path.GetFullPath(path);
                var live = Path.GetFullPath(FilePath);

                if (string.Equals(target, live, StringComparison.OrdinalIgnoreCase))
                {
                    error = "不能导出到正在使用的 equalizer-presets.json";
                    return false;
                }

                SafeFile.WriteAllText(target, Serialize(_presets));
                error = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                error = "导出均衡器预置失败：" + ex.Message;
                return false;
            }
        }

        public bool ImportFrom(
            string path,
            out int added,
            out int skipped,
            out string error)
        {
            added = 0;
            skipped = 0;
            error = string.Empty;

            if (IsReadOnly)
            {
                error = ReadOnlyMessage();
                return false;
            }

            try
            {
                var info = new FileInfo(path);
                if (!info.Exists)
                {
                    error = "要导入的文件不存在";
                    return false;
                }

                if (info.Length > MaximumBytes)
                {
                    error = $"要导入的文件超过 {MaximumBytes / 1024 / 1024} MiB";
                    return false;
                }

                var json = File.ReadAllText(path);
                if (!TryParse(json, out var imported, out error)) return false;
                return MergeImported(imported, out added, out skipped, out error);
            }
            catch (Exception ex)
            {
                error = "读取均衡器预置失败：" + ex.Message;
                return false;
            }
        }

        public string ToJson() => Serialize(_presets);

        public bool ImportJson(
            string json,
            out int added,
            out int skipped,
            out string error)
        {
            added = 0;
            skipped = 0;
            error = string.Empty;

            if (IsReadOnly)
            {
                error = ReadOnlyMessage();
                return false;
            }

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "均衡器预置文件是空的";
                return false;
            }

            if (System.Text.Encoding.UTF8.GetByteCount(json) > MaximumBytes)
            {
                error = $"要导入的文件超过 {MaximumBytes / 1024 / 1024} MiB";
                return false;
            }

            return TryParse(json, out var imported, out error) &&
                   MergeImported(imported, out added, out skipped, out error);
        }

        public static bool TryParse(
            string? json,
            out List<EqualizerCustomPreset> presets,
            out string error)
        {
            presets = new List<EqualizerCustomPreset>();
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "均衡器预置文件是空的";
                return false;
            }

            Document? document;

            try
            {
                document = JsonSerializer.Deserialize<Document>(json, JsonOptions);
            }
            catch (JsonException ex)
            {
                error = "均衡器预置不是有效 JSON：" + Shorten(ex.Message, 120);
                return false;
            }

            if (document == null)
            {
                error = "均衡器预置文件没有内容";
                return false;
            }

            if (document.Version != 1)
            {
                error = $"不支持的均衡器预置版本：{document.Version}（当前只认 1）";
                return false;
            }

            if (document.Presets == null)
            {
                error = "均衡器预置文件缺少 presets";
                return false;
            }

            if (document.Presets.Count > MaximumPresets)
            {
                error = $"自定义均衡器预设最多 {MaximumPresets} 套，文件里有 {document.Presets.Count} 套";
                return false;
            }

            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in document.Presets)
            {
                if (entry == null || !Guid.TryParseExact(entry.Id, "N", out _))
                {
                    error = "均衡器预置里有无效 ID";
                    return false;
                }

                if (!TryNormalizeName(entry.Name, out var name, out error)) return false;
                if (!ValidateCurve(entry.Preamp, entry.Amps, out error)) return false;
                if (!ids.Add(entry.Id))
                {
                    error = "均衡器预置文件里有重复 ID";
                    return false;
                }

                if (!names.Add(name) || IsBuiltInName(name))
                {
                    error = $"均衡器预置名称重复或与 VLC 自带预置重名：{name}";
                    return false;
                }

                presets.Add(new EqualizerCustomPreset
                {
                    Id = entry.Id.ToLowerInvariant(),
                    Name = name,
                    Preamp = entry.Preamp,
                    Amps = CopyBands(entry.Amps!),
                    UpdatedUtc = entry.UpdatedUtc == default
                        ? default
                        : entry.UpdatedUtc.Kind == DateTimeKind.Utc
                            ? entry.UpdatedUtc
                            : entry.UpdatedUtc.ToUniversalTime()
                });
            }

            return true;
        }

        private bool MergeImported(
            List<EqualizerCustomPreset> imported,
            out int added,
            out int skipped,
            out string error)
        {
            added = 0;
            skipped = 0;
            error = string.Empty;

            var next = new List<EqualizerCustomPreset>(_presets);
            var builtIns = EqualizerCatalog.Presets;

            foreach (var source in imported)
            {
                var identical = next.Any(p =>
                                    string.Equals(p.Name, source.Name, StringComparison.OrdinalIgnoreCase) &&
                                    p.SameCurve(source.Preamp, source.Amps)) ||
                                builtIns.Any(p =>
                                    string.Equals(p.DisplayName, source.Name, StringComparison.OrdinalIgnoreCase) &&
                                    SameCurve(p.Preamp, p.Amps, source.Preamp, source.Amps));

                if (identical)
                {
                    skipped++;
                    continue;
                }

                var id = source.Id;
                if (next.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)))
                    id = Guid.NewGuid().ToString("N");

                var name = source.Name;
                if (NameTaken(name, null) || next.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                    name = MakeUniqueName(name, next);

                next.Add(new EqualizerCustomPreset
                {
                    Id = id,
                    Name = name,
                    Preamp = source.Preamp,
                    Amps = CopyBands(source.Amps),
                    UpdatedUtc = source.UpdatedUtc == default ? DateTime.UtcNow : source.UpdatedUtc
                });
                added++;
            }

            if (next.Count > MaximumPresets)
            {
                added = 0;
                skipped = 0;
                error = $"导入后会超过 {MaximumPresets} 套自定义预置，已整批拒绝";
                return false;
            }

            if (added == 0)
                return true;

            if (!Commit(next, out error))
            {
                added = 0;
                skipped = 0;
                return false;
            }

            return true;
        }

        private string MakeUniqueName(string baseName, List<EqualizerCustomPreset> existing)
        {
            for (var number = 2; number < 10_000; number++)
            {
                var suffix = " (" + number.ToString(CultureInfo.InvariantCulture) + ")";
                var stem = baseName;
                if (stem.Length + suffix.Length > MaximumNameLength)
                    stem = stem[..(MaximumNameLength - suffix.Length)];

                var candidate = stem.TrimEnd() + suffix;
                if (!NameTaken(candidate, null) &&
                    !existing.Any(p => string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase)))
                    return candidate;
            }

            return "预设 " + Guid.NewGuid().ToString("N")[..8];
        }

        private bool NameTaken(string name, string? exceptId)
        {
            if (IsBuiltInName(name)) return true;

            return _presets.Any(p =>
                !string.Equals(p.Id, exceptId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsBuiltInName(string name) =>
            EqualizerCatalog.Presets.Any(p =>
                string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.DisplayName, name, StringComparison.OrdinalIgnoreCase));

        private static bool TryNormalizeName(string? raw, out string name, out string error)
        {
            name = (raw ?? string.Empty).Trim();
            error = string.Empty;

            if (name.Length == 0)
            {
                error = "预设名称不能为空";
                return false;
            }

            if (name.Length > MaximumNameLength)
            {
                error = $"预设名称最多 {MaximumNameLength} 个字";
                return false;
            }

            foreach (var ch in name)
            {
                if (char.IsControl(ch))
                {
                    error = "预设名称不能包含换行或控制字符";
                    return false;
                }
            }

            return true;
        }

        private static bool ValidateCurve(float preamp, float[]? amps, out string error)
        {
            error = string.Empty;

            if (!IsValidGain(preamp))
            {
                error = "前置增益要在 -20 到 20 dB 之间";
                return false;
            }

            if (amps == null || amps.Length != EqualizerCatalog.BandCount)
            {
                error = $"均衡器预置必须有 {EqualizerCatalog.BandCount} 段";
                return false;
            }

            foreach (var amp in amps)
            {
                if (!IsValidGain(amp))
                {
                    error = "频段增益要在 -20 到 20 dB 之间";
                    return false;
                }
            }

            return true;
        }

        private static bool IsValidGain(float value) =>
            !float.IsNaN(value) && !float.IsInfinity(value) &&
            value >= MinimumGain && value <= MaximumGain;

        private static bool SameCurve(float firstPreamp, float[] firstAmps, float secondPreamp, float[] secondAmps)
        {
            if (Math.Abs(firstPreamp - secondPreamp) > 0.0001f) return false;
            if (firstAmps.Length != secondAmps.Length) return false;

            for (var i = 0; i < firstAmps.Length; i++)
            {
                if (Math.Abs(firstAmps[i] - secondAmps[i]) > 0.0001f) return false;
            }

            return true;
        }

        private static float[] CopyBands(float[] source)
        {
            var copy = new float[EqualizerCatalog.BandCount];
            for (var i = 0; i < copy.Length && i < source.Length; i++) copy[i] = source[i];
            return copy;
        }

        private void Load()
        {
            if (!File.Exists(FilePath)) return;

            try
            {
                var info = new FileInfo(FilePath);
                if (info.Length > MaximumBytes)
                {
                    LoadError = $"equalizer-presets.json 超过 {MaximumBytes / 1024 / 1024} MiB，本次只读";
                    return;
                }

                if (!TryParse(File.ReadAllText(FilePath), out var presets, out var error))
                {
                    LoadError = "均衡器预置：" + error;
                    return;
                }

                _presets = presets;
            }
            catch (Exception ex)
            {
                LoadError = "读取均衡器预置失败：" + ex.Message;
            }
        }

        private bool Commit(List<EqualizerCustomPreset> next, out string error)
        {
            if (IsReadOnly)
            {
                error = ReadOnlyMessage();
                return false;
            }

            try
            {
                SafeFile.WriteAllText(FilePath, Serialize(next));
                _presets = next;
                error = string.Empty;
                return true;
            }
            catch (Exception ex)
            {
                error = "保存均衡器预置失败：" + ex.Message;
                return false;
            }
        }

        private string ReadOnlyMessage() => "自定义均衡器预置当前只读：" + LoadError;

        private static string Serialize(IReadOnlyList<EqualizerCustomPreset> presets) =>
            JsonSerializer.Serialize(new Document
            {
                Version = 1,
                Presets = presets.Select(p => new Entry
                {
                    Id = p.Id,
                    Name = p.Name,
                    Preamp = p.Preamp,
                    Amps = p.Amps,
                    UpdatedUtc = p.UpdatedUtc
                }).ToList()
            }, JsonOptions);

        private static string Shorten(string text, int maximum) =>
            text.Length <= maximum ? text : text[..maximum] + "…";

        private sealed class Document
        {
            [JsonPropertyName("v")] public int Version { get; set; } = 1;

            [JsonPropertyName("presets")] public List<Entry>? Presets { get; set; }
        }

        private sealed class Entry
        {
            [JsonPropertyName("id")] public string? Id { get; set; }

            [JsonPropertyName("name")] public string? Name { get; set; }

            [JsonPropertyName("preamp")] public float Preamp { get; set; }

            [JsonPropertyName("amps")] public float[]? Amps { get; set; }

            [JsonPropertyName("updatedUtc")] public DateTime UpdatedUtc { get; set; }
        }
    }
}

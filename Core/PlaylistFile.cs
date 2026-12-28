using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace 播放器.Core
{
    /// <summary>
    /// 扩展 M3U 播放列表的读写。
    /// </summary>
    public static class PlaylistFile
    {
        private const string Header = "#EXTM3U";

        /// <summary>
        /// 紧跟在 <c>#EXTINF</c> 后、只让本程序读取的结构化标题 / 歌手。
        /// 其他播放器与旧版本会把它当普通注释跳过，仍按 <c>#EXTINF</c> 的组合标题显示。
        /// </summary>
        private const string MetadataPrefix = "#PLAYER-META:";

        private const int MaximumMetadataLineLength = 8192;
        private const int MaximumMetadataTitleLength = 512;
        private const int MaximumMetadataArtistLength = 256;

        private static readonly JsonSerializerOptions MetadataJsonOptions = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        /// <summary>
        /// 读出来的一条：路径、标题与可选的独立歌手。
        /// <para>
        /// <see cref="Title"/> 在读到本程序写的结构化字段时是原始曲名，此时 <see cref="Artist"/>
        /// 单独保存；旧歌单只有 <c>#EXTINF</c> 时，标题仍是那串完整的显示文字，歌手为空。
        /// 标题只对网络流 / 光盘这类"没有文件名可看"的条目有用；本地文件仍按文件名显示，
        /// 避免旧歌单里的标题盖住文件改名后的新名字。绝不从旧组合标题猜歌手。
        /// </para>
        /// </summary>
        internal readonly record struct Entry(string Path, string? Title, string? Artist = null);

        /// <summary>把播放列表保存为 m3u/m3u8 文件。</summary>
        public static void Save(string filePath, IReadOnlyList<PlaylistItem> items)
        {
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentException("路径不能为空。", nameof(filePath));
            if (items == null) throw new ArgumentNullException(nameof(items));

            var full = Path.GetFullPath(filePath);
            var folder = Path.GetDirectoryName(full) ?? string.Empty;

            // 走临时文件 + 改名覆盖：这是"用户点了保存"的操作，写到一半失败不该
            // 把他原来的歌单截断成半截。BOM 仍然保留（见下）。
            SafeFile.WriteAllText(full, "\uFEFF" + BuildText(items, folder));
        }

        /// <summary>
        /// 渲染成 m3u8 文本。
        /// <para><paramref name="folder"/> 用来把同目录（同盘）下的路径写成相对路径。</para>
        /// </summary>
        public static string BuildText(IReadOnlyList<PlaylistItem> items, string folder)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));

            var builder = new StringBuilder();
            builder.AppendLine(Header);

            foreach (var item in items)
            {
                if (item.IsLocation)
                {
                    builder.AppendLine("#EXTINF:-1," + item.DisplayName);
                    AppendMetadata(builder, item);
                    builder.AppendLine(item.FilePath);
                    continue;
                }

                var seconds = item.Duration.HasValue ? (int)item.Duration.Value.TotalSeconds : -1;
                builder.AppendLine($"#EXTINF:{seconds},{item.DisplayName}");
                AppendMetadata(builder, item);

                // 同盘/同目录下写入相对路径，便于整个文件夹一起搬移。
                var path = item.FilePath;
                if (!string.IsNullOrEmpty(folder) && path.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
                {
                    var relative = path.Substring(folder.Length).TrimStart('\\', '/');

                    // 这里只可能得到"目标的后代路径"，本来就不会含 ..
                    // （folder 是 filePath 的目录，path 又在 folder 下面）。
                    // 以前用 relative.Contains("..") 判断，会把名字里带连续两个点的
                    // 正常文件/目录（"01 Outro...mp3"、"My..Folder"）误判成目录穿越，
                    // 于是悄悄退回绝对路径。改成只在首段真的是 .. 时才放弃。
                    if (relative.Length > 0 && !StartsWithParentSegment(relative))
                        path = relative;
                }

                builder.AppendLine(path);
            }

            return builder.ToString();
        }

        /// <summary>
        /// 只在标题与歌手确实分开存在时写扩展行；旧版本不认这行也能从 <c>#EXTINF</c>
        /// 读出原来的组合显示文字。JSON 字符串会把引号、反斜杠与换行安全地包在一行里。
        /// </summary>
        private static void AppendMetadata(StringBuilder builder, PlaylistItem item)
        {
            var title = NormalizeMetadataText(item.Title, MaximumMetadataTitleLength);
            var artist = NormalizeMetadataText(item.Artist, MaximumMetadataArtistLength);

            if (title.Length == 0 || artist.Length == 0) return;

            var json = JsonSerializer.Serialize(new { title, artist }, MetadataJsonOptions);
            builder.AppendLine(MetadataPrefix + json);
        }

        /// <summary>
        /// 读取 m3u/m3u8 文件里的<b>全部</b>条目（相对路径已解析为绝对路径），
        /// <b>不检查文件是否还在</b>。
        /// <para>
        /// <see cref="Load"/> 会把"已经不存在的文件"直接丢掉。这对"打开别人的歌单"没问题，
        /// 但对<b>自己存的歌单</b>不行：丢了几首必须让用户知道（歌单库据此报"有 2 项文件不在了"）。
        /// </para>
        /// </summary>
        public static List<string> ReadPaths(string filePath) =>
            ReadEntries(filePath).Select(entry => entry.Path).ToList();

        /// <summary>
        /// 读全部条目，保留 <c>#EXTINF</c> 里的标题（1.41.0）与可选的独立歌手（1.54.0）。
        /// 相对路径已解析为绝对路径，但不检查文件是否还在。
        /// </summary>
        internal static List<Entry> ReadEntries(string filePath)
        {
            var result = new List<Entry>();
            if (string.IsNullOrWhiteSpace(filePath)) return result;
            if (!File.Exists(filePath)) return result;

            var folder = Path.GetDirectoryName(Path.GetFullPath(filePath)) ?? string.Empty;
            string[] lines;
            try
            {
                lines = File.ReadAllLines(filePath);
            }
            catch (IOException)
            {
                return result;
            }
            catch (UnauthorizedAccessException)
            {
                return result;
            }

            string? pendingTitle = null;
            string? pendingArtist = null;
            var metadataSeen = false;

            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;

                if (line.StartsWith("#", StringComparison.Ordinal))
                {
                    if (line.StartsWith("#EXTINF", StringComparison.OrdinalIgnoreCase))
                    {
                        pendingTitle = ParseTitle(line);
                        pendingArtist = null;
                        metadataSeen = false;
                    }
                    else if (!metadataSeen &&
                             pendingTitle != null &&
                             line.StartsWith(MetadataPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        metadataSeen = true;

                        if (TryReadMetadata(line, out var title, out var artist))
                        {
                            pendingTitle = title;
                            pendingArtist = artist;
                        }
                    }

                    continue;
                }

                if (MediaFormats.IsLocationUri(line))
                {
                    result.Add(new Entry(line, pendingTitle, pendingArtist));
                    pendingTitle = null;
                    pendingArtist = null;
                    metadataSeen = false;
                    continue;
                }

                var path = line;

                try
                {
                    if (!Path.IsPathRooted(path) && !string.IsNullOrEmpty(folder))
                        path = Path.GetFullPath(Path.Combine(folder, path));
                }
                catch (Exception)
                {
                    // 非法字符、超长路径等等：这一行解析不出来就跳过，
                    // 不要让整个歌单因为一行坏数据全部读不出来。
                    pendingTitle = null;
                    pendingArtist = null;
                    metadataSeen = false;
                    continue;
                }

                result.Add(new Entry(path, pendingTitle, pendingArtist));
                pendingTitle = null;
                pendingArtist = null;
                metadataSeen = false;
            }

            return result;
        }

        /// <summary>读条目并丢掉现在打不开的路径（本地文件不存在 / 网络位置不确定也保留）。</summary>
        internal static List<Entry> LoadEntries(string filePath) =>
            ReadEntries(filePath).Where(entry => MediaFormats.IsOpenable(entry.Path)).ToList();

        /// <summary>读取 m3u/m3u8 文件，返回其中<b>现在还能打开</b>的媒体路径（相对路径已解析为绝对路径）。</summary>
        public static List<string> Load(string filePath) =>
            ReadPaths(filePath).Where(MediaFormats.IsOpenable).ToList();

        /// <summary>从 <c>#EXTINF:时长,标题</c> 里取标题；只按第一个逗号分。</summary>
        private static string? ParseTitle(string line)
        {
            var comma = line.IndexOf(',');

            if (comma < 0 || comma + 1 >= line.Length) return null;

            var title = line.Substring(comma + 1).Trim();

            return title.Length == 0 ? null : title;
        }

        /// <summary>
        /// 解析本程序写的单行 JSON。只接受对象里的字符串 title / artist；未知字段忽略，
        /// 缺标题、类型不对、超长或坏 JSON 都返回 false，调用方继续用 <c>#EXTINF</c> 标题。
        /// </summary>
        private static bool TryReadMetadata(string line, out string? title, out string? artist)
        {
            title = null;
            artist = null;

            if (line.Length > MaximumMetadataLineLength) return false;

            var payload = line.Substring(MetadataPrefix.Length).Trim();
            if (payload.Length == 0 || payload[0] != '{') return false;

            try
            {
                using var document = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 4 });
                var root = document.RootElement;

                if (root.ValueKind != JsonValueKind.Object ||
                    !root.TryGetProperty("title", out var titleElement) ||
                    titleElement.ValueKind != JsonValueKind.String)
                    return false;

                var rawArtist = string.Empty;

                if (root.TryGetProperty("artist", out var artistElement))
                {
                    if (artistElement.ValueKind != JsonValueKind.String) return false;
                    rawArtist = artistElement.GetString() ?? string.Empty;
                }

                var cleanTitle = NormalizeMetadataText(
                    titleElement.GetString(), MaximumMetadataTitleLength);

                if (cleanTitle.Length == 0) return false;

                title = cleanTitle;
                artist = NormalizeMetadataText(rawArtist, MaximumMetadataArtistLength);
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }

        /// <summary>把元数据规整成单行显示文本，长度口径与会话快照一致。</summary>
        private static string NormalizeMetadataText(string? text, int maximumLength)
        {
            var source = (text ?? string.Empty).Trim();
            if (source.Length == 0) return string.Empty;

            var builder = new StringBuilder(source.Length);

            foreach (var character in source)
                builder.Append(char.IsControl(character) ? ' ' : character);

            var value = builder.ToString().Trim();
            if (value.Length > maximumLength) value = value[..maximumLength].TrimEnd();

            return value;
        }

        /// <summary>相对路径的第一段是不是 <c>..</c>（真正的目录穿越）。</summary>
        private static bool StartsWithParentSegment(string relativePath)
        {
            var firstSeparator = relativePath.IndexOfAny(new[] { '\\', '/' });

            var firstSegment = firstSeparator < 0
                ? relativePath
                : relativePath.Substring(0, firstSeparator);

            return firstSegment == "..";
        }
    }
}

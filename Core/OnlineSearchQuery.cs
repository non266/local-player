using System;
using System.Linq;

namespace 播放器.Core
{
    /// <summary>
    /// 在线歌词手动搜索用的查询（1.40.0）。
    /// <para>
    /// 只用于这一次请求：不写缓存、不写设置、不写查询历史；也不改当前文件的标签。
    /// 曲名 / 歌手 / 专辑至少填一项。
    /// </para>
    /// </summary>
    public sealed class OnlineSearchQuery
    {
        /// <summary>单个字段的最大长度。</summary>
        public const int MaximumLength = 200;

        private OnlineSearchQuery(string? title, string? album, string? artist)
        {
            Title = title;
            Album = album;
            Artist = artist;
        }

        public string? Title { get; }

        public string? Album { get; }

        public string? Artist { get; }

        /// <summary>至少有一项非空。</summary>
        public bool IsUsable =>
            !string.IsNullOrWhiteSpace(Title) ||
            !string.IsNullOrWhiteSpace(Album) ||
            !string.IsNullOrWhiteSpace(Artist);

        /// <summary>给状态栏 / 候选窗口看的简短说明，例如 <c>海阔天空 / Beyond</c>。</summary>
        public string Describe
        {
            get
            {
                var parts = new[] { Title, Album, Artist }
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Select(value => value!.Trim())
                    .ToList();

                return parts.Count == 0 ? "未填写" : string.Join(" / ", parts);
            }
        }

        /// <summary>严格校验并归一化；对话框与主窗体都走这里。</summary>
        public static bool TryCreate(
            string? title, string? album, string? artist,
            out OnlineSearchQuery? query, out string error)
        {
            query = null;
            error = string.Empty;

            if (!TryClean(title, out var cleanTitle, out error) ||
                !TryClean(album, out var cleanAlbum, out error) ||
                !TryClean(artist, out var cleanArtist, out error))
            {
                return false;
            }

            if (cleanTitle == null && cleanAlbum == null && cleanArtist == null)
            {
                error = "曲名、歌手、专辑至少要填一项。";
                return false;
            }

            query = new OnlineSearchQuery(cleanTitle, cleanAlbum, cleanArtist);
            return true;
        }

        /// <summary>
        /// 用当前标签做默认查询；曲名为空时回退到文件名 stem。
        /// 这里不报错：超长 / 控制字符会被清掉或截断，保证对话框能打开。
        /// </summary>
        public static OnlineSearchQuery FromTags(
            string? title, string? album, string? artist, string? fallbackTitle)
        {
            var cleanTitle = DefaultClean(title);

            if (cleanTitle == null) cleanTitle = DefaultClean(fallbackTitle);

            return new OnlineSearchQuery(
                cleanTitle,
                DefaultClean(album),
                DefaultClean(artist));
        }

        private static bool TryClean(
            string? raw, out string? clean, out string error)
        {
            clean = null;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(raw)) return true;

            var text = raw.Trim();

            if (text.Length > MaximumLength)
            {
                error = $"曲名、歌手、专辑每项最多 {MaximumLength} 个字符。";
                return false;
            }

            if (text.Any(char.IsControl))
            {
                error = "查询里不能有控制字符。";
                return false;
            }

            clean = text;
            return true;
        }

        private static string? DefaultClean(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            var text = raw.Trim();

            if (text.Length > MaximumLength) text = text.Substring(0, MaximumLength);

            if (text.Any(char.IsControl))
            {
                text = new string(text.Where(ch => !char.IsControl(ch)).ToArray());
            }

            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }
    }
}

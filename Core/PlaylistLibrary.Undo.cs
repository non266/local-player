using System;
using System.IO;

namespace 播放器.Core
{
    /// <summary>
    /// 一份被删除的歌单（1.34.0 的「撤销删除」用）。
    /// <para>
    /// 歌单库删除的是磁盘上的 m3u8：只记名字 + 条目数不够，撤销必须把**原文一个字不改**地放回去。
    /// 所以这里保存原始字节与最后修改时间；对象只活在本次窗口 / 会话里，不落盘。
    /// </para>
    /// </summary>
    public sealed class DeletedPlaylist
    {
        internal DeletedPlaylist(string name, string extension, byte[] contents, DateTime lastWriteTimeUtc)
        {
            Name = name;
            Extension = string.IsNullOrWhiteSpace(extension) ? ".m3u8" : extension;
            Contents = contents ?? Array.Empty<byte>();
            LastWriteTimeUtc = lastWriteTimeUtc;
        }

        /// <summary>歌单名（不含扩展名）。</summary>
        public string Name { get; }

        /// <summary>原文件的扩展名（保持 .m3u / .m3u8）。</summary>
        public string Extension { get; }

        /// <summary>删除前的原始字节。</summary>
        public byte[] Contents { get; }

        /// <summary>删除前的最后修改时间（UTC）；恢复时尽力写回。</summary>
        public DateTime LastWriteTimeUtc { get; }
    }

    public static partial class PlaylistLibrary
    {
        /// <summary>
        /// 删除歌单，并把「删除前长什么样」交给调用方（1.34.0）。
        /// <para>
        /// 先完整读出来再删：读不出来就**不删**——删了却无法撤销，比拒绝删除更糟。
        /// 删除成功后 <paramref name="deleted"/> 才非空；失败时给出原因。
        /// </para>
        /// </summary>
        public static bool DeleteCaptured(
            string name, out DeletedPlaylist? deleted, out string error)
        {
            deleted = null;
            error = string.Empty;

            var path = ResolvePath(name);
            if (path == null)
            {
                error = $"找不到歌单「{name}」。";
                return false;
            }

            byte[] contents;
            DateTime modified;

            try
            {
                contents = File.ReadAllBytes(path);
                modified = File.GetLastWriteTimeUtc(path);
            }
            catch (Exception ex)
            {
                error = "读取失败，未删除：" + ex.Message;
                return false;
            }

            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                error = "删除失败：" + ex.Message;
                return false;
            }

            CountCache.Remove(path);
            Invalidate();

            deleted = new DeletedPlaylist(
                Path.GetFileNameWithoutExtension(path),
                Path.GetExtension(path),
                contents,
                modified);

            return true;
        }

        /// <summary>
        /// 把一份被删除的歌单放回去（1.34.0）。
        /// <para>
        /// **绝不覆盖同名文件**：用户可能在删除后又新建 / 导入了一份同名歌单，那种时候只能
        /// 明确失败并说明，不能拿旧内容把新的盖掉。写入走 <see cref="SafeFile.WriteAllBytes"/>，
        /// 不会留下半截文件；最后修改时间是尽力恢复，失败不影响内容。
        /// </para>
        /// </summary>
        public static bool Restore(DeletedPlaylist deleted, out string name, out string error)
        {
            if (deleted == null) throw new ArgumentNullException(nameof(deleted));

            name = string.Empty;
            error = string.Empty;

            if (!TryNormalizeName(deleted.Name, out var clean, out error)) return false;

            if (ResolvePath(clean) != null)
            {
                error = $"已经有一个叫「{clean}」的歌单了，撤销删除会覆盖它，已取消。";
                return false;
            }

            var extension = NormalizeExtension(deleted.Extension);
            var destination = Path.Combine(EnsureDirectory(), clean + extension);

            if (File.Exists(destination))
            {
                error = $"文件「{Path.GetFileName(destination)}」已经存在，撤销删除会覆盖它，已取消。";
                return false;
            }

            try
            {
                SafeFile.WriteAllBytes(destination, deleted.Contents);
            }
            catch (Exception ex)
            {
                error = "恢复失败：" + ex.Message;
                return false;
            }

            try
            {
                if (deleted.LastWriteTimeUtc > DateTime.MinValue)
                    File.SetLastWriteTimeUtc(destination, deleted.LastWriteTimeUtc);
            }
            catch (Exception ex)
            {
                // 时间只是显示用的，内容已经回来了；不改返回值。
                AppLog.Swallowed("恢复歌单最后修改时间失败（内容已恢复）", ex);
            }

            CountCache.Remove(destination);
            Invalidate();

            name = clean;
            return true;
        }

        private static string NormalizeExtension(string? extension)
        {
            var value = (extension ?? string.Empty).Trim();

            if (string.Equals(value, ".m3u", StringComparison.OrdinalIgnoreCase)) return ".m3u";
            if (string.Equals(value, ".m3u8", StringComparison.OrdinalIgnoreCase)) return ".m3u8";

            return ".m3u8";
        }
    }
}

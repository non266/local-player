using System;

namespace 播放器.Core
{
    public static partial class PlaylistLibrary
    {
        /// <summary>
        /// 删除歌单，并把「删除前长什么样」交给调用方（1.34.0；1.35.0 起落盘到回收站）。
        /// <para>
        /// 先完整读出来再删：读不出来就**不删**；回收站写不进去也不删。
        /// 删除成功后 <paramref name="deleted"/> 才非空；失败时给出原因。
        /// </para>
        /// </summary>
        public static bool DeleteCaptured(
            string name, out DeletedPlaylist? deleted, out string error) =>
            PlaylistRecycleBin.Capture(name, out deleted, out error);

        /// <summary>
        /// 把一份被删除的歌单放回去（1.34.0；1.35.0 起从回收站记录恢复）。
        /// <para>
        /// **绝不覆盖同名文件**：用户可能在删除后又新建 / 导入了一份同名歌单，那种时候只能
        /// 明确失败并说明，不能拿旧内容把新的盖掉。写入走 <see cref="SafeFile.WriteAllBytes"/>，
        /// 不会留下半截文件；最后修改时间是尽力恢复，失败不影响内容。
        /// </para>
        /// </summary>
        public static bool Restore(DeletedPlaylist deleted, out string name, out string error) =>
            PlaylistRecycleBin.Restore(deleted, out name, out error);

        /// <summary>把扩展名收成回收站认的两种（其余按 .m3u8）。</summary>
        internal static string NormalizeExtension(string? extension) =>
            DeletedPlaylist.NormalizeExtension(extension);
    }
}

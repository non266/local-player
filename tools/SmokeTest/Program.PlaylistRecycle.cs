// 歌单回收站（1.35.0）：持久化、重启模拟、同名冲突、损坏记录、30 天 / 100 条、窗口恢复。
//
// 冒烟的数据目录是临时目录，所以这里可以放心清空回收站；每个用例仍用独立名字，
// 不依赖前面步骤留下的记录。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckPlaylistRecycleBin(List<string> media)
        {
            return CheckRecycleBinCore(media)
                   && CheckRecycleBinLimits(media)
                   && CheckRecycleBinDialog(media)
                   && CheckRecycleBinMainMenu(media);
        }

        /// <summary>删除 → 重建列表 → 恢复；同名冲突与损坏记录。</summary>
        private static bool CheckRecycleBinCore(List<string> media)
        {
            const string name = "回收站 Core";

            PlaylistRecycleBin.PurgeAll(out _);
            PlaylistLibrary.Delete(name, out _);
            PlaylistLibrary.Save(name, media.Take(2).Select(path => new PlaylistItem(path)).ToList());

            var path = PlaylistLibrary.ResolvePath(name) ?? string.Empty;
            if (path.Length == 0) return RecycleFail("Core：保存之后找不到歌单");

            var before = File.ReadAllBytes(path);

            if (!PlaylistLibrary.DeleteCaptured(name, out var deleted, out var error) || deleted == null)
                return RecycleFail("Core：DeleteCaptured 失败（" + error + "）");

            if (File.Exists(path)) return RecycleFail("Core：删除之后原歌单还在");
            if (deleted.ItemCount != 2) return RecycleFail($"Core：条目数不对（{deleted.ItemCount}，期望 2）");

            var listed = PlaylistRecycleBin.List()
                .FirstOrDefault(record => string.Equals(record.Name, name, StringComparison.CurrentCultureIgnoreCase));

            if (listed == null) return RecycleFail("Core：删除之后回收站里没有这条记录");
            if (listed.Size != before.LongLength)
                return RecycleFail($"Core：记录大小不对（{listed.Size}，期望 {before.LongLength}）");

            // 重新读一遍就是“关掉程序再打开”的持久化路径：不依赖进程内快照。
            var reloaded = PlaylistRecycleBin.List()
                .First(record => string.Equals(record.Id, listed.Id, StringComparison.Ordinal));

            if (!PlaylistLibrary.Restore(reloaded, out var restoredName, out error) || restoredName != name)
                return RecycleFail("Core：从回收站恢复失败（" + error + "）");

            if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(before))
                return RecycleFail("Core：恢复后的字节与删除前不一致");

            if (PlaylistRecycleBin.List().Any(record => record.Id == listed.Id))
                return RecycleFail("Core：恢复之后回收记录没有被删掉");

            // 同名冲突：删除后新建同名，恢复必须失败且不能覆盖新内容。
            if (!PlaylistLibrary.DeleteCaptured(name, out var conflictRecord, out error) || conflictRecord == null)
                return RecycleFail("Core：第二次删除失败（" + error + "）");

            PlaylistLibrary.Save(name, new List<PlaylistItem>());
            var recreated = PlaylistLibrary.ResolvePath(name) ?? string.Empty;
            var recreatedBytes = File.ReadAllBytes(recreated);

            if (PlaylistLibrary.Restore(conflictRecord, out _, out var conflictError)
                || conflictError.Length == 0)
            {
                return RecycleFail("Core：同名已存在时恢复没有拒绝");
            }

            if (!File.ReadAllBytes(recreated).SequenceEqual(recreatedBytes))
                return RecycleFail("Core：恢复失败时把同名歌单覆盖了");

            if (!PlaylistRecycleBin.List().Any(record => record.Id == conflictRecord.Id))
                return RecycleFail("Core：恢复失败的那条记录不该消失");

            // 损坏 meta：列出时跳过，不抛异常。
            var corruptDirectory = Path.Combine(
                PlaylistRecycleBin.RootDirectory, "corrupt-record-1");

            Directory.CreateDirectory(corruptDirectory);
            File.WriteAllText(Path.Combine(corruptDirectory, "meta.json"), "{ 这不是 json");
            File.WriteAllText(Path.Combine(corruptDirectory, "playlist.m3u8"), "#EXTM3U\n");

            if (PlaylistRecycleBin.List().Any(record => record.Id == "corrupt-record-1"))
                return RecycleFail("Core：损坏的 meta 被当成有效记录列出来了");

            // 路径穿越：目录名不允许带分隔符；Restore 直接拒绝。
            var evil = new DeletedPlaylist(
                "..\\outside", "evil", ".m3u8", 0, 0, DateTime.UtcNow, DateTime.UtcNow);

            if (PlaylistRecycleBin.Restore(evil, out _, out _))
                return RecycleFail("Core：路径穿越的记录竟然恢复成功了");

            PlaylistRecycleBin.PurgeAll(out _);
            PlaylistLibrary.Delete(name, out _);

            Log(17, "歌单回收站 Core 正常：删除落盘、重建列表仍能恢复、字节一致、同名不覆盖、"
                    + "损坏 meta 跳过、路径穿越被拒");
            return true;
        }

        /// <summary>30 天与条数上限；写入失败时删源必须被拒。</summary>
        private static bool CheckRecycleBinLimits(List<string> media)
        {
            PlaylistRecycleBin.PurgeAll(out _);

            var now = DateTime.UtcNow;
            var oldName = "回收站 过期";
            var recentName = "回收站 未过期";

            if (!SaveAndCaptureAt(oldName, media.Take(1).ToList(), now - TimeSpan.FromDays(31), out _))
                return RecycleFail("上限：无法创建过期记录");
            if (!SaveAndCaptureAt(recentName, media.Take(1).ToList(), now, out _))
                return RecycleFail("上限：无法创建新记录");

            var pruned = PlaylistRecycleBin.Prune(now, 30, 100);

            if (pruned.Expired != 1)
                return RecycleFail($"上限：31 天记录没有清掉（过期 {pruned.Expired}，期望 1）");

            var remaining = PlaylistRecycleBin.List();
            if (remaining.Count != 1 || remaining[0].Name != recentName)
                return RecycleFail($"上限：清理过期记录之后剩下 {remaining.Count} 条，期望只留新记录");

            // 用更小的上限验“超额删最旧”：建 3 条，只留 2 条。
            var limitedNames = new[] { "回收站 上限 1", "回收站 上限 2", "回收站 上限 3" };

            for (var i = 0; i < limitedNames.Length; i++)
            {
                if (!SaveAndCaptureAt(
                        limitedNames[i], media.Take(1).ToList(), now.AddSeconds(i), out _))
                {
                    return RecycleFail("上限：无法创建第 " + (i + 1) + " 条记录");
                }
            }

            var overflow = PlaylistRecycleBin.Prune(now.AddMinutes(1), 30, 2);

            if (overflow.Overflow != 2)
                return RecycleFail($"上限：3 条只留 2 条时删了 {overflow.Overflow} 条，期望 2（含前面那条新记录）");

            // 写入失败：把回收站根路径做成文件，Capture 必须拒绝且源还在。
            PlaylistRecycleBin.PurgeAll(out _);
            var blockedName = "回收站 写入失败";

            PlaylistLibrary.Delete(blockedName, out _);
            PlaylistLibrary.Save(blockedName, media.Take(1).Select(p => new PlaylistItem(p)).ToList());

            var root = PlaylistRecycleBin.RootDirectory;
            TryDeleteDirectory(root);
            File.WriteAllText(root, "blocked");

            try
            {
                var deleted = PlaylistLibrary.DeleteCaptured(blockedName, out _, out var error);

                if (deleted || error.Length == 0)
                    return RecycleFail("上限：回收站写不进去时删除没有被拒绝");

                if (!PlaylistLibrary.Exists(blockedName))
                    return RecycleFail("上限：回收站写不进去时源歌单被删掉了");
            }
            finally
            {
                File.Delete(root);
                PlaylistRecycleBin.PurgeAll(out _);
                PlaylistLibrary.Delete(blockedName, out _);
                PlaylistLibrary.Delete(oldName, out _);
                PlaylistLibrary.Delete(recentName, out _);
            }

            Log(17, "歌单回收站上限正常：31 天自动清理、超额删最旧、写不进回收站时拒绝删除");
            return true;
        }

        private static bool SaveAndCaptureAt(
            string name, List<string> media, DateTime deletedAtUtc, out DeletedPlaylist? deleted)
        {
            PlaylistLibrary.Delete(name, out _);
            PlaylistLibrary.Save(name, media.Select(path => new PlaylistItem(path)).ToList());

            return PlaylistRecycleBin.Capture(name, deletedAtUtc, out deleted, out _);
        }

        /// <summary>窗口：列表、恢复、冲突、清空；不打开主窗体。</summary>
        private static bool CheckRecycleBinDialog(List<string> media)
        {
            PlaylistRecycleBin.PurgeAll(out _);

            const string firstName = "回收站 窗口 A";
            const string secondName = "回收站 窗口 B";

            PlaylistLibrary.Delete(firstName, out _);
            PlaylistLibrary.Delete(secondName, out _);
            PlaylistLibrary.Save(firstName, media.Take(2).Select(p => new PlaylistItem(p)).ToList());
            PlaylistLibrary.Save(secondName, media.Take(1).Select(p => new PlaylistItem(p)).ToList());

            var firstPath = PlaylistLibrary.ResolvePath(firstName) ?? string.Empty;
            var secondPath = PlaylistLibrary.ResolvePath(secondName) ?? string.Empty;
            var firstBytes = File.ReadAllBytes(firstPath);

            PlaylistLibrary.DeleteCaptured(firstName, out _, out _);
            PlaylistLibrary.DeleteCaptured(secondName, out _, out _);

            using var dialog = new PlaylistRecycleDialog();

            try
            {
                dialog.Show();
                PumpMessages(200);

                if (dialog.RecordsForTest.Count != 2)
                    return RecycleFail($"窗口：记录数不对（{dialog.RecordsForTest.Count}，期望 2）");

                if (!dialog.DetailTextForTest.Contains("回收", StringComparison.Ordinal)
                    && dialog.DetailTextForTest.Length == 0)
                {
                    return RecycleFail("窗口：没有说明文字");
                }

                dialog.SelectForTest(firstName);

                if (dialog.RestoreSelectedForTest() != 1)
                    return RecycleFail("窗口：恢复选中没有恢复 1 条");

                if (!File.Exists(firstPath) || !File.ReadAllBytes(firstPath).SequenceEqual(firstBytes))
                    return RecycleFail("窗口：恢复后的文件字节不对");

                if (dialog.RecordsForTest.Count != 1)
                    return RecycleFail($"窗口：恢复后记录数不对（{dialog.RecordsForTest.Count}，期望 1）");

                // 再删一次 A，重建同名，恢复必须失败且不覆盖。
                PlaylistLibrary.DeleteCaptured(firstName, out _, out _);
                PlaylistLibrary.Save(firstName, new List<PlaylistItem>());
                var recreated = PlaylistLibrary.ResolvePath(firstName) ?? string.Empty;
                var recreatedBytes = File.ReadAllBytes(recreated);
                dialog.SelectForTest(firstName);

                if (dialog.RestoreSelectedForTest() != 0)
                    return RecycleFail("窗口：同名冲突时恢复竟然成功了");

                if (!File.ReadAllBytes(recreated).SequenceEqual(recreatedBytes))
                    return RecycleFail("窗口：冲突时覆盖了同名歌单");

                if (dialog.PurgeAllForTest() == 0)
                    return RecycleFail("窗口：清空回收站没有删掉记录");

                if (dialog.RecordsForTest.Count != 0)
                    return RecycleFail("窗口：清空之后列表里还有记录");

                Log(17, "歌单回收站窗口正常：列出记录、恢复字节一致、同名冲突不覆盖、清空生效");
                return true;
            }
            catch (Exception ex)
            {
                return RecycleFail("窗口检查异常：" + ex.Message);
            }
            finally
            {
                dialog.Close();
                PlaylistRecycleBin.PurgeAll(out _);
                PlaylistLibrary.Delete(firstName, out _);
                PlaylistLibrary.Delete(secondName, out _);
            }
        }

        /// <summary>主菜单里始终有入口；删除后写数量。</summary>
        private static bool CheckRecycleBinMainMenu(List<string> media)
        {
            const string name = "回收站 主菜单";

            PlaylistRecycleBin.PurgeAll(out _);
            PlaylistLibrary.Delete(name, out _);
            PlaylistLibrary.Save(name, media.Take(1).Select(p => new PlaylistItem(p)).ToList());

            using var form = new 播放器.MainForm(Array.Empty<string>());
            form.Show();
            PumpMessages(250);

            try
            {
                if (!form.DeletePlaylistForTest(name)) return RecycleFail("主菜单：删除歌单失败");

                if (form.MenuFilePlaylists is not { } menu)
                    return RecycleFail("主菜单：找不到「播放列表」菜单");

                form.RebuildPlaylistLibraryMenu(menu.DropDownItems);

                var recycle = menu.DropDownItems.OfType<ToolStripMenuItem>()
                    .FirstOrDefault(item => item.Name == "menuPlaylistRecycleBin");

                if (recycle == null || !recycle.Text.Contains("歌单回收站", StringComparison.Ordinal)
                    || !recycle.Text.Contains("1", StringComparison.Ordinal))
                {
                    return RecycleFail("主菜单：没有「歌单回收站（1）」入口（现在「"
                                       + (recycle?.Text ?? "（没有）") + "」）");
                }

                PlaylistRecycleBin.PurgeAll(out _);

                form.RebuildPlaylistLibraryMenu(menu.DropDownItems);
                recycle = menu.DropDownItems.OfType<ToolStripMenuItem>()
                    .FirstOrDefault(item => item.Name == "menuPlaylistRecycleBin");

                if (recycle == null || !recycle.Text.Contains("空", StringComparison.Ordinal))
                    return RecycleFail("主菜单：清空之后入口没有写「空」");

                Log(17, "歌单回收站主菜单正常：入口常驻、删除后写数量、清空后写「空」");
                return true;
            }
            catch (Exception ex)
            {
                return RecycleFail("主菜单检查异常：" + ex.Message);
            }
            finally
            {
                form.Close();
                PumpMessages(150);
                PlaylistRecycleBin.PurgeAll(out _);
                PlaylistLibrary.Delete(name, out _);
            }
        }

        private static bool RecycleFail(string message)
        {
            Log(17, message);
            return false;
        }
    }
}

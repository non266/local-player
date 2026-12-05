using System.Text;
using 播放器.Core;
using 播放器.Ui;

// 检查点 17 的新一段（1.38.0）：歌单覆盖保存前的历史版本。
//
// 判据全部落在磁盘字节上：留的是不是"覆盖前的那一份"、恢复后是不是逐字节回去、
// 20 版 / 90 天有没有真的清、历史写不进去时有没有拒绝覆盖。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckPlaylistHistory(List<string> media)
        {
            if (!CheckPlaylistHistoryCore(media)) return false;
            if (!CheckPlaylistHistoryDialog(media)) return false;
            if (!CheckPlaylistHistoryMainForm(media)) return false;

            return true;
        }

        private static List<PlaylistItem> HistoryItems(IEnumerable<string> paths) =>
            paths.Select(path => new PlaylistItem(path)).ToList();

        private static byte[] ReadPlaylistBytes(string name)
        {
            var path = PlaylistLibrary.ResolvePath(name);
            return path == null ? Array.Empty<byte>() : File.ReadAllBytes(path);
        }

        private static bool CheckPlaylistHistoryCore(List<string> media)
        {
            const string name = "历史核心";

            try
            {
                PlaylistVersionStore.Reset(name);

                var first = HistoryItems(media.Take(2));
                PlaylistLibrary.Save(name, first);

                var firstBytes = ReadPlaylistBytes(name);

                if (PlaylistVersionStore.Count(name) != 0)
                {
                    Log(17, "歌单历史：新建歌单第一次保存就产生了历史版本");
                    return false;
                }

                var second = HistoryItems(media.Take(3));
                PlaylistLibrary.Save(name, second);

                var versions = PlaylistVersionStore.List(name);

                if (versions.Count != 1)
                {
                    Log(17, $"歌单历史：覆盖一次之后应有 1 个旧版，实际 {versions.Count} 个");
                    return false;
                }

                var old = versions[0];

                if (!File.ReadAllBytes(old.FilePath).SequenceEqual(firstBytes))
                {
                    Log(17, "歌单历史：留档的不是覆盖前的原始字节");
                    return false;
                }

                if (old.ItemCount != 2)
                {
                    Log(17, $"歌单历史：旧版条目数不对（{old.ItemCount}，期望 2）");
                    return false;
                }

                // 同一份内容连续保存两次：只在第一次留一版，第二次不重复。
                PlaylistLibrary.Save(name, second);
                PlaylistLibrary.Save(name, second);

                if (PlaylistVersionStore.Count(name) != 2)
                {
                    Log(17, $"歌单历史：重复保存相同内容堆出了版本（现在 {PlaylistVersionStore.Count(name)} 版，期望 2）");
                    return false;
                }

                // 再写一版当前内容不在历史里的（C）：恢复 A 时必须先把 C 留档，
                // 否则“恢复本身可回退”这条判据是假的。
                PlaylistLibrary.Save(name, HistoryItems(media.Take(4)));
                var currentBeforeRestore = ReadPlaylistBytes(name);

                if (!PlaylistVersionStore.Restore(name, old.FilePath, out var error))
                {
                    Log(17, "歌单历史：恢复旧版失败（" + error + "）");
                    return false;
                }

                if (!ReadPlaylistBytes(name).SequenceEqual(firstBytes))
                {
                    Log(17, "歌单历史：恢复后的歌单不是选中的那一版");
                    return false;
                }

                var historyAfterRestore = PlaylistVersionStore.List(name);

                if (historyAfterRestore.Count < 2 ||
                    !historyAfterRestore.Any(version =>
                        File.ReadAllBytes(version.FilePath).SequenceEqual(currentBeforeRestore)))
                {
                    Log(17, "歌单历史：恢复前当前版没有被留档，恢复本身退不回去");
                    return false;
                }

                if (currentBeforeRestore.SequenceEqual(ReadPlaylistBytes(name)))
                {
                    Log(17, "歌单历史：恢复之后磁盘歌单没有变化");
                    return false;
                }

                // 恢复目标坏掉：拒绝并保持当前文件不动。
                var current = ReadPlaylistBytes(name);
                var bad = Path.Combine(PlaylistVersionStore.RootDirectory, name, "bad.snapshot");
                Directory.CreateDirectory(Path.GetDirectoryName(bad)!);
                File.WriteAllText(bad, "不是歌单");

                if (PlaylistVersionStore.Restore(name, bad, out _) ||
                    !ReadPlaylistBytes(name).SequenceEqual(current))
                {
                    Log(17, "歌单历史：坏掉的历史版本被恢复，或者把当前歌单改坏了");
                    return false;
                }

                File.Delete(bad);
            }
            finally
            {
                PlaylistVersionStore.Reset(name);
                PlaylistLibrary.Delete(name, out _);
            }

            return CheckPlaylistHistoryRetention(media) && CheckPlaylistHistoryRenameAndReset(media);
        }

        private static bool CheckPlaylistHistoryRetention(List<string> media)
        {
            const string capName = "历史上限";
            const string oldName = "历史过期";

            try
            {
                PlaylistVersionStore.Reset(capName);

                for (var index = 0; index < 26; index++)
                {
                    PlaylistLibrary.Save(capName, HistoryItems(new[]
                    {
                        Path.Combine(AppContext.BaseDirectory, $"history-limit-{index}.mp3")
                    }));
                }

                if (PlaylistVersionStore.Count(capName) != 20)
                {
                    Log(17, $"歌单历史：20 版上限失效（现在 {PlaylistVersionStore.Count(capName)} 版）");
                    return false;
                }

                PlaylistVersionStore.Reset(oldName);
                PlaylistLibrary.Save(oldName, HistoryItems(media.Take(1)));

                var oldPath = PlaylistLibrary.ResolvePath(oldName)!;
                File.WriteAllBytes(oldPath, Encoding.UTF8.GetBytes("#EXTM3U\r\nD:\\old.mp3\r\n"));
                PlaylistVersionStore.CaptureBeforeOverwrite(oldPath, DateTime.UtcNow.AddDays(-100));

                if (PlaylistVersionStore.List(oldName).Count != 0)
                {
                    Log(17, "歌单历史：超过 90 天的旧版没有清掉");
                    return false;
                }
            }
            finally
            {
                PlaylistVersionStore.Reset(capName);
                PlaylistVersionStore.Reset(oldName);
                PlaylistLibrary.Delete(capName, out _);
                PlaylistLibrary.Delete(oldName, out _);
            }

            return true;
        }

        private static bool CheckPlaylistHistoryRenameAndReset(List<string> media)
        {
            const string renameName = "历史改名";
            const string renamed = "历史改名之后";
            const string resetName = "历史同名重置";
            const string blockedName = "历史写不进去";

            try
            {
                PlaylistVersionStore.Reset(renameName);
                PlaylistVersionStore.Reset(renamed);
                PlaylistVersionStore.Reset(resetName);
                PlaylistVersionStore.Reset(blockedName);

                PlaylistLibrary.Save(renameName, HistoryItems(media.Take(2)));
                PlaylistLibrary.Save(renameName, HistoryItems(media.Take(3)));

                if (PlaylistVersionStore.Count(renameName) != 1)
                {
                    Log(17, "歌单历史：改名测试的前置版本没有留出来");
                    return false;
                }

                if (!PlaylistLibrary.Rename(renameName, renamed, out var actual, out var renameError) ||
                    !string.Equals(actual, renamed, StringComparison.CurrentCulture))
                {
                    Log(17, "歌单历史：改名失败（" + renameError + "）");
                    return false;
                }

                if (PlaylistVersionStore.Count(renameName) != 0 || PlaylistVersionStore.Count(renamed) != 1)
                {
                    Log(17, "歌单历史：改名之后历史目录没有跟着走");
                    return false;
                }

                PlaylistLibrary.Save(resetName, HistoryItems(media.Take(2)));
                PlaylistLibrary.Save(resetName, HistoryItems(media.Take(3)));
                PlaylistLibrary.Delete(resetName, out _);
                PlaylistLibrary.Create(resetName);

                if (PlaylistVersionStore.Count(resetName) != 0)
                {
                    Log(17, "歌单历史：删除后同名新建仍然看到了旧谱系");
                    return false;
                }

                // 历史写不进去：保存必须失败，原文件一个字节不改。
                PlaylistLibrary.Save(blockedName, HistoryItems(media.Take(2)));
                var blockedPath = PlaylistLibrary.ResolvePath(blockedName)!;
                var before = File.ReadAllBytes(blockedPath);

                var blocker = Path.Combine(AppContext.BaseDirectory, "smoke-history-blocker");
                TryDeleteFile(blocker);
                File.WriteAllText(blocker, "这不是目录");
                PlaylistVersionStore.RootOverrideForTest = blocker;

                var failed = false;

                try
                {
                    PlaylistLibrary.Save(blockedName, HistoryItems(media.Take(3)));
                }
                catch (Exception)
                {
                    failed = true;
                }
                finally
                {
                    PlaylistVersionStore.RootOverrideForTest = null;
                }

                if (!failed)
                {
                    Log(17, "歌单历史：历史写不进去时仍然覆盖了歌单");
                    return false;
                }

                if (!ReadPlaylistBytes(blockedName).SequenceEqual(before))
                {
                    Log(17, "歌单历史：留版失败之后原歌单还是被改了");
                    return false;
                }

                TryDeleteFile(blocker);
            }
            finally
            {
                PlaylistVersionStore.RootOverrideForTest = null;
                PlaylistVersionStore.Reset(renameName);
                PlaylistVersionStore.Reset(renamed);
                PlaylistVersionStore.Reset(resetName);
                PlaylistVersionStore.Reset(blockedName);
                PlaylistLibrary.Delete(renameName, out _);
                PlaylistLibrary.Delete(renamed, out _);
                PlaylistLibrary.Delete(resetName, out _);
                PlaylistLibrary.Delete(blockedName, out _);
                TryDeleteFile(Path.Combine(AppContext.BaseDirectory, "smoke-history-blocker"));
            }

            return true;
        }

        private static bool CheckPlaylistHistoryDialog(List<string> media)
        {
            const string name = "历史窗口";

            try
            {
                PlaylistVersionStore.Reset(name);
                PlaylistLibrary.Save(name, HistoryItems(media.Take(2)));
                PlaylistLibrary.Save(name, HistoryItems(media.Take(3)));
                PlaylistLibrary.Save(name, HistoryItems(media.Take(4)));

                using (var dialog = new PlaylistHistoryDialog(name))
                {
                    dialog.Show();
                    PumpMessages(100);

                    if (dialog.VersionsForTest.Count != 2)
                    {
                        Log(17, $"歌单历史窗口：列出 {dialog.VersionsForTest.Count} 版，期望 2");
                        return false;
                    }

                    dialog.SelectForTest(0);

                    if (!dialog.DetailTextForTest.Contains("内容时间", StringComparison.Ordinal))
                    {
                        Log(17, "歌单历史窗口：选中一版之后说明文字不对");
                        return false;
                    }

                    dialog.SelectForTest(1);
                    dialog.RestoreSelectedForTest();

                    if (dialog.ResultForTest == null ||
                        !string.Equals(dialog.ResultForTest.FilePath, dialog.VersionsForTest[1].FilePath,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        Log(17, "歌单历史窗口：恢复按钮交回来的不是选中的那一版");
                        return false;
                    }
                }

                using (var dialog = new PlaylistHistoryDialog(name))
                {
                    dialog.Show();
                    PumpMessages(100);
                    dialog.SelectForTest(0);
                    dialog.DeleteSelectedForTest();

                    if (dialog.VersionsForTest.Count != 1)
                    {
                        Log(17, "歌单历史窗口：删除一版之后列表没有少一版");
                        return false;
                    }
                }

                PlaylistVersionStore.Reset("历史空窗口");

                using (var empty = new PlaylistHistoryDialog("历史空窗口"))
                {
                    if (empty.VersionsForTest.Count != 0 ||
                        !empty.DetailTextForTest.Contains("还没有历史版本", StringComparison.Ordinal))
                    {
                        Log(17, "歌单历史窗口：空列表没有给出「还没有历史版本」");
                        return false;
                    }
                }
            }
            finally
            {
                PlaylistVersionStore.Reset(name);
                PlaylistVersionStore.Reset("历史空窗口");
                PlaylistLibrary.Delete(name, out _);
                PlaylistLibrary.Delete("历史空窗口", out _);
            }

            return true;
        }

        private static bool CheckPlaylistHistoryMainForm(List<string> media)
        {
            const string name = "历史主窗体";

            try
            {
                PlaylistVersionStore.Reset(name);
                PlaylistLibrary.Save(name, HistoryItems(media.Take(2)));

                using var form = new 播放器.MainForm(Array.Empty<string>());
                form.Show();
                PumpMessages(250);

                if (!form.TryLoadPlaylist(name, append: false))
                {
                    Log(17, "歌单历史主窗体：载入测试歌单失败");
                    return false;
                }

                PlaylistOf(form).Add(media[2]);
                PumpMessages(150);
                form.SaveCurrentListToPlaylist(name, "已更新歌单");

                var old = PlaylistVersionStore.List(name).FirstOrDefault();

                if (old == null)
                {
                    Log(17, "歌单历史主窗体：覆盖保存后没有旧版");
                    return false;
                }

                form.RebuildPlaylistLibraryMenu(form.MenuFilePlaylists.DropDownItems);
                var historyMenu = form.MenuFilePlaylists.DropDownItems
                    .Cast<ToolStripItem>()
                    .FirstOrDefault(item => item.Name == 播放器.MainForm.PlaylistHistoryMenuName);

                if (historyMenu == null || !historyMenu.Enabled ||
                    !historyMenu.Text.Contains("1 版", StringComparison.Ordinal))
                {
                    Log(17, "歌单历史主窗体：菜单里没有可用的「歌单历史（1 版）」");
                    return false;
                }

                if (!form.RestorePlaylistVersionForTest(name, old.FilePath))
                {
                    Log(17, "歌单历史主窗体：恢复旧版失败（" + form.StatusText + "）");
                    return false;
                }

                PumpMessages(200);

                if (PlaylistOf(form).Count != 2)
                {
                    Log(17, $"歌单历史主窗体：恢复后列表 {PlaylistOf(form).Count} 项，期望 2");
                    return false;
                }

                if (PlaylistsOf(form).Modified || PlaylistsOf(form).CurrentName != name)
                {
                    Log(17, "歌单历史主窗体：恢复后当前歌单关联或「未保存」状态不对");
                    return false;
                }

                if (!form.StatusText.Contains("恢复", StringComparison.Ordinal))
                {
                    Log(17, "歌单历史主窗体：恢复后状态栏没有说明");
                    return false;
                }
            }
            finally
            {
                PlaylistVersionStore.Reset(name);
                PlaylistLibrary.Delete(name, out _);
            }

            return true;
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception)
            {
                // 测试清理失败不影响判据。
            }
        }
    }
}

// 歌单库删除撤销（1.34.0）：Core 捕获 / 恢复、歌单窗口按钮、主窗体菜单。
//
// 这里先把"磁盘上的字节"验死，再验两个界面入口。快照只在内存里，所以每个用例
// 自己建歌单、自己清理，不依赖前面几步留下的库内容。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckPlaylistDeleteUndo(List<string> media)
        {
            return CheckPlaylistDeleteUndoCore(media)
                   && CheckPlaylistDeleteUndoDialog(media)
                   && CheckPlaylistDeleteUndoMainForm(media);
        }

        /// <summary>Core：删之前读字节，恢复后一个字节都不能变；同名文件绝不覆盖。</summary>
        private static bool CheckPlaylistDeleteUndoCore(List<string> media)
        {
            var name = "撤销删除 Core";
            var path = string.Empty;

            try
            {
                PlaylistLibrary.Delete(name, out _);
                PlaylistLibrary.Save(name, media.Take(3).Select(p => new PlaylistItem(p)).ToList());
                path = PlaylistLibrary.ResolvePath(name) ?? string.Empty;

                if (path.Length == 0) return Fail("Core：保存之后找不到歌单文件");

                var before = File.ReadAllBytes(path);

                if (!PlaylistLibrary.DeleteCaptured(name, out var deleted, out var error) || deleted == null)
                    return Fail("Core：DeleteCaptured 失败（" + error + "）");

                if (PlaylistLibrary.Exists(name)) return Fail("Core：DeleteCaptured 之后歌单还在");

                if (!PlaylistLibrary.Restore(deleted, out var restoredName, out error) || restoredName != name)
                    return Fail("Core：Restore 失败（" + error + "）");

                if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(before))
                    return Fail("Core：恢复后的字节与删除前不一致");

                // 同名占用时不能覆盖
                PlaylistLibrary.Save(name, new List<PlaylistItem>());
                var current = File.ReadAllBytes(path);

                if (PlaylistLibrary.Restore(deleted, out _, out var conflict) || conflict.Length == 0)
                    return Fail("Core：同名文件存在时 Restore 没有拒绝");

                if (!File.ReadAllBytes(path).SequenceEqual(current))
                    return Fail("Core：Restore 失败时把同名文件覆盖了");

                Log(17, "歌单库删除撤销 Core 正常：先读字节再删、恢复一致、同名绝不覆盖");
                return true;
            }
            catch (Exception ex)
            {
                return Fail("Core 检查异常：" + ex.Message);
            }
            finally
            {
                PlaylistLibrary.Delete(name, out _);
            }
        }

        /// <summary>歌单窗口：多选删除后按钮恢复，删当前歌单后撤销把关联接回来；冲突时不覆盖。</summary>
        private static bool CheckPlaylistDeleteUndoDialog(List<string> media)
        {
            const string firstName = "撤销删除 A";
            const string secondName = "撤销删除 B";

            PlaylistLibrary.Delete(firstName, out _);
            PlaylistLibrary.Delete(secondName, out _);

            PlaylistLibrary.Save(firstName, media.Take(2).Select(p => new PlaylistItem(p)).ToList());
            PlaylistLibrary.Save(secondName, media.Take(1).Select(p => new PlaylistItem(p)).ToList());

            var firstPath = PlaylistLibrary.ResolvePath(firstName) ?? string.Empty;
            var secondPath = PlaylistLibrary.ResolvePath(secondName) ?? string.Empty;

            var firstBytes = firstPath.Length > 0 ? File.ReadAllBytes(firstPath) : Array.Empty<byte>();
            var secondBytes = secondPath.Length > 0 ? File.ReadAllBytes(secondPath) : Array.Empty<byte>();

            var dialog = new PlaylistLibraryDialog(firstName);

            try
            {
                dialog.Show();
                PumpMessages(250);

                var list = dialog.Controls.OfType<ListView>().FirstOrDefault();

                if (list == null) return Fail("窗口：找不到歌单列表");

                SelectPlaylistRows(list, firstName, secondName);
                PumpMessages(150);

                if (dialog.DeleteSelected(confirm: false) != 2)
                    return Fail("窗口：多选删除没有删掉两份");

                if (PlaylistLibrary.Exists(firstName) || PlaylistLibrary.Exists(secondName))
                    return Fail("窗口：删除之后歌单还在");

                if (dialog.Result.CurrentName != null)
                    return Fail("窗口：删掉当前歌单后关联没有断开");

                if (dialog.Result.Deleted.Count != 2)
                    return Fail($"窗口：删除快照数量不对（{dialog.Result.Deleted.Count}，期望 2）");

                var undo = dialog.Controls.OfType<Button>()
                    .FirstOrDefault(button => button.Text.StartsWith("撤销删除", StringComparison.Ordinal));

                if (undo == null || !undo.Enabled || !undo.Text.Contains("2", StringComparison.Ordinal))
                    return Fail("窗口：删除后「撤销删除」按钮不可点或没写数量");

                if (dialog.UndoDeleteForTest() != 2)
                    return Fail("窗口：撤销删除没有恢复两份");

                if (!File.Exists(firstPath) || !File.Exists(secondPath))
                    return Fail("窗口：撤销后文件没有回来");

                if (!File.ReadAllBytes(firstPath).SequenceEqual(firstBytes) ||
                    !File.ReadAllBytes(secondPath).SequenceEqual(secondBytes))
                    return Fail("窗口：撤销后字节与删除前不一致");

                if (dialog.Result.CurrentName != firstName)
                    return Fail($"窗口：撤销后当前关联没有接回来（现在「{dialog.Result.CurrentName}」）");

                if (dialog.Result.Deleted.Count != 0 || undo.Enabled)
                    return Fail("窗口：撤销成功后快照 / 按钮没有清掉");

                // 再删一份，然后重建同名文件：撤销必须失败且不覆盖
                SelectPlaylistRows(list, secondName);
                PumpMessages(120);
                dialog.DeleteSelected(confirm: false);

                PlaylistLibrary.Save(secondName, new List<PlaylistItem>());
                var recreated = PlaylistLibrary.ResolvePath(secondName) ?? string.Empty;
                var recreatedBytes = File.ReadAllBytes(recreated);

                if (dialog.UndoDeleteForTest() != 0)
                    return Fail("窗口：同名文件存在时撤销删除竟然成功了");

                if (!File.ReadAllBytes(recreated).SequenceEqual(recreatedBytes))
                    return Fail("窗口：撤销失败时覆盖了后来新建的同名歌单");

                if (dialog.Result.Deleted.Count != 1)
                    return Fail("窗口：恢复失败的那份不该从快照里消失");

                Log(17, "歌单库删除撤销窗口正常：多选删除可整批恢复、字节一致、当前关联接回、同名冲突不覆盖");
                return true;
            }
            catch (Exception ex)
            {
                return Fail("窗口检查异常：" + ex.Message);
            }
            finally
            {
                dialog.Close();
                dialog.Dispose();
                PlaylistLibrary.Delete(firstName, out _);
                PlaylistLibrary.Delete(secondName, out _);
            }
        }

        /// <summary>主窗体：菜单里的「撤销删除歌单」也能恢复；当前关联与冲突同窗口口径。</summary>
        private static bool CheckPlaylistDeleteUndoMainForm(List<string> media)
        {
            const string name = "撤销删除 主窗体";

            PlaylistLibrary.Delete(name, out _);
            PlaylistLibrary.Save(name, media.Take(2).Select(p => new PlaylistItem(p)).ToList());

            var path = PlaylistLibrary.ResolvePath(name) ?? string.Empty;
            var before = path.Length > 0 ? File.ReadAllBytes(path) : Array.Empty<byte>();

            using var form = new 播放器.MainForm(Array.Empty<string>());
            form.Show();
            PumpMessages(250);

            try
            {
                form.SetCurrentPlaylist(name, false);
                PumpMessages(150);

                if (!form.DeletePlaylistForTest(name))
                    return Fail("主窗体：删除歌单失败");

                if (PlaylistLibrary.Exists(name))
                    return Fail("主窗体：删除之后歌单还在");

                if (PlaylistsOf(form).CurrentName.Length != 0)
                    return Fail("主窗体：删掉当前歌单后关联没有断开");

                if (!form.HasLibraryDeletionForTest)
                    return Fail("主窗体：删除之后没有撤销快照");

                if (form.MenuFilePlaylists is not { } menu)
                    return Fail("主窗体：找不到「播放列表」菜单");

                form.RebuildPlaylistLibraryMenu(menu.DropDownItems);

                var undo = menu.DropDownItems.OfType<ToolStripMenuItem>()
                    .FirstOrDefault(item => item.Name == "menuUndoDeletePlaylist");

                if (undo == null || !undo.Text.Contains("撤销删除歌单", StringComparison.Ordinal))
                    return Fail("主窗体：歌单菜单里没有「撤销删除歌单」");

                if (!ClickMenuItem(undo))
                    return Fail("主窗体：「撤销删除歌单」点不动");

                PumpMessages(200);

                if (!PlaylistLibrary.Exists(name) || !File.ReadAllBytes(path).SequenceEqual(before))
                    return Fail("主窗体：撤销后文件没有原样恢复");

                if (PlaylistsOf(form).CurrentName != name)
                    return Fail($"主窗体：撤销后当前关联没有接回来（现在「{PlaylistsOf(form).CurrentName}」）");

                if (form.HasLibraryDeletionForTest)
                    return Fail("主窗体：撤销成功后快照没有清掉");

                Log(17, "歌单库删除撤销主窗体正常：菜单入口、字节恢复、当前关联接回");
                return true;
            }
            catch (Exception ex)
            {
                return Fail("主窗体检查异常：" + ex.Message);
            }
            finally
            {
                form.Close();
                PumpMessages(150);
                PlaylistLibrary.Delete(name, out _);
            }
        }

        private static bool Fail(string message)
        {
            Log(17, message);
            return false;
        }
    }
}

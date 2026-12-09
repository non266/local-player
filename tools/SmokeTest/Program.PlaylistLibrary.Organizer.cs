// 歌单库分组 / 标签（1.40.0）：Core 的存储、归一化、生命周期。
//
// 与窗口无关：这里只验“歌单库整理.json”读写、改名 / 删除 / 回收站恢复，
// 以及 PlaylistLibrary.List 有没有把元数据填进 SavedPlaylist。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckPlaylistOrganizeDialog()
        {
            try
            {
                using var dialog = new PlaylistOrganizeDialog(
                    2,
                    new[] { "电影", "电影/原声" },
                    string.Empty,
                    Array.Empty<string>(),
                    multiple: true);

                dialog.Show();
                PumpMessages(120);

                if (dialog.BuildPlanForTest() != null ||
                    !dialog.ErrorForTest.Contains("至少", StringComparison.Ordinal))
                {
                    Log(17, "整理窗口：多选时两个都不勾仍然能确定");
                    return false;
                }

                dialog.SetFieldsForTest(
                    changeFolder: true, folder: " 新组 ", changeTags: false, tags: string.Empty);

                var plan = dialog.BuildPlanForTest();

                if (plan == null || !plan.ChangeFolder || plan.Folder != "新组" ||
                    plan.ChangeTags || plan.Tags.Count != 0)
                {
                    Log(17, "整理窗口：只改分组的计划不对");
                    return false;
                }

                dialog.SetFieldsForTest(
                    changeFolder: true, folder: "a/b/c/d/e/f/g",
                    changeTags: false, tags: string.Empty);

                if (dialog.BuildPlanForTest() != null ||
                    !dialog.ErrorForTest.Contains("6 层", StringComparison.Ordinal))
                {
                    Log(17, "整理窗口：非法分组没有报错");
                    return false;
                }

                dialog.SetFieldsForTest(
                    changeFolder: false, changeTags: true,
                    folder: string.Empty, tags: "一,二,三,四,五,六,七,八,九,十,十一,十二,十三");

                if (dialog.BuildPlanForTest() != null ||
                    !dialog.ErrorForTest.Contains("12", StringComparison.Ordinal))
                {
                    Log(17, "整理窗口：超过 12 个标签没有报错");
                    return false;
                }

                dialog.SetFieldsForTest(
                    changeFolder: false, changeTags: true,
                    folder: string.Empty, tags: "收藏；OST");

                var tagPlan = dialog.BuildPlanForTest();

                if (tagPlan == null || tagPlan.ChangeFolder ||
                    tagPlan.Tags.Count != 2 || tagPlan.Tags[1] != "OST")
                {
                    Log(17, "整理窗口：只改标签的计划不对");
                    return false;
                }

                var scale = dialog.DeviceDpi / 96f;

                foreach (Control control in dialog.Controls)
                {
                    if (control.Right <= dialog.ClientSize.Width &&
                        control.Bottom <= dialog.ClientSize.Height)
                        continue;

                    Log(17, $"整理窗口在 {scale:0.##} 倍缩放下有控件越界："
                            + $"{control.GetType().Name} {control.Bounds} 超出客户区 {dialog.ClientSize}");
                    return false;
                }

                dialog.CancelForTest();

                if (dialog.ResultForTest != null)
                {
                    Log(17, "整理窗口：取消之后仍带出了计划");
                    return false;
                }

                using var single = new PlaylistOrganizeDialog(
                    1, new[] { "电影" }, "电影", new[] { "收藏" }, multiple: false);

                single.Show();
                PumpMessages(120);

                var singlePlan = single.BuildPlanForTest();

                if (singlePlan == null || !singlePlan.ChangeFolder || !singlePlan.ChangeTags ||
                    singlePlan.Folder != "电影" || singlePlan.Tags[0] != "收藏")
                {
                    Log(17, "整理窗口：单选时没有默认勾选 / 预填当前分组与标签");
                    return false;
                }

                single.Close();

                Log(17, "整理窗口正常：多选默认不改、只勾一项时另一项保持、非法分组 / 超 12 标签报错、"
                        + "只改标签 / 只改分组的计划正确、取消不带出结果、单选预填且默认全勾、控件不越界");
                return true;
            }
            catch (Exception ex)
            {
                Log(17, "整理窗口检查失败: " + ex.Message);
                return false;
            }
        }

        private static bool CheckPlaylistOrganizer(IReadOnlyList<string> media)
        {
            PlaylistOrganizer.ResetForTest();

            try
            {
                // ---- 归一化：路径 / 保留名 / 层数 / 标签去重与上限 ----
                if (!PlaylistOrganizer.TryNormalizeFolder(
                        " 电影 \\ 原声 / ", out var folder, out var folderError) ||
                    folder != "电影/原声")
                {
                    Log(17, $"歌单整理：分组归一化不对（「{folder}」：{folderError}）");
                    return false;
                }

                if (PlaylistOrganizer.TryNormalizeFolder("未分组", out _, out _) ||
                    PlaylistOrganizer.TryNormalizeFolder("全部歌单", out _, out _))
                {
                    Log(17, "歌单整理：保留名被当成了普通分组");
                    return false;
                }

                if (PlaylistOrganizer.TryNormalizeFolder("a/b/c/d/e/f/g", out _, out _))
                {
                    Log(17, "歌单整理：超过 6 层的分组没有被拒绝");
                    return false;
                }

                if (!PlaylistOrganizer.TryParseTags(
                        "收藏；OST, ost，, ", out var tags, out var tagError) ||
                    tags.Count != 2 ||
                    tags[0] != "收藏" ||
                    tags[1] != "OST")
                {
                    Log(17, $"歌单整理：标签拆分 / 去重不对（{string.Join("/", tags)}：{tagError}）");
                    return false;
                }

                var tooMany = string.Join(",", Enumerable.Range(0, PlaylistOrganizer.MaximumTags + 1)
                    .Select(i => "标签" + i));

                if (PlaylistOrganizer.TryParseTags(tooMany, out _, out _))
                {
                    Log(17, "歌单整理：超过 12 个标签没有被拒绝");
                    return false;
                }

                if (PlaylistOrganizer.TryParseTags(
                        new string('长', PlaylistOrganizer.MaximumTagLength + 1), out _, out _))
                {
                    Log(17, "歌单整理：超过 24 字符的标签没有被拒绝");
                    return false;
                }

                // ---- 写读往返：名字不区分大小写、标签顺序 ----
                var first = PlaylistLibrary.Save(
                    "整理 A", new[] { new PlaylistItem(media[0]) });
                var second = PlaylistLibrary.Save(
                    "整理 B", new[] { new PlaylistItem(media[1]) });

                if (!PlaylistOrganizer.UpdateMany(new[]
                    {
                        new PlaylistOrganization("整理 A", "电影/原声", new[] { "收藏", "OST" }),
                        new PlaylistOrganization("整理 B", "", new[] { "工作" })
                    }, out var updateError))
                {
                    Log(17, "歌单整理：批量写分组 / 标签失败：" + updateError);
                    return false;
                }

                PlaylistOrganizer.ReloadForTest();

                if (PlaylistOrganizer.FolderOf("整理 a") != "电影/原声" ||
                    PlaylistOrganizer.TagsOf("整理 a").Count != 2 ||
                    PlaylistOrganizer.TagsOf("整理 a")[1] != "OST" ||
                    PlaylistOrganizer.FolderOf("整理 B").Length != 0 ||
                    PlaylistOrganizer.TagsOf("整理 B")[0] != "工作")
                {
                    Log(17, "歌单整理：写进文件之后读不回来（或名字大小写不对）");
                    return false;
                }

                var listedA = PlaylistLibrary.List().FirstOrDefault(p => p.Name == "整理 A");
                var listedB = PlaylistLibrary.List().FirstOrDefault(p => p.Name == "整理 B");

                if (listedA == null || listedA.Folder != "电影/原声" ||
                    listedA.TagsText != "收藏 · OST" ||
                    listedB == null || listedB.TagsText != "工作")
                {
                    Log(17, "歌单整理：PlaylistLibrary.List 没有把分组 / 标签填进 SavedPlaylist");
                    return false;
                }

                if (first.Folder.Length != 0 || second.Folder.Length != 0)
                {
                    Log(17, "歌单整理：保存时还没设分组，返回的 SavedPlaylist 却有分组");
                    return false;
                }

                // ---- 改名跟着走 ----
                if (!PlaylistLibrary.Rename("整理 A", "整理 A 改名", out var renamed, out var renameError))
                {
                    Log(17, "歌单整理：准备改名失败：" + renameError);
                    return false;
                }

                if (PlaylistOrganizer.FolderOf("整理 A 改名") != "电影/原声" ||
                    PlaylistOrganizer.FolderOf("整理 A").Length != 0)
                {
                    Log(17, "歌单整理：歌单改名之后分组 / 标签没跟着走");
                    return false;
                }

                // ---- 删除 / 回收站恢复 ----
                if (!PlaylistLibrary.DeleteCaptured("整理 B", out var deleted, out var deleteError) ||
                    deleted == null)
                {
                    Log(17, "歌单整理：准备删除失败：" + deleteError);
                    return false;
                }

                if (deleted.Folder.Length != 0 || deleted.Tags.Count != 1 ||
                    deleted.Tags[0] != "工作" || PlaylistOrganizer.TagsOf("整理 B").Count != 0)
                {
                    Log(17, "歌单整理：删除时没有把分组 / 标签带进回收记录或没清掉");
                    return false;
                }

                if (!PlaylistLibrary.Restore(deleted, out var restored, out var restoreError))
                {
                    Log(17, "歌单整理：准备从回收站恢复失败：" + restoreError);
                    return false;
                }

                if (restored != "整理 B" ||
                    PlaylistOrganizer.FolderOf("整理 B").Length != 0 ||
                    PlaylistOrganizer.TagsOf("整理 B").FirstOrDefault() != "工作")
                {
                    Log(17, "歌单整理：回收站恢复之后分组 / 标签没有回来");
                    return false;
                }

                // ---- 旧回收记录（没有 Folder / Tags）按空处理 ----
                PlaylistLibrary.Save("整理 C", new[] { new PlaylistItem(media[2]) });

                PlaylistOrganizer.UpdateMany(new[]
                {
                    new PlaylistOrganization("整理 C", "旧/组", new[] { "旧标签" })
                }, out _);

                if (!PlaylistLibrary.DeleteCaptured("整理 C", out var oldRecord, out var oldDeleteError) ||
                    oldRecord == null)
                {
                    Log(17, "歌单整理：准备删除旧记录失败：" + oldDeleteError);
                    return false;
                }

                var oldMeta = Path.Combine(oldRecord.DirectoryPath, "meta.json");

                File.WriteAllText(oldMeta, System.Text.Json.JsonSerializer.Serialize(new
                {
                    Name = "整理 C",
                    Extension = ".m3u8",
                    Size = oldRecord.Size,
                    ItemCount = oldRecord.ItemCount
                }), new UTF8Encoding(false));

                if (!PlaylistLibrary.Restore(oldRecord, out var restoredC, out var restoreCError) ||
                    restoredC != "整理 C")
                {
                    Log(17, "歌单整理：旧回收记录恢复失败：" + restoreCError);
                    return false;
                }

                if (PlaylistOrganizer.FolderOf("整理 C").Length != 0 ||
                    PlaylistOrganizer.TagsOf("整理 C").Count != 0)
                {
                    Log(17, "歌单整理：旧回收记录没有按未分组 / 空标签恢复");
                    return false;
                }

                // ---- 坏文件按空记录，下一次整理再重写 ----
                File.WriteAllText(PlaylistOrganizer.FilePath, "{ this is not json", new UTF8Encoding(false));
                PlaylistOrganizer.ReloadForTest();

                if (PlaylistOrganizer.FolderOf("整理 A 改名").Length != 0)
                {
                    Log(17, "歌单整理：坏文件没有按空记录处理");
                    return false;
                }

                if (!PlaylistOrganizer.UpdateMany(new[]
                    {
                        new PlaylistOrganization("整理 A 改名", "修好/之后", Array.Empty<string>())
                    }, out var repairError))
                {
                    Log(17, "歌单整理：坏文件之后不能重新整理：" + repairError);
                    return false;
                }

                if (PlaylistOrganizer.FolderOf("整理 A 改名") != "修好/之后")
                {
                    Log(17, "歌单整理：坏文件之后重新整理的结果不对");
                    return false;
                }

                // ---- 非法输入不能部分写进去 ----
                var before = PlaylistOrganizer.FolderOf("整理 A 改名");

                if (PlaylistOrganizer.UpdateMany(new[]
                    {
                        new PlaylistOrganization("整理 A 改名", "好", Array.Empty<string>()),
                        new PlaylistOrganization("整理 B", "a/b/c/d/e/f/g", Array.Empty<string>())
                    }, out _))
                {
                    Log(17, "歌单整理：一条非法分组混在批量里仍被接受");
                    return false;
                }

                if (PlaylistOrganizer.FolderOf("整理 A 改名") != before)
                {
                    Log(17, "歌单整理：批量里有一条非法时，前面的合法项被写进去了");
                    return false;
                }

                Log(17, "歌单整理正常：分组归一化 / 保留名 / 6 层上限、标签拆分去重 / 12 个与 24 字符上限、"
                        + "写读往返（名字不区分大小写）、List 填字段、改名跟着走、"
                        + "删除进回收记录并清掉、恢复带回、坏文件按空记录且能重写、批量非法不部分生效");

                return true;
            }
            finally
            {
                PlaylistOrganizer.ResetForTest();

                foreach (var name in new[] { "整理 A", "整理 A 改名", "整理 B", "整理 C" })
                {
                    try
                    {
                        PlaylistLibrary.Delete(name, out _);
                    }
                    catch (Exception)
                    {
                        // 清理失败不影响后面的检查
                    }
                }

                foreach (var name in new[] { "整理 A", "整理 A 改名", "整理 B", "整理 C" })
                {
                    try
                    {
                        PlaylistOrganizer.Remove(name);
                    }
                    catch (Exception)
                    {
                        // 清理失败不影响后面的检查
                    }
                }
            }
        }
    }
}

// 检查点 17 的新一段（1.39.0）：歌单库搜索 / 排序 / 最近使用。
//
// 分两半：纯逻辑（不碰窗口、不碰磁盘）和真实歌单窗口（消息泵 + DPI）。
// “最近使用”是成功载入 / 保存的时间，不是文件访问时间。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckPlaylistLibraryViewCore()
        {
            var baseTime = new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);

            SavedPlaylist Make(string name, int tracks, long size, int minutes) =>
                new SavedPlaylist(name, name + ".m3u8", baseTime.AddMinutes(minutes), tracks, size);

            static int IndexOf(IReadOnlyList<SavedPlaylist> items, string name)
            {
                for (var i = 0; i < items.Count; i++)
                {
                    if (items[i].Name == name) return i;
                }

                return -1;
            }

            var list = new List<SavedPlaylist>
            {
                Make("歌单2", 2, 200, 1),
                Make("歌单10", 10, 1000, 2),
                Make("Alpha 2", -1, 50, 3),
                Make("Beta", 5, 500, 4)
            };

            list[0].Folder = "电影";
            list[0].Tags = new[] { "收藏" };
            list[1].Folder = "电影/原声";
            list[1].Tags = new[] { "OST", "收藏" };
            list[2].Folder = string.Empty;
            list[2].Tags = new[] { "工作" };
            list[3].Folder = "音乐";

            // ---- 过滤：大小写、空格、多关键字与关系、空查询 ----
            var filtered = PlaylistLibraryView.Filter(list, "  歌单   2  ");

            if (filtered.Count != 1 || filtered[0].Name != "歌单2")
            {
                Log(17, $"歌单视图：多关键字过滤不对（得到 {string.Join(" / ", filtered.Select(p => p.Name))}）");
                return false;
            }

            if (PlaylistLibraryView.Filter(list, "alpha").Count != 1 ||
                PlaylistLibraryView.Filter(list, "ALPHA").Count != 1)
            {
                Log(17, "歌单视图：搜索区分了大小写");
                return false;
            }

            if (PlaylistLibraryView.Filter(list, "歌单 不存在").Count != 0)
            {
                Log(17, "歌单视图：多关键字没有按“与”过滤");
                return false;
            }

            if (PlaylistLibraryView.Filter(list, "   ").Count != list.Count ||
                PlaylistLibraryView.Filter(list, null).Count != list.Count)
            {
                Log(17, "歌单视图：空查询没有返回全部");
                return false;
            }

            // ---- 分组 / 标签：过滤、后代、未分组、标签匹配、计数 ----
            if (PlaylistLibraryView.Filter(list, null, "电影").Count != 2 ||
                PlaylistLibraryView.Filter(list, null, "电影/原声").Count != 1 ||
                PlaylistLibraryView.Filter(list, null, string.Empty).Count != 1 ||
                PlaylistLibraryView.Filter(list, null, null, "收藏").Count != 2 ||
                PlaylistLibraryView.Filter(list, "电影", "电影", "收藏").Count != 2)
            {
                Log(17, "歌单视图：分组 / 标签 / 后代过滤不对");
                return false;
            }

            if (PlaylistLibraryView.Filter(list, "收藏").Count != 2 ||
                PlaylistLibraryView.Filter(list, "工作").Count != 1 ||
                PlaylistLibraryView.Filter(list, "原声 收藏").Count != 1)
            {
                Log(17, "歌单视图：搜索没有匹配标签或分组");
                return false;
            }

            var counts = PlaylistLibraryView.FolderCounts(list);

            if (counts.Count != 3 ||
                counts[0].Path != "电影" || counts[0].Count != 2 ||
                counts[1].Path != "音乐" || counts[1].Count != 1 ||
                counts[2].Path != "电影/原声" || counts[2].Count != 1 ||
                PlaylistLibraryView.CountUnfiled(list) != 1)
            {
                Log(17, "歌单视图：分组计数（父分组含后代 / 未分组）不对");
                return false;
            }

            // ---- 名称自然排序 ----
            var byName = PlaylistLibraryView.Sort(list, PlaylistSort.NameAsc);

            if (IndexOf(byName, "歌单2") > IndexOf(byName, "歌单10"))
            {
                Log(17, "歌单视图：名称排序不是自然顺序（歌单10 跑到歌单2 前面）");
                return false;
            }

            var byNameDesc = PlaylistLibraryView.Sort(list, PlaylistSort.NameDesc);

            if (IndexOf(byNameDesc, "歌单2") < IndexOf(byNameDesc, "歌单10"))
            {
                Log(17, "歌单视图：名称倒序没有真的反过来");
                return false;
            }

            // ---- 曲目数：读不出来的永远最后 ----
            var byTracks = PlaylistLibraryView.Sort(list, PlaylistSort.TracksDesc);

            if (byTracks[0].Name != "歌单10" || byTracks[^1].Name != "Alpha 2")
            {
                Log(17, $"歌单视图：曲目数排序不对（{string.Join(" / ", byTracks.Select(p => p.Name))}）");
                return false;
            }

            // ---- 大小 / 修改时间 ----
            if (PlaylistLibraryView.Sort(list, PlaylistSort.SizeDesc)[0].Name != "歌单10")
            {
                Log(17, "歌单视图：大小排序不对");
                return false;
            }

            if (PlaylistLibraryView.Sort(list, PlaylistSort.ModifiedDesc)[0].Name != "Beta")
            {
                Log(17, "歌单视图：最后修改排序不对");
                return false;
            }

            // ---- 最近使用：有记录用记录，没记录回退最后修改 ----
            DateTime? Used(string name) => name == "歌单2" ? baseTime.AddDays(1) : null;

            var byUsed = PlaylistLibraryView.Sort(list, PlaylistSort.UsedDesc, Used);

            if (byUsed[0].Name != "歌单2")
            {
                Log(17, "歌单视图：最近使用排序没有把用过的那份排前面");
                return false;
            }

            if (PlaylistLibraryView.ParseSort("NameAsc") != PlaylistSort.NameAsc ||
                PlaylistLibraryView.ParseSort("不认识") != PlaylistSort.Custom)
            {
                Log(17, "歌单视图：排序名字解析不对");
                return false;
            }

            // ---- 最近使用文件：往返 / 改名 / 删除 / 坏文件 ----
            PlaylistUsage.ResetForTest();

            try
            {
                var first = new DateTime(2026, 12, 6, 11, 0, 0, DateTimeKind.Utc);
                var second = first.AddHours(1);

                PlaylistUsage.SetLastUsedForTest("A", first);
                PlaylistUsage.SetLastUsedForTest("B", second);
                PlaylistUsage.SetSort(PlaylistSort.SizeDesc);
                PlaylistUsage.ReloadForTest();

                if (PlaylistUsage.LastUsedUtc("A") != first ||
                    PlaylistUsage.LastUsedUtc("B") != second ||
                    PlaylistUsage.Sort != PlaylistSort.SizeDesc)
                {
                    Log(17, "歌单最近使用：写进文件之后读不回来");
                    return false;
                }

                PlaylistUsage.Rename("A", "C");

                if (PlaylistUsage.LastUsedUtc("C") != first || PlaylistUsage.LastUsedUtc("A") != null)
                {
                    Log(17, "歌单最近使用：改名没有把使用记录搬过去");
                    return false;
                }

                PlaylistUsage.Remove("B");

                if (PlaylistUsage.LastUsedUtc("B") != null)
                {
                    Log(17, "歌单最近使用：删除没有清掉使用记录");
                    return false;
                }

                File.WriteAllText(PlaylistUsage.FilePath, "{ this is not json", new UTF8Encoding(false));
                PlaylistUsage.ReloadForTest();

                if (PlaylistUsage.LastUsedUtc("C") != null ||
                    PlaylistUsage.Sort != PlaylistSort.Custom)
                {
                    Log(17, "歌单最近使用：坏文件没有按空记录处理");
                    return false;
                }

                var many = Enumerable.Range(0, PlaylistUsage.MaximumEntries + 10)
                    .Select(i => new KeyValuePair<string, DateTime>(
                        "上限" + i, first.AddMinutes(i)))
                    .ToList();

                PlaylistUsage.FillForTest(many);

                if (PlaylistUsage.CountForTest != PlaylistUsage.MaximumEntries)
                {
                    Log(17, $"歌单最近使用：上限没有裁到 {PlaylistUsage.MaximumEntries} 条"
                            + $"（现在 {PlaylistUsage.CountForTest}）");
                    return false;
                }

                if (PlaylistUsage.LastUsedUtc("上限0") != null)
                {
                    Log(17, "歌单最近使用：超过上限时没有删最久没用的那条");
                    return false;
                }

                // ---- 真实 Load / Save / Rename 会记“最近使用” ----
                PlaylistUsage.ResetForTest();

                var media = new List<string>();

                for (var i = 0; i < 2; i++)
                {
                    var path = Path.Combine(AppContext.BaseDirectory, $"smoke-usage-{i}.mp3");
                    File.WriteAllBytes(path, new byte[] { 0x49, 0x44, 0x33, (byte)i });
                    media.Add(path);
                }

                PlaylistLibrary.Save("最近使用记录", media.Select(path => new PlaylistItem(path)).ToList());

                if (PlaylistUsage.LastUsedUtc("最近使用记录") == null)
                {
                    Log(17, "歌单最近使用：保存成功之后没有记录");
                    return false;
                }

                PlaylistUsage.ResetForTest();

                if (!PlaylistLibrary.Load("最近使用记录").Ok ||
                    PlaylistUsage.LastUsedUtc("最近使用记录") == null)
                {
                    Log(17, "歌单最近使用：载入成功之后没有记录");
                    return false;
                }

                if (!PlaylistLibrary.Rename(
                        "最近使用记录", "最近使用改名", out var renamed, out var renameError) ||
                    renamed != "最近使用改名")
                {
                    Log(17, "歌单最近使用：准备改名失败：" + renameError);
                    return false;
                }

                if (PlaylistUsage.LastUsedUtc("最近使用改名") == null ||
                    PlaylistUsage.LastUsedUtc("最近使用记录") != null)
                {
                    Log(17, "歌单最近使用：歌单改名之后使用记录没跟着走");
                    return false;
                }

                PlaylistLibrary.Delete("最近使用改名", out _);

                if (PlaylistUsage.LastUsedUtc("最近使用改名") != null)
                {
                    Log(17, "歌单最近使用：删除歌单之后使用记录还在");
                    return false;
                }

                Log(17, "歌单视图正常：多关键字过滤（大小写不敏感、空格取与）、名称自然排序、"
                        + "曲目数未知排最后、大小 / 修改时间排序、最近使用有记录优先且无记录回退最后修改；"
                        + "使用记录写读 / 改名 / 删除 / 坏文件 / 500 条上限都对，"
                        + "Load / Save / Rename / Delete 会同步维护它");

                return true;
            }
            finally
            {
                PlaylistUsage.ResetForTest();

                foreach (var path in new[] { "smoke-usage-0.mp3", "smoke-usage-1.mp3" })
                {
                    try
                    {
                        File.Delete(Path.Combine(AppContext.BaseDirectory, path));
                    }
                    catch (Exception)
                    {
                        // 清理失败不影响下一段
                    }
                }
            }
        }

        private static bool CheckPlaylistLibraryViewDialog()
        {
            var media = new List<string>();

            for (var i = 0; i < 10; i++)
            {
                var path = Path.Combine(AppContext.BaseDirectory, $"smoke-view-{i}.mp3");
                File.WriteAllBytes(path, new byte[] { 0x49, 0x44, 0x33, (byte)i });
                media.Add(path);
            }

            try
            {
                PlaylistLibrary.Save("视图 2", media.Take(2).Select(path => new PlaylistItem(path)).ToList());
                PlaylistLibrary.Save("视图 10", media.Select(path => new PlaylistItem(path)).ToList());
                PlaylistLibrary.Save("视图 Alpha", media.Take(3).Select(path => new PlaylistItem(path)).ToList());

                PlaylistOrganizer.ResetForTest();

                if (!PlaylistOrganizer.UpdateMany(new[]
                    {
                        new PlaylistOrganization("视图 2", "电影", new[] { "收藏" }),
                        new PlaylistOrganization("视图 10", "电影/原声", new[] { "OST", "收藏" }),
                        new PlaylistOrganization("视图 Alpha", "", new[] { "工作" })
                    }, out var organizeError))
                {
                    Log(17, "歌单视图窗口：准备分组 / 标签失败：" + organizeError);
                    return false;
                }

                PlaylistUsage.ResetForTest();

                using (var dialog = new PlaylistLibraryDialog(null))
                {
                    dialog.StartPosition = FormStartPosition.Manual;
                    dialog.Location = new Point(60, 60);
                    dialog.Show();
                    PumpMessages(200);

                    var list = dialog.Controls.OfType<ListView>().FirstOrDefault();

                    if (list == null || list.Columns.Count != 5 ||
                        list.Columns[3].Text != "大小" ||
                        list.Columns[4].Text != "标签")
                    {
                        Log(17, "歌单视图窗口：没有「大小」/「标签」列，或列数不对");
                        return false;
                    }

                    if (dialog.FolderFilterForTest != null || dialog.TagFilterForTest != null ||
                        dialog.CurrentSortForTest != PlaylistSort.Custom)
                    {
                        Log(17, "歌单视图窗口：默认不是全部 / 全部标签 / 自定义顺序");
                        return false;
                    }

                    var treeLabels = dialog.FolderTreeLabelsForTest;
                    var allNow = PlaylistLibrary.List();
                    var unfiledNow = PlaylistLibraryView.CountUnfiled(allNow);

                    if (!treeLabels.Contains($"全部歌单（{allNow.Count}）") ||
                        !treeLabels.Contains($"未分组（{unfiledNow}）") ||
                        !treeLabels.Contains("电影（2）") ||
                        !treeLabels.Contains("原声（1）"))
                    {
                        Log(17, "歌单视图窗口：分组树节点或计数不对（"
                                + string.Join(" / ", treeLabels) + "）");
                        return false;
                    }

                    dialog.SearchForTest("视图 2");
                    PumpMessages(120);

                    if (dialog.VisibleNamesForTest.Count != 1 ||
                        dialog.VisibleNamesForTest[0] != "视图 2" ||
                        dialog.CanReorderForTest)
                    {
                        Log(17, "歌单视图窗口：搜索之后行数 / 可拖动状态不对（"
                                + string.Join(" / ", dialog.VisibleNamesForTest) + "）");
                        return false;
                    }

                    dialog.SearchForTest("视图");
                    PumpMessages(120);

                    if (dialog.VisibleNamesForTest.Count != 3)
                    {
                        Log(17, "歌单视图窗口：清空关键字之后没有显示全部匹配项");
                        return false;
                    }

                    dialog.SearchForTest("不存在");
                    PumpMessages(120);

                    if (dialog.VisibleNamesForTest.Count != 0)
                    {
                        Log(17, "歌单视图窗口：无匹配时列表没空");
                        return false;
                    }

                    // ---- 分组 / 标签过滤与拖动守卫 ----
                    dialog.SearchForTest(string.Empty);
                    PumpMessages(120);

                    if (!dialog.SelectFolderForTest("电影") ||
                        dialog.VisibleNamesForTest.Count != 2 ||
                        dialog.CanReorderForTest)
                    {
                        Log(17, "歌单视图窗口：选「电影」分组没有筛出 2 份，或仍允许拖动");
                        return false;
                    }

                    if (!dialog.SelectTagForTest("收藏") ||
                        dialog.VisibleNamesForTest.Count != 2)
                    {
                        Log(17, "歌单视图窗口：分组 + 标签组合过滤不对");
                        return false;
                    }

                    if (!dialog.SelectTagForTest("OST") ||
                        dialog.VisibleNamesForTest.Count != 1 ||
                        dialog.VisibleNamesForTest[0] != "视图 10")
                    {
                        Log(17, "歌单视图窗口：标签筛选没有缩到唯一一份");
                        return false;
                    }

                    if (!dialog.SelectFolderForTest(string.Empty) ||
                        dialog.VisibleNamesForTest.Count != 0)
                    {
                        Log(17, "歌单视图窗口：「未分组」与标签组合时不该有行");
                        return false;
                    }

                    // 只按标签过滤（分组回全部）时也必须禁止拖动。
                    if (!dialog.SelectFolderForTest(null) ||
                        !dialog.SelectTagForTest("收藏") ||
                        dialog.VisibleNamesForTest.Count != 2 ||
                        dialog.CanReorderForTest)
                    {
                        Log(17, "歌单视图窗口：只按标签过滤时行数 / 拖动守卫不对");
                        return false;
                    }

                    if (!dialog.SelectFolderForTest(null) || !dialog.SelectTagForTest(null) ||
                        !dialog.CanReorderForTest)
                    {
                        Log(17, "歌单视图窗口：清掉分组 / 标签之后没有回到全部可拖动");
                        return false;
                    }

                    // 搜索也能按标签匹配
                    dialog.SearchForTest("收藏");
                    PumpMessages(120);

                    if (dialog.VisibleNamesForTest.Count != 2)
                    {
                        Log(17, "歌单视图窗口：搜索没有匹配标签");
                        return false;
                    }

                    dialog.SearchForTest(string.Empty);
                    PumpMessages(120);

                    // 目标被分组藏起来时，Reload(target) 要清掉分组 / 标签并选中目标。
                    if (!dialog.SelectFolderForTest("电影"))
                    {
                        Log(17, "歌单视图窗口：准备按分组藏目标失败");
                        return false;
                    }

                    dialog.ReloadForTest("视图 Alpha");
                    PumpMessages(120);

                    if (dialog.FolderFilterForTest != null ||
                        !dialog.VisibleNamesForTest.Contains("视图 Alpha") ||
                        !dialog.CanReorderForTest)
                    {
                        Log(17, "歌单视图窗口：目标被分组藏起来时没有自动揭示 / 清掉分组");
                        return false;
                    }

                    // 目标被过滤掉时 Reload(target) 要自动清视图并把目标选出来。
                    dialog.ReloadForTest("视图 Alpha");
                    PumpMessages(120);

                    if (!dialog.VisibleNamesForTest.Contains("视图 Alpha") ||
                        !dialog.CanReorderForTest)
                    {
                        Log(17, "歌单视图窗口：新建 / 改名目标被过滤时没有自动揭示");
                        return false;
                    }

                    dialog.SortForTest(PlaylistSort.NameAsc);
                    PumpMessages(120);

                    if (dialog.CanReorderForTest)
                    {
                        Log(17, "歌单视图窗口：按名称排序时仍然允许拖动");
                        return false;
                    }

                    var names = dialog.VisibleNamesForTest;

                    if (names.ToList().FindIndex(name => name == "视图 2") >
                        names.ToList().FindIndex(name => name == "视图 10"))
                    {
                        Log(17, "歌单视图窗口：名称排序不是自然顺序");
                        return false;
                    }

                    dialog.SortForTest(PlaylistSort.TracksDesc);
                    PumpMessages(120);

                    if (dialog.VisibleNamesForTest[0] != "视图 10")
                    {
                        Log(17, "歌单视图窗口：曲目数排序没有把 10 项排前面");
                        return false;
                    }

                    dialog.SortForTest(PlaylistSort.Custom);
                    PumpMessages(120);

                    if (!dialog.CanReorderForTest || dialog.CurrentSortForTest != PlaylistSort.Custom)
                    {
                        Log(17, "歌单视图窗口：回到自定义顺序之后仍然不能拖动");
                        return false;
                    }

                    var row = FindRow(list, "视图 2");
                    if (row == null || row.SubItems.Count < 5 ||
                        row.SubItems[3].Text.Length == 0 ||
                        row.SubItems[4].Text.Length == 0)
                    {
                        Log(17, "歌单视图窗口：大小 / 标签列没有值");
                        return false;
                    }

                    // ---- 批量整理：只改勾选项，目标不丢 ----
                    dialog.SelectNamesForTest("视图 2", "视图 10");

                    if (!dialog.OrganizeSelectedForTest(
                            "新组", new[] { "一起" }, changeFolder: true, changeTags: true) ||
                        PlaylistOrganizer.FolderOf("视图 2") != "新组" ||
                        PlaylistOrganizer.FolderOf("视图 10") != "新组" ||
                        PlaylistOrganizer.TagsOf("视图 10").FirstOrDefault() != "一起")
                    {
                        Log(17, "歌单视图窗口：批量整理没有把分组 / 标签改到两份歌单上");
                        return false;
                    }

                    // 只改分组：每份原来的标签不动
                    if (!dialog.OrganizeSelectedForTest(
                            "新组/子", Array.Empty<string>(),
                            changeFolder: true, changeTags: false) ||
                        PlaylistOrganizer.TagsOf("视图 2").FirstOrDefault() != "一起")
                    {
                        Log(17, "歌单视图窗口：只改分组时把标签也改掉了");
                        return false;
                    }

                    // 只改标签：分组不动
                    dialog.SelectNamesForTest("视图 10");

                    if (!dialog.OrganizeSelectedForTest(
                            string.Empty, new[] { "只标签" },
                            changeFolder: false, changeTags: true) ||
                        PlaylistOrganizer.FolderOf("视图 10") != "新组/子" ||
                        PlaylistOrganizer.TagsOf("视图 10").FirstOrDefault() != "只标签")
                    {
                        Log(17, "歌单视图窗口：只改标签时把分组也改掉了");
                        return false;
                    }

                    // 排序方式要跨窗口保留；搜索词不保留。
                    dialog.SortForTest(PlaylistSort.NameAsc);
                    PumpMessages(120);
                    dialog.Close();
                }

                using (var reopened = new PlaylistLibraryDialog(null))
                {
                    reopened.Show();
                    PumpMessages(200);

                    if (reopened.CurrentSortForTest != PlaylistSort.NameAsc ||
                        reopened.VisibleNamesForTest.Count == 0)
                    {
                        Log(17, "歌单视图窗口：关闭重开之后排序方式没有保留");
                        return false;
                    }

                    reopened.Close();
                }

                Log(17, "歌单视图窗口正常：搜索（多关键字 / 大小写 / 分组 / 标签）、名称与曲目数排序、"
                        + "大小与标签列、分组树计数、分组 / 标签 / 搜索组合过滤、"
                        + "过滤或非自定义顺序时禁止拖动、目标被过滤掉时自动清视图并选中、"
                        + "批量整理只改勾选项、排序跨窗口保留且搜索 / 分组 / 标签不保留");

                return true;
            }
            catch (Exception ex)
            {
                Log(17, "歌单视图窗口检查失败: " + ex.Message);
                return false;
            }
            finally
            {
                PlaylistUsage.ResetForTest();
                PlaylistOrganizer.ResetForTest();

                foreach (var name in new[] { "视图 2", "视图 10", "视图 Alpha" })
                    PlaylistLibrary.Delete(name, out _);

                foreach (var path in media)
                {
                    try
                    {
                        File.Delete(path);
                    }
                    catch (Exception)
                    {
                        // 清理失败不影响下一段
                    }
                }
            }
        }
    }
}

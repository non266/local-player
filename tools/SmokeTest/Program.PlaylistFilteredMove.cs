// 1.47.0：筛选状态下的上移 / 下移 / 拖动只重排可见槽位；隐藏项不动，拖动能撤销。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckPlaylistFilteredMovement(string root)
        {
            if (!CheckMoveManyInViewCore()) return false;

            var dir = Path.Combine(root, "filtered-view");
            TryDeleteDirectory(dir);
            Directory.CreateDirectory(dir);

            var paths = new[]
            {
                Path.Combine(dir, "filter-match-1.wav"),
                Path.Combine(dir, "filter-hide-2.wav"),
                Path.Combine(dir, "filter-match-3.wav"),
                Path.Combine(dir, "filter-hide-4.wav"),
                Path.Combine(dir, "filter-match-5.wav")
            };

            for (var i = 0; i < paths.Length; i++)
                WriteWav(paths[i], seconds: 4, frequency: 440 + i * 20);

            if (!CheckFilteredMoveMain(paths)) return false;
            if (!CheckFilteredDragUndo(paths)) return false;
            if (!CheckSortBlocksMove(paths)) return false;

            Log(40, "筛选内调整顺序正常：只换可见槽位、隐藏项不动、多选上移下移 / 拖动、"
                    + "排序时禁用、拖动能撤销 / 重做、无变化不占历史");
            return true;
        }

        private static bool FilteredMoveFail(string message)
        {
            Log(40, "筛选内调整顺序：" + message);
            return false;
        }

        private static Playlist BuildOrderedPlaylist(string prefix)
        {
            var model = new Playlist();

            foreach (var suffix in new[] { "a", "b", "c", "d", "e" })
                model.Add(prefix + "-" + suffix + ".wav");

            return model;
        }

        /// <summary>纯模型：只写可见槽位；隐藏项身份 / 当前项 / 返回下标 / 无变化 / 无筛选等价。</summary>
        private static bool CheckMoveManyInViewCore()
        {
            var model = BuildOrderedPlaylist("view");
            var modelPaths = model.GetPaths();
            var hiddenB = model.Items[1];
            var hiddenD = model.Items[3];
            model.SetCurrent(4);
            var changes = 0;
            model.ContentChanged += (s, e) => changes++;

            var moved = model.MoveManyInView(new[] { 0, 2, 4 }, new[] { 0, 2 }, 3);

            if (!moved.SequenceEqual(new[] { 2, 4 })
                || !model.GetPaths().SequenceEqual(new[]
                {
                    modelPaths[4], modelPaths[1], modelPaths[0], modelPaths[3], modelPaths[2]
                })
                || model.CurrentIndex != 0
                || !ReferenceEquals(model.Current, model.Items[0])
                || !ReferenceEquals(model.Items[1], hiddenB)
                || !ReferenceEquals(model.Items[3], hiddenD)
                || changes != 1)
            {
                return FilteredMoveFail("模型重排没有只写可见槽位，或隐藏项 / 当前项 / 返回索引 / 事件不对（顺序 ["
                                         + string.Join(",", model.GetPaths()) + "]，当前 " + model.CurrentIndex
                                         + "，返回 [" + string.Join(",", moved) + "]，事件 " + changes + "）");
            }

            var single = BuildOrderedPlaylist("single");
            single.SetCurrent(2);
            var singleMoved = single.MoveManyInView(new[] { 0, 2, 4 }, new[] { 2 }, 0);

            if (!singleMoved.SequenceEqual(new[] { 0 })
                || !single.GetPaths().SequenceEqual(new[]
                {
                    "single-c.wav", "single-b.wav", "single-a.wav", "single-d.wav", "single-e.wav"
                })
                || single.CurrentIndex != 0
                || !single.Current!.FilePath.EndsWith("single-c.wav", StringComparison.Ordinal))
            {
                return FilteredMoveFail("可见上移一步的模型结果不对（顺序 ["
                                         + string.Join(",", single.GetPaths()) + "]，当前 " + single.CurrentIndex + "）");
            }

            var allVisible = BuildOrderedPlaylist("all");
            allVisible.SetCurrent(3);
            var block = allVisible.MoveManyInView(new[] { 0, 1, 2, 3, 4 }, new[] { 0, 2 }, 4);

            if (!block.SequenceEqual(new[] { 2, 3 })
                || !allVisible.GetPaths().SequenceEqual(new[]
                {
                    "all-b.wav", "all-d.wav", "all-a.wav", "all-c.wav", "all-e.wav"
                })
                || allVisible.CurrentIndex != 1
                || !allVisible.Current!.FilePath.EndsWith("all-d.wav", StringComparison.Ordinal))
            {
                return FilteredMoveFail("无筛选的块移动与旧 MoveMany 不等价，或当前项没按引用跟走");
            }

            // 当前项正好被筛掉时，可见槽位怎么重排都不能把它挪走。
            var hiddenCurrent = BuildOrderedPlaylist("hiddencurrent");
            hiddenCurrent.SetCurrent(1);
            hiddenCurrent.MoveManyInView(new[] { 0, 2, 4 }, new[] { 0, 2 }, 3);

            if (hiddenCurrent.CurrentIndex != 1
                || !hiddenCurrent.Current!.FilePath.EndsWith("hiddencurrent-b.wav", StringComparison.Ordinal))
            {
                return FilteredMoveFail("隐藏的当前项被可见槽位重排带走了");
            }

            // 无筛选：逐个组合 / 每个允许的落点与旧 MoveMany 对齐（当前项也取不同的人）。
            for (var mask = 1; mask < (1 << 5) - 1; mask++)
            {
                var selected = new List<int>();
                for (var i = 0; i < 5; i++)
                    if ((mask & (1 << i)) != 0) selected.Add(i);

                var first = selected[0];
                var last = selected[^1];

                for (var target = 0; target <= 5; target++)
                {
                    if (target >= first && target <= last + 1) continue;

                    var actual = BuildOrderedPlaylist("eq");
                    var expected = BuildOrderedPlaylist("eq");
                    actual.SetCurrent(mask % 5);
                    expected.SetCurrent(mask % 5);

                    var got = actual.MoveManyInView(new[] { 0, 1, 2, 3, 4 }, selected, target);
                    var old = expected.MoveMany(selected, target);

                    if (!got.SequenceEqual(old)
                        || !actual.GetPaths().SequenceEqual(expected.GetPaths())
                        || actual.CurrentIndex != expected.CurrentIndex)
                    {
                        return FilteredMoveFail("无筛选时 MoveManyInView 与 MoveMany 不一致（选中 "
                                                 + string.Join(",", selected) + " → " + target + "）");
                    }
                }
            }

            // 无变化 / 无效输入：对象不动，也不发内容变化事件。
            var noOp = BuildOrderedPlaylist("noop");
            noOp.SetCurrent(2);
            var noOpBefore = noOp.GetPaths();
            var noOpChanges = 0;
            noOp.ContentChanged += (s, e) => noOpChanges++;

            var noOps = new IReadOnlyList<int>[]
            {
                noOp.MoveManyInView(new[] { 0, 2, 4 }, new[] { 0, 2 }, 2),
                noOp.MoveManyInView(new[] { 0, 2, 4 }, new[] { 0, 2, 4 }, 2),
                noOp.MoveManyInView(new[] { 4, 2, 0 }, new[] { 0 }, 0),
                noOp.MoveManyInView(new[] { 0, 0, 4 }, new[] { 0 }, 0),
                noOp.MoveManyInView(new[] { 0, 2, 5 }, new[] { 0 }, 0),
                noOp.MoveManyInView(new[] { 0, 2, 4 }, new[] { 1 }, 0),
                noOp.MoveManyInView(new[] { 0, 2, 4 }, new[] { 0 }, 4),
                noOp.MoveManyInView(new[] { 0, 2, 4 }, new[] { 0 }, -1),
                noOp.MoveManyInView(null!, new[] { 0 }, 0),
                noOp.MoveManyInView(new[] { 0, 2, 4 }, null!, 0)
            };

            if (noOps.Any(result => result.Count != 0)
                || !noOp.GetPaths().SequenceEqual(noOpBefore)
                || noOp.CurrentIndex != 2
                || noOpChanges != 0)
            {
                return FilteredMoveFail("落点在块内 / 全选 / 无效坐标时仍改了模型（或发了事件）");
            }

            return true;
        }

        private static bool CheckFilteredMoveMain(string[] paths)
        {
            using var form = new 播放器.MainForm(paths);
            form.Show();
            PumpMessages(500);
            form.ClickPlaylistColumn(0);
            PumpMessages(200);

            var list = Find(form, "listViewPlaylist") as ListView;
            var up = MenuItem(list?.ContextMenuStrip, "cmsMoveUp");
            var down = MenuItem(list?.ContextMenuStrip, "cmsMoveDown");

            if (list == null || up == null || down == null)
                return FilteredMoveFail("主窗体找不到播放列表或上移 / 下移菜单");

            var playlist = form.Playlist;
            var hiddenB = playlist.Items[1];
            var hiddenD = playlist.Items[3];
            form.ApplyPlaylistFilterForTest("match");
            PumpMessages(300);

            if (list.Items.Count != 3
                || list.Items[0].SubItems[0].Text != "1"
                || list.Items[1].SubItems[0].Text != "3"
                || list.Items[2].SubItems[0].Text != "5")
            {
                return FilteredMoveFail("筛选后的行号 / 行数不对（界面行号仍应是模型下标 + 1）");
            }

            SelectRows(list, 2);
            PumpMessages(80);
            form.UpdatePlaylistSelectionMenuForTest();

            if (!up.Enabled || down.Enabled)
                return FilteredMoveFail("选筛选结果最后一项时下移没禁用 / 上移不可用");

            // 可见 [A, C, E]，选 A、C 下移：可见排列成为 [E, A, C]，隐藏的 B、D 原地不动。
            SelectRows(list, 0, 1);
            PumpMessages(120);
            form.UpdatePlaylistSelectionMenuForTest();

            if (up.Enabled || !down.Enabled || !down.Text.Contains("2 项", StringComparison.Ordinal))
            {
                return FilteredMoveFail("筛选 + 多选时上移 / 下移的启用状态或数量不对（上移 "
                                         + up.Enabled + " / 下移 " + down.Enabled + " / " + down.Text + "）");
            }

            var expected = new[] { paths[4], paths[1], paths[0], paths[3], paths[2] };
            down.PerformClick();
            PumpMessages(300);

            if (!playlist.GetPaths().SequenceEqual(expected)
                || !ReferenceEquals(playlist.Items[1], hiddenB)
                || !ReferenceEquals(playlist.Items[3], hiddenD)
                || !form.SelectedPlaylistIndicesForTest.SequenceEqual(new[] { 2, 4 })
                || !form.StatusText.Contains("筛选结果", StringComparison.Ordinal)
                || !form.StatusText.Contains("隐藏项未动", StringComparison.Ordinal))
            {
                return FilteredMoveFail("筛选内多选下移没有只重排可见槽位 / 选中没跟住 / 状态没说明（顺序 ["
                                         + string.Join(",", playlist.GetPaths().Select(Path.GetFileName))
                                         + "]，选中 [" + string.Join(",", form.SelectedPlaylistIndicesForTest) + "]）");
            }

            if (list.Items[0].SubItems[1].Text != "filter-match-5"
                || list.Items[1].SubItems[1].Text != "filter-match-1"
                || list.Items[2].SubItems[1].Text != "filter-match-3")
            {
                return FilteredMoveFail("筛选内移动后界面可见顺序没有同步");
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(300);

            if (!playlist.GetPaths().SequenceEqual(paths)
                || !form.SelectedPlaylistIndicesForTest.SequenceEqual(new[] { 0, 2 })
                || form.PlaylistUndoDepthForTest != 0
                || !form.CanRedoPlaylistEditForTest)
            {
                return FilteredMoveFail("筛选内上移 / 下移后的撤销没有还原完整顺序 / 选中，或不是一步历史");
            }

            form.HandlePlaylistKeyForTest(Keys.Y, control: true);
            PumpMessages(300);

            if (!playlist.GetPaths().SequenceEqual(expected)
                || !form.SelectedPlaylistIndicesForTest.SequenceEqual(new[] { 2, 4 }))
            {
                return FilteredMoveFail("筛选内移动的重做没有回到调整后的顺序 / 选中");
            }

            form.ApplyPlaylistFilterForTest(string.Empty);
            PumpMessages(250);

            if (list.Items.Count != 5
                || !list.Items.Cast<ListViewItem>().Select(item => item.SubItems[1].Text)
                    .SequenceEqual(new[]
                    {
                        "filter-match-5", "filter-hide-2", "filter-match-1",
                        "filter-hide-4", "filter-match-3"
                    }))
            {
                return FilteredMoveFail("清掉筛选后看到的不是调整后的真实列表顺序");
            }

            return true;
        }

        private static bool CheckFilteredDragUndo(string[] paths)
        {
            using var form = new 播放器.MainForm(paths);
            form.Show();
            PumpMessages(500);
            form.ClickPlaylistColumn(0);
            PumpMessages(200);

            var list = Find(form, "listViewPlaylist") as ListView;
            if (list == null) return FilteredMoveFail("拖动检查找不到播放列表");

            var playlist = form.Playlist;
            var expected = new[] { paths[4], paths[1], paths[0], paths[3], paths[2] };

            form.ApplyPlaylistFilterForTest("match");
            PumpMessages(300);
            SelectRows(list, 0, 1);
            PumpMessages(120);

            if (!form.CanReorderPlaylistForTest(out var reason) || reason != null)
            {
                return FilteredMoveFail("筛选内的多选拖动入口仍被拒绝（"
                                         + (reason ?? "（空）") + "）");
            }

            form.ReorderPlaylistForTest(3);
            PumpMessages(300);

            if (!playlist.GetPaths().SequenceEqual(expected)
                || form.PlaylistUndoDepthForTest != 1
                || !form.CanUndoPlaylistEditForTest)
            {
                return FilteredMoveFail("筛选内拖动没按可见坐标落位，或拖动没有记进撤销（深度 "
                                         + form.PlaylistUndoDepthForTest + "，顺序 ["
                                         + string.Join(",", playlist.GetPaths().Select(Path.GetFileName)) + "]）");
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(300);

            if (!playlist.GetPaths().SequenceEqual(paths) || !form.CanRedoPlaylistEditForTest)
            {
                return FilteredMoveFail("筛选内拖动的撤销没有还原原顺序");
            }

            // 落回选中块原来的范围内是 no-op：不能清掉刚有的重做，也不能多记一步。
            SelectRows(list, 0);
            PumpMessages(120);
            form.ReorderPlaylistForTest(1);
            PumpMessages(150);

            if (!playlist.GetPaths().SequenceEqual(paths)
                || form.PlaylistUndoDepthForTest != 0
                || !form.CanRedoPlaylistEditForTest)
            {
                return FilteredMoveFail("筛选内拖动到块自身的范围内不是无变化（或弄丢了重做）");
            }

            form.HandlePlaylistKeyForTest(Keys.Y, control: true);
            PumpMessages(300);

            if (!playlist.GetPaths().SequenceEqual(expected))
            {
                return FilteredMoveFail("无变化拖动之后重做不出来");
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(300);

            // 单选上移换的是可见邻居（不是模型里紧挨着的那个已被筛掉的项）。
            SelectRows(list, 1);
            PumpMessages(120);
            form.MovePlaylistSelectionForTest(-1);
            PumpMessages(300);

            if (!playlist.GetPaths().SequenceEqual(new[]
                {
                    paths[2], paths[1], paths[0], paths[3], paths[4]
                })
                || !form.SelectedPlaylistIndicesForTest.SequenceEqual(new[] { 0 }))
            {
                return FilteredMoveFail("筛选内单选上移没有按可见邻居移动（顺序 ["
                                         + string.Join(",", playlist.GetPaths().Select(Path.GetFileName)) + "]）");
            }

            return true;
        }

        private static bool CheckSortBlocksMove(string[] paths)
        {
            using var form = new 播放器.MainForm(paths);
            form.Show();
            PumpMessages(500);
            form.ClickPlaylistColumn(0);
            PumpMessages(200);

            var list = Find(form, "listViewPlaylist") as ListView;
            var up = MenuItem(list?.ContextMenuStrip, "cmsMoveUp");
            var down = MenuItem(list?.ContextMenuStrip, "cmsMoveDown");

            if (list == null || up == null || down == null)
                return FilteredMoveFail("排序守卫检查找不到列表或菜单");

            form.ApplyPlaylistFilterForTest("match");
            PumpMessages(250);
            form.ClickPlaylistColumn(1);
            PumpMessages(300);

            if (form.PlaylistSortFieldForTest != 播放器.Core.PlaylistSortField.Name)
                return FilteredMoveFail("点表头没有进入按名称排序，排序守卫没法验");

            SelectRows(list, 0, 1);
            PumpMessages(120);
            form.UpdatePlaylistSelectionMenuForTest();

            var before = form.Playlist.GetPaths();

            if (up.Enabled || down.Enabled)
                return FilteredMoveFail("筛选 + 按列排序时上移 / 下移仍可点");

            if (form.CanReorderPlaylistForTest(out var reason) || reason == null
                || !reason.Contains("排序", StringComparison.Ordinal))
            {
                return FilteredMoveFail("筛选 + 按列排序时拖动入口没有被挡住并说明原因");
            }

            form.MovePlaylistSelectionForTest(-1);
            PumpMessages(150);

            if (!form.Playlist.GetPaths().SequenceEqual(before)
                || !form.StatusText.Contains("排序", StringComparison.Ordinal))
            {
                return FilteredMoveFail("筛选 + 按列排序时直接调用移动仍改了顺序，或没说原因");
            }

            form.ReorderPlaylistForTest(3);
            PumpMessages(150);

            if (!form.Playlist.GetPaths().SequenceEqual(before))
                return FilteredMoveFail("按列排序时直接调用拖动落点仍改了顺序");

            // 排序生效时，没有筛选也禁用（这是本轮明确的收紧）。
            form.ApplyPlaylistFilterForTest(string.Empty);
            PumpMessages(250);
            SelectRows(list, 0, 1);
            PumpMessages(120);
            form.UpdatePlaylistSelectionMenuForTest();

            if (up.Enabled || down.Enabled || form.CanReorderPlaylistForTest(out _))
                return FilteredMoveFail("无筛选但按列排序时移动 / 拖动仍可用");

            form.ClickPlaylistColumn(0);
            PumpMessages(300);
            form.ApplyPlaylistFilterForTest("match");
            PumpMessages(250);
            SelectRows(list, 0, 1);
            PumpMessages(120);
            form.UpdatePlaylistSelectionMenuForTest();

            if (!down.Enabled || form.PlaylistSortFieldForTest != 播放器.Core.PlaylistSortField.AddedOrder)
                return FilteredMoveFail("恢复原始顺序之后筛选内的移动仍然不可用");

            return true;
        }
    }
}

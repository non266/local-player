// 播放列表整批移动与撤销（1.32.0）：上移 / 下移 / 拖动按块走，Ctrl+Z / Ctrl+Y 放回编辑。
//
// 1.31.0 把 MultiSelect 打开了，但上移 / 下移 / 拖动仍只认一项；批量删除也没有撤销。
// 这一组钉住"块语义"（相对顺序不变、当前项按引用重算）与"撤销 / 重做"：
// 1.34.0 起是双栈最多 8 步；1.35.0 起添加 / 移除 / 清空 / 移动 / 排序都各算一步。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool TestPlaylistBatchEditing()
        {
            var root = Path.Combine(AppContext.BaseDirectory, "smoke-playlist-editing");
            TryDeleteDirectory(root);
            Directory.CreateDirectory(root);

            var paths = Enumerable.Range(1, 6)
                .Select(i => Path.Combine(root, $"edit-{i}.wav"))
                .ToArray();

            for (var i = 0; i < paths.Length; i++)
                WriteWav(paths[i], seconds: 10, frequency: 440 + i * 20);

            var extra = Path.Combine(root, "edit-7.wav");
            WriteWav(extra, seconds: 10, frequency: 560);

            try
            {
                if (!CheckBatchMovement(paths)) return false;
                if (!CheckUndoRemoval(paths, extra)) return false;
                if (!CheckUndoClear(paths, extra)) return false;
                if (!CheckUndoMultiLevel(root, paths, extra)) return false;
                if (!CheckPlaylistModel()) return false;

                Log(40, "播放列表整批移动与撤销正常：块移动 / 菜单数量 / 拖动 / 边界 / 多级撤销 / "
                        + "重做 / 清空撤销 / 添加与排序 / 上限 8 步 / 同条数内部变化清栈");
                return true;
            }
            catch (Exception ex)
            {
                Log(40, "播放列表整批移动与撤销检查失败: " + ex.Message);
                return false;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }

        /// <summary>整批上移 / 下移 / 拖动 / 边界 / 筛选。用第一个窗体，不碰撤销。</summary>
        private static bool CheckBatchMovement(string[] paths)
        {
            using var form = new 播放器.MainForm(paths);
            form.Show();
            PumpMessages(500);

            var list = Find(form, "listViewPlaylist") as ListView;

            if (list == null)
            {
                Log(40, "播放列表整批移动：找不到 listViewPlaylist");
                return false;
            }

            var menu = list.ContextMenuStrip;
            var moveUp = MenuItem(menu, "cmsMoveUp");
            var moveDown = MenuItem(menu, "cmsMoveDown");

            if (moveUp == null || moveDown == null)
            {
                Log(40, "播放列表整批移动：右键菜单里缺 cmsMoveUp / cmsMoveDown");
                return false;
            }

            SelectRows(list, 1, 3);
            PumpMessages(120);
            form.UpdatePlaylistSelectionMenuForTest();

            if (!moveUp.Enabled || !moveUp.Text.Contains("2 项", StringComparison.Ordinal)
                || !moveDown.Enabled || !moveDown.Text.Contains("2 项", StringComparison.Ordinal))
            {
                Log(40, "播放列表整批移动：选中 2 项时上移 / 下移没有写明数量或不可点（现在「"
                        + moveUp.Text + "」/「" + moveDown.Text + "」，上移可点=" + moveUp.Enabled + "）");
                return false;
            }

            moveUp.PerformClick();
            PumpMessages(250);

            var expected = new[] { paths[1], paths[3], paths[0], paths[2], paths[4], paths[5] };

            if (!PlaylistOf(form).GetPaths().SequenceEqual(expected))
            {
                Log(40, "播放列表整批移动：上移之后顺序不对（现在 ["
                        + string.Join(",", PlaylistOf(form).GetPaths().Select(Path.GetFileName)) + "]）");
                return false;
            }

            if (!form.SelectedPlaylistIndicesForTest.SequenceEqual(new[] { 0, 1 }))
            {
                Log(40, "播放列表整批移动：上移之后选中项没有跟着块（现在 ["
                        + string.Join(",", form.SelectedPlaylistIndicesForTest) + "]）");
                return false;
            }

            moveDown.PerformClick();
            PumpMessages(250);

            expected = new[] { paths[0], paths[1], paths[3], paths[2], paths[4], paths[5] };

            if (!PlaylistOf(form).GetPaths().SequenceEqual(expected))
            {
                Log(40, "播放列表整批移动：下移之后顺序不对（现在 ["
                        + string.Join(",", PlaylistOf(form).GetPaths().Select(Path.GetFileName)) + "]）");
                return false;
            }

            if (!form.SelectedPlaylistIndicesForTest.SequenceEqual(new[] { 1, 2 }))
            {
                Log(40, "播放列表整批移动：下移之后选中项没有跟着块（现在 ["
                        + string.Join(",", form.SelectedPlaylistIndicesForTest) + "]）");
                return false;
            }

            // 拖动入口：多选必须允许（真实鼠标拖动合成不出来，这里走同一个判定 + 落点逻辑）。
            SelectRows(list, 1, 3);
            PumpMessages(120);

            if (!form.CanReorderPlaylistForTest(out var reason) || reason != null)
            {
                Log(40, "播放列表整批移动：多选时拖动入口被拒绝了（原因「" + (reason ?? "（空）") + "」）");
                return false;
            }

            SelectRows(list, 0, 1);
            PumpMessages(120);
            form.ReorderPlaylistForTest(6);
            PumpMessages(250);

            expected = new[] { paths[3], paths[2], paths[4], paths[5], paths[0], paths[1] };

            if (!PlaylistOf(form).GetPaths().SequenceEqual(expected))
            {
                Log(40, "播放列表整批移动：拖到末尾之后顺序不对（现在 ["
                        + string.Join(",", PlaylistOf(form).GetPaths().Select(Path.GetFileName)) + "]）");
                return false;
            }

            if (!form.SelectedPlaylistIndicesForTest.SequenceEqual(new[] { 4, 5 }))
            {
                Log(40, "播放列表整批移动：拖到末尾之后选中项没有跟着块（现在 ["
                        + string.Join(",", form.SelectedPlaylistIndicesForTest) + "]）");
                return false;
            }

            // 边界：第一项不能再上移，最后一项不能再下移。
            SelectRows(list, 0);
            PumpMessages(120);
            form.UpdatePlaylistSelectionMenuForTest();

            if (moveUp.Enabled)
            {
                Log(40, "播放列表整批移动：第一项时「上移」不该可点");
                return false;
            }

            SelectRows(list, list.Items.Count - 1);
            PumpMessages(120);
            form.UpdatePlaylistSelectionMenuForTest();

            if (moveDown.Enabled)
            {
                Log(40, "播放列表整批移动：最后一项时「下移」不该可点");
                return false;
            }

            // 筛选 + 多选：整批移动禁用，并给原因；单选仍可用。
            var search = Find(form, "txtPlaylistSearch") as TextBox;

            if (search == null)
            {
                Log(40, "播放列表整批移动：找不到 txtPlaylistSearch");
                return false;
            }

            search.Text = "edit";
            PumpMessages(300);
            SelectRows(list, 0, 1);
            PumpMessages(120);
            form.UpdatePlaylistSelectionMenuForTest();

            if (moveUp.Enabled || moveDown.Enabled)
            {
                Log(40, "播放列表整批移动：筛选状态下多选时上移 / 下移不该可点");
                return false;
            }

            var before = PlaylistOf(form).GetPaths();
            form.MovePlaylistSelectionForTest(-1);
            PumpMessages(120);

            if (!PlaylistOf(form).GetPaths().SequenceEqual(before))
            {
                Log(40, "播放列表整批移动：筛选状态下多选上移竟然改了顺序");
                return false;
            }

            if (!form.StatusText.Contains("筛选状态下不能整批移动", StringComparison.Ordinal))
            {
                Log(40, "播放列表整批移动：筛选状态下多选上移没有说明原因（现在「"
                        + form.StatusText + "」）");
                return false;
            }

            form.Close();
            PumpMessages(200);
            return true;
        }

        /// <summary>撤销：移除 / 排序 / 添加三类各走一遍，选中与排序菜单都要回来。</summary>
        private static bool CheckUndoRemoval(string[] paths, string extra)
        {
            using var form = new 播放器.MainForm(paths);
            form.Show();
            PumpMessages(500);

            var list = Find(form, "listViewPlaylist") as ListView;

            if (list == null)
            {
                Log(40, "播放列表撤销移除：找不到 listViewPlaylist");
                return false;
            }

            var menu = list.ContextMenuStrip;
            var remove = MenuItem(menu, "cmsRemove");
            var undo = MenuItem(menu, "cmsUndo");
            var redo = MenuItem(menu, "cmsRedo");

            if (remove == null || undo == null || redo == null)
            {
                Log(40, "播放列表撤销移除：右键菜单里缺 cmsRemove / cmsUndo / cmsRedo");
                return false;
            }

            form.UpdatePlaylistSelectionMenuForTest();

            if (undo.Enabled || redo.Enabled)
            {
                Log(40, "播放列表撤销移除：还没编辑时「撤销 / 重做」不该可点");
                return false;
            }

            SelectRows(list, 1, 3);
            PumpMessages(120);
            remove.PerformClick();
            PumpMessages(300);

            if (PlaylistOf(form).GetPaths().SequenceEqual(paths))
            {
                Log(40, "播放列表撤销移除：移除没有生效（列表还是 6 项）");
                return false;
            }

            form.UpdatePlaylistSelectionMenuForTest();

            if (!undo.Enabled || !undo.Text.Contains("2 项", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销移除：移除 2 项之后菜单没有可撤销的 2 项（现在「"
                        + undo.Text + "」，可点=" + undo.Enabled + "）");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(400);

            if (!PlaylistOf(form).GetPaths().SequenceEqual(paths))
            {
                Log(40, "播放列表撤销移除：Ctrl+Z 之后顺序不是原来的（现在 ["
                        + string.Join(",", PlaylistOf(form).GetPaths().Select(Path.GetFileName)) + "]）");
                return false;
            }

            if (!form.SelectedPlaylistIndicesForTest.SequenceEqual(new[] { 1, 3 }))
            {
                Log(40, "播放列表撤销移除：撤销之后没有选中还原的条目（现在 ["
                        + string.Join(",", form.SelectedPlaylistIndicesForTest) + "]）");
                return false;
            }

            if (!form.StatusText.Contains("已撤销移除", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销移除：状态栏没有说清撤销结果（现在「" + form.StatusText + "」）");
                return false;
            }

            // 重做移除 → 再撤销回来，后面的排序测试从 6 项开始。
            form.HandlePlaylistKeyForTest(Keys.Y, control: true);
            PumpMessages(300);

            if (PlaylistOf(form).Count != 4 || !form.StatusText.Contains("已重做移除", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销移除：重做移除之后不是 4 项或状态不对（现在 "
                        + PlaylistOf(form).Count + " 项，状态「" + form.StatusText + "」）");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(300);

            if (!PlaylistOf(form).GetPaths().SequenceEqual(paths)) return false;

            // 整批移动：撤销 / 重做都要回到正确的块位置。
            SelectRows(list, 1, 3);
            PumpMessages(100);
            form.MovePlaylistSelectionForTest(-1);
            PumpMessages(250);

            var moved = new[] { paths[1], paths[3], paths[0], paths[2], paths[4], paths[5] };

            if (!PlaylistOf(form).GetPaths().SequenceEqual(moved))
            {
                Log(40, "播放列表撤销移动：上移之后顺序不对");
                return false;
            }

            form.UpdatePlaylistSelectionMenuForTest();

            if (!undo.Text.Contains("撤销移动", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销移动：菜单没有写「撤销移动」（现在「" + undo.Text + "」）");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(250);

            if (!PlaylistOf(form).GetPaths().SequenceEqual(paths)
                || !form.SelectedPlaylistIndicesForTest.SequenceEqual(new[] { 1, 3 }))
            {
                Log(40, "播放列表撤销移动：撤销之后顺序或选中不对");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Y, control: true);
            PumpMessages(250);

            if (!PlaylistOf(form).GetPaths().SequenceEqual(moved))
            {
                Log(40, "播放列表撤销移动：重做之后没有回到移动后的顺序");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(250);

            if (!PlaylistOf(form).GetPaths().SequenceEqual(paths)) return false;

            // 排序：第一次升序（本来就是升序，不产生一步），第二次降序（产生一步）。
            form.ClickPlaylistColumn(1);
            PumpMessages(200);
            form.ClickPlaylistColumn(1);
            PumpMessages(300);

            var descending = paths.Reverse().ToArray();

            if (!PlaylistOf(form).GetPaths().SequenceEqual(descending))
            {
                Log(40, "播放列表撤销排序：降序之后顺序不对（现在 ["
                        + string.Join(",", PlaylistOf(form).GetPaths().Select(Path.GetFileName)) + "]）");
                return false;
            }

            form.UpdatePlaylistSelectionMenuForTest();

            if (!undo.Text.Contains("撤销排序", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销排序：菜单没有写「撤销排序」（现在「" + undo.Text + "」）");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(300);

            if (!PlaylistOf(form).GetPaths().SequenceEqual(paths)
                || form.PlaylistSortFieldForTest != PlaylistSortField.Name
                || form.PlaylistSortDescendingForTest)
            {
                Log(40, "播放列表撤销排序：撤销之后顺序 / 排序菜单没有回来（现在 ["
                        + string.Join(",", PlaylistOf(form).GetPaths().Select(Path.GetFileName))
                        + "]，排序 " + form.PlaylistSortFieldForTest
                        + "，降序=" + form.PlaylistSortDescendingForTest + "）");
                return false;
            }

            if (!form.StatusText.Contains("已撤销排序", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销排序：状态栏没有说清撤销结果（现在「" + form.StatusText + "」）");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Y, control: true);
            PumpMessages(300);

            if (!PlaylistOf(form).GetPaths().SequenceEqual(descending)
                || form.PlaylistSortFieldForTest != PlaylistSortField.Name)
            {
                Log(40, "播放列表撤销排序：重做之后没有回到降序 / 按名称（现在 "
                        + form.PlaylistSortFieldForTest + "）");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(300);

            if (!PlaylistOf(form).GetPaths().SequenceEqual(paths)) return false;

            // 添加：自动记一步，撤销去掉新增项，重做再加回来。
            form.AddPathsForTest(new[] { extra });
            PumpMessages(400);

            if (PlaylistOf(form).Count != 7 || !PlaylistOf(form).GetPaths().Contains(extra))
            {
                Log(40, "播放列表撤销添加：添加之后不是 7 项或没有新增文件");
                return false;
            }

            form.UpdatePlaylistSelectionMenuForTest();

            if (!undo.Text.Contains("撤销添加", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销添加：菜单没有写「撤销添加」（现在「" + undo.Text + "」）");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(300);

            if (PlaylistOf(form).Count != 6 || PlaylistOf(form).GetPaths().Contains(extra)
                || !form.StatusText.Contains("已撤销添加", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销添加：撤销之后新增项还在或状态不对（现在 "
                        + PlaylistOf(form).Count + " 项，状态「" + form.StatusText + "」）");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Y, control: true);
            PumpMessages(300);

            if (PlaylistOf(form).Count != 7 || !PlaylistOf(form).GetPaths().Contains(extra)
                || !form.StatusText.Contains("已重做添加", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销添加：重做之后没有加回新增项或状态不对（现在 "
                        + PlaylistOf(form).Count + " 项，状态「" + form.StatusText + "」）");
                return false;
            }

            form.Close();
            PumpMessages(200);
            return true;
        }

        /// <summary>清空撤销：原顺序、不选中、当前项 -1；清空后添加是新的一步，不清掉清空历史。</summary>
        private static bool CheckUndoClear(string[] paths, string extra)
        {
            using var form = new 播放器.MainForm(paths);
            form.Show();
            PumpMessages(500);

            var list = Find(form, "listViewPlaylist") as ListView;

            if (list == null)
            {
                Log(40, "播放列表撤销清空：找不到 listViewPlaylist");
                return false;
            }

            var menu = list.ContextMenuStrip;
            var undo = MenuItem(menu, "cmsUndo");

            if (undo == null)
            {
                Log(40, "播放列表撤销清空：右键菜单里缺 cmsUndo");
                return false;
            }

            SelectRows(list, 1, 3);
            PumpMessages(100);

            form.ClearPlaylistForTest();
            PumpMessages(300);

            if (PlaylistOf(form).Count != 0 || list.Items.Count != 0)
            {
                Log(40, "播放列表撤销清空：清空之后列表不是空的（模型 "
                        + PlaylistOf(form).Count + " 项 / 界面 " + list.Items.Count + " 行）");
                return false;
            }

            form.UpdatePlaylistSelectionMenuForTest();

            if (!undo.Enabled || !undo.Text.Contains("撤销清空", StringComparison.Ordinal)
                || !undo.Text.Contains("6 项", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销清空：清空之后菜单没有可撤销的 6 项（现在「"
                        + undo.Text + "」，可点=" + undo.Enabled + "）");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(400);

            if (!PlaylistOf(form).GetPaths().SequenceEqual(paths))
            {
                Log(40, "播放列表撤销清空：Ctrl+Z 之后顺序不是原来的（现在 ["
                        + string.Join(",", PlaylistOf(form).GetPaths().Select(Path.GetFileName)) + "]）");
                return false;
            }

            if (form.SelectedPlaylistIndicesForTest.Count != 0)
            {
                Log(40, "播放列表撤销清空：撤销之后不该选中任何行（现在 ["
                        + string.Join(",", form.SelectedPlaylistIndicesForTest) + "]）");
                return false;
            }

            if (PlaylistOf(form).CurrentIndex != -1)
            {
                Log(40, "播放列表撤销清空：撤销之后当前项应为 -1（现在 "
                        + PlaylistOf(form).CurrentIndex + "）");
                return false;
            }

            if (form.CanUndoPlaylistEditForTest)
            {
                Log(40, "播放列表撤销清空：撤销完之后历史还在（会让人以为还能再撤一次）");
                return false;
            }

            if (!form.StatusText.Contains("已撤销清空", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销清空：状态栏没有说清撤销结果（现在「"
                        + form.StatusText + "」）");
                return false;
            }

            // 重做清空，再撤销回来，验证清空也能来回。
            form.HandlePlaylistKeyForTest(Keys.Y, control: true);
            PumpMessages(300);

            if (PlaylistOf(form).Count != 0
                || !form.StatusText.Contains("已重做清空", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销清空：重做清空没有清掉列表或状态不对（现在 "
                        + PlaylistOf(form).Count + " 项，状态「" + form.StatusText + "」）");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(300);

            if (!PlaylistOf(form).GetPaths().SequenceEqual(paths)) return false;

            // 清空后加文件：添加是**新的一步**，不会把清空历史清掉。
            form.ClearPlaylistForTest();
            PumpMessages(250);

            form.AddPathsForTest(new[] { extra });
            PumpMessages(350);

            if (PlaylistOf(form).Count != 1 || PlaylistOf(form).GetPaths()[0] != extra)
            {
                Log(40, "播放列表撤销清空：清空后添加没有变成 1 项");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(300);

            if (PlaylistOf(form).Count != 0
                || !form.StatusText.Contains("已撤销添加", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销清空：清空后添加再撤销没有回到空列表（现在 "
                        + PlaylistOf(form).Count + " 项，状态「" + form.StatusText + "」）");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(300);

            if (!PlaylistOf(form).GetPaths().SequenceEqual(paths)
                || !form.StatusText.Contains("已撤销清空", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销清空：再撤销一次没有恢复清空前的 6 项（现在 "
                        + PlaylistOf(form).Count + " 项，状态「" + form.StatusText + "」）");
                return false;
            }

            form.Close();
            PumpMessages(200);
            return true;
        }

        /// <summary>
        /// 1.34.0 / 1.35.0：多级撤销 / 重做。两次移除 → 撤销两次 → 重做两次；
        /// 添加记成单独一步并清掉重做；9 次移除只保留 8 步；清空也能重做。
        /// </summary>
        private static bool CheckUndoMultiLevel(string root, string[] paths, string extra)
        {
            var extra2 = Path.Combine(root, "edit-8.wav");
            var extra3 = Path.Combine(root, "edit-9.wav");
            var extra4 = Path.Combine(root, "edit-10.wav");

            WriteWav(extra2, seconds: 10, frequency: 600);
            WriteWav(extra3, seconds: 10, frequency: 620);
            WriteWav(extra4, seconds: 10, frequency: 640);

            var all = paths.Concat(new[] { extra, extra2, extra3 }).ToArray();

            using (var form = new 播放器.MainForm(all))
            {
                form.Show();
                PumpMessages(500);

                var list = Find(form, "listViewPlaylist") as ListView;
                var menu = list?.ContextMenuStrip;
                var remove = menu == null ? null : MenuItem(menu, "cmsRemove");
                var undo = menu == null ? null : MenuItem(menu, "cmsUndo");
                var redo = menu == null ? null : MenuItem(menu, "cmsRedo");

                if (list == null || remove == null || undo == null || redo == null)
                {
                    Log(40, "多级撤销：找不到列表 / cmsRemove / cmsUndo / cmsRedo");
                    return false;
                }

                SelectRows(list, 1);
                PumpMessages(80);
                remove.PerformClick();
                PumpMessages(180);

                SelectRows(list, 1);
                PumpMessages(80);
                remove.PerformClick();
                PumpMessages(180);

                var afterTwo = PlaylistOf(form).GetPaths();

                form.UpdatePlaylistSelectionMenuForTest();

                if (form.PlaylistUndoDepthForTest != 2 || form.PlaylistRedoDepthForTest != 0)
                {
                    Log(40, $"多级撤销：两次移除之后栈深度不对（撤销 {form.PlaylistUndoDepthForTest}、重做 {form.PlaylistRedoDepthForTest}）");
                    return false;
                }

                if (!undo.Enabled || !undo.Text.Contains("共 2 步", StringComparison.Ordinal) || redo.Enabled)
                {
                    Log(40, $"多级撤销：菜单没有写出两步（「{undo.Text}」，重做可点={redo.Enabled}）");
                    return false;
                }

                form.HandlePlaylistKeyForTest(Keys.Z, control: true);
                PumpMessages(220);

                form.HandlePlaylistKeyForTest(Keys.Z, control: true);
                PumpMessages(220);

                if (!PlaylistOf(form).GetPaths().SequenceEqual(all))
                {
                    Log(40, "多级撤销：Ctrl+Z 两次之后顺序不是原来的（现在 ["
                            + string.Join(",", PlaylistOf(form).GetPaths().Select(Path.GetFileName)) + "]）");
                    return false;
                }

                if (form.PlaylistUndoDepthForTest != 0 || form.PlaylistRedoDepthForTest != 2)
                {
                    Log(40, $"多级撤销：撤销两次之后栈深度不对（撤销 {form.PlaylistUndoDepthForTest}、重做 {form.PlaylistRedoDepthForTest}）");
                    return false;
                }

                form.HandlePlaylistKeyForTest(Keys.Y, control: true);
                PumpMessages(220);

                form.HandlePlaylistKeyForTest(Keys.Y, control: true);
                PumpMessages(220);

                if (!PlaylistOf(form).GetPaths().SequenceEqual(afterTwo))
                {
                    Log(40, "多级撤销：Ctrl+Y 两次之后没有回到两次移除后的状态");
                    return false;
                }

                if (form.PlaylistUndoDepthForTest != 2 || form.PlaylistRedoDepthForTest != 0)
                {
                    Log(40, $"多级撤销：重做两次之后栈深度不对（撤销 {form.PlaylistUndoDepthForTest}、重做 {form.PlaylistRedoDepthForTest}）");
                    return false;
                }

                // 撤销一次之后加文件：添加是**新的一步**，清掉重做栈但保留更早的撤销。
                form.HandlePlaylistKeyForTest(Keys.Z, control: true);
                PumpMessages(180);

                form.AddPathsForTest(new[] { extra4 });
                PumpMessages(220);

                if (!form.CanUndoPlaylistEditForTest || form.CanRedoPlaylistEditForTest)
                {
                    Log(40, "多级撤销：添加新文件之后没有记成一步，或重做栈没有清空");
                    return false;
                }

                var countAfterAdd = PlaylistOf(form).Count;

                form.HandlePlaylistKeyForTest(Keys.Z, control: true);
                PumpMessages(220);

                if (PlaylistOf(form).Count != countAfterAdd - 1
                    || PlaylistOf(form).GetPaths().Contains(extra4)
                    || !form.StatusText.Contains("已撤销添加", StringComparison.Ordinal))
                {
                    Log(40, "多级撤销：添加之后撤销没有去掉新增项（现在 "
                            + PlaylistOf(form).Count + " 项，状态「" + form.StatusText + "」）");
                    return false;
                }

                if (!form.CanRedoPlaylistEditForTest)
                {
                    Log(40, "多级撤销：撤销添加之后不能重做");
                    return false;
                }

                form.Close();
                PumpMessages(150);
            }

            // 上限：9 次移除只留 8 步；撤销 8 次后最早那一步不可再撤
            using (var capForm = new 播放器.MainForm(all))
            {
                capForm.Show();
                PumpMessages(400);

                var list = Find(capForm, "listViewPlaylist") as ListView;
                var remove = list?.ContextMenuStrip == null ? null : MenuItem(list.ContextMenuStrip, "cmsRemove");

                if (list == null || remove == null)
                {
                    Log(40, "多级撤销：上限检查找不到列表 / cmsRemove");
                    return false;
                }

                for (var i = 0; i < 9; i++)
                {
                    SelectRows(list, 0);
                    PumpMessages(60);
                    remove.PerformClick();
                    PumpMessages(100);
                }

                if (capForm.PlaylistUndoDepthForTest != 8)
                {
                    Log(40, $"多级撤销：9 次移除之后撤销栈是 {capForm.PlaylistUndoDepthForTest}，期望上限 8");
                    return false;
                }

                for (var i = 0; i < 8; i++)
                {
                    capForm.HandlePlaylistKeyForTest(Keys.Z, control: true);
                    PumpMessages(120);
                }

                if (PlaylistOf(capForm).Count != 8 || capForm.CanUndoPlaylistEditForTest)
                {
                    Log(40, $"多级撤销：撤销 8 步之后列表 {PlaylistOf(capForm).Count} 项，"
                            + $"还能再撤={capForm.CanUndoPlaylistEditForTest}（期望恢复 8 项、不能再撤）");
                    return false;
                }

                capForm.Close();
                PumpMessages(150);
            }

            // 清空也能重做：清空 → 撤销 → 重做 → 再撤销
            using (var clearForm = new 播放器.MainForm(paths.Take(3).ToArray()))
            {
                clearForm.Show();
                PumpMessages(400);

                clearForm.ClearPlaylistForTest();
                PumpMessages(180);

                if (PlaylistOf(clearForm).Count != 0) return ClearMultiLevelFail("清空之后列表不是空的");

                clearForm.HandlePlaylistKeyForTest(Keys.Z, control: true);
                PumpMessages(180);

                if (PlaylistOf(clearForm).Count != 3) return ClearMultiLevelFail("撤销清空没有恢复 3 项");

                clearForm.HandlePlaylistKeyForTest(Keys.Y, control: true);
                PumpMessages(180);

                if (PlaylistOf(clearForm).Count != 0) return ClearMultiLevelFail("重做清空没有清掉列表");

                clearForm.HandlePlaylistKeyForTest(Keys.Z, control: true);
                PumpMessages(180);

                if (PlaylistOf(clearForm).Count != 3) return ClearMultiLevelFail("重做之后再撤销没有恢复 3 项");

                clearForm.Close();
                PumpMessages(150);
            }

            Log(40, "多级撤销正常：最多 8 步、Ctrl+Z / Ctrl+Y、菜单写明步数、添加记成一步并清重做、清空可重做");
            return true;
        }

        private static bool ClearMultiLevelFail(string message)
        {
            Log(40, "多级撤销：" + message);
            return false;
        }

        /// <summary>纯模型：块移动 / 还原之后当前项都还是同一个对象（不靠"路径刚好一样"）。</summary>
        private static bool CheckPlaylistModel()
        {
            var model = new Playlist();

            for (var i = 0; i < 6; i++)
                model.Add("model-" + i + ".wav");

            model.SetCurrent(4);

            var moved = model.MoveMany(new[] { 1, 3 }, 6);

            if (!moved.SequenceEqual(new[] { 4, 5 })
                || !model.Current!.FilePath.EndsWith("model-4.wav", StringComparison.Ordinal)
                || model.CurrentIndex != 2)
            {
                Log(40, "播放列表整批移动：模型 MoveMany 之后当前项 / 返回索引不对（当前 "
                        + model.CurrentIndex + "，返回 [" + string.Join(",", moved) + "]）");
                return false;
            }

            var currentInside = new Playlist();

            for (var i = 0; i < 6; i++)
                currentInside.Add("inside-" + i + ".wav");

            currentInside.SetCurrent(3);
            currentInside.MoveMany(new[] { 1, 3 }, 6);

            if (currentInside.CurrentIndex != 5
                || !currentInside.Current!.FilePath.EndsWith("inside-3.wav", StringComparison.Ordinal))
            {
                Log(40, "播放列表整批移动：当前项在块里时没有按引用跟到新位置（现在 "
                        + currentInside.CurrentIndex + "）");
                return false;
            }

            // 还原：把刚才移到末尾的两项删掉，再按最终位置插回去；当前项不能被弄丢。
            var restoreItems = new[] { model.Items[4], model.Items[5] };
            model.RemoveMany(new[] { 4, 5 });

            if (model.CurrentIndex != 2)
            {
                Log(40, "播放列表整批移动：删除块之后当前项索引不对（现在 " + model.CurrentIndex + "）");
                return false;
            }

            var restored = model.InsertRestored(restoreItems, new[] { 4, 5 });

            if (!restored.SequenceEqual(new[] { 4, 5 })
                || !model.GetPaths().SequenceEqual(new[]
                {
                    "model-0.wav", "model-2.wav", "model-4.wav",
                    "model-5.wav", "model-1.wav", "model-3.wav"
                })
                || model.CurrentIndex != 2
                || !model.Current!.FilePath.EndsWith("model-4.wav", StringComparison.Ordinal))
            {
                Log(40, "播放列表整批移动：InsertRestored 没有按最终位置放回（现在 ["
                        + string.Join(",", model.GetPaths()) + "]，当前 " + model.CurrentIndex + "）");
                return false;
            }

            return true;
        }
    }
}

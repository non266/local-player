// 播放列表整批移动与撤销（1.32.0）：上移 / 下移 / 拖动按块走，Ctrl+Z 放回最近一次移除。
//
// 1.31.0 把 MultiSelect 打开了，但上移 / 下移 / 拖动仍只认一项；批量删除也没有撤销。
// 这一组钉住"块语义"（相对顺序不变、当前项按引用重算）与"撤销 / 重做"：
// 1.34.0 起是双栈最多 8 步，别的内容一变就两栈一起作废。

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
                        + "重做 / 清空撤销 / 上限 8 步 / 内容变化失效");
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

        /// <summary>撤销：一级、原位置、选中恢复、内容一变就作废。</summary>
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

            if (remove == null || undo == null)
            {
                Log(40, "播放列表撤销移除：右键菜单里缺 cmsRemove / cmsUndo");
                return false;
            }

            form.UpdatePlaylistSelectionMenuForTest();

            if (undo.Enabled)
            {
                Log(40, "播放列表撤销移除：还没删东西时「撤销移除」不该可点");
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

            if (form.CanUndoPlaylistEditForTest)
            {
                Log(40, "播放列表撤销移除：撤销完之后快照还在（会让人以为还能再撤一次）");
                return false;
            }

            if (!form.StatusText.Contains("已撤销移除", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销移除：状态栏没有说清撤销结果（现在「" + form.StatusText + "」）");
                return false;
            }

            // 排序只发 ContentChanged、条数不变：旧快照同样必须作废。
            SelectRows(list, 1, 3);
            PumpMessages(120);
            remove.PerformClick();
            PumpMessages(300);

            if (!form.CanUndoPlaylistEditForTest)
            {
                Log(40, "播放列表撤销移除：第二次移除之后反而没有快照了");
                return false;
            }

            form.ClickPlaylistColumn(1);
            PumpMessages(300);

            if (form.CanUndoPlaylistEditForTest)
            {
                Log(40, "播放列表撤销移除：排序之后旧的撤销快照还在（内容顺序已经变了）");
                return false;
            }

            // 再删一次，然后加一个新文件：条数变了，旧快照也必须作废。
            SelectRows(list, 0, 1);
            PumpMessages(120);
            remove.PerformClick();
            PumpMessages(300);

            if (!form.CanUndoPlaylistEditForTest)
            {
                Log(40, "播放列表撤销移除：第三次移除之后反而没有快照了");
                return false;
            }

            form.AddPathsForTest(new[] { extra });
            PumpMessages(400);

            if (form.CanUndoPlaylistEditForTest)
            {
                Log(40, "播放列表撤销移除：添加新文件之后旧的撤销快照还在（内容已经变了）");
                return false;
            }

            var countBefore = list.Items.Count;
            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(200);

            if (list.Items.Count != countBefore
                || !form.StatusText.Contains("没有可撤销的移除", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销移除：没有快照时 Ctrl+Z 改了列表或没说明（现在 "
                        + list.Items.Count + " 项，状态「" + form.StatusText + "」）");
                return false;
            }

            form.Close();
            PumpMessages(200);
            return true;
        }

        /// <summary>清空撤销：原顺序、不选中、当前项 -1、一级；清空后加文件让快照失效。</summary>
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
                Log(40, "播放列表撤销清空：撤销完之后快照还在（会让人以为还能再撤一次）");
                return false;
            }

            if (!form.StatusText.Contains("已撤销清空", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销清空：状态栏没有说清撤销结果（现在「"
                        + form.StatusText + "」）");
                return false;
            }

            // 清空后加文件：快照必须失效（AddRange 现在也发 ContentChanged）。
            form.ClearPlaylistForTest();
            PumpMessages(300);

            form.AddPathsForTest(new[] { extra });
            PumpMessages(400);
            form.UpdatePlaylistSelectionMenuForTest();

            if (undo.Enabled)
            {
                Log(40, "播放列表撤销清空：清空后加文件，旧的撤销快照还在");
                return false;
            }

            var countBefore = list.Items.Count;
            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(200);

            if (list.Items.Count != countBefore
                || !form.StatusText.Contains("没有可撤销的移除", StringComparison.Ordinal))
            {
                Log(40, "播放列表撤销清空：没有快照时 Ctrl+Z 改了列表或没说明（现在 "
                        + list.Items.Count + " 项，状态「" + form.StatusText + "」）");
                return false;
            }

            form.Close();
            PumpMessages(200);
            return true;
        }

        /// <summary>
        /// 1.34.0：多级撤销 / 重做。两次移除 → 撤销两次 → 重做两次；
        /// 新内容清空重做与撤销；9 次移除只保留 8 步；清空也能重做。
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

                // 撤销一次之后加文件：两个栈都作废
                form.HandlePlaylistKeyForTest(Keys.Z, control: true);
                PumpMessages(180);

                form.AddPathsForTest(new[] { extra4 });
                PumpMessages(220);

                if (form.CanUndoPlaylistEditForTest || form.CanRedoPlaylistEditForTest)
                {
                    Log(40, "多级撤销：添加新文件之后撤销 / 重做栈没有清空");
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

            Log(40, "多级撤销正常：最多 8 步、Ctrl+Z / Ctrl+Y、菜单写明步数、添加新内容清空两栈、清空可重做");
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

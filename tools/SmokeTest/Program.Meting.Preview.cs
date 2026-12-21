// 1.42.0：Meting 结果预览与“只加入所选”。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckMetingPreview()
        {
            const string a = "http://127.0.0.1/a.mp3";
            const string b = "http://127.0.0.1/b.mp3";
            const string c = "http://127.0.0.1/c.mp3";
            const string d = "http://127.0.0.1/d.mp3";

            var json = $$"""
                [
                  {"name":"第一首","artist":"甲","url":"{{a}}"},
                  {"name":"第二首","artist":"乙","url":"{{b}}"},
                  {"name":"第三首","artist":"丙","url":"{{c}}"},
                  {"name":"第四首","artist":"丁","url":"{{d}}"}
                ]
                """;

            var result = Meting.ParseTracks(json);

            if (!result.Ok || result.Tracks.Count != 4)
            {
                Log(41, "Meting 预览：测试结果没有解析出 4 项");
                return false;
            }

            using (var dialog = new 播放器.Ui.MetingResultDialog(result, new[] { a }))
            {
                dialog.Show();
                PumpMessages(120);

                if (!CheckMetingResultGeometry(dialog)) return false;

                if (dialog.SummaryForTest.Contains("返回 4 项", StringComparison.Ordinal) == false ||
                    dialog.SummaryForTest.Contains("1 项已在当前列表", StringComparison.Ordinal) == false)
                {
                    Log(41, "Meting 预览：汇总没有写清返回 / 已在列表（「"
                            + dialog.SummaryForTest + "」）");
                    return false;
                }

                if (dialog.CheckedCountForTest != 4 || !dialog.AddEnabledForTest ||
                    !dialog.ReplaceEnabledForTest)
                {
                    Log(41, "Meting 预览：默认没有全选或两个动作未启用（勾了 "
                            + dialog.CheckedCountForTest + " 项）");
                    return false;
                }

                dialog.SetAllCheckedForTest(false);

                if (dialog.CheckedCountForTest != 0 || dialog.AddEnabledForTest ||
                    dialog.ReplaceEnabledForTest)
                {
                    Log(41, "Meting 预览：全不选之后动作按钮仍可用");
                    return false;
                }

                dialog.SelectNewForTest();

                if (dialog.CheckedCountForTest != 3)
                {
                    Log(41, "Meting 预览：只选可加入没有回到 3 项（现在 "
                            + dialog.CheckedCountForTest + "）");
                    return false;
                }

                dialog.SetAllCheckedForTest(true);
                dialog.ClickAppendForTest();

                if (dialog.SelectedForTest == null || dialog.SelectedForTest.Count != 4)
                {
                    Log(41, "Meting 预览：加入所选没有带出 4 项");
                    return false;
                }

                if (dialog.ChoiceForTest?.Mode != MetingApplyMode.Append)
                {
                    Log(41, "Meting 预览：追加按钮没有交回追加意图");
                    return false;
                }
            }

            using (var dialog = new 播放器.Ui.MetingResultDialog(result, new[] { a }))
            {
                dialog.Show();
                PumpMessages(100);
                dialog.ClickReplaceForTest();

                if (dialog.SelectedForTest == null || dialog.SelectedForTest.Count != 4 ||
                    dialog.ChoiceForTest?.Mode != MetingApplyMode.Replace)
                {
                    Log(41, "Meting 预览：覆盖没有带出已勾选的全部 4 项");
                    return false;
                }
            }

            // 全不选时“加入”不能带出任何条目。
            using (var dialog = new 播放器.Ui.MetingResultDialog(result, Array.Empty<string>()))
            {
                dialog.Show();
                PumpMessages(100);
                dialog.SetAllCheckedForTest(false);
                dialog.AcceptForTest();

                if (dialog.ChoiceForTest != null)
                {
                    Log(41, "Meting 预览：全不选之后仍然带出了条目");
                    return false;
                }
            }

            // 544 条：预览不丢条目，默认全选；追加时仍由主窗体跳过已在列表的那一条。
            var many = new System.Text.StringBuilder("[");

            for (var i = 0; i < 544; i++)
            {
                if (i > 0) many.Append(',');
                many.Append("{\"name\":\"n").Append(i)
                    .Append("\",\"artist\":\"a\",\"url\":\"http://127.0.0.1/")
                    .Append(i).Append(".mp3\"}");
            }

            many.Append(']');

            var manyResult = Meting.ParseTracks(many.ToString());

            if (!manyResult.Ok || manyResult.Tracks.Count != 544)
            {
                Log(41, "Meting 预览：544 条测试结果没有解析出来（"
                        + manyResult.Tracks.Count + "）");
                return false;
            }

            using (var dialog = new 播放器.Ui.MetingResultDialog(
                       manyResult, new[] { manyResult.Tracks[0].Url }))
            {
                if (dialog.CheckedCountForTest != 544)
                {
                    Log(41, "Meting 预览：544 条里默认勾选数不对（"
                            + dialog.CheckedCountForTest + "，期望 544）");
                    return false;
                }

                dialog.SetAllCheckedForTest(true);

                if (!dialog.AddTextForTest.Contains("544", StringComparison.Ordinal))
                {
                    Log(41, "Meting 预览：544 条全选之后加入按钮没有带数量（得到「"
                            + dialog.AddTextForTest + "」）");
                    return false;
                }

                dialog.Dispose();
            }

            return CheckMetingPreviewMainForm(result, a);
        }

        /// <summary>
        /// 底栏几何：计数行必须在按钮上方，按钮文字按当前字体放得下；
        /// 拉大窗口之后右边距不能跑掉。这里直接复现 1.42.0 截图里的两个毛病。
        /// </summary>
        private static bool CheckMetingResultGeometry(MetingResultDialog dialog)
        {
            var scale = dialog.DeviceDpi / 96.0;
            int Scaled(int value) => (int)Math.Round(value * scale);

            var selection = dialog.SelectionBoundsForTest;
            var add = dialog.AddBoundsForTest;
            var replace = dialog.ReplaceBoundsForTest;
            var cancel = dialog.CancelBoundsForTest;
            var selectNew = dialog.SelectNewBoundsForTest;
            var list = dialog.ListBoundsForTest;

            if (selection.Bottom + 1 > selectNew.Top)
            {
                Log(41, "Meting 预览布局：计数行压住了按钮（计数行底 "
                        + selection.Bottom + "，按钮顶 " + selectNew.Top + "）");
                return false;
            }

            if (list.Bottom + 1 > selection.Top)
            {
                Log(41, "Meting 预览布局：列表压住了计数行（列表底 "
                        + list.Bottom + "，计数行顶 " + selection.Top + "）");
                return false;
            }

            foreach (var button in new[] { add, replace, cancel, selectNew })
            {
                if (button.Bottom > dialog.ClientSize.Height || button.Right > dialog.ClientSize.Width)
                {
                    Log(41, "Meting 预览布局：按钮跑出客户区（" + button + "，客户区 "
                            + dialog.ClientSize + "）");
                    return false;
                }
            }

            var maxAdd = "追加所选（" + Meting.MaximumTracks + "）";
            var maxAddWidth = TextRenderer.MeasureText(maxAdd, dialog.Font).Width + Scaled(8);

            if (add.Width < maxAddWidth)
            {
                Log(41, "Meting 预览布局：加入按钮容不下最多 " + Meting.MaximumTracks
                        + " 项（按钮宽 " + add.Width + "，需要 " + maxAddWidth + "）");
                return false;
            }

            var maxReplace = "覆盖当前列表…（" + Meting.MaximumTracks + "）";
            var maxReplaceWidth = TextRenderer.MeasureText(maxReplace, dialog.Font).Width + Scaled(8);

            if (replace.Width < maxReplaceWidth)
            {
                Log(41, "Meting 预览布局：覆盖按钮容不下最多 " + Meting.MaximumTracks
                        + " 项（按钮宽 " + replace.Width + "，需要 " + maxReplaceWidth + "）");
                return false;
            }

            if (replace.Left < add.Right)
            {
                Log(41, "Meting 预览布局：追加 / 覆盖按钮重叠");
                return false;
            }

            if (dialog.ModeHintBoundsForTest.Bottom + 1 > list.Top ||
                dialog.SummaryBoundsForTest.Bottom + 1 > dialog.ModeHintBoundsForTest.Top)
            {
                Log(41, "Meting 预览布局：说明或汇总压住列表 / 彼此重叠");
                return false;
            }

            var addText = TextRenderer.MeasureText(dialog.AddTextForTest, dialog.Font);

            if (add.Width < addText.Width + Scaled(8))
            {
                Log(41, "Meting 预览布局：加入按钮文字被裁（文字宽 " + addText.Width
                        + "，按钮宽 " + add.Width + "）");
                return false;
            }

            if (add.Height < addText.Height + Scaled(6))
            {
                Log(41, "Meting 预览布局：加入按钮文字高度不够（文字高 "
                        + addText.Height + "，按钮高 " + add.Height + "）");
                return false;
            }

            var oldAddRight = add.Right;
            var oldSize = dialog.ClientSize;
            dialog.ClientSize = new Size(
                oldSize.Width + Scaled(120), oldSize.Height + Scaled(80));
            PumpMessages(80);

            if (dialog.AddBoundsForTest.Right <= oldAddRight + Scaled(80))
            {
                Log(41, "Meting 预览布局：拉大窗口之后底栏没有跟着往右贴（旧右 "
                        + oldAddRight + "，新右 " + dialog.AddBoundsForTest.Right + "）");
                return false;
            }

            var cancelRightGap = dialog.ClientSize.Width - dialog.CancelBoundsForTest.Right;

            if (Math.Abs(cancelRightGap - Scaled(14)) > 1)
            {
                Log(41, "Meting 预览布局：拉大之后右边距不是 padding（" + cancelRightGap
                        + "，期望 " + Scaled(14) + "）");
                return false;
            }

            if (dialog.SelectionBoundsForTest.Bottom + 1 > dialog.SelectNewBoundsForTest.Top)
            {
                Log(41, "Meting 预览布局：拉大之后计数行又压住了按钮");
                return false;
            }

            return true;
        }

        private static bool CheckMetingPreviewMainForm(MetingFetchResult result, string existing)
        {
            using var form = new 播放器.MainForm(Array.Empty<string>());

            form.Show();
            PumpMessages(250);

            var added = form.ApplyMetingTracks(new[] { result.Tracks[0] });

            if (added != 1 || form.Playlist.Count != 1 ||
                form.Playlist.Items[0].DisplayName != "第一首 - 甲")
            {
                Log(41, "Meting 预览主窗体：只加入所选的 1 项失败（新增 "
                        + added + "、总数 " + form.Playlist.Count + "）");
                return false;
            }

            const string appName = "全能本地播放器";

            if (form.WindowTitleForTest(existing) != "第一首 - 甲 - " + appName)
            {
                Log(41, "Meting 主窗体标题：没有显示列表里的标题 / 歌手（得到「"
                        + form.WindowTitleForTest(existing) + "」）");
                return false;
            }

            var unknown = "http://127.0.0.1/not-in-list.mp3?token=AbC";

            if (form.WindowTitleForTest(unknown) != unknown + " - " + appName)
            {
                Log(41, "Meting 主窗体标题：列表外网络流没有回退成完整 URL（得到「"
                        + form.WindowTitleForTest(unknown) + "」）");
                return false;
            }

            if (form.Engine.HasMedia)
            {
                Log(41, "Meting 预览主窗体：加入之后不该自动播放");
                return false;
            }

            if (form.ApplyMetingTracks(new[] { result.Tracks[0] }) != 0 ||
                !form.StatusText.Contains("没有新增", StringComparison.Ordinal))
            {
                Log(41, "Meting 预览主窗体：重复选择没有去重 / 没有说明");
                return false;
            }

            if (form.ApplyMetingTracks(Array.Empty<MetingTrack>()) != 0 ||
                !form.StatusText.Contains("没有选中", StringComparison.Ordinal))
            {
                Log(41, "Meting 预览主窗体：空选择没有说明");
                return false;
            }

            if (form.Playlist.Count != 1 ||
                !form.Playlist.Items[0].FilePath.Equals(existing, StringComparison.OrdinalIgnoreCase))
            {
                Log(41, "Meting 预览主窗体：选择流程把别的条目也加进去了");
                return false;
            }

            // 列表里的普通网络流没有标题：必须保留完整 URL（不能走 DisplayName 被扩展名截断）。
            form.Playlist.Add(unknown);

            if (form.WindowTitleForTest(unknown) != unknown + " - " + appName)
            {
                Log(41, "Meting 主窗体标题：无标题网络流被截断了 query（得到「"
                        + form.WindowTitleForTest(unknown) + "」）");
                return false;
            }

            if (form.WindowTitleForTest(@"C:\media\song.mp3") != "song.mp3 - " + appName)
            {
                Log(41, "Meting 主窗体标题：本地文件不再显示文件名（得到「"
                        + form.WindowTitleForTest(@"C:\media\song.mp3") + "」）");
                return false;
            }

            form.Close();
            PumpMessages(120);
            return true;
        }
    }
}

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

                if (dialog.SummaryForTest.Contains("返回 4 项", StringComparison.Ordinal) == false ||
                    dialog.SummaryForTest.Contains("1 项已在当前列表", StringComparison.Ordinal) == false)
                {
                    Log(41, "Meting 预览：汇总没有写清返回 / 已在列表（「"
                            + dialog.SummaryForTest + "」）");
                    return false;
                }

                if (dialog.CheckedCountForTest != 3 || !dialog.AddEnabledForTest)
                {
                    Log(41, "Meting 预览：默认没有只勾选可加入项（勾了 "
                            + dialog.CheckedCountForTest + " 项）");
                    return false;
                }

                dialog.SetAllCheckedForTest(false);

                if (dialog.CheckedCountForTest != 0 || dialog.AddEnabledForTest)
                {
                    Log(41, "Meting 预览：全不选之后加入按钮仍可用");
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
                dialog.AcceptForTest();

                if (dialog.SelectedForTest == null || dialog.SelectedForTest.Count != 4)
                {
                    Log(41, "Meting 预览：加入所选没有带出 4 项");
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

                if (dialog.SelectedForTest != null)
                {
                    Log(41, "Meting 预览：全不选之后仍然带出了条目");
                    return false;
                }
            }

            // 544 条：预览不丢条目，默认只排除已在列表里的那一条。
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
                if (dialog.CheckedCountForTest != 543)
                {
                    Log(41, "Meting 预览：544 条里默认勾选数不对（"
                            + dialog.CheckedCountForTest + "，期望 543）");
                    return false;
                }

                dialog.Dispose();
            }

            return CheckMetingPreviewMainForm(result, a);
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

            form.Close();
            PumpMessages(120);
            return true;
        }
    }
}

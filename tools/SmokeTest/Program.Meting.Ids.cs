using System.Text.Json;
using System.Threading.Tasks;

// 1.48.0：Meting ID 收藏、可选备注、按当前 API 取回后的追加 / 覆盖。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckMetingIds()
        {
            try
            {
                MetingIds.ResetForTest();
                if (!CheckMetingIdsCore()) return false;
                MetingIds.ResetForTest();
                if (!CheckMetingIdsDialogs()) return false;
                MetingIds.ResetForTest();
                if (!CheckMetingIdTransferCore()) return false;
                MetingIds.ResetForTest();
                if (!CheckMetingIdBatchDialog()) return false;
                MetingIds.ResetForTest();
                if (!CheckMetingReplaceMainForm()) return false;
                return true;
            }
            finally
            {
                MetingIds.ResetForTest();
            }
        }

        private static bool CheckMetingIdsCore()
        {
            if (MetingIds.List().Count != 0 || MetingIds.LoadError != null)
            {
                Log(41, "Meting 收藏：空目录不应读到记录或错误");
                return false;
            }

            var first = MetingIds.Save(
                MetingServer.Netease, MetingKind.Song, "591321", "  晴天  周杰伦  ");

            if (!first.Ok || !first.Created || first.Entry == null ||
                first.Entry.Id != "591321" || first.Entry.Note != "晴天  周杰伦")
            {
                Log(41, "Meting 收藏：首条保存结果不对（" + first.Error + "）");
                return false;
            }

            var second = MetingIds.Save(
                MetingServer.Tencent, MetingKind.Playlist, "abcD_12", "");

            if (!second.Ok || !second.Created || MetingIds.List().Count != 2 ||
                MetingIds.List()[0].Id != "abcD_12")
            {
                Log(41, "Meting 收藏：新保存没有排在最前，或 QQ 歌单 ID 没有保留大小写");
                return false;
            }

            var again = MetingIds.Save(
                MetingServer.Tencent, MetingKind.Playlist, "abcD_12", "通勤");

            if (!again.Ok || again.Created || MetingIds.List().Count != 2 ||
                MetingIds.List()[0].Note != "通勤")
            {
                Log(41, "Meting 收藏：同键再次保存产生了重复或没有更新备注");
                return false;
            }

            if (!MetingIds.Save(MetingServer.Tencent, MetingKind.Song, "abcD_12", "单曲").Ok ||
                !MetingIds.Save(MetingServer.Netease, MetingKind.Song, "abcD_12", "同名不同平台").Ok ||
                MetingIds.List().Count != 4)
            {
                Log(41, "Meting 收藏：同 ID 的不同平台 / 类型没有分开保存");
                return false;
            }

            MetingIds.ReloadForTest();
            var loaded = MetingIds.List();

            if (loaded.Count != 4 || loaded[0].Server != MetingServer.Netease ||
                loaded[0].Note != "同名不同平台" ||
                loaded.Any(item => item.Id == "abcD_12" && item.Kind == MetingKind.Playlist &&
                                   item.Server == MetingServer.Tencent && item.Note != "通勤"))
            {
                Log(41, "Meting 收藏：重新读盘后内容 / 顺序丢失");
                return false;
            }

            if (MetingIds.Search("周杰伦").Count != 1 ||
                MetingIds.Search("QQ").Count != 2 ||
                MetingIds.Search("歌单").Count != 1 ||
                MetingIds.Search("abcD").Count != 3 ||
                MetingIds.Search("找不到这个").Count != 0)
            {
                Log(41, "Meting 收藏：本机搜索没有匹配备注 / 平台 / 类型 / ID");
                return false;
            }

            var beforeUpdate = loaded.Select(item => item.Id + "|" + item.Kind + "|" + item.Server).ToArray();
            var updated = MetingIds.UpdateNote(MetingServer.Tencent, MetingKind.Playlist, "abcD_12", "");
            var afterUpdate = MetingIds.List();

            if (!updated.Ok ||
                afterUpdate.First(item => item.Server == MetingServer.Tencent &&
                                         item.Kind == MetingKind.Playlist &&
                                         item.Id == "abcD_12").Note != "" ||
                !afterUpdate.Select(item => item.Id + "|" + item.Kind + "|" + item.Server)
                    .SequenceEqual(beforeUpdate))
            {
                Log(41, "Meting 收藏：清空备注失败或改了保存顺序");
                return false;
            }

            if (!MetingIds.TryNormalizeNote(" 甲\r\n乙\t丙 ", out var note, out _) || note != "甲 乙 丙" ||
                !MetingIds.TryNormalizeNote(null, out var empty, out _) || empty.Length != 0 ||
                MetingIds.TryNormalizeNote("甲\u0001乙", out _, out _) ||
                MetingIds.TryNormalizeNote(new string('备', MetingIds.MaximumNoteLength + 1), out _, out _) ||
                !MetingIds.TryNormalizeNote(
                    new string('备', MetingIds.MaximumNoteLength), out _, out _))
            {
                Log(41, "Meting 收藏：备注的单行 / 控制字符 / 200 字上限校验不对");
                return false;
            }

            if (MetingIds.Save(MetingServer.Netease, MetingKind.Song, "https://music.163.com/song?id=1", "x").Ok ||
                MetingIds.Save(MetingServer.Netease, MetingKind.Song, "", "x").Ok ||
                MetingIds.Delete(MetingServer.Netease, MetingKind.Song, "missing").Ok)
            {
                Log(41, "Meting 收藏：非法 ID 或删除不存在记录却报告成功");
                return false;
            }

            var json = File.ReadAllText(MetingIds.FilePath);

            if (!json.Contains("\"server\": \"netease\"", StringComparison.Ordinal) ||
                !json.Contains("\"kind\": \"playlist\"", StringComparison.Ordinal) ||
                json.Contains("https://", StringComparison.Ordinal) ||
                json.Contains("token", StringComparison.OrdinalIgnoreCase))
            {
                Log(41, "Meting 收藏：JSON 字段不对，或把链接 / API 信息写进了文件");
                return false;
            }

            using (var document = JsonDocument.Parse(json))
            {
                foreach (var item in document.RootElement.GetProperty("entries").EnumerateArray())
                {
                    var names = item.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray();
                    if (!names.SequenceEqual(new[] { "id", "kind", "note", "server" }))
                    {
                        Log(41, "Meting 收藏：文件里出现了平台 / 类型 / ID / 备注之外的字段");
                        return false;
                    }
                }
            }

            var removed = MetingIds.Delete(MetingServer.Netease, MetingKind.Song, "abcD_12");
            MetingIds.ReloadForTest();

            if (!removed.Ok || MetingIds.List().Count != 3 ||
                MetingIds.List().Any(item => item.Server == MetingServer.Netease &&
                                             item.Kind == MetingKind.Song && item.Id == "abcD_12"))
            {
                Log(41, "Meting 收藏：删除一条失败或删掉了同号的其它记录");
                return false;
            }

            // 损坏 / 不认识的版本必须保持原文件不动。
            const string broken = "{ this is not json";
            File.WriteAllText(MetingIds.FilePath, broken);
            MetingIds.ReloadForTest();

            if (MetingIds.LoadError == null || MetingIds.List().Count != 0 ||
                MetingIds.Save(MetingServer.Netease, MetingKind.Song, "7", "不应保存").Ok ||
                File.ReadAllText(MetingIds.FilePath) != broken)
            {
                Log(41, "Meting 收藏：损坏文件被覆盖，或仍允许保存");
                return false;
            }

            const string future = "{\"v\":99,\"entries\":[]}";
            File.WriteAllText(MetingIds.FilePath, future);
            MetingIds.ReloadForTest();

            if (MetingIds.LoadError == null || MetingIds.Delete(MetingServer.Netease, MetingKind.Song, "7").Ok ||
                File.ReadAllText(MetingIds.FilePath) != future)
            {
                Log(41, "Meting 收藏：未知版本的文件被覆盖，或仍允许删除");
                return false;
            }

            // 共用一个文件时，个别坏记录跳过，其余有效且保存后清掉坏项。
            var partial = "{\"v\":1,\"entries\":[" +
                          "{\"server\":\"netease\",\"kind\":\"song\",\"id\":\"123\",\"note\":\"留下\"}," +
                          "{\"server\":\"bogus\",\"kind\":\"song\",\"id\":\"456\",\"note\":\"坏平台\"}," +
                          "{\"server\":\"netease\",\"kind\":\"playlist\",\"id\":\"bad id\",\"note\":\"坏ID\"}]}";
            File.WriteAllText(MetingIds.FilePath, partial);
            MetingIds.ReloadForTest();

            if (MetingIds.LoadError != null || MetingIds.List().Count != 1 ||
                MetingIds.LoadWarning.Length == 0 ||
                !MetingIds.Save(MetingServer.Netease, MetingKind.Song, "789", "新").Ok ||
                MetingIds.LoadWarning.Length != 0 || MetingIds.List().Count != 2)
            {
                Log(41, "Meting 收藏：无效记录没有跳过 / 报告，或有效记录没保住");
                return false;
            }

            // 500 条上限：满时拒绝新增，已有记录的备注更新仍允许。
            var full = new StringBuilder("{\"v\":1,\"entries\":[");

            for (var i = 0; i < MetingIds.MaximumEntries; i++)
            {
                if (i > 0) full.Append(',');
                full.Append("{\"server\":\"netease\",\"kind\":\"song\",\"id\":\"full")
                    .Append(i).Append("\",\"note\":\"\"}");
            }

            full.Append("]}");
            File.WriteAllText(MetingIds.FilePath, full.ToString());
            MetingIds.ReloadForTest();

            var blocked = MetingIds.Save(MetingServer.Netease, MetingKind.Song, "overflow", "满");

            if (blocked.Ok || !blocked.Error.Contains("上限", StringComparison.Ordinal) ||
                MetingIds.List().Count != MetingIds.MaximumEntries ||
                !MetingIds.UpdateNote(MetingServer.Netease, MetingKind.Song, "full0", "仍可改").Ok ||
                MetingIds.List().First(item => item.Id == "full0").Note != "仍可改")
            {
                Log(41, "Meting 收藏：达到 500 条后的拒绝 / 更新规则不对");
                return false;
            }

            Log(41, "Meting 收藏规则正常：四种平台类型、去重更新、备注边界、搜索、删除、"
                    + "损坏文件保护、500 条上限与仅四项 JSON");
            return true;
        }

        private static bool CheckMetingIdsDialogs()
        {
            if (!CheckMetingDialogWithSavedFieldsGeometry()) return false;

            using (var dialog = new MetingDialog(null))
            {
                dialog.SetFieldsForTest(
                    null, MetingServer.Tencent, MetingKind.Playlist, "qc_7788");
                dialog.SetNoteForTest("  通勤\n歌单  ");
                dialog.SaveIdForTestAsync().GetAwaiter().GetResult();

                if (dialog.ResultForTest != null ||
                    !dialog.DetectedForTest.Contains("已保存", StringComparison.Ordinal) ||
                    MetingIds.List().Count != 1 || dialog.NoteForTest != "通勤 歌单" ||
                    dialog.ErrorForTest.Length != 0)
                {
                    Log(41, "Meting 保存窗口：没有 API 地址时纯 ID 保存失败、备注不对或窗口被关闭（"
                            + dialog.ErrorForTest + "）");
                    return false;
                }

                dialog.SetFieldsForTest(
                    null, MetingServer.Tencent, MetingKind.Playlist, "qc_7788");
                dialog.SetNoteForTest("新备注");
                dialog.SaveIdForTestAsync().GetAwaiter().GetResult();

                if (MetingIds.List().Count != 1 || MetingIds.List()[0].Note != "新备注" ||
                    dialog.NoteForTest != "新备注")
                {
                    Log(41, "Meting 保存窗口：再次保存没有只更新备注");
                    return false;
                }

                var stored = MetingIds.List()[0];
                dialog.UseSavedIdForTest(stored);

                if (dialog.NoteForTest != "新备注" || dialog.ResultForTest != null ||
                    dialog.SaveEnabledForTest == false || dialog.ManageEnabledForTest == false)
                {
                    Log(41, "Meting 保存窗口：回填已保存 ID 改了请求状态或禁用按钮");
                    return false;
                }
            }

            // 短链只有按保存按钮时才展开；成功只入库规范化 ID，失败 / 调用取消不入库。
            MetingIds.ResetForTest();

            const string finalUrl = "https://music.163.com/song?id=424242";
            if (!Meting.TryParseReference(
                    finalUrl, MetingServer.Netease, MetingKind.Song, out var reference, out _) ||
                reference == null)
            {
                Log(41, "Meting 保存窗口：短链测试的最终链接解析失败");
                return false;
            }

            using (var dialog = new MetingDialog(null))
            {
                dialog.ShortLinkResolver = (text, token) =>
                    Task.FromResult(MetingShortLinkResult.Success(finalUrl, reference));
                dialog.SetFieldsForTest(
                    null, MetingServer.Netease, MetingKind.Song, "https://163cn.tv/test");
                dialog.SetNoteForTest("短链备注");
                dialog.SaveIdForTestAsync().GetAwaiter().GetResult();

                if (MetingIds.List().Count != 1 || MetingIds.List()[0].Id != "424242" ||
                    MetingIds.List()[0].Note != "短链备注" ||
                    dialog.ResultForTest != null)
                {
                    Log(41, "Meting 保存窗口：短链展开后没有保存规范化 ID（" + dialog.ErrorForTest + "）");
                    return false;
                }
            }

            using (var dialog = new MetingDialog(null))
            {
                dialog.ShortLinkResolver = (text, token) =>
                    Task.FromResult(MetingShortLinkResult.Fail("短链展开失败：测试"));
                dialog.SetFieldsForTest(
                    null, MetingServer.Netease, MetingKind.Song, "https://163cn.tv/test");
                dialog.SaveIdForTestAsync().GetAwaiter().GetResult();

                if (MetingIds.List().Count != 1 ||
                    !dialog.ErrorForTest.Contains("短链展开失败", StringComparison.Ordinal))
                {
                    Log(41, "Meting 保存窗口：短链展开失败仍写入收藏或没显示原因");
                    return false;
                }
            }

            using (var dialog = new MetingDialog(null))
            {
                dialog.SetFieldsForTest(
                    null, MetingServer.Netease, MetingKind.Song, "too-long-note");
                dialog.SetNoteForTest(new string('备', MetingIds.MaximumNoteLength + 1));
                dialog.SaveIdForTestAsync().GetAwaiter().GetResult();

                if (MetingIds.List().Count != 1 ||
                    !dialog.ErrorForTest.Contains("备注太长", StringComparison.Ordinal))
                {
                    Log(41, "Meting 保存窗口：超长备注被静默截断或照常保存");
                    return false;
                }
            }

            using (var note = new MetingNoteDialog(" 甲\n乙 "))
            {
                note.AcceptForTest();
                if (note.ResultForTest != "甲 乙")
                {
                    Log(41, "Meting 备注窗口：没有按单行规则返回备注");
                    return false;
                }
            }

            using (var note = new MetingNoteDialog("非空备注"))
            {
                note.SetNoteForTest("");
                note.AcceptForTest();
                if (note.ResultForTest == null || note.ResultForTest.Length != 0)
                {
                    Log(41, "Meting 备注窗口：空串没有作为清除备注返回");
                    return false;
                }
            }

            // 管理窗口：搜索、回填、改备注、删除都不需要联网。
            MetingIds.ResetForTest();
            MetingIds.Save(MetingServer.Netease, MetingKind.Song, "111", "早晨 甲");
            MetingIds.Save(MetingServer.Tencent, MetingKind.Playlist, "222", "通勤 乙");
            MetingIds.Save(MetingServer.Netease, MetingKind.Playlist, "333", "");

            using (var manager = new MetingIdsDialog())
            {
                manager.Show();
                PumpMessages(120);

                if (manager.RowCountForTest != 3 ||
                    !manager.SummaryForTest.Contains("显示 3 条", StringComparison.Ordinal) ||
                    manager.UseEnabledForTest || manager.EditEnabledForTest ||
                    manager.DeleteEnabledForTest || manager.DeleteSelectedForTest())
                {
                    Log(41, "Meting ID 管理：空选择状态或三行列表不对");
                    return false;
                }

                manager.SetSearchForTest("通勤");
                if (manager.RowCountForTest != 1 ||
                    manager.IndexOfForTest(MetingServer.Tencent, MetingKind.Playlist, "222") != 0)
                {
                    Log(41, "Meting ID 管理：按备注搜索失败");
                    return false;
                }

                manager.SetSearchForTest("QQ");
                if (manager.RowCountForTest != 1)
                {
                    Log(41, "Meting ID 管理：按平台显示名搜索失败");
                    return false;
                }

                manager.SetSearchForTest("333");
                if (manager.RowCountForTest != 1)
                {
                    Log(41, "Meting ID 管理：按 ID 搜索失败");
                    return false;
                }

                manager.SetSearchForTest("不可能找到");
                if (manager.RowCountForTest != 0)
                {
                    Log(41, "Meting ID 管理：无匹配时仍显示行");
                    return false;
                }

                manager.SetSearchForTest("");
                manager.SelectRowForTest(1);

                if (!manager.UseEnabledForTest || !manager.EditEnabledForTest ||
                    !manager.DeleteEnabledForTest)
                {
                    Log(41, "Meting ID 管理：选中一条后按钮仍禁用");
                    return false;
                }

                if (!manager.ApplyNoteForTest("改过的备注") ||
                    MetingIds.List().Count != 3 ||
                    MetingIds.List().First(item => item.Id == "222").Note != "改过的备注" ||
                    manager.IndexOfForTest(MetingServer.Tencent, MetingKind.Playlist, "222") != 1)
                {
                    Log(41, "Meting ID 管理：改备注失败、产生新记录或挪了位置");
                    return false;
                }

                if (!manager.DeleteSelectedForTest() || manager.RowCountForTest != 2 ||
                    MetingIds.List().Any(item => item.Id == "222"))
                {
                    Log(41, "Meting ID 管理：删除所选失败或删错");
                    return false;
                }

                manager.SelectRowForTest(0);
                manager.UseSelectedForTest();

                if (manager.ChosenForTest == null || manager.ChosenForTest.Id != "333" ||
                    manager.ChosenForTest.Kind != MetingKind.Playlist)
                {
                    Log(41, "Meting ID 管理：使用所选没有交回正确记录");
                    return false;
                }
            }

            // 文件读不出来时窗口只报告，不重写文件。
            MetingIds.ResetForTest();
            var bad = "{\"v\":1,\"entries\":\"not-array\"}";
            File.WriteAllText(MetingIds.FilePath, bad);
            MetingIds.ReloadForTest();

            using (var manager = new MetingIdsDialog())
            {
                manager.Show();
                PumpMessages(80);
                if (manager.RowCountForTest != 0 ||
                    !manager.ErrorForTest.Contains("无法读取", StringComparison.Ordinal) ||
                    manager.UseEnabledForTest || manager.DeleteEnabledForTest ||
                    manager.ImportEnabledForTest || manager.ExportEnabledForTest ||
                    File.ReadAllText(MetingIds.FilePath) != bad)
                {
                    Log(41, "Meting ID 管理：读取失败时仍可操作或改写了原文件");
                    return false;
                }
            }

            MetingIds.ResetForTest();
            var result = MetingIds.Save(
                MetingServer.Netease, MetingKind.Playlist, "9988", "收藏的歌单");

            if (!result.Ok || result.Entry == null)
            {
                Log(41, "Meting 主窗回归：准备收藏记录失败");
                return false;
            }

            // 回填由主输入窗口的测试入口复用同一私有方法；这里再验一次备注同步。
            using (var input = new MetingDialog(null))
            {
                input.UseSavedIdForTest(result.Entry);

                if (input.NoteForTest != "收藏的歌单" || input.ResultForTest != null)
                {
                    Log(41, "Meting 主窗回归：回填收藏时改了备注或提前发出请求");
                    return false;
                }
            }

            Log(41, "Meting ID 窗口正常：无 API 保存、备注更新 / 清空、短链仅显式展开、"
                    + "管理窗口搜索 / 回填 / 删除与损坏文件报告");
            return true;
        }

        private static bool CheckMetingDialogWithSavedFieldsGeometry()
        {
            using var dialog = new MetingDialog(null);
            dialog.Show();
            PumpMessages(120);

            var scale = dialog.DeviceDpi / 96.0;
            int Scaled(int value) => (int)Math.Round(value * scale);
            var hint = dialog.HintBoundsForTest;
            var note = dialog.NoteBoundsForTest;
            var save = dialog.SaveButtonBoundsForTest;
            var manage = dialog.ManageButtonBoundsForTest;
            var error = dialog.ErrorBoundsForTest;
            var fetch = dialog.FetchButtonBoundsForTest;
            var cancel = dialog.CancelButtonBoundsForTest;
            var client = dialog.ClientSize;

            if (hint.Bottom + 1 > note.Top || note.Bottom + 1 > save.Top ||
                save.Bottom + 1 > error.Top || error.Bottom + 1 > fetch.Top ||
                fetch.Top + 1 < save.Bottom)
            {
                Log(41, "Meting 输入窗口布局：提示 / 备注 / 保存按钮 / 错误行 / 底部按钮互相重叠");
                return false;
            }

            foreach (var bounds in new[] { note, save, manage, fetch, cancel })
            {
                if (bounds.Left < 0 || bounds.Top < 0 || bounds.Right > client.Width ||
                    bounds.Bottom > client.Height || bounds.Width <= 0 || bounds.Height <= 0)
                {
                    Log(41, "Meting 输入窗口布局：控件越界或尺寸不对（" + bounds + "，客户区 "
                            + client + "）");
                    return false;
                }
            }

            if (save.Right + 1 > manage.Left)
            {
                Log(41, "Meting 输入窗口布局：「保存 ID」压住了「管理已保存的 ID…」");
                return false;
            }

            foreach (var pair in new[]
                     {
                         (save, "保存 ID"), (manage, "管理已保存的 ID…"),
                         (fetch, "获取…"), (cancel, "取消")
                     })
            {
                var text = TextRenderer.MeasureText(pair.Item2, dialog.Font);
                if (pair.Item1.Width < text.Width + Scaled(8) ||
                    pair.Item1.Height < text.Height + Scaled(6))
                {
                    Log(41, "Meting 输入窗口布局：按钮文字放不下「" + pair.Item2 + "」");
                    return false;
                }
            }

            return true;
        }

        private static bool CheckMetingReplaceMainForm()
        {
            var id = Guid.NewGuid().ToString("N");
            var name = "Meting 覆盖测试 " + id;
            var stamp = "旧-" + id;
            var oldA = new MetingTrack("zeta " + stamp, "甲", "http://127.0.0.1/" + id + "-old-a.mp3");
            var oldB = new MetingTrack("alpha " + stamp, "乙", "http://127.0.0.1/" + id + "-old-b.mp3");
            var newA = new MetingTrack("新一", "丙", oldA.Url);
            var newB = new MetingTrack("新二", "丁", "http://127.0.0.1/" + id + "-new-b.mp3", "http://127.0.0.1/lrc", "http://127.0.0.1/pic");
            var extra = new MetingTrack("额外", "戊", "http://127.0.0.1/" + id + "-extra.mp3");

            using var form = new 播放器.MainForm(Array.Empty<string>());
            form.Show();
            PumpMessages(350);

            if (form.Playlist.Count != 0)
            {
                Log(41, "Meting 覆盖：主窗体启动时列表不是空的，无法开始隔离测试");
                return false;
            }

            var list = Find(form, "listViewPlaylist") as ListView;
            if (list == null)
            {
                Log(41, "Meting 覆盖：找不到 listViewPlaylist");
                return false;
            }

            if (form.ApplyMetingTracks(new[] { oldA, oldB }) != 2)
            {
                Log(41, "Meting 覆盖：准备旧列表失败");
                return false;
            }

            var oldRefs = form.Playlist.Items.ToArray();
            form.SetCurrentPlaylist(name, modified: false);

            // 先按名称排序、再只显示 alpha；覆盖后筛选与排序都要回到原始状态。
            form.Workspace.ApplySort(PlaylistSortField.Name, descending: false);
            form.ApplyPlaylistFilterForTest("alpha");
            PumpMessages(150);
            var visible = Find(form, "listViewPlaylist") as ListView;
            if (visible == null || visible.Items.Count != 1)
            {
                Log(41, "Meting 覆盖：筛选后的可见行准备失败");
                return false;
            }

            SelectRows(visible, 0);
            PumpMessages(100);
            var selectedBefore = form.SelectedPlaylistIndicesForTest.ToArray();
            var preReplaceRefs = form.Playlist.Items.ToArray();
            var depthBefore = form.PlaylistUndoDepthForTest;
            var replaced = form.ReplaceCurrentPlaylistWithMeting(
                new[] { newA, newB }, skipped: 1, truncated: true, confirm: false);

            if (replaced != 2 || form.Playlist.Count != 2 ||
                form.Playlist.Items[0].FilePath != newA.Url ||
                form.Playlist.Items[1].FilePath != newB.Url ||
                form.Playlist.Items[0].DisplayName != "新一 - 丙" ||
                form.Playlist.Items[0].Artist != "丙" ||
                form.Playlist.Items[1].MetingLyricsUrl != "http://127.0.0.1/lrc" ||
                form.Playlist.Items[1].MetingCoverUrl != "http://127.0.0.1/pic" ||
                ReferenceEquals(form.Playlist.Items[0], oldRefs.First(item => item.FilePath == newA.Url)))
            {
                Log(41, "Meting 覆盖：没有精确换成所选条目，或复用了旧对象 / 丢了标题歌手");
                return false;
            }

            if (ReferenceEquals(form.Playlist.Items[0], oldRefs[0]) ||
                ReferenceEquals(form.Playlist.Items[0], oldRefs[1]) ||
                form.Playlist.Count == 3)
            {
                Log(41, "Meting 覆盖：与旧列表重合的地址被跳过，或旧条目仍在");
                return false;
            }

            if (form.Workspace.Filter.Length != 0 ||
                form.PlaylistSortFieldForTest != PlaylistSortField.AddedOrder ||
                form.PlaylistSortDescendingForTest ||
                form.Engine.HasMedia)
            {
                Log(41, "Meting 覆盖：没有清筛选 / 回原始顺序 / 保持不自动播放");
                return false;
            }

            if (!form.StatusText.Contains("覆盖当前列表", StringComparison.Ordinal) ||
                !form.StatusText.Contains("原 2 项", StringComparison.Ordinal) ||
                !form.StatusText.Contains("Ctrl+Z", StringComparison.Ordinal) ||
                !form.StatusText.Contains("跳过", StringComparison.Ordinal) ||
                !form.StatusText.Contains("只取了前", StringComparison.Ordinal))
            {
                Log(41, "Meting 覆盖：状态栏没有交代替换数量 / 撤销 / 跳过 / 截断（「"
                        + form.StatusText + "」）");
                return false;
            }

            if (!form.Playlists.IsCurrent(name) || !form.Playlists.Modified ||
                PlaylistLibrary.Exists(name))
            {
                Log(41, "Meting 覆盖：歌单关联 / 未保存标记不对，或擅自写了歌单文件");
                return false;
            }

            if (form.PlaylistUndoDepthForTest != depthBefore + 1)
            {
                Log(41, "Meting 覆盖：整步没有只记一条撤销（前 " + depthBefore + "，现在 "
                        + form.PlaylistUndoDepthForTest + "）");
                return false;
            }

            var newRefs = form.Playlist.Items.ToArray();
            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(200);

            if (form.Playlist.Count != 2 ||
                !form.Playlist.Items.Select(item => item.FilePath)
                    .SequenceEqual(preReplaceRefs.Select(item => item.FilePath)) ||
                !form.Playlist.Items.Select((item, i) => ReferenceEquals(item, preReplaceRefs[i])).All(v => v) ||
                form.PlaylistSortFieldForTest != PlaylistSortField.Name ||
                form.SelectedPlaylistIndicesForTest.Count != selectedBefore.Length ||
                !form.SelectedPlaylistIndicesForTest.SequenceEqual(selectedBefore) ||
                form.Engine.HasMedia)
            {
                Log(41, "Meting 覆盖：撤销没有恢复旧条目对象 / 顺序 / 排序 / 选中，或恢复了播放");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Y, control: true);
            PumpMessages(200);

            if (form.Playlist.Count != 2 ||
                !form.Playlist.Items.Select((item, i) => ReferenceEquals(item, newRefs[i])).All(v => v) ||
                form.PlaylistSortFieldForTest != PlaylistSortField.AddedOrder ||
                form.Workspace.Filter.Length != 0 || form.Engine.HasMedia)
            {
                Log(41, "Meting 覆盖：重做没有恢复新条目对象 / 原始顺序 / 清筛选");
                return false;
            }

            // 空选择不执行、不询问、不占历史。
            var prompt = new RecordingReplacePrompter { Answer = PlaylistReplaceAnswer.Cancel };
            form.SetReplacePrompterForTest(prompt);
            form.SetCurrentPlaylist(string.Empty, modified: false);
            var depthBeforeEmpty = form.PlaylistUndoDepthForTest;
            var beforeEmpty = form.Playlist.Items.ToArray();

            if (form.ReplaceCurrentPlaylistWithMeting(Array.Empty<MetingTrack>()) != 0 ||
                form.ReplaceCurrentPlaylistWithMeting(new[] { extra }, confirm: false) != 1)
            {
                Log(41, "Meting 覆盖：空选择 / 跳过确认路径的返回值不对");
                return false;
            }

            // 上面的 confirm:false 是测试专用旁路；重新摆回新列表以验真确认分支。
            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(150);
            form.SetCurrentPlaylist(string.Empty, modified: false);
            var countBeforeCancel = form.Playlist.Count;
            var promptCalls = prompt.Calls;
            var cancelled = form.ReplaceCurrentPlaylistWithMeting(new[] { extra });

            if (cancelled != 0 || prompt.Calls != promptCalls + 1 ||
                prompt.LastPrompt != PlaylistReplacePrompt.NotSavedYet ||
                form.Playlist.Count != countBeforeCancel ||
                !form.StatusText.Contains("已取消覆盖", StringComparison.Ordinal))
            {
                Log(41, "Meting 覆盖：未存歌单的取消询问没有生效 / 状态不对");
                return false;
            }

            form.SetCurrentPlaylist(name, modified: true);
            prompt.Answer = PlaylistReplaceAnswer.Cancel;
            promptCalls = prompt.Calls;

            if (form.ReplaceCurrentPlaylistWithMeting(new[] { extra }) != 0 ||
                prompt.Calls != promptCalls + 1 ||
                prompt.LastPrompt != PlaylistReplacePrompt.UnsavedChanges ||
                form.Playlist.Count != countBeforeCancel)
            {
                Log(41, "Meting 覆盖：命名歌单有未保存改动时没有取消询问");
                return false;
            }

            // 干净命名歌单不再询问、不写盘；覆盖后只是标记未保存。
            form.SetCurrentPlaylist(name, modified: false);
            prompt.Answer = PlaylistReplaceAnswer.Discard;
            promptCalls = prompt.Calls;
            var depthBeforeCleanApply = form.PlaylistUndoDepthForTest;
            var cleanBeforeRefs = form.Playlist.Items.ToArray();
            var cleanReplaced = form.ReplaceCurrentPlaylistWithMeting(new[] { extra });

            if (cleanReplaced != 1 || prompt.Calls != promptCalls ||
                form.Playlist.Count != 1 || form.Playlist.Items[0].FilePath != extra.Url ||
                !form.Playlists.IsCurrent(name) || !form.Playlists.Modified ||
                PlaylistLibrary.Exists(name) ||
                form.PlaylistUndoDepthForTest != depthBeforeCleanApply + 1 ||
                form.Engine.HasMedia)
            {
                Log(41, "Meting 覆盖：干净命名歌单被询问、写盘，或没有保留关联标未保存");
                return false;
            }

            form.HandlePlaylistKeyForTest(Keys.Z, control: true);
            PumpMessages(200);

            if (form.Playlist.Count != cleanBeforeRefs.Length ||
                !form.Playlist.Items.Select((item, i) => ReferenceEquals(item, cleanBeforeRefs[i])).All(v => v) ||
                form.PlaylistUndoDepthForTest != depthBeforeCleanApply)
            {
                Log(41, "Meting 覆盖：清理前的覆盖步骤不能撤销");
                return false;
            }

            // 测试过「命名歌单未保存」分支；关窗前解除命名，免得触发真实关闭确认框。
            form.SetCurrentPlaylist(string.Empty, modified: false);
            form.Close();
            PumpMessages(120);
            Log(41, "Meting 覆盖主窗体正常：精确替换 / 保留重合项、清筛选回顺序、命名关联只标未保存、"
                    + "一步撤销 / 重做、取消与确认分支、空选择不动列表");
            return true;
        }

        private sealed class RecordingReplacePrompter : IPlaylistReplacePrompter
        {
            internal PlaylistReplaceAnswer Answer { get; set; }

            internal int Calls { get; private set; }

            internal PlaylistReplacePrompt LastPrompt { get; private set; }

            public PlaylistReplaceAnswer Ask(
                PlaylistReplacePrompt prompt, PlaylistReplaceContext context)
            {
                Calls++;
                LastPrompt = prompt;
                return Answer;
            }
        }
    }
}

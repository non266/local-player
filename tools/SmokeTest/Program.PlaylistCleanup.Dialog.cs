// 第 42 项：丢失媒体重新定位窗口（1.44.0）。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckRelocateDialog()
        {
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-relocate-dialog-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                var oldRoot = Path.Combine(root, "old");
                var newRoot = Path.Combine(root, "new");
                Directory.CreateDirectory(Path.Combine(newRoot, "sub"));
                Directory.CreateDirectory(Path.Combine(newRoot, "one"));
                Directory.CreateDirectory(Path.Combine(newRoot, "two"));

                File.WriteAllBytes(Path.Combine(newRoot, "sub", "Unique.MP3"), Array.Empty<byte>());
                File.WriteAllBytes(Path.Combine(newRoot, "one", "Dup.WAV"), Array.Empty<byte>());
                File.WriteAllBytes(Path.Combine(newRoot, "two", "Dup.WAV"), Array.Empty<byte>());

                var items = new List<PlaylistItem>
                {
                    new(Path.Combine(oldRoot, "unique.mp3")),
                    new(Path.Combine(oldRoot, "DUP.WAV")),
                    new(Path.Combine(oldRoot, "lonely.mp3"))
                };

                var pickerCalled = 0;

                using (var dialog = new RelocateMediaDialog(
                           items,
                           folderPicker: () =>
                           {
                               pickerCalled++;
                               return newRoot;
                           }))
                {
                    dialog.Show();

                    if (!PumpUntil(() => dialog.MissingLoadedForTest, 5000))
                    {
                        Log(42, "播放列表整理：重新定位窗口 5 秒内没有完成本地缺失检查");
                        return false;
                    }

                    if (!dialog.SummaryForTest.Contains("本地丢失 3 项", StringComparison.Ordinal) ||
                        dialog.ListCountForTest != 3 ||
                        dialog.ApplyEnabledForTest)
                    {
                        Log(42, "播放列表整理：重新定位窗口的缺失摘要 / 行数 / 应用按钮不对（"
                                + dialog.SummaryForTest + "）");
                        return false;
                    }

                    dialog.SearchButtonForTest.PerformClick();

                    if (!PumpUntil(
                            () => !dialog.ScanBusyForTest &&
                                  dialog.StatusForTest.Contains("查找完成", StringComparison.Ordinal),
                            5000))
                    {
                        Log(42, "播放列表整理：重新定位窗口的文件夹扫描没有完成（状态「"
                                + dialog.StatusForTest + "」）");
                        return false;
                    }

                    PumpMessages(120);

                    var rows = dialog.ListForTest.Items.Cast<ListViewItem>().ToList();
                    var unique = rows.FirstOrDefault(row => row.Text == "unique.mp3");
                    var ambiguous = rows.FirstOrDefault(row => row.Text == "DUP.WAV");
                    var notFound = rows.FirstOrDefault(row => row.Text == "lonely.mp3");

                    if (pickerCalled != 1 ||
                        unique == null || !unique.Checked ||
                        !unique.SubItems[2].Text.Contains("Unique.MP3", StringComparison.OrdinalIgnoreCase) ||
                        ambiguous == null || ambiguous.Checked ||
                        !ambiguous.SubItems[2].Text.Contains("同名 2 份", StringComparison.Ordinal) ||
                        notFound == null || notFound.Checked ||
                        notFound.SubItems[2].Text != "未找到" ||
                        !dialog.ApplyEnabledForTest)
                    {
                        Log(42, "播放列表整理：唯一 / 同名多份 / 未找到在窗口里的勾选或状态不对（picker="
                                + pickerCalled
                                + "，行=" + string.Join("|", rows.Select(row =>
                                    row.Text + ":" + row.Checked + ":" + row.SubItems[2].Text))
                                + "，勾选数=" + dialog.CheckedCountForTest
                                + "，应用=" + dialog.ApplyEnabledForTest + "）");
                        return false;
                    }

                    // 同名多份的行不能靠代码 / 用户勾上。
                    ambiguous.Checked = true;

                    if (ambiguous.Checked)
                    {
                        Log(42, "播放列表整理：同名多份的行仍然能被勾选");
                        return false;
                    }

                    if (!dialog.ApplyForTest() ||
                        dialog.SelectedForTest == null ||
                        dialog.SelectedForTest.Count != 1 ||
                        dialog.SelectedForTest[0].Missing.Index != 0)
                    {
                        Log(42, "播放列表整理：窗口应用没有只带出勾选的唯一匹配");
                        return false;
                    }

                    dialog.Close();
                    PumpMessages(100);
                }

                // 没有缺失本地文件：窗口不提供查找 / 应用。
                var present = Path.Combine(root, "present.mp3");
                File.WriteAllBytes(present, Array.Empty<byte>());

                using (var empty = new RelocateMediaDialog(new[] { new PlaylistItem(present) }))
                {
                    empty.Show();

                    if (!PumpUntil(() => empty.MissingLoadedForTest, 5000) ||
                        !empty.SummaryForTest.Contains("没有丢失的本地媒体", StringComparison.Ordinal) ||
                        empty.ListCountForTest != 0 ||
                        empty.ApplyEnabledForTest)
                    {
                        Log(42, "播放列表整理：没有丢失项时窗口仍显示可操作（"
                                + empty.SummaryForTest + "）");
                        return false;
                    }

                    empty.Close();
                    PumpMessages(100);
                }

                // 扫描不完整：列出缺失项但不允许勾选 / 应用。
                var missingOne = new List<PlaylistItem>
                {
                    new(Path.Combine(oldRoot, "unique.mp3"))
                };

                using (var incomplete = new RelocateMediaDialog(
                           missingOne,
                           scanner: (folder, remaining, token, progress) =>
                               new RelocationFolderScan(
                                   new[] { Path.Combine(newRoot, "sub", "Unique.MP3") },
                                   truncated: true, cancelled: false, error: null),
                           folderPicker: () => newRoot))
                {
                    incomplete.Show();

                    if (!PumpUntil(() => incomplete.MissingLoadedForTest, 5000))
                    {
                        Log(42, "播放列表整理：扫描不完整的窗口没有完成缺失检查");
                        return false;
                    }

                    incomplete.SearchButtonForTest.PerformClick();

                    if (!PumpUntil(
                            () => !incomplete.ScanBusyForTest &&
                                  incomplete.StatusForTest.Contains("不完整", StringComparison.Ordinal),
                            5000) ||
                        incomplete.ApplyEnabledForTest ||
                        incomplete.ListForTest.CheckedItems.Count != 0)
                    {
                        Log(42, "播放列表整理：扫描触上限 / 不完整之后仍然允许应用（状态「"
                                + incomplete.StatusForTest + "」）");
                        return false;
                    }

                    incomplete.Close();
                    PumpMessages(100);
                }

                // 运行中再点同一个按钮 = 取消查找；取消后不应用。
                using (var cancel = new RelocateMediaDialog(
                           missingOne,
                           scanner: (folder, remaining, token, progress) =>
                           {
                               while (!token.IsCancellationRequested) Thread.Sleep(10);

                               return new RelocationFolderScan(
                                   Array.Empty<string>(), truncated: false, cancelled: true, error: null);
                           },
                           folderPicker: () => newRoot))
                {
                    cancel.Show();

                    if (!PumpUntil(() => cancel.MissingLoadedForTest, 5000))
                    {
                        Log(42, "播放列表整理：取消查找的窗口没有完成缺失检查");
                        return false;
                    }

                    cancel.SearchButtonForTest.PerformClick();

                    if (!PumpUntil(() => cancel.ScanBusyForTest, 2000))
                    {
                        Log(42, "播放列表整理：取消查找的窗口没有进入扫描");
                        return false;
                    }

                    cancel.SearchButtonForTest.PerformClick();

                    if (!PumpUntil(
                            () => !cancel.ScanBusyForTest &&
                                  cancel.StatusForTest.Contains("已取消查找", StringComparison.Ordinal),
                            5000) ||
                        cancel.ApplyEnabledForTest ||
                        cancel.ListForTest.CheckedItems.Count != 0)
                    {
                        Log(42, "播放列表整理：取消查找之后仍可应用或状态不对（「"
                                + cancel.StatusForTest + "」）");
                        return false;
                    }

                    cancel.Close();
                    PumpMessages(100);
                }

                return true;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }
    }
}

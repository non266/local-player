// 第 42 项：1.45.0 重新定位二期——多搜索文件夹与候选选择的窗口流程。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckRelocationMultiRootDialog()
        {
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-relocate-multi-" + Guid.NewGuid().ToString("N"));
            var a = Path.Combine(root, "A");
            var b = Path.Combine(root, "B");
            var c = Path.Combine(root, "C");
            var empty = Path.Combine(root, "Empty");
            var old = Path.Combine(root, "old");

            foreach (var folder in new[] { a, b, c, empty }) Directory.CreateDirectory(folder);

            var aShared = Path.Combine(a, "shared.wav");
            var aUnique = Path.Combine(a, "unique.mp3");
            var bShared = Path.Combine(b, "shared.wav");
            var cShared = Path.Combine(c, "shared.wav");
            var cUnique = Path.Combine(c, "unique.mp3");

            try
            {
                File.WriteAllBytes(aShared, Array.Empty<byte>());
                File.WriteAllBytes(aUnique, Array.Empty<byte>());
                File.WriteAllBytes(bShared, Array.Empty<byte>());
                File.WriteAllBytes(cShared, Array.Empty<byte>());
                File.WriteAllBytes(cUnique, Array.Empty<byte>());

                var folders = new Queue<string>(new[] { a, a, b, empty, c });
                var items = new List<PlaylistItem>
                {
                    new(Path.Combine(old, "shared.wav")),
                    new(Path.Combine(old, "unique.mp3"))
                };

                using var dialog = new RelocateMediaDialog(
                    items,
                    folderPicker: () => folders.Count > 0 ? folders.Dequeue() : "",
                    candidateChooser: (name, matches) =>
                        name == "shared.wav" ? bShared : null);

                dialog.Show();

                if (!PumpUntil(() => dialog.MissingLoadedForTest, 5000))
                {
                    Log(42, "重新定位窗口：多文件夹测试的缺失检查没有完成");
                    return false;
                }

                if (!dialog.ScopeLabelForTest.Contains("尚未添加", StringComparison.Ordinal) ||
                    dialog.ClearButtonForTest.Enabled)
                {
                    Log(42, "重新定位窗口：初始搜索范围文案或清除按钮状态不对");
                    return false;
                }

                if (!AddRelocationFolderAndWait(dialog, "查找完成", "A"))
                {
                    return false;
                }

                var shared = RowForRelocation(dialog, "shared.wav");
                var unique = RowForRelocation(dialog, "unique.mp3");

                if (dialog.ScopeRootsForTest.Count != 1 ||
                    dialog.ScopeFileCountForTest != 2 ||
                    shared == null || !shared.Checked ||
                    unique == null || !unique.Checked ||
                    !dialog.ScopeLabelForTest.Contains("1 个文件夹", StringComparison.Ordinal))
                {
                    Log(42, "重新定位窗口：第一个目录的候选 / 勾选 / 范围显示不对");
                    return false;
                }

                if (!AddRelocationFolderAndWait(dialog, "已在搜索范围", "重复 A") ||
                    dialog.ScopeRootsForTest.Count != 1 ||
                    dialog.ScopeFileCountForTest != 2)
                {
                    Log(42, "重新定位窗口：重复添加同一目录仍然改变了范围");
                    return false;
                }

                if (!AddRelocationFolderAndWait(dialog, "查找完成", "B"))
                {
                    return false;
                }

                shared = RowForRelocation(dialog, "shared.wav");
                unique = RowForRelocation(dialog, "unique.mp3");

                if (dialog.ScopeRootsForTest.Count != 2 ||
                    dialog.ScopeFileCountForTest != 3 ||
                    shared == null ||
                    shared.Checked ||
                    shared.Tag is not RelocationCandidate ambiguous ||
                    ambiguous.Kind != RelocationMatchKind.Ambiguous ||
                    !shared.SubItems[2].Text.Contains("需手动选择", StringComparison.Ordinal) ||
                    unique == null || !unique.Checked ||
                    !dialog.StatusForTest.Contains("1 项由唯一变为同名多份", StringComparison.Ordinal) ||
                    !dialog.StatusForTest.Contains("待选 1 项", StringComparison.Ordinal))
                {
                    Log(42, "重新定位窗口：第二个目录没有把唯一变多份并清掉自动选择（状态「"
                            + dialog.StatusForTest + "」）");
                    return false;
                }

                dialog.SelectRowForTest(dialog.ListForTest.Items.IndexOf(shared!));

                if (!dialog.ChooseButtonForTest.Enabled)
                {
                    Log(42, "重新定位窗口：同名多份的行选中后没有可用的候选按钮");
                    return false;
                }

                dialog.ChooseButtonForTest.PerformClick();
                PumpMessages(80);

                shared = RowForRelocation(dialog, "shared.wav");

                if (shared == null ||
                    !shared.Checked ||
                    shared.Tag is not RelocationCandidate chosen ||
                    !string.Equals(chosen.NewPath, bShared, StringComparison.OrdinalIgnoreCase) ||
                    !dialog.StatusForTest.Contains("已为「shared.wav」选择", StringComparison.Ordinal))
                {
                    Log(42, "重新定位窗口：人工选择没有落到行上或没有勾选");
                    return false;
                }

                if (!AddRelocationFolderAndWait(dialog, "没有媒体文件", "空目录") ||
                    dialog.ScopeRootsForTest.Count != 2 ||
                    dialog.ScopeFileCountForTest != 3)
                {
                    Log(42, "重新定位窗口：没有媒体文件的空目录被加入了范围");
                    return false;
                }

                shared = RowForRelocation(dialog, "shared.wav");

                if (shared == null || !shared.Checked ||
                    shared.Tag is not RelocationCandidate kept ||
                    !string.Equals(kept.NewPath, bShared, StringComparison.OrdinalIgnoreCase))
                {
                    Log(42, "重新定位窗口：失败的新目录清掉了已有的人工选择");
                    return false;
                }

                if (!AddRelocationFolderAndWait(dialog, "查找完成", "C"))
                {
                    return false;
                }

                shared = RowForRelocation(dialog, "shared.wav");
                unique = RowForRelocation(dialog, "unique.mp3");

                if (dialog.ScopeRootsForTest.Count != 3 ||
                    dialog.ScopeFileCountForTest != 5 ||
                    shared == null || !shared.Checked ||
                    shared.Tag is not RelocationCandidate stillChosen ||
                    !string.Equals(stillChosen.NewPath, bShared, StringComparison.OrdinalIgnoreCase) ||
                    unique == null || unique.Checked ||
                    unique.Tag is not RelocationCandidate nowAmbiguous ||
                    nowAmbiguous.Kind != RelocationMatchKind.Ambiguous ||
                    !dialog.StatusForTest.Contains("1 项由唯一变为同名多份", StringComparison.Ordinal))
                {
                    Log(42, "重新定位窗口：第三个目录没有保留人工选择，或没有重新拦住新的同名多份");
                    return false;
                }

                if (!dialog.ApplyForTest() ||
                    dialog.SelectedForTest == null ||
                    dialog.SelectedForTest.Count != 1 ||
                    !string.Equals(
                        dialog.SelectedForTest[0].NewPath, bShared, StringComparison.OrdinalIgnoreCase))
                {
                    Log(42, "重新定位窗口：应用没有只带出勾选的人工选择");
                    return false;
                }

                dialog.ClearButtonForTest.PerformClick();
                PumpMessages(80);

                if (dialog.ScopeRootsForTest.Count != 0 ||
                    dialog.ScopeFileCountForTest != 0 ||
                    dialog.ListCountForTest != 2 ||
                    dialog.ApplyEnabledForTest ||
                    dialog.ChooseButtonForTest.Enabled ||
                    dialog.ClearButtonForTest.Enabled ||
                    !dialog.ScopeLabelForTest.Contains("尚未添加", StringComparison.Ordinal) ||
                    dialog.ListForTest.Items.Cast<ListViewItem>().Any(row => row.Checked) ||
                    dialog.StatusForTest.IndexOf("已清除搜索范围", StringComparison.Ordinal) < 0)
                {
                    Log(42, "重新定位窗口：清除范围之后根 / 勾选 / 界面没有复位");
                    return false;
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

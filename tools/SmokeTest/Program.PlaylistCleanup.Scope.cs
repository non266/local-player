// 第 42 项：1.45.0 重新定位二期——多搜索目录、同名多份人工选择。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckRelocationScopeCore()
        {
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-relocate-scope-" + Guid.NewGuid().ToString("N"));
            var music = Path.Combine(root, "Music");
            var child = Path.Combine(music, "Child");
            var music2 = Path.Combine(root, "Music2");
            var other = Path.Combine(root, "Other");
            var cap = Path.Combine(root, "Cap");

            Directory.CreateDirectory(child);
            Directory.CreateDirectory(music2);
            Directory.CreateDirectory(other);
            Directory.CreateDirectory(cap);

            try
            {
                var scope = new RelocationScope(2);
                var accepted = scope.CheckAdd(music);

                if (!accepted.IsAccepted ||
                    accepted.Root == null ||
                    !string.Equals(
                        accepted.Root,
                        Path.TrimEndingDirectorySeparator(Path.GetFullPath(music)),
                        StringComparison.OrdinalIgnoreCase) ||
                    accepted.RemainingFiles != 2)
                {
                    Log(42, "重新定位范围：合法的本地文件夹没有被接受（"
                            + accepted.Status + " / " + accepted.Message + "）");
                    return false;
                }

                var files = new[]
                {
                    Path.Combine(music, "one.mp3"),
                    Path.Combine(music, "two.mp3")
                };

                if (!scope.TryAdd(music, files) ||
                    scope.FileCount != 2 ||
                    scope.RemainingFiles != 0 ||
                    scope.Roots.Count != 1)
                {
                    Log(42, "重新定位范围：两个文件没有记入范围");
                    return false;
                }

                if (scope.CheckAdd(music + Path.DirectorySeparatorChar).Status !=
                        RelocationRootStatus.AlreadyCovered ||
                    scope.CheckAdd(child).Status != RelocationRootStatus.AlreadyCovered ||
                    scope.CheckAdd(root).Status != RelocationRootStatus.ContainsExisting ||
                    scope.CheckAdd(other).Status != RelocationRootStatus.NoBudget ||
                    scope.TryAdd(other, new[] { Path.Combine(other, "three.mp3") }))
                {
                    Log(42, "重新定位范围：同根 / 子目录 / 父目录 / 满额时没有正确拒绝");
                    return false;
                }

                var boundary = new RelocationScope();

                if (!boundary.TryAdd(music, new[] { Path.Combine(music, "one.mp3") }))
                {
                    Log(42, "重新定位范围：前缀测试的根没有加入");
                    return false;
                }

                if (boundary.CheckAdd(music2).Status != RelocationRootStatus.Accepted)
                {
                    Log(42, "重新定位范围：Music 与 Music2 被误判为重叠");
                    return false;
                }

                var invalid = new RelocationScope();

                if (invalid.CheckAdd("").Status != RelocationRootStatus.Invalid ||
                    invalid.CheckAdd(Path.Combine(root, "missing")).Status !=
                        RelocationRootStatus.Missing ||
                    invalid.CheckAdd(@"\\server\share").Status != RelocationRootStatus.Network ||
                    invalid.CheckAdd("https://example.test/a.mp3").Status !=
                        RelocationRootStatus.NotLocal ||
                    invalid.TryAdd(music, Array.Empty<string>()))
                {
                    Log(42, "重新定位范围：空 / 缺失 / 网络 / 非本地 / 空文件集没有被拒绝");
                    return false;
                }

                scope.Clear();

                if (scope.FileCount != 0 || scope.Roots.Count != 0 ||
                    !scope.CheckAdd(other).IsAccepted)
                {
                    Log(42, "重新定位范围：Clear 之后范围没有复位");
                    return false;
                }

                File.WriteAllBytes(Path.Combine(cap, "one.mp3"), Array.Empty<byte>());
                File.WriteAllBytes(Path.Combine(cap, "two.mp3"), Array.Empty<byte>());
                var capped = PlaylistRelocation.ScanRoot(cap, 1, CancellationToken.None);
                var noBudget = PlaylistRelocation.ScanRoot(cap, 0, CancellationToken.None);

                if (!capped.Truncated || capped.Files.Count != 1 ||
                    noBudget.Error == null || noBudget.Complete)
                {
                    Log(42, "重新定位范围：按剩余额度扫描的截断 / 零额度处理不对");
                    return false;
                }

                var missing = PlaylistRelocation.FindMissing(
                    new[] { new PlaylistItem(Path.Combine(root, "old", "shared.wav")) },
                    _ => false);
                var matchA = Path.Combine(music, "shared.wav");
                var matchB = Path.Combine(other, "shared.wav");
                var matches = PlaylistRelocation.Match(missing.Items, new[] { matchB, matchA });

                if (matches.Count != 1 ||
                    matches[0].Kind != RelocationMatchKind.Ambiguous ||
                    matches[0].CanApply ||
                    matches[0].NewPath != null ||
                    matches[0].MatchCount != 2 ||
                    matches[0].Matches.Count != 2)
                {
                    Log(42, "重新定位候选：同名多份没有带回全部匹配或默认就能应用");
                    return false;
                }

                var chosen = matches[0].WithChoice(matchB.ToUpperInvariant());

                if (chosen == null ||
                    !chosen.CanApply ||
                    !string.Equals(chosen.NewPath, matchB, StringComparison.OrdinalIgnoreCase) ||
                    matches[0].WithChoice(Path.Combine(root, "elsewhere", "shared.wav")) != null ||
                    matches[0].NewPath != null)
                {
                    Log(42, "重新定位候选：人工选择没有只接受匹配路径，或修改了原对象");
                    return false;
                }

                return true;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }

        private static bool CheckRelocationChoiceDialog()
        {
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-relocate-choice-" + Guid.NewGuid().ToString("N"));
            var paths = new[]
            {
                Path.Combine(root, "zeta.mp3"),
                Path.Combine(root, "alpha.mp3"),
                Path.Combine(root, "middle.mp3")
            };
            var utc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            var uiThread = Thread.CurrentThread.ManagedThreadId;
            var calls = 0;
            var uiCalls = 0;

            RelocationFileDetails? Describe(string path)
            {
                calls++;
                if (Thread.CurrentThread.ManagedThreadId == uiThread) uiCalls++;

                return path.EndsWith("zeta.mp3", StringComparison.OrdinalIgnoreCase)
                    ? null
                    : new RelocationFileDetails(path, 1536, utc);
            }

            try
            {
                using (var dialog = new RelocationChoiceDialog("shared.mp3", paths, Describe))
                {
                    dialog.Show();

                    if (!PumpUntil(() => dialog.LoadedForTest, 5000))
                    {
                        Log(42, "选择候选窗口：5 秒内没有完成文件信息读取");
                        return false;
                    }

                    PumpMessages(60);

                    if (dialog.UseEnabledForTest ||
                        dialog.PathCountForTest != 3 ||
                        calls != 3 ||
                        uiCalls != 0 ||
                        dialog.ListForTest.Items.Count != 3 ||
                        !dialog.HintForTest.Contains("同名 3 份", StringComparison.Ordinal) ||
                        !dialog.StatusForTest.Contains("1 个读不到", StringComparison.Ordinal))
                    {
                        Log(42, "选择候选窗口：初始状态 / 后台读取 / 数量说明不对（calls="
                                + calls + "，ui=" + uiCalls + "，状态「"
                                + dialog.StatusForTest + "」）");
                        return false;
                    }

                    var ordered = paths.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToList();

                    for (var i = 0; i < ordered.Count; i++)
                    {
                        if (dialog.ListForTest.Items[i].Text != ordered[i])
                        {
                            Log(42, "选择候选窗口：候选没有按路径排序");
                            return false;
                        }
                    }

                    var alpha = dialog.ListForTest.Items.Cast<ListViewItem>()
                        .FirstOrDefault(row => row.Text.EndsWith("alpha.mp3", StringComparison.OrdinalIgnoreCase));
                    var zeta = dialog.ListForTest.Items.Cast<ListViewItem>()
                        .FirstOrDefault(row => row.Text.EndsWith("zeta.mp3", StringComparison.OrdinalIgnoreCase));
                    var expectedTime = utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

                    if (alpha == null ||
                        alpha.SubItems[1].Text != "1.5 KB" ||
                        alpha.SubItems[2].Text != expectedTime ||
                        zeta == null ||
                        zeta.SubItems[1].Text != "—" ||
                        zeta.SubItems[2].Text != "—")
                    {
                        Log(42, "选择候选窗口：大小 / 修改时间 / 读取失败的显示不对");
                        return false;
                    }

                    dialog.SelectRowForTest(dialog.ListForTest.Items.IndexOf(alpha));

                    if (!dialog.UseEnabledForTest)
                    {
                        Log(42, "选择候选窗口：选中一份之后「使用所选」仍不可用");
                        return false;
                    }

                    // 读不到大小 / 时间的候选也必须能选；选择后以实际选中的那条为准。
                    dialog.SelectRowForTest(dialog.ListForTest.Items.IndexOf(zeta));
                    dialog.UseButtonForTest.PerformClick();
                    PumpMessages(80);

                    if (!string.Equals(
                            dialog.SelectedPathForTest, zeta.Text, StringComparison.Ordinal))
                    {
                        Log(42, "选择候选窗口：「使用所选」没有返回选中的路径");
                        return false;
                    }
                }

                using (var cancel = new RelocationChoiceDialog("shared.mp3", paths, Describe))
                {
                    cancel.Show();

                    if (!PumpUntil(() => cancel.LoadedForTest, 5000))
                    {
                        Log(42, "选择候选窗口：取消路径的窗口没有加载完成");
                        return false;
                    }

                    cancel.SelectRowForTest(0);
                    cancel.Close();
                    PumpMessages(60);

                    if (cancel.SelectedPathForTest != null)
                    {
                        Log(42, "选择候选窗口：关闭窗口也带出了选择");
                        return false;
                    }
                }

                return true;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }


        private static bool CheckRelocationSecondRootFailure()
        {
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-relocate-fail-" + Guid.NewGuid().ToString("N"));
            var a = Path.Combine(root, "A");
            var b = Path.Combine(root, "B");
            var c = Path.Combine(root, "C");
            var old = Path.Combine(root, "old");
            Directory.CreateDirectory(a);
            Directory.CreateDirectory(b);
            Directory.CreateDirectory(c);

            try
            {
                var aFile = Path.Combine(a, "shared.wav");
                var bFile = Path.Combine(b, "shared.wav");
                var folders = new Queue<string>(new[] { a, b, c });
                var calls = 0;

                RelocationFolderScan Scan(
                    string folder, int remaining, CancellationToken token, Action<int>? progress)
                {
                    calls++;

                    if (string.Equals(
                            Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)),
                            Path.GetFullPath(a),
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return new RelocationFolderScan(
                            new[] { aFile }, truncated: false, cancelled: false, error: null);
                    }

                    if (string.Equals(
                            Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)),
                            Path.GetFullPath(b),
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return new RelocationFolderScan(
                            new[] { bFile }, truncated: true, cancelled: false, error: null);
                    }

                    throw new InvalidOperationException("模拟扫描失败");
                }

                using var dialog = new RelocateMediaDialog(
                    new[] { new PlaylistItem(Path.Combine(old, "shared.wav")) },
                    folderPicker: () => folders.Count > 0 ? folders.Dequeue() : "",
                    scanner: Scan);

                dialog.Show();

                if (!PumpUntil(() => dialog.MissingLoadedForTest, 5000) ||
                    !AddRelocationFolderAndWait(dialog, "查找完成", "失败测试 A"))
                {
                    return false;
                }

                var row = RowForRelocation(dialog, "shared.wav");

                if (row == null || !row.Checked)
                {
                    Log(42, "重新定位窗口：失败测试的第一个目录没有勾选结果");
                    return false;
                }

                dialog.SearchButtonForTest.PerformClick();

                if (!PumpUntil(
                        () => !dialog.ScanBusyForTest &&
                              dialog.StatusForTest.Contains("不完整", StringComparison.Ordinal),
                        5000) ||
                    dialog.ScopeRootsForTest.Count != 1 ||
                    dialog.ScopeFileCountForTest != 1 ||
                    RowForRelocation(dialog, "shared.wav")?.Checked != true)
                {
                    Log(42, "重新定位窗口：截断的第二个目录清掉了旧结果（状态「"
                            + dialog.StatusForTest + "」，根 "
                            + dialog.ScopeRootsForTest.Count + "）");
                    return false;
                }

                dialog.SearchButtonForTest.PerformClick();

                if (!PumpUntil(
                        () => !dialog.ScanBusyForTest &&
                              dialog.StatusForTest.Contains("查找同名文件失败", StringComparison.Ordinal),
                        5000) ||
                    dialog.ScopeRootsForTest.Count != 1 ||
                    dialog.ScopeFileCountForTest != 1 ||
                    RowForRelocation(dialog, "shared.wav")?.Checked != true ||
                    calls != 3)
                {
                    Log(42, "重新定位窗口：抛异常的第二个目录清掉了旧结果，或没有进到扫描");
                    return false;
                }

                PumpMessages(80);
                return true;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }

        private static bool CheckRelocationManualChoiceMainForm()
        {
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-relocate-manual-main-" + Guid.NewGuid().ToString("N"));
            var a = Path.Combine(root, "one", "manual.wav");
            var b = Path.Combine(root, "two", "manual.wav");
            var oldPath = Path.Combine(root, "old", "manual.wav");
            Directory.CreateDirectory(Path.GetDirectoryName(a)!);
            Directory.CreateDirectory(Path.GetDirectoryName(b)!);

            try
            {
                File.WriteAllBytes(a, Array.Empty<byte>());
                File.WriteAllBytes(b, Array.Empty<byte>());

                using var form = new 播放器.MainForm(Array.Empty<string>());
                form.Show();
                PumpMessages(300);

                var model = PlaylistOf(form);
                model.Add(oldPath);
                PumpMessages(150);
                var index = model.Count - 1;
                var scan = PlaylistRelocation.FindMissing(model.Items);
                var candidates = PlaylistRelocation.Match(scan.Items, new[] { a, b });
                var candidate = candidates.FirstOrDefault(item => item.Missing.Index == index);

                if (candidate == null ||
                    candidate.Kind != RelocationMatchKind.Ambiguous ||
                    candidate.CanApply)
                {
                    Log(42, "重新定位主窗体：同名多份没有被判成需要人工选择");
                    return false;
                }

                var chosen = candidate.WithChoice(b);

                if (chosen == null || !chosen.CanApply)
                {
                    Log(42, "重新定位主窗体：无法构造人工选择的候选");
                    return false;
                }

                var applied = form.ApplyRelocationsForTest(new[] { chosen });
                PumpMessages(250);

                if (applied != 1 ||
                    model.Count != index + 1 ||
                    !string.Equals(model.Items[index].FilePath, b, StringComparison.OrdinalIgnoreCase) ||
                    form.Engine.HasMedia ||
                    !form.StatusText.Contains("已重新定位 1 项", StringComparison.Ordinal))
                {
                    Log(42, "重新定位主窗体：人工选择的同名候选没有按新路径提交");
                    return false;
                }

                return true;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }

        private static bool AddRelocationFolderAndWait(
            RelocateMediaDialog dialog, string expectedStatus, string step)
        {
            dialog.SearchButtonForTest.PerformClick();

            if (!PumpUntil(
                    () => !dialog.ScanBusyForTest &&
                          dialog.StatusForTest.Contains(expectedStatus, StringComparison.Ordinal),
                    6000))
            {
                Log(42, "重新定位窗口（" + step + "）：没有完成或状态不对（「"
                        + dialog.StatusForTest + "」）");
                return false;
            }

            PumpMessages(80);
            return true;
        }

        private static ListViewItem? RowForRelocation(RelocateMediaDialog dialog, string fileName) =>
            dialog.ListForTest.Items.Cast<ListViewItem>()
                .FirstOrDefault(row => string.Equals(row.Text, fileName, StringComparison.Ordinal));
    }
}

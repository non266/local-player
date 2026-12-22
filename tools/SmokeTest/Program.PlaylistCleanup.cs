// 第 42 项：1.44.0 的播放列表整理——丢失媒体重新定位 + 一键移除重复项。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckPlaylistCleanup()
        {
            if (!CheckPlaylistCleanupCore()) return false;
            if (!CheckRelocationScopeCore()) return false;
            if (!CheckRelocationChoiceDialog()) return false;
            if (!CheckRelocationMultiRootDialog()) return false;
            if (!CheckRelocationSecondRootFailure()) return false;
            if (!CheckRelocationManualChoiceMainForm()) return false;
            if (!CheckRelocateDialog()) return false;
            if (!CheckPlaylistRelocationMainForm()) return false;
            if (!CheckRelocationMemoryCore()) return false;
            if (!CheckRelocationMemoryCacheCore()) return false;
            if (!CheckRemoveDuplicatesMainForm()) return false;

            Log(42, "播放列表整理正常：重复项按本地路径 / URL 大小写正确判定，一键删除保留第一项且可撤销、"
                    + "正在播放不中断；丢失媒体只查本地、可累计多个搜索目录并手选同名候选，"
                    + "路径 / 标题 / 歌手 / 顺序保持、队列跟随、旧路径可撤销恢复，"
                    + "未选 / 未找到 / 扫描不完整不应用");
            return true;
        }

        private static bool CheckPlaylistCleanupCore()
        {
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-cleanup-core-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                var urlA = "https://example.test/path?token=AbC";
                var urlB = "https://example.test/path?token=abc";
                var urls = PlaylistDuplicates.FindDuplicates(new[] { urlA, urlB, urlA });

                if (!urls.SequenceEqual(new[] { 2 }))
                {
                    Log(42, "播放列表整理：URL 大小写不同的两条被当成重复，或相同 URL 没找到（["
                            + string.Join(",", urls) + "]）");
                    return false;
                }

                var localDuplicates = PlaylistDuplicates.FindDuplicates(new[]
                {
                    @"C:\Music\Same.mp3", @"c:\music\same.mp3", @"C:\Music\Other.mp3", ""
                });

                if (!localDuplicates.SequenceEqual(new[] { 1 }))
                {
                    Log(42, "播放列表整理：本地路径的大小写 / 空路径判重不对（["
                            + string.Join(",", localDuplicates) + "]）");
                    return false;
                }

                var present = Path.Combine(root, "present.mp3");
                var missingPath = Path.Combine(root, "gone.mp3");
                File.WriteAllBytes(present, Array.Empty<byte>());

                var scan = PlaylistRelocation.FindMissing(new[]
                {
                    new PlaylistItem(present),
                    new PlaylistItem(missingPath),
                    new PlaylistItem(missingPath),
                    new PlaylistItem("https://example.test/a.mp3"),
                    new PlaylistItem(@"\\server\share\a.mp3"),
                    new PlaylistItem("dvdsimple:///L:"),
                    new PlaylistItem("")
                }, path => string.Equals(path, present, StringComparison.OrdinalIgnoreCase));

                if (scan.Items.Count != 2 ||
                    scan.SkippedNonLocal != 4 ||
                    scan.Items.Any(item => !string.Equals(
                        item.OldPath, missingPath, StringComparison.OrdinalIgnoreCase)))
                {
                    Log(42, "播放列表整理：本地缺失检查把网络 / 流 / 光盘也算进来了，或漏了本地文件（"
                            + scan.Items.Count + " 项，跳过 " + scan.SkippedNonLocal + "）");
                    return false;
                }

                var probes = 0;
                var skipped = PlaylistRelocation.FindMissing(
                    new[]
                    {
                        new PlaylistItem("https://example.test/a.mp3"),
                        new PlaylistItem(@"\\server\share\a.mp3"),
                        new PlaylistItem("dvdsimple:///L:")
                    },
                    _ =>
                    {
                        probes++;
                        return false;
                    });

                if (probes != 0 || skipped.Items.Count != 0 || skipped.SkippedNonLocal != 3)
                {
                    Log(42, "播放列表整理：网络 / 流 / 光盘仍然调用了存在性检查");
                    return false;
                }

                var missingNames = new[]
                {
                    Path.Combine(root, "old", "unique.mp3"),
                    Path.Combine(root, "old", "same.wav"),
                    Path.Combine(root, "old", "gone.mp3")
                };

                var oldScan = PlaylistRelocation.FindMissing(
                    missingNames.Select(path => new PlaylistItem(path)).ToList(),
                    _ => false);

                var matches = PlaylistRelocation.Match(oldScan.Items, new[]
                {
                    Path.Combine(root, "new", "Unique.MP3"),
                    Path.Combine(root, "one", "Same.wav"),
                    Path.Combine(root, "two", "SAME.WAV")
                });

                if (matches.Count != 3 ||
                    !matches[0].CanApply ||
                    matches[0].NewPath != Path.Combine(root, "new", "Unique.MP3") ||
                    matches[1].Kind != RelocationMatchKind.Ambiguous ||
                    matches[1].MatchCount != 2 ||
                    matches[1].NewPath != null ||
                    matches[2].Kind != RelocationMatchKind.NotFound)
                {
                    Log(42, "播放列表整理：唯一 / 同名多份 / 未找到的匹配结果不对");
                    return false;
                }

                var scanRoot = Path.Combine(root, "scan");
                var scanSub = Path.Combine(scanRoot, "sub");
                Directory.CreateDirectory(scanSub);
                File.WriteAllBytes(Path.Combine(scanSub, "Found.MP3"), Array.Empty<byte>());
                File.WriteAllBytes(Path.Combine(scanRoot, "ignore.txt"), Array.Empty<byte>());

                var folder = PlaylistRelocation.ScanFolder(scanRoot, CancellationToken.None);

                if (!folder.Complete ||
                    folder.Files.Count != 1 ||
                    !string.Equals(
                        Path.GetFileName(folder.Files[0]), "Found.MP3", StringComparison.OrdinalIgnoreCase))
                {
                    Log(42, "播放列表整理：本地文件夹没有按媒体文件扫描（"
                            + folder.Files.Count + " 项，完整=" + folder.Complete + "）");
                    return false;
                }

                var network = PlaylistRelocation.ScanFolder(@"\\server\share", CancellationToken.None);

                if (network.Error == null || network.Complete)
                {
                    Log(42, "播放列表整理：网络文件夹没有被拒绝扫描");
                    return false;
                }

                using (var cancelled = new CancellationTokenSource())
                {
                    cancelled.Cancel();
                    var stopped = PlaylistRelocation.ScanFolder(scanRoot, cancelled.Token);
                    var stoppedMissing = PlaylistRelocation.FindMissing(
                        new[] { new PlaylistItem(missingPath) }, _ => false, cancelled.Token);

                    if (!stopped.Cancelled || stopped.Complete || !stoppedMissing.Cancelled)
                    {
                        Log(42, "播放列表整理：取消之后扫描 / 缺失检查没有标记未完成");
                        return false;
                    }
                }

                var queue = new PlaybackQueue();
                queue.Enqueue("cleanup-a.mp3");
                queue.Enqueue("cleanup-b.mp3");
                queue.Enqueue("cleanup-c.mp3");

                if (!queue.ReplacePath("cleanup-a.mp3", "cleanup-x.mp3") ||
                    !queue.ReplacePath("cleanup-x.mp3", "cleanup-b.mp3") ||
                    !queue.Paths.SequenceEqual(new[] { "cleanup-b.mp3", "cleanup-c.mp3" }) ||
                    queue.ReplacePath("not-there.mp3", "cleanup-z.mp3"))
                {
                    Log(42, "播放列表整理：下一首队列的路径替换没有保持位置 / 去重");
                    return false;
                }

                return true;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }

        private static bool CheckPlaylistRelocationMainForm()
        {
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-relocate-main-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            var a = Path.Combine(root, "relocate-a.wav");
            var b = Path.Combine(root, "relocate-b.wav");
            WriteWav(a, 1, 440);
            WriteWav(b, 1, 480);

            var oldPath = Path.Combine(root, "old", "moved.wav");
            var newPath = Path.Combine(root, "new", "MOVED.WAV");
            Directory.CreateDirectory(Path.GetDirectoryName(newPath)!);
            WriteWav(newPath, 1, 520);

            try
            {
                using var form = new 播放器.MainForm(Array.Empty<string>());
                form.Show();
                PumpMessages(300);

                if (form.MenuRelocateMedia == null ||
                    !form.MenuRelocateMedia.Text.Contains("重新定位", StringComparison.Ordinal))
                {
                    Log(42, "播放列表整理：右键菜单里没有「重新定位丢失的媒体」");
                    return false;
                }

                var model = PlaylistOf(form);
                model.Add(a);
                model.Add(b);
                var oldItem = new PlaylistItem(oldPath, "旧标题", "旧歌手");
                model.Add(oldItem);
                PumpMessages(150);
                var index = model.Count - 1;
                var addedOrder = model.Items[index].AddedOrder;
                var list = Find(form, "listViewPlaylist") as ListView;

                if (list == null) return false;

                SelectRows(list, index);
                model.SetCurrent(index);
                form.Queue.Enqueue(oldPath);
                form.History.Record(oldPath, TimeSpan.FromSeconds(42), TimeSpan.FromSeconds(120));
                form.History.RecordDelays(oldPath, 90, 30);
                form.History.RecordLyricsOffset(oldPath, 700);
                form.History.RecordRotation(oldPath, ScreenRotation.Clockwise90);
                form.History.RecordTracks(oldPath, 2, -1);
                var manualCover = MakeSolidPng(Color.FromArgb(0x22, 0xAA, 0x55), 16);
                form.OnlineCache.WriteLyrics(
                    oldPath, LyricsDocument.Parse("[00:01.00]会跟着路径走的歌词", "test"), manual: true);
                form.OnlineCache.WriteCover(oldPath, manualCover, "image/png", manual: true);
                var depthBefore = form.PlaylistUndoDepthForTest;
                var missing = PlaylistRelocation.FindMissing(model.Items);
                var candidates = PlaylistRelocation.Match(missing.Items, new[] { newPath });

                if (candidates.Count != 1 || !candidates[0].CanApply)
                {
                    Log(42, "播放列表整理：主窗体测试没有找到唯一的重新定位候选");
                    return false;
                }

                var bogus = new RelocationCandidate(
                    missing.Items[0], RelocationMatchKind.Unique,
                    new[] { Path.Combine(root, "not-there.wav") },
                    Path.Combine(root, "not-there.wav"));

                if (form.ApplyRelocationsForTest(new[] { bogus }) != 0 ||
                    !string.Equals(model.Items[index].FilePath, oldPath, StringComparison.OrdinalIgnoreCase))
                {
                    Log(42, "播放列表整理：目标文件不存在时仍然执行了重新定位");
                    return false;
                }

                var applied = form.ApplyRelocationsForTest(candidates);
                PumpMessages(250);

                if (applied != 1 ||
                    model.Count != 3 ||
                    !string.Equals(model.Items[index].FilePath, newPath, StringComparison.OrdinalIgnoreCase) ||
                    model.Items[index].Title != "旧标题" ||
                    model.Items[index].Artist != "旧歌手" ||
                    model.Items[index].AddedOrder != addedOrder ||
                    model.Items[index].HasError ||
                    model.CurrentIndex != index ||
                    !form.SelectedPlaylistIndicesForTest.SequenceEqual(new[] { index }) ||
                    form.Engine.HasMedia)
                {
                    Log(42, "播放列表整理：重新定位之后路径 / 标题 / 歌手 / 顺序 / 当前项 / 选中 / 不自动播放有一样不对（"
                            + "applied=" + applied
                            + "，count=" + model.Count
                            + "，path=" + model.Items[index].FilePath
                            + "，title=" + model.Items[index].Title
                            + "，artist=" + model.Items[index].Artist
                            + "，order=" + model.Items[index].AddedOrder + "/" + addedOrder
                            + "，error=" + model.Items[index].HasError
                            + "，current=" + model.CurrentIndex
                            + "，selected=[" + string.Join(",", form.SelectedPlaylistIndicesForTest) + "]"
                            + "，engine=" + form.Engine.HasMedia + "）");
                    return false;
                }

                var historyMovedToNew = form.History.TryGetResumePosition(newPath, out var relocatedPosition) &&
                                        Math.Abs(relocatedPosition.TotalSeconds - 42) < 0.01 &&
                                        form.History.TryGetDelays(newPath, out var relocatedAudio, out var relocatedSubtitle) &&
                                        relocatedAudio == 90 && relocatedSubtitle == 30 &&
                                        form.History.TryGetLyricsOffset(newPath, out var relocatedOffset) &&
                                        relocatedOffset == 700 &&
                                        form.History.TryGetTracks(newPath, out var relocatedAudioTrack, out var relocatedSubtitleTrack) &&
                                        relocatedAudioTrack == 2 && relocatedSubtitleTrack == -1 &&
                                        !form.History.TryGetResumePosition(oldPath, out _);
                var cacheMovedToNew = form.OnlineCache.TryReadLyrics(newPath, out var relocatedLyrics, out var relocatedLyricsManual) &&
                                      relocatedLyrics != null &&
                                      relocatedLyrics.ToLrcText().Contains("会跟着路径走的歌词", StringComparison.Ordinal) &&
                                      relocatedLyricsManual &&
                                      form.OnlineCache.TryReadCover(newPath, out var relocatedCover, out _, out var relocatedCoverManual) &&
                                      relocatedCover != null && relocatedCover.SequenceEqual(manualCover) &&
                                      relocatedCoverManual &&
                                      !form.OnlineCache.TryReadLyrics(oldPath, out _, out _);

                if (!historyMovedToNew || !cacheMovedToNew ||
                    !form.StatusText.Contains("播放记忆已迁移 1 项", StringComparison.Ordinal) ||
                    !form.StatusText.Contains("撤销只还原列表路径", StringComparison.Ordinal))
                {
                    Log(42, "重新定位记忆：主窗体没有把进度 / 调整 / 手选歌词封面迁到新路径，或没有报迁移语义（状态「"
                            + form.StatusText + "」）");
                    return false;
                }

                if (form.PlaylistUndoDepthForTest != depthBefore + 1 ||
                    !form.StatusText.Contains("已重新定位 1 项", StringComparison.Ordinal) ||
                    form.Queue.Paths.Contains(oldPath, StringComparer.OrdinalIgnoreCase) ||
                    !form.Queue.Paths.Contains(newPath, StringComparer.OrdinalIgnoreCase))
                {
                    Log(42, "播放列表整理：重新定位没有记一步历史，或状态 / 下一首队列没有跟随");
                    return false;
                }

                form.UpdatePlaylistSelectionMenuForTest();
                var undoItem = list.ContextMenuStrip?.Items
                    .OfType<ToolStripMenuItem>()
                    .FirstOrDefault(item => item.Name == "cmsUndo");

                if (undoItem == null || !undoItem.Text.Contains("撤销重新定位", StringComparison.Ordinal))
                {
                    Log(42, "播放列表整理：撤销菜单没有写「撤销重新定位」（现在「"
                            + (undoItem?.Text ?? "没有菜单") + "」）");
                    return false;
                }

                form.HandlePlaylistKeyForTest(Keys.Z, control: true);
                PumpMessages(250);

                if (!string.Equals(model.Items[index].FilePath, oldPath, StringComparison.OrdinalIgnoreCase) ||
                    model.Items[index].Title != "旧标题" ||
                    model.Items[index].Artist != "旧歌手")
                {
                    Log(42, "播放列表整理：撤销没有把旧路径 / 标题 / 歌手放回来");
                    return false;
                }

                if (form.History.TryGetResumePosition(oldPath, out _) ||
                    !form.History.TryGetResumePosition(newPath, out _))
                {
                    Log(42, "重新定位记忆：Ctrl+Z 还原列表路径时把已经迁走的播放记忆也搬回来了（本版只撤销列表）");
                    return false;
                }

                form.HandlePlaylistKeyForTest(Keys.Y, control: true);
                PumpMessages(250);

                if (!string.Equals(model.Items[index].FilePath, newPath, StringComparison.OrdinalIgnoreCase) ||
                    !form.History.TryGetResumePosition(newPath, out _))
                {
                    Log(42, "播放列表整理：重做没有再次换成新路径，或重做后新路径的播放记忆不在了");
                    return false;
                }

                // 新路径已在列表里：允许，但状态要提醒（用已存在的 a 当目标）。
                model.Add(oldPath);
                var duplicateIndex = model.Count - 1;
                var duplicate = RelocationCandidateFor(model, duplicateIndex, newPath);
                var duplicateApplied = form.ApplyRelocationsForTest(new[] { duplicate });
                PumpMessages(200);

                if (duplicateApplied != 1 ||
                    !form.StatusText.Contains("新路径已在列表中", StringComparison.Ordinal))
                {
                    Log(42, "播放列表整理：新路径已在列表中时没有报告（状态「"
                            + form.StatusText + "」）");
                    return false;
                }

                return true;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }

        private static RelocationCandidate RelocationCandidateFor(
            Playlist playlist, int index, string newPath)
        {
            var scan = PlaylistRelocation.FindMissing(playlist.Items);
            var matches = PlaylistRelocation.Match(scan.Items, new[] { newPath });

            return matches.First(candidate => candidate.Missing.Index == index);
        }

        private static bool CheckRemoveDuplicatesMainForm()
        {
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-dedupe-main-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            var a = Path.Combine(root, "dedupe-a.wav");
            var b = Path.Combine(root, "dedupe-b.wav");
            var aDifferentCase = Path.Combine(root, "DEDUPE-A.WAV");
            WriteWav(a, 20, 440);
            WriteWav(b, 20, 480);

            try
            {
                using var form = new 播放器.MainForm(new[] { a, b });
                form.Show();
                PumpMessages(300);

                if (form.MenuRemoveDuplicates == null ||
                    !form.MenuRemoveDuplicates.Text.Contains("移除重复项", StringComparison.Ordinal))
                {
                    Log(42, "播放列表整理：右键菜单里没有「移除重复项」");
                    return false;
                }

                var model = PlaylistOf(form);
                model.Add(b);
                model.Add(aDifferentCase);
                PumpMessages(200);

                if (model.Count != 4)
                {
                    Log(42, "播放列表整理：重复项测试的列表没有摆成 4 项");
                    return false;
                }

                form.Playback.PlayIndex(3);

                if (!PumpUntil(() => form.Engine.HasMedia && form.Engine.IsPlaying, 15000))
                {
                    Log(42, "播放列表整理：重复 A 那个条目没有播起来");
                    return false;
                }

                var playingBefore = form.Engine.CurrentPath;
                var depthBefore = form.PlaylistUndoDepthForTest;
                form.MenuRemoveDuplicates.PerformClick();
                PumpMessages(300);

                if (model.Count != 2 ||
                    !model.GetPaths().SequenceEqual(new[] { a, b }, StringComparer.OrdinalIgnoreCase) ||
                    model.CurrentIndex != 0 ||
                    !form.Engine.IsPlaying ||
                    !string.Equals(form.Engine.CurrentPath, playingBefore, StringComparison.OrdinalIgnoreCase) ||
                    form.PlaylistUndoDepthForTest != depthBefore + 1 ||
                    !form.StatusText.Contains("已移除 2 项重复", StringComparison.Ordinal))
                {
                    Log(42, "播放列表整理：一键去重没有保留第一项 / 停掉了正在播放 / 没有记一步历史（"
                            + form.StatusText + "）");
                    return false;
                }

                form.HandlePlaylistKeyForTest(Keys.Z, control: true);
                PumpMessages(300);

                if (model.Count != 4 ||
                    !form.Engine.IsPlaying ||
                    !form.StatusText.Contains("已撤销移除", StringComparison.Ordinal))
                {
                    Log(42, "播放列表整理：撤销去重没有恢复 4 项或把正在播放的那首停了");
                    return false;
                }

                form.HandlePlaylistKeyForTest(Keys.Y, control: true);
                PumpMessages(250);

                if (model.Count != 2 || !form.Engine.IsPlaying)
                {
                    Log(42, "播放列表整理：重做去重没有回到 2 项或停掉了播放");
                    return false;
                }

                model.Add(b);
                PumpMessages(150);
                form.Workspace.SetFilter("dedupe-b");
                form.MenuRemoveDuplicates.PerformClick();
                PumpMessages(200);

                if (model.Count != 3 ||
                    !form.StatusText.Contains("筛选状态下不移除重复项", StringComparison.Ordinal))
                {
                    Log(42, "播放列表整理：筛选状态下仍然去重了（状态「" + form.StatusText + "」）");
                    return false;
                }

                form.Workspace.SetFilter(string.Empty);
                form.MenuRemoveDuplicates.PerformClick();
                PumpMessages(200);

                if (model.Count != 2)
                {
                    Log(42, "播放列表整理：清掉筛选后去重没有生效");
                    return false;
                }

                var depthAfter = form.PlaylistUndoDepthForTest;
                form.MenuRemoveDuplicates.PerformClick();
                PumpMessages(150);

                if (model.Count != 2 ||
                    form.PlaylistUndoDepthForTest != depthAfter ||
                    !form.StatusText.Contains("没有重复项", StringComparison.Ordinal))
                {
                    Log(42, "播放列表整理：没有重复项时仍然改动了列表 / 写了历史");
                    return false;
                }

                form.Close();
                PumpMessages(150);
                return true;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }
    }
}

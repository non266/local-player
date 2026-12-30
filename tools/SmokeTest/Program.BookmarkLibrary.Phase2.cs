using System.Text.Json;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>
        /// 1.56.0：书签库改时间、导入 / 导出、撤销恢复与时间输入解析的纯逻辑。
        /// 真实窗体上的改时间 / 导入导出 / 撤销见 Program.BookmarkLibrary.Phase2.MainForm.cs。
        /// </summary>
        private static bool CheckBookmarkLibraryPhase2Store()
        {
            var root = NewBookmarkLibraryTestDirectory("phase2-store");
            var file = Path.Combine(root, "bookmarks.json");
            var a = Path.Combine(root, "a.wav");
            var b = Path.Combine(root, "b.wav");
            var store = new PlaybackBookmarks(file);
            var a1 = store.Add(a, 1000, "one").Bookmark!;
            var a2 = store.Add(a, 5000, "two").Bookmark!;
            var b1 = store.Add(b, 3000, "bee").Bookmark!;

            // ---- UpdatePosition：只改指定 ID 的毫秒，其它一概不动 ----
            var writes = 0;
            var before = File.ReadAllBytes(file);
            store.BeforeWriteForTest = () => writes++;

            if (!BookmarkLibraryCheck(
                    !store.UpdatePosition("relative.wav", a1.Id, 1).Ok &&
                    !store.UpdatePosition(a, "", 1).Ok &&
                    !store.UpdatePosition(a, "missing-id", 1).Ok &&
                    !store.UpdatePosition(a, a1.Id, -1).Ok &&
                    writes == 0 && before.SequenceEqual(File.ReadAllBytes(file)),
                    "改时间：坏路径 / 空 ID / 不存在的 ID / 负数被接受，或失败时写了盘"))
                return false;

            writes = 0;
            var moved = store.UpdatePosition(a, a1.Id, 6000);

            if (!BookmarkLibraryCheck(moved.Ok && moved.Bookmark != null &&
                                       moved.Bookmark.Id == a1.Id &&
                                       moved.Bookmark.PositionMs == 6000 &&
                                       moved.Bookmark.Note == "one" &&
                                       writes == 1 &&
                                       store.List(a).Select(row => row.Id).SequenceEqual(new[] { a2.Id, a1.Id }) &&
                                       store.List(a).Select(row => row.PositionMs).SequenceEqual(new long[] { 5000, 6000 }) &&
                                       store.List(a).Single(row => row.Id == a2.Id).Note == "two" &&
                                       store.List(b).Single(row => row.Id == b1.Id).PositionMs == 3000,
                    "改时间：没有按毫秒重排、改了备注 / ID，或影响了同文件 / 别的文件里的其他书签"
                    + $"（ok={moved.Ok}，ms={moved.Bookmark?.PositionMs}，id={moved.Bookmark?.Id}，note={moved.Bookmark?.Note}，"
                    + $"writes={writes}，order={string.Join(',', store.List(a).Select(row => row.Id + ':' + row.PositionMs))}）"))
                return false;

            writes = 0;
            var steady = File.ReadAllBytes(file);
            var same = store.UpdatePosition(a, a1.Id, 6000);

            if (!BookmarkLibraryCheck(same.Ok && writes == 0 &&
                                       steady.SequenceEqual(File.ReadAllBytes(file)),
                    "改时间：时间没有变化时仍然写盘"))
                return false;

            writes = 0;
            store.BeforeWriteForTest = () =>
            {
                writes++;
                throw new IOException("改时间写失败（测试）");
            };
            var failedMove = store.UpdatePosition(a, a2.Id, 7000);
            store.BeforeWriteForTest = null;

            if (!BookmarkLibraryCheck(!failedMove.Ok && writes == 1 &&
                                       store.List(a).Single(row => row.Id == a2.Id).PositionMs == 5000 &&
                                       steady.SequenceEqual(File.ReadAllBytes(file)),
                    "改时间：原子写抛异常后仍改了内存 / 文件"))
                return false;

            var reloaded = new PlaybackBookmarks(file);

            if (!BookmarkLibraryCheck(reloaded.List(a).Select(row => row.Id).SequenceEqual(new[] { a2.Id, a1.Id }) &&
                                       reloaded.List(a).Select(row => row.PositionMs).SequenceEqual(new long[] { 5000, 6000 }) &&
                                       reloaded.List(a).Single(row => row.Id == a1.Id).Note == "one",
                    "改时间：结果没有真实落盘，或重启读回的 ID / 时间 / 备注不对"))
                return false;

            // ---- 时间输入：与 TimeFormatter 同一口径，只取整毫秒 ----
            if (!BookmarkLibraryCheck(
                    播放器.MainForm.TryParseBookmarkTime("90", out var msSeconds, out _) && msSeconds == 90000 &&
                    播放器.MainForm.TryParseBookmarkTime("1:30", out var msColon, out _) && msColon == 90000 &&
                    播放器.MainForm.TryParseBookmarkTime("00:01:23.456", out var msFull, out _) && msFull == 83456 &&
                    播放器.MainForm.TryParseBookmarkTime("0", out var msZero, out _) && msZero == 0 &&
                    播放器.MainForm.TryParseBookmarkTime("90.1234", out var msRound, out _) && msRound == 90123 &&
                    播放器.MainForm.BookmarkEditableTimeText(12000) == "00:00:12" &&
                    播放器.MainForm.BookmarkEditableTimeText(12345) == "00:00:12.345" &&
                    !播放器.MainForm.TryParseBookmarkTime(" ", out _, out _) &&
                    !播放器.MainForm.TryParseBookmarkTime("-5", out _, out _) &&
                    !播放器.MainForm.TryParseBookmarkTime("1:60", out _, out _) &&
                    !播放器.MainForm.TryParseBookmarkTime("abc", out _, out _) &&
                    !播放器.MainForm.TryParseBookmarkTime("1e300", out _, out _) &&
                    !播放器.MainForm.TryParseBookmarkTime("NaN", out _, out _),
                    "时间输入：整数秒 / 分:秒 / 时:分:秒.毫秒 / 四舍五入 / 默认文本回填不对，或非法 / 溢出 / 负数被接受"))
                return false;

            // ---- 导出文本与现有 v1 形状一致；导入到空库可原样还原 ----
            var exportText = store.ToBackupJson();
            var parsed = PlaybackBookmarks.ParseBackup(exportText);

            if (!BookmarkLibraryCheck(parsed.Ok && parsed.SkippedCount == 0 &&
                                       parsed.Entries.Count == 3 &&
                                       parsed.Entries.All(entry => entry.Bookmark.PositionMs >= 0),
                    "导出 / 解析备份：导出文本不能被 ParseBackup 完整读回"))
                return false;

            using (var document = JsonDocument.Parse(exportText))
            {
                var rootElement = document.RootElement;
                var files = rootElement.GetProperty("files");

                if (!BookmarkLibraryCheck(rootElement.GetProperty("v").GetInt32() == 1 &&
                                           files.GetArrayLength() == 2 &&
                                           files.EnumerateArray().All(fileElement =>
                                               fileElement.TryGetProperty("path", out _) &&
                                               fileElement.TryGetProperty("bookmarks", out var bookmarks) &&
                                               bookmarks.EnumerateArray().All(bookmark =>
                                                   bookmark.TryGetProperty("id", out _) &&
                                                   bookmark.TryGetProperty("ms", out _) &&
                                                   bookmark.TryGetProperty("note", out _))),
                        "导出备份：JSON 不是 v1 的 v / files / path / bookmarks(id,ms,note) 形状"))
                    return false;
            }

            var copyFile = Path.Combine(root, "copy.json");
            var copy = new PlaybackBookmarks(copyFile);
            var imported = copy.ImportMany(parsed.Entries);
            var listedCopy = copy.ListAll();
            var listedStore = store.ListAll();

            if (!BookmarkLibraryCheck(imported.Ok && imported.AddedCount == 3 &&
                                       imported.DuplicateCount == 0 && imported.ReassignedIdCount == 0 &&
                                       listedCopy.Count == listedStore.Count &&
                                       listedCopy.Zip(listedStore).All(pair =>
                                           pair.First.FilePath == pair.Second.FilePath &&
                                           pair.First.Bookmark.Id == pair.Second.Bookmark.Id &&
                                           pair.First.Bookmark.PositionMs == pair.Second.Bookmark.PositionMs &&
                                           pair.First.Bookmark.Note == pair.Second.Bookmark.Note),
                    "导入备份：导入空库后没有逐条保留路径 / ID / 时间 / 备注"))
                return false;

            var copyBytes = File.ReadAllBytes(copyFile);
            var secondImport = copy.ImportMany(parsed.Entries);

            if (!BookmarkLibraryCheck(secondImport.Ok && secondImport.AddedCount == 0 &&
                                       secondImport.DuplicateCount == 3 &&
                                       copyBytes.SequenceEqual(File.ReadAllBytes(copyFile)),
                    "导入备份：同一份文件再导入一次不是幂等（重复了或又写了盘）"))
                return false;

            // 同路径 + 同 ID 但内容不同：保留原条目，导入的补一个新 ID；同内容换 ID 仍算重复。
            var colliding = new PlaybackBookmarkLibraryEntry(b, new PlaybackBookmark(b1.Id, 9000, "changed"));
            var collided = copy.ImportMany(new[] { colliding });

            if (!BookmarkLibraryCheck(collided.Ok && collided.AddedCount == 1 &&
                                       collided.ReassignedIdCount == 1 &&
                                       copy.List(b).Single(row => row.Id == b1.Id).PositionMs == 3000 &&
                                       copy.List(b).Single(row => row.Id == b1.Id).Note == "bee" &&
                                       copy.List(b).Count == 2 &&
                                       copy.List(b).Any(row => row.PositionMs == 9000 &&
                                                               row.Note == "changed" &&
                                                               row.Id != b1.Id),
                    "导入备份：撞 ID 的不同内容没有补新 ID、覆盖了原书签，或同内容没被跳过"))
                return false;

            var duplicateWithNewId = new PlaybackBookmarkLibraryEntry(
                a, new PlaybackBookmark("another-id", 6000, "one"));
            var duplicates = copy.ImportMany(new[] { duplicateWithNewId });

            if (!BookmarkLibraryCheck(duplicates.Ok && duplicates.AddedCount == 0 &&
                                       duplicates.DuplicateCount == 1 && copy.List(a).Count == 2,
                    "导入备份：同路径 + 毫秒 + 备注、但 ID 不同的条目没有被当成重复跳过"))
                return false;

            // 坏记录跳过并计数；整份坏 / 未知版本拒绝。
            var okPath = Path.Combine(root, "ok.wav");
            var badShape = JsonSerializer.Serialize(new
            {
                v = 1,
                files = new object[]
                {
                    new { path = "relative.wav", bookmarks = new[] { new { id = "x", ms = 1, note = "n" } } },
                    new
                    {
                        path = okPath,
                        bookmarks = new object[]
                        {
                            new { id = "bad", ms = -1, note = "n" },
                            new { id = "same", ms = 10, note = "ok" },
                            new { id = "same", ms = 20, note = "dup" }
                        }
                    }
                }
            });
            var badParsed = PlaybackBookmarks.ParseBackup(badShape);
            var badImported = new PlaybackBookmarks(Path.Combine(root, "bad-ok.json"))
                .ImportMany(badParsed.Entries);

            if (!BookmarkLibraryCheck(badParsed.Ok && badParsed.SkippedCount == 2 &&
                                       badParsed.RepairedIdCount == 1 &&
                                       badParsed.Entries.Count == 2 &&
                                       badParsed.Entries[0].FilePath == okPath &&
                                       badParsed.Entries[0].Bookmark.Id == "same" &&
                                       badParsed.Entries[1].Bookmark.Id != "same" &&
                                       badImported.Ok && badImported.AddedCount == 2,
                    "导入备份：坏文件组 / 负毫秒没有跳过计数，或缺失 / 重复 ID 没有补新 ID"))
                return false;

            if (!BookmarkLibraryCheck(
                    !PlaybackBookmarks.ParseBackup("").Ok &&
                    !PlaybackBookmarks.ParseBackup("{不是 JSON").Ok &&
                    !PlaybackBookmarks.ParseBackup("{\"v\":2,\"files\":[]}").Ok &&
                    !PlaybackBookmarks.ParseBackup("{\"v\":1}").Ok,
                    "导入备份：空 / 坏 JSON / 未知版本 / 缺少 files 没有整份拒绝"))
                return false;

            // 合并后超过每文件 / 总数上限：整批拒绝，不能只写一半。
            var capPath = Path.Combine(root, "cap.wav");
            var capJson = JsonSerializer.Serialize(new
            {
                v = 1,
                files = new[]
                {
                    new
                    {
                        path = capPath,
                        bookmarks = Enumerable.Range(0, PlaybackBookmarks.MaximumBookmarksPerFile + 1)
                            .Select(i => new { id = "c" + i, ms = (long)i * 1000, note = "n" }).ToArray()
                    }
                }
            });
            var capParsed = PlaybackBookmarks.ParseBackup(capJson);
            var capFile = Path.Combine(root, "cap.json");
            var capStore = new PlaybackBookmarks(capFile);
            var capResult = capStore.ImportMany(capParsed.Entries);

            if (!BookmarkLibraryCheck(capParsed.Ok && !capResult.Ok &&
                                       capStore.ListAll().Count == 0 && !File.Exists(capFile),
                    "导入备份：超过每文件上限时没有整批拒绝 / 写了部分条目"))
                return false;

            var totalEntries = new List<PlaybackBookmarkLibraryEntry>();
            for (var fileIndex = 0; fileIndex < 50; fileIndex++)
            {
                var path = Path.Combine(root, "total", $"f{fileIndex:00}.wav");
                for (var i = 0; i < 100; i++)
                    totalEntries.Add(new PlaybackBookmarkLibraryEntry(
                        path, new PlaybackBookmark($"t{fileIndex:00}-{i:000}", i * 1000L, "n")));
            }

            var totalStoreFile = Path.Combine(root, "total.json");
            var totalStore = new PlaybackBookmarks(totalStoreFile);
            var filled = totalStore.ImportMany(totalEntries);
            var over = totalStore.ImportMany(new[]
            {
                new PlaybackBookmarkLibraryEntry(
                    Path.Combine(root, "total-extra.wav"), new PlaybackBookmark("extra", 100, "x"))
            });

            if (!BookmarkLibraryCheck(filled.Ok && filled.AddedCount == 5000 &&
                                       !over.Ok && totalStore.ListAll().Count == 5000 &&
                                       !totalStore.ListAll().Any(entry => entry.Bookmark.Id == "extra"),
                    "导入备份：超过总数 5000 时没有整批拒绝，或 5000 条本身的导入不成立"))
                return false;

            // 导入写失败：内存与磁盘原样；只读存储拒绝。
            var failFile = Path.Combine(root, "import-fail.json");
            var failStore = new PlaybackBookmarks(failFile);
            failStore.Add(a, 100, "base");
            var failBytes = File.ReadAllBytes(failFile);
            failStore.BeforeWriteForTest = () => throw new IOException("导入写失败（测试）");
            var failImport = failStore.ImportMany(new[]
            {
                new PlaybackBookmarkLibraryEntry(a, new PlaybackBookmark("new-id", 200, "new"))
            });
            failStore.BeforeWriteForTest = null;

            if (!BookmarkLibraryCheck(!failImport.Ok && failStore.ListAll().Count == 1 &&
                                       failBytes.SequenceEqual(File.ReadAllBytes(failFile)),
                    "导入备份：原子写失败后内存 / 磁盘被改，或没有报告失败"))
                return false;

            var corruptFile = Path.Combine(root, "corrupt.json");
            File.WriteAllText(corruptFile, "{不是 JSON");
            var corrupt = new PlaybackBookmarks(corruptFile);
            var corruptImport = corrupt.ImportMany(parsed.Entries);
            var corruptRestore = corrupt.RestoreMany(parsed.Entries);

            if (!BookmarkLibraryCheck(!corruptImport.Ok &&
                                       corruptImport.Error.Contains("只读", StringComparison.Ordinal) &&
                                       !corruptRestore.Ok &&
                                       corruptRestore.Error.Contains("只读", StringComparison.Ordinal),
                    "书签只读时仍允许导入 / 恢复，或没有说明只读"))
                return false;

            // ---- 撤销恢复：原 ID / 时间 / 备注整批回来；冲突 / 写失败整批拒绝 ----
            var restoreFile = Path.Combine(root, "restore.json");
            var restoreStore = new PlaybackBookmarks(restoreFile);
            restoreStore.Add(a, 1000, "r1");
            restoreStore.Add(a, 2000, "r2");
            restoreStore.Add(b, 3000, "r3");
            var snapshot = restoreStore.ListAll();
            var deleteResult = restoreStore.DeleteMany(snapshot.Select(entry => entry.Key).ToArray());

            if (!BookmarkLibraryCheck(deleteResult.Ok && deleteResult.DeletedCount == 3 &&
                                       restoreStore.ListAll().Count == 0,
                    "撤销恢复：准备阶段没有删光三条书签"))
                return false;

            var restoreWrites = 0;
            restoreStore.BeforeWriteForTest = () => restoreWrites++;
            var restored = restoreStore.RestoreMany(snapshot);
            restoreStore.BeforeWriteForTest = null;
            var restoredReload = new PlaybackBookmarks(restoreFile).ListAll();

            if (!BookmarkLibraryCheck(restored.Ok && restored.RestoredCount == 3 &&
                                       restoreWrites == 1 &&
                                       restoreStore.ListAll().Zip(snapshot).All(pair =>
                                           pair.First.FilePath == pair.Second.FilePath &&
                                           pair.First.Bookmark.Id == pair.Second.Bookmark.Id &&
                                           pair.First.Bookmark.PositionMs == pair.Second.Bookmark.PositionMs &&
                                           pair.First.Bookmark.Note == pair.Second.Bookmark.Note) &&
                                       restoredReload.Zip(snapshot).All(pair =>
                                           pair.First.FilePath == pair.Second.FilePath &&
                                           pair.First.Bookmark.Id == pair.Second.Bookmark.Id &&
                                           pair.First.Bookmark.PositionMs == pair.Second.Bookmark.PositionMs &&
                                           pair.First.Bookmark.Note == pair.Second.Bookmark.Note),
                    "撤销恢复：没有原样恢复 ID / 时间 / 备注，或没落盘 / 写了多次"))
                return false;

            var conflict = restoreStore.RestoreMany(snapshot);

            if (!BookmarkLibraryCheck(!conflict.Ok &&
                                       restoreStore.ListAll().Count == 3 &&
                                       restoreStore.ListAll().Count(entry => entry.Bookmark.Id == snapshot[0].Bookmark.Id) == 1,
                    "撤销恢复：同一个 key 已存在时仍覆盖 / 加出重复项"))
                return false;

            restoreStore.DeleteMany(new[] { snapshot[0].Key });
            restoreStore.BeforeWriteForTest = () => throw new IOException("恢复写失败（测试）");
            var restoreFail = restoreStore.RestoreMany(snapshot);
            restoreStore.BeforeWriteForTest = null;

            if (!BookmarkLibraryCheck(!restoreFail.Ok &&
                                       restoreStore.ListAll().Count == 2 &&
                                       restoreStore.ListAll().All(entry => entry.Key != snapshot[0].Key),
                    "撤销恢复：写盘失败后仍假装恢复成功 / 改了内存"))
                return false;

            Log(44, "书签库二期存储正常：改时间只改毫秒且原子；导出 v1 / 导入幂等合并且不覆盖、撞 ID 补新 ID、坏记录跳过、整份坏 / 超上限 / 只读 / 写失败不改状态；撤销原样恢复并拒绝冲突 / 失败；时间输入解析与回填正确");
            return true;
        }
    }
}

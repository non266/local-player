// 检查点 43：播放书签的独立存储、边界与重新定位迁移（1.52.0）。

using System.Text.Json;

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool TestPlaybackBookmarks()
        {
            if (!CheckBookmarkStoreRoundTripAndValidation()) return false;
            if (!CheckBookmarkStoreFailureAndCaps()) return false;
            if (!CheckBookmarkStoreRelocation()) return false;
            if (!CheckBookmarkShortcutMigration()) return false;
            if (!CheckBookmarkNoteDialog()) return false;
            if (!CheckBookmarkManagerDialog()) return false;
            if (!CheckBookmarksInMainForm()) return false;
            if (!CheckBookmarkAfterPlaybackEnded()) return false;
            if (!CheckBookmarkRelocationInMainForm()) return false;

            TryDeleteDirectory(Path.Combine(AppContext.BaseDirectory, "bookmark-tests"));
            return true;
        }

        private static string NewBookmarkTestDirectory(string name)
        {
            var root = Path.Combine(AppContext.BaseDirectory, "bookmark-tests", name);
            TryDeleteDirectory(root);
            Directory.CreateDirectory(root);
            return root;
        }

        private static bool BookmarkCheck(bool condition, string message)
        {
            if (condition) return true;
            Log(43, message);
            return false;
        }

        private static bool CheckBookmarkStoreRoundTripAndValidation()
        {
            var root = NewBookmarkTestDirectory("store-roundtrip");
            var file = Path.Combine(root, "bookmarks.json");
            var a = Path.Combine(root, "album", "same.wav");
            var b = Path.Combine(root, "other", "same.wav");
            var store = new PlaybackBookmarks(file);

            if (!BookmarkCheck(store.LoadError == null && store.LoadWarning.Length == 0 &&
                               store.List(a).Count == 0, "书签存储：不存在的文件应该按空库读"))
                return false;

            var late = store.Add(a, 15000, "  第一处\r\n重点  ");
            var early = store.Add(a, 5000, "先");
            var other = store.Add(b, 5000, "另一个文件的同名书签");

            if (!BookmarkCheck(late.Ok && early.Ok && other.Ok && late.Bookmark != null &&
                               late.Bookmark.Note == "第一处 重点" &&
                               late.Bookmark.Id.Length > 0 && late.Bookmark.Id != early.Bookmark!.Id,
                    "书签存储：添加失败，或换行 / 首尾空白没有规范化"))
                return false;

            var list = store.List(a.ToUpperInvariant());

            if (!BookmarkCheck(list.Count == 2 && list[0].PositionMs == 5000 &&
                               list[1].PositionMs == 15000 &&
                               list[1].Note == "第一处 重点" &&
                               store.List(b).Count == 1 && store.List(b)[0].Note == "另一个文件的同名书签",
                    "书签存储：没有按时间排序、路径大小写没归一，或同名不同目录串了记录"))
                return false;

            var text = File.ReadAllText(file);

            if (!BookmarkCheck(text.Contains("\"v\": 1", StringComparison.Ordinal) &&
                               text.Contains("\"files\":", StringComparison.Ordinal) &&
                               text.Contains("bookmarks", StringComparison.Ordinal) &&
                               text.Contains("第一处 重点", StringComparison.Ordinal),
                    "书签存储：落盘 JSON 的 v1 结构或可读中文备注不对"))
                return false;

            var bad = new (string? Path, long Ms, string? Note, string What)[]
            {
                ("relative.wav", 1, "x", "相对路径"),
                (@"\\server\share\a.wav", 1, "x", "UNC"),
                ("https://example.test/a.wav", 1, "x", "网络流"),
                ("dvd:///L:", 1, "x", "光盘"),
                (a, -1, "x", "负位置"),
                (a, 1, new string('长', PlaybackBookmarks.MaximumNoteLength + 1), "超长备注"),
                ("", 1, "x", "空路径")
            };

            foreach (var item in bad)
            {
                var rejected = store.Add(item.Path, item.Ms, item.Note);
                if (!BookmarkCheck(!rejected.Ok && rejected.Error.Length > 0,
                        "书签存储：不该收下 " + item.What))
                    return false;
            }

            if (!BookmarkCheck(store.List(a).Count == 2 && store.List(b).Count == 1,
                    "书签存储：被拒绝的添加改动了原有书签"))
                return false;

            var updated = store.UpdateNote(a.ToUpperInvariant(), early.Bookmark!.Id, "  改后\n备注 ");

            if (!BookmarkCheck(updated.Ok && updated.Bookmark != null &&
                               updated.Bookmark.Id == early.Bookmark.Id &&
                               updated.Bookmark.PositionMs == 5000 &&
                               updated.Bookmark.Note == "改后 备注",
                    "书签改备注：没有保留原 ID / 时间，或文字不对"))
                return false;

            var reloaded = new PlaybackBookmarks(file);
            var afterReload = reloaded.List(a);

            if (!BookmarkCheck(reloaded.LoadError == null && afterReload.Count == 2 &&
                               afterReload[0].Note == "改后 备注" &&
                               afterReload[1].Id == late.Bookmark!.Id &&
                               reloaded.List(b).Count == 1,
                    "书签存储：重新读取后顺序 / 备注 / 文件隔离没保住"))
                return false;

            if (!BookmarkCheck(reloaded.Delete(a, early.Bookmark.Id).Ok &&
                               reloaded.List(a).Count == 1 && reloaded.List(b).Count == 1 &&
                               reloaded.Delete(a, "不存在").Ok == false &&
                               reloaded.List(a).Count == 1,
                    "书签删除：删错范围，或删不存在的 ID 也假装成功"))
                return false;

            var afterDelete = new PlaybackBookmarks(file);

            if (!BookmarkCheck(afterDelete.List(a).Count == 1 &&
                               afterDelete.List(a)[0].PositionMs == 15000 &&
                               afterDelete.List(b).Count == 1,
                    "书签删除：重新读取后删除没落盘，或误删了另一个文件"))
                return false;

            Log(43, "书签存储正常：按完整路径隔离、按时间排序、备注规范化、改备注保留 ID 与时间、增删改重启往返、本地路径 / 负位置 / 备注上限拒绝且不污染旧记录");
            return true;
        }

        private static bool CheckBookmarkStoreFailureAndCaps()
        {
            var root = NewBookmarkTestDirectory("store-failure");
            var file = Path.Combine(root, "bookmarks.json");
            var a = Path.Combine(root, "a.wav");
            var b = Path.Combine(root, "b.wav");
            var store = new PlaybackBookmarks(file);
            var added = store.Add(a, 7000, "原文");

            if (!BookmarkCheck(added.Ok && added.Bookmark != null, "书签失败测试：准备书签失败"))
                return false;

            var before = File.ReadAllBytes(file);
            store.BeforeWriteForTest = () => throw new IOException("书签写入测试");

            var failAdd = store.Add(a, 9000, "新加");
            var failUpdate = store.UpdateNote(a, added.Bookmark!.Id, "新备注");
            var failDelete = store.Delete(a, added.Bookmark.Id);

            store.BeforeWriteForTest = null;

            if (!BookmarkCheck(!failAdd.Ok && !failUpdate.Ok && !failDelete.Ok &&
                               store.List(a).Count == 1 &&
                               store.List(a)[0].PositionMs == 7000 &&
                               store.List(a)[0].Note == "原文" &&
                               before.SequenceEqual(File.ReadAllBytes(file)),
                    "书签失败：写盘异常时假装成功、改了内存，或磁盘原文件变了"))
                return false;

            // 损坏的整份文件：原样保留，只读，不允许被新增覆盖。
            var corrupt = Path.Combine(root, "corrupt.json");
            File.WriteAllText(corrupt, "{不是 JSON");
            var corruptStore = new PlaybackBookmarks(corrupt);
            var corruptBefore = File.ReadAllBytes(corrupt);

            if (!BookmarkCheck(corruptStore.LoadError != null && corruptStore.IsReadOnly &&
                               corruptStore.List(a).Count == 0 &&
                               !corruptStore.Add(a, 1, "x").Ok &&
                               !corruptStore.RelocatePaths(new[] { new KeyValuePair<string, string>(a, b) }).Ok &&
                               corruptBefore.SequenceEqual(File.ReadAllBytes(corrupt)),
                    "书签损坏保护：坏 JSON 被当成空库覆盖，或只读状态下仍允许修改"))
                return false;

            var future = Path.Combine(root, "future.json");
            File.WriteAllText(future, "{\"v\":99,\"files\":[]}");
            var futureStore = new PlaybackBookmarks(future);

            if (!BookmarkCheck(futureStore.LoadError != null &&
                               !futureStore.Add(a, 1, "x").Ok &&
                               File.ReadAllText(future) == "{\"v\":99,\"files\":[]}",
                    "书签版本保护：不认识的版本能改 / 被覆盖"))
                return false;

            // 单条坏记录只跳过它；缺 ID / 重 ID 的可用记录保留并补新 ID。
            var partial = Path.Combine(root, "partial.json");
            File.WriteAllText(partial,
                "{\"v\":1,\"files\":[{\"path\":" + JsonSerializer.Serialize(a) +
                ",\"bookmarks\":[{\"id\":\"\",\"ms\":1000,\"note\":\"缺 ID\"}," +
                "{\"id\":\"dup\",\"ms\":2000,\"note\":\"第一次\"}," +
                "{\"id\":\"dup\",\"ms\":3000,\"note\":\"重 ID\"}," +
                "{\"id\":\"bad\",\"ms\":-1,\"note\":\"负位置\"}]}]}");
            var partialStore = new PlaybackBookmarks(partial);
            var partialRows = partialStore.List(a);

            if (!BookmarkCheck(partialStore.LoadError == null &&
                               partialStore.LoadWarning.Contains("忽略", StringComparison.Ordinal) &&
                               partialStore.LoadWarning.Contains("补了新 ID", StringComparison.Ordinal) &&
                               partialRows.Count == 3 && partialRows.Select(row => row.Id).Distinct().Count() == 3 &&
                               partialRows[0].Note == "缺 ID" && partialRows[2].Note == "重 ID",
                    "书签容错：坏记录没跳过、缺 / 重 ID 没有补新，或误伤了有效备注"))
                return false;

            // 100 条 / 文件。
            var oneHundred = Path.Combine(root, "hundred.json");
            File.WriteAllText(oneHundred, BuildBookmarkDocument(new[] { a }, 100));
            var hundredStore = new PlaybackBookmarks(oneHundred);
            var overflow = hundredStore.Add(a, 1000, "第 101 条");

            if (!BookmarkCheck(hundredStore.LoadError == null && hundredStore.List(a).Count == 100 &&
                               !overflow.Ok && overflow.Error.Contains("100", StringComparison.Ordinal) &&
                               hundredStore.List(a).Count == 100,
                    "书签上限：单文件超过 100 条没有拒绝，或把已有记录裁掉"
                    + $"（错误 {hundredStore.LoadError ?? "无"}，警告 {hundredStore.LoadWarning}，"
                    + $"条数 {hundredStore.List(a).Count}，新增成功 {overflow.Ok}，说明「{overflow.Error}」）"))
                return false;

            // 5000 条总量；手工文件已经到上限时保留旧数据，只拒绝新增。
            var many = Path.Combine(root, "many.json");
            var paths = Enumerable.Range(0, 50).Select(i => Path.Combine(root, "many-" + i + ".wav")).ToArray();
            File.WriteAllText(many, BuildBookmarkDocument(paths, 100));
            var manyStore = new PlaybackBookmarks(many);
            var tooMany = manyStore.Add(b, 1000, "超总量");

            if (!BookmarkCheck(manyStore.LoadError == null && manyStore.List(paths[0]).Count == 100 &&
                               !tooMany.Ok && tooMany.Error.Contains("5000", StringComparison.Ordinal) &&
                               manyStore.List(paths[49]).Count == 100,
                    "书签上限：5000 条总量没有拒绝新增，或加载时裁掉了旧书签"))
                return false;

            Log(43, "书签边界正常：写失败不假装成功、内存和磁盘不变；坏 JSON / 新版本只读且原样保留；坏单条跳过并修复 ID；100 条 / 文件、5000 条总量拒绝新增而不丢旧数据");
            return true;
        }

        private static string BuildBookmarkDocument(IReadOnlyList<string> paths, int perFile)
        {
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream))
            {
                writer.WriteStartObject();
                writer.WriteNumber("v", 1);
                writer.WriteStartArray("files");

                for (var p = 0; p < paths.Count; p++)
                {
                    writer.WriteStartObject();
                    writer.WriteString("path", paths[p]);
                    writer.WriteStartArray("bookmarks");

                    for (var i = 0; i < perFile; i++)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("id", "f" + p + "-" + i);
                        writer.WriteNumber("ms", (i + 1) * 1000);
                        writer.WriteString("note", "第 " + (i + 1) + " 条");
                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            return Encoding.UTF8.GetString(stream.ToArray());
        }

        private static bool CheckBookmarkStoreRelocation()
        {
            var root = NewBookmarkTestDirectory("store-relocate");
            var file = Path.Combine(root, "bookmarks.json");
            var oldOne = Path.Combine(root, "old-one.wav");
            var oldTwo = Path.Combine(root, "old-two.wav");
            var oldMoved = Path.Combine(root, "old-moved.wav");
            var target = Path.Combine(root, "target.wav");
            var movedTarget = Path.Combine(root, "moved-target.wav");
            var store = new PlaybackBookmarks(file);

            store.Add(oldOne, 10000, "第一条");
            store.Add(oldOne, 20000, "同备注");
            store.Add(oldTwo, 20000, "同备注");
            store.Add(oldMoved, 30000, "搬到空目标");
            store.Add(target, 10000, "目标原有");
            store.Add(target, 40000, "目标另一处");

            var pairs = new List<KeyValuePair<string, string>>
            {
                new(oldOne, target),
                new(oldTwo, target),
                new(oldMoved, movedTarget),
                new(Path.Combine(root, "missing.wav"), Path.Combine(root, "missing-target.wav"))
            };

            var result = store.RelocatePaths(pairs);
            var targetRows = store.List(target);

            if (!BookmarkCheck(result.Ok && result.MergedFiles == 2 && result.MovedFiles == 1 &&
                               result.BookmarkCount == 4 && result.MissingFiles == 1 &&
                               store.List(oldOne).Count == 0 && store.List(oldTwo).Count == 0 &&
                               store.List(oldMoved).Count == 0 &&
                               targetRows.Count == 5 &&
                               targetRows.Count(row => row.PositionMs == 20000 && row.Note == "同备注") == 2 &&
                               targetRows.Any(row => row.Note == "目标原有") &&
                               store.List(movedTarget).Count == 1 &&
                               targetRows.Select(row => row.Id).Distinct().Count() == targetRows.Count &&
                               store.List(movedTarget).Select(row => row.Id).Distinct().Count() == 1,
                    "书签迁移：合并 / 搬到空目标 / 计数不对，或同备注 / 同位置 / 目标原有条目丢了、撞了 ID"))
                return false;

            var reloaded = new PlaybackBookmarks(file);

            if (!BookmarkCheck(reloaded.List(target).Count == 5 &&
                               reloaded.List(target).Any(row => row.Note == "目标原有") &&
                               reloaded.List(movedTarget).Count == 1 &&
                               reloaded.List(oldOne).Count == 0,
                    "书签迁移：成功结果没有完整落盘"))
                return false;

            // 写失败：旧路径仍保留，目标仍只有原来的，磁盘逐字节不变。
            var before = File.ReadAllBytes(file);
            var another = Path.Combine(root, "another.wav");
            store.Add(another, 60000, "要迁的");
            before = File.ReadAllBytes(file);
            store.BeforeWriteForTest = () => throw new IOException("迁移写失败");
            var failurePairs = new[]
            {
                new KeyValuePair<string, string>(another, target),
                new KeyValuePair<string, string>(target, movedTarget)
            };
            var failed = store.RelocatePaths(failurePairs);
            store.BeforeWriteForTest = null;

            if (!BookmarkCheck(!failed.Ok && failed.Error.Length > 0 &&
                               store.List(another).Count == 1 && store.List(target).Count == 5 &&
                               store.List(movedTarget).Count == 1 &&
                               before.SequenceEqual(File.ReadAllBytes(file)),
                    "书签迁移失败：改了一半、删了旧条目，或磁盘被写了"))
                return false;

            Log(43, "书签迁移正常：旧路径只迁一次、目标已有书签全合并并保留同位置 / 同备注、撞 ID 补新、空目标照搬；写失败旧书签与新目标都保持原样");
            return true;
        }

        private static bool CheckBookmarkShortcutMigration()
        {
            var normal = ShortcutBinding.ResolveEffective(new List<string>(), out var normalWarnings);

            if (!BookmarkCheck(normalWarnings.Count == 0 &&
                               normal[PlayerCommandId.BookmarkAdd].SequenceEqual(
                                   new[] { Keys.Control | Keys.B }), "书签快捷键：没有冲突时默认不是 Ctrl+B"))
                return false;

            var effective = ShortcutBinding.ResolveEffective(
                new List<string> { "Stop=Ctrl+B" }, out var warnings);

            if (!BookmarkCheck(warnings.Count > 0 &&
                               effective[PlayerCommandId.Stop].SequenceEqual(
                                   new[] { Keys.Control | Keys.B }) &&
                               effective[PlayerCommandId.BookmarkAdd].Length == 0 &&
                               warnings.Any(text => text.Contains("添加书签", StringComparison.Ordinal)) &&
                               warnings.Any(text => text.Contains("停止", StringComparison.Ordinal)),
                    "书签快捷键迁移：老用户已把 Ctrl+B 明确改给停止时，新命令仍抢了这个键，或没有说明"))
                return false;

            var custom = ShortcutBinding.ResolveEffective(
                new List<string> { "BookmarkAdd=Ctrl+Shift+B" }, out var customWarnings);

            if (!BookmarkCheck(customWarnings.Count == 0 &&
                               custom[PlayerCommandId.BookmarkAdd].SequenceEqual(
                                   new[] { Keys.Control | Keys.Shift | Keys.B }) &&
                               custom[PlayerCommandId.Stop].SequenceEqual(new[] { Keys.S }),
                    "书签快捷键：用户明确改过的新命令键没有生效，或误伤了其它默认键"))
                return false;

            Log(43, "书签快捷键解析正常：默认 Ctrl+B；老用户已把该键分给别的命令时保留旧绑定、新命令本次不占键并提示；可明确改键且不影响别的默认");
            return true;
        }
    }
}

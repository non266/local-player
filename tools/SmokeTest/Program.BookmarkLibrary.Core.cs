// 检查点 44：跨文件播放书签库的存储、批量删除与纯视图逻辑（1.53.0）。

using System.Text.Json;

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool TestBookmarkLibrary()
        {
            if (!CheckBookmarkLibraryStoreAndView()) return false;
            if (!CheckBookmarkLibraryBatchDelete()) return false;
            if (!CheckBookmarkLibraryPhase2Store()) return false;
            if (!CheckBookmarkLibraryDialog()) return false;
            if (!CheckBookmarkLibraryInMainForm()) return false;
            if (!CheckBookmarkLibraryPhase2InMainForm()) return false;

            TryDeleteDirectory(Path.Combine(AppContext.BaseDirectory, "bookmark-library-tests"));
            return true;
        }

        private static string NewBookmarkLibraryTestDirectory(string name)
        {
            var root = Path.Combine(AppContext.BaseDirectory, "bookmark-library-tests", name);
            TryDeleteDirectory(root);
            Directory.CreateDirectory(root);
            return root;
        }

        private static bool BookmarkLibraryCheck(bool condition, string message)
        {
            if (condition) return true;
            Log(44, message);
            return false;
        }

        private static bool CheckBookmarkLibraryStoreAndView()
        {
            var root = NewBookmarkLibraryTestDirectory("store-view");
            var file = Path.Combine(root, "bookmarks.json");
            var a = Path.Combine(root, "album", "same.wav");
            var b = Path.Combine(root, "disk2", "same.wav");
            var c = Path.Combine(root, "other", "track.mp3");
            var d = Path.Combine(root, "third", "unique.flac");

            // 两个文件故意用同一个 ID：书签只在文件内唯一，库的选择和操作不能只看 ID。
            WriteBookmarkDocument(file, new[]
            {
                new BookmarkFixtureFile(a, new[]
                {
                    new BookmarkFixture("a-early", 1000, "Alpha 重点"),
                    new BookmarkFixture("a-late", 5000, "Beta")
                }),
                new BookmarkFixtureFile(b, new[] { new BookmarkFixture("dup", 5000, "Gamma") }),
                new BookmarkFixtureFile(c, new[] { new BookmarkFixture("dup", 300, "Delta") }),
                new BookmarkFixtureFile(d, new[] { new BookmarkFixture("quiet", 3000, "") })
            });

            var store = new PlaybackBookmarks(file);
            var all = store.ListAll();

            if (!BookmarkLibraryCheck(store.LoadError == null && all.Count == 5 &&
                                       all.Select(entry => entry.FilePath).Distinct().Count() == 4 &&
                                       all[0].FilePath == a && all[0].Bookmark.Id == "a-early" &&
                                       all[1].Bookmark.Id == "a-late" &&
                                       all.Any(entry => entry.FilePath == b && entry.Bookmark.Id == "dup") &&
                                       all.Any(entry => entry.FilePath == c && entry.Bookmark.Id == "dup") &&
                                       all[^1].FilePath == d && all[^1].Bookmark.Note.Length == 0,
                    "书签库存储：ListAll 没按完整路径列出全部文件，漏了同 ID 的另一个文件，或把空备注 / 顺序弄错"))
                return false;

            // 调用方改得到的数组不能影响存储里的数据。
            if (all is PlaybackBookmarkLibraryEntry[] mutable) mutable[0] = all[1];

            if (!BookmarkLibraryCheck(store.ListAll()[0].Bookmark.Id == "a-early" &&
                                       store.ListAll().Count == 5 &&
                                       BookmarkLibraryView.CountFiles(store.ListAll()) == 4,
                    "书签库存储：ListAll 暴露了内部列表，或 Distinct 文件数算错"))
                return false;

            var queriedAll = store.ListAll().ToList();

            var alpha = BookmarkLibraryView.Filter(queriedAll, "same alpha");
            var beta = BookmarkLibraryView.Filter(queriedAll, "album BETA");
            var same = BookmarkLibraryView.Filter(queriedAll, "SAME");
            var none = BookmarkLibraryView.Filter(queriedAll, "重点 不存在");
            var blank = BookmarkLibraryView.Filter(queriedAll, " \t ");

            if (!BookmarkLibraryCheck(alpha.Count == 1 && alpha[0].Bookmark.Id == "a-early" &&
                                       beta.Count == 1 && beta[0].Bookmark.Id == "a-late" &&
                                       same.Count == 3 &&
                                       same.Select(entry => entry.FilePath).Distinct().Count() == 2 &&
                                       none.Count == 0 && blank.Count == 5 &&
                                       queriedAll.Count == 5,
                    "书签库搜索：多关键字不是全部命中、没有跨文件名 / 路径 / 备注找、大小写或空查询不对，或筛选改了源集合"))
                return false;

            var byFile = BookmarkLibraryView.Sort(queriedAll, BookmarkLibrarySortField.FileName, false);
            var byFileDesc = BookmarkLibraryView.Sort(queriedAll, BookmarkLibrarySortField.FileName, true);
            var byTime = BookmarkLibraryView.Sort(queriedAll, BookmarkLibrarySortField.Time, false);
            var byTimeDesc = BookmarkLibraryView.Sort(queriedAll, BookmarkLibrarySortField.Time, true);
            var byPath = BookmarkLibraryView.Sort(queriedAll, BookmarkLibrarySortField.Path, false);
            var byNote = BookmarkLibraryView.Sort(queriedAll, BookmarkLibrarySortField.Note, false);

            if (!BookmarkLibraryCheck(
                    byFile.Select(entry => entry.Bookmark.Id).SequenceEqual(new[]
                        { "a-early", "a-late", "dup", "dup", "quiet" }) &&
                    byFileDesc[0].Bookmark.Id == "quiet" && byFileDesc[1].Bookmark.Id == "dup" &&
                    byFileDesc[1].FilePath == c &&
                    byFileDesc[2].Bookmark.Id == "a-early" &&
                    byFileDesc[^1].FilePath == b &&
                    byTime.Select(entry => entry.Bookmark.PositionMs).SequenceEqual(new long[]
                        { 300, 1000, 3000, 5000, 5000 }) &&
                    byTime[3].FilePath == a && byTime[4].FilePath == b &&
                    byTimeDesc[0].FilePath == a && byTimeDesc[1].FilePath == b &&
                    byPath[0].FilePath == a && byPath[^1].FilePath == d &&
                    byNote[0].Bookmark.Id == "quiet" && byNote[1].Bookmark.Id == "a-early" &&
                    byNote[2].Bookmark.Id == "a-late" && byNote[3].Bookmark.Id == "dup" &&
                    byNote[3].FilePath == c && byNote[4].Bookmark.Id == "dup" && byNote[4].FilePath == b,
                    "书签库排序：文件名 / 路径 / 时间 / 备注的升降序或同值次序不对（时间应按毫秒而不是显示文字）"))
                return false;

            var applied = BookmarkLibraryView.Apply(queriedAll, "same", BookmarkLibrarySortField.Time, true);

            if (!BookmarkLibraryCheck(applied.Count == 3 && applied[0].Bookmark.Id == "a-late" &&
                                       applied[1].FilePath == b && applied[2].Bookmark.Id == "a-early" &&
                                       queriedAll.Count == 5,
                    "书签库 Apply：没有先过滤再排序，或改动了传入快照"))
                return false;

            Log(44, "书签库纯逻辑正常：全部文件的书签一次列出、重复 ID 跨文件保留；多关键字跨文件名 / 路径 / 备注搜索；文件名 / 路径 / 时间 / 备注升降序确定，筛选和排序都不写盘");
            return true;
        }

        private sealed class BookmarkFixture
        {
            public BookmarkFixture(string id, long ms, string note)
            {
                Id = id;
                Ms = ms;
                Note = note;
            }

            public string Id { get; }

            public long Ms { get; }

            public string Note { get; }
        }

        private sealed class BookmarkFixtureFile
        {
            public BookmarkFixtureFile(string path, BookmarkFixture[] bookmarks)
            {
                Path = path;
                Bookmarks = bookmarks;
            }

            public string Path { get; }

            public BookmarkFixture[] Bookmarks { get; }
        }

        private static void WriteBookmarkDocument(string file, BookmarkFixtureFile[] files)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var document = new
            {
                v = 1,
                files = files.Select(fixture => new
                {
                    path = fixture.Path,
                    bookmarks = fixture.Bookmarks.Select(bookmark => new
                    {
                        id = bookmark.Id,
                        ms = bookmark.Ms,
                        note = bookmark.Note
                    }).ToArray()
                }).ToArray()
            };
            File.WriteAllText(file, JsonSerializer.Serialize(document));
        }

        private static bool CheckBookmarkLibraryBatchDelete()
        {
            var root = NewBookmarkLibraryTestDirectory("batch-delete");
            var file = Path.Combine(root, "bookmarks.json");
            var a = Path.Combine(root, "a.wav");
            var b = Path.Combine(root, "b.wav");
            var store = new PlaybackBookmarks(file);
            var a1 = store.Add(a, 1000, "第一条").Bookmark!;
            store.Add(a, 2000, "第二条");
            var b1 = store.Add(b, 3000, "另一个文件").Bookmark!;
            var writes = 0;
            store.BeforeWriteForTest = () => writes++;

            var result = store.DeleteMany(new[]
            {
                new PlaybackBookmarkKey(a, a1.Id),
                new PlaybackBookmarkKey(a.ToUpperInvariant(), a1.Id),
                new PlaybackBookmarkKey(b, b1.Id)
            });
            store.BeforeWriteForTest = null;

            if (!BookmarkLibraryCheck(result.Ok && result.DeletedCount == 2 && result.EmptiedFiles == 1 &&
                                       writes == 1 && store.List(a).Count == 1 &&
                                       store.List(a)[0].Note == "第二条" && store.List(b).Count == 0 &&
                                       store.ListAll().Count == 1,
                    "书签批量删除：重复 key 没有去重、同文件只删一条留下空组、没有一次写完成，或计数不对"
                    + $"（成功 {result.Ok}，删除 {result.DeletedCount}，清掉文件组 {result.EmptiedFiles}，"
                    + $"写入 {writes}，A {store.List(a).Count}，B {store.List(b).Count}）"))
                return false;

            var reloaded = new PlaybackBookmarks(file);

            if (!BookmarkLibraryCheck(reloaded.List(a).Count == 1 &&
                                       reloaded.List(a)[0].Note == "第二条" &&
                                       reloaded.List(b).Count == 0,
                    "书签批量删除：删除结果没有真实落盘，或删错了同文件里的其他书签"))
                return false;

            // 多条中只要有一条不存在就整次拒绝，并且连磁盘都不尝试写。
            var failFile = Path.Combine(root, "failure.json");
            var failureStore = new PlaybackBookmarks(failFile);
            var fa = failureStore.Add(a, 1000, "保留一").Bookmark!;
            var fb = failureStore.Add(b, 2000, "保留二").Bookmark!;
            var before = File.ReadAllBytes(failFile);
            var failWrites = 0;
            failureStore.BeforeWriteForTest = () => failWrites++;

            var mixed = failureStore.DeleteMany(new[]
            {
                new PlaybackBookmarkKey(a, fa.Id),
                new PlaybackBookmarkKey(a, "已经不在")
            });

            if (!BookmarkLibraryCheck(!mixed.Ok && mixed.Error.Length > 0 && failWrites == 0 &&
                                       failureStore.ListAll().Count == 2 &&
                                       before.SequenceEqual(File.ReadAllBytes(failFile)),
                    "书签批量删除：混入一个不存在的 key 后仍删了别的书签、尝试了写盘，或修改了内存 / 文件"))
                return false;

            failureStore.BeforeWriteForTest = () =>
            {
                failWrites++;
                throw new IOException("书签批量写失败（测试）");
            };
            var failed = failureStore.DeleteMany(new[]
            {
                new PlaybackBookmarkKey(a, fa.Id),
                new PlaybackBookmarkKey(b, fb.Id)
            });
            failureStore.BeforeWriteForTest = null;

            if (!BookmarkLibraryCheck(!failed.Ok && failWrites == 1 &&
                                       failureStore.ListAll().Count == 2 &&
                                       failureStore.List(a)[0].Id == fa.Id &&
                                       failureStore.List(b)[0].Id == fb.Id &&
                                       before.SequenceEqual(File.ReadAllBytes(failFile)),
                    "书签批量删除：原子写抛异常后假装成功、只删了一部分，或内存 / 原文件被改了"))
                return false;

            failWrites = 0;
            var empty = failureStore.DeleteMany(Array.Empty<PlaybackBookmarkKey>());
            var invalidPath = failureStore.DeleteMany(new[]
            {
                new PlaybackBookmarkKey("relative.wav", fa.Id)
            });
            var blankId = failureStore.DeleteMany(new[]
            {
                new PlaybackBookmarkKey(a, " ")
            });

            if (!BookmarkLibraryCheck(empty.Ok && empty.DeletedCount == 0 && failWrites == 0 &&
                                       !invalidPath.Ok && !blankId.Ok &&
                                       failureStore.ListAll().Count == 2,
                    "书签批量删除：空选择也写盘，或相对路径 / 空 ID 没有被拒绝"))
                return false;

            var corruptFile = Path.Combine(root, "corrupt.json");
            File.WriteAllText(corruptFile, "{不是 JSON");
            var corruptBefore = File.ReadAllBytes(corruptFile);
            var corrupt = new PlaybackBookmarks(corruptFile);
            var readOnly = corrupt.DeleteMany(new[] { new PlaybackBookmarkKey(a, "whatever") });

            if (!BookmarkLibraryCheck(!readOnly.Ok &&
                                       readOnly.Error.Contains("只读", StringComparison.Ordinal) &&
                                       corruptBefore.SequenceEqual(File.ReadAllBytes(corruptFile)),
                    "书签批量删除：只读文件仍允许删除，或覆盖了原文件"))
                return false;

            Log(44, "书签库批量删除正常：跨文件一次原子写、重复 key 去重、空文件组清掉；混入失效 key 时一条都不删，写失败内存与磁盘保持原样，只读 / 非法键拒绝");
            return true;
        }
    }
}

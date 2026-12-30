using LyricHit = 播放器.Core.LrcApi.LyricHit;
using System.Threading.Tasks;

namespace SmokeTest
{
    internal static partial class Program
    {
        /// <summary>1.56.0：LrcApi 的逐字扩展（response=json → lxlyric）与行级歌词合并。</summary>
        private static bool CheckOnlineEnhancedLyrics()
        {
            bool Check(bool condition, string message)
            {
                if (condition) return true;
                Log(16, "在线逐字歌词：" + message);
                return false;
            }

            // 这个步骤里已经创建过窗体：同步等待时必须在没有 UI 同步上下文的线程上跑，
            // 否则 ConfigureAwait(true) 的续体会排队到被阻塞的 UI 线程上，直接死锁。
            LrcApi.Result<LyricsDocument> Fetch(FakeLrcApiServer server) =>
                Task.Run(() => LrcApi.FetchLyricsAsync(
                        new LrcApi.Endpoint(server.BaseUrl, null), "测试歌曲", "测试专辑", "测试歌手"))
                    .GetAwaiter().GetResult();

            var root = Path.Combine(AppContext.BaseDirectory, "online-enhanced-tests");
            TryDeleteDirectory(root);
            Directory.CreateDirectory(root);

            try
            {
                // ---- LX → 增强 LRC → 合并行级译文 / 未覆盖行 ----
                const string mainLrc = "[00:01.00]逐字第一句\n[00:01.00]English line\n[00:03.00]第二句\n[00:05.00]行级独有\n";
                const string wordLrc =
                    "[00:01.000]<0,300>逐<300,300>字<600,400>第<1000,400>一<1400,600>句\n" +
                    "[00:03.000]<0,300>第<300,300>二<600,300>句";
                var merged = LxLyrics.Combine(mainLrc, wordLrc, "unit");
                var fill = LyricsKaraoke.FillAt(merged, 0, TimeSpan.FromMilliseconds(1450));

                if (!Check(merged.Lines.Count == 4 &&
                           merged.Lines[0].Text == "逐字第一句" &&
                           merged.Lines[0].Words.Count == 5 &&
                           merged.Lines[0].Words[0].Start == TimeSpan.FromSeconds(1) &&
                           merged.Lines[0].Words[0].End == TimeSpan.FromMilliseconds(1300) &&
                           merged.Lines[0].Words[4].End == TimeSpan.FromSeconds(3) &&
                           merged.Lines[1].Text == "English line" &&
                           merged.Lines[1].Words.Count == 0 &&
                           merged.Lines[2].Text == "第二句" &&
                           merged.Lines[2].Words.Count == 3 &&
                           merged.Lines[3].Text == "行级独有" &&
                           merged.Lines[3].Words.Count == 0 &&
                           fill.HasValue && Math.Abs(fill.Value - 1.5) < 0.001,
                    "合并：逐字主句没有优先、译文被丢、重复主句没去掉、未覆盖行丢失，或 FillAt 不对"))
                    return false;

                var mergedRound = LyricsDocument.Parse(merged.ToLrcText(), "unit");

                if (!Check(mergedRound.Lines.Count == 4 &&
                           mergedRound.Lines[0].Words.Count == 5 &&
                           mergedRound.Lines[0].Words[0].End == TimeSpan.FromMilliseconds(1300) &&
                           mergedRound.Lines[0].Words[4].End == TimeSpan.FromSeconds(3) &&
                           mergedRound.Lines[1].Words.Count == 0 &&
                           mergedRound.Lines[2].Words.Count == 3,
                    "合并：ToLrcText 再解析后词时间或译文行对不上"))
                    return false;

                // 显式时长 / 词间空隙 / 零时长末词：写回再读回仍保持 End，不用下一词开始来猜。
                var gap = LxLyrics.Combine(null, "[00:01.000]<0,100>A<500,100>B", "gap");
                var gapRound = LyricsDocument.Parse(gap.ToLrcText(), "gap");
                var gapFill = LyricsKaraoke.FillAt(gapRound, 0, TimeSpan.FromMilliseconds(1300));

                if (!Check(gap.Lines.Count == 1 && gap.Lines[0].Words.Count == 2 &&
                           gap.Lines[0].Words[0].End == TimeSpan.FromMilliseconds(1100) &&
                           gapRound.Lines[0].Words[0].End == TimeSpan.FromMilliseconds(1100) &&
                           gapRound.Lines[0].Words[1].Start == TimeSpan.FromMilliseconds(1500) &&
                           gapFill.HasValue && Math.Abs(gapFill.Value - 1.0) < 0.001,
                    "时长 / 空隙：显式结束标签丢失，或 FillAt 在空隙里继续推进"))
                    return false;

                var zero = LxLyrics.Combine(null, "[00:01.000]<0,100>A<200,0>B", "zero");
                var zeroRound = LyricsDocument.Parse(zero.ToLrcText(), "zero");
                var zeroFill = LyricsKaraoke.FillAt(zeroRound, 0, TimeSpan.FromMilliseconds(1250));

                if (!Check(zero.Lines[0].Words.Count == 2 &&
                           zero.Lines[0].Words[1].Start == TimeSpan.FromMilliseconds(1200) &&
                           zero.Lines[0].Words[1].End == TimeSpan.FromMilliseconds(1200) &&
                           zeroRound.Lines[0].Words[1].End == TimeSpan.FromMilliseconds(1200) &&
                           zeroFill.HasValue && Math.Abs(zeroFill.Value - 2.0) < 0.001,
                    "零时长末词：写回后 End 被拉长，或没有立即算唱完"))
                    return false;

                var relative = LxLyrics.Combine(null, "[01:02.500]<100,200>你<300,0>好", "rel");

                if (!Check(relative.Lines.Count == 1 &&
                           relative.Lines[0].Time == TimeSpan.FromMilliseconds(62500) &&
                           relative.Lines[0].Words.Count == 2 &&
                           relative.Lines[0].Words[0].Start == TimeSpan.FromMilliseconds(62600) &&
                           relative.Lines[0].Words[0].End == TimeSpan.FromMilliseconds(62800) &&
                           relative.Lines[0].Words[1].Start == TimeSpan.FromMilliseconds(62800) &&
                           relative.Lines[0].Words[1].End == TimeSpan.FromMilliseconds(62800),
                    "LX 转换：行内偏移没有加到行首、零时长处理不对，或小时 / 毫秒换算出错"))
                    return false;

                var fallback = LxLyrics.Combine(
                    "[00:01.00]原文", "[00:01.000]<0,300>逐<100,300>乱", "bad");

                if (!Check(fallback.Lines.Count == 1 && fallback.Lines[0].Text == "原文" &&
                           fallback.Lines[0].Words.Count == 0,
                    "时间倒退 / 重叠的 LX 行没有退回原行级歌词，或编出了词时间"))
                    return false;

                var offset = LxLyrics.Combine(
                    "[offset:500]\n[00:02.00]原文", "[00:02.000]<0,200>原<200,200>文", "off");

                if (!Check(offset.Lines.Count == 1 &&
                           offset.Lines[0].Time == TimeSpan.FromMilliseconds(1500) &&
                           offset.Lines[0].Words.Count == 2 &&
                           offset.Lines[0].Words[0].Start == TimeSpan.FromMilliseconds(1500) &&
                           offset.Lines[0].Words[1].End == TimeSpan.FromMilliseconds(1900),
                    "行级 LRC 的 [offset:] 没有同步应用到逐字时间"))
                    return false;

                if (!Check(LxLyrics.HasWordTiming("[00:01.000]<0,300>逐<300,300>字") &&
                           !LxLyrics.HasWordTiming("[00:01.000]没有词时间") &&
                           LxLyrics.ToPlainText("[00:01.000]<0,300>逐<300,300>字") == "逐字",
                    "HasWordTiming / ToPlainText 对逐字或纯行级文本判断不对"))
                    return false;

                // ---- 单曲 JSON 解析 + 候选数据形状 ----
                if (!Check(
                        LrcApi.TryParseSingleLyricsJson(
                            "{\"lyric\":\"L\",\"lxlyric\":\"X\",\"karaoke\":true}",
                            out var lineText, out var wordText) &&
                        lineText == "L" && wordText == "X" &&
                        !LrcApi.TryParseSingleLyricsJson("[00:01.00]普通 LRC", out _, out _) &&
                        !LrcApi.TryParseSingleLyricsJson("<html>错误页</html>", out _, out _) &&
                        !LrcApi.TryParseSingleLyricsJson("{\"detail\":\"Not Found\"}", out _, out _),
                    "单曲 JSON：lyric / lxlyric 没读出来，或把普通 LRC / HTML / 别的 JSON 当成扩展响应"))
                    return false;

                var wordOnly = new LyricHit(
                    "w", "歌", "手", string.Empty, null,
                    "[00:01.000]<0,300>逐<300,300>字");
                var wordOnlyDoc = LrcApi.ParseHitLyrics(wordOnly);

                if (!Check(wordOnly.HasLyrics && wordOnly.HasWordTiming && wordOnly.IsSynchronized &&
                           wordOnly.PreviewText == "逐字" &&
                           wordOnlyDoc != null && wordOnlyDoc.Lines.Count == 1 &&
                           wordOnlyDoc.Lines[0].Words.Count == 2 &&
                           OnlineCandidateDialog.DescribeLyricsKindForTest(wordOnly) == "逐字" &&
                           OnlineCandidateDialog.DescribeLyricsKindForTest(
                               new LyricHit("p", "歌", "手", "[00:01.00]普通")) == "带时间轴",
                    "只有 lxlyric 的候选不可用 / 预览不对 / 没标成逐字，或普通候选被误标"))
                    return false;

                var dialogHits = new List<LyricHit>
                {
                    wordOnly,
                    new("plain", "歌", "手", "[00:01.00]普通")
                };
                using var candidateDialog = new OnlineCandidateDialog(
                    "歌", "手", dialogHits, hasCurrentCover: false,
                    serviceLabel: "http://127.0.0.1:1", totalCandidates: 2);

                if (!Check(candidateDialog.SelectForTest("w") &&
                           candidateDialog.UseLyricsForTest &&
                           candidateDialog.ApplyEnabledForTest &&
                           candidateDialog.PreviewTextForTest.Contains("逐字", StringComparison.Ordinal) &&
                           candidateDialog.BuildChoiceForTest() is { UseLyrics: true },
                    "候选窗口：只有逐字的候选不能勾选歌词 / 预览 / 确认"))
                    return false;

                // ---- 写盘缓存：逐字 与显式空隙一起往返 ----
                var cache = new OnlineCache(Path.Combine(root, "lyrics-cache"));
                var cachedMedia = Path.Combine(root, "song.flac");
                var cacheDoc = LxLyrics.Combine(
                    "[00:01.00]AB", "[00:01.000]<0,100>A<200,100>B<400,0>", "cache");
                cache.WriteLyrics(cachedMedia, cacheDoc);

                if (!Check(cache.TryReadLyrics(cachedMedia, out var cached) && cached != null &&
                           cached.Lines.Count == 1 && cached.Lines[0].Words.Count == 2 &&
                           cached.Lines[0].Words[0].End == TimeSpan.FromMilliseconds(1100) &&
                           cached.Lines[0].Words[1].End == TimeSpan.FromMilliseconds(1300) &&
                           LyricsKaraoke.FillAt(cached, 0, TimeSpan.FromMilliseconds(1150)) is { } cachedFill &&
                           Math.Abs(cachedFill - 1.0) < 0.001,
                    "在线缓存：逐字空隙的显式 End 没保住，或读回后 FillAt 不同"))
                    return false;

                // ---- 假服务器：支持的 / 不支持的 / 拒绝参数的服务 ----
                using (var server = new FakeLrcApiServer { EnhancedLyrics = true })
                {
                    var result = Fetch(server);
                    var mergedFill = result.Value == null
                        ? null
                        : LyricsKaraoke.FillAt(result.Value, 0, TimeSpan.FromMilliseconds(1450));

                    if (!Check(result.Ok && result.Value != null &&
                               result.Message.Contains("逐字时间轴", StringComparison.Ordinal) &&
                               result.Value.Lines.Count == 3 &&
                               result.Value.Lines[0].Words.Count == 5 &&
                               result.Value.Lines[0].Text == "逐字第一句" &&
                               result.Value.Lines[1].Text == "English line" &&
                               result.Value.Lines[1].Words.Count == 0 &&
                               result.Value.Lines[2].Words.Count == 3 &&
                               mergedFill.HasValue && Math.Abs(mergedFill.Value - 1.5) < 0.001 &&
                               server.RequestCount == 1 &&
                               server.Paths.Any(path => path.Contains("response=json", StringComparison.Ordinal)),
                        "服务支持扩展时：没有带 response=json、没有逐字优先 / 译文保留，或消息不对"))
                        return false;
                }

                using (var server = new FakeLrcApiServer { EnhancedNoWords = true })
                {
                    var result = Fetch(server);

                    if (!Check(result.Ok && result.Value != null &&
                               !result.Message.Contains("逐字", StringComparison.Ordinal) &&
                               result.Message.Contains("带时间轴", StringComparison.Ordinal) &&
                               result.Value.Lines.Count == 2 &&
                               result.Value.Lines.All(line => line.Words.Count == 0),
                        "服务返回 karaoke=false / 空 lxlyric 时：没有退回只有整行的歌词，或谎称有逐字"))
                        return false;
                }

                using (var server = new FakeLrcApiServer())
                {
                    var result = Fetch(server);

                    if (!Check(result.Ok && result.Value != null &&
                               result.Message.Contains("带时间轴", StringComparison.Ordinal) &&
                               !result.Message.Contains("逐字", StringComparison.Ordinal) &&
                               result.Value.Lines.All(line => line.Words.Count == 0) &&
                               server.RequestCount == 2 &&
                               server.Paths.All(path => path.Contains("response=json", StringComparison.Ordinal)),
                        "服务忽略 response=json 时：普通 LRC 路径 / 消息 / 请求数变了，或把普通响应当成 JSON"))
                        return false;
                }

                using (var server = new FakeLrcApiServer { RejectResponseJson = true })
                {
                    var result = Fetch(server);

                    if (!Check(result.Ok && result.Value != null &&
                               result.Message.Contains("带时间轴", StringComparison.Ordinal) &&
                               result.Value.Lines.All(line => line.Words.Count == 0) &&
                               server.RequestCount == 4 &&
                               server.Paths.Any(path =>
                                   path.StartsWith("/api/v1/lyrics/single", StringComparison.Ordinal) &&
                                   !path.Contains("response=json", StringComparison.Ordinal)) &&
                               server.Paths.Any(path =>
                                   path.StartsWith("/lyrics", StringComparison.Ordinal) &&
                                   !path.Contains("response=json", StringComparison.Ordinal)),
                        "服务拒绝 response=json 参数时：没有去掉参数重试并正常走普通 LRC"))
                        return false;
                }

                using (var server = new FakeLrcApiServer
                       {
                           EnhancedCandidates = true,
                           LegacyLyrics = false
                       })
                {
                    var result = Fetch(server);

                    if (!Check(result.Ok && result.Value != null &&
                               result.Message.Contains("逐字时间轴", StringComparison.Ordinal) &&
                               result.Value.Lines.Count == 2 &&
                               result.Value.Lines[0].Words.Count == 5 &&
                               result.Value.Lines[1].Words.Count == 5 &&
                               server.RequestCount == 3,
                        "搜索候选带 lxlyric 时：自动挑选没有应用逐字，或多发了请求"
                        + $"（ok={result.Ok}，msg={result.Message}，lines={result.Value?.Lines.Count}，"
                        + $"words={(result.Value == null ? "null" : string.Join(",", result.Value.Lines.Select(line => line.Words.Count)))}，"
                        + $"requests={server.RequestCount}，paths={string.Join(" | ", server.Paths)}）"))
                        return false;
                }

                using (var server = new FakeLrcApiServer
                       {
                           EnhancedCandidatesOnlyWord = true,
                           LegacyLyrics = false
                       })
                {
                    var result = Fetch(server);

                    if (!Check(result.Ok && result.Value != null &&
                               result.Message.Contains("逐字时间轴", StringComparison.Ordinal) &&
                               result.Value.Lines.Count == 2 &&
                               result.Value.Lines[0].Words.Count == 5,
                        "候选只有 lxlyric（lyrics 为空）时：被当成没有歌词，或没有选到带逐字的那条"))
                        return false;
                }

                Log(16, "在线逐字歌词正常：LX 相对偏移 / 时长 / 零时长 / 空隙 / [offset:] / 坏行降级与行级合并（保留译文、去重、未匹配行不动）；单曲 JSON 的 response=json 在支持 / 不支持 / 400 重试时分别得到逐字 / 整行 / 普通路径；候选带 lxlyric 或只有 lxlyric 时可预览 / 应用；缓存往返与 FillAt 保持显式结束时间");
                return true;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }
    }
}

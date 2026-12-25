// 第 42 项新增（1.49.0）：重新定位时把播放历史、按文件调整与手选在线缓存迁到新路径。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckRelocationMemoryCore()
        {
            var historyPath = PlaybackHistory.FilePath;
            var hadHistory = File.Exists(historyPath);
            var backup = hadHistory ? File.ReadAllBytes(historyPath) : null;
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-relocate-memory-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                // 1) 全部字段整条搬走，并且真的已经从磁盘重载得到。
                var oldMove = Path.Combine(root, "old-move.mp4");
                var newMove = Path.Combine(root, "new-move.mp4");
                var moved = new PlaybackHistory();
                moved.Record(oldMove, TimeSpan.FromSeconds(42), TimeSpan.FromSeconds(120));
                moved.RecordDelays(oldMove, 90, 30);
                moved.RecordLyricsOffset(oldMove, 700);
                moved.RecordRotation(oldMove, ScreenRotation.Clockwise90);
                moved.RecordTracks(oldMove, 2, -1);
                moved.RecordRate(oldMove, 1.0f);
                var movedSubtitle = Path.Combine(root, "old-side.srt");
                moved.RecordExternalSubtitle(oldMove, movedSubtitle);
                var moveResult = moved.RelocatePaths(new[]
                {
                    new KeyValuePair<string, string>(oldMove, newMove)
                });

                if (!moveResult.Ok || moveResult.Moved != 1 || moveResult.Merged != 0 ||
                    !moved.TryGetResumePosition(newMove, out var newPosition) ||
                    Math.Abs(newPosition.TotalSeconds - 42) > 0.01 ||
                    moved.TryGetResumePosition(oldMove, out _) ||
                    !moved.TryGetDelays(newMove, out var delayAudio, out var delaySubtitle) ||
                    delayAudio != 90 || delaySubtitle != 30 ||
                    !moved.TryGetLyricsOffset(newMove, out var movedOffset) || movedOffset != 700 ||
                    !moved.TryGetRotation(newMove, out var movedRotation) ||
                    movedRotation != ScreenRotation.Clockwise90 ||
                    !moved.TryGetTracks(newMove, out var movedAudioTrack, out var movedSubtitleTrack) ||
                    movedAudioTrack != 2 || movedSubtitleTrack != -1 ||
                    !moved.TryGetRate(newMove, out var movedRate) ||
                    Math.Abs(movedRate - 1.0f) > 0.0001f ||
                    !moved.TryGetExternalSubtitle(newMove, out var movedExternal) ||
                    !string.Equals(movedExternal, movedSubtitle, StringComparison.OrdinalIgnoreCase) ||
                    moved.TryGetRate(oldMove, out _) ||
                    moved.TryGetExternalSubtitle(oldMove, out _))
                {
                    Log(42, "重新定位记忆：整条迁移没有保留全部播放进度 / 延迟 / 歌词偏移 / 旋转 / 轨道");
                    return false;
                }

                var reloaded = PlaybackHistory.Load();

                if (!reloaded.TryGetResumePosition(newMove, out var reloadedPosition) ||
                    Math.Abs(reloadedPosition.TotalSeconds - 42) > 0.01 ||
                    reloaded.TryGetResumePosition(oldMove, out _) ||
                    !reloaded.TryGetDelays(newMove, out var reloadedAudio, out var reloadedSubtitle) ||
                    reloadedAudio != 90 || reloadedSubtitle != 30 ||
                    !reloaded.TryGetTracks(newMove, out var reloadedAudioTrack, out var reloadedSubtitleTrack) ||
                    reloadedAudioTrack != 2 || reloadedSubtitleTrack != -1 ||
                    !reloaded.TryGetRate(newMove, out var reloadedRate) ||
                    Math.Abs(reloadedRate - 1.0f) > 0.0001f ||
                    !reloaded.TryGetExternalSubtitle(newMove, out var reloadedExternal) ||
                    !string.Equals(reloadedExternal, movedSubtitle, StringComparison.OrdinalIgnoreCase))
                {
                    Log(42, "重新定位记忆：落盘重载后记录没有留在新路径，或旧路径仍在");
                    return false;
                }

                // 2) 两边都有记录：播放态用较新的源；源非默认的调整组覆盖目标，其余组保留目标。
                var oldMerge = Path.Combine(root, "old-merge.mp4");
                var newMerge = Path.Combine(root, "new-merge.mp4");
                var merged = new PlaybackHistory();
                merged.Record(newMerge, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(120));
                merged.RecordDelays(newMerge, 100, 200);
                merged.RecordLyricsOffset(newMerge, 250);
                merged.RecordRotation(newMerge, ScreenRotation.Clockwise90);
                merged.RecordTracks(newMerge, 3, 4);
                merged.RecordRate(newMerge, 1.25f);
                var targetSubtitle = Path.Combine(root, "target-side.srt");
                merged.RecordExternalSubtitle(newMerge, targetSubtitle);
                Thread.Sleep(20);
                merged.Record(oldMerge, TimeSpan.FromSeconds(80), TimeSpan.FromSeconds(120));
                merged.RecordDelays(oldMerge, 0, 5);
                merged.RecordTracks(oldMerge, null, -1);
                merged.RecordRate(oldMerge, 1.0f);
                var sourceSubtitle = Path.Combine(root, "source-side.srt");
                merged.RecordExternalSubtitle(oldMerge, sourceSubtitle);
                var mergeResult = merged.RelocatePaths(new[]
                {
                    new KeyValuePair<string, string>(oldMerge, newMerge)
                });

                if (!mergeResult.Ok || mergeResult.Moved != 0 || mergeResult.Merged != 1 ||
                    !merged.TryGetResumePosition(newMerge, out var mergedPosition) ||
                    Math.Abs(mergedPosition.TotalSeconds - 80) > 0.01 ||
                    merged.TryGetResumePosition(oldMerge, out _) ||
                    !merged.TryGetDelays(newMerge, out var mergedAudio, out var mergedSubtitle) ||
                    mergedAudio != 0 || mergedSubtitle != 5 ||
                    !merged.TryGetLyricsOffset(newMerge, out var mergedOffset) || mergedOffset != 250 ||
                    !merged.TryGetRotation(newMerge, out var mergedRotation) ||
                    mergedRotation != ScreenRotation.Clockwise90 ||
                    !merged.TryGetTracks(newMerge, out var mergedAudioTrack, out var mergedSubtitleTrack) ||
                    mergedAudioTrack != null || mergedSubtitleTrack != -1 ||
                    !merged.TryGetRate(newMerge, out var mergedRate) ||
                    Math.Abs(mergedRate - 1.0f) > 0.0001f ||
                    !merged.TryGetExternalSubtitle(newMerge, out var mergedExternal) ||
                    !string.Equals(mergedExternal, sourceSubtitle, StringComparison.OrdinalIgnoreCase))
                {
                    Log(42, "重新定位记忆：目标已有记录时没有按“新播放态 + 源非默认组覆盖 / 目标其余组保留”合并");
                    return false;
                }

                // 3) 源记录更旧也没关系：播放态用目标较新的一组；源调出来的调整仍然带过去。
                var oldAdjust = Path.Combine(root, "old-adjust.mp4");
                var newAdjust = Path.Combine(root, "new-adjust.mp4");
                var targetNewer = new PlaybackHistory();
                targetNewer.Record(oldAdjust, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(120));
                targetNewer.RecordDelays(oldAdjust, 7, 8);
                targetNewer.RecordRate(newAdjust, 1.5f);
                var keepSubtitle = Path.Combine(root, "keep-side.srt");
                targetNewer.RecordExternalSubtitle(newAdjust, keepSubtitle);
                Thread.Sleep(20);
                targetNewer.Record(newAdjust, TimeSpan.FromSeconds(90), TimeSpan.FromSeconds(120));
                var targetNewerResult = targetNewer.RelocatePaths(new[]
                {
                    new KeyValuePair<string, string>(oldAdjust, newAdjust)
                });

                if (!targetNewerResult.Ok || targetNewerResult.Merged != 1 ||
                    !targetNewer.TryGetResumePosition(newAdjust, out var newerPosition) ||
                    Math.Abs(newerPosition.TotalSeconds - 90) > 0.01 ||
                    !targetNewer.TryGetDelays(newAdjust, out var adjustedAudio, out var adjustedSubtitle) ||
                    adjustedAudio != 7 || adjustedSubtitle != 8 ||
                    !targetNewer.TryGetRate(newAdjust, out var keptRate) ||
                    Math.Abs(keptRate - 1.5f) > 0.0001f ||
                    !targetNewer.TryGetExternalSubtitle(newAdjust, out var keptExternal) ||
                    !string.Equals(keptExternal, keepSubtitle, StringComparison.OrdinalIgnoreCase))
                {
                    Log(42, "重新定位记忆：目标播放态较新时没有保留目标进度，或源的调整组丢了");
                    return false;
                }

                // 4) 同一条旧记录连续给两个目标：只搬到第一个，第二个不能凭空复制一份。
                var oldDup = Path.Combine(root, "old-dup.mp4");
                var newDup1 = Path.Combine(root, "new-dup-1.mp4");
                var newDup2 = Path.Combine(root, "new-dup-2.mp4");
                var duplicated = new PlaybackHistory();
                duplicated.Record(oldDup, TimeSpan.FromSeconds(50), TimeSpan.FromSeconds(120));
                var duplicateResult = duplicated.RelocatePaths(new[]
                {
                    new KeyValuePair<string, string>(oldDup, newDup1),
                    new KeyValuePair<string, string>(oldDup, newDup2)
                });

                if (!duplicateResult.Ok || duplicateResult.Moved != 1 || duplicateResult.Missing != 1 ||
                    !duplicated.TryGetResumePosition(newDup1, out _) ||
                    duplicated.TryGetResumePosition(newDup2, out _))
                {
                    Log(42, "重新定位记忆：一条旧记录被复制给了多个新目标（应只跟第一份迁移）");
                    return false;
                }

                // 4b) 不同旧路径指向同一新路径：最后只留一条合并记录，播放态取较新、源调整组保留。
                var oldManyA = Path.Combine(root, "old-many-a.mp4");
                var oldManyB = Path.Combine(root, "old-many-b.mp4");
                var newMany = Path.Combine(root, "new-many.mp4");
                var many = new PlaybackHistory();
                many.Record(oldManyA, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(120));
                many.RecordDelays(oldManyA, 12, 34);
                Thread.Sleep(20);
                many.Record(oldManyB, TimeSpan.FromSeconds(70), TimeSpan.FromSeconds(120));
                many.RecordLyricsOffset(oldManyB, 321);
                var manyResult = many.RelocatePaths(new[]
                {
                    new KeyValuePair<string, string>(oldManyA, newMany),
                    new KeyValuePair<string, string>(oldManyB, newMany)
                });

                if (!manyResult.Ok || manyResult.Moved != 1 || manyResult.Merged != 1 ||
                    !many.TryGetResumePosition(newMany, out var manyPosition) ||
                    Math.Abs(manyPosition.TotalSeconds - 70) > 0.01 ||
                    !many.TryGetDelays(newMany, out var manyAudio, out var manySubtitle) ||
                    manyAudio != 12 || manySubtitle != 34 ||
                    !many.TryGetLyricsOffset(newMany, out var manyOffset) || manyOffset != 321 ||
                    many.TryGetResumePosition(oldManyA, out _) ||
                    many.TryGetResumePosition(oldManyB, out _))
                {
                    Log(42, "重新定位记忆：多个旧路径指到同一新路径时没有合并成一条 / 字段合并不对");
                    return false;
                }

                // 5) 写失败不半迁移：旧路径还在、新路径没有、返回失败。
                var oldFail = Path.Combine(root, "old-fail.mp4");
                var newFail = Path.Combine(root, "new-fail.mp4");
                var failing = new PlaybackHistory();
                failing.Record(oldFail, TimeSpan.FromSeconds(33), TimeSpan.FromSeconds(120));
                failing.BeforeWriteGate = () => throw new IOException("注入的重新定位写入失败");
                var failResult = failing.RelocatePaths(new[]
                {
                    new KeyValuePair<string, string>(oldFail, newFail)
                });
                failing.BeforeWriteGate = null;

                if (failResult.Ok ||
                    !failing.TryGetResumePosition(oldFail, out _) ||
                    failing.TryGetResumePosition(newFail, out _))
                {
                    Log(42, "重新定位记忆：历史写失败却已经替换了内存（或漏报失败）");
                    return false;
                }

                // 6) 后台旧快照在飞时，重定位要先等它落地再写新路径，不能被它盖回去。
                var oldWait = Path.Combine(root, "old-wait.mp4");
                var newWait = Path.Combine(root, "new-wait.mp4");
                var waiting = new PlaybackHistory();
                waiting.Record(oldWait, TimeSpan.FromSeconds(61), TimeSpan.FromSeconds(120));
                waiting.BeforeWriteGate = () => Thread.Sleep(150);
                waiting.SaveInBackground();
                var waitResult = waiting.RelocatePaths(new[]
                {
                    new KeyValuePair<string, string>(oldWait, newWait)
                });
                waiting.BeforeWriteGate = null;
                var afterWait = PlaybackHistory.Load();

                if (!waitResult.Ok ||
                    !afterWait.TryGetResumePosition(newWait, out _) ||
                    afterWait.TryGetResumePosition(oldWait, out _))
                {
                    Log(42, "重新定位记忆：在飞的旧历史写入把刚迁移的新路径盖回了旧路径");
                    return false;
                }

                return true;
            }
            finally
            {
                try
                {
                    if (hadHistory) File.WriteAllBytes(historyPath, backup!);
                    else if (File.Exists(historyPath)) File.Delete(historyPath);
                }
                catch (Exception ex)
                {
                    AppLog.Swallowed("恢复重新定位记忆测试前的历史文件失败", ex);
                }

                TryDeleteDirectory(root);
            }
        }

        private static bool CheckRelocationMemoryCacheCore()
        {
            var root = Path.Combine(
                AppContext.BaseDirectory, "smoke-relocate-cache-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                var cache = new OnlineCache(root);
                var oldMove = Path.Combine(root, "old-move.flac");
                var newMove = Path.Combine(root, "new-move.flac");
                var oldAuto = Path.Combine(root, "old-auto.flac");
                var newAuto = Path.Combine(root, "new-auto.flac");
                var oldMix = Path.Combine(root, "old-mix.flac");
                var newMix = Path.Combine(root, "new-mix.flac");
                var oldConflict = Path.Combine(root, "old-conflict.flac");
                var newConflict = Path.Combine(root, "new-conflict.flac");
                var sourceCover = MakeSolidPng(Color.FromArgb(0x22, 0xAA, 0x55), 16);
                var targetCover = MakeSolidPng(Color.FromArgb(0xAA, 0x22, 0x55), 16);

                cache.WriteLyrics(oldMove, LyricsDocument.Parse("[00:01.00]旧歌词", "test"), manual: true);
                cache.WriteCover(oldMove, sourceCover, "image/png", manual: true);
                cache.WriteLyrics(oldAuto, LyricsDocument.Parse("[00:02.00]自动歌词", "test"));
                cache.WriteLyrics(oldMix, LyricsDocument.Parse("[00:03.00]迁移的手选歌词", "test"), manual: true);
                cache.WriteLyrics(newMix, LyricsDocument.Parse("[00:04.00]目标自动歌词", "test"));
                cache.WriteLyrics(oldConflict, LyricsDocument.Parse("[00:05.00]旧路径手选", "test"), manual: true);
                cache.WriteLyrics(newConflict, LyricsDocument.Parse("[00:06.00]新路径手选", "test"), manual: true);

                var result = cache.RelocateManualEntries(new[]
                {
                    new KeyValuePair<string, string>(oldMove, newMove),
                    new KeyValuePair<string, string>(oldAuto, newAuto),
                    new KeyValuePair<string, string>(oldMix, newMix),
                    new KeyValuePair<string, string>(oldConflict, newConflict)
                });

                var readMoveLyrics = cache.TryReadLyrics(newMove, out var moveLyrics, out var moveManual);
                var readMoveCover = cache.TryReadCover(newMove, out var moveCover, out _, out var coverManual);
                var readMixLyrics = cache.TryReadLyrics(newMix, out var mixLyrics, out var mixManual);
                var readConflictNew = cache.TryReadLyrics(newConflict, out var conflictNew, out var conflictNewManual);
                var readConflictOld = cache.TryReadLyrics(oldConflict, out var conflictOld, out var conflictOldManual);
                var readAutoNew = cache.TryReadLyrics(newAuto, out _, out _);
                var readAutoOld = cache.TryReadLyrics(oldAuto, out _, out var autoOldManual);

                if (!result.LyricsMoved.Equals(2) ||
                    !result.CoversMoved.Equals(1) || result.Conflicts != 1 || result.Failed != 0 ||
                    !readMoveLyrics || moveLyrics == null || !moveLyrics.ToLrcText().Contains("旧歌词", StringComparison.Ordinal) ||
                    !moveManual ||
                    !readMoveCover || moveCover == null || !moveCover.SequenceEqual(sourceCover) || !coverManual ||
                    cache.TryReadLyrics(oldMove, out _, out _) ||
                    !readMixLyrics || mixLyrics == null ||
                    !mixLyrics.ToLrcText().Contains("迁移的手选歌词", StringComparison.Ordinal) || !mixManual ||
                    readAutoNew || !readAutoOld || autoOldManual ||
                    !readConflictNew || conflictNew == null ||
                    !conflictNew.ToLrcText().Contains("新路径手选", StringComparison.Ordinal) || !conflictNewManual ||
                    !readConflictOld || conflictOld == null ||
                    !conflictOld.ToLrcText().Contains("旧路径手选", StringComparison.Ordinal) || !conflictOldManual)
                {
                    Log(42, "重新定位记忆：手选缓存迁移的范围 / manual 标记 / 目标自动覆盖 / 目标手选冲突规则不对");
                    return false;
                }

                // 复制失败不删源、不报成功。
                var oldFail = Path.Combine(root, "old-cache-fail.flac");
                var newFail = Path.Combine(root, "new-cache-fail.flac");
                cache.WriteLyrics(oldFail, LyricsDocument.Parse("[00:07.00]写失败仍在旧路径", "test"), manual: true);
                var blockedTarget = Path.Combine(root, "lyrics", OnlineCache.KeyFor(newFail) + ".json");
                Directory.CreateDirectory(blockedTarget);
                var failed = cache.RelocateManualEntries(new[]
                {
                    new KeyValuePair<string, string>(oldFail, newFail)
                });

                if (failed.Failed != 1 || failed.Moved != 0 ||
                    !cache.TryReadLyrics(oldFail, out var failOld, out var failManual) ||
                    failOld == null || !failManual ||
                    !failOld.ToLrcText().Contains("写失败仍在旧路径", StringComparison.Ordinal))
                {
                    Log(42, "重新定位记忆：手选缓存复制失败时却删了旧源或报成迁移成功");
                    return false;
                }

                Directory.Delete(blockedTarget);
                return true;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }
    }
}

using 播放器.Core;
using 播放器.Ui;

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckListeningStats()
        {
            var root = Path.Combine(AppContext.BaseDirectory, "listening-stats-test");
            TryDeleteDirectory(root);
            Directory.CreateDirectory(root);

            try
            {
                var file = Path.Combine(root, ListeningStats.FileName);
                var store = new ListeningStats(file);
                var tick = 0L;
                var startUtc = new DateTime(2027, 1, 2, 10, 0, 0, DateTimeKind.Utc);
                var service = new ListeningStatsService(
                    store, () => tick, () => startUtc.AddMilliseconds(tick), monotonicFrequency: 1000);

                var pathA = Path.Combine(root, "a.flac");
                var pathB = Path.Combine(root, "b.flac");
                var pathC = Path.Combine(root, "c.flac");

                void Advance(long ms) => tick += ms;
                void Sample(string path, bool playing, long duration = 120_000) =>
                    service.Sample(path, "曲名", "歌手", playing, duration);

                Sample(pathA, true);

                for (var i = 0; i < 58; i++)
                {
                    Advance(500);
                    Sample(pathA, true);
                }

                if (store.TotalPlays != 0 || store.TotalMilliseconds != 0)
                {
                    Log(6, $"播放统计：不到门槛的会话在达到门槛前就写进了统计（{store.TotalPlays} 次 / {store.TotalMilliseconds} ms）");
                    return false;
                }

                Advance(1000);
                Sample(pathA, true);

                if (store.TotalPlays != 1 || store.TotalMilliseconds != 30_000 ||
                    store.Tracks.Count != 1 || store.Tracks[0].Plays != 1)
                {
                    Log(6, $"播放统计：达到门槛后没有补记整段（{store.TotalPlays} 次 / {store.TotalMilliseconds} ms）");
                    return false;
                }

                Advance(500);
                Sample(pathA, false);
                var pausedAt = store.TotalMilliseconds;
                Advance(5000);
                Sample(pathA, false);

                if (store.TotalMilliseconds != pausedAt || store.TotalPlays != 1)
                {
                    Log(6, "播放统计：暂停期间仍累计了时长或次数");
                    return false;
                }

                Sample(pathA, true);
                Advance(1000);
                Sample(pathA, true);

                if (store.TotalMilliseconds != pausedAt + 1000 || store.TotalPlays != 1)
                {
                    Log(6, "播放统计：继续播放没有续上同一会话，或另算了一次播放");
                    return false;
                }

                Advance(1000);
                service.EndSession();
                var afterFirst = store.TotalMilliseconds;

                if (afterFirst != pausedAt + 2000 || store.TotalPlays != 1)
                {
                    Log(6, "播放统计：会话结束时最后一段没有计入，或暂停 / 继续被多算");
                    return false;
                }

                Sample(pathB, true);
                for (var i = 0; i < 10; i++)
                {
                    Advance(500);
                    Sample(pathB, true);
                }

                service.EndSession();
                if (store.TotalPlays != 1 || store.TotalMilliseconds != afterFirst ||
                    store.Tracks.Any(t => t.Path == pathB))
                {
                    Log(6, "播放统计：不到门槛就结束的会话仍留下了次数 / 时长 / 曲目");
                    return false;
                }

                Sample(pathC, true, 2000);
                Advance(500);
                Sample(pathC, true, 2000);

                if (store.TotalPlays != 1)
                {
                    Log(6, "播放统计：短曲目半首的门槛太严，500ms 就提前计数了");
                    return false;
                }

                Advance(500);
                Sample(pathC, true, 2000);
                service.EndSession();
                if (store.TotalPlays != 2)
                {
                    Log(6, "播放统计：短曲目达到一半时长没有记一次");
                    return false;
                }

                Sample(pathC, true, 2000);
                Advance(500);
                Sample(pathC, true, 2000);
                Advance(500);
                Sample(pathC, true, 2000);
                service.EndSession();
                if (store.TotalPlays != 3 || store.Tracks.First(t => t.Path == pathC).Plays != 2)
                {
                    Log(6, "播放统计：同一文件重新打开 / 再播一次没有另算一次");
                    return false;
                }

                var beforeNetwork = store.TotalMilliseconds;
                var beforeNetworkPlays = store.TotalPlays;
                Sample("http://example.invalid/radio.mp3", true, 1000);
                Advance(500);
                Sample("http://example.invalid/radio.mp3", true, 1000);
                Advance(500);
                Sample("http://example.invalid/radio.mp3", true, 1000);
                service.EndSession();
                Sample("dvd:///E:", true, 1000);
                Advance(500);
                Sample("dvd:///E:", true, 1000);
                service.EndSession();

                if (store.TotalMilliseconds != beforeNetwork || store.TotalPlays != beforeNetworkPlays)
                {
                    Log(6, "播放统计：网络流或光盘 MRL 被当成本地文件统计了");
                    return false;
                }

                service.Flush();
                var reloaded = new ListeningStats(file);
                if (reloaded.TotalMilliseconds != store.TotalMilliseconds ||
                    reloaded.TotalPlays != store.TotalPlays ||
                    reloaded.Tracks.Count != store.Tracks.Count || reloaded.Days.Count == 0)
                {
                    Log(6, "播放统计：同步落盘后重载不一致");
                    return false;
                }

                if (!service.Clear(out var error) || store.TotalMilliseconds != 0 ||
                    store.TotalPlays != 0 || store.Tracks.Count != 0 || store.Days.Count != 0)
                {
                    Log(6, "播放统计：清空失败或内存没清干净：" + error);
                    return false;
                }

                if (new ListeningStats(file).TotalMilliseconds != 0)
                {
                    Log(6, "播放统计：清空后文件里仍留有数据");
                    return false;
                }

                if (!CheckListeningStatsMidnight(root)) return false;
                if (!CheckListeningStatsRetention(root)) return false;
                if (!CheckListeningStatsReadOnly(root)) return false;
                if (!CheckListeningStatsView()) return false;

                Log(6, "播放统计记账正常：门槛 / 暂停 / 继续 / 结束 / 短曲目 / 重播、网络与光盘不计、落盘重载与清空都正确");
                return true;
            }
            catch (Exception ex)
            {
                Log(6, "播放统计检查失败: " + ex.Message);
                return false;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }

        private static bool CheckListeningStatsMidnight(string root)
        {
            var localNextMidnight = TimeZoneInfo.ConvertTimeToUtc(
                DateTime.SpecifyKind(DateTime.Today.AddDays(1), DateTimeKind.Unspecified),
                TimeZoneInfo.Local);
            var startUtc = localNextMidnight.AddMilliseconds(-1500);
            var tick = 0L;
            var store = new ListeningStats(Path.Combine(root, "midnight.json"));
            var service = new ListeningStatsService(
                store, () => tick, () => startUtc.AddMilliseconds(tick), monotonicFrequency: 1000);
            var path = Path.Combine(root, "midnight.flac");
            var firstDay = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(startUtc, TimeZoneInfo.Local));

            service.Sample(path, "跨午夜", "测试", true, 4000);
            tick += 1000;
            service.Sample(path, "跨午夜", "测试", true, 4000);
            tick += 1000;
            service.Sample(path, "跨午夜", "测试", true, 4000);
            service.EndSession();

            var day1 = store.Days.FirstOrDefault(d => d.Date == firstDay);
            var day2 = store.Days.FirstOrDefault(d => d.Date == firstDay.AddDays(1));

            if (store.TotalPlays != 1 || store.TotalMilliseconds != 2000 ||
                day1 == null || day1.Milliseconds != 1500 || day1.Plays != 1 ||
                day2 == null || day2.Milliseconds != 500 || day2.Plays != 0)
            {
                Log(6, "播放统计：跨本地午夜没有拆时长，或次数没记在会话开始日"
                        + $"（总 {store.TotalMilliseconds}，首日 {day1?.Milliseconds}/{day1?.Plays}，次日 {day2?.Milliseconds}/{day2?.Plays}）");
                return false;
            }

            return true;
        }

        private static bool CheckListeningStatsRetention(string root)
        {
            var store = new ListeningStats(Path.Combine(root, "retention-tracks.json"));
            var date = new DateOnly(2027, 1, 1);
            for (var i = 0; i < ListeningStats.MaximumTracks + 1; i++)
            {
                store.RecordListening(
                    Path.Combine(root, "tracks", "t" + i + ".flac"), "曲 " + i, "歌手",
                    new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(i), date,
                    new[] { new ListeningSlice(date, 1) }, countPlay: true);
            }

            if (store.Tracks.Count != ListeningStats.MaximumTracks ||
                store.TotalPlays != ListeningStats.MaximumTracks + 1 ||
                store.Tracks.Any(t => t.Path.EndsWith("t0.flac", StringComparison.Ordinal)))
            {
                Log(6, $"播放统计：曲目超过上限后没有淘汰最旧明细 / 误扣了全部累计"
                        + $"（{store.Tracks.Count} 首，总次数 {store.TotalPlays}）");
                return false;
            }

            var daysStore = new ListeningStats(Path.Combine(root, "retention-days.json"));
            var firstDate = new DateOnly(2020, 1, 1);
            var path = Path.Combine(root, "retention.flac");
            for (var i = 0; i < ListeningStats.MaximumDays + 1; i++)
            {
                var d = firstDate.AddDays(i);
                daysStore.RecordListening(
                    path, "曲", "歌手", new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(i), d,
                    new[] { new ListeningSlice(d, 1) }, countPlay: true);
            }

            if (daysStore.Days.Count != ListeningStats.MaximumDays ||
                daysStore.Days.Any(d => d.Date == firstDate) ||
                daysStore.TotalMilliseconds != ListeningStats.MaximumDays + 1)
            {
                Log(6, "播放统计：日期超过上限后没有只淘汰最旧明细，或总额被扣");
                return false;
            }

            return true;
        }

        private static bool CheckListeningStatsReadOnly(string root)
        {
            var file = Path.Combine(root, "bad.json");
            File.WriteAllText(file, "{ this is not json");
            var before = File.ReadAllText(file);
            var store = new ListeningStats(file);
            var service = new ListeningStatsService(store);

            if (!store.IsReadOnly || service.IsEnabled)
            {
                Log(6, "播放统计：损坏文件没有被当成只读 / 停用");
                return false;
            }

            var tick = 0L;
            service.Sample(Path.Combine(root, "bad.flac"), "x", "y", true, 1000);
            tick += 1000;
            service.EndSession();
            service.Flush();

            if (service.Clear(out _) || File.ReadAllText(file) != before)
            {
                Log(6, "播放统计：损坏的只读文件被清空或覆盖");
                return false;
            }

            return true;
        }

        private static bool CheckListeningStatsView()
        {
            var records = new[]
            {
                new ListeningTrackRecord
                {
                    Path = @"C:\a.flac", Title = "晴天", Artist = "周杰伦", Plays = 3,
                    Milliseconds = 300, LastPlayedUtc = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new ListeningTrackRecord
                {
                    Path = @"C:\b.flac", Title = "稻香", Artist = "周杰伦", Plays = 5,
                    Milliseconds = 500, LastPlayedUtc = new DateTime(2027, 1, 2, 0, 0, 0, DateTimeKind.Utc)
                },
                new ListeningTrackRecord
                {
                    Path = @"C:\c.flac", Title = "晴天 Live", Artist = "别人", Plays = 1,
                    Milliseconds = 100, LastPlayedUtc = new DateTime(2027, 1, 3, 0, 0, 0, DateTimeKind.Utc)
                }
            };

            var hit = ListeningStatsView.Tracks(records, "周杰伦 晴天", ListeningTrackSort.Plays, true);
            if (hit.Count != 1 || hit[0].Title != "晴天")
            {
                Log(6, "播放统计窗口：多关键字筛选不是全部命中");
                return false;
            }

            var sorted = ListeningStatsView.Tracks(records, null, ListeningTrackSort.Plays, true);
            if (sorted[0].Plays != 5 || sorted[^1].Plays != 1)
            {
                Log(6, "播放统计窗口：按次数降序不对");
                return false;
            }

            return true;
        }

        private static bool CheckListeningStatsWindow()
        {
            var root = Path.Combine(AppContext.BaseDirectory, "listening-stats-window");
            TryDeleteDirectory(root);
            Directory.CreateDirectory(root);

            try
            {
                var file = Path.Combine(root, "stats.json");
                var store = new ListeningStats(file);
                var now = new DateTime(2027, 1, 3, 12, 0, 0, DateTimeKind.Utc);
                var today = DateOnly.FromDateTime(DateTime.Now);
                store.RecordListening(Path.Combine(root, "a.flac"), "晴天", "周杰伦", now, today,
                    new[] { new ListeningSlice(today, 120_000) }, countPlay: true);
                store.RecordListening(Path.Combine(root, "b.flac"), "稻香", "周杰伦", now.AddMinutes(1), today,
                    new[] { new ListeningSlice(today, 60_000) }, countPlay: true);
                var service = new ListeningStatsService(store, () => 0, () => now, 1000);

                using (var dialog = new ListeningStatsDialog(service, Themes.Light))
                {
                    if (!dialog.SummaryForTest.Contains("有效播放 2 次", StringComparison.Ordinal) ||
                        dialog.TracksForTest.Count != 2 || dialog.DaysForTest.Count != 1)
                    {
                        Log(6, "播放统计窗口：摘要 / 曲目 / 日期列表数量不对");
                        return false;
                    }

                    dialog.SearchForTest.Text = "周杰伦 晴天";
                    if (dialog.TracksForTest.Count != 1 || dialog.TracksForTest[0].Title != "晴天")
                    {
                        Log(6, "播放统计窗口：筛选没有按空格多关键字全部命中");
                        return false;
                    }

                    if (!dialog.ClearButtonForTest.Enabled)
                    {
                        Log(6, "播放统计窗口：可写时清空按钮不应禁用");
                        return false;
                    }

                    if (!service.Clear(out var error) || dialog.TracksForTest.Count != 0 ||
                        dialog.DaysForTest.Count != 0 || !dialog.SummaryForTest.Contains("0 次", StringComparison.Ordinal))
                    {
                        Log(6, "播放统计窗口：服务清空后窗口没有刷新：" + error);
                        return false;
                    }
                }

                var badFile = Path.Combine(root, "bad.json");
                File.WriteAllText(badFile, "{ this is not json");
                var badStore = new ListeningStats(badFile);
                var badService = new ListeningStatsService(badStore);
                using (var dialog = new ListeningStatsDialog(badService, Themes.Light))
                {
                    if (dialog.ClearButtonForTest.Enabled ||
                        !dialog.NoticeForTest.Contains("只读", StringComparison.Ordinal))
                    {
                        Log(6, "播放统计窗口：损坏只读时仍能清空或没有说明");
                        return false;
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                Log(6, "播放统计窗口检查失败: " + ex.Message);
                return false;
            }
            finally
            {
                TryDeleteDirectory(root);
            }
        }

        private static bool CheckListeningStatsMainForm()
        {
            var statsFile = Path.Combine(AppSettings.SettingsDirectory, ListeningStats.FileName);
            var wav = Path.Combine(AppContext.BaseDirectory, "stats-real-play.wav");

            TryDelete(statsFile);
            TryDelete(wav);

            try
            {
                WriteWav(wav, seconds: 3, frequency: 440);

                using var form = new 播放器.MainForm(Array.Empty<string>());
                form.Show();
                PumpMessages(300);

                if (form.MenuListeningStatsForTest == null)
                {
                    Log(6, "播放统计主窗体：文件菜单里没有「聆听统计与历史…」");
                    return false;
                }

                try { form.Engine.Stop(); } catch (Exception) { }
                form.Engine.Open(wav);
                form.Engine.Play();

                if (!PumpUntil(() => form.Engine.IsPlaying, 8000))
                {
                    Log(6, "播放统计主窗体：真实 WAV 没播起来");
                    return false;
                }

                if (!PumpUntil(() => form.ListeningStats.Stats.Tracks.Any(t =>
                        string.Equals(t.Path, wav, StringComparison.OrdinalIgnoreCase) && t.Plays >= 1), 8000))
                {
                    Log(6, "播放统计主窗体：真实播放超过短曲目门槛后没有记一次");
                    return false;
                }

                var memory = form.ListeningStats.Stats;
                if (memory.TotalPlays < 1 || memory.TotalMilliseconds < 1000)
                {
                    Log(6, "播放统计主窗体：真实播放的时长 / 次数没有进入统计");
                    return false;
                }

                if (!PumpUntil(() => form.History.Recent.Contains(wav, StringComparer.OrdinalIgnoreCase), 3000))
                {
                    Log(6, "播放统计主窗体：真实播放没有进入旧的最近播放");
                    return false;
                }

                form.Engine.Stop();
                PumpMessages(300);

                if (!form.ListeningStats.Clear(out var error) || memory.TotalMilliseconds != 0 ||
                    memory.TotalPlays != 0 || memory.Tracks.Count != 0)
                {
                    Log(6, "播放统计主窗体：清空统计失败：" + error);
                    return false;
                }

                if (!form.History.Recent.Contains(wav, StringComparer.OrdinalIgnoreCase))
                {
                    Log(6, "播放统计主窗体：清空统计把旧的最近播放 / 续播一起清掉了");
                    return false;
                }

                if (new ListeningStats(statsFile).TotalMilliseconds != 0)
                {
                    Log(6, "播放统计主窗体：清空后磁盘上的统计不是空的");
                    return false;
                }

                form.Close();
                PumpMessages(200);
                Log(6, "播放统计主窗体正常：真实本地播放计入次数 / 时长，文件菜单有入口，清空统计不影响最近播放");
                return true;
            }
            catch (Exception ex)
            {
                Log(6, "播放统计主窗体检查失败: " + ex.Message);
                return false;
            }
            finally
            {
                TryDelete(wav);
                TryDelete(statsFile);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器
{
    /// <summary>
    /// 播放列表会话保护（1.37.0）：关闭询问、滚动草稿、异常退出恢复与「载入上次退出时的列表」。
    /// <para>
    /// 数据格式与读写都在 <see cref="SessionSnapshotStore"/> / <see cref="SessionDraftWriter"/> 里；
    /// 这里只做三件事：抓当前列表、把快照放回界面、在正确的时机问用户。
    /// </para>
    /// </summary>
    public partial class MainForm
    {
        private const int SessionDraftDebounceMilliseconds = 1500;

        private SessionSnapshotStore? _snapshots;
        private SessionSnapshot? _lastSessionSnapshot;
        private SessionDraftWriter? _sessionDraftWriter;
        private System.Windows.Forms.Timer? _sessionDraftTimer;

        private IPlaylistClosePrompter? _closePrompter;
        private ISessionRecoveryPrompter? _recoveryPrompter;

        private bool _sessionDraftTrackingStarted;
        private bool _sessionRecoveryChecked;
        private bool _sessionFinalized;
        private bool _sessionLastSnapshotSaved;

        // =====================================================================
        // 初始化 / 关闭
        // =====================================================================

        /// <summary>
        /// 启动时读上次快照（只读，不改当前列表）；真正的草稿恢复在 OnShown 里做。
        /// </summary>
        private void InitializeSessionSnapshots()
        {
            try
            {
                _snapshots = new SessionSnapshotStore(AppSettings.SettingsDirectory);
            }
            catch (Exception ex)
            {
                _snapshots = null;
                AppLog.Swallowed("会话快照目录不可用，本次不启用会话保护", ex);
                return;
            }

            if (_snapshots.TryLoadLast(out var last, out var error))
            {
                _lastSessionSnapshot = last;
            }
            else if (!string.IsNullOrEmpty(error))
            {
                AppLog.Warn("上次会话快照没有读出来：" + error);
            }
        }

        /// <summary>抓一份当前列表状态，交给快照 / 草稿写入。</summary>
        private SessionSnapshot CaptureSessionSnapshot()
        {
            var metadata = new List<SessionItemMetadata>();

            for (var i = 0; i < _playlist.Items.Count; i++)
            {
                var item = _playlist.Items[i];

                if (string.IsNullOrWhiteSpace(item.Title)) continue;

                metadata.Add(new SessionItemMetadata
                {
                    Index = i,
                    Title = item.Title!,
                    Artist = item.Artist ?? string.Empty
                });
            }

            return new SessionSnapshot
            {
                Version = SessionSnapshot.CurrentVersion,
                SavedAtUtc = DateTime.UtcNow,
                PlaylistName = _playlists.CurrentName,
                ProcessToken = SessionProcessToken.Current,
                PlaylistModified = _playlists.Modified,
                CurrentIndex = _playlist.CurrentIndex,
                SortField = _workspace.SortField,
                SortDescending = _workspace.SortDescending,
                QueuePaths = _workspace.Queue.Paths.ToList(),
                Filter = _workspace.Filter,
                Paths = _playlist.GetPaths(),
                ItemMetadata = metadata
            };
        }

        /// <summary>
        /// 写「上次退出时的列表」。空列表要把旧文件删掉，否则菜单会一直挂着上一次的旧记录。
        /// 返回是否成功；成功之后关闭流程才会删草稿。
        /// </summary>
        private bool SaveLastSessionSnapshot()
        {
            if (_snapshots == null) return false;

            var snapshot = CaptureSessionSnapshot();

            if (!snapshot.HasContent)
            {
                if (!_snapshots.TryDeleteLast(out var deleteError))
                {
                    AppLog.Warn("清空上次会话快照失败：" + deleteError);
                    return false;
                }

                return true;
            }

            if (!_snapshots.TrySaveLast(snapshot, out var error))
            {
                AppLog.Warn("写上次会话快照失败：" + error);
                return false;
            }

            return true;
        }

        /// <summary>关闭时同步写最终草稿；空列表就删掉旧草稿。</summary>
        private void FlushSessionDraftForClose(bool finalized)
        {
            _sessionDraftTimer?.Stop();

            var snapshot = CaptureSessionSnapshot();

            if (!snapshot.HasContent)
            {
                if (_sessionDraftWriter != null)
                    _sessionDraftWriter.StopAndThen(TryDeleteDraftQuietly);
                else
                    TryDeleteDraftQuietly();

                return;
            }

            snapshot.Finalized = finalized;

            if (_sessionDraftWriter != null)
            {
                _sessionDraftWriter.StopAndFlush(snapshot);
                return;
            }

            if (_snapshots != null && !_snapshots.TrySaveDraft(snapshot, out var error))
                AppLog.Warn("写会话草稿失败：" + error);
        }

        /// <summary>
        /// 只 Dispose 没 Close 的收尾（冒烟里的 using 就是这种）：这份会话不是用户正常关闭的，
        /// 删掉草稿，别让下一个窗体在 OnShown 里被恢复提示拦住。
        /// </summary>
        private void CleanupSessionOnDispose()
        {
            _sessionDraftTimer?.Stop();

            if (_sessionDraftWriter != null)
                _sessionDraftWriter.StopAndThen(TryDeleteDraftQuietly);
            else
                TryDeleteDraftQuietly();
        }

        /// <summary>停掉并释放草稿计时器 / 写入器（Close 与 Dispose 两条路都会走到）。</summary>
        private void DisposeSessionDraftResources()
        {
            _sessionDraftTimer?.Dispose();
            _sessionDraftTimer = null;

            _sessionDraftWriter?.Dispose();
            _sessionDraftWriter = null;
        }

        // =====================================================================
        // 草稿滚动写入
        // =====================================================================

        /// <summary>
        /// 在恢复判定之后才开始跟踪草稿：启动恢复本身会改列表，先启动的话会把真正的
        /// 崩溃草稿用"恢复出来的旧列表"覆盖掉。
        /// </summary>
        private void StartSessionDraftTracking()
        {
            if (_sessionDraftTrackingStarted || _snapshots == null) return;
            _sessionDraftTrackingStarted = true;

            _sessionDraftWriter = new SessionDraftWriter(
                snapshot =>
                {
                    if (_snapshots != null && !_snapshots.TrySaveDraft(snapshot, out var error))
                        AppLog.Warn("写会话草稿失败：" + error);
                },
                ex => AppLog.Swallowed("写会话草稿时出错", ex));

            _sessionDraftTimer = new System.Windows.Forms.Timer { Interval = SessionDraftDebounceMilliseconds };
            _sessionDraftTimer.Tick += OnSessionDraftTimerTick;

            _playlist.ContentChanged += OnPlaylistChangedForDraft;
            _playlist.Changed += OnPlaylistChangedForDraft;
            _workspace.Queue.Changed += OnPlaylistChangedForDraft;
            _workspace.FilterChanged += OnPlaylistChangedForDraft;

            if (_playlist.Count > 0) ScheduleSessionDraft();
            else TryDeleteDraftQuietly();
        }

        private void OnPlaylistChangedForDraft(object? sender, EventArgs e)
        {
            if (!_sessionDraftTrackingStarted || _sessionFinalized) return;

            _sessionDraftTimer?.Stop();
            _sessionDraftTimer?.Start();
        }

        private void OnSessionDraftTimerTick(object? sender, EventArgs e)
        {
            _sessionDraftTimer?.Stop();
            ScheduleSessionDraft();
        }

        /// <summary>抓当前列表交给后台写入器；空列表只删旧草稿。</summary>
        private void ScheduleSessionDraft()
        {
            if (_snapshots == null) return;

            var snapshot = CaptureSessionSnapshot();

            if (!snapshot.HasContent)
            {
                _sessionDraftWriter?.CancelPending();
                TryDeleteDraftQuietly();
                return;
            }

            _sessionDraftWriter?.Schedule(snapshot);
        }

        // =====================================================================
        // 启动恢复
        // =====================================================================

        /// <summary>
        /// 启动后检查草稿。正常关闭留下的草稿与上次快照一致，会静默删除；只有真的
        /// 异常退出（或关闭时快照没写成功）才弹恢复提示。
        /// </summary>
        private void MaybeOfferSessionDraftRecovery()
        {
            if (_sessionRecoveryChecked) return;
            _sessionRecoveryChecked = true;

            if (_snapshots == null) return;

            if (!_snapshots.TryLoadDraft(out var draft, out var error))
            {
                if (!string.IsNullOrEmpty(error))
                {
                    AppLog.Warn("会话草稿没有读出来，已丢弃：" + error);
                    TryDeleteDraftQuietly();
                }

                return;
            }

            if (draft == null || !draft.HasContent)
            {
                TryDeleteDraftQuietly();
                return;
            }

            // 上次关闭已经走完了：正常关闭写的最终草稿，看到就直接删，不再误报“没正常退出”。
            if (draft.Finalized)
            {
                TryDeleteDraftQuietly();
                return;
            }

            // 同一进程里还开着另一个主窗体（冒烟会这样）：草稿是它写的，别抢它的恢复提示。
            // 真崩溃时下一个进程的令牌不同，仍然会正常恢复。
            if (string.Equals(draft.ProcessToken, SessionProcessToken.Current, StringComparison.Ordinal) &&
                SessionProcessToken.ActiveWindowCount > 1)
            {
                return;
            }

            // 正常关闭：关闭前写的最终草稿与 session-last 是同一份列表。
            if (_lastSessionSnapshot != null && _lastSessionSnapshot.StateEqual(draft))
            {
                TryDeleteDraftQuietly();
                return;
            }

            // 自动恢复 / 命令行已经把同一份列表放回来了，不用再问。
            if (CurrentSessionStateEquals(draft))
            {
                TryDeleteDraftQuietly();
                return;
            }

            var answer = RecoveryPrompter.Ask(draft, _playlist.Count > 0);

            if (answer == SessionRecoveryAnswer.Restore)
            {
                if (!ApplySessionSnapshot(draft, "恢复的列表", out var failure))
                {
                    SetStatus("恢复上次未保存的播放列表失败：" + failure);
                    AppLog.Warn("恢复会话草稿失败，草稿保留：" + failure);
                    return;
                }

                SetStatus($"已恢复上次未保存的播放列表：{draft.Paths.Count} 项"
                          + DescribeSessionAssociation()
                          + DescribeRestoredSessionState(draft));
            }
            else
            {
                SetStatus("已丢弃上次未保存的播放列表草稿");
            }

            TryDeleteDraftQuietly();
        }

        // =====================================================================
        // 应用快照 / 载入上次列表
        // =====================================================================

        /// <summary>
        /// 用快照替换当前列表。<b>不自动播放</b>；缺失文件也原样保留，交给后台核对标记。
        /// </summary>
        private bool ApplySessionSnapshot(SessionSnapshot snapshot, string backgroundLabel, out string error)
        {
            error = string.Empty;

            if (snapshot == null)
            {
                error = "快照为空。";
                return false;
            }

            var paths = new List<string>(snapshot.Paths ?? new List<string>());

            if (paths.Count == 0)
            {
                error = "快照里没有路径。";
                return false;
            }

            var rawName = (snapshot.PlaylistName ?? string.Empty).Trim();
            var hasName = rawName.Length > 0 && PlaylistLibrary.Exists(rawName);

            // 名字还在，但磁盘上的内容与快照不同：关联回去并标「未保存」，不静默覆盖。
            var modified = hasName &&
                           (snapshot.PlaylistModified ||
                            !PlaylistLibrary.MatchesSavedContent(rawName, paths));

            try
            {
                _sessionDraftTimer?.Stop();
                _sessionDraftWriter?.CancelPending();

                StopPlayback();
                _scanner.ClearPending();

                _playlists.SuppressModified = true;

                try
                {
                    _playlist.Clear();

                    var items = CreateSessionPlaylistItems(paths, snapshot.ItemMetadata);

                    _playlist.AddRange(items);

                    // 列表顺序已经按快照里的排序排好，只恢复排序依据，不再重排一次。
                    _workspace.RestoreSortState(snapshot.SortField, snapshot.SortDescending);
                    RestoreSessionQueue(snapshot.QueuePaths);
                    RestoreSessionFilter(snapshot.Filter);
                }
                finally
                {
                    _playlists.SuppressModified = false;
                }

                ApplySortMenu();

                _playlist.SetCurrent(snapshot.CurrentIndex);

                SetCurrentPlaylist(hasName ? rawName : string.Empty, modified);
                ResetPlaylistHistory();

                UpdateWindowTitle();
                UpdateTransportState();
                RefreshPlaylistView();
                RefreshQueueViews();

                _scanner.Enqueue(paths);
                CheckRestoredFilesInBackground(paths, backgroundLabel);

                // 恢复出来的这一份就是新的基线；草稿跟踪若已启动，记下它。
                ScheduleSessionDraft();
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 把快照里按索引稀疏保存的显示标题 / 歌手绑到路径上。手动载入、自动恢复与草稿恢复
        /// 共用这一处校验，越界、重复索引和没有标题的记录都安静跳过。
        /// </summary>
        private static List<PlaylistItem> CreateSessionPlaylistItems(
            IReadOnlyList<string> paths,
            IReadOnlyCollection<SessionItemMetadata>? metadata)
        {
            var metadataByIndex = new Dictionary<int, SessionItemMetadata>();

            if (metadata != null)
            {
                foreach (var item in metadata)
                {
                    if (item == null) continue;
                    if (item.Index < 0 || item.Index >= paths.Count) continue;
                    if (string.IsNullOrWhiteSpace(item.Title)) continue;

                    metadataByIndex[item.Index] = item;
                }
            }

            var items = new List<PlaylistItem>(paths.Count);

            for (var i = 0; i < paths.Count; i++)
            {
                items.Add(metadataByIndex.TryGetValue(i, out var item)
                    ? new PlaylistItem(paths[i], item.Title, item.Artist)
                    : new PlaylistItem(paths[i]));
            }

            return items;
        }

        /// <summary>
        /// 启动自动恢复只取“确实是同一份上次列表”的快照元数据：路径顺序 / 重复项与当前项
        /// 都要和设置里的上次会话一致。对不上就返回 null，不能把另一份列表的标题套过来。
        /// </summary>
        internal static IReadOnlyCollection<SessionItemMetadata>? MetadataForAutoRestore(
            IReadOnlyList<string>? paths, int currentIndex, SessionSnapshot? snapshot)
        {
            if (paths == null || snapshot == null) return null;
            if (snapshot.CurrentIndex != currentIndex) return null;
            if (!SessionSnapshot.PathsEqual(paths, snapshot.Paths)) return null;

            return snapshot.ItemMetadata;
        }

        /// <summary>「载入上次退出时的列表」：先按替换规则问，再应用快照。</summary>
        private void LoadLastSessionSnapshot()
        {
            if (_lastSessionSnapshot == null || !_lastSessionSnapshot.HasContent)
            {
                SetStatus("没有上次退出时的列表可以载入");
                return;
            }

            if (!ConfirmReplacePlaylist("上次退出时的列表", "载入")) return;

            if (!ApplySessionSnapshot(_lastSessionSnapshot, "载入的列表", out var error))
            {
                SetStatus("载入上次退出时的列表失败：" + error);
                return;
            }

            SetStatus($"已载入上次退出时的列表：{_lastSessionSnapshot.Paths.Count} 项"
                      + DescribeSessionAssociation()
                      + DescribeRestoredSessionState(_lastSessionSnapshot));
        }

        /// <summary>当前关联与「未保存」状态的短描述，拼在状态栏后面。</summary>
        private string DescribeSessionAssociation()
        {
            if (_playlists.CurrentName.Length == 0) return "（未关联歌单）";

            if (!PlaylistLibrary.Exists(_playlists.CurrentName))
                return $"（原歌单「{_playlists.CurrentName}」已不在，列表未关联歌单）";

            return _playlists.Modified
                ? $"（歌单「{_playlists.CurrentName}」有未保存改动）"
                : $"（歌单「{_playlists.CurrentName}」）";
        }

        /// <summary>恢复会话时一起带回来的是队列与筛词；只写非空项，不画蛇添足。</summary>
        private static string DescribeRestoredSessionState(SessionSnapshot snapshot)
        {
            var parts = new List<string>();
            var filter = (snapshot.Filter ?? string.Empty).Trim();
            if (filter.Length > 0) parts.Add("筛选「" + filter + "」");
            if (snapshot.QueuePaths != null && snapshot.QueuePaths.Count > 0)
                parts.Add("下一首队列 " + snapshot.QueuePaths.Count + " 项");

            return parts.Count == 0 ? string.Empty : "；已恢复" + string.Join("、", parts);
        }

        /// <summary>
        /// 快照的应用先换队列再从同一个界面状态设置筛词，不能用会发事件、写状态并刷新的旧入口。
        /// </summary>
        private void RestoreSessionQueue(IReadOnlyList<string>? queuePaths)
        {
            _queue.Clear();
            if (queuePaths == null) return;

            foreach (var raw in queuePaths)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                if (_queue.Enqueue(raw.Trim()) == QueueAddResult.Full) break;
            }
        }

        private void RestoreSessionFilter(string? filter)
        {
            var value = (filter ?? string.Empty).Trim();
            _restoringPlaylistFilter = true;
            try
            {
                if (txtPlaylistSearch.Text != value) txtPlaylistSearch.Text = value;
            }
            finally
            {
                _restoringPlaylistFilter = false;
            }

            _workspace.SetFilter(value);
        }

        /// <summary>当前列表 / 队列 / 筛词是否已经与草稿一致（只用于判断无需再弹恢复询问）。</summary>
        private bool CurrentSessionStateEquals(SessionSnapshot draft)
        {
            return SessionSnapshot.PathsEqual(_playlist.GetPaths(), draft.Paths) &&
                   SessionSnapshot.QueuePathsEqual(_queue.Paths, draft.QueuePaths) &&
                   string.Equals(_workspace.Filter, (draft.Filter ?? string.Empty).Trim(), StringComparison.Ordinal);
        }

    }
}

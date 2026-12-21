using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器
{
    /// <summary>
    /// 主窗口中与播放列表相关的部分：列表渲染、增删改、拖放与时长回填。
    /// <para>
    /// 关键约定：<c>ListViewItem.Tag</c> 里存的是<b>播放列表模型的索引</b>。
    /// 一旦启用搜索过滤，界面行号就和模型索引不再一一对应，
    /// 所有"从界面行 → 模型条目"的转换都必须走 <see cref="GetRowPlaylistIndex"/>。
    /// </para>
    /// </summary>
    public partial class MainForm
    {
        /// <summary>播放列表索引 → 界面行。每次重建列表时一起重建，供 FindRow 做 O(1) 查找。</summary>
        private readonly Dictionary<int, ListViewItem> _rowByPlaylistIndex =
            new Dictionary<int, ListViewItem>();

        /// <summary>
        /// 网络位置的解析（判目录 / 递归枚举 / 读网络 m3u）。界面线程把它丢到线程池上跑，
        /// 自己一次磁盘都不碰。<b>测试钩子</b>：三个 I/O 委托可以换成假的，
        /// 和 <see cref="PlaybackCoordinator.PathProbe"/> 是同一种做法。
        /// </summary>
        private readonly NetworkPathImport _networkImport = new NetworkPathImport();

        /// <summary>只读入口，给冒烟测试用（主工程里有 <c>InternalsVisibleTo("SmokeTest")</c>）。</summary>
        internal NetworkPathImport NetworkImport => _networkImport;

        /// <summary>只读入口（给冒烟测试 / 大列表探针用）：播放列表控件即使被分离到悬浮窗也还是它。</summary>
        internal ListView PlaylistView => listViewPlaylist;

        /// <summary>
        /// "视图里的行 ↔ 模型路径"的快照（1.15.0），只在**无筛选**时维护。
        /// <para>
        /// 末尾追加靠它判断"前缀没变、只是多了几条"；切歌靠它判断"行没变、只有当前项变了"。
        /// 一旦对不上（插入 / 移动 / 删除 / 排序 / 替换 / 换主题）就退回整建。
        /// 重建一开始就置 <c>null</c>，中途出问题也不会让下一次走快路。
        /// </para>
        /// </summary>
        private List<string>? _renderedPaths;

        /// <summary>上次整建 / 追加 / 切歌之后，模型里的"当前项"索引（1.15.0 的切歌快路用）。</summary>
        private int _renderedCurrentIndex = -1;

        /// <summary>
        /// 现在挂着"正在播"标记（加粗 + 在播色）的那一行。
        /// <para>
        /// 换歌时只改这一行和新的一行，不重建整个列表（见 <see cref="UpdateNowPlayingRow"/>）。
        /// </para>
        /// </summary>
        private ListViewItem? _nowPlayingRow;

        /// <summary>标题里的总时长需要重算（由后台时长扫描逐条置位，界面计时器统一处理）。</summary>
        private bool _playlistSummaryDirty;

        /// <summary>
        /// 撤销 / 重做历史（1.32.0 一级、1.34.0 多级；1.35.0 覆盖添加 / 移除 / 清空 / 移动 / 排序）。
        /// <para>
        /// 历史只在内存里；最多 8 步。新增 / 移除 / 清空 / 移动 / 排序由
        /// <see cref="PlaylistEditHistory"/> 管进出，本类只负责捕获状态与应用状态。
        /// </para>
        /// </summary>
        private readonly PlaylistEditHistory _playlistHistory = new PlaylistEditHistory();

        /// <summary>上一次记录 / 重置之后的列表状态；紧接着的内容变化与它比较。</summary>
        private PlaylistEditState? _playlistEditBaseline;

        /// <summary>应用撤销 / 重做、启动恢复、替换载入时禁止记录。</summary>
        private bool _suppressPlaylistHistory;

        /// <summary>当前同步编辑事务的嵌套深度（移除 / 清空 / 移动 / 排序）。</summary>
        private int _playlistEditDepth;

        /// <summary>当前事务的类型。</summary>
        private PlaylistEditKind _playlistEditKind = PlaylistEditKind.Other;

        /// <summary>当前事务开始前的状态。</summary>
        private PlaylistEditState? _playlistEditBefore;

        /// <summary>当前事务里出过异常：结束后不记录半截状态。</summary>
        private bool _playlistEditFailed;

        /// <summary>右键菜单里的「撤销 / 重做」，运行时插进去（与「找出重复项」同一做法）。</summary>
        private ToolStripMenuItem? _cmsUndo;

        private ToolStripMenuItem? _cmsRedo;

        /// <summary>
        /// 整建了几次（1.18.0，冒烟测试用）。
        /// <para>
        /// 一次用户动作（排序 / 筛选 / 换主题）应该只整建一次；模型事件与显式调用各刷一遍
        /// 会白花一遍 50k 行的时间——这条计数就是用来钉住那种"刷两遍"的。
        /// </para>
        /// </summary>
        internal int PlaylistRebuildCount { get; private set; }

        private void OnPlaylistModelChanged(object? sender, EventArgs e) => RefreshPlaylistView();

        /// <summary>
        /// 按列表当前宽度分配列宽，保证「时长」列始终看得见。
        /// <para>
        /// 设计器里写的是固定列宽（44 + 196 + 72 = 312 逻辑像素）。侧栏显示以后，
        /// 播放列表面板可能只剩 220 逻辑像素宽，固定列宽会超出可用宽度，
        /// 逼出一条横向滚动条、把时长列挤到视野外（实测在较小的窗口上就是这样）。
        /// 这里让标题列吃掉剩余宽度，序号与时长保持固定。
        /// </para>
        /// </summary>
        private void AdjustPlaylistColumns()
        {
            var width = listViewPlaylist.ClientSize.Width;
            if (width <= 0) return;

            var fixedWidth = colIndex.Width + colDuration.Width;

            // 留一点余量给边框，避免刚好卡着又冒出横向滚动条
            var titleWidth = width - fixedWidth - 4;

            // 窄到标题列只剩几十像素时就不再压了，让横向滚动条出现，至少还能读
            colTitle.Width = Math.Max(60, titleWidth);
        }

        /// <summary>
        /// 按模型刷新列表视图。
        /// <para>
        /// 末尾追加走 <see cref="TryAppendPlaylistView"/>（只给新增条目造行）；
        /// 其它变更（筛选 / 插入 / 删除 / 移动 / 排序 / 清空）照旧整建，保留滚动位置与选中项。
        /// </para>
        /// </summary>
        private void RefreshPlaylistView()
        {
            if (TryRefreshPlaylistViewIncrementally()) return;

            PlaylistRebuildCount++;

            var selected = GetSelectedPlaylistIndices();
            var topIndex = listViewPlaylist.TopItem?.Index ?? 0;
            var visible = new List<int>();

            // 重建期间快照作废：中途出任何问题，下一次追加都必须退回整建。
            _renderedPaths = null;

            listViewPlaylist.BeginUpdate();
            try
            {
                listViewPlaylist.Items.Clear();

                // 行号 → 模型索引的映射只在重建时算一次。
                // 以前 FindRow 每次都遍历整个 ListView，而回填时长、拖动换位、选中
                // 都要用它，列表大了以后这些操作会一起变慢。
                _rowByPlaylistIndex.Clear();

                // 行是刚造出来的，旧的"在播"那一行已经不在了
                _nowPlayingRow = null;

                for (var i = 0; i < _playlist.Count; i++)
                {
                    if (!MatchesFilter(_playlist.Items[i])) continue;

                    visible.Add(i);
                    var row = CreatePlaylistRow(i);
                    listViewPlaylist.Items.Add(row);
                    _rowByPlaylistIndex[i] = row;
                }
            }
            finally
            {
                listViewPlaylist.EndUpdate();
            }

            UpdatePlaylistSummary(visible);

            // 还原滚动位置，避免扫描时长时列表跳动。
            if (topIndex > 0 && topIndex < listViewPlaylist.Items.Count)
                listViewPlaylist.TopItem = listViewPlaylist.Items[topIndex];

            foreach (var index in selected)
            {
                var row = FindRow(index);
                if (row != null) row.Selected = true;
            }

            // 只有"无筛选"时行与模型才一一对应；下一次追加靠它判断能不能只补新行。
            _renderedPaths = _workspace.Filter.Length == 0 ? _playlist.GetPaths() : null;
            _renderedCurrentIndex = _playlist.CurrentIndex;

            UpdateTransportState();
        }

        /// <summary>
        /// 造一行：序号 / ▶ 标记 / 时长 / 提示 / 错误色 / 在播加粗。
        /// <para>整建与末尾追加共用这一处，免得两条路的行内容慢慢漂开。</para>
        /// </summary>
        private ListViewItem CreatePlaylistRow(int index)
        {
            var source = _playlist.Items[index];

            // 序号用模型索引 + 1：筛选时编号保持稳定，不会跳来跳去。
            var row = new ListViewItem((index + 1).ToString()) { Tag = index };

            // 「下一首播放」排进队的行在标题前挂个 ▶（标记只存在内存里，见 PlaylistItem.Queued）。
            row.SubItems.Add(source.Queued ? "▶ " + source.DisplayName : source.DisplayName);
            row.SubItems.Add(source.DurationText);
            var tooltip = string.IsNullOrWhiteSpace(source.Title)
                ? source.FilePath
                : source.DisplayName + Environment.NewLine + source.FilePath;

            row.ToolTipText = source.HasError && !string.IsNullOrEmpty(source.ErrorMessage)
                ? tooltip + Environment.NewLine + "无法播放：" + source.ErrorMessage
                : tooltip;

            if (source.HasError)
            {
                row.ForeColor = _palette.ErrorFore;
            }
            else if (IsNowPlayingRow(source, index))
            {
                row.Font = _playingItemFont;
                row.ForeColor = _palette.PlayingFore;
                _nowPlayingRow = row;
            }

            return row;
        }

        /// <summary>
        /// 增量刷新的两条快路（1.15.0），不重建整张表：
        /// <list type="number">
        ///   <item><b>切歌</b>：条数没变、只有"当前项"变了 → 只挪在播加粗那一行（O(1)）；</item>
        ///   <item><b>末尾追加</b>：条数变多、前缀逐条相同 → 只给新增条目造行。</item>
        /// </list>
        /// <para>
        /// 判定条件是"视图里的行与模型逐条对得上"：<see cref="_renderedPaths"/> 只在无筛选的整建
        /// （或上一次快路）之后维护；插入 / 移动 / 删除 / 排序 / 替换 / 换主题都会在前缀、条数或
        /// "当前项没变"这三道关上失配，自动退回整建。<b>宁可慢，不可错</b>。
        /// </para>
        /// </summary>
        private bool TryRefreshPlaylistViewIncrementally()
        {
            if (_workspace.Filter.Length > 0) return false;

            var rendered = _renderedPaths;
            if (rendered == null) return false;

            // 条数没变：只有"当前项"变了才值得走快路。
            // 换主题 / 队列标记 / 排序这些也是条数不变，但它们要么根本没改当前项（换主题），
            // 要么前缀对不上（排序 / 移动），必须整建。
            if (_playlist.Count == rendered.Count)
            {
                if (_playlist.CurrentIndex == _renderedCurrentIndex) return false;
                if (!RenderedPrefixMatches(rendered)) return false;

                UpdateNowPlayingRow();
                UpdateTransportState();
                _renderedCurrentIndex = _playlist.CurrentIndex;
                return true;
            }

            if (_playlist.Count < rendered.Count) return false;
            if (!RenderedPrefixMatches(rendered)) return false;

            listViewPlaylist.BeginUpdate();
            try
            {
                for (var i = rendered.Count; i < _playlist.Count; i++)
                {
                    var row = CreatePlaylistRow(i);
                    listViewPlaylist.Items.Add(row);
                    _rowByPlaylistIndex[i] = row;
                    rendered.Add(_playlist.Items[i].FilePath);
                }
            }
            finally
            {
                listViewPlaylist.EndUpdate();
            }

            // 无筛选时汇总只扫一遍时长（50k 约 1～2 ms），不重建任何行。
            UpdatePlaylistSummary();
            UpdateTransportState();
            _renderedCurrentIndex = _playlist.CurrentIndex;
            return true;
        }

        /// <summary>快照与模型的前缀是否逐条相同（行与模型一一对应的判据）。</summary>
        private bool RenderedPrefixMatches(List<string> rendered)
        {
            for (var i = 0; i < rendered.Count; i++)
            {
                if (!string.Equals(_playlist.Items[i].FilePath, rendered[i], StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            return true;
        }

        /// <summary>
        /// 这一行是不是"现在正在播的那一项"（加粗显示）。
        /// <para>
        /// 一般就是列表的当前项；但「下一首播放」的插播会刻意不动当前项，
        /// 那会儿要按<b>引擎真正打开的路径</b>来认，否则加粗的是另外一首，和状态栏自相矛盾。
        /// </para>
        /// <para>还没开始播（例如刚恢复会话）时退回"加粗当前项"，和以前一样。</para>
        /// </summary>
        private bool IsNowPlayingRow(PlaylistItem item, int index)
        {
            var path = _engine.CurrentPath;

            if (!string.IsNullOrEmpty(path))
                return string.Equals(path, item.FilePath, StringComparison.OrdinalIgnoreCase);

            return index == _playlist.CurrentIndex;
        }

        /// <summary>把当前播放项滚动到可见位置并选中。</summary>
        private void HighlightPlayingItem()
        {
            // 按引擎路径找：插播时"在播的那一项"和"列表当前项"不是同一项。
            var index = PlayingPlaylistIndex();
            var row = FindRow(index >= 0 ? index : _playlist.CurrentIndex);
            if (row == null) return;

            row.EnsureVisible();

            if (listViewPlaylist.SelectedIndices.Count <= 1)
            {
                listViewPlaylist.SelectedIndices.Clear();
                row.Selected = true;
                row.Focused = true;
            }
        }

        /// <summary>
        /// 把"正在播"那一行的加粗 / 在播色挪到新的那一行（<b>不重建整个列表</b>）。
        /// <para>
        /// 为什么非要有这一步：<see cref="RefreshPlaylistView"/> 里的顺序是
        /// "列表模型变了就重建"，而在 <c>PlayIndex</c> 里那次模型变化
        /// （<c>_playlist.SetCurrent</c> → <c>Changed</c>）发生在 <c>_engine.Open()</c> <b>之前</b>，
        /// 于是重建时引擎的路径<b>还是上一首</b>，加粗就画在上一首上——表现就是
        /// 列表里"选中的是正在播那首、加粗的却是上一首"（所有者的截图正是这样）。
        /// 引擎路径换成新的之后，由这里只挪那两行，不必再来一次整体重建。
        /// </para>
        /// <para>没有在播的东西（停下来了、或者这一项被筛选隐藏 / 打不开）时只负责把旧标记清掉。</para>
        /// </summary>
        private void UpdateNowPlayingRow()
        {
            // 旧的那一行恢复默认：Font = null / ForeColor = Empty 就是"跟着列表走"，与刚造出来的行一样。
            // ⚠ 这两处必须一起还原，否则会留下"加粗但没颜色"这种半截状态。
            if (_nowPlayingRow != null)
            {
                _nowPlayingRow.Font = null;
                _nowPlayingRow.ForeColor = Color.Empty;
                _nowPlayingRow = null;
            }

            if (_playlist.Count == 0) return;

            var index = PlayingPlaylistIndex();
            if (index < 0 || index >= _playlist.Count) return;

            // 打不开的条目按错误色画，不参与"在播"标记（与重建时的分支保持一致）
            if (_playlist.Items[index].HasError) return;

            var row = FindRow(index);
            if (row == null) return;

            row.Font = _playingItemFont;
            row.ForeColor = _palette.PlayingFore;
            _nowPlayingRow = row;
        }

        /// <summary>按播放列表索引找到对应的界面行；被筛选隐藏时返回 <c>null</c>。O(1)。</summary>
        private ListViewItem? FindRow(int playlistIndex)
        {
            if (playlistIndex < 0) return null;
            return _rowByPlaylistIndex.TryGetValue(playlistIndex, out var row) ? row : null;
        }

        private static int GetRowPlaylistIndex(ListViewItem row) =>
            row.Tag is int index ? index : -1;

        /// <summary>取出选中行对应的播放列表索引。</summary>
        private List<int> GetSelectedPlaylistIndices()
        {
            var result = new List<int>();

            foreach (ListViewItem row in listViewPlaylist.SelectedItems)
            {
                var index = GetRowPlaylistIndex(row);
                if (index >= 0) result.Add(index);
            }

            result.Sort();
            return result;
        }

        private void ApplyScannedDuration(DurationFoundEventArgs e)
        {
            var index = _playlist.IndexOfPath(e.FilePath);

            if (index < 0)
            {
                // 以前这里是静默 return：界面上只表现为"某一项时长未知"，卡在哪儿只能猜
                AppLog.Warn($"时长回填时列表里已经没有这一项（可能已被移除或换了列表）：{e.FilePath}");
                return;
            }

            if (!_playlist.SetDuration(e.FilePath, e.Duration))
            {
                AppLog.Debug($"时长回填被跳过（这一项已经有值了）：{e.FilePath}");
                return;
            }

            // 该行可能正因为筛选而不在界面上，找不到就算了。
            var row = FindRow(index);
            if (row != null)
                row.SubItems[2].Text = TimeFormatter.Format(e.Duration);

            // 标题里的总时长标记为待更新，交给 200ms 的界面计时器去算。
            // 以前每回填一条就重算一次（O(n) 扫全部条目 + 重建可见索引表），
            // 给上千条记录补时长时这部分会累积成明显的卡顿。
            _playlistSummaryDirty = true;
        }

        /// <summary>当前界面上可见的播放列表索引。</summary>
        private List<int> GetVisiblePlaylistIndices()
        {
            var result = new List<int>(listViewPlaylist.Items.Count);

            foreach (ListViewItem row in listViewPlaylist.Items)
            {
                var index = GetRowPlaylistIndex(row);
                if (index >= 0) result.Add(index);
            }

            return result;
        }

        /// <summary>
        /// 刷新播放列表标题：条目数 + 总时长。
        /// <para>
        /// VLC 本体并不显示列表总时长（社区要靠扩展实现），这里直接内置：
        /// 时长由后台扫描器逐条补全，因此未解析完的条目会单独标注，避免总数看起来"少了一截"。
        /// 启用搜索时改为汇总筛选结果，这样"筛出来的这批一共多久"一目了然。
        /// </para>
        /// </summary>
        private void UpdatePlaylistSummary(IReadOnlyList<int>? visible = null)
        {
            var total = _playlist.Count;
            if (total == 0)
            {
                SetPlaylistHeader("播放列表（0）");
                return;
            }

            if (_workspace.Filter.Length == 0)
            {
                var (sum, known, unknown) = _workspace.DurationSummary();

                if (known == 0)
                {
                    SetPlaylistHeader($"播放列表（{total}）· 总计 --:--");
                    return;
                }

                var summary = $"播放列表（{total}）· 总计 {TimeFormatter.Format(sum)}";
                if (unknown > 0)
                    summary += $"（{unknown} 项未知）";

                SetPlaylistHeader(summary);
                return;
            }

            visible ??= GetVisiblePlaylistIndices();

            var (filteredTotal, filteredKnown, filteredUnknown) = _workspace.DurationSummary(visible);
            var text = $"筛选 {visible.Count}/{total} 项 · 总计 "
                       + (filteredKnown == 0 ? "--:--" : TimeFormatter.Format(filteredTotal));

            if (filteredUnknown > 0)
                text += $"（{filteredUnknown} 项未知）";

            SetPlaylistHeader(text);
        }

        /// <summary>
        /// 把一段文字设成播放列表标题，前面带上"当前歌单"前缀。
        /// <para>前缀（例如「【我的最爱·未保存】」）单独算，所以筛选/总计那几种写法
        /// 都能共用同一套拼接，不用各自记着加前缀。</para>
        /// </summary>
        private void SetPlaylistHeader(string text) =>
            lblPlaylistHeader.Text = PlaylistHeaderPrefix() + text;

        private void OnDurationFound(object? sender, DurationFoundEventArgs e)
        {
            if (_disposed) return;

            if (!IsHandleCreated)
            {
                // 窗口句柄还没建好（构造函数里就开始扫描时会出现）：以前这里直接 return，
                // 那条时长就永久丢了——界面上表现为"某一项时长一直是 --:--"。
                AppLog.Warn($"时长已解析但窗口句柄还没就绪，先攒着稍后补：{e.FilePath}");

                lock (_pendingDurations) _pendingDurations.Add(e);
                return;
            }

            try
            {
                BeginInvoke(new Action(() => ApplyScannedDuration(e)));
            }
            catch (ObjectDisposedException) { }
            catch (InvalidOperationException) { }
        }

        /// <summary>句柄还没就绪时攒下来的时长结果（见 <see cref="OnDurationFound"/>）。</summary>
        private readonly List<DurationFoundEventArgs> _pendingDurations = new List<DurationFoundEventArgs>();

        private void FlushPendingDurations()
        {
            List<DurationFoundEventArgs>? pending = null;

            lock (_pendingDurations)
            {
                if (_pendingDurations.Count > 0)
                {
                    pending = new List<DurationFoundEventArgs>(_pendingDurations);
                    _pendingDurations.Clear();
                }
            }

            if (pending == null) return;

            AppLog.Info($"补上 {pending.Count} 条在窗口就绪之前就解析好的时长");

            foreach (var item in pending)
                ApplyScannedDuration(item);
        }

        /// <summary>「加入播放列表」之后要不要顺手开始播放。</summary>
        private enum AddPlayback
        {
            /// <summary>只入列表，不自动播。</summary>
            None,

            /// <summary>当前没有在播才播新加入的第一个。</summary>
            IfIdle,

            /// <summary>总是播新加入的第一个（用户明确指定了要放的东西）。</summary>
            Always
        }

        /// <summary>一批后台扫描的产物：本地目录找到的、网络那一路解析出来的、有没有被取消。</summary>
        private readonly struct ScanOutcome
        {
            internal ScanOutcome(
                List<string> local,
                NetworkPathImportResult network,
                bool cancelled,
                bool localTruncated,
                MediaScanLimits localLimits)
            {
                Local = local;
                Network = network;
                Cancelled = cancelled;
                LocalTruncated = localTruncated;
                LocalLimits = localLimits;
            }

            internal List<string> Local { get; }

            internal NetworkPathImportResult Network { get; }

            internal bool Cancelled { get; }

            internal bool LocalTruncated { get; }

            internal MediaScanLimits LocalLimits { get; }
        }


        /// <summary>
        /// 把一批路径加入播放列表。<b>本地文件夹与网络位置都在后台线程展开 / 解析。</b>
        /// <para>
        /// 以前这里对目录直接同步调用 <see cref="MediaFormats.EnumerateMediaFiles(string, bool)"/>，
        /// 于是在 UI 线程上枚举 + 排序整个目录树。拖进来一个音乐库或者一个盘符，
        /// 窗口会白屏几秒到几十秒，且没有任何提示。现在只把"取出路径列表"放到后台，
        /// 真正改动播放列表仍然回到 UI 线程做。
        /// </para>
        /// <para>
        /// <b>网络位置单独一路</b>（1.14.0）：UNC / 网络盘上的路径在界面线程上一次磁盘都不碰。
        /// 扩展名已经说明是媒体 / 字幕的直接收下；m3u 与"可能是目录"的路径交给
        /// <see cref="NetworkPathImport"/> 在线程池上判目录、递归枚举、读条目。
        /// 离线时这一步会等满 SMB 超时，但等的是后台线程，窗口照常能用。
        /// </para>
        /// </summary>
        private void AddPathsWithFolders(
            IEnumerable<string> paths, AddPlayback playback, bool boundedLocalFolders = false)
        {
            var list = paths
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim('"', ' '))
                .Where(p => p.Length > 0)
                .ToList();

            if (list.Count == 0) return;

            var folders = new List<string>();
            var direct = new List<string>();
            var network = new List<string>();

            foreach (var path in list)
            {
                // 网络位置不在这里问 Directory.Exists：离线 NAS / SMB 上它会卡满超时，
                // 而这一段在界面线程上。
                if (MediaFormats.IsNetworkPath(path))
                {
                    // 扩展名已经说明是媒体 / 字幕的，直接按文件收下（一次磁盘都不碰，也省掉一次
                    // 后台往返）；m3u 要读里面的条目，和"可能是个目录"的一起交给后台。
                    if (MediaFormats.IsPlaylistFile(path))
                    {
                        network.Add(path);
                    }
                    else if (MediaFormats.IsMediaFile(path) || MediaFormats.IsSubtitleFile(path))
                    {
                        direct.Add(path);
                    }
                    else
                    {
                        // 扩展名不认识：可能是网络目录，也可能离线——只有后台能问出来（1.14.0）。
                        network.Add(path);
                    }

                    continue;
                }

                if (Directory.Exists(path)) folders.Add(path);
                else direct.Add(path);
            }

            // 直接给出的本地文件（以及网络串流、字幕）本来就不需要枚举，同步处理即可。
            if (direct.Count > 0)
            {
                var addedNow = AddPathsToPlaylist(direct, distinct: true);
                if (ShouldAutoPlay(playback, addedNow.Count > 0)) PlayIndex(addedNow[0]);
            }

            if (folders.Count == 0 && network.Count == 0) return;

            // 1.17.0：这一批扫描有把手（可以取消），状态栏也能显示"已经找到多少"。
            var batch = BeginScan();
            var token = batch.Token;

            SetStatus(DescribeScanStart(folders.Count, network.Count));

            Task.Run(() =>
            {
                var found = new List<string>();
                var localTruncated = false;
                var localLimits = boundedLocalFolders
                    ? MediaScanLimits.LocalBounded()
                    : MediaScanLimits.Unlimited();

                foreach (var folder in folders)
                {
                    // 本地目录默认没有条数上限（1.17.0 只给网络那一侧收口），但取消照样生效：
                    // 在文件夹之间看一眼，不必把整棵树扫完才响应。
                    if (token.IsCancellationRequested) break;

                    var before = found.Count;

                    try
                    {
                        if (boundedLocalFolders)
                        {
                            // 文件浏览器发起的递归导入：有界、不跟重解析点。
                            var scan = MediaScanner.Walk(folder, localLimits, token, null);
                            found.AddRange(scan.Files);
                            if (scan.Truncated) localTruncated = true;
                        }
                        else
                        {
                            found.AddRange(MediaFormats.EnumerateMediaFiles(folder, true));
                        }
                    }
                    catch (Exception ex)
                    {
// 个别子目录没有权限就跳过，不要让整批失败。
                        AppLog.Swallowed("个别子目录没有权限就跳过，不要让整批失败。", ex);
                    }

                    // 本地找到的也算"已找到"：不然只有网络那一路时进度才动，看着像卡住了。
                    if (found.Count > before) Interlocked.Add(ref _scanFound, found.Count - before);
                }

                // 网络这一路自己吞异常（逐条 try/catch），这里不会因为一条离线路径整批失败。
                var imported = _networkImport.Run(network, token, _ => NoteScanFound());

                return new ScanOutcome(
                    found, imported, token.IsCancellationRequested, localTruncated, localLimits);
            }).ContinueWith(
                task => PostScannedFiles(task, playback, batch),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        /// <summary>扫描开始时的状态栏：本地文件夹与网络位置分开说，别让用户以为只是本地目录慢。</summary>
        private static string DescribeScanStart(int folders, int network)
        {
            if (network == 0)
                return folders == 1 ? "正在扫描文件夹…" : $"正在扫描 {folders} 个文件夹…";

            var networkText = network == 1 ? "1 个网络位置" : $"{network} 个网络位置";

            if (folders == 0) return $"正在扫描{networkText}…";

            var folderText = folders == 1 ? "1 个文件夹" : $"{folders} 个文件夹";
            return $"正在扫描{folderText} / {networkText}…";
        }

        private bool ShouldAutoPlay(AddPlayback playback, bool addedSomething)
        {
            if (!addedSomething) return false;
            if (playback == AddPlayback.None) return false;
            return playback == AddPlayback.Always || !_engine.HasMedia;
        }

        /// <summary>后台扫描结束，回到 UI 线程把结果补进播放列表。</summary>
        private void PostScannedFiles(Task<ScanOutcome> task, AddPlayback playback, ScanBatch batch)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;

                BeginInvoke(new Action(() =>
                {
                    if (IsDisposed) return;

                    try
                    {
                        if (!task.IsCompletedSuccessfully)
                        {
                            // 到这里只可能是本地目录那一段抛了（网络那一段逐条吞异常）。
                            AppLog.Swallowed("扫描文件夹失败，这一批没有加进列表。", task.Exception!);
                            SetStatus("扫描文件夹失败，请看日志");
                            return;
                        }

                        var outcome = task.Result;
                        var cancelled = outcome.Cancelled || outcome.Network.Cancelled;
                        var imported = outcome.Network;
                        var added = new List<int>();

                        // 本地目录里找到的文件先加：和以前一样走 AddPathsToPlaylist 的分类（媒体 / 字幕）。
                        if (outcome.Local.Count > 0)
                            added.AddRange(AddPathsToPlaylist(outcome.Local, distinct: true));

                        // 网络目录里找到的文件 / 直接给出的网络文件（顺序由 NetworkPathImport 保证）。
                        if (imported.Items.Count > 0)
                            added.AddRange(AddPathsToPlaylist(imported.Items, distinct: true));

                        // 网络 m3u 的条目录「追加」语义：不去重（和本地 m3u 的拖入完全一致）。
                        if (imported.FromPlaylists.Count > 0)
                        {
                            var first = _playlist.Count;
                            _playlist.AddRange(imported.FromPlaylists);
                            _scanner.Enqueue(imported.FromPlaylists);

                            for (var i = 0; i < imported.FromPlaylists.Count; i++)
                                added.Add(first + i);
                        }

                        if (cancelled)
                        {
                            // 取消之后不自动开播：用户按的是"停"，不是"放"。
                            SetStatus(DescribeCancelledScan(added.Count, imported));
                        }
                        else
                        {
                            SetStatus(DescribeScanResult(
                                added.Count,
                                imported,
                                outcome.Local.Count,
                                _networkImport.Limits,
                                outcome.LocalTruncated,
                                outcome.LocalLimits));

                            if (ShouldAutoPlay(playback, added.Count > 0)) PlayIndex(added[0]);
                        }
                    }
                    finally
                    {
                        EndScan(batch);
                    }
                }));
            }
            catch (Exception ex)
            {
// 窗体正在销毁，结果丢掉就行。
                AppLog.Swallowed("窗体正在销毁，结果丢掉就行。", ex);
            }
        }

        /// <summary>
        /// 扫描结束后的状态栏：把"加了几项"与"哪几条没成"一次说清。
        /// <para>
        /// 网络位置离线时 <c>Directory.Exists</c> 只能返回 false，和"真的不是目录"分不开，
        /// 所以文案写"可能离线"——不假装我们知道原因。
        /// </para>
        /// </summary>
        private static string DescribeScanResult(
            int addedCount,
            NetworkPathImportResult imported,
            int localFilesFound,
            MediaScanLimits networkLimits,
            bool localTruncated,
            MediaScanLimits localLimits)
        {
            var parts = new List<string>();

            if (addedCount > 0) parts.Add($"已添加 {addedCount} 项");

            // 触到上限必须说出来：不能让用户以为"这个目录就这么点东西"。
            if (imported.Truncated)
                parts.Add($"网络目录太大，已达扫描上限（{networkLimits.MaxDepth} 层 / {networkLimits.MaxFiles:N0} 个文件），"
                          + "只扫了一部分");

            if (localTruncated)
                parts.Add($"文件夹太大或层级太深，已达扫描上限（{localLimits.MaxDepth} 层 / {localLimits.MaxFiles:N0} 个文件），"
                          + "只扫了一部分");

            if (imported.Unreachable.Count > 0)
                parts.Add($"{imported.Unreachable.Count} 个网络位置没能当文件夹打开（可能离线），"
                          + "已按单个文件收下：" + imported.Unreachable[0]);

            if (imported.UnreadablePlaylists.Count > 0)
                parts.Add($"{imported.UnreadablePlaylists.Count} 个网络 m3u 读不出来（可能离线）："
                          + imported.UnreadablePlaylists[0]);

            if (imported.EmptyPlaylists.Count > 0)
                parts.Add($"{imported.EmptyPlaylists.Count} 个网络 m3u 里没有可用的条目："
                          + imported.EmptyPlaylists[0]);

            if (imported.Failures.Count > 0)
                parts.Add($"{imported.Failures.Count} 个网络位置读不出来（详情见日志）："
                          + imported.Failures[0]);

            if (imported.FromPlaylists.Count > 0)
                parts.Add($"从网络 m3u 追加 {imported.FromPlaylists.Count} 项");

            if (parts.Count == 0)
            {
                // 什么都没加：分三种情形说清楚，别停在一句"正在扫描…"上。
                if (imported.Folders.Count > 0 && imported.Items.Count == 0)
                    parts.Add("网络位置里没有找到可播放的媒体文件");
                else if (localFilesFound == 0 && imported.Items.Count == 0 && imported.Folders.Count == 0)
                    parts.Add("文件夹里没有找到可播放的媒体文件");
                else
                    parts.Add("没有新增条目（可能已经在列表里）");
            }

            return string.Join("；", parts);
        }

        /// <summary>
        /// 把一批路径加入播放列表：<b>本地</b>目录会递归展开，字幕文件会直接挂到当前媒体上。
        /// 返回新增条目的索引。
        /// <para>调用方请用 <see cref="AddPathsWithFolders"/>：本方法遇到本地目录会<b>同步</b>枚举。</para>
        /// <para>
        /// 网络位置不在这里展开目录（也不问存在性）：路径的判定与枚举在
        /// <see cref="NetworkPathImport"/> 里、后台线程上做完了，这里只按扩展名分类。
        /// 网络 m3u 在那一边就已经读成条目，正常情况下不会再走到下面那条
        /// <c>LoadPlaylistFromFile</c> 分支——留着是给"别的入口直接传网络 m3u 进来"兜底。
        /// </para>
        /// </summary>
        private List<int> AddPathsToPlaylist(IEnumerable<string> paths, bool distinct)
        {
            var media = new List<string>();
            var subtitles = new List<string>();
            var playlists = new List<string>();

            foreach (var raw in paths)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;

                var path = raw.Trim('"', ' ');

                // 网络位置：一次磁盘都不碰（File.Exists / Directory.Exists 都可能等满 SMB 超时）。
                // 按扩展名分类，剩下的交给播放前的后台探测判定"在不在"。
                if (MediaFormats.IsNetworkPath(path))
                {
                    if (MediaFormats.IsSubtitleFile(path)) subtitles.Add(path);
                    else if (MediaFormats.IsPlaylistFile(path)) playlists.Add(path);
                    else media.Add(path);

                    continue;
                }

                if (Directory.Exists(path))
                {
                    media.AddRange(MediaFormats.EnumerateMediaFiles(path, true));
                }
                else if (MediaFormats.IsSubtitleFile(path) && File.Exists(path))
                {
                    subtitles.Add(path);
                }
                else if (MediaFormats.IsPlaylistFile(path) && File.Exists(path))
                {
                    // m3u / m3u8 不是媒体文件：丢给 VLC 只会得到一条"无法播放"，
                    // 而拖它进来的人想要的是"把里面的条目加进来"。
                    playlists.Add(path);
                }
                else if (MediaFormats.IsMediaFile(path) || MediaFormats.IsLocationUri(path))
                {
                    media.Add(path);
                }
                else if (File.Exists(path))
                {
                    // 扩展名不在已知列表里也交给 VLC 试一次。
                    media.Add(path);
                }
            }

            var added = distinct ? _playlist.AddRangeDistinct(media) : _playlist.AddRange(media);

            if (added.Count > 0)
            {
                _scanner.Enqueue(added.Select(i => _playlist.Items[i].FilePath));
                SetStatus($"已添加 {added.Count} 个文件到播放列表");
            }

            if (subtitles.Count > 0)
            {
                if (_engine.HasMedia)
                {
                    foreach (var subtitle in subtitles)
                        _engine.AddSubtitleFile(subtitle);

                    SetStatus("已加载字幕：" + Path.GetFileName(subtitles[subtitles.Count - 1]));
                }
                else
                {
                    SetStatus("请先播放一个视频，再加载字幕文件");
                }
            }

            // 拖进来的 m3u / m3u8 走「从 m3u 文件追加」那条路（和 Ctrl+L 完全同一条代码）：
            // 追加而不是替换——拖放是"往列表里加东西"的手势，替换会把现有列表弄没。
            foreach (var playlist in playlists)
                LoadPlaylistFromFile(playlist, replace: false);

            return added.ToList();
        }

        /// <summary>
        /// 给冒烟测试用的入口：等价于"把这一批路径拖进窗口"（不自动播放）。
        /// <para>拖放本身没法在测试里稳定复现（要合成鼠标消息），所以走同一个分类与添加逻辑。</para>
        /// </summary>
        internal void AddPathsForTest(IEnumerable<string> paths) =>
            AddPathsWithFolders(paths, AddPlayback.None);

        private void RemoveSelectedPlaylistItems()
        {
            var selected = GetSelectedPlaylistIndices();
            if (selected.Count == 0)
            {
                SetStatus("请先在列表中选择要移除的项目");
                return;
            }

            BeginPlaylistEdit(PlaylistEditKind.Removal);

            var success = false;
            try
            {
                // 移除正在播放的项时停止播放，避免"列表里没有但仍在响"的困惑状态。
                if (selected.Contains(_playlist.CurrentIndex))
                {
                    _engine.Stop();
                    UpdateWindowTitle();
                }

                // 先清选中再改模型：RemoveMany 会触发整体重建，而重建会按"旧索引"还原选中项；
                // 不清的话，删掉第 2、4 项之后会选中原本第 3、5 项——看起来像随机跳选。
                listViewPlaylist.SelectedIndices.Clear();

                _playlist.RemoveMany(selected);
                success = true;
            }
            finally
            {
                EndPlaylistEdit(success);
            }

            SetStatus($"已从播放列表移除 {selected.Count} 项（Ctrl+Z 可撤销）");
        }

        /// <summary>
        /// 把选中的条目在**当前可见序列**里当块上移 / 下移（1.47.0 起筛选内也可用）。
        /// 块内相对顺序不变，块在边界时只提示、不改模型；隐藏条目不参与。
        /// 非连续选中会跨过中间未选中的可见项，这是明确定义的块语义（不是逐项换位）。
        /// </summary>
        private void MoveSelected(int delta)
        {
            var selected = GetSelectedPlaylistIndices();
            if (selected.Count == 0)
            {
                SetStatus("请先选中要移动的项目");
                return;
            }

            if (delta != -1 && delta != 1) return;

            if (MovementBlockedBySort(out var blocked))
            {
                SetStatus(blocked!);
                return;
            }

            var visible = GetVisiblePlaylistIndices();
            var positions = GetSelectedPositionsInView(visible, selected);
            if (positions.Count == 0) return;

            var first = positions[0];
            var last = positions[^1];
            var boundaryName = _workspace.Filter.Length > 0 ? "筛选结果" : string.Empty;
            int insertBefore;

            if (delta < 0)
            {
                if (first == 0)
                {
                    SetStatus("选中的项目已经在" + boundaryName + "最上面");
                    return;
                }

                insertBefore = first - 1;
            }
            else
            {
                if (last >= visible.Count - 1)
                {
                    SetStatus("选中的项目已经在" + boundaryName + "最下面");
                    return;
                }

                insertBefore = last + 2;
            }

            var moved = CommitPlaylistViewMove(visible, selected, insertBefore);
            if (moved.Count == 0) return;

            var scope = _workspace.Filter.Length > 0 ? "（只在筛选结果内，隐藏项未动）" : string.Empty;
            SetStatus((moved.Count > 1 ? $"已移动 {moved.Count} 项" : "已调整顺序") + scope);
        }

        /// <summary>按列排序时不允许手工调整顺序；菜单、拖动和两个移动入口共用这一句原因。</summary>
        private bool MovementBlockedBySort(out string? reason)
        {
            if (_workspace.SortField == PlaylistSortField.AddedOrder)
            {
                reason = null;
                return false;
            }

            reason = $"当前按「{SortFieldName(_workspace.SortField)}」排序，请先恢复原始顺序再调整";
            return true;
        }

        private static List<int> GetSelectedPositionsInView(
            IReadOnlyList<int> visible, IReadOnlyList<int> selected)
        {
            var result = new List<int>();
            if (visible.Count == 0 || selected.Count == 0) return result;

            var wanted = new HashSet<int>(selected);

            for (var i = 0; i < visible.Count; i++)
            {
                if (wanted.Contains(visible[i])) result.Add(i);
            }

            return result;
        }

        /// <summary>
        /// 上移 / 下移与拖动共用的提交口（1.47.0）：无变化的落点在开事务前就返回；
        /// 真正改变时整次换位只记一步「移动」，筛选内外都能撤销 / 重做。
        /// </summary>
        private IReadOnlyList<int> CommitPlaylistViewMove(
            IReadOnlyList<int> visible, IReadOnlyList<int> selected, int insertBeforeVisible)
        {
            if (insertBeforeVisible < 0 || insertBeforeVisible > visible.Count)
                return Array.Empty<int>();

            var positions = GetSelectedPositionsInView(visible, selected);
            if (positions.Count == 0) return Array.Empty<int>();

            if (insertBeforeVisible >= positions[0] && insertBeforeVisible <= positions[^1] + 1)
                return Array.Empty<int>();

            BeginPlaylistEdit(PlaylistEditKind.Move);
            listViewPlaylist.SelectedIndices.Clear();

            IReadOnlyList<int> moved = Array.Empty<int>();
            var success = false;
            try
            {
                moved = _playlist.MoveManyInView(visible, selected, insertBeforeVisible);
                success = moved.Count > 0;
                if (success) SelectPlaylistIndices(moved);
            }
            finally
            {
                EndPlaylistEdit(success);
            }

            if (moved.Count == 0)
            {
                SelectPlaylistIndices(selected);
                return moved;
            }

            return moved;
        }

        /// <summary>按一组模型索引选中并滚动到最后一个可见行（1.32.0 的整批移动 / 撤销共用）。</summary>
        private void SelectPlaylistIndices(IReadOnlyList<int> indexes)
        {
            listViewPlaylist.SelectedIndices.Clear();

            ListViewItem? lastRow = null;

            foreach (var index in indexes)
            {
                var row = FindRow(index);
                if (row == null) continue;

                row.Selected = true;
                row.Focused = true;
                lastRow = row;
            }

            lastRow?.EnsureVisible();
        }

        /// <summary>捕获当前列表状态（条目引用、当前项、选中项、播放路径、排序依据）。</summary>
        private PlaylistEditState CapturePlaylistEditState()
        {
            var selected = GetSelectedPlaylistIndices()
                .Where(index => index >= 0 && index < _playlist.Count)
                .Select(index => _playlist.Items[index])
                .ToList();

            return new PlaylistEditState(
                _playlist.Items.ToList(),
                _playlist.Current,
                selected,
                _engine.CurrentPath,
                _workspace.SortField,
                _workspace.SortDescending);
        }

        /// <summary>
        /// 清空历史，并把当前列表设成新基线（启动恢复 / 替换载入 / 新歌单切空之后用）。
        /// </summary>
        private void ResetPlaylistHistory()
        {
            _playlistHistory.Clear();
            _playlistEditDepth = 0;
            _playlistEditBefore = null;
            _playlistEditKind = PlaylistEditKind.Other;
            _playlistEditFailed = false;
            _playlistEditBaseline = CapturePlaylistEditState();
        }

        /// <summary>开始一次同步编辑事务：先记住编辑前的状态，结束后一次记录。</summary>
        private void BeginPlaylistEdit(PlaylistEditKind kind)
        {
            if (_playlistEditDepth == 0)
            {
                _playlistEditBefore = CapturePlaylistEditState();
                _playlistEditKind = kind;
                _playlistEditFailed = false;
            }

            _playlistEditDepth++;
        }

        /// <summary>结束同步编辑事务；失败的事务只更新基线，不留下半截历史。</summary>
        private void EndPlaylistEdit(bool success = true)
        {
            if (_playlistEditDepth <= 0) return;

            _playlistEditDepth--;

            if (!success) _playlistEditFailed = true;
            if (_playlistEditDepth > 0) return;

            var before = _playlistEditBefore;
            var after = CapturePlaylistEditState();

            _playlistEditBefore = null;

            if (!_playlistEditFailed && before != null && !_suppressPlaylistHistory)
                _playlistHistory.Record(_playlistEditKind, before, after);

            _playlistEditKind = PlaylistEditKind.Other;
            _playlistEditFailed = false;
            _playlistEditBaseline = after;
        }

        /// <summary>
        /// 把历史状态应用到列表。播放：只有引擎还在播同一条路径时才保留“当前项”；
        /// 目标里已经没有那条路径就停播并置 -1，绝不重新起播。
        /// </summary>
        private void ApplyPlaylistEditState(PlaylistEditState state, bool restoreSelection)
        {
            var playing = _engine.CurrentPath;
            var currentIndex = -1;

            if (!string.IsNullOrEmpty(playing))
            {
                for (var i = 0; i < state.Items.Count; i++)
                {
                    if (!string.Equals(state.Items[i].FilePath, playing, StringComparison.OrdinalIgnoreCase))
                        continue;

                    currentIndex = i;
                    break;
                }
            }

            if (currentIndex < 0 && _engine.HasMedia) _engine.Stop();

            _suppressPlaylistHistory = true;
            try
            {
                _playlist.ReplaceAll(state.Items, currentIndex);
                _workspace.RestoreSortState(state.SortField, state.SortDescending);
                ApplySortMenu();
            }
            finally
            {
                _suppressPlaylistHistory = false;
            }

            if (restoreSelection)
            {
                SelectPlaylistIndicesByItems(state.SelectedItems);
            }
            else
            {
                listViewPlaylist.SelectedIndices.Clear();
            }

            _playlistEditBaseline = CapturePlaylistEditState();

            UpdateWindowTitle();
            UpdateTransportState();
        }

        /// <summary>按对象引用选中条目（排序之后不能按旧索引选，否则选到的是别人）。</summary>
        private void SelectPlaylistIndicesByItems(IReadOnlyList<PlaylistItem> items)
        {
            if (items.Count == 0)
            {
                listViewPlaylist.SelectedIndices.Clear();
                return;
            }

            var wanted = new HashSet<PlaylistItem>(items, ReferenceEqualityComparer.Instance);
            var indexes = new List<int>();

            for (var i = 0; i < _playlist.Count; i++)
            {
                if (wanted.Contains(_playlist.Items[i])) indexes.Add(i);
            }

            SelectPlaylistIndices(indexes);
        }

        /// <summary>撤销最近一次编辑（1.35.0：添加 / 移除 / 清空 / 移动 / 排序；不恢复播放）。</summary>
        private void UndoLastPlaylistEdit()
        {
            if (!_playlistHistory.TryUndo(out var entry) || entry == null)
            {
                SetStatus("没有可撤销的编辑");
                return;
            }

            ApplyPlaylistEditState(
                entry.Before,
                restoreSelection: entry.Kind != PlaylistEditKind.Clear
                                  && entry.Kind != PlaylistEditKind.Add);

            var remaining = _playlistHistory.UndoDepth;
            var suffix = remaining > 0
                ? $"（不恢复播放；还可撤销 {remaining} 步）"
                : "（不恢复播放；没有更早的步骤了）";

            SetStatus(DescribeUndoStatus(entry) + suffix);
        }

        /// <summary>重做最近一次被撤销的编辑；不弹确认框，也不恢复播放。</summary>
        private void RedoPlaylistEdit()
        {
            if (!_playlistHistory.TryRedo(out var entry) || entry == null)
            {
                SetStatus("没有可重做的操作");
                return;
            }

            if (entry.Kind == PlaylistEditKind.Clear)
            {
                _scanner.ClearPending();
                ClearPlaylistFilter();
            }

            if (entry.Kind == PlaylistEditKind.Replace)
            {
                _scanner.ClearPending();
                ClearPlaylistFilter();
            }

            ApplyPlaylistEditState(
                entry.After,
                restoreSelection: entry.Kind != PlaylistEditKind.Clear);

            SetStatus(DescribeRedoStatus(entry) + "（不恢复播放）");
        }

        private static string DescribeUndo(PlaylistEditEntry entry)
        {
            var before = entry.Before.Items.Count;
            var after = entry.After.Items.Count;

            return entry.Kind switch
            {
                PlaylistEditKind.Add => $"撤销添加 {Math.Max(0, after - before)} 项",
                PlaylistEditKind.Removal => $"撤销移除 {Math.Max(0, before - after)} 项",
                PlaylistEditKind.Clear => $"撤销清空（恢复 {before} 项）",
                PlaylistEditKind.Move => "撤销移动",
                PlaylistEditKind.Sort => "撤销排序",
                PlaylistEditKind.Relocation => "撤销重新定位",
                PlaylistEditKind.Replace => $"撤销覆盖（恢复 {before} 项）",
                _ => "撤销上一步编辑"
            };
        }

        private static string DescribeRedo(PlaylistEditEntry entry)
        {
            var before = entry.Before.Items.Count;
            var after = entry.After.Items.Count;

            return entry.Kind switch
            {
                PlaylistEditKind.Add => $"重做添加 {Math.Max(0, after - before)} 项",
                PlaylistEditKind.Removal => $"重做移除 {Math.Max(0, before - after)} 项",
                PlaylistEditKind.Clear => $"重做清空（清掉 {before} 项）",
                PlaylistEditKind.Move => "重做移动",
                PlaylistEditKind.Sort => "重做排序",
                PlaylistEditKind.Relocation => "重做重新定位",
                PlaylistEditKind.Replace => $"重做覆盖（换成 {after} 项）",
                _ => "重做上一步编辑"
            };
        }

        private static string DescribeUndoStatus(PlaylistEditEntry entry)
        {
            var before = entry.Before.Items.Count;
            var after = entry.After.Items.Count;

            return entry.Kind switch
            {
                PlaylistEditKind.Add => $"已撤销添加：移除 {Math.Max(0, after - before)} 项",
                PlaylistEditKind.Removal => $"已撤销移除：恢复 {Math.Max(0, before - after)} 项",
                PlaylistEditKind.Clear => $"已撤销清空：恢复 {before} 项",
                PlaylistEditKind.Move => "已撤销移动",
                PlaylistEditKind.Sort => "已撤销排序",
                PlaylistEditKind.Relocation => "已撤销重新定位",
                PlaylistEditKind.Replace => $"已撤销覆盖：恢复 {before} 项",
                _ => "已撤销上一步编辑"
            };
        }

        private static string DescribeRedoStatus(PlaylistEditEntry entry)
        {
            var before = entry.Before.Items.Count;
            var after = entry.After.Items.Count;

            return entry.Kind switch
            {
                PlaylistEditKind.Add => $"已重做添加：加回 {Math.Max(0, after - before)} 项",
                PlaylistEditKind.Removal => $"已重做移除：移除 {Math.Max(0, before - after)} 项",
                PlaylistEditKind.Clear => $"已重做清空：清掉 {before} 项",
                PlaylistEditKind.Move => "已重做移动",
                PlaylistEditKind.Sort => "已重做排序",
                PlaylistEditKind.Relocation => "已重做重新定位",
                PlaylistEditKind.Replace => $"已重做覆盖：换成 {after} 项",
                _ => "已重做上一步编辑"
            };
        }

        /// <summary>
        /// 列表内容变化（1.35.0）：事务内不逐条记录；事务外只有“添加”自动记一步。
        /// <para>
        /// 同条数、又不是显式事务的变化（DVD 换 MRL 之类内部路径调整）不当作可撤销编辑，
        /// 沿用旧行为清空两栈，免得用户按 Ctrl+Z 撤出一堆看不懂的东西。
        /// </para>
        /// </summary>
        private void OnPlaylistContentChangedForUndo(object? sender, EventArgs e)
        {
            if (_suppressPlaylistHistory || _playlistEditDepth > 0) return;

            var after = CapturePlaylistEditState();

            if (_playlistEditBaseline == null)
            {
                _playlistEditBaseline = after;
                return;
            }

            var before = _playlistEditBaseline;

            if (after.Items.Count > before.Items.Count)
            {
                _playlistHistory.Record(PlaylistEditKind.Add, before, after);
            }
            else if (after.Items.Count < before.Items.Count)
            {
                _playlistHistory.Record(
                    after.Items.Count == 0 ? PlaylistEditKind.Clear : PlaylistEditKind.Removal,
                    before,
                    after);
            }
            else
            {
                _playlistHistory.Clear();
            }

            _playlistEditBaseline = after;
        }

        private void ClearPlaylist() => ClearPlaylist(confirm: true);

        /// <summary>
        /// 清空列表，并把“清空前”的整份内容记进编辑历史（1.35.0 最多 8 步）。
        /// <para>
        /// 确认框保留：撤销是确认误点之后的第二道安全网，不是取消确认。
        /// 清空后不恢复播放、不恢复选中；测试用 <paramref name="confirm"/> = false 跳过模态框。
        /// </para>
        /// </summary>
        private void ClearPlaylist(bool confirm)
        {
            if (_playlist.Count == 0) return;

            if (confirm)
            {
                var answer = MessageBox.Show(
                    this,
                    "确定要清空播放列表吗？当前正在播放的媒体也会停止。",
                    "清空播放列表",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (answer != DialogResult.Yes) return;
            }

            var count = _playlist.Count;

            BeginPlaylistEdit(PlaylistEditKind.Clear);

            var success = false;
            try
            {
                _engine.Stop();
                _scanner.ClearPending();
                _playlist.Clear();
                ClearPlaylistFilter();
                success = true;
            }
            finally
            {
                EndPlaylistEdit(success);
            }

            UpdateWindowTitle();
            UpdateTransportState();
            SetStatus($"播放列表已清空（Ctrl+Z 可撤销，恢复 {count} 项；最多保留 8 步）");
        }

        private void OnPlaylistDoubleClick(object? sender, EventArgs e)
        {
            // 双击哪一行就播哪一行：多选时不要因为"第一项"是别的行而播错。
            var focusedRow = listViewPlaylist.FocusedItem;
            var focused = focusedRow == null ? -1 : GetRowPlaylistIndex(focusedRow);
            if (focused < 0) focused = GetSelectedPlaylistIndices().FirstOrDefault(-1);
            if (focused < 0) return;

            PlayIndex(focused);
        }

        private void OnPlaylistKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.A)
            {
                SelectAllVisiblePlaylistRows();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && !e.Shift && e.KeyCode == Keys.Z)
            {
                UndoLastPlaylistEdit();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && !e.Shift && e.KeyCode == Keys.Y)
            {
                RedoPlaylistEdit();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Enter)
            {
                PlaySelectedItem();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Delete)
            {
                RemoveSelectedPlaylistItems();
                e.Handled = true;
            }
        }

        /// <summary>
        /// 全选**当前看得见的行**（1.31.0）。筛选状态下不把被筛掉的行偷偷带进来：
        /// 批量删除要删的永远是用户眼前这批。
        /// </summary>
        private void SelectAllVisiblePlaylistRows()
        {
            if (listViewPlaylist.Items.Count == 0) return;

            listViewPlaylist.BeginUpdate();

            try
            {
                listViewPlaylist.SelectedIndices.Clear();

                foreach (ListViewItem row in listViewPlaylist.Items)
                    row.Selected = true;
            }
            finally
            {
                listViewPlaylist.EndUpdate();
            }
        }

        private void OnPlaylistMouseUp(object? sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right) return;

            var row = listViewPlaylist.GetItemAt(e.X, e.Y);
            if (row == null) return;
            if (row.Selected) return;

            listViewPlaylist.SelectedIndices.Clear();
            row.Selected = true;
        }

        private void RevealSelectedInExplorer()
        {
            var selected = GetSelectedPlaylistIndices();
            if (selected.Count == 0) return;

            var path = _playlist.Items[selected[0]].FilePath;

            // 网络位置不在这里查存在性（离线时 File.Exists 会卡满超时）；
            // 交给资源管理器自己试，失败它会弹自己的提示。
            if (!MediaFormats.IsNetworkPath(path) && !File.Exists(path))
            {
                SetStatus("文件不存在：" + path);
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });

                // 资源管理器一次只能选中一个；多选时不要把"只定位了第一项"藏起来。
                if (selected.Count > 1)
                    SetStatus($"已在资源管理器中定位第一项（共选中 {selected.Count} 项，一次只能定位一项）");
            }
            catch (Exception ex)
            {
                ShowError("无法打开资源管理器", ex);
            }
        }

        /// <summary>把选中项的完整路径拼成多行文本（复制到剪贴板与测试共用）。</summary>
        private string BuildSelectedPathsText(IReadOnlyList<int> selected) =>
            string.Join(Environment.NewLine, selected.Select(i => _playlist.Items[i].FilePath));

        private void CopySelectedPaths()
        {
            var selected = GetSelectedPlaylistIndices();
            if (selected.Count == 0) return;

            var text = BuildSelectedPathsText(selected);

            try
            {
                Clipboard.SetText(text);
                SetStatus($"已复制 {selected.Count} 条路径到剪贴板");
            }
            catch (Exception ex)
            {
                ShowError("复制失败", ex);
            }
        }

        /// <summary>在视频画面上滚动滚轮即可调节音量。</summary>
        private void OnSurfaceMouseWheel(object? sender, MouseEventArgs e)
        {
            AdjustVolume(e.Delta > 0 ? 5 : -5);
        }

        // ---- 多选（1.31.0） ----------------------------------------------------

        /// <summary>
        /// 右键菜单按当前选中项数刷新：批量动作写明数量；上移 / 下移按"块能不能动"置灰。
        /// 挂在这个菜单的 <c>Opening</c> 上，不额外维护一张"选中数"状态。
        /// </summary>
        private void UpdatePlaylistSelectionMenu()
        {
            var selected = GetSelectedPlaylistIndices();
            var count = selected.Count;

            // 1.47.0：筛选内也能按可见坐标移动；只有"按列排序"时不可手工重排。
            var blockedBySort = _workspace.SortField != PlaylistSortField.AddedOrder;
            var visible = count > 0 ? GetVisiblePlaylistIndices() : new List<int>();
            var positions = GetSelectedPositionsInView(visible, selected);

            cmsRemove.Text = count > 1 ? $"从列表移除 {count} 项(&R)" : "从列表移除(&R)";
            cmsCopyPath.Text = count > 1 ? $"复制这 {count} 条的完整路径(&C)" : "复制完整路径(&C)";
            cmsPlayNext.Text = count > 1 ? $"下一首播放（选中 {count} 项）(&Q)" : "下一首播放(&Q)";
            cmsReveal.Text = count > 1 ? "在资源管理器中显示第一项(&S)" : "在资源管理器中显示(&S)";

            cmsMoveUp.Text = count > 1 ? $"上移 {count} 项(&U)" : "上移(&U)";
            cmsMoveDown.Text = count > 1 ? $"下移 {count} 项(&D)" : "下移(&D)";

            cmsMoveUp.Enabled = count > 0 && !blockedBySort
                && positions.Count > 0 && positions[0] > 0;
            cmsMoveDown.Enabled = count > 0 && !blockedBySort
                && positions.Count > 0 && positions[^1] < visible.Count - 1;

            if (_cmsUndo != null)
            {
                var entry = _playlistHistory.PeekUndo;
                var steps = _playlistHistory.UndoDepth > 1
                    ? $"（共 {_playlistHistory.UndoDepth} 步）"
                    : string.Empty;

                _cmsUndo.Enabled = entry != null;
                _cmsUndo.Text = entry == null
                    ? "撤销(&Z)"
                    : $"{DescribeUndo(entry)}{steps}(&Z)";
            }

            if (_cmsRedo != null)
            {
                var entry = _playlistHistory.PeekRedo;

                _cmsRedo.Enabled = entry != null;
                _cmsRedo.Text = entry == null
                    ? "重做(&Y)"
                    : $"{DescribeRedo(entry)}(&Y)";
            }
        }

        internal IReadOnlyList<int> SelectedPlaylistIndicesForTest => GetSelectedPlaylistIndices();

        internal string SelectedPathsTextForTest() => BuildSelectedPathsText(GetSelectedPlaylistIndices());

        internal void UpdatePlaylistSelectionMenuForTest() => UpdatePlaylistSelectionMenu();

        internal bool CanUndoPlaylistEditForTest => _playlistHistory.CanUndo;

        internal bool CanRedoPlaylistEditForTest => _playlistHistory.CanRedo;

        internal int PlaylistUndoDepthForTest => _playlistHistory.UndoDepth;

        internal int PlaylistRedoDepthForTest => _playlistHistory.RedoDepth;

        internal PlaylistSortField PlaylistSortFieldForTest => _workspace.SortField;

        internal bool PlaylistSortDescendingForTest => _workspace.SortDescending;

        internal void ClearPlaylistForTest() => ClearPlaylist(confirm: false);

        internal void MovePlaylistSelectionForTest(int delta) => MoveSelected(delta);

        /// <summary>
        /// 测试用：走真实键盘处理函数，验 Ctrl+A / Delete 这些分支，而不是另写一份逻辑。
        /// </summary>
        internal void HandlePlaylistKeyForTest(Keys keyCode, bool control, bool shift = false)
        {
            var data = keyCode | (control ? Keys.Control : Keys.None) | (shift ? Keys.Shift : Keys.None);
            OnPlaylistKeyDown(listViewPlaylist, new KeyEventArgs(data));
        }

        // =====================================================================
        // 找出重复项（1.7.0 F4）
        // =====================================================================

        private ToolStripMenuItem? _cmsFindDuplicates;

        private ToolStripMenuItem? _cmsRemoveDuplicates;

        /// <summary>测试用：右键菜单里那一项（没加就返回 <c>null</c>）。</summary>
        internal ToolStripMenuItem? MenuFindDuplicates => _cmsFindDuplicates;

        /// <summary>测试用：右键菜单里的「移除重复项」。</summary>
        internal ToolStripMenuItem? MenuRemoveDuplicates => _cmsRemoveDuplicates;

        /// <summary>
        /// 在右键菜单里加「找出重复项」。
        /// <para>
        /// **不改 Designer 生成的代码**：运行时插在「从列表移除」后面。顺序与 cmsRemove 绑着，
        /// 找不到它（理论上不会）就追加到末尾。
        /// </para>
        /// </summary>
        private void ConfigureFindDuplicatesMenu()
        {
            if (_cmsFindDuplicates != null) return;

            _cmsFindDuplicates = new ToolStripMenuItem("找出重复项(&D)")
            {
                Name = "cmsFindDuplicates",
                ToolTipText = "按完整路径找出重复项：只选中，不自动删"
            };

            _cmsFindDuplicates.Click += (s, e) => FindDuplicateItems();

            var index = contextMenuPlaylist.Items.IndexOf(cmsRemove);

            if (index < 0) contextMenuPlaylist.Items.Add(_cmsFindDuplicates);
            else contextMenuPlaylist.Items.Insert(index + 1, _cmsFindDuplicates);

            _cmsRemoveDuplicates = new ToolStripMenuItem("移除重复项（保留第一项）")
            {
                Name = "cmsRemoveDuplicates",
                ToolTipText = "把同一个目标的后续重复项移除；留第一次出现的那一项，Ctrl+Z 可撤销"
            };

            _cmsRemoveDuplicates.Click += (s, e) => RemoveDuplicateItems();
            contextMenuPlaylist.Items.Insert(
                contextMenuPlaylist.Items.IndexOf(_cmsFindDuplicates) + 1, _cmsRemoveDuplicates);
        }

        /// <summary>
        /// 在右键菜单里加「撤销 / 重做」（1.32.0 撤销；1.34.0 多级 + 重做；
        /// 1.35.0 覆盖添加 / 移除 / 清空 / 移动 / 排序）。
        /// 与「找出重复项」同一做法：运行时插在「从列表移除」后面，不改 Designer 生成的代码。
        /// </summary>
        private void ConfigurePlaylistUndoMenu()
        {
            if (_cmsUndo != null) return;

            _cmsUndo = new ToolStripMenuItem("撤销(&Z)")
            {
                Name = "cmsUndo",
                ShortcutKeyDisplayString = "Ctrl+Z",
                ToolTipText = "撤销最近一次添加 / 移除 / 清空 / 移动 / 排序 / 重新定位 / 覆盖（最多 8 步，不恢复播放）"
            };

            _cmsUndo.Click += (s, e) => UndoLastPlaylistEdit();

            _cmsRedo = new ToolStripMenuItem("重做(&Y)")
            {
                Name = "cmsRedo",
                ShortcutKeyDisplayString = "Ctrl+Y",
                ToolTipText = "重做刚刚撤销的编辑（不恢复播放）"
            };

            _cmsRedo.Click += (s, e) => RedoPlaylistEdit();

            var index = contextMenuPlaylist.Items.IndexOf(cmsRemove);

            if (index < 0)
            {
                contextMenuPlaylist.Items.Add(_cmsUndo);
                contextMenuPlaylist.Items.Add(_cmsRedo);
            }
            else
            {
                contextMenuPlaylist.Items.Insert(index + 1, _cmsUndo);
                contextMenuPlaylist.Items.Insert(index + 2, _cmsRedo);
            }
        }

        /// <summary>
        /// 找出重复项：每个文件**第一次出现的那一项保留**，其余重复项只**选中**（不删）。
        /// <para>
        /// 筛选状态下与拖动同口径：界面行与模型索引不连续，选错了更难解释，先请用户清掉筛选。
        /// </para>
        /// </summary>
        private void FindDuplicateItems()
        {
            if (_playlist.Count == 0)
            {
                SetStatus("播放列表是空的，没有重复项");
                return;
            }

            if (_workspace.Filter.Length > 0)
            {
                SetStatus("筛选状态下不找重复项，请先清空搜索框");
                return;
            }

            var duplicates = PlaylistDuplicates.FindDuplicates(_playlist.GetPaths());

            if (duplicates.Count == 0)
            {
                listViewPlaylist.SelectedIndices.Clear();
                SetStatus("没有重复项");
                return;
            }

            listViewPlaylist.BeginUpdate();

            try
            {
                listViewPlaylist.SelectedIndices.Clear();

                var missing = 0;

                foreach (var index in duplicates)
                {
                    var row = FindRow(index);

                    if (row == null)
                    {
                        missing++;
                        continue;
                    }

                    row.Selected = true;
                }

                SetStatus($"找到 {duplicates.Count} 项重复，已选中"
                          + (missing > 0 ? $"（{missing} 项被筛选挡住）" : string.Empty)
                          + "；要删按 Delete（不会自动删）");
            }
            finally
            {
                listViewPlaylist.EndUpdate();
            }
        }

        /// <summary>
        /// 一键移除重复项（1.44.0）：保留每个目标第一次出现的那一项，其余作为一步「移除」记进
        /// 撤销栈。当前项若正好是被删的重复项，改指向保留的第一项，**不停止正在播放的那一首**
        /// （同一个路径还在列表里，停掉它只会让人以为去重把歌搞没了）。
        /// </summary>
        private void RemoveDuplicateItems()
        {
            if (_playlist.Count == 0)
            {
                SetStatus("播放列表是空的，没有重复项");
                return;
            }

            if (_workspace.Filter.Length > 0)
            {
                SetStatus("筛选状态下不移除重复项，请先清空搜索框");
                return;
            }

            var duplicates = PlaylistDuplicates.FindDuplicates(_playlist.GetPaths());

            if (duplicates.Count == 0)
            {
                SetStatus("没有重复项");
                return;
            }

            var currentIndex = _playlist.CurrentIndex;
            var currentPath = currentIndex >= 0 && currentIndex < _playlist.Count
                ? _playlist.Items[currentIndex].FilePath
                : null;
            var currentRemoved = currentIndex >= 0 && duplicates.Contains(currentIndex);

            BeginPlaylistEdit(PlaylistEditKind.Removal);

            var success = false;
            try
            {
                // 先清选中：RemoveMany 会整体重建，旧索引会把别人的行选上。
                listViewPlaylist.SelectedIndices.Clear();
                _playlist.RemoveMany(duplicates);

                if (currentRemoved && !string.IsNullOrWhiteSpace(currentPath))
                {
                    var key = LookupKey.Normalize(currentPath);
                    var kept = -1;

                    for (var i = 0; i < _playlist.Count; i++)
                    {
                        if (string.Equals(
                                LookupKey.Normalize(_playlist.Items[i].FilePath),
                                key,
                                StringComparison.Ordinal))
                        {
                            kept = i;
                            break;
                        }
                    }

                    if (kept >= 0) _playlist.SetCurrent(kept);
                }

                success = true;
            }
            finally
            {
                EndPlaylistEdit(success);
            }

            SetStatus($"已移除 {duplicates.Count} 项重复（保留每个目标第一次出现；Ctrl+Z 可撤销）");
            UpdateWindowTitle();
        }
    }
}

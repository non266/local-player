using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using 播放器.Core;
using 播放器.Ui;

namespace 播放器
{
    /// <summary>启动与设置：接线、把设置铺到界面上、窗口位置恢复、命令行文件与会话恢复。</summary>
    public partial class MainForm : Form
    {
        // =====================================================================
        // 初始化
        // =====================================================================
        private void ConfigureToolStrips()
        {
            // 图标不在这里设置：它依赖主题（深色主题要用浅色线条），由 ApplyTheme -> ApplyIcons 负责。

            // 播放列表工具条用文字按钮，含义比图标更直观。
            foreach (var button in new[] { tspAdd, tspRemove, tspClear, tspUp, tspDown })
                button.DisplayStyle = ToolStripItemDisplayStyle.Text;

            tspAdd.Text = "添加";
            tspRemove.Text = "移除";
            tspClear.Text = "清空";
            tspUp.Text = "上移";
            tspDown.Text = "下移";

            // 画面比例菜单项用 Tag 承载实际传给 VLC 的字符串。
            menuAspectDefault.Tag = string.Empty;
            menuAspect169.Tag = "16:9";
            menuAspect43.Tag = "4:3";
            menuAspect185.Tag = "1.85:1";
            menuAspect235.Tag = "2.35:1";
            menuAspectOriginal.Tag = "1:1";
        }

        private void WireEvents()
        {
            // 1.29.0：快捷键覆盖必须赶在菜单绑定之前套上——菜单上的键串、工具栏提示、
            // 快捷键映射都从目录现取，晚了就会先按默认键显示一遍（改过的键看起来没生效）。
            ApplyShortcutOverrides();

            // 歌词偏移那几份菜单的键串也来自目录；它们没走 CommandBinding（置灰规则不同）。
            RefreshLyricsOffsetMenu();

            // 菜单 / 工具栏里"命令"那一类先统一接到命令层（文件、播放、字幕、视图、工具栏）。
            // 主题 / 倍速 / 画面比例 / 循环模式这些单选设置仍由下面各自的处理器管。
            ConfigureCommandBindings();

            // ---- 文件菜单 ----
            menuFileExit.Click += (s, e) => Close();

            // 1.11.0 F13：「打开光盘」的子菜单在每次下拉时按本机光驱重建
            ConfigureDiscMenu();

            // 1.16.0：「播放 → 光盘」（标题 / 回到菜单 / 直接播放主标题），没有光盘时整项隐藏
            ConfigureDiscPlaybackMenu();

            // ---- 播放菜单 ----
            menuRateHalf.Click += (s, e) => SetRate(0.5f);
            menuRate075.Click += (s, e) => SetRate(0.75f);
            menuRateNormal.Click += (s, e) => SetRate(1.0f);
            menuRate125.Click += (s, e) => SetRate(1.25f);
            menuRate150.Click += (s, e) => SetRate(1.5f);
            menuRate200.Click += (s, e) => SetRate(2.0f);
            menuRepeatNone.Click += (s, e) => SetRepeatMode(RepeatMode.None);
            menuRepeatOne.Click += (s, e) => SetRepeatMode(RepeatMode.One);
            menuRepeatAll.Click += (s, e) => SetRepeatMode(RepeatMode.All);
            // ⚠ CheckOnClick 必须在这里补上：设计器里那一项**没有** CheckOnClick，也没有 Click 处理器，
            // 于是"点一下随机播放"什么都不会发生（勾不上、设置也不变）——1.5.0 写洗牌袋时，
            // 冒烟里"点一下它应该打开"的断言当场把它抓了出来。
            menuShuffle.CheckOnClick = true;
            menuShuffle.CheckedChanged += OnShuffleChanged;

            // ---- 播放记忆与系统集成 ----
            menuResumePlayback.CheckedChanged += OnResumePlaybackChanged;
            menuRestorePlaylist.CheckedChanged += OnRestoreLastPlaylistChanged;
            menuGlobalMediaKeys.CheckedChanged += OnGlobalMediaKeysChanged;
            menuClearResume.Click += (s, e) => ClearAllResumePositions();
            menuFileRecent.DropDownOpening += (s, e) => RebuildRecentMenu();

            // 1.23.0：文件 → 最近地址（串流地址，落盘加密、菜单只显示脱敏短标签）
            ConfigureRecentStreamsMenu();

            // 1.41.0：文件 → 从 Meting 获取在线音乐（单曲 / 歌单 → 播放列表）
            ConfigureMetingMenu();

            // ---- 字幕菜单 ----
            menuSubtitle.DropDownOpening += (s, e) => UpdateSubtitleToggleText();

            // 1.23.0：字幕外观（内置参数只有建内核时能设，保存后下次启动生效）
            ConfigureSubtitleAppearanceMenu();

            // ---- 视图菜单 ----
            menuViewPlaylist.CheckedChanged += OnShowPlaylistChanged;
            menuThemeAuto.Click += (s, e) => ApplyTheme(ThemeId.Auto);
            menuThemeLight.Click += (s, e) => ApplyTheme(ThemeId.Light);
            menuThemeDark.Click += (s, e) => ApplyTheme(ThemeId.Dark);
            menuThemeOled.Click += (s, e) => ApplyTheme(ThemeId.Oled);
            menuThemeVlc.Click += (s, e) => ApplyTheme(ThemeId.Vlc);
            menuAspectDefault.Click += (s, e) => SetAspectRatio(menuAspectDefault);
            menuAspect169.Click += (s, e) => SetAspectRatio(menuAspect169);
            menuAspect43.Click += (s, e) => SetAspectRatio(menuAspect43);
            menuAspect185.Click += (s, e) => SetAspectRatio(menuAspect185);
            menuAspect235.Click += (s, e) => SetAspectRatio(menuAspect235);
            menuAspectOriginal.Click += (s, e) => SetAspectRatio(menuAspectOriginal);
            menuViewTopMost.CheckedChanged += OnTopMostChanged;

            // ---- 帮助菜单 ----
            menuHelpShortcuts.Click += (s, e) => ShowShortcuts();
            menuHelpShortcutSettings.Click += (s, e) => ShowShortcutSettings();
            menuAbout.Click += (s, e) => ShowAbout();

            // 1.34.0：手动检查更新（不自动下载 / 安装，启动不联网）
            ConfigureUpdateMenu();

            // ---- 工具栏 ----
            // 工具栏的按钮已经在 ConfigureCommandBindings 里接到命令层；
            // 这里只剩"不是命令"的那几个（打开光盘等由各自的下拉 / 对话框管）。

            // ---- 进度与音量 ----
            // 只有左键才算"用户在拖动进度条"：右键点一下不该让界面计时器停摆、更不该顺手 seek 一次。
            trackSeek.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) _userSeeking = true;
            };
            trackSeek.MouseUp += OnSeekMouseUp;
            trackSeek.Scroll += OnSeekScroll;
            trackVolume.Scroll += OnVolumeScroll;

            // ---- 播放列表 ----
            listViewPlaylist.DoubleClick += OnPlaylistDoubleClick;
            listViewPlaylist.KeyDown += OnPlaylistKeyDown;
            listViewPlaylist.MouseUp += OnPlaylistMouseUp;
            listViewPlaylist.ColumnClick += OnPlaylistColumnClick;

            // 1.7.0 F4：「找出重复项」是运行时插进右键菜单的（不改 Designer）
            ConfigureFindDuplicatesMenu();

            // 1.44.0：重新定位丢失的媒体。菜单项插在「移除重复项」之后。
            ConfigureRelocateMediaMenu();

            // 1.32.0 / 1.33.0：撤销移除 / 清空也是运行时插进右键菜单的。
            ConfigurePlaylistUndoMenu();

            // 1.31.0：右键菜单按选中项数刷新批量文本 / 上移下移可用性。
            contextMenuPlaylist.Opening += (s, e) => UpdatePlaylistSelectionMenu();

            // 列宽随面板宽度自适应（侧栏显示时这块面板会窄很多）
            listViewPlaylist.Resize += (s, e) => AdjustPlaylistColumns();

            // 拖动列表项换位
            listViewPlaylist.ItemDrag += OnPlaylistItemDrag;
            listViewPlaylist.DragOver += OnPlaylistDragOver;
            listViewPlaylist.DragDrop += OnPlaylistReorderDrop;

            // 搜索
            txtPlaylistSearch.TextChanged += (s, e) => ApplyPlaylistFilter(txtPlaylistSearch.Text);
            txtPlaylistSearch.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Escape) return;
                ClearPlaylistFilter();
                e.Handled = true;
                e.SuppressKeyPress = true;
            };

            // 排序
            cmsSortName.Click += (s, e) => ToggleSort(PlaylistSortField.Name);
            cmsSortPath.Click += (s, e) => ToggleSort(PlaylistSortField.Path);
            cmsSortDuration.Click += (s, e) => ToggleSort(PlaylistSortField.Duration);
            cmsSortOriginal.Click += (s, e) => ApplySort(PlaylistSortField.AddedOrder, false);

            tspAdd.Click += (s, e) => OpenFilesDialog();
            tspRemove.Click += (s, e) => RemoveSelectedPlaylistItems();
            tspClear.Click += (s, e) => ClearPlaylist();
            tspUp.Click += (s, e) => MoveSelected(-1);
            tspDown.Click += (s, e) => MoveSelected(1);

            cmsPlay.Click += (s, e) => PlaySelectedItem();
            cmsPlayNext.Click += (s, e) => QueueSelectedForNext();
            cmsClearQueue.Click += (s, e) => ClearPlayNextQueue();
            cmsRemove.Click += (s, e) => RemoveSelectedPlaylistItems();
            cmsMoveUp.Click += (s, e) => MoveSelected(-1);
            cmsMoveDown.Click += (s, e) => MoveSelected(1);
            cmsReveal.Click += (s, e) => RevealSelectedInExplorer();
            cmsCopyPath.Click += (s, e) => CopySelectedPaths();
            cmsClear.Click += (s, e) => ClearPlaylist();

            // ---- 拖放 ----
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
            foreach (Control target in new Control[] { listViewPlaylist, videoView, lblPlaceholder })
            {
                target.AllowDrop = true;
                target.DragEnter += OnDragEnter;
                target.DragDrop += OnDragDrop;
            }

            // ---- 视频区交互 ----
            // 双击进 / 退全屏不挂在这里：视频区域是 libvlc 的子窗口，WinForms 收不到那一下，
            // 改成 MainForm.VideoMenu.cs 里轮询键状态（那里也管画面右键菜单）。
            lblPlaceholder.DoubleClick += (s, e) => OpenFilesDialog();
            videoView.MouseWheel += OnSurfaceMouseWheel;
            lblPlaceholder.MouseWheel += OnSurfaceMouseWheel;
            pnlTransport.MouseWheel += OnSurfaceMouseWheel;

            // 画面右键菜单：全屏时菜单栏收起来了，这里要能选字幕 / 音轨
            ConfigureVideoMenu();

            // ---- 引擎与模型 ----
            _engine.StateChanged += OnEngineStateChanged;
            _engine.PlaybackEnded += OnEnginePlaybackEnded;
            _engine.ErrorOccurred += OnEngineError;
            _engine.TracksChanged += OnEngineTracksChanged;
            _playlist.Changed += OnPlaylistModelChanged;

            // 1.33.0：列表内容再变一次（添加 / 排序 / 载入 / 移动 / 清空）就让撤销快照作废。
            // `AddRange` 现在也走 `ContentChanged`，不再需要按条数补一道 `Changed` 兜底。
            _playlist.ContentChanged += OnPlaylistContentChangedForUndo;

            // 吸附在主窗口边上的悬浮窗要跟着主窗口一起走。
            // Move 与 Resize 都接：缩放主窗口时贴在外侧的窗口也得跟着让位。
            Move += (s, e) => LayoutAttachedWindows();
            Resize += (s, e) => LayoutAttachedWindows();

            FormClosing += OnFormClosingInternal;
            FormClosed += OnFormClosedInternal;
        }

        /// <summary>
        /// 把设置摆到界面上。
        /// <para>
        /// <paramref name="resetTrackPanel"/> 为 false 时<b>不动</b>侧栏里当前曲目的内容：
        /// 启动时（还没有曲目）要清成空状态，而运行中载入一份设置方案时不能这么干——
        /// 那会把正在听的那首歌的歌词 / 封面抹掉。
        /// </para>
        /// </summary>
        private void ApplySettings(bool resetTrackPanel = true)
        {
            _suspendUiEvents = true;
            try
            {
                trackVolume.Value = Math.Clamp(_settings.Volume, trackVolume.Minimum, trackVolume.Maximum);
                lblVolumeValue.Text = trackVolume.Value + "%";
                _engine.Volume = trackVolume.Value;
                _engine.Muted = _settings.Muted;
                _engine.Rate = _settings.Rate <= 0 ? 1.0f : _settings.Rate;

                menuShuffle.Checked = _settings.Shuffle;
                menuViewTopMost.Checked = _settings.AlwaysOnTop;
                TopMost = _settings.AlwaysOnTop;

                menuViewPlaylist.Checked = _settings.ShowPlaylist;
                splitMain.Panel2Collapsed = !_settings.ShowPlaylist;

                // 侧栏（歌词 / 封面 / 媒体信息 / 视频）；分离状态在窗口显示之后才恢复
                sidebarPanel.ActiveTab = _settings.SidebarPage;
                ApplySidebarVisibility(_settings.ShowSidebar);

                // 歌词字体要在侧栏显示之前装上，免得先按默认字体排一遍版再重排
                ApplyLyricsFont();

                if (_menuMinimizeToTray != null) _menuMinimizeToTray.Checked = _settings.MinimizeToTray;

                ApplyEqualizer();
                RestoreAudioDevice();

                // 还没有媒体，逐帧与延迟按钮先禁用
                sidebarPanel.VideoTools.SetPlaybackAvailable(false);

                // 「画面旋转」整组也先禁用（没有画面时旋转是空操作）
                RefreshRotationMenu();

                menuResumePlayback.Checked = _settings.ResumePlayback;
                menuRestorePlaylist.Checked = _settings.RestoreLastPlaylist;
                menuGlobalMediaKeys.Checked = _settings.GlobalMediaKeys;

                // 音量均衡是媒体级选项：这里只把开关与引擎的取值对上，
                // 真正生效要等下次创建媒体（_suspendUiEvents 也在替我们挡住重载）。
                if (_menuNormalizeVolume != null) _menuNormalizeVolume.Checked = _settings.NormalizeVolume;
                _engine.NormalizeVolume = _settings.NormalizeVolume;

                // 「当前歌单」要在恢复播放列表之前就位：标题里的前缀、覆盖保存入口都靠它
                ApplyPlaylistLibrarySettings();

                // 日志落盘开关来自设置（Program 启动时先按默认开着，这里按用户的选择纠正）
                AppLog.SetFileOutput(_settings.DiagnosticLog);

                // 1.20.0：崩溃转储跟诊断日志同一个开关——要「查得下去」才留证据，
                // 不留的话连 HKCU 下那个键都不写（不做"偷偷注册"的事）。
                CrashDump.Sync(_settings.DiagnosticLog, CrashDump.ProductExeName);

                if (_menuLogEnabled != null) _menuLogEnabled.Checked = _settings.DiagnosticLog;

                ApplyRepeatModeToMenu(_settings.RepeatMode);
                ApplyRateToMenu(_engine.Rate);
                ApplyAspectMenu(_settings.AspectRatio);
                if (!string.IsNullOrWhiteSpace(_settings.AspectRatio))
                    _engine.AspectRatio = _settings.AspectRatio;
                // 窗口位置与分隔条依赖最终布局，统一放到 OnLoad 处理。
            }
            finally
            {
                _suspendUiEvents = false;
            }

            UpdateVolumeLabel();
            RebuildTrackMenus();
            ApplySortMenu();
            RebuildRecentMenu();

            // 没开始播放之前，侧栏展示空状态而不是残留上一次的内容。
            if (resetTrackPanel) LoadTrackMetadata(null);

            // 恢复上次的排序（要在播放列表载入之前设好）。
            _workspace.SyncSortFromSettings();
            ApplySortMenu();

            // 设置方案里可能带着另一种窗口模式：界面已经在了就当场换过去
            // （构造期间窗体还没显示，形态交给 OnLoad 的 PrepareInitialWindowShape）
            if (IsHandleCreated && Visible) SyncWindowShape(_track.Path, force: true);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            // 系统媒体控件要有窗口句柄才建得起来（OnLoad 时一定有了）。
            // 拿不到就安静降级：记一条日志，界面上什么都不说。
            if (_smtc == null)
            {
                _smtc = SmtcSession.TryCreate(Handle, out var smtcNote);

                if (_smtc == null && !string.IsNullOrEmpty(smtcNote))
                    AppLog.Info("没接上系统媒体控件：" + smtcNote);

                // 启动那一首的元数据是在构造函数里推的（那时还没有会话），这里补一次
                if (_smtc != null)
                {
                    _smtc.ButtonPressed += OnSystemMediaButtonPressed;
                    SyncSystemMediaControls();
                }
            }

            // 形态要在恢复位置之前定下来：它决定用哪一套几何（WindowX… 还是 AudioWindowX…）
            PrepareInitialWindowShape();

            // 此时控件尺寸（含 DPI 缩放）已经确定，再做依赖布局的恢复（音频 / 视频各用各的几何）。
            _surfaces.RestorePlacement();
            ClampToWorkingArea();
            ApplyPlaylistVisibility(_settings.ShowPlaylist);

            // 侧栏宽度同样要等布局定下来再摆（ApplyPlaylistVisibility 里已经算过一次，
            // 这里再走一遍是因为侧栏的显示状态可能刚被改变）
            ApplySidebarVisibility(_settings.ShowSidebar);

            // 列宽最后算一次：此时播放列表面板的真实宽度才确定
            AdjustPlaylistColumns();

            // 恢复"分离出去"的窗口。放在 OnLoad 而不是 OnShown，
            // 是为了在窗口可见之前就把控件搬走，避免闪一下停靠布局。
            RestoreFloatingWindows();

            // 形态最后摆一次：音频窗口要把工具栏收起来、两栏折叠、卡片盖到画面上
            // （OnLoad 上面那几步会按设置重新展开两栏，必须在它们之后）
            ApplyWindowShapeLayout();

            // 桌面歌词是独立的置顶窗口，和主窗口的布局无关，放这里恢复即可。
            RestoreDesktopLyrics();

            // 界面上来了再核对"上次那些文件还在不在"：网络盘离线时它会卡在 SMB 超时上，
            // 但那不该挡着窗口出来（见 RestoreSession 的说明）。
            CheckRestoredFilesInBackground(_restoredSessionFiles);

            // 1.20.0：上次要是没正常退出，就在这里说一句（只报一次，见 CrashDump）。
            // 放在最后：前面的启动步骤可能会改状态栏，这一句不该被它们盖掉。
            AnnouncePendingCrash();
        }

        /// <summary>
        /// 把"上次没有正常退出"摆到状态栏上。
        /// <para>为什么不弹对话框：它多半发生在用户只想听歌的时候，弹窗只会添堵；
        /// 但也不能不说——静默死过一次和从没死过，对排查来说是两件完全不同的事。</para>
        /// </summary>
        private void AnnouncePendingCrash()
        {
            var notice = CrashDump.PendingCrashNotice();

            if (notice == null) return;

            AppLog.Warn(notice);
            SetStatus(notice);
        }

        /// <summary>
        /// 把初始窗口限制在当前屏幕工作区内，避免在高 DPI 或小屏笔记本上超出屏幕。
        /// </summary>
        private void ClampToWorkingArea()
        {
            if (WindowState != FormWindowState.Normal) return;

            var area = Screen.FromControl(this).WorkingArea;
            var bounds = Bounds;

            var width = Math.Min(bounds.Width, area.Width);
            var height = Math.Min(bounds.Height, area.Height);
            if (width == bounds.Width && height == bounds.Height) return;

            Bounds = new Rectangle(
                area.X + Math.Max(0, (area.Width - width) / 2),
                area.Y + Math.Max(0, (area.Height - height) / 2),
                width,
                height);
        }

        /// <summary>
        /// 恢复上次退出时的播放列表。
        /// <para>
        /// <b>要不要恢复由设置决定</b>：<c>RestoreLastPlaylist</c> 默认关，
        /// 关掉时构造函数已经用 <see cref="AppSettings.ForgetSession"/> 把
        /// <c>LastPlaylist</c> 清空了，这里自然什么都不做——所以这个开关没有第二处判断。
        /// </para>
        /// <para>
        /// <b>这里一次磁盘都不查</b>：以前对每个路径调 <c>MediaFormats.IsOpenable</c>（同步
        /// <c>File.Exists</c>），而上次若是从已经离线的网络共享 / NAS 播的，每个路径都要等一次
        /// SMB 超时（几十秒一个），表现就是"双击之后半天不出窗口"，而且那些条目还会被静默丢掉。
        /// 现在先把列表<b>原样</b>恢复出来（窗口立刻出来），再由
        /// <see cref="CheckRestoredFilesInBackground"/> 在后台核对，把打不开的标出来。
        /// </para>
        /// </summary>
        private void RestoreSession()
        {
            var files = _settings.LastPlaylist
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .ToList();

            if (files.Count == 0) return;

            _restoredSessionFiles = files;

            _playlist.AddRange(files);

            // 恢复上次的排序（此时时长还没扫描出来，按时长排会在扫描过程中逐步稳定下来）。
            if (_settings.SortField != PlaylistSortField.AddedOrder)
                _playlist.Sort(_settings.SortField, _settings.SortDescending);

            _scanner.Enqueue(files);

            if (_settings.LastPlaylistIndex >= 0 && _settings.LastPlaylistIndex < _playlist.Count)
                _playlist.SetCurrent(_settings.LastPlaylistIndex);
        }

        /// <summary>
        /// 后台核对"上次的播放列表"里那些文件现在还在不在。
        /// <para>
        /// 只做两件事：把打不开的条目<b>标出来</b>（和点了播放才发现时的标记完全一样），
        /// 并在状态栏说一句总数。<b>不会移除条目</b>——网络盘只是暂时离线时，
        /// 用户下次把盘挂上还能直接播；悄悄删掉才是真的丢东西。
        /// </para>
        /// <para>
        /// 网络串流不查（它本来就没有"文件在不在"这回事）。
        /// </para>
        /// </summary>
        private void CheckRestoredFilesInBackground(
            IReadOnlyList<string> files, string contextLabel = "上次的列表")
        {
            var candidates = files.Where(path => !MediaFormats.IsLocationUri(path)).ToList();

            if (candidates.Count == 0) return;

            Task.Run(() =>
            {
                var missing = new List<string>();

                foreach (var path in candidates)
                {
                    try
                    {
                        if (!File.Exists(path)) missing.Add(path);
                    }
                    catch (Exception ex)
                    {
                        // 路径畸形之类：按"打不开"处理，但把原因记进日志
                        missing.Add(path);
                        AppLog.Swallowed("核对这条路径时出错，按打不开处理：" + path, ex);
                    }
                }

                if (missing.Count == 0) return;

                // 回到 UI 线程改列表与状态栏（这一步可能在窗口已经关掉之后才跑完）
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;

                    BeginInvoke(new Action(() => MarkMissingRestoredFiles(missing, contextLabel)));
                }
                catch (Exception ex)
                {
                    AppLog.Swallowed("窗口已经关了，这次核对结果就不标了。", ex);
                }
            });
        }

        /// <summary>把"现在打不开"的那几条在列表里标出来，并说一句总数。</summary>
        private void MarkMissingRestoredFiles(IReadOnlyList<string> missing, string contextLabel)
        {
            if (IsDisposed) return;

            var set = new HashSet<string>(missing, StringComparer.OrdinalIgnoreCase);
            var marked = 0;

            foreach (var item in _playlist.Items)
            {
                if (!set.Contains(item.FilePath)) continue;
                if (item.HasError && item.ErrorMessage == PlaybackCoordinator.MissingFileMessage) continue;

                item.HasError = true;
                item.ErrorMessage = PlaybackCoordinator.MissingFileMessage;
                marked++;
            }

            if (marked == 0) return;

            RefreshPlaylistView();

            SetStatus($"{contextLabel}里有 {marked} 项现在打不开（网络盘离线或文件被移走），已经在列表里标出来了");
            AppLog.Info($"{contextLabel}核对：{marked} 项打不开，已标记（共核对 {set.Count} 条路径）");
        }

        private void HandleStartupFiles()
        {
            var files = _startupArgs
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .Select(a => a.Trim('"'))
                .Where(a => !a.StartsWith("-", StringComparison.Ordinal))
                .ToList();

            if (files.Count == 0) return;

            AddPathsWithFolders(files, AddPlayback.Always);
        }
    }
}

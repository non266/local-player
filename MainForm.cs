using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using 播放器.Core;
using 播放器.Ui;

namespace 播放器
{
    /// <summary>
    /// 主窗口：经典 WinForms 布局（菜单 + 工具栏 + 视频区 + 播放列表 + 状态栏）。
    /// <para>播放控制集中在 <see cref="PlayerEngine"/>，播放列表模型在 <see cref="Playlist"/>，
    /// 本类负责把两者接到界面上。</para>
    /// <para>
    /// 这个类按职责拆在多个文件里（<c>MainForm.*.cs</c>）：启动与设置、播放控制、字幕与轨道、
    /// 文件与截图、窗口形态、界面计时、引擎事件、系统集成、快捷键、外壳（状态栏 / 帮助 / 退出）。
    /// 这份只管字段与构造。
    /// </para>
    /// </summary>
    public partial class MainForm : Form
    {
        private const int SeekBarResolution = 1000;

        private const long SeekStepMilliseconds = 5000;

        private const int DefaultPlaylistPanelWidth = 320;

        /// <summary>任务栏缩略图按钮的图标尺寸。取大一点，高 DPI 下缩放更清晰。</summary>
        private const int TaskbarIconSize = 32;

        private readonly string[] _startupArgs;

        /// <summary>上次退出时的播放列表（原样恢复出来的那份，交给后台核对可用性）。</summary>
        private IReadOnlyList<string> _restoredSessionFiles = Array.Empty<string>();

        /// <summary>
        /// 当前这套设置。
        /// <para>
        /// <b>不是 readonly</b>：载入设置方案时要整份换成"当前设置 + 方案里选中的那几组"
        /// 合并出来的新对象（见 <c>MainForm.SettingsProfiles.cs</c>）。
        /// 全工程只有这一个地方持有设置对象——别的类都只读它的字段值，所以换掉它不会留下旧引用。
        /// </para>
        /// </summary>
        private AppSettings _settings;

        /// <summary>
        /// 只读入口，给冒烟测试用（主工程里有 <c>InternalsVisibleTo("SmokeTest")</c>）。
        /// <para>
        /// 测试要摆各种设置场景（开 / 关在线获取、换服务地址、损坏的 JSON……），
        /// 以前靠反射挖 <c>_settings</c>。现在是同一个对象，只是不用再挖。
        /// </para>
        /// </summary>
        internal AppSettings Settings => _settings;

        /// <summary>
        /// 只读入口：引擎（给冒烟测试读"现在到底在播哪儿"，例如拖动进度条时不许被 seek）。
        /// </summary>
        internal PlayerEngine Engine => _engine;

        private readonly PlayerEngine _engine;

        /// <summary>
        /// 播放列表这块数据的唯一主人：列表模型、插播队列、排序方式、筛选词（见 <see cref="PlaylistWorkspace"/>）。
        /// </summary>
        private readonly PlaylistWorkspace _workspace;

        /// <summary>只读的列表模型（由工作区持有；界面各处照旧用这个名字读）。</summary>
        private Playlist _playlist => _workspace.List;

        /// <summary>只读的插播队列（由工作区持有）。</summary>
        private PlaybackQueue _queue => _workspace.Queue;

        /// <summary>
        /// 只读入口，给冒烟测试用（主工程里有 <c>InternalsVisibleTo("SmokeTest")</c>）。
        /// <para>测试要摆"列表里有哪些项"的场景，以前靠反射挖 <c>_playlist</c>；
        /// 模型本身（<see cref="Playlist"/>）没打算搬家，那就别再让测试挖字段。</para>
        /// </summary>
        internal Playlist Playlist => _playlist;

        /// <summary>测试用：播放列表工作区（排序 / 筛选 / 队列的所有者）。</summary>
        internal PlaylistWorkspace Workspace => _workspace;

        /// <summary>
        /// 播放业务：放哪一首、下一首是谁、播完怎么办、顺延 / 随机 / 循环 / 插播 / 续播 / A-B。
        /// <para>它只认引擎与列表模型，不碰控件；界面通过事件接（见 <c>MainForm.Playback.cs</c>）。</para>
        /// </summary>
        private readonly PlaybackCoordinator _playback;

        /// <summary>只读入口：播放业务协调器（给冒烟测试验"命令是不是都走了业务层"）。</summary>
        internal PlaybackCoordinator Playback => _playback;

        /// <summary>
        /// 时长扫描器。
        /// <para>
        /// <b>不是 readonly</b>：它拿着一个 libvlc 内核，而换画面旋转会换内核
        /// （见 <see cref="OnEngineCoreRebuilt"/>），那时候要重建一个。
        /// </para>
        /// </summary>
        private DurationScanner _scanner;

        private readonly System.Windows.Forms.Timer _uiTimer;

        private readonly System.Windows.Forms.Timer _skipTimer;

        private readonly Font _playingItemFont;

        private TaskbarThumbnailButtons? _taskbarButtons;

        /// <summary>只读入口：任务栏缩略图按钮（给冒烟测试用；没建出来时为 null）。</summary>
        internal TaskbarThumbnailButtons? TaskbarButtons => _taskbarButtons;

        /// <summary>
        /// 真正注册成功的全局媒体键 id。
        /// <para>
        /// 记的是<b>具体哪几个</b>而不是个数：媒体键是独占资源，缺的那几个要说得出名字
        /// （见 <see cref="Ui.MediaKeys.DescribeMissing"/>）。
        /// </para>
        /// </summary>
        private IReadOnlyList<int> _registeredMediaKeys = Array.Empty<int>();

        /// <summary>媒体键没注册全时的说明（启动时并进 <c>ReportLoadWarnings</c> 一起显示）。</summary>
        private string? _mediaKeyWarning;

        /// <summary>只读入口：媒体键的提示与结果（给冒烟测试用）。</summary>
        internal string? MediaKeyWarning => _mediaKeyWarning;

        internal IReadOnlyList<int> RegisteredMediaKeys => _registeredMediaKeys;

        // ---- 帮助菜单里与诊断有关的三项 --------------------------------------
        private ToolStripMenuItem? _menuViewLog;

        private ToolStripMenuItem? _menuOpenLogFile;

        private ToolStripMenuItem? _menuOpenDataFolder;

        private ToolStripMenuItem? _menuLogEnabled;

        // ---- 给冒烟测试的只读入口（主工程里有 InternalsVisibleTo("SmokeTest")）----
        // 测试以前靠反射按名字挖这些成员，一改名断言就静默空转（真踩过）。
        // 换成有名字的入口之后，改名由编译器管。
        internal ToolStripMenuItem? MenuViewLog => _menuViewLog;

        internal ToolStripMenuItem? MenuOpenLogFile => _menuOpenLogFile;

        internal ToolStripMenuItem? MenuOpenDataFolder => _menuOpenDataFolder;

        internal ToolStripMenuItem? MenuLogEnabled => _menuLogEnabled;

        /// <summary>状态栏那一行字（测试报失败时连同它一起说出来）。</summary>
        internal string StatusText => lblStatus.Text ?? string.Empty;

        /// <summary>
        /// 界面计时器还在不在跑（给冒烟测试用）。
        /// <para>
        /// 它每 200 ms 读一次引擎、每 20 秒把这份实例的历史落一次盘；
        /// <b>只 Dispose 没 Close</b> 的表单要是没把它停掉，就会变成一个一直写旧数据的僵尸
        /// （见 <c>ShutdownForm</c> 的说明）。
        /// </para>
        /// </summary>
        internal bool UiTimerRunning => _uiTimer.Enabled;

        /// <summary>
        /// 系统媒体控件（音量弹窗 / 锁屏里的「正在播放」）。
        /// <para>拿不到时为 <c>null</c>（老系统 / 被禁）——那是安静降级，界面上什么都不说。</para>
        /// </summary>
        internal SmtcSession? SystemMediaControls => _smtc;

        /// <summary>桌面歌词解锁热键（Ctrl+Alt+D）是否注册上了。</summary>
        private bool _desktopLyricsHotKeyRegistered;

        private bool _userSeeking;

        private bool _suppressSeekEvent;

        private bool _suspendUiEvents;

        private bool _disposed;

        /// <summary>收尾是否已经跑过（关窗与 Dispose 都会来，只能收一次）。</summary>
        private bool _shutdown;

        /// <summary>系统媒体控件会话；拿不到时为 <c>null</c>。</summary>
        private SmtcSession? _smtc;

        /// <summary>界面计时器的计数：每 5 拍（1 秒）把播放进度推给系统媒体控件一次。</summary>
        private int _smtcTick;

        public MainForm(string[]? startupArgs, SingleInstance? singleInstance = null)
        {
            SessionProcessToken.EnterWindow();

            InitializeComponent();
            ConfigureUserDataBackupMenu();

            // 标签读取队列要最先建好：构造函数里就可能开始播启动媒体（OnPlaybackOpened 会用它）。
            _metadata = new MetadataLoadQueue(
                path => MetadataLoad(path),
                (path, token, result) => PostMetadata(path, token, result));

            // 占位的宽限计时器：读得慢才把上一首的封面摘掉（见 MainForm.Metadata.cs）。
            _metadataPendingTimer = new System.Windows.Forms.Timer { Interval = MetadataPendingGraceMs };
            _metadataPendingTimer.Tick += OnMetadataPendingTimerTick;

            // 在线歌词 / 封面：磁盘缓存跟着数据目录走（1.20.0），重启同一首不用再联网。
            _online = new OnlineLyricsService(HasSidecarCover, _onlineCache);

            _startupArgs = startupArgs ?? Array.Empty<string>();
            _settings = AppSettings.Load();

            // 1.37.0：先读上次退出时的快照（只读）；草稿恢复要等窗口显示出来再做，
            // 否则启动恢复的事件会把真正的崩溃草稿覆盖掉。
            InitializeSessionSnapshots();

            // 1.35.0：歌单回收站按 30 天 / 100 条在启动时清一次。
            // 失败不挡启动；记录只写日志，不打扰用户。
            try
            {
                var pruned = PlaylistRecycleBin.Prune(DateTime.UtcNow);

                if (pruned.Expired > 0 || pruned.Overflow > 0)
                {
                    AppLog.Info($"歌单回收站清理：过期 {pruned.Expired} 条、超额 {pruned.Overflow} 条");
                }
            }
            catch (Exception ex)
            {
                AppLog.Swallowed("启动时清理歌单回收站失败", ex);
            }

            // 「启动时恢复上次播放列表」默认关：关掉时这一次启动算一次全新会话——
            // 列表 / 当前项 / "当前歌单"关联都在这里清成空（清法见 AppSettings.ForgetSession）。
            // 放在这里是因为后面所有代码（歌单关联、RestoreSession、标题）都直接读这几项，
            // 清一次就都对了，不必在每个读取点各判一次。
            if (!_settings.RestoreLastPlaylist) _settings.ForgetSession();

            // 列表 / 队列 / 排序 / 筛选都归工作区；它要用设置里的排序依据。
            _workspace = new PlaylistWorkspace(_settings);

            AttachSingleInstance(singleInstance);

            // 字幕外观是内核级选项（libvlc 3 的 --freetype-*），只能建内核时给，
            // 所以在这里读一次设置；改设置后要下次启动才生效（对话框里会写明）。
            _engine = new PlayerEngine(this, SubtitleAppearance.FromSettings(_settings));
            videoView.MediaPlayer = _engine.Player;

            // 播放业务：只认引擎与列表模型，界面通过事件接（见 MainForm.Playback.cs）。
            _playback = new PlaybackCoordinator(
                _engine,
                _playlist,
                _queue,
                _settings,
                ResumePositionLookup);

            AttachPlaybackEvents();

            // 换画面旋转时引擎会换内核（libvlc 3 的 transform 只能在实例级设）：
            // 窗口与时长扫描都要重新接上，播放器状态也要重新铺一遍。
            _engine.CoreRebuilt += (s, e) => OnEngineCoreRebuilt();

            _scanner = CreateScanner();

            _uiTimer = new System.Windows.Forms.Timer { Interval = 200 };
            _uiTimer.Tick += OnUiTimerTick;

            // 播放失败时延后一点再跳到下一个，避免在 VLC 回调里立刻切媒体。
            _skipTimer = new System.Windows.Forms.Timer { Interval = 600 };
            _skipTimer.Tick += OnSkipTimerTick;

            _playingItemFont = new Font(listViewPlaylist.Font, FontStyle.Bold);

            ConfigureToolStrips();

            // 扫描进度那条链接要在 ApplyTheme 之前建好（换主题只给"已经在"的项上色）。
            InitScanUi();

            // 窗口形态控制器：音频 / 迷你 / 全屏三件事都从它走。
            // 要在 ApplyTheme 之前建好（换主题时卡片与全屏进度条要跟着换色），
            // 也要在 ConfigureMetadataMenus 之前（窗口模式菜单的勾选要读当前形态）。
            AttachWindowSurfaceController();

            ConfigureMetadataMenus();
            ConfigureSettingsProfileMenu();

            // 主题要在接线之前应用：它同时决定配色与工具栏图标（深色主题需要浅色图标）。
            ApplyTheme(_settings.Theme);
            _themeReady = true;

            // 文件页的设置要赶在 ApplySettings 之前装好：那一步可能把侧栏切到「文件」页，
            // 而视图一旦拿到句柄就会开始读目录，晚了就会先读一个空路径。
            InitializeFileBrowser();

            WireEvents();
            ApplySettings();
            InitializeTray();

            // 恢复会话时列表会被填上/重排，那不是"用户刚改了歌单"，
            // 所以这一段不标记「未保存」（见 MarkPlaylistModified）。
            // 命令行/拖进来的文件发生在这一段之外，正常标记。
            _playlists.SuppressModified = true;
            try
            {
                RestoreSession();
            }
            finally
            {
                _playlists.SuppressModified = false;
            }

            HandleStartupFiles();

            // 启动恢复与命令行带进来的文件不算“用户刚编辑过”：历史从当前列表开始。
            ResetPlaylistHistory();

            UpdateTransportState();
            UpdateWindowTitle();

            // 空着启动时把那句"歌单在哪儿"说出来：默认就是这个状态，
            // 不说的话用户看着空列表只会以为列表丢了。
            SetStatus(_settings.RestoreLastPlaylist
                ? "就绪"
                : "就绪（本次是空列表，可在「文件 → 播放列表」里载入歌单）");

            ReportLoadWarnings();
            _uiTimer.Start();
        }
    }
}

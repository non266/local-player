using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using 播放器.Ui;

namespace 播放器.Core
{
    /// <summary>
    /// 持久化的用户设置，保存在 <c>%AppData%\播放器\settings.json</c>。
    /// </summary>
    public sealed partial class AppSettings
    {
        private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Converters = { new JsonStringEnumConverter() }
        };

        // ---- 播放相关 ---------------------------------------------------------

        /// <summary>音量 0~100。</summary>
        public int Volume { get; set; } = 80;

        /// <summary>是否静音。</summary>
        public bool Muted { get; set; }

        /// <summary>播放速率。</summary>
        public float Rate { get; set; } = 1.0f;

        /// <summary>循环模式。</summary>
        public RepeatMode RepeatMode { get; set; } = RepeatMode.None;

        /// <summary>是否随机播放。</summary>
        public bool Shuffle { get; set; }

        /// <summary>画面宽高比；空表示默认。</summary>
        public string AspectRatio { get; set; } = string.Empty;

        // ---- 界面相关 ---------------------------------------------------------

        /// <summary>界面主题。</summary>
        public ThemeId Theme { get; set; } = ThemeId.Auto;

        /// <summary>是否记住每个文件的播放进度，下次打开自动续播。</summary>
        public bool ResumePlayback { get; set; } = true;

        /// <summary>
        /// 启动时要不要把上次退出时的播放列表恢复出来。<b>默认关：打开程序就是一张空列表。</b>
        /// <para>
        /// 关掉时这一次启动算<b>全新的一次</b>：列表、当前项、以及"当前歌单"那层关联都不恢复
        /// （见 <see cref="ForgetSession"/>）。<b>歌单文件一个字节都不动</b>——
        /// 想接着听上次那份，在「文件 → 播放列表」里点一下就能载入回来。
        /// </para>
        /// <para>
        /// 关掉<b>不影响退出时的记录</b>：上次的列表照样写进设置。这样用户把开关打开之后，
        /// 拿到的就是"上一次关闭时的那份列表"，而不是几周前残留的一份旧数据。
        /// </para>
        /// </summary>
        public bool RestoreLastPlaylist { get; set; }

        /// <summary>是否注册全局媒体键（程序在后台也能用 ⏯⏭⏮ 控制）。</summary>
        public bool GlobalMediaKeys { get; set; } = true;

        /// <summary>
        /// 本地找不到歌词 / 封面时，是否去 LrcAPI 上要一份（自动 + 菜单手动都能触发）。
        /// <para>要联网，所以给一个显式开关，默认开。</para>
        /// </summary>
        public bool OnlineLookup { get; set; } = true;

        /// <summary>
        /// LrcAPI 服务地址，**必须手动填**（默认空）。
        /// <para>
        /// 故意不给默认值：这是要联网的第三方服务，让程序自己挑一个地址发出去
        /// 是很不礼貌的事；用户填了哪个才用哪个（自建实例、局域网地址都行）。
        /// 没填时"在线歌词与封面"会提示去菜单里填。
        /// </para>
        /// </summary>
        public string LrcApiBaseUrl { get; set; } = string.Empty;

        /// <summary>
        /// Meting API 服务地址（1.41.0），默认留空。
        /// <para>
        /// 和 LrcApi 同一个规矩：程序不替用户挑第三方服务。测试用地址写在
        /// <see cref="Meting.TestBaseUrl"/>，由「从 Meting 获取…」窗口里的按钮填入；
        /// 只有用户点「获取并加入」才会联网。
        /// </para>
        /// <para>
        /// 按普通明文保存；地址里不允许账号口令（见 <see cref="Meting.LooksLikeBaseUrl"/>）。
        /// 1.44.0 起地址可以带自己的查询参数，这些参数也会明文写进设置 / 设置方案导出——
        /// 用令牌当固定参数时要明白这一点。
        /// </para>
        /// </summary>
        public string MetingBaseUrl { get; set; } = string.Empty;

        /// <summary>
        /// LrcAPI 的鉴权密钥（可选，同样手动填）。
        /// <para>
        /// 服务端开了鉴权就必须填，否则封面接口会返回 401；
        /// 它只作为 <c>Authorization</c> 请求头发给用户自己配的那台服务，
        /// <b>不会</b>跟着封面图片的地址发给第三方主机（见 <c>LrcApi.ShouldSendToken</c>）。
        /// </para>
        /// <para>
        /// 1.20.0 起落盘时用 DPAPI 加密（见 <see cref="SecretProtector"/>）。
        /// 内存里这里始终是明文——只有写进 JSON 的那一条走加密（<see cref="LrcApiTokenStored"/>）。
        /// </para>
        /// </summary>
        [JsonIgnore]
        public string LrcApiToken
        {
            get => _lrcApiToken;
            set
            {
                _lrcApiToken = value ?? string.Empty;

                // 值变了，缓存的那份密文就作废
                _lrcApiTokenCipher = null;
            }
        }

        private string _lrcApiToken = string.Empty;

        private string? _lrcApiTokenCipher;

        /// <summary>
        /// 密钥在 JSON 里的样子：键名仍然是 <c>LrcApiToken</c>（老文件、方案分组、抢救清单
        /// 全都按这个名字认），值却是 <c>dpapi:</c> 开头的密文。老文件里的明文读进来也认。
        /// </summary>
        [JsonPropertyName("LrcApiToken")]
        public string LrcApiTokenStored
        {
            get => _lrcApiTokenCipher ??= SecretProtector.Protect(_lrcApiToken);
            set => LrcApiToken = SecretProtector.Unprotect(value);
        }

        /// <summary>
        /// 最近打开过的网络串流地址（1.23.0，最多 10 条、最新在前）。
        /// <para>
        /// 内存里是明文（菜单要显示、点了要播），<b>落盘一律走 DPAPI 密文</b>
        /// （见 <see cref="RecentStreamsStored"/>）：地址里常带账号口令或一次性签名参数。
        /// 只记"打开过"，不记"连上了没有"；换机器 / 换用户解不开的那一条会被丢掉。
        /// </para>
        /// </summary>
        [JsonIgnore]
        public List<string> RecentStreams { get; set; } = new List<string>();

        /// <summary>最近串流地址在 JSON 里的样子：逐条 <c>dpapi:</c> 密文；解不开的那条直接丢掉。</summary>
        [JsonPropertyName("RecentStreams")]
        public List<string> RecentStreamsStored
        {
            get => RecentStreams
                .Select(SecretProtector.ProtectStream)
                .Where(value => value.Length > 0)
                .ToList();

            set => RecentStreams = 播放器.Core.RecentStreams.Normalize(
                (value ?? new List<string>()).Select(SecretProtector.UnprotectStream));
        }

        /// <summary>播放列表的排序依据。</summary>
        public PlaylistSortField SortField { get; set; } = PlaylistSortField.AddedOrder;

        /// <summary>播放列表排序是否降序。</summary>
        public bool SortDescending { get; set; }

        /// <summary>是否显示播放列表面板。</summary>
        public bool ShowPlaylist { get; set; } = true;

        /// <summary>是否显示右侧侧栏（歌词 / 封面 / 媒体信息）。</summary>
        public bool ShowSidebar { get; set; } = true;

        /// <summary>侧栏宽度；0 表示尚未保存过，由程序按默认宽度推算。</summary>
        public int SidebarWidth { get; set; }

        /// <summary>侧栏当前显示的是哪一页。</summary>
        public SidebarTab SidebarPage { get; set; } = SidebarTab.Lyrics;

        /// <summary>侧栏是否已分离为悬浮窗（不再停靠在主窗口里）。</summary>
        public bool SidebarFloating { get; set; }

        /// <summary>播放列表是否已分离为独立窗口。</summary>
        public bool PlaylistFloating { get; set; }

        /// <summary>悬浮侧栏窗口的位置与大小；宽高为 0 表示尚未保存过。</summary>
        public int SidebarWindowX { get; set; }

        public int SidebarWindowY { get; set; }

        public int SidebarWindowWidth { get; set; }

        public int SidebarWindowHeight { get; set; }

        /// <summary>独立播放列表窗口的位置与大小；宽高为 0 表示尚未保存过。</summary>
        public int PlaylistWindowX { get; set; }

        public int PlaylistWindowY { get; set; }

        public int PlaylistWindowWidth { get; set; }

        public int PlaylistWindowHeight { get; set; }

        /// <summary>
        /// 悬浮侧栏吸附在主窗口的哪条边上。
        /// <para>吸附之后窗口位置不再由 X/Y 决定，而是跟着主窗口走，所以要单独记。</para>
        /// </summary>
        public WindowSnapEdge SidebarSnap { get; set; } = WindowSnapEdge.None;

        /// <summary>侧栏吸附时，沿贴合边方向相对主窗口左上角的偏移（像素）。</summary>
        public int SidebarSnapOffset { get; set; }

        /// <summary>独立播放列表窗口吸附在主窗口的哪条边上。</summary>
        public WindowSnapEdge PlaylistSnap { get; set; } = WindowSnapEdge.None;

        /// <summary>播放列表吸附时，沿贴合边方向相对主窗口左上角的偏移（像素）。</summary>
        public int PlaylistSnapOffset { get; set; }

        // ---- 文件浏览器（1.24.0）--------------------------------------------

        /// <summary>文件页是否已分离为独立窗口。</summary>
        public bool FileBrowserFloating { get; set; }

        /// <summary>独立文件浏览器窗口的位置与大小；宽高为 0 表示尚未保存过。</summary>
        public int FileBrowserWindowX { get; set; }

        public int FileBrowserWindowY { get; set; }

        public int FileBrowserWindowWidth { get; set; }

        public int FileBrowserWindowHeight { get; set; }

        /// <summary>独立文件浏览器窗口吸附在主窗口的哪条边上。</summary>
        public WindowSnapEdge FileBrowserSnap { get; set; } = WindowSnapEdge.None;

        /// <summary>文件浏览器窗口吸附时，沿贴合边方向相对主窗口左上角的偏移（像素）。</summary>
        public int FileBrowserSnapOffset { get; set; }

        /// <summary>文件列表的排序依据（名称 / 大小 / 修改时间 / 类型）。</summary>
        public string FileBrowserSort
        {
            get => _fileBrowserSort;
            set => _fileBrowserSort = FileSortFields.Normalize(value);
        }

        private string _fileBrowserSort = FileSortFields.ByName;

        /// <summary>文件列表是否降序。</summary>
        public bool FileBrowserSortDescending { get; set; }

        /// <summary>是否连不支持播放的文件与隐藏 / 系统项一起显示。</summary>
        public bool FileBrowserShowAllFiles { get; set; }

        /// <summary>文件页是否用「平铺缩略图」显示音视频封面（1.27.0；默认关，不打开的人界面不变）。</summary>
        public bool FileBrowserThumbnails { get; set; }

        /// <summary>文件页左边是否显示文件夹树（1.28.0；默认关——窄侧栏里放不下）。</summary>
        public bool FileBrowserFolderTree { get; set; }

        /// <summary>文件页是否盯着当前本地目录自动刷新（1.28.0；默认开）。</summary>
        public bool FileBrowserAutoRefresh { get; set; } = true;

        /// <summary>每目录最多给多少个文件做缩略图（1.28.0；只认 300 / 600 / 1000，坏值回 300）。</summary>
        public int FileBrowserThumbnailBudget
        {
            get => _fileBrowserThumbnailBudget;
            set => _fileBrowserThumbnailBudget = FileBrowserThumbnailBudgets.Normalize(value);
        }

        private int _fileBrowserThumbnailBudget = FileBrowserThumbnailBudgets.Default;

        /// <summary>上次浏览的目录；空串表示"此电脑"。</summary>
        public string FileBrowserLastPath { get; set; } = string.Empty;

        /// <summary>收藏的目录（最多 20 条，最新在前；路径明文，与最近串流地址不同，不含凭据）。</summary>
        public List<string> FileBrowserFavorites { get; set; } = new List<string>();

        /// <summary>最近浏览的目录（最多 10 条，最新在前）。死链保留，点开时如实报错。</summary>
        public List<string> FileBrowserRecent { get; set; } = new List<string>();

        /// <summary>
        /// 用户改过的快捷键（1.29.0）。每条是 <c>"命令Id=键"</c>，例如 <c>"Stop=Ctrl+Shift+S"</c>；
        /// 同一命令可以有两行（主键 / 次键），<c>"Id="</c> 表示这条命令没有键。
        /// <para>
        /// 只存<b>与出厂默认不同</b>的项：没动过的命令跟着以后版本的默认键走。
        /// 认不识的条目不会让程序起不来——<see cref="Ui.ShortcutBinding"/> 会忽略并在启动时提示一次。
        /// </para>
        /// </summary>
        public List<string> ShortcutOverrides { get; set; } = new List<string>();

        /// <summary>关闭窗口时是缩到系统托盘，还是直接退出。</summary>
        public bool MinimizeToTray { get; set; }

        // ---- 桌面歌词 ---------------------------------------------------------

        /// <summary>是否显示桌面歌词悬浮窗。</summary>
        public bool DesktopLyricsEnabled { get; set; }

        /// <summary>桌面歌词窗口的位置；<see cref="DesktopLyricsPlaced"/> 为 false 时无效。</summary>
        public int DesktopLyricsX { get; set; }

        public int DesktopLyricsY { get; set; }

        /// <summary>
        /// 是否已经记过桌面歌词的位置。
        /// <para>
        /// 不能拿"X 和 Y 都是 0"当没记过：屏幕左上角是一个完全合理的摆放位置。
        /// </para>
        /// </summary>
        public bool DesktopLyricsPlaced { get; set; }

        /// <summary>桌面歌词主句字号（磅），12~96。</summary>
        public int DesktopLyricsFontSize { get; set; } = DesktopLyricsDefaults.FontSize;

        /// <summary>桌面歌词整窗不透明度（百分比），20~100。</summary>
        public int DesktopLyricsOpacity { get; set; } = DesktopLyricsDefaults.Opacity;

        /// <summary>桌面歌词是否锁定（锁定后对鼠标透明，点得到下面的程序）。</summary>
        public bool DesktopLyricsLocked { get; set; }

        /// <summary>桌面歌词是否显示下一句。</summary>
        public bool DesktopLyricsShowNext { get; set; } = true;

        /// <summary>
        /// 桌面歌词第二行在有翻译时显示翻译（双语歌词：同一时间戳的原文 + 译文）。
        /// <para>
        /// 默认开：双语歌词里"原文 + 译文"才是完整的一句。关掉它，第二行就总是"下一句"
        /// （<see cref="DesktopLyricsShowNext"/> 是第二行的总开关）。
        /// </para>
        /// </summary>
        public bool DesktopLyricsShowTranslation { get; set; } = true;

        /// <summary>
        /// 桌面歌词下面是否显示控制条（播放 / 暂停、上一首、下一首、停止）。
        /// <para>默认开。锁定（鼠标穿透）时控制条一律不显示——那时候它点不到，画出来只会误导。</para>
        /// </summary>
        public bool DesktopLyricsShowControls { get; set; } = true;

        /// <summary>桌面歌词的文字配色。</summary>
        public DesktopLyricsColor DesktopLyricsColor { get; set; } = DesktopLyricsColor.Theme;

        /// <summary>主句的自定义颜色（规范化的 <c>#RRGGBB</c>）；空表示按 <see cref="DesktopLyricsColor"/>。</summary>
        public string DesktopLyricsCustomColor { get; set; } = string.Empty;

        /// <summary>底板模式：<c>hover</c>（默认，悬停才显示）或 <c>always</c>（始终显示）。</summary>
        public string DesktopLyricsPlateMode { get; set; } = DesktopLyricsDefaults.PlateHover;

        /// <summary>桌面歌词底板的不透明度（百分比），0~100。</summary>
        public int DesktopLyricsPlateOpacity { get; set; } = DesktopLyricsDefaults.PlateOpacity;

        /// <summary>第二行颜色：<c>follow</c>（跟随主句）或 <c>#RRGGBB</c>。</summary>
        public string DesktopLyricsNextColor { get; set; } = DesktopLyricsDefaults.FollowMainColor;

        /// <summary>第二行字号相对主句的百分比，40~100。</summary>
        public int DesktopLyricsNextFontPercent { get; set; } = DesktopLyricsDefaults.NextFontPercent;

        /// <summary>主副行之间（以及文字与控制条之间）的间距，设计像素 0~24。</summary>
        public int DesktopLyricsLineGap { get; set; } = DesktopLyricsDefaults.LineGap;

        /// <summary>文字描边半径，设计像素 1~4（不允许 0，保持无底板时可读）。</summary>
        public int DesktopLyricsOutlineWidth { get; set; } = DesktopLyricsDefaults.OutlineWidth;

        /// <summary>是否开启卡拉 OK 扫色（逐字优先，只有整行时间时整行近似）。</summary>
        public bool DesktopLyricsKaraoke { get; set; } = DesktopLyricsDefaults.Karaoke;

        /// <summary>已唱颜色：<c>auto</c> 或 <c>#RRGGBB</c>。</summary>
        public string DesktopLyricsKaraokeColor { get; set; } = DesktopLyricsDefaults.AutoKaraokeColor;

        /// <summary>
        /// 歌词字体族；空表示用内置默认字体。
        /// <para>侧栏歌词页与桌面歌词共用这一项——用户心里的"歌词"就是一处设置。</para>
        /// </summary>
        public string LyricsFontFamily { get; set; } = string.Empty;

        /// <summary>侧栏歌词字号（磅），8~24；只影响侧栏歌词页。</summary>
        public int SidebarLyricsFontSize { get; set; } = SidebarLyricsAppearance.DefaultFontSize;

        /// <summary>侧栏歌词相邻两行之间的额外间距，设计像素 0~24。</summary>
        public int SidebarLyricsLineGap { get; set; } = SidebarLyricsAppearance.DefaultLineGap;

        /// <summary>侧栏歌词是否按现有逐字 / 行时间轴扫色。</summary>
        public bool SidebarLyricsKaraoke { get; set; } = SidebarLyricsAppearance.DefaultKaraoke;

        /// <summary>当前句组的自定义颜色；空表示跟随主题强调色。</summary>
        public string SidebarLyricsActiveColor { get; set; } = SidebarLyricsAppearance.FollowTheme;

        /// <summary>普通歌词文字的自定义颜色；空表示跟随主题。</summary>
        public string SidebarLyricsIdleColor { get; set; } = SidebarLyricsAppearance.FollowTheme;

        /// <summary>已唱部分的颜色；<c>auto</c> 或规范化的 <c>#RRGGBB</c>。</summary>
        public string SidebarLyricsKaraokeColor { get; set; } = SidebarLyricsAppearance.AutoKaraoke;

        // ---- 声音相关 ---------------------------------------------------------

        /// <summary>均衡器设置（开关、前置放大、各频段增益）。</summary>
        public EqualizerState Equalizer { get; set; } = new EqualizerState();

        /// <summary>
        /// 音量均衡（给媒体挂 libvlc 的 <c>normvol</c> 音频滤镜）：把忽大忽小的音量拉平。
        /// <para>
        /// <b>默认关</b>：它是有代价的（动态被压平），不该替用户默认打开。
        /// </para>
        /// <para>
        /// ⚠ 这是<b>媒体级</b>选项（见 <see cref="PlayerEngine.NormalizeVolume"/>）：
        /// 改设置只影响之后打开的媒体，切换菜单时程序会重载当前这一首。
        /// </para>
        /// </summary>
        public bool NormalizeVolume { get; set; }

        // ---- 视频相关 ---------------------------------------------------------

        /// <summary>
        /// 去隔行模式；空表示关闭。
        /// <para>可用值见 <see cref="DeinterlaceModes"/>（<c>blend</c>、<c>bob</c>、<c>linear</c>、
        /// <c>yadif</c>、<c>yadif2x</c>、<c>phosphor</c>、<c>ivtc</c>）。
        /// 读进来的值一律过一遍 <see cref="DeinterlaceModes.Normalize"/>：认不出来的（包括 1.7.0
        /// 之前存下的 <c>auto</c>）都归成"关闭"——libvlc 3 的播放器级接口不认 <c>auto</c>，
        /// 它从前就是个按了没反应的选项（见 docs/参考手册.md 的去隔行实测）。</para>
        /// </summary>
        public string Deinterlace
        {
            get => _deinterlace;
            set => _deinterlace = DeinterlaceModes.Normalize(value);
        }

        private string _deinterlace = string.Empty;

        // ---- 字幕外观（1.23.0）------------------------------------------------

        /// <summary>
        /// 字幕字号 / 颜色 / 描边 / 背景（空串与 -1 都表示"默认、不传参数"）。
        /// <para>
        /// ⚠ 这是<b>内核级</b>选项（libvlc 3 的 <c>--freetype-*</c>；实测媒体级写法一个都不生效），
        /// 所以改完要<b>下次启动程序</b>才生效——见 <see cref="SubtitleAppearance"/>。
        /// 认不出来的值在读的时候归一成默认（<see cref="SubtitleAppearance.FromSettings"/>）。
        /// </para>
        /// <para>ASS / SSA 字幕走 libass，按字幕自己的样式画，不受这几项影响。</para>
        /// </summary>
        public string SubtitleFontSize { get; set; } = string.Empty;

        /// <summary>字幕颜色预设；空 = 默认。取值见 <see cref="SubtitleAppearance.Colors"/>。</summary>
        public string SubtitleColor { get; set; } = string.Empty;

        /// <summary>字幕描边厚度；-1 = 默认。取值见 <see cref="SubtitleAppearance.Outlines"/>。</summary>
        public int SubtitleOutline { get; set; } = -1;

        /// <summary>字幕背景不透明度；-1 = 默认。取值见 <see cref="SubtitleAppearance.Backgrounds"/>。</summary>
        public int SubtitleBackground { get; set; } = -1;

        /// <summary>选定的音频输出设备标识；空表示系统默认设备。</summary>
        public string AudioDeviceId { get; set; } = string.Empty;

        /// <summary>选定设备所属的 libvlc 输出模块；空表示交给 libvlc 用当前模块。</summary>
        public string AudioDeviceModule { get; set; } = string.Empty;

        /// <summary>窗口是否置顶。</summary>
        public bool AlwaysOnTop { get; set; }

        /// <summary>窗口位置与大小；0 表示尚未保存过。</summary>
        public int WindowX { get; set; }

        public int WindowY { get; set; }

        public int WindowWidth { get; set; }

        public int WindowHeight { get; set; }

        public bool WindowMaximized { get; set; }

        /// <summary>
        /// 窗口模式：<c>auto</c>（按文件自动切）/ <c>audio</c>（总是音频窗口）/ <c>video</c>（总是视频窗口）。
        /// <para>
        /// 存字符串而不是枚举：<c>JsonStringEnumConverter</c> 碰到不认识的值会让那一项读不出来，
        /// 整份设置要进"抢救"流程；字符串 + <see cref="WindowModes.Normalize"/> 收得下任何值
        /// （和 <see cref="Deinterlace"/> 同一套做法，见 docs/1.9.0计划.md 的 F11）。
        /// </para>
        /// </summary>
        public string WindowMode
        {
            get => _windowMode;
            set => _windowMode = WindowModes.Normalize(value);
        }

        private string _windowMode = WindowModes.Auto;

        /// <summary>音频窗口的位置与大小；宽高为 0 表示尚未保存过。</summary>
        public int AudioWindowX { get; set; }

        public int AudioWindowY { get; set; }

        public int AudioWindowWidth { get; set; }

        public int AudioWindowHeight { get; set; }

        /// <summary>
        /// 上次退出时是不是迷你模式（1.12.0）。
        /// <para>迷你模式是用户的明确选择：记住它，下次启动就还是那张小卡片；
        /// 想回到大窗口按 Ctrl+Alt+N 或卡片上的「还原」。</para>
        /// </summary>
        public bool MiniMode { get; set; }

        /// <summary>迷你窗口的位置与大小；宽高为 0 表示尚未保存过（第一次贴工作区右下角）。</summary>
        public int MiniWindowX { get; set; }

        public int MiniWindowY { get; set; }

        public int MiniWindowWidth { get; set; }

        public int MiniWindowHeight { get; set; }

        /// <summary>主分隔条的当前位置；0 表示尚未保存过，由程序按默认宽度推算。</summary>
        public int SplitterDistance { get; set; }

        // ---- 会话相关 ---------------------------------------------------------

        /// <summary>上次打开文件所在目录。</summary>
        public string LastDirectory { get; set; } = string.Empty;

        /// <summary>
        /// 是否把诊断日志写进 <c>数据目录\播放器.log</c>（默认开）。
        /// <para>
        /// 关掉之后只保留内存里最近若干条（「帮助 → 查看日志」仍能看），磁盘上不留记录。
        /// 日志里会出现文件路径，所以给一个开关；文件到 1 MB 会自动轮转一次，不会无限长大。
        /// </para>
        /// </summary>
        public bool DiagnosticLog { get; set; } = true;

        /// <summary>
        /// 当前播放列表对应歌单库里的哪一份（歌单名，不含扩展名）。
        /// <para>
        /// 空表示"当前列表还没存成歌单"，或者对应的歌单已经被改名 / 删掉了。
        /// 它只用来显示"当前歌单：XXX"和提供「覆盖保存 / 重新载入」的快捷入口——
        /// 列表内容本身仍然只在用户点保存时才写回歌单（不会自动改用户的歌单）。
        /// </para>
        /// </summary>
        public string CurrentPlaylistName { get; set; } = string.Empty;

        /// <summary>
        /// 当前设置方案的名字（空 = 没在用方案，只有 settings.json 这一份）。
        /// <para>
        /// 用法和 <see cref="CurrentPlaylistName"/> 一样：只记"现在用的是哪一份"，
        /// 载入 / 另存为 / 停用方案时由界面写这里；内容本身在设置方案库
        /// （<c>数据目录\设置方案\名字.json</c>）里。
        /// </para>
        /// </summary>
        public string CurrentSettingsProfileName { get; set; } = string.Empty;

        /// <summary>上次退出时的播放列表。</summary>
        public List<string> LastPlaylist { get; set; } = new List<string>();

        /// <summary>上次退出时选中的条目索引。</summary>
        public int LastPlaylistIndex { get; set; } = -1;

        /// <summary>
        /// 把"上次会话"的那几项状态清成"全新一次运行"：列表、当前项、当前歌单关联。
        /// <para>
        /// 只动<b>内存里这份设置</b>，一个文件都不碰：磁盘上的歌单文件照旧，
        /// 退出时的记录也照旧（<c>SaveSession</c> 会按当时的真实情况重新写）。
        /// </para>
        /// <para>
        /// "当前歌单"这层关联也要清，是因为它单独留着会骗人：一张空列表挂着歌单名，
        /// 往里加两首再点「覆盖保存」，那份歌单就被两首替换掉了。
        /// 清掉之后状态是诚实的——"还没有对应歌单"，替换前该问的都会问。
        /// </para>
        /// </summary>
        public void ForgetSession()
        {
            LastPlaylist = new List<string>();
            LastPlaylistIndex = -1;
            CurrentPlaylistName = string.Empty;
        }

        /// <summary>
        /// 数据目录（设置与播放历史都放这里）。
        /// <para>
        /// 判定顺序（1.29.0 起在 <see cref="DataDirectory"/> 里）：环境变量 <c>播放器_DATA_DIR</c>
        /// → 程序旁边的 <c>portable.ini</c>（数据放 <c>&lt;程序目录&gt;\data</c>）
        /// → <c>%AppData%\播放器</c>。环境变量仍然最优先——自动化测试用它把数据目录指到临时位置，
        /// 避免碰到使用者的真实配置。
        /// </para>
        /// </summary>
        public static string SettingsDirectory => DataDirectory.Current.Directory;

        /// <summary>设置文件的完整路径。</summary>
        public static string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

        /// <summary>读取默认位置的设置；文件缺失或损坏时返回默认值。</summary>
        public static AppSettings Load() => LoadFrom(SettingsFilePath);

        /// <summary>写入默认位置的设置；失败时静默忽略（例如目录只读）。</summary>
        public void Save() => SaveTo(SettingsFilePath);

        /// <summary>
        /// 读取设置失败时留下的说明（文件损坏已备份等），正常读取时为 <c>null</c>。
        /// <para>调用方可以把它显示一次，免得用户只看到"设置全没了"却不知道发生了什么。</para>
        /// </summary>
        [JsonIgnore]
        public string? LoadWarning { get; private set; }

        /// <summary>从指定文件读取设置。文件缺失、为空或格式损坏时返回默认值。</summary>
        public static AppSettings LoadFrom(string filePath)
        {
            if (!File.Exists(filePath)) return new AppSettings();

            try
            {
                var json = File.ReadAllText(filePath);
                if (string.IsNullOrWhiteSpace(json)) return new AppSettings();
                if (TryFromJson(json, out var settings)) return settings;

                // 整份读不出来时先试试"能救几项算几项"：
                // 坏了一项就把整份设置清零，代价太大——窗口尺寸、主题、当前歌单、播放列表全没了。
                if (TrySalvage(json, out var kept, out var lost, out var restUnreadable) is { } salvaged)
                {
                    var backupPath = SafeFile.TryBackupCorrupt(filePath);

                    salvaged.LoadWarning = (backupPath == null
                            ? "设置文件有一处读不出来："
                            : $"设置文件有一处读不出来，原文件已备份为 {Path.GetFileName(backupPath)}：")
                        + $"保住了 {kept} 项"
                        + (lost.Count > 0 ? $"，这些用了默认值（{string.Join("、", lost)}）" : string.Empty)
                        + (restUnreadable ? "，文件从某一处起读不下去、后面那些项也用了默认值" : string.Empty)
                        + "。";

                    AppLog.Warn(salvaged.LoadWarning);
                    return salvaged;
                }
            }
            catch (Exception ex)
            {
// 落到下面的备份逻辑。
                AppLog.Swallowed("落到下面的备份逻辑。", ex);
            }

            // 一项都救不回来时不要只是"悄悄退回默认值"：把坏文件留一份，并告诉用户。
            var backup = SafeFile.TryBackupCorrupt(filePath);
            return new AppSettings
            {
                LoadWarning = backup == null
                    ? "设置文件已损坏，本次使用默认设置（原文件无法备份）。"
                    : "设置文件已损坏，已备份为 " + Path.GetFileName(backup) + "，本次使用默认设置。"
            };
        }

        /// <summary>设置文件里认得的属性名（用来分辨"救回来一项"和"忽略一个不认识的字段"）。</summary>
        private static HashSet<string>? _knownPropertyNames;

        private static HashSet<string> KnownPropertyNames =>
            _knownPropertyNames ??= new HashSet<string>(
                (JsonNode.Parse(new AppSettings().ToJson())?.AsObject() ?? new JsonObject())
                .Select(pair => pair.Key),
                StringComparer.Ordinal);


        /// <summary>把设置写入指定文件，目录不存在时自动创建。</summary>
        public void SaveTo(string filePath)
        {
            // 走临时文件 + 改名覆盖，避免写到一半崩溃留下半截 JSON。
            SafeFile.WriteAllText(filePath, ToJson());
        }

        /// <summary>序列化为 JSON 文本。</summary>
        public string ToJson() => JsonSerializer.Serialize(this, SerializerOptions);

        /// <summary>从 JSON 文本反序列化；内容为空或无效时返回默认值。</summary>
        public static AppSettings FromJson(string json) =>
            TryFromJson(json, out var settings) ? settings : new AppSettings();

        /// <summary>
        /// 尝试反序列化。<paramref name="json"/> 为空或格式损坏时返回 <c>false</c>。
        /// <para>与 <see cref="FromJson"/> 的区别是调用方<b>能分辨"读失败"和"确实没有设置"</b>，
        /// 因此可以决定要不要备份坏文件、要不要提示用户。</para>
        /// </summary>
        public static bool TryFromJson(string json, out AppSettings settings)
        {
            settings = new AppSettings();

            if (string.IsNullOrWhiteSpace(json)) return false;

            try
            {
                var parsed = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions);
                if (parsed == null) return false;

                // 设置文件是纯文本，用户可能会手改（也可能被别的版本写坏）。
                // 这里把可空字段补回默认值，避免读到一个 null 就在启动时崩掉。
                parsed.LastDirectory ??= string.Empty;
                parsed.AspectRatio ??= string.Empty;
                parsed.LastPlaylist ??= new List<string>();

                // 文件浏览器：坏路径 / 坏排序值都归默认，不把异常带进界面；
                // 收藏与最近只留"能当目录的绝对路径"，手改出来的相对路径 / 串流地址直接丢掉。
                parsed.FileBrowserFavorites = FileBrowserState.NormalizeList(
                    parsed.FileBrowserFavorites, FileBrowserState.FavoriteCapacity);
                parsed.FileBrowserRecent = FileBrowserState.NormalizeList(
                    parsed.FileBrowserRecent, FileBrowserState.RecentCapacity);
                parsed.FileBrowserLastPath = FileBrowserPaths.NormalizeStored(parsed.FileBrowserLastPath);
                parsed.FileBrowserSort = FileSortFields.Normalize(parsed.FileBrowserSort);
                parsed.CurrentPlaylistName = (parsed.CurrentPlaylistName ?? string.Empty).Trim();
                parsed.CurrentSettingsProfileName = (parsed.CurrentSettingsProfileName ?? string.Empty).Trim();
                parsed.AudioDeviceId ??= string.Empty;
                parsed.AudioDeviceModule ??= string.Empty;

                parsed.Equalizer ??= new EqualizerState();
                parsed.Equalizer.PresetName ??= EqualizerCatalog.FlatPresetName;
                parsed.Equalizer.Amps ??= new float[EqualizerCatalog.BandCount];

                parsed.Deinterlace = DeinterlaceModes.Normalize(parsed.Deinterlace);
                parsed.LyricsFontFamily ??= string.Empty;
                parsed.SidebarLyricsFontSize =
                    SidebarLyricsAppearance.NormalizeFontSize(parsed.SidebarLyricsFontSize);
        parsed.SidebarLyricsLineGap =
            SidebarLyricsAppearance.NormalizeLineGap(parsed.SidebarLyricsLineGap);
        parsed.SidebarLyricsActiveColor =
            SidebarLyricsAppearance.NormalizeActiveColor(parsed.SidebarLyricsActiveColor);
        parsed.SidebarLyricsIdleColor =
            SidebarLyricsAppearance.NormalizeIdleColor(parsed.SidebarLyricsIdleColor);
        parsed.SidebarLyricsKaraokeColor =
            SidebarLyricsAppearance.NormalizeKaraokeColor(parsed.SidebarLyricsKaraokeColor);

                // 只是把地址收拾干净（补协议头、去尾斜杠），没填就还是空——
                // 这里不会替用户填一个默认服务地址
                parsed.LrcApiBaseUrl = LrcApi.NormalizeBaseUrl(parsed.LrcApiBaseUrl);
                parsed.LrcApiToken = LrcApi.NormalizeToken(parsed.LrcApiToken) ?? string.Empty;

                // Meting 也只在用户点「获取并加入」时才联网；地址同样不替用户挑。
                parsed.MetingBaseUrl = Meting.NormalizeBaseUrl(parsed.MetingBaseUrl);

                settings = parsed;
                return true;
            }
            catch (JsonException)
            {
                return false;
            }
        }
    }
}

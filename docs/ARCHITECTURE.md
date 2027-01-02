# 架构现状、债务清单与收敛顺序

这份文档只讲一件事：**这个项目现在哪里开始撑不住了，按什么顺序收拾，以及每一步怎么证明"行为没变"**。

它是在一次外部代码评审之后写的（评审给了约 8/10，并明确建议"不要再让 AI 无限加功能，
该做架构收敛了"）。那条建议是对的：功能已经够用，继续加只会让 8 分变成 6 分。

---

## 1. 现状（数字是量出来的，不是估的）

1.54.0 修复启动自动恢复绕开 v3 快照元数据、m3u / 歌单库只写组合标题的问题；不新增产品文件，
扩 `Core/PlaylistFile`、`MainForm.SessionRecovery` / `MainForm.Startup` / `MainForm.Files`
与既有 Meting / 会话测试，详情见 §73。1.53.0 新增 `Core/BookmarkLibraryView`、`Ui/BookmarkLibraryDialog`、`MainForm.BookmarkLibrary`
三个产品文件与三个 `Program.BookmarkLibrary.*` 测试文件，扩展 `Core/PlaybackBookmarks`、
`MainForm.Bookmarks` 与既有书签测试；新增第 39 个运行步骤 / 第 44 项检查（全量 39 个运行步骤 /
44 项检查），详情见 §72。1.52.0 的 `PlaybackBookmarks` / 两个书签窗口与第 38 步见 §71。1.51.0 的随机轨迹与按文件记速 / 外挂字幕见 §70。1.50.0 的两个产品 partial 见 §69，
1.49.0 的三个产品文件与三个测试分部见 §68。
1.55.0 的桌面歌词外观增强与逐字卡拉 OK 见 §74。
1.56.0 的播放书签库二期（打开并定位 / 改时间 / 撤销 / 导入导出）与 LrcApi 逐字歌词见 §75。
1.57.0 的侧栏歌词升级、均衡器自定义预设与聆听统计见 §76。
1.58.0 的数据备份与恢复、侧栏歌词配色见 §77。

| 位置 | 规模 |
| --- | --- |
| 主程序（`播放器.csproj` 编译的全部 `.cs`） | 87,556 行 / **295 个文件** |
| `Core/` | 33,609 行 / 137 个文件 |
| `Ui/` | 32,467 行 / 102 个文件 |
| `MainForm*` 这一族 partial | 21,395 行 / **55 个文件**（字段数不再逐个数：1.12.0 把窗口状态、播放序列、历史、排序 / 筛选都搬出了 MainForm） |
| `tools/SmokeTest/` | 55,264 行 / 148 个文件 |

> 数字最后一次量是在 **2027-01-02（1.58.0：数据备份与恢复、侧栏歌词配色）**。
>
> 1.49.0 那一版的记录（2026-12-22：重新定位后的记忆迁移、Meting 收藏整理与会话恢复二期）：
> 新增三个产品文件与三个测试分部，详情见 §68。
>
> 1.47.0 那一版的记录（2026-12-18：下一首队列窗口 + 筛选内调整顺序）：
> 新增 `Ui/PlaybackQueueDialog` 一个产品文件与 `Program.PlaybackQueueDialog` /
> `Program.PlaylistFilteredMove` 两个测试分部；详情见 §66。
>
> 1.46.0 那一版的记录（2026-12-18：倍速快捷键 + 全屏倍速显示）：
> 新增 `Core/PlaybackRate` / `MainForm.PlaybackRate` 两个产品文件与
> `Program.PlaybackRate` / `Program.PlaybackRate.Fullscreen` 两个测试分部；详情见 §65。
>
> 1.45.0 那一版的记录（2026-12-15：重新定位二期）：
> 新增 `Core/RelocationScope` / `Ui/RelocationChoiceDialog` 两个产品文件与两个测试分部，
> 仍是第 37 个运行步骤 / 第 42 项检查；详情见 §64。
>
> 1.44.0 那一版的记录（2026-12-14：Meting 固定查询参数 / 丢失媒体重新定位 / 一键去重）：
> 1.44.0 新增 `Core/Meting.Query` / `Core/PlaylistRelocation` / `Ui/RelocateMediaDialog` /
> `MainForm.Relocation` 四个产品文件，冒烟新增 `Program.PlaylistCleanup` 与
> `Program.PlaylistCleanup.Dialog` 两个文件；新增第 37 个运行步骤 / 第 42 项检查。
> 详情见 §63。
>
> 1.43.0 那一版的记录（2026-12-12：Meting 短链 / 会话标题 / `http://ip/api?`）：
> 1.43.0 新增 `Core/Meting.ShortLink`（247 → 248 个产品文件），冒烟新增
> `Program.Meting.ShortLink`（119 → 120 个文件）；仍是第 36 个运行步骤 / 第 41 项检查，
> 详情见 §62 末尾。
>
> 1.42.0 那一版的记录（2026-12-11：Meting 二期）：
> 1.42.0 新增 `Core/LookupKey` / `Core/Meting.Reference` / `Core/Meting.Media` /
> `Core/Meting.Media.Http` 四个产品文件与 `Ui/MetingResultDialog` / `MainForm.MetingMedia`
> 两个文件（241 → 247），冒烟新增 `Program.Meting.Reference` / `Program.Meting.Preview` /
> `Program.Meting.Media` 三个文件（116 → 119）；仍是第 36 个运行步骤 / 第 41 项检查
> 「Meting 在线音乐」，详情见 §62。
>
> 1.41.0 那一版的记录（2026-12-10：Meting 在线音乐）：
> 新增 `Core/Meting` / `Core/Meting.Http` 两个产品文件与
> `Ui/MetingDialog` / `MainForm.Meting`（237 → 241），冒烟新增
> `FakeMetingServer` / `Program.Meting` 两个文件（114 → 116）；新增第 36 个运行步骤 /
> 第 41 项检查「Meting 在线音乐」，详情见 §61。
>
> 1.40.0 那一版的记录（2026-12-09：歌单库分组 / 标签 + 在线歌词手动搜索）：
> 新增 `Core/PlaylistOrganizer` / `Core/OnlineSearchQuery` 两个产品文件与
> `Ui/PlaylistOrganizeDialog` / `Ui/OnlineSearchDialog` / `Ui/PlaylistLibraryDialog.Organize`
> 三个 UI 文件（232 → 237），冒烟新增 `Program.PlaylistLibrary.Organizer` /
> `Program.OnlineLyrics.ManualSearch` 两个文件（112 → 114）；仍是 **35 个运行步骤 / 40 项检查**
> （新断言挂在第 16 / 17 项里），详情见 §59 / §60。
>
> 1.39.0 那一版的记录（2026-12-06：手选封面锁定 + 歌单库搜索 / 整理）：
> 新增 `Core/PlaylistLibraryView` / `Core/PlaylistUsage` 两个产品文件（230 → 232），
> 冒烟新增 2 个文件（110 → 112）；仍是 35 / 40，详情见 §58。
>
> 1.37.0 那一版的记录（2026-12-02：播放列表会话保护）：
> 新增 `Core/SessionSnapshot` / `SessionSnapshotStore` / `SessionDraftWriter` 三个产品文件
> 与 `MainForm.SessionRecovery` / `MainForm.SessionPrompts` 两个 partial（222 → 227），冒烟新增
> `Program.PlaylistSession.Core` / `.MainForm` / `.Recovery` 三个文件（105 → 108）；
> 仍是 35 / 40，详情见 §56。
>
> 1.36.0 那一版的记录（2026-12-01：在线歌词 / 封面候选手选）：
> 新增 `Ui/OnlineCandidateDialog` 一个产品文件（221 → 222），
> 冒烟新增 `Program.OnlineLyrics.Candidates` / `.EndToEnd` 两个文件（103 → 105）；
> 仍是 35 / 40，详情见 §55。
>
> 1.35.0 那一版的记录（2026-11-30：歌单回收站 + 播放列表完整编辑历史）：
> 新增 `Core/PlaylistRecycleBin` / `Core/PlaylistEditHistory` / `Ui/PlaylistRecycleDialog`
> 三个产品文件（218 → 221），冒烟新增 `Program.PlaylistRecycle`（102 → 103）；
> 仍是 35 / 40，详情见 §53~§54。
>
> 1.33.0 那一版的记录（2026-11-28：批量添加真值 + 清空撤销 + 歌单库整批拖动）：
> 没有新增产品文件（当时 215），只改 `Core/Playlist` / `Core/PlaylistLibrary.Order` /
> `MainForm.Playlist` / `MainForm.Startup` / `MainForm.Shell` /
> `Ui/PlaylistLibraryDialog.*` / `Ui/ShortcutBinding`；冒烟仍是 100 个文件，
> 35 个运行步骤 / 40 项检查，详情见 §47~§48。
>
> 1.31.0 那一版（2026-11-24：主播放列表多选 + 文档真值）的记录：
> 没有新增产品文件（仍是 215），只改 `MainForm.Playlist` / `MainForm.Search` /
> `MainForm.Startup` / `MainForm.Designer`；冒烟新增 `Program.MainForm.PlaylistMultiSelect`
> （98 → 99 个文件），**34 个运行步骤 / 39 项检查**（新步骤「播放列表多选」= 第 39 项），
> 详情见 §45。
>
> 1.30.0 那一版的记录（2026-11-23：文件页缩略图性能 + 快捷键扩到 33 条）：
> 没有新增产品文件（仍是 215），只改 `Ui/ThumbnailQueue` / `VideoFrameGrabber` /
> `FileBrowserView*` 与 `PlayerCommand` / `MainForm.*`；冒烟新增 `Program.FileBrowser.ThumbnailPerf`
> （97 → 98 个文件），当时是 33 个运行步骤 / 38 项检查，详情见 §43~§44。
>
> 1.29.0 那一版的记录（2026-11-22：关窗挂死收口 / 快捷键自定义 / 便携模式）：
>
> 1.28.0 那一版的记录（2026-11-21：文件夹树 / 自动刷新 / 缩略图二轮 / 音频窗口分离侧栏）：
> 产品侧多出 `Core/FolderTreeModel`、`Core/FolderWatch`、`Ui/FolderTree`、
> `Ui/ThumbnailCache`、`Ui/VideoFrameGrabber`、`Ui/FileBrowserView.Tree`、
> `Ui/FileBrowserView.Watch`（`Core` 92 → 94、`Ui` 66 → 71、主程序 202 → 209）；
> 设置加 3 个字段（93 → 96 项）；冒烟多出 `Program.FileBrowser.Frames` 与
> `Program.FileBrowser.Navigation`（93 → 95 个文件），**29 个运行步骤 / 34 项检查**
> （新步骤「文件页导航与自动刷新」= 第 34 项），详情见 §37~§39。
>
> 1.27.0 那一版的记录（2026-11-20：文件页封面缩略图）：
> 产品侧多出 `Core/CoverArtLoader`（`Core` 91 → 92、主程序 198 → 202）、
> `Ui/CoverThumbnails` / `Ui/ThumbnailQueue` / `Ui/FileBrowserView.Thumbnails`（`Ui` 63 → 66）；
> 设置加 1 个字段（92 → 93 项）；按钮宽度改成现量文字；冒烟多出
> `Program.FileBrowser.Thumbnails`（92 → 93 个文件），**仍是 28 个运行步骤 / 33 项检查**
> （新断言都在第 33 项里，不新增编号），详情见 §36。
>
> 1.26.0 那一版的记录（2026-11-19：文件页递归搜索）：
> 产品侧多出 `Core/FileBrowserSearch`（`Core` 90 → 91、主程序 197 → 198），
> `FileBrowserService.CreateEntry` 改成 `internal` 供搜索复用，`FileBrowserPaths` 多一个
> `RelativeFolder`；冒烟多出 `Program.FileBrowser.Search`（91 → 92 个文件），
> **仍是 28 个运行步骤 / 33 项检查**（新断言都在第 33 项里，不新增编号），详情见 §35。
>
> 1.25.0 那一版的记录（2026-11-18：文件页搜索 / 类型筛选 / 拖放 / 定位）：
> 产品侧多出 `Core/FileBrowserFilter`、`Core/FileBrowserDrag`（`Core` 88 → 90、
> 主程序 195 → 197），`Ui/FileBrowserView` 与 `MainForm.Files` / `MainForm.FileBrowser` 接线；
> 冒烟仍 91 个文件、**28 个运行步骤 / 33 项检查**（新断言都在第 33 项里，不新增编号），
> 详情见 §34。
>
> 1.24.0 那一版的记录（2026-11-17：内置文件浏览器）：
> 产品侧多出 `Core/FileBrowserPaths`、`Core/FileBrowserService`、`Core/FileBrowserState`、
> `Ui/FileIcons`、`Ui/FileBrowserView`（2 份 partial）、`MainForm.FileBrowser`、
> `MainForm.Floating.FileBrowser`（`Core` 85 → 88、`Ui` 60 → 63、`MainForm*` 41 → 43）；
> `MediaScan` 加了 `FollowReparsePoints` 与 `LocalBounded()`，`AddPathsWithFolders` 加了有界本地递归，
> 三个悬浮窗（侧栏 / 播放列表 / 文件浏览器）共用一套吸附；冒烟多出 `Program.FileBrowser`
> （现在是 **28 个运行步骤 / 33 项检查**；新文件是第 28 个运行步骤 / 第 33 项检查），
> `Program.Sidebar` 的绘制循环从四页变五页。
>
> 1.23.0 产品侧多出 `Core/AsfTagReader`、`Core/SubtitleAppearance`、`Core/RecentStreams`、
> `MainForm.Streams`、`Ui/SubtitleAppearanceDialog`（`Core` 82 → 85 个文件、`MainForm*` 40 → 41、
> `Ui` 59 → 60），`OggTagReader` 补了 Ogg-FLAC / Theora，`PlayerEngine` 的内核参数多了字幕外观；
> 冒烟多出 `Program.Tags.More` / `Program.Fixtures.Asf` / `Program.SubtitleAppearance` /
> `Program.Video.SubtitleAppearance` / `Program.RecentStreams`（第 8 / 9 / 13 / 22 项里的新段，
> **不新增步骤 / 编号**：当时是 27 个运行步骤 / 32 项检查）。
> 1.22.0 那次（2026-11-15）：产品侧多出 `Core/OggTagReader`、`Core/ApeTagReader`、`Core/MediaDescriptions`
> 1.22.0 产品侧多出 `Core/OggTagReader`、`Core/ApeTagReader`、`Core/MediaDescriptions`
> （`Core` 79 → 82 个文件；`FlacTagReader` 的 Vorbis comment / PICTURE 解析改成与 Ogg 共用），
> `PlayerEngine.DescribeCodec` 修了一个一直传错参数的问题（见 §29）；
> 冒烟多出 `Program.Tags.Ogg` / `Program.Fixtures.Ogg` / `Program.Video.Info` / `Program.Watchdog`
> （第 9 / 13 / 19 项检查里的新段，**不新增步骤 / 编号**）。
> 1.21.0 产品侧多出 `Core/SlowOpenWatch`、`MainForm.SlowOpen`（`MainForm*` 39 → 40 个文件），
> `MediaFormats` 多了 `DescribeForLog`（日志脱敏），`DurationScanner` / `MainForm.Playback` 改用脱敏；
> 冒烟多出 `Program.SlowOpen`（**第 29 项检查里的新一段**，不新增步骤 / 编号）。
> 1.20.0 产品侧多出 `Core/OnlineCache`、`Core/SecretProtector`、`Core/CrashDump`（`MainForm.OnlineLyrics` /
> `MainForm.Shell` / `MainForm.Startup` / `AppLog` / `AppSettings` / `SettingsLibrary` 接线）；
> 冒烟多出 `Program.OnlineCache`（**第 32 项检查**，第 27 个运行步骤）。
> 1.12.0 那轮产品侧多出 `Core/PlaybackCoordinator`（+`.AbLoop`）、`Core/PlaylistWorkspace`、
> `Core/HistoryService`、`Core/MediaSession`（由 `TrackLyricsSession` 改名）、`Ui/PlayerCommand`、
> `Ui/CommandBinder`、`Ui/IWindowSurfaceHost`、`Ui/WindowSurfaceController`、`Ui/VideoWindowModule`、
> `Ui/AudioWindowModule`、`Ui/MiniPlayerView`、`Ui/FullscreenModule`、`MainForm.Commands`、
> `MainForm.SurfaceHost`；冒烟多出 `Program.Commands`、`Program.MiniPlayer`、`Program.Ownership`
> （第 22～24 项检查，住在第 18～20 个运行步骤）。
> 1.13.0 产品侧没有新增文件（改的是 `MediaFormats` / `PlaybackCoordinator` / `MainForm` 那几处），
> 冒烟多出 `Program.Network`（第 25 项检查，第 21 个运行步骤）。
> 1.14.0 产品侧多出 `Core/NetworkPathImport`（含结果类型，一个文件两块），`MainForm.Playlist` 只是接线；
> 冒烟多出 `Program.NetworkFolders`（第 26 项检查，第 22 个运行步骤）。
> 1.15.0 产品侧没有新增文件（`MainForm.Playlist` 里多了"整建 / 追加"两条路），
> 冒烟多出 `Program.BigList`（**探针**，不占检查编号：`播放器_TEST_BIGLIST=1` 才跑）。
> 1.16.0 产品侧多出 `Core/DvdMenu`、`Core/PlayerEngine.Titles`、`Ui/DvdMenuInput`、`MainForm.DiscMenu`
> （`MainForm*` 37 → 38 个文件）；冒烟多出 `Program.Disc.Menu`（第 27 项检查）。
> 1.17.0 产品侧多出 `Core/MediaScan`、`MainForm.Scan`（`MainForm*` 38 → 39 个文件）；
> 冒烟多出 `Program.Scan` / `Program.Probe`（**第 28 / 29 项检查**，第 23 / 24 个运行步骤）。
> 1.18.0 产品侧没有新增文件（改的是 `MainForm.Search` 的一行、`MainForm.Playlist` 的计数、
> `Ui/CoverView` 的缓存）；冒烟多出 `Program.Sort`（**第 30 项检查**，第 25 个运行步骤）
> 与 `Program.Paint`（**探针**，不占检查编号：`播放器_TEST_PAINT=1` 才跑），`Program.BigList` 加了拆量。
> 1.19.0 产品侧多出 `Core/MetadataLoadQueue`（`Core` 74 → 75 个文件）；冒烟多出
> `Program.MetadataQueue`（**第 31 项检查**，第 26 个运行步骤），`Program.Probe` 加了
> `播放器_TEST_NETOPEN` 那段只量不判的探针。
> 数行数用 `[IO.File]::ReadAllLines`——本机的 `Get-Content` 会把无 BOM 的 UTF-8 按 GBK 读，
> 行数是错的（见维护手册坑表）。

分层名义上清楚（`Core` 与界面无关、`Ui` 是可复用零件、`MainForm*` 是装配），
**耦合点仍然是 `MainForm`**，但 1.12.0 之后它只管"接线"：

- 1.12.0 之前：设置、引擎、播放列表、历史、当前曲目、在线查找、歌词偏移、窗口形态、播放序列
  全挂在这一个对象上；partial 只做到"文件级"切分，没做到职责切分；
- 现在：窗口形态在 `Ui/WindowSurfaceController` + 三个模块，播放业务在
  `Core/PlaybackCoordinator`，命令在 `Ui/PlayerCommandCatalog` + `MainForm.Commands`，
  列表 / 会话 / 历史各有主人（§18）。`MainForm` 留下的是装配、菜单、系统集成与各功能 partial；
- 仍然存在的重复：菜单构建的"手写 Tag + 递归刷新"模式（`Ui/MenuSection` 只覆盖了两套），
  以及若干单宿主设置项没进命令目录（判据见 §18.3）。

症状不是"行数多"，而是：**加一个小功能要动很多文件、而且很容易顺坏别处**。

---

## 2. 债务清单

编号 | 债务 | 现在会怎样出事 | 方向
--- | --- | --- | ---
D1 | `MainForm` god class（9,000 行 / 81 字段） | 每个 feature 都要改 3~8 个文件；字段互相可见，改一处怕碰另一处 | P1：按职责抽服务（**已抽走 `OnlineLyricsService` / `PlaylistLibraryController` / `PerFileAdjustments`**）；**1.12.0 又把窗口形态 / 播放业务 / 命令 / 数据所有权抽走**（§18）
D2 | 测试是 9,000 行单文件、大量反射访问私有成员 | 它是安全网，却和实现细节绑死；改字段名/签名就红，"重构"反而被自己的测试挡着 | **已全部做完**：测试拆成 22 个文件；反射从 **171 处降到 1 处**（只剩框架的 `ToolStripItem.OnClick`，见第 12 节）
D3 | 按文件的调整（音画延迟 / 字幕延迟 / 歌词偏移）分散在两处"记住 / 恢复"里 | ~~三套存储~~ **前提不成立**（存储一直是同一份 `history.json`）；真实问题是两处流程各自决定"要不要落盘"，其中一处（两个延迟）落盘时机是坏的：**关掉「记住播放进度」之后，延迟调整根本不会写进 history.json**（落盘那几条路都以这个开关为前提） | **P1-4 已做**：`PerFileAdjustments` 收口"记什么、什么时候落盘"
D4 | 在线歌词的请求编排 / 懒鉴权 / 死源记忆都在窗体里 | 这段最容易出微妙 bug（本次就抓到过一次"500 导致丢密钥"），却没法单独测 | **P1-2 已做**：编排 / 缓存 / 取消 / 去重搬进 `OnlineLyricsService`（`IOnlineLookupHost` 交回结果）；"懒鉴权 / 死源记忆"本来就在 `LrcApi` 里
D5 | 菜单构建模式重复 4 份、宿主 2~3 个 | 新选项要记得在每一处同步；漏一处就是"菜单里没有" | **P2 已做一半**：`Ui/MenuSection.cs` 已用在桌面歌词与歌词偏移两套上；**1.12.0 用命令目录统一了播放 / 文件 / 视图命令的六张脸**（菜单 / 快捷键 / 工具栏 / 托盘 / 任务栏 / 卡片），单宿主设置项仍留在原地
D6 | `SaveSession` 里 20 多行"UI → 设置"手工镜像 | 每次加设置项都要记得在两处改；漏了就"重启不生效" | **P2 已做**：没有做 `SessionState` 对象（理由见第 9 节），改成用一条检查把整段镜像钉住（第 6 步 `CheckSessionMirror`）
D7 | 错误处理不统一，异常信息平时看不见 | 出了事只能靠状态栏一行字，用户报问题给不出上下文 | **P0 已做**：`AppLog` + 47 处空吞异常改成带理由的记录 + 崩溃处理器
D8 | 侧栏装配 + 章节 + 音频设备 + 信息行混在 `MainForm.Sidebar.cs`（730 行） | 想改信息行得读完整篇 | **P3 已做**：拆成 5 份（侧栏装配 243 / 元数据 291 / 均衡器 100 / 音频设备 92 / 章节 78）
D9 | 冒烟测试里两个真实输入检查依赖桌面环境（真鼠标拖动、字体样本） | 会随机变红，训练人忽略红色 | **P0 已做**：确定性样本 + 干扰检测 + 判据自检

---

## 3. 收敛顺序（每一步都要求"行为不变"）

原则：**先让安全网可信，再动结构**。顺序不能反——不然重构就是在赌。

### P0（本轮已完成）

1. ✅ **日志与错误处理**：`Core/AppLog.cs`（内存环形缓冲 500 条 + 落盘 + 1 MB 轮转 + 崩溃处理器）；
   47 处"决定不管"的异常全部换成 `AppLog.Swallowed("理由", ex)`，**空吞异常从 54 处降到 0**（只剩 `AppLog` 自己那两处：写日志失败不能再递归记日志）；
   `帮助 → 查看日志… / 打开日志文件 / 打开数据目录 / 记录诊断日志`；设置里加 `DiagnosticLog` 开关（1.20.0 起它同时管崩溃转储开关）。
2. ✅ **两处抖动检查**：字体样本改成确定性候选 + 撞车重试；真鼠标拖动加"光标是否静止"判据 + **判据自检**。
   关键是"**把夹具撞车和真 bug 分开判**"：
   - 族名压根没进应用的字体表（GDI+ 把改造过的字体并进了已装过的那个族）→ 夹具撞车，换样本；
   - 族名在表里、GDI 却把字画成别的字体 → **真 bug**，硬失败。
   变异验证：把 `RegisterForGdi` 关掉，仍然以
   `GDI 认不出导入的字体族「Zzqzzzzz」，它会把字画成「宋体」` 硬失败（不会被"跳过"掩盖）。
3. ✅ **时长扫描可诊断**：解析超时 / 失败 / 每次耗时都进日志。
4. ✅ **顺手抓出并修掉一个真 bug（时长回填竞态）**：
   扫描在构造函数里就开跑，结果可能**早于窗口句柄**回到主窗体；以前那一支是
   `if (_disposed || !IsHandleCreated) return;`——那条时长就永久丢了，界面上表现为
   **某一项一直是 `--:--`**（而且只在"扫描比建窗口快"时出现，属于抽风式复现：
   实测三次里红两次）。现在改成先攒起来，`OnHandleCreated` 时补上（和 `PlayerEngine`
   早就有的 `FlushPendingUiActions` 一个道理）。
   新增回归检查 `CheckDurationsBeforeHandle`：**刻意不碰句柄**，先把扫描跑完再要句柄，
   把那个时间窗固定下来；变异（改回直接 return）立刻以
   `时长回填检查：句柄就绪前解析好的时长丢了（0 → 0 / 3 项…）` 失败。
5. ✅ **拆测试文件**：`tools/SmokeTest/Program.cs`（9,000 行单文件）→ **22 个文件、最大 1,600 行**
   （现在 53 个文件——1.6.2 的 R3 与 R7 又拆过，见 17.4），
   按功能/检查点分文件，公共件进 `Program.Harness.cs` / `Program.Native.cs` / `Program.Fixtures.cs`
   （详见第 4 节）。纯搬家：可见性、签名、检查逻辑一律没动。
6. ✅ 顺手修掉一个一直没人看的构建问题：测试工程是 `<Nullable>disable</Nullable>` 却在用
   `string?` / `T?` 注解，全量重编译时冒出 **13 条 CS8632**（以前增量构建只编译改动文件，所以从没露头）。
   改成 `<Nullable>annotations</Nullable>`——只开"注解"上下文、不开可空性分析，与本测试无关的
   几百条可空警告不会被引进来。

**稳定性实测**：上一轮改完之后连续跑 4 次全量，**4/4 通过**；改之前 8 次里红了 3 次
（时长竞态 ×2、私有字体夹具 ×1、真鼠标拖动 ×1）。这一轮（拆测试文件）前后又各跑一次全量，
**2/2 通过**，其中一次连"真鼠标拖动"也真的跑到了（`窗口跟着走了 -60,-40`）。

### 那条"未解释的红"：已解释，并且修掉了

`歌词字体检查：垃圾文件居然被当成字体导入成功了`——曾经在约 10 次全量里红 1 次，单步连跑 15 次
也复现不了。**结论：不是夹具问题，是真 bug**（虽然影响不大）。追它的过程值得留着：

1. **先把复现条件缩到最小**：单步 `桌面歌词` 连跑 15 次 → 0 次红。说明它只在**全量**那种
   "进程里已经干过很多字体活"的状态下出现。
2. **写压力探针逼它**（临时加到第 15 步）：在同一个进程里**先真导入一个系统字体**，
   再连打 200 次垃圾文件（文本 / 全 0 / 真字体截断）。结果：
   ```
   垃圾字体压力：200 次里有 1 次被 GDI+ 接受：#15（21 字节）→ Arial
   ```
   21 字节的文本被认成了 **Arial**——也就是**刚导入的那个字体**。
   根因清楚了：**GDI+ 探测一个坏文件时会报出进程里上一个装过的字体族**
   （`PrivateFontCollection` 探测路径上的状态泄漏，不是这个文件里的东西）。
3. **后果**（真实用户能撞见的）：垃圾文件被当成"导入成功"留在字体库里，
   菜单里多出一个幽灵字体；下次启动又要为它失败一遍。
4. **修法**：碰 GDI+ 之前先看**文件头**——`FontLibrary.LooksLikeFontFile()` 认四种 sfnt 魔数
   （`0x00010000` / `OTTO` / `true` / `ttcf`，正好覆盖支持的四种扩展名）。
   确定性的判断不交给 GDI+。错误提示也直说了："这个文件不是字体文件（扩展名像，但文件头对不上）"。
5. **验证**：
   - 去掉文件头预检（变异）→ 新加的检查**确定性红**：
     `垃圾字体检查：21 字节的垃圾被当成字体导入成功了（报出来的字体族：Arial）`；
   - 加回预检 → 连跑 10 次单步 + 3 次全量，全绿。

**留下的已知容忍（如实记）**：**截断的真字体**仍然会被接受——把 `arial.ttf` 的前 32 字节或前 2KB
当字体导入，GDI+ 照样报出 `Arial`（文件头合法，所以预检放行）。这次不去管它：GDI+ 可能真的从
前缀里读到了 name 表，而且"半个字体文件"本来就不是正常输入；要做的话得自己解析 sfnt 表结构，
代价不划算。压力探针里那两种内容因此**没有**写进正式检查（只留非 sfnt 的垃圾，保证检查是确定性的）。

### P1（结构收敛，行为零变化）

按"耦合最重、且最近改动最多"的顺序抽四个服务，每次只抽一个、全量回归过再抽下一个：

1. ✅ **`TrackLyricsSession`（第一刀已落地，见第 5 节）**：当前路径 / 标签 / 歌词 / 歌词偏移 /
   标签版本号从窗体搬进 `Core/TrackLyricsSession.cs`。窗体上那 5 个字段变成 1 个 `_track`，
   平移、钳制、"这份结果还是当前这首的吗"都归会话管。
2. ✅ **`OnlineLyricsService`（第二刀已落地，见第 6 节）**：会话缓存、要不要联网的判断、取消、
   请求编排、"同一句话只说一次"搬进 `Core/OnlineLyricsService.cs`，结果通过
   `IOnlineLookupHost` 交回窗体。窗体那一份从 554 行降到 445 行，只剩菜单、对话框和"把结果画出来"。
   说明：**"懒鉴权 / 死源记忆"本来就在 `LrcApi` 里**（Core，且已有纯函数与假服务器两层检查），
   这次没有搬它，只是把编排搬走了。
3. ✅ **`PlaylistLibraryController`（第三刀已落地，见第 7 节）**：当前歌单名、未保存标记、
   抑制标记、启动提示、替换前"问哪一句 / 每个回答意味着什么"搬进
   `Core/PlaylistLibraryController.cs`；对话框与"覆盖保存"通过
   `IPlaylistReplacePrompter` / 一个委托交回去。窗体那四个字段收成一个。
4. ✅ **`PerFileAdjustments`（第四刀已落地，见第 8 节）**：三样调整的"记下来 + 什么时候落盘"收进
   `Core/PerFileAdjustments.cs`（存储仍是 `PlaybackHistory`，文件格式没动）。
   做之前先核对了 D3 的原话——"三套存储"不成立，实际是两处流程 + 一处坏掉的落盘时机。

判据：每一步之后**全量冒烟测试必须原样通过**（不允许为了通过而改断言），
且 `MainForm` 族的字段数应当明显下降。

**四刀的结果**：`MainForm` 族实例字段 **90 → 81**，四个职责各自有了独立文件
（会话 / 在线查找 / 歌单库状态 / 按文件的调整），并且四个都补了以前没有的检查
（会话的版本号时序、缓存上限与失败去重、三种询问分支、三样调整的落盘）。
字段数只降了 9 个——这次收敛要的不是行数，是"这些规则终于能被单独摆出来验"。

### P2（表现层去重）

- ✅ `MenuSection`：统一"挂宿主 → 递归按 Tag 刷新 → 一次刷全部"（见第 9 节）。
- ✅ `SaveSession` 的手工镜像：**没做** `SessionState` 对象，改成用一条检查钉住整段镜像（见第 9 节）。

### P3（收尾）

- ✅ 拆 `MainForm.Sidebar.cs`（见第 10 节）；
- ✅ 把 README 的「实现要点」整理成「架构与边界」（见第 10 节）。

**P0~P3 到此全部走完**。剩下的只有"继续减少反射"这一条长期项（见 D2 与第 4 节），
它不需要一口气做完，跟着下一次动到哪块就换哪块。

---

## 4. 测试文件拆分（P0 已完成的部分）与剩余工作

**已完成**：`tools/SmokeTest/Program.cs` 从 9,000 行单文件拆成 22 个文件（`internal static partial class Program`）；
1.6.2 的 R3 之后是 53 个（见 17.4）。

| 文件 | 装什么 |
| --- | --- |
| `Program.cs` | 入口、步骤清单、按名字筛选（其余文件都挂在同一个 partial 上） |
| `Program.Harness.cs` | 日志打印、消息泵、反射取值/调用、等待与清理 |
| `Program.Native.cs` | Win32 互操作、鼠标键盘合成、截图比对、渲染小工具 |
| `Program.Fixtures.cs` | 合成样本（WAV / PNG / JPEG / FLAC / ID3 / MP4） |
| `Program.Playback / MainForm / DurationScan / Settings / Tags / Equalizer / Sidebar / DesktopLyrics / Fonts / SingleInstance / Video / Regression / OnlineLyrics / PlaylistLibrary / LyricsOffset / Logging .cs` | 一个区域一份（多数正好对应一个可筛选的检查名） |
| `FakeLrcApiServer.cs` | 本地假 LrcApi |
| `GlobalUsings.cs` | 公共 `using`（省得 22 份文件各抄一遍） |

做法与保证：

- **只用 `partial` 加搬家**：不改可见性、不改签名、不合并/改写任何检查逻辑，
  所以"拆分本身不可能改变行为"；风险只剩"搬错位置"，由一次全量回归兜住。
- 搬家是脚本按"成员块"整体搬的，并当场自查：178 个成员块**逐行文本**与原文一一对上、
  没有内容被改写或丢失（对不上就不写文件）。
- 文件头写明这份装的是哪个检查点，`Program.cs` 里注明"具体检查在 `Program.*.cs`"。
- 剩下最大的几份是 `Program.DesktopLyrics.cs`（1,998 行）、`Program.PlaylistLibrary.cs`（1,735 行）、
  `Program.Video.cs`（1,468 行）、`Program.OnlineLyrics.cs`（1,084 行）与 `Program.Fonts.cs`（1,074 行）。
  `Program.MainForm.cs` 已经在 2026-10-17 那轮拆成 8 份（见第 17 节）；剩下这几份如果以后还要动，
  照同一个做法按"一个检查点一个文件"往下切。

拆完之后的验证（三项都过才算）：

1. **文本级自查**：178 个成员块拼回去与原文件逐行一致，没有任何内容被改写或丢失；
2. **全量回归**：19 项检查全绿（Debug 与 Release 均 0 警告 0 错误）；
3. **安全网还带电**：把 `AppLog.Swallowed` 的异常参数丢掉，第 19 步（现在住在
   `Program.Logging.cs` 里）立刻以
   `日志检查：被忽略的异常没记下类型与消息（… 已忽略：测试用的理由）` 失败，改回即绿——
   证明"搬家"没有把断言搬空。

**剩余工作**（都不阻塞 P1，但会被 P1 用到）：

1. 减小断言样板：`if (!cond) { Log(...); return false; }` 这个写法重复了三百多次。
   引入极小的 `Check.True/Equal` 之后**一次只换一个步骤**，换完立刻跑那一步；
   不为了"看起来统一"去重写没碰过的检查——那正是评审警告的"无限改动"。
2. 减少"反射访问私有成员"：**机制已经建好，并在第一个服务上试过一遍**（见第 5 节）——
   主工程加 `InternalsVisibleTo("SmokeTest")`，窗体给一个 `internal` 只读入口，
   测试改成读入口。本次换掉了 17 处反射；剩下的大头是播放列表库（`_playlist` /
   `_currentPlaylistName` / `_playlistModified`）与在线缓存（`_onlineLyricsCache` /
   `_onlineCoverCache`），跟着 P1-2 / P1-3 一起换最省事。

---

## 5. P1 第一刀：`TrackLyricsSession`（已完成）

**做了什么**：把"当前这一首"的状态从主窗体搬进 `Core/TrackLyricsSession.cs`。

| 原来（主窗体的私有字段） | 现在 |
| --- | --- |
| `_currentMediaPath` | `_track.Path` |
| `_currentTags` | `_track.Tags` |
| `_currentLyrics` | `_track.Lyrics`（未叠加偏移） |
| `_lyricsOffsetMilliseconds` | `_track.LyricsOffsetMilliseconds` |
| `_metadataToken` | `_track.BeginMetadata()` / `_track.IsCurrent(token)` |
| — | `_track.ShiftedLyrics`（平移只在这里做，侧栏与桌面歌词取同一份） |

- 会话里只有状态和纯计算；**不碰界面、不碰文件、不碰网络**，线程约定与搬家前一致
  （异步读标签的结果先丢回界面线程再写进来，所以不加锁）。
- 顺带清掉一个死成员：`internal long LyricsOffsetMilliseconds`（写了"供冒烟测试用"，
  但测试当时是靠反射读字段的，谁也没用它）。
- `MainForm` 族的实例字段：**90 → 86**（会话相关 5 个收成 1 个；测量方式：`private` 开头、
  非 `const` 的声明，不含 Designer）。

**测试这边**：新增 `SessionOf(form)` 一处入口（`((播放器.MainForm)form).Track`），
18 处 `GetPrivateField(form, "_currentLyrics" / "_currentTags" / "_lyricsOffsetMilliseconds")`
全部改成读它。以后再重命名会话内部，测试不会再红。

**新加的检查**（第 11 步，`CheckTrackSession`）：会话的三条约定——
"切歌之后上一首的标签结果必须作废"、"把结果写回会话不能顺手把自己也作废"、
"偏移钳在 ±30 秒并把真正生效的值回报给调用方"。
第一条靠界面几乎复现不出来（得让异步读标签比切歌还慢），会话是纯对象之后可以直接摆出这段时序。

**验证**：

1. 全量 19 项通过；Debug / Release 均 0 警告 0 错误；
2. 会话的那三条约定各有变异钉住：
   - `IsCurrent` 恒为 `true` → `会话版本号：切歌之后，上一首的标签结果还算当前的（旧结果会盖掉新歌的歌词）`
   - `Apply` 顺手把版本号也加一 → `会话状态：把结果写回会话之后，自己这次的结果也被当成过期的了`
   - `ShiftedLyrics` 不再套偏移 → `歌词偏移检查：侧栏歌词没跟着偏移（第一句 00:00:01）`

说一下顺序，因为它就是这个检查的由来：**先做的那次变异（`IsCurrent` 恒为 true）没有被任何检查抓住**——
也就是说"切歌之后旧结果不许盖上来"这条时序此前根本没有安全网，界面上撞见了也只会表现为
"偶尔歌词像上一首的"。于是补了 `CheckTrackSession`，再变异一次才红。
会话从窗体里独立出来之后，这条时序才有可能被稳定地摆出来测——这就是这次抽取最实际的收益。

---

## 6. P1 第二刀：`OnlineLyricsService`（已完成）

**做了什么**：把在线歌词与封面的"决定与编排"从 `MainForm.OnlineLyrics.cs` 搬进
`Core/OnlineLyricsService.cs`，结果通过 `IOnlineLookupHost` 交回窗体。

| 原来（窗体里的私有成员） | 现在 |
| --- | --- |
| `_onlineLyricsCache` / `_onlineCoverCache`（两个字典） | 服务里的两份缓存（`StoreLyrics` / `TryGetLyrics` / `Clear…`） |
| `OnlineLyricsCacheLimit` / `OnlineCoverCacheLimit` | 服务上的常量（搬过去的同时加了 `Decide` / 上限 / 去重的检查） |
| `QueueOnlineLookup` 里那串 `&&`（缺不缺歌词 / 封面） | `_online.Decide(path, tags, lyrics)`（外挂封面由窗体用一个委托告诉它） |
| `_onlineLookupCts` + `CancelOnlineLookup` | `_online.Cancel()`（取消源不再挂在窗体上） |
| `RunOnlineLookupAsync` 的 80 行编排 | `_online.LookupAsync(request, endpoint, host)` |
| `_lastOnlineReport` + `ReportOnline` | `ShouldReport(message)`（同一个判断，但可以单独验） |

界面的部分一行没搬：菜单、地址 / 密钥对话框、侧栏与桌面歌词的刷新、状态栏，都留在窗体，
由显式实现的 `IOnlineLookupHost` 接上（`IsAlive` / `Post` / `Status` / `ApplyLyrics` / `ApplyCover`）。

- `MainForm.OnlineLyrics.cs`：**554 → 445 行**（编排走了，注释留下了）；`MainForm` 族实例字段 **86 → 83**。
- 一处**故意**的差异，写在这里免得以后被当成"纯搬家"：缓存原来是在线程池续体里写、界面线程里读，
  没有任何同步；搬进服务时加了锁。锁不改变可观察的行为，只是把那点理论上的竞态去掉了。
- 线程约定照旧：`LookupAsync` 的续体在界面线程上跑（装了同步上下文时），`host.Post` 是第二道保险。

**测试这边**：新增 `SettingsOf(form)` / `OnlineOf(form)` 两个入口，
`GetPrivateField(form, "_settings")`（2 处）与 `ClearField(form, "_onlineLyricsCache" / "_onlineCoverCache")`
（13 处）全部换成读入口，另有 2 处 `_settings`。累计换掉 33 处反射（P1-1 18 处 + 这次 15 处）。

**新加的检查**（第 16 步，`CheckOnlineServicePure`）——服务独立之后才摆得出来的三样：

1. **缺什么算得对**：歌词空 / 内嵌封面 / 目录里的外挂封面 / 缓存里已有，四种组合都验一遍；
2. **缓存到上限会整体清掉**：歌词 200 条、封面 20 条 —— 这条以前完全没人测，
   真出问题只会表现为"听一晚上内存慢慢涨"；
3. **同一句话只说一次**：同一条失败原因不重复报，换一条要报，**拿到新东西之后同一条要重新允许报**
   （否则一句"没找到"会被永远压住）。

**验证**：全量 19 项通过；Debug / Release 均 0 警告 0 错误。四组变异全部被钉住：

- `Decide` 不看缓存 → `在线服务：缓存里已经有歌词了还说要查（歌词 True / 封面 True）`
- 歌词缓存不封顶 → `在线服务：歌词缓存到上限之后没有清掉旧的（现在 201 条）`
- 去重判断改成恒报 → `在线服务：同一条失败原因报了两遍（切歌时会刷状态栏）`
- 拿到新东西后不清"上次报过什么" → `在线服务：拿到新东西之后，同一条失败原因就不报了（应当重新算）`

最后一条第一次写的时候**没被抓住**（因为我在"拿到新东西"之前先问了另一条原因，
那条路径本来就该报）。把顺序改成"同一条 → 再问一次"之后才红。这属于检查自己的漏洞，
记在这里：**变异没抓住，先怀疑检查写错了，别急着说"这段不重要"**。

---

## 7. P1 第三刀：`PlaylistLibraryController`（已完成）

**做了什么**：把歌单库的状态与规则从 `MainForm.Playlists.cs` 搬进
`Core/PlaylistLibraryController.cs`。

| 原来（窗体里的私有字段 / 方法） | 现在 |
| --- | --- |
| `_currentPlaylistName` | `_playlists.CurrentName` |
| `_playlistModified` | `_playlists.Modified` |
| `_suppressPlaylistModified` | `_playlists.SuppressModified` |
| `_playlistLibraryWarning` | `_playlists.StartupWarning` |
| `MarkPlaylistModified` 的三条 return | `MarkModified()`：返回"要不要刷界面" |
| `PlaylistHeaderPrefix` 的三元表达式 | `HeaderPrefix` |
| `IsCurrentPlaylist` | `IsCurrent(name)`（不区分大小写的规则跟着走） |
| `ApplyPlaylistLibrarySettings` 里的"名字还在不在" | `RestoreFrom(savedName, exists)`（`PlaylistLibrary.Exists` 由窗体传进去） |
| `ConfirmReplacePlaylist` 的三段 `MessageBox` + 判断 | `PromptForReplace(项数)` + `ConfirmReplace(..., 保存委托, 询问者)`；**对话框留在窗体** |

分工：**控制器不碰磁盘、不碰界面**，只回答"现在算不算有改动""该问哪一句""这个回答意味着什么"；
窗体负责弹对话框（`MessageBoxReplacePrompter`，文案都在那儿）、写设置、刷标题与按钮提示。
"覆盖保存"是作为一个 `Func<bool>` 传进去的，所以"保存失败就别继续替换"这条能单独验。

- `MainForm` 族实例字段：**83 → 80**。
- 说清一件事：`MainForm.Playlists.cs` 本身 **704 → 714 行，没有变短**——
  搬走的是状态与规则，搬进来的是那个集中放对话框文案的 `MessageBoxReplacePrompter`。
  这次动的是"规则能不能单独验"，不是行数。

**测试这边**：`GetPrivateField(form, "_currentPlaylistName" / "_playlistModified")`（8 处）换成
`PlaylistsOf(form)`；顺手给 `_playlist`（播放列表模型，这次没搬家）加了
`internal Playlist Playlist`，测试也不用再挖它。

这三刀合起来：测试侧的反射调用从 **99 处降到 57 处**（42 处换成了只读入口；
其中 4 对"清两份缓存"的调用还合并成了一次 `Clear()`，所以新入口的调用点是 38 个）。

**新加的检查**（第 17 步，`CheckPlaylistLibraryState`）——以前只能连着真窗体验，还只能验到
"有 / 没有未保存标记"这一层，现在这几条都能直接摆出来：

1. **未保存标记的规则**：还没对应歌单不标、关联后第一次改动才标、已经标过不用再刷、
   **恢复会话期间不许标**（否则重启一次歌单就平白变成"已修改"）、没对应歌单时标记必须清掉；
2. **启动时那份歌单不见了**：清掉关联 + 留一句话（静默少一个关联，用户只会以为程序忘了）；
3. **替换前问哪一句**：空列表不问、有改动问"要不要先保存"、内容都在磁盘上就别多问、
   没存过的列表要提醒；
4. **三种回答各走一遍**（用假的询问者，不弹模态）：先保存再继续 / 不保存直接换 / 取消；
   **以及"保存失败就不能继续换"**——真出问题就是用户的改动没了。

**验证**：全量 19 项通过；Debug / Release 均 0 警告 0 错误。四组变异全部被钉住：

- `MarkModified` 不看抑制标记 → `歌单状态：恢复会话期间还是标了「未保存」（重启后歌单会平白变成已修改）`
- `SetCurrent` 不按"有没有对应歌单"收敛标记 → `歌单状态：没有对应歌单却留着「未保存」标记`
- `ConfirmReplace` 忽略"保存失败"→ `歌单状态：保存失败却照样把列表换掉了（用户的改动没了）`
- `PromptForReplace` 有对应歌单也问"还没存过" → `歌单状态：内容都在磁盘上还多问一句`

第三条第一次写变异时把 `saveCurrent()` 整个删了，结果被更前面的那句断言先拦住
（"选了「先保存」却没保存"）——**红了，但没红在我想验的那条**。改成"照常调用、只忽略返回值"
之后才精确红在该红的地方：变异要打到那条规则本身，不能顺手把别的也一起改坏。

---

## 8. P1 第四刀：`PerFileAdjustments`（已完成，但先纠正了前提）

**先说结论**：D3 原话是"同一概念有两三处实现……**三套存储**"，这句是错的。
动手前核对了存储层：三样调整（音画延迟 / 字幕延迟 / 歌词偏移）从一开始就存在
**同一个 `PlaybackHistory` 记录、同一个 `history.json`** 里，没有三套存储。
按原话去"合并三套存储"会是一场凭空的重构。

真实的债只有两条，都不大，但第二条是真 bug：

1. 两处"记住 / 恢复"流程各写一遍：延迟一份（`RememberDelays` / `RestoreDelaysForCurrentMedia`）、
   歌词偏移一份（`ApplyLyricsOffset` / `RestoreLyricsOffsetForCurrentMedia`）。
2. **落盘时机是坏的**：歌词偏移改一次就 `SaveInBackground()`，两个延迟却只等定时器——
   而那个定时器（以及切歌 / 退出时的落盘）全都以**「记住播放进度」这个开关为前提**。
   于是关掉「记住播放进度」之后，用户调的音画 / 字幕延迟**一次都不会写进 history.json**
   （重启回到 0）。那个开关管的是"要不要记播放进度"，跟"要不要记住我调好的延迟"没有半点关系。

**做了什么**：新增 `Core/PerFileAdjustments.cs`，作为"按文件记住的调整"的唯一落点：

| 原来 | 现在 |
| --- | --- |
| `_history.RecordDelays(path, 音, 字)`（不落盘） | `Adjustments.RecordDelays(path, 音, 字)`（**改一次就落盘**） |
| `_history.RecordLyricsOffset(path, ms)` + `SaveInBackground()` | `Adjustments.RecordLyricsOffset(path, ms)` |
| `_history.TryGetDelays(...)` + `_history.TryGetLyricsOffset(...)` | `Adjustments.Get(path)` → `TrackAdjustments`（三样一次拿到） |

- 存储、文件格式、`PlaybackHistory` 一行没动；变的只是"谁来记、什么时候落盘"。
- `MainForm` 族实例字段 80 → 81（多了一个 `_adjustments`，但它替掉了散落各处的落盘判断）。
- **代价写在这里**：调整变成"每改一次就排一次后台写"。连按热键时 `SaveInBackground` 会合并
  （已经有一次写在路上就直接返回，变化由下一次调用带走），所以不会写爆；但一次调整的序列化
  仍在调用线程上做（几毫秒）。歌词偏移早就是这个行为了，这次只是让两个延迟跟它一致。

**测试这边**：新增 `CheckPerFileAdjustments`（第 8 步）——这三样以前**一条检查都没有**
（歌词偏移有几条，两个延迟是零）。现在验：

1. 三样**各记各的**、不会串到别的文件；
2. **读不建壳**：读一个没记过的文件不会凭空多出记录（否则"最近播放"会被读操作污染）；
3. 网络流不记、空路径不炸（和播放进度同一条规矩）；
4. **「清除最近播放」不碰这三样**（以前只对歌词偏移验过，延迟没验）；
5. **改一次就已经落盘**：刻意不调 `Save()`，只等后台那次写 —— 这条钉的就是上面那个真 bug。

**验证**：全量 19 项通过；Debug / Release 均 0 警告 0 错误。三组变异全部被钉住：

- 记延迟之后不落盘（回到等定时器的老样子）→ `按文件调整：改了延迟没有马上落盘（等定时器的话，用户当场关程序就丢了）`
- 「清除最近播放」连调整一起清掉 → `按文件调整：「清除最近播放」把音画 / 字幕延迟也清掉了（0 / 0）`
- 读的时候把音画 / 字幕延迟串了 → `按文件调整：A 的音画 / 字幕延迟没记对（-250 / 150 / 歌词 0）`

**一个过程记录**（值得留着）：这组检查第一次跑就红了，报的是"「清除最近播放」把歌词偏移也清掉了"。
第一反应是"抓到一个 bug"，但查下去发现是我**检查写错了**：`SaveInBackground` 在已有一次写入在路上时
会直接返回（变化留给下一次），所以"连着记两笔、只等第一笔落盘"时，第二笔本来就还没落地——
这是设计好的合并写，不是 bug。改法是把语义断言放回**纯内存**的 `PlaybackHistory` 上，
磁盘只用来验"改一次就落盘"这一条。
**顺序很重要：检查红了先分清是代码错还是检查错**，两边都可能是错的。

**顺带记下的另一条**（**1.9.0 已修，A4**）：`CommitHistory` / `FlushHistory` 以
`ResumePlayback`（「记住播放进度」）为开关，关掉之后这几个函数整个早退——连"顺手把别的状态落盘"
也一起不做了。当时的判断是"这个开关的语义（'不记进度' vs '什么都不写'）值得单独理一遍"，
1.9.0 就是理这一遍：开关只决定记不记位置，`PlaybackHistory.MarkPlayed` 单独记"最近播过"，
三个入口不再早退（见 `docs/1.9.0计划.md` 的 A4）。

---

## 9. P2：菜单去重与退出镜像（已完成）

### 9.1 `Ui/MenuSection.cs`：一套项、多个宿主、一起刷

一个 `ToolStripItem` 只能有一个父级，所以同一个功能在「视图」菜单、右键菜单、托盘里是
**三套独立的对象**。以前每个功能都自己写三件事：建项、按 Tag 递归刷新、再手写一段
"把这三四个宿主都刷一遍"——漏一处就是"从某个入口进去勾不对"，而且只有走那个入口才看得见。

现在把后两件事收进 `MenuSection`：`Attach(宿主)` 挂进来（展开 / 弹出前自动刷自己那一份），
`Refresh()` 一次刷全部，递归进子菜单（颜色、字体那些子菜单挂在下层）。
**"怎么按当前状态刷一项"仍然由各功能提供**——那部分每套规则都不一样，不该硬凑成通用的。

| 用上了 | 效果 |
| --- | --- |
| 桌面歌词（3 个宿主：视图子菜单 / 桌面歌词右键 / 托盘） | 删掉 `RefreshDesktopLyricsMenuChecks` 的递归 + `SyncDesktopLyricsChecks` 里 6 个 `if (宿主 != null)`，改成 `_desktopLyricsSection?.Refresh()` |
| 歌词偏移（3 个宿主：视图子菜单 / 侧栏歌词右键 / 桌面歌词右键） | 删掉 `RefreshLyricsOffsetItems` 的递归与 3 处 `DropDownOpening`/`Opening` 挂钩 |

**没动的两处**（不为统一而统一）：在线歌词只有 1 个宿主，抽出来只是多一层；
歌单库是"每次展开重建"（名单会变），和"刷新已有项"不是一回事，硬塞进同一个抽象会更难读。

### 9.2 `SaveSession` 的镜像：不做 `SessionState`，改成钉住它

D6 的原话是"每次加设置项都要记得在两处改；漏了就重启不生效 → 抽 `SessionState`"。
核对之后决定**不抽**：

- `SaveSession`（界面 → 设置）和 `ApplySettings`（设置 → 界面）本来就是两个方向，
  把它们塞进一个状态对象**不会**消掉"两处都要改"，只是把其中一处挪了个地方；
- 真要"加字段不可能忘"，得上"名字 → 取值 / 写值"的绑定表（反射或一堆 lambda），
  二十来个设置项换来一层间接——这正是"为分层而分层"。

真正能治那个失败方式的是**让"忘了"当场变红**。所以加了第 6 步的 `CheckSessionMirror`：
真窗体上摆一套和默认明显不同的状态（音量 42、静音、置顶、侧栏停在「媒体信息」、窗口 1280×800、
分隔条挪一下、播放列表 3 项并选中第 3 项），关窗走完整 `FormClosing`，再从 `settings.json`
读回来逐项比对；**验完把设置还原**，免得影响后面十几步。
只验不依赖真实媒体的项——速率与纵横比要真的在放才有意义，那两项由第 13 步在真视频上验。

**验证**：全量 19 项通过；Debug / Release 均 0 警告 0 错误。

- 菜单：第 15 步（托盘菜单 / 歌词字体菜单）、第 18 步（偏移菜单）都照旧通过。
- 镜像：两组变异钉住——
  - 从 `SaveSession` 删掉 `_settings.Volume = trackVolume.Value;` → `会话镜像检查：音量没写进设置（设 42，写出来 80）`
  - 删掉 `_settings.SidebarPage = sidebarPanel.ActiveTab;` → `会话镜像检查：侧栏停在的页没写进设置（写出来 Lyrics）`

### 9.3 顺手补的一个安全网：反射空转要红

改菜单时踩到一件事：测试里有一句 `CallPrivate(form, "RefreshLyricsOffsetItems", ...)`，
我把它并进 `MenuSection` 之后这个方法没了——**调用静默失败，检查照跑**，
断言读到的是旧文字，报出来像是"功能坏了"。

这是安全网本身的漏洞：**反射调用找不到目标方法时，等于那条断言什么都没验**。
现在 `InvokePrivate` / `CallPrivate` 找不到方法会记一笔（日志里也留一条），
**收尾时只要有哪怕一处，整轮直接判失败**：

```
SMOKE TEST FAILED：有 1 处反射调用没找到目标方法（那些断言等于空转，多半是内部方法改了名）
```

验证方式是临时插一句不存在的调用：第 19 步自己照样绿，整轮以那句话失败——正是想要的：
**绿要绿得有意义**。顺带把那个被反射调的私有方法换成了有名字的入口
`form.RefreshLyricsOffsetMenu()`，以后改名由编译器管。

---

## 10. P3：拆 `MainForm.Sidebar.cs` + README 重组（已完成）

### 10.1 `MainForm.Sidebar.cs` 730 行 → 5 份

那个文件里混了四件不相干的事（横幅其实早就把它们分开了，只是一直在同一个文件里）。
按横幅切开，做法与拆测试文件时一样：**按成员整块搬、搬完逐字自查**（46 个成员，对不上就不写文件）。

| 文件 | 行数 | 装什么 |
| --- | --- | --- |
| `MainForm.Sidebar.cs` | 243 | 侧栏装配与布局：显示 / 隐藏、宽度与分隔条、视图菜单里那几项 |
| `MainForm.Metadata.cs` | 291 | 曲目元数据：异步读标签 / 歌词、回填侧栏与桌面歌词、「媒体信息」页 |
| `MainForm.Equalizer.cs` | 100 | 「播放 → 均衡器」 |
| `MainForm.AudioDevice.cs` | 92 | 「播放 → 音频输出设备」 |
| `MainForm.Chapters.cs` | 78 | 「播放 → 章节」 |

`MainForm*` 这一族从 14 个文件变成 18 个，最大的单文件仍是 `MainForm.cs`（2,234 行）。
搬的时候顺带发现脚本的两个盲点：**没有初始化器的字段**（`private ToolStripMenuItem? _x;`）
与**块体属性**（`private int SidebarDockedWidth { get { … } }`）都提取不出名字——
补上兜底分支才跑通；这也说明那套"按成员块搬"的脚本只处理了自己见过的东西。

### 10.2 README：「实现要点」→「架构与边界」

原来是一个 1,104 行、40 个小节的**平铺**清单，顺序基本是"当初踩坑的时间顺序"——
想查"菜单为什么不释放"得从头翻。现在按领域分成 9 组（播放与内核 / 列表与搜索 /
内容 / 界面布局 / 自绘排版 / 健壮性与交互 / 系统集成 / 数据与文件 / 构建部署与测试），
每组一句导读，组内小节降为 `####`；**正文一个字没改**（脚本搬完自查：40 个标题一个不少、不重复）。

末尾补了一节 **「边界：明确不做的事」**——把评审点名的那几条（不加媒体库 / DLNA / 翻译 /
滤镜 / 皮肤、不引 DI 容器、不为分层而分层、不为测试改产品行为）写成读者能看到的正面声明，
并在节首指向 `docs/ARCHITECTURE.md`（内部债务清单在那儿）。

**验证**：全量 19 项通过；Debug / Release 均 0 警告 0 错误
（这一节只动了文件划分与文档，没有改任何行为——但照规矩还是整轮跑了一遍）。

---

## 11. 收尾验证：干净树 + 逼那条未解释的红

### 11.1 干净树验证（删 bin/obj 从零构建）

| 项目 | 结果 |
| --- | --- |
| 主工程从零构建 | 13 秒，0 错误 |
| 测试工程从零构建 | 0 警告 0 错误 |
| 输出目录 | **102.5 MB / 437 个文件**，`libvlc` 下**只有 `win-x64`**（"只带一套原生库"仍然生效） |
| 全量冒烟测试 | 19 项通过 |

**它当场抓出一个我自己埋的缺陷**：P2 加的「会话镜像」检查把临时文件写在
`smoke-tags\session-N.mp3`，而那个目录是**第 9 步**建的，这条检查在**第 6 步**跑——
新克隆的树上根本没有这个目录，于是整步以
`DirectoryNotFoundException: ... smoke-tags\session-1.mp3` 失败。
**它以前一直是绿的，只是因为工作目录里留着上一次跑出来的 `smoke-tags`。**

改法：那三个文件直接写在程序目录下（和 `smoke-tone.wav`、`import-source.ttf` 那些一样），
不借别人的目录。改完再删一遍 bin/obj 重来：**全绿**。

顺带排查了同类的"偷偷依赖前面步骤留下的目录"：`smoke-tags` 的使用者只有第 9 步（创建者）
与第 11/15/18 步——后三个都声明了 `Needs "标签与歌词"`，会被筛选机制自动带上 ✓。
还有一处按文件记住调整的检查用的是"只是当键用的路径"，顺手把注释写清楚了。

### 11.2 两条环境说明（都不是代码问题）

- **离线构建会冒一条 `NU1900`**（"获取包漏洞数据时出错：无法加载源 nuget.org"）。
  它来自 restore，而且会被**缓存进 `obj/project.assets.json`、之后每次构建都重放**——
  所以"删掉 obj 从零构建"之后才第一次见到它（这也解释了为什么之前一直是 0 警告）。
  离线时用 `dotnet restore -p:NuGetAudit=false` 再构建，就回到 **0 警告 0 错误**
  （实测 Debug / Release 都是）；有网的机器上不会出现。**代码本身一直是 0 警告。**
- 干净树构建会重新把 libvlc 复制一遍（约 101 MB），所以"删 bin 重来"不是零成本的，
  但值得在发版前做一次——本次就是它抓到了上面那个缺陷。

---

## 12. 收尾：拆 `MainForm.cs` + 把测试里的反射去干净（已完成）

### 12.1 `MainForm.cs` 2,233 行 → 11 个文件

最后那个大文件按职责切开（做法与拆 `Sidebar` 一样：按成员整块搬 + 逐字自查，118 个成员）：

| 文件 | 行数 | 装什么 |
| --- | --- | --- |
| `MainForm.cs` | 155 | 字段与构造（其它都是它的 partial） |
| `MainForm.Startup.cs` | 381 | 接线、把设置铺到界面、窗口位置恢复、会话恢复、命令行文件 |
| `MainForm.Shell.cs` | 390 | 状态栏一行字、窗口标题、快捷键说明与关于、诊断菜单、退出与保存会话 |
| `MainForm.Playback.cs` | 320 | 播放 / 暂停 / 上下曲、进度、音量、速率、循环、画面比例 |
| `MainForm.SystemIntegration.cs` | 251 | 托盘与任务栏按钮、全局媒体键与桌面歌词热键、`WndProc` |
| `MainForm.Layout.cs` | 196 | 全屏进出、播放列表面板显隐、置顶 |
| `MainForm.Files.cs` | 190 | 打开文件 / 文件夹 / 串流、保存与载入列表、截图、拖放 |
| `MainForm.Shortcuts.cs` | 181 | `ProcessCmdKey` 与"打字的地方要让出按键" |
| `MainForm.Subtitle.cs` | 113 | 字幕文件、关字幕、音视频轨菜单 |
| `MainForm.EngineEvents.cs` | 108 | 引擎状态 / 结束 / 错误 / 轨道变化 |
| `MainForm.UiTimer.cs` | 93 | 界面计时：进度条与音量条同步 |

`MainForm*` 从 18 个文件变成 28 个，最大的是 `MainForm.DesktopLyrics.cs`
（当时 747 行；**2026-10-17 复核为 849 行**，它一个文件就是一个功能，那一轮没有动它）。

### 12.2 测试里的反射：171 处 → 1 处

**目标定成"不反射自家代码"**（原来的 57 只是其中一类，全量清点是 171 处）。做法两条：

1. **产品侧给有名字的入口**（`InternalsVisibleTo("SmokeTest")` 已就位）：
   - 只读属性：窗体上的 `DesktopLyricsWindow` / `TrayDesktopLyrics` / `MenuDesktopLyrics` /
     `MenuLyricsOffset` / `MenuOnlineLookup` / `MenuFilePlaylists` / `MenuHelp` / `MenuViewLog` /
     `SidebarWindow` / `StatusText`；控件上的 `Document` / `ThemeAccent` / `Hovering` /
     `StealsFocusOnShow`（桌面歌词窗口）、`OffsetHint`（歌词视图）、`Cover`（封面视图）、
     `Result`（歌单窗口）。
   - 原来 `private` 的方法改成 `internal`：`LoadTrackMetadata` / `ApplyMetadata` / `BuildInfoRows` /
     `AdjustLyricsOffset` / `ResetLyricsOffset` / `SetLyricsFont` / `SetDesktopLyricsEnabled` /
     `SetDesktopLyricsLocked` / `EnsureLyricsFontItems` / `SetMute` / `SaveCurrentListToPlaylist` /
     `OverwriteCurrentPlaylist` / `SetCurrentPlaylist` / `SwitchToNewPlaylist` /
     `RebuildPlaylistLibraryMenu` / `TryLoadPlaylist` / `LookupCurrentTrackOnline` /
     `RefreshOnlineLookupMenu` / `EnterFullscreen` / `ExitFullscreen`、`LyricsView.EnsureLayout` /
     `TimeTipTextFor`、`OnSliderChanged`、`LoadSelected`、`PlayerEngine.SetState`。
   - 只能 `protected override` 的那两个（`ProcessCmdKey` / `WndProc`）给了**动作型入口**：
     `ProcessShortcut(Keys)`（"把一次按键喂进来"）与 `ProcessWindowMessage(ref Message)`。
   - 五个对话框的**私有构造函数改成 `internal`**：它们本来就只给静态 `Show(...)` 工厂用，
     测试要的正是"造出来但不模态显示"。
2. **测试侧跟着改成强类型**：`Form` 形参换成 `播放器.MainForm` / `DesktopLyricsWindow`，
   于是 `window.CurrentText`、`view.OffsetHint`、`dialog.Result.LoadName` 都是编译期检查的。
   顺手删掉 5 个反射小工具（`GetPrivate` / `SetProperty` / `GetPrivateField` / `ClearField` /
   `InvokePrivate` / `CallPrivate`）和那个"反射空转就判失败"的守卫——**这类调用已经没有了**。

**唯一留下的一处**：`Program.Native.cs` 点菜单用的 `ToolStripItem.OnClick`。菜单没展开时
`PerformClick()` 是空操作，只能这样点，而且它是**框架的** protected 方法——这属于"必要的框架反射"，
不是"反射自家实现"，注释里写清了。

**验证**：全量 19 项通过；Debug / Release 均 0 警告 0 错误。换完反射之后抽查变异，
确认断言没变成空转（**改了调用写法，牙可能一起没了**）：

- `DesktopLyricsWindow.CurrentText` 恒为常数 → `桌面歌词检查：显示「x」/「第二句」，期望「第一句」/「第二句」`
- `Locked` 的 getter 恒为 false → `桌面歌词检查：先把歌词锁上没成功，验不了解锁热键`

一个小教训：第二次变异**改动压根没生效**（缩进猜错，`Replace` 没命中），于是"测试通过"了。
**变异没红，先确认变异真的写进去了**。

---

## 13. 一次界面收敛：把「保存 / 加载播放列表」并进歌单菜单

> 这一节是唯一一次"动界面"的改动（用户直接点的名），不属于前面 P0~P3 的搬家清单；
> 记在这里是因为它同前面几节一个规矩：**先量出现状，再改，再用变异证明牙还在**。

**动手前的问题**：同一个动作有两个入口，而且**两边的"载入"语义还不一样**——

| | 保存 | 载入 |
| --- | --- | --- |
| 文件菜单（`Ctrl+S` / `Ctrl+L`） | 存到**任意位置**的 m3u | 从 m3u **追加**进当前列表 |
| 「我的歌单」子菜单 | 存进**歌单库**（固定目录、有名字、可覆盖 / 改名 / 删除） | 点一行**替换**当前列表（会先问一句） |

菜单上没有任何提示告诉你该用哪个；两个"载入"一个追加一个替换，点错一次就是
"列表多出一倍"或者"当前列表没了"。歌单菜单还挂在三个宿主上（文件菜单 / 播放列表右键 /
工具栏按钮），而保存与载入只在文件菜单里。

**改法**：并成 `文件 → 播放列表` 一个子菜单（三个宿主共用同一份重建逻辑，所以一次全改到），
里面用分隔线分成两段：

- **歌单库**：打开歌单窗口 / 新建空歌单 / 保存当前列表为歌单（`Ctrl+S`）/
  覆盖 / 重新载入 / 重命名 / 删除 / 一首一行 / 打开歌单文件夹
- **m3u 文件**：从 m3u 文件**追加**（`Ctrl+L`）/ 从 m3u 文件**替换当前列表** /
  另存为 m3u 文件（`Ctrl+Shift+S`）

顺带修掉的几处毛糙：

1. **语义写进菜单名**——追加和替换是两个菜单项，不再靠猜；
2. 空列表时「保存为歌单 / 另存为 m3u」都**点不动**，而不是点下去才弹一句"没有内容"；
3. 另存为的默认文件名跟着当前歌单（`歌单A.m3u`），不再永远是 `播放列表.m3u`；
4. `Ctrl+S` 回归"保存这个列表"的直觉（进歌单库），存到任意位置让给 `Ctrl+Shift+S`；
5. 提示语里的菜单名跟着改（`可在「播放列表」菜单里切过去`），工具栏按钮的 tooltip 前缀
   从「我的歌单：」改成「歌单：」。

**行为上刻意保留的**：m3u 的**追加不去重**（同一个文件在列表里出现两次是合法用法）；
用一个外来 m3u **替换**当前列表时，当前歌单的**关联留着**、内容标成「未保存」——
想把它收进歌单库接着点「覆盖保存」就行，不想要就点「重新载入」退回原来那份。

**拆出来的两个可测入口**：`MainForm.LoadPlaylistFromFile(path, replace)` 和
`MainForm.SavePlaylistToFile(path)`——对话框只负责选文件，逻辑都在它们身上，
于是冒烟测试能直接把"追加 / 替换"两条语义各跑一遍，不用去点模态窗口。

**验证**：第 17 步加了菜单形状（文件菜单下不再单挂那两项、追加与替换分列、
菜单上的快捷键提示与 `MainForm.Shortcuts.cs` 里真正接的键一致、空列表时保存两项点不动）
+ m3u 往返（另存为写出的条目数、追加不去重、替换整个换掉且关联留着并标「未保存」）。
两个变异都按预期变红：

- 「另存为」在空列表时也点得动 → `列表空着，「保存为歌单 / 另存为 m3u」还能点`
- 把追加与替换的语义对调 → `追加没把条目并进来（5 项，期望 10…）`（状态栏里那句
  `已用这个 m3u 替换当前列表：5 项` 直接把"它走了哪条路"摊在报错里）

一处**没有自动化覆盖**，要说清楚：`Ctrl+S` 现在接"保存为歌单"（弹输入框问名字）、
`Ctrl+Shift+S` 接另存为对话框、`Ctrl+L` 接选择框——三条都要开模态窗口，冒烟测试驱动不了。
这几条靠"菜单上的显示字符串 + 实际接键的 switch 分支在同一次改动里一起改"来保证，
测试只钉住了前者的字符串。

---

## 14. 边界：不做什么

- **不重写**、不做大爆炸式改造；每一步都要求"行为不变 + 全量回归通过"。
- **不引 DI 容器 / MVVM 框架**：单窗口本地播放器，收益不抵学习与调试成本。
- **不为分层而分层**：要削的是耦合与重复，不是行数。
- **这段时间不加新功能**。评审里那句"再加 NAS 媒体库、DLNA、歌词翻译、视频滤镜、皮肤"的警告成立：
  复杂度一旦超过架构承受能力，8 分就会掉到 6 分，而且再也回不去。

---

## 15. 每个改动的验收方式（本项目一直在用的做法）

> 这一节现在有了一条命令的版本：`tools\release-check.ps1`（Debug + Release 构建 + 全量 39 个运行步骤 / 44 项检查 + 摘要）。
> 维护期的规矩、已知问题的分诊与发版纪律见 [docs/维护手册.md](维护手册.md)。

1. **全量冒烟测试**：`dotnet build 播放器.csproj -c Debug` → `dotnet build tools\SmokeTest\SmokeTest.csproj -c Debug`
   → `cd bin\Debug\net10.0-windows10.0.19041.0 && dotnet SmokeTest.dll`（39 个运行步骤 / 44 项检查，跑完会清掉临时数据目录）。
2. **Debug / Release 都要 0 警告 0 错误**（离线时 RESTORE 会带一条缓存下来的 NU1900，见第 11 节末尾的环境说明）。
3. **变异验证**：新加的检查必须"改坏了就会红"。做法是把被测行为临时改错，
   确认测试以一句具体的错误失败，然后改回来。例：
   - 把 `LyricsDocument.Shifted` 的减号改成加号 → `提前之后的时间不对（…）`
   - 让歌词被同步器不再过滤视频 → `视频也去要歌词 / 封面了（请求数 53 → 55）`
   - 去掉"新建歌单不覆盖同名" → `同名新建没有报错，把已有歌单覆盖了`
   - 关掉 GDI 字体注册 → `GDI 认不出导入的字体族「Zzqzzzzz」，它会把字画成「宋体」`
   - 会话的 `IsCurrent` 恒为 true → `会话版本号：切歌之后，上一首的标签结果还算当前的`
   - 记完延迟不落盘 → `按文件调整：改了延迟没有马上落盘（等定时器的话，用户当场关程序就丢了）`
   - 让「另存为 m3u」在空列表时也点得动 → `列表空着，「保存为歌单 / 另存为 m3u」还能点`
   - 把 m3u 的追加与替换语义对调 → `追加没把条目并进来（5 项，期望 10…）`
   - 让网络路径在探测回来之前就打开 → `探测还没回来就已经打开了媒体——等于没等结果`
4. **发版前做一次干净树验证**：删掉 `bin` / `obj` 从零构建 + 全量跑一遍。
   本次就是它抓到了"某条检查偷偷依赖上一步留下的目录"（见第 11 节）。
5. **外部输入不假装通过**：环境做不到的事情（合成不了鼠标输入、连不上外网）
   要在日志/输出里说清楚"这一条跳过了"，而不是伪装成通过。

---

## 16. 记录：一次用户点名的功能（设置方案）

> 第 14 节写着"这段时间不加新功能"。这是那条边界上一次**明确记下来的例外**：
> 用户直接点名要的（"添加可以保存多个设置文件"）。既然要做，就照旧走完本项目的规矩——
> 全量冒烟（这一轮从 19 步变成 **20 步**）+ 至少一个"改坏了就会红"的变异 + Debug / Release 零警告。

**动手前先问清的三件事**（括号里是用户选的）：

1. 做成什么形态 →（方案库 + 从文件导入 / 导出：和「播放列表」一个套路）；
2. 一份方案装什么 →（完整设置，但**载入时能在选项里挑要加载哪几组**）；
3. 载入之后怎么算 →（引入"当前方案"概念，**改动自动写回**）。

**实现落点**：

| 文件 | 干什么 |
| --- | --- |
| `Core/SavedName.cs` | 从 `PlaylistLibrary` 抽出来的名字规则（非法字符指名道姓、Windows 保留名、结尾点号、自然排序）。**歌单库与方案库共用一套**——否则会出现"歌单叫 CON 会被挡、方案叫 CON 却存下去了" |
| `Core/SettingsProfile.cs` | 7 组共 98 项的清单 + **按组用 JSON 合并**（不是 98 个属性逐个赋值：那样漏一个没人发现）+ 覆盖率自检（`UncoveredProperties` / `UnknownProperties`） |
| `Core/SettingsLibrary.cs` | 方案库：存 / 列 / 读 / 改名 / 删 / 导入 / 导出；坏文件挡住并如实标出来 |
| `Ui/SettingsLoadDialog.cs` | 载入时挑分组：每行写明这一组和当前**有几项不一样** |
| `MainForm.SettingsProfiles.cs` | 菜单、当前方案、自动写回、把合并后的设置装到界面上 |
| `MainForm.ApplySettings(bool resetTrackPanel)` | 载入方案时**不清掉**侧栏里当前曲目的内容（启动时才清）；顺手把 `_settings` 从 `readonly` 改成可替换 |

**一条必须记住的语义**：**方案文件等于"你现在这一套"，不是"上次保存时的快照"**。
有当前方案时，退出（以及切换方案前）都会把现在这一套写回去；因此"只勾了部分分组载入当前方案"
之后，没勾的那些保留当前值、方案文件也跟着变成合并后的样子。这是"当前方案 = 你现在这套设置"
的必然结果，代码和 README 里都写明了。

**验证**（第 20 步 + 三个变异，都按预期变红）：

- 把 `Theme` 从「界面与主题」里删掉 → `设置分组：有设置项没被归进任何一组（Theme）`
- 让 `Merge` 忽略勾选、整份照搬 → `设置合并：只勾了「播放」，界面与视频输出却被一起改了`
- 去掉退出时那次写回 → `改动没有自动写回方案文件（音量 80，期望 85；主题 Auto，期望 Vlc）`

### 16.1 环境记录：这台机器上的 SDK 与"离线还原"

做这一轮时踩到的两件事，都跟代码无关，但下次会再遇到，记在这里：

1. **SDK 与目标框架（1.6.1 换了基线，下面是现状）**：
   - 当前基线：**SDK `10.0.402`** + **`net10.0-windows10.0.19041.0`**，由仓库根目录的 `global.json`
     钉住（`rollForward: latestFeature`）。换机器先看 `dotnet --list-sdks`，再看 `global.json` 要的版本在不在。
   - 历史（1.5.0 ～ 1.6.0）：基线是 SDK `8.0.202` + `net8.0-windows10.0.19041.0`。那会儿用 SDK 10
     构建会要 net8.0 的引用包 8.0.31（`NETSDK1127`），外网不通时更没辙——这也是当时把基线退回 SDK 8 的原因。
     现在目标框架本身就是 net10，这条不再适用。
   - 两条**仍然成立**的纪律：
     - **`dotnet build --no-restore` 之前先 `dotnet restore`**：`obj/project.assets.json`
       如果是别的 SDK / 别的目标框架留下的，`--no-restore` 会以
       `NETSDK1112` / `NETSDK1005` 秒红——看着像"缺包"，其实是资产文件过期
       （`dotnet restore` 之后就正常了）。
     - **语言版本钉在 C# 12**（csproj 里的 `LangVersion`，原来是 `latest`）：1.4.0 那轮
       在 `MainForm.DesktopLyrics.cs` 写了 C# 14 的 null 条件赋值
       （`_desktopLyrics?.FontFamilyName = …`），SDK 8 的编译器只认到 C# 12，报
       `CS0131 赋值号左边必须是变量、属性或索引器`。那一行已改成等价的
       `if (_desktopLyrics != null) …`，并**把 `LangVersion` 钉住**——
       于是"装了哪个 SDK"不再决定能不能编过。**别再改回 `latest`**：
       改回去就会重新变成"有 SDK 10 的机器能编、基线机器编不过"这种最难查的差异。
2. **离线还原的正确姿势**：所需包都在 NuGet 的 HTTP 缓存里
   （`%LocalAppData%\NuGet\v3-cache\**\nupkg_<id>.<version>.dat`，本体就是 nupkg）。
   把它们复制成一个本地文件夹源，再指定它还原即可：
   `dotnet restore 播放器.csproj -s <本地源> -p:NuGetAudit=false`。
   这一轮需要的四个框架包是 `microsoft.netcore.app.ref` / `microsoft.windowsdesktop.app.ref` /
   `microsoft.aspnetcore.app.ref` / `microsoft.netcore.app.host.win-x64`（net8 那会儿是 8.0.31；
   net10 对应 10.0.x 那一套），外加三个 libvlc 包。还原一次之后全局包缓存就齐了，之后的构建都能离线。
3. 顺带一提：**别把临时的构建输出目录放在工程目录里**。
   它会被默认的 `**/*.cs` 通配符当成源码（连它自己生成的 `AssemblyInfo.cs` 一起），
   报一堆 `CS0579: 特性重复`——排查了半天才发现是自己留下的临时目录。

---

## 17. 拆大类（2026-10-17，一次"行为零变化"的结构整理）

### 17.1 为什么动、动了哪 9 个文件

功能面早就冻结了，但有几个文件长到"说不清装什么"：`PlayerEngine.cs` 1,156 行、
冒烟的 `Program.MainForm.cs` 3,492 行。这一轮只做**文件级拆分**：

| 文件 | 拆前 | 拆后 | 每份最大 |
| --- | --- | --- | --- |
| `Core/PlayerEngine.cs` | 1,156 | 8 份 partial（主文件：字段/构造/事件/属性；内核 / 播放与媒体 / 轨道字幕 / 音频输出 / 章节截图 / 逐帧 / 事件与收尾） | 241 |
| `Core/TagReader.cs` | 1,037 | 7 个类：门面 + `Id3v2TagReader` / `FlacTagReader` / `Mp4TagReader` / `Id3v1TagReader` + `TagText` / `TagBytes` | 356 |
| `Core/LrcApi.cs` | 1,052 | 5 份 partial（主文件 / 数据形状 / 端点与纯函数 / JSON / 网络） | 400 |
| `Core/PlaylistLibrary.cs` | 720 | 4 份 partial（主文件 / 顺序 / 目录与名字 / 增删改） | 310 |
| `Ui/UiFonts.cs` | 608 | 3 份 partial（主文件 / 字体库登记表 / 导入与卸载） | 370 |
| `Ui/LyricsView.cs` | 664 | 5 份 partial（主文件 / 绘制 / 布局 / 滚动 / 交互） | 284 |
| `Ui/DesktopLyricsWindow.cs` | 1,217 | 7 份（主文件 / 原生互操作 / 行为 / 文字 / 摆位 / 绘制 + 已有的 `.Controls.cs`） | 355 |
| `Ui/PlaylistLibraryDialog.cs` | 966 | 7 份 partial（主文件 / 布局 / 列表 / 单份操作 / 拖动换位 / 批量重命名 / 拖入导入） | 207 |
| `tools/SmokeTest/Program.MainForm.cs` | 3,492 | 8 份 partial（主文件 / 列表 / 拖动与 A-B / 队列 / 洗牌与睡眠 / 系统集成 / 会话 / 历史） | 609 |

结果：产品代码最大的非生成文件降到 `MainForm.DesktopLyrics.cs` 的 **849 行**，
冒烟最大的降到 `Program.DesktopLyrics.cs` 的 **1,998 行**（下一节是剩下的欠账）。

### 17.2 五条规矩（下次照抄）

1. **一次只搬一个文件、一个提交**；成员块连同它上面的 `///` 与横幅注释**整块**走，
   块内一个字、一个空行、一处缩进都不动。只允许三类差异：新文件头、`partial` 关键字、
   **跨类**调用的前缀（只有 `TagReader` 那一轮有）。
2. **字段不搬**：实例 / 静态字段留在主文件、顺序不变。理由见第 16.1 节那类坑——
   partial 之间**静态/实例字段初始化器的执行顺序**依赖编译顺序，而
   `LrcApi.Client = CreateClient()` 会读 `Timeout`、`UiFonts` 的几张字典会互相引用。
   唯一的例外是编译期常量与自包含的 `static readonly`（如 `HwndTopMost = new IntPtr(-1)`）。
3. **抽新类还是 partial，看状态**：零状态且互不相干（`TagReader` 的四种格式）→ 抽
   `internal` 静态类，跨类调用的 `private` 改 `internal`；有公开嵌套类型（`LrcApi.Endpoint`）
   或共享状态（窗体、控件、引擎）→ `partial` 分文件——`private` 成员在 partial 之间天然可见，
   **一个可见性都不用改**。
4. **文件口径**：UTF-8 **无 BOM**、LF、末尾一个换行（与仓库一致）。
   写文件用 `[IO.File]::WriteAllText(…, UTF8Encoding($false))`；**不要**用 Windows PowerShell 5.1
   的 `Set-Content -Encoding UTF8`（会写 BOM）。
5. **搬完当场读回自查**：把每个新文件读回来、去掉外壳、与原文对应区间**逐行比对**，
   对不上就不写文件；再跑全量 20/20，并在**搬走的文件里**做一次变异（证明检查没被搬空）。

### 17.3 验证记录（9 次，每次都是三件套）

逐字自查合计 **10,603 行**成员对齐；9 次 `tools/release-check.ps1` 全绿
（Debug / Release 0 警告 0 错误 + 20/20），耗时 133 / 145 / 137 / 137 / 141 / 136 / 159 / 136 / 137 秒；
9 条变异各自以一句具体的话变红（原话见 [CHANGELOG.md](../CHANGELOG.md) 的「未发布」节）。

**如实记录**：期间全量**两次**撞上已知的进度条拖动偶发红
（`右键点进度条把播放位置拽回去了（40691 → 550 ms）` /
`按住拖到进度条外面之后不跟手了（500 → 离开后 0 → 再移动 0）`），复跑即绿、判据一个字没动；
这是它第二、第三次出现，机制仍未解释（第 3 节的 B5 / M1 继续挂着）。

**边界**：这一轮**不是** P1 那类"把职责搬进新服务"的改动——只动了文件划分与一个真正的类拆分
（`TagReader`）。`MainForm*` 那 31 个 partial 没动：它们本来就是"一个文件一个功能"，
单纯按行数再切属于"为拆而拆"。

### 17.4 第二波（R3 / R4：冒烟 7 个 + 产品 3 个）

拆到"非生成文件 ≤ 500 行"原本还剩 **17** 个。2026-10-19 的 R3 先做冒烟（风险最低）：

**已拆（R3：7 个文件 → 23 个分部；R4：产品侧 3 个类 → 6 个文件）**：`Program.LyricsOffset` 569 → 264+316；`Program.SettingsProfiles` 726 → 391+245+123；
`Program.Fonts` 1,074 → 427+187+147+100+49+122+102；`Program.OnlineLyrics` 1,084 → 463+631；`Program.Video` 1,468 → 464+404+248+390；`Program.PlaylistLibrary` 1,735 → 240+305+274+470+494；`Program.DesktopLyrics` 2,046 → 492+461+299+261+500+88。判据与 20 步一步没动，每次搬完都做读回自查 + 变异。

产品侧三个独立类：`AppSettings` 579 → 472+124 / `SmtcSession` 557 → 464+111 / `PlaybackHistory` 510 → 395+134。

### 17.5 R7：把这条账结掉（2026-10-20）

R3 / R4 之后还剩 3 个 > 500 的冒烟文件。R7 把其中两个拆掉，第三个写下不拆的判据：

| 文件 | 拆前 | 拆后 |
| --- | --- | --- |
| `Program.MainForm.Session.cs` | 609 | **423** + `Program.MainForm.Session.NowPlaying.cs` 196（B6「正在播那一行」，第 1–192 行整块搬走） |
| `Program.MainForm.SeekAbLoop.cs` | 526 | **350** + `Program.MainForm.SeekDrag.cs` 186（B5 进度条拖动，第 8–182 行整块搬走） |
| `Program.OnlineLyrics.EndToEnd.cs` | 631 | **不拆**：整份是一个 631 行的方法（本地假服务器把 20 来段链路走一遍）。拆它要把方法切成几个带返回值的检查——那是**改测试结构**，不是 17.2 允许的"逐字搬迁"；按 R7 的判据**显式退役** |

R7 之后（1.7.0 又给 `MainForm.Playlist` / `MainForm.Playback` / `MainForm.Startup` 加了代码，
1.8.0 又给 `MainForm.Startup` / `MainForm.Subtitle` 加了代码，行数有小幅变化），
**非生成文件里 > 500 行的还是 8 个**，每个都有书面理由：

| 文件（行数） | 不拆的理由 |
| --- | --- |
| `MainForm.DesktopLyrics` 849 / `MainForm.Playlist` 830 / `MainForm.Playlists` 763 / `MainForm.Floating` 721 / `MainForm.Playback` 659 / `MainForm.SettingsProfiles` 543 / `MainForm.Startup` 532 | **一个文件一个功能**：再按行数切属于"为拆而拆"，切完反而要在多个文件之间来回跳才能读完一个功能 |
| `Program.OnlineLyrics.EndToEnd` 631 | **单个方法**，拆它就是改测试结构（见上表） |
| `MainForm.Designer.cs` 1,364 | 设计器生成，不手改 |

（1.7.0 的新测试刻意放进了自己的文件：F3 在 `Program.Video.Tracks.cs`、
F4 在 `Program.MainForm.Duplicates.cs`——没让 `Program.MainForm.Playlist.cs` 涨过 500 行。
1.8.0 往第 13 步加断言之后 `Program.Video.Tracks.cs` 到了 592 行，于是把**多轨样本合成**
整块搬到 `Program.Fixtures.Tracks.cs`（114 行），它回到 469。**1.8.0 后来又加了 F10，它又涨到 569**
（那次没记，是 1.9.0 的 R10 对账时量出来的），1.9.0 再把「关闭字幕记忆 + `V` 开关」整块
搬到 `Program.Video.Menu.cs`（163 行），它回到 **427**。）

判据写在这里的意思是：以后有人再问"为什么这几个不拆"，答案在这，不用重新讨论一遍。

照 17.2 的五条规矩做即可；冒烟那几个只影响测试、风险最低，所以先做它们。

## 18. 1.12.0：模块、命令与数据所有权（行为零变化的一轮）

这一轮用户点名六件事：迷你模式、NowPlayingView / 窗口模式独立、引擎与业务分离、
音频 / 视频 / 全屏成为独立模块、三块数据各有主人、菜单 / 快捷键 / 任务栏共用一套命令。
实现分成六个里程碑，每个里程碑都单独跑全量（M1～M3 一次 167 秒、M4～M5 一次 168 秒），
现有 21 项断言**一条未改**。

### 18.1 模块图

| 层 | 类型 | 管什么 |
| --- | --- | --- |
| `Core`（不引 WinForms） | `PlaybackCoordinator`（+`.AbLoop`） | 放哪一首、顺延、随机洗牌袋、循环、插播队列、末尾回绕、续播时机、A-B 回跳、连续失败上限、均衡重载。通过 `Opening/Opened/StatusChanged/ListInvalidated/QueueChanged/Stopping/Stopped/ResumeApplied` 交回界面 |
| | `PlaylistWorkspace` | 列表模型、插播队列、排序依据、筛选词；`Matches` 保留 OrdinalIgnoreCase（土耳其语区规则） |
| | `MediaSession`（原 `TrackLyricsSession`） | 当前曲目的路径 / 标签 / 歌词 / 封面 / 歌词偏移 / 标签版本号 |
| | `HistoryService` | `PlaybackHistory` + `PerFileAdjustments` + 每 100 拍后台落盘；关掉"记住位置"仍 `MarkPlayed` |
| `Ui`（WinForms 零件 + 界面模块） | `PlayerCommand` / `CommandBinder` | 37 条命令、38 个快捷键、F1 帮助正文、菜单 / 工具条绑定 |
| | `WindowSurfaceController` | 视频 / 音频 / 迷你三种形态互斥切换、各自的几何、全屏入口、形态变化通知 |
| | `VideoWindowModule` / `AudioWindowModule` / `FullscreenModule` | 三种形态各自的外壳、卡片、全屏进度条生命周期 |
| | `MiniPlayerView` / `NowPlayingView` / `FullscreenProgressBar` / `PlaybackControls` | 看得见的零件 |
| `MainForm*`（装配） | `MainForm.Commands` / `.SurfaceHost` / 各 feature partial | 菜单与门禁、事件接线、系统集成（托盘 / 任务栏 / 媒体键 / SMTC / 桌面歌词）、设置与生命周期 |

### 18.2 数据所有权规则（谁能写）

| 数据 | 唯一主人 | 规则 |
| --- | --- | --- |
| 播放列表条目、插播队列、排序、筛选 | `PlaylistWorkspace` | 增删改 / 排序 / 筛选只经过它；ListView / 菜单 / 歌单窗口只读或调方法 |
| 当前曲目的标签 / 歌词 / 封面 / 偏移 | `MediaSession` | 只有它能写；"真正在播的路径"只有 `PlayerEngine.CurrentPath` 一个真相 |
| 历史、按文件调整、落盘节奏 | `HistoryService` | 界面只调 `Tick/Commit/Flush/ResumePositionLookup`，不自己数拍子 |
| 播放序列（下一首是谁、播完怎么办） | `PlaybackCoordinator` | 它是唯一按业务顺序调用引擎播放方法的地方；界面不直接 `Open/Stop/Replay` |
| 窗口形态与几何 | `WindowSurfaceController` + 三个模块 | 各形态各记各的；模块不碰菜单项，形态变化用事件通知 |
| 命令清单与快捷键 | `PlayerCommandCatalog` | 菜单显示串、F1 帮助、按键映射都从它生成 |

`MainForm` 保留的同名成员（`IsAudioWindow` / `IsMiniWindow` / `IsFullscreen` / `NowPlaying` /
`MiniPlayer` / `FullscreenBar` / `Playback` / `Workspace` / `Session` / `History` / `Playlist`）
都只是委托或只读入口，给测试与少数调用点用。

### 18.3 命令层为什么只收"命令"

判据：**一个动作出现在 ≥2 个宿主上，或者有快捷键**，才进 `PlayerCommandCatalog`。
因此主题 / 画面比例 / 循环模式 / 音轨与字幕轨子菜单没有搬（单宿主或纯设置），
它们仍由各自的处理器维护；倍速的**六个单选档位**同样留在菜单，
1.46.0 只把有快捷键的「加一档 / 减一档 / 恢复」三个动作放进目录。
`Ui/PlayerCommand.cs` 放在 `Ui` 而不是 `Core`，
是因为它要用 `Keys`（WinForms 类型），而 `Core` 一直不引用 WinForms。

### 18.4 这一轮没做的事

- 没有引 DI / MVVM；模块用接口（`IWindowSurfaceHost`）拿依赖，而不是容器。
- 没有把 `MainForm.Floating.cs`（悬浮侧栏 / 播放列表窗口）拆成模块：它只通过回调配合全屏隐藏 / 恢复。
- 没有改任何既有快捷键，也没有改菜单文字（测试与用户都按文字找菜单项）。

## 19. 1.13.0：网络位置探测（异步的边界）

### 19.1 为什么单独一层

对离线的 UNC / SMB 路径，一次 `File.Exists` 要等满超时（本机实测 **68 秒**，见
`docs/1.13.0计划.md` 的变异记录）。这个调用原来散在播放、加列表、拖放、最近播放、
「在资源管理器中显示」、外挂封面六处，且都在界面线程上。

现在的规则只有一条：**界面线程不对网络位置做存在性检查**。

- `MediaFormats.IsNetworkPath`：UNC 前缀 / `DriveInfo.DriveType`，只读路径元数据，不连服务器。
- `MediaFormats.IsOpenable` 对网络位置返回"可能打开"；离线条目因此能留在列表里。
- `PlaybackCoordinator`：网络路径起后台探测（默认 `Task.Run(File.Exists)`），
  `PlayIndex` 立刻返回；`PumpPendingProbe` 由 200 ms 界面计时器收尾。所有事件、引擎调用仍回 UI 线程。
- 代际号：`PlayIndex` / `Stop` 都 +1；旧探测回来时号码对不上就丢掉。
- 超时 8 秒：只标 `网络位置响应超时`，**不判缺失**、不打开，下次点它还会再试。
- 探测说"不存在"：标 `文件不存在或无法访问`、保留条目、顺延下一项（`allowFallback` 语义不变）。

### 19.2 边界

- 网络**目录**不递归枚举（拖入会按文件收下）；网络 `.m3u` 仍同步读取。→ **1.14.0 已补**，见 §20。
- libvlc 自己的 `Play` 对不可达地址是否阻塞没有单独量；这层只保证"我们不再同步读盘"。
- 同一时刻只探测一条；8 秒是经验值，没在真实慢速 NAS 上标定。
- 测试（`Program.Network`）用 RFC 5737 地址 + 假探测，不碰真实网络；判据是
  "探测没回来前不打开 + 调用立刻返回 + 离线保留 + 迟到不覆盖 + 超时不判缺失"。

## 20. 1.14.0：网络目录导入（后台枚举的边界）

### 20.1 为什么还要一层

1.13.0 只做到"界面线程不对网络位置查存在性"，但拖进来的网络**目录**仍然被当成一个文件：
扩展名不认识 → 进列表 → 点播时探测失败标缺。网络 `.m3u` 也还在界面线程上读。
两件都是同一类问题：**网络 I/O 不能发生在界面线程**。

### 20.2 规则

- 分流在 `MainForm.AddPathsWithFolders`，仍然先看路径、不碰磁盘：
  - 网络 **m3u / m3u8** → `NetworkPathImport`（后台读条目）；
  - 网络**媒体 / 字幕**扩展名 → 直接按文件收下（同步，但一次磁盘都不碰）；
  - 网络**其它**（可能是目录）→ `NetworkPathImport`（后台判目录 + 递归枚举）。
- `Core/NetworkPathImport`（不引 WinForms）只做三件事，全部阻塞式：
  `IsDirectory`（默认 `Directory.Exists`）/ `EnumerateFolder`（默认 `MediaFormats.EnumerateMediaFiles`）/
  `ReadPlaylist`（默认 `PlaylistFile.Load`）。三个都是可替换的委托，测试注入假实现。
- 结果按桶返回：`Items`（按输入顺序的媒体 + 直接给出的文件）、`Folders`、`FromPlaylists`、
  `EmptyPlaylists`、`UnreadablePlaylists`、`Unreachable`、`Failures`。界面只负责"把这些加进列表"。
- 状态栏把"加了几项"与"哪条没成"一次说清；`Directory.Exists` 返回 false 分不清"离线"和
  "真不是目录"，所以文案只写"**可能离线**"，不假装知道原因。
- 扩展名分流优先于判目录：一个叫 `music.flac` 的目录会被当文件——这是刻意的取舍，
  否则每个网络媒体文件都要先白等一次 SMB 超时。

### 20.3 边界

- 没有"取消扫描"按钮；离线时后台线程会等满 SMB 超时（本机实测一次网络查询 >25 秒，变异时量到 68 秒），
  界面不受影响。
- 网络目录里的内容一次性 `AddRange` 进列表；几万条时仍是 O(n) 刷新（与本地大目录一致）。
- m3u 里指向网络目录的条目只按文件收下，不展开；网络字幕仍是同步挂载。
- 判据看**线程号**而不是计时：`Program.NetworkFolders` 断言探测 / 枚举 / 读 m3u 的
  `ManagedThreadId` ≠ 界面线程，再用闸门证明调用立刻返回。

## 21. 1.15.0：大列表（整建与追加是两条路）

### 21.1 为什么是"追加"而不是 `VirtualMode`

先造了量表（`Program.BigList.cs` 的探针，`播放器_TEST_BIGLIST=1`）：50,000 条整建 **1.5 秒**、
筛选一次约 **0.5 秒**、按名称排序约 **4 秒**，都低于"非虚拟不可"的量级；
但**末尾追加 1 项要 1.9 秒**——因为它复用了整建那条路，而大列表里"加一首"是常事。
所以本轮只把这条路拆出来，`VirtualMode` 留给下一轮（要重做自绘 / 选择 / 拖动 / 列宽）。

### 21.2 规则

- `_renderedPaths`：无筛选时"行 ↔ 模型路径"的快照；`_renderedCurrentIndex`：上次整建 / 追加 / 切歌时的当前项。
- `RefreshPlaylistView` 先试 `TryRefreshPlaylistViewIncrementally()`：
  - 筛选非空、快照为 `null` → 整建；
  - **条数相同**：只有当前项变了才走快路——`UpdateNowPlayingRow()` + `UpdateTransportState()`；
    换主题 / 队列标记这类"条数没变、当前项也没变"的刷新仍整建（否则配色与 `▶` 不会更新）；
  - **条数变多且前缀逐条相同**：只给新增条目造行（`CreatePlaylistRow`，与整建共用一处）、
    写 `_rowByPlaylistIndex`、扩快照，再汇总 + 更新传输状态；
  - 条数变少、或前缀对不上（插入 / 移动 / 排序 / 替换）→ 整建。
- 选中项 / 滚动位置 / `_nowPlayingRow` 在快路上都不动；整建一开始把快照置 `null`（fail-safe）。
- 行为断言不看计时，看**对象引用**：追加或切歌之后旧行必须还是原来那个 `ListViewItem`。

### 21.3 数字与边界

- 10,000 条：切歌 421 → 1 ms、追加 378 → 6 ms；50,000 条：切歌 1,844 → 1 ms、追加 1,929 → 5 ms。
- 整建（约 1.4～1.5 秒）/ 筛选（约 0.5 秒）/ 排序（约 4 秒）在噪声内不变，都低于 D1 的 2 秒阈值。
- 批量插入（`Items.AddRange`）量过：50k 1,454 ms vs 1,486 ms，噪声内 → **没有保留**；
  瓶颈是"建 50,000 个 `ListViewItem`"，不是逐条 `Items.Add`。
- 快照 50k 约 400 KB（字符串引用与模型共享）。
- 探针只量不判；阈值（D1 的 2 秒）由人看数字决定，不进断言。

## 22. 1.16.0：光盘菜单（把"点不动的菜单"变成能走通）

### 22.1 为什么要先量

1.11.0 的 `OpticalDisc.BuildMrl` 用 `dvdsimple://` 直接放主标题，理由写得很直白：
`dvd://` 会停在菜单上，而本程序没有菜单导航——能显示却点不动的菜单是死路。
评审第 6 条建议 `libvlc_media_player_navigate`，于是先做了一次只量不判的真盘探针
（一次性控制台程序，不入库；记录见 `docs/1.16.0计划.md` 第 2 节）：

- `dvd:///L:` 6.2 秒进 `Playing` 停在菜单：`TitleCount = 13`（12 集 + 菜单）、`Title = 0`、
  `ChapterCount = 7`、菜单 title 的 `Length = 466 ms`；
- `Navigate(2)`（下）画面会变、`Navigate(0)`（确定）能进这张盘自己的章节子菜单；
- `Title = 2` → `Length = 1,419,233 ms`；`Chapter = 1` → `Time = 58,099 ms`（章节 0 基）；
- **`dvdsimple://` 的标题编号差 1**：它的 `Title = 0` 就是主标题（23:49.4，`TitleCount = 12`）；
- 假盘符 `dvd:///Z:`：`EncounteredError` **1 秒内就到**，但 `State` 25 秒时仍是 `Ended`
  ——所以回退挂错误事件，**不能轮询 `State == Error`**。

### 22.2 规则

- 纯逻辑在 `Core/DvdMenu.cs`（不碰 libvlc、不碰 WinForms）：
  *"是不是菜单" = 当前是 `dvd://` + `TitleCount > 1` + `Title <= 0`*；
  这是唯一一处解释，窗体与测试都调它。
- 按键优先级：`MainForm.ProcessCmdKey` 在**命令层之前**先问 `TryNavigateDiscMenu`，
  只有菜单在屏上且键是 ↑↓←→ / Enter 时才吃掉；平时它们仍是快退 / 快进 / 音量。
  `Esc` 故意不接（全屏时它是退出全屏）；焦点在文本框里时按键照旧归文本框。
- 两种 MRL 的切换（回到菜单 / 直接播放主标题）走 `Playlist.SetPath`：**换一个条目对象、
  保留 `AddedOrder`**，列表里不会多出第二行「DVD 光盘 (L:)」。
- 菜单打不开：`PlayerEngine.ErrorOccurred` → `DvdMenu.ShouldFallBack`（只认 `dvd://`、
  这个盘没退过、错误真的到了）→ `SetPath` 换成 `dvdsimple://` 再放一次，状态栏说明；
  同一个盘只退一次（退完之后 MRL 已不是 `dvd://`，判据自然为假）。
- 菜单上进度条与时间标签显示 `--:--:--` 并置灰：菜单 title 只有几百毫秒，画成进度只会误导。
- 状态栏按 `DvdMenu.DescribePosition` 显示"菜单 / 标题 2 / 12 · 第 3 章"，只在变化时写一次。

### 22.3 测试与一条教训

- 第 27 项检查（不插盘）：按键映射、菜单判定（含 `dvdsimple` 与普通文件的反例）、位置文案、
  两种 MRL、回退判据、"就地换地址不新增条目"；最后用不存在的 `Z:` 真走一遍
  `dvd:///Z:` 打不开 → `dvdsimple:///Z:`，只退一次。
- 真盘那一段住在第 21 项（`播放器_TEST_DISC`）：停在菜单上、进度条置灰、
  **按一下回车真的进正片**（标题号与总时长都变）、标题 2 / 第 2 章 / 回到菜单 / 直接播放主标题，
  列表始终只有一条。
- **教训**：第一版用"按「下」前后各截一张图、SHA 不同"来证明高亮动了。变异（把按键接线拿掉）
  **没有变红**——菜单背景本身一直在动，两张截图天然不同。改成"按回车必须进正片"（标题号与
  总时长都变）之后，同一条变异立刻变红。**证据要落在"状态变了"，不要落在"像素变了"。**

### 22.4 边界

- 鼠标点菜单**没有验过**（方向键与画面右键菜单验过）；真盘上点不点得动是未知数。
- 没有菜单的盘可能被误判成"停在菜单上"（判据只看 `Title == 0`），那时方向键会调
  `Navigate` 空操作而不是快退；手边没有这种盘，如实记着，逃生口是「直接播放主标题」。
- 蓝光仍只识别、不支持；CSS 加密 DVD 仍失败（不随包分发 libdvdcss）。
- 本程序的「播放 → 章节」与 DVD 菜单里的章节缩略图是两套入口，互不同步。

---

## 23. 网络 I/O 的取消与有界（1.17.0）

1.13.0 把"网络位置在不在"丢到后台、1.14.0 把"网络目录展开"丢到后台，两次都只解决了
**界面不等**：后台那条 I/O 没人管。1.17.0 把两条后台路径都改成"有界、可取消、看得见进度"。

### 23.1 先量（本机，2026-11-10）

| 量 | 结果 |
| --- | --- |
| 不可达 UNC 上一次 `File.Exists` | **82.4 / 82.7 / 83.1 / 83.4 / 92.5 秒**（5 条并发，各在自己的进程里） |
| 8 秒 `ProbeTimeout` 之后 | 界面不再等，但那条线程还要再卡约 **75 秒** |
| 线程池余量被吃掉之后的排队延迟 | 基线空任务 **11 ms**；占满 12 条最小工作线程后第一个空任务 **312 ms**，随后 ~0 ms |

结论：探测的代价是**几十秒级的线程占用**；界面不会卡（1.13.0 已经保证），真正的问题是
**后台在攒线程**，而且同一路径重复点会重复起。

### 23.2 扫描：`Core/MediaScan`

- `MediaScanner.Walk(folder, limits, token, onFile)`：显式栈 DFS，`MaxDepth`（默认 16 层）、
  `MaxFiles`（默认 100,000 个）、每个文件之后看一次 token、每找到一个就回调 `onFile`。
- 取消 / 触到上限时**保留已经找到的**：`MediaScanResult.Cancelled` / `.Truncated` 交给宿主说话。
- 单层读不出来（无权限 / 掉线 / 目录消失）只跳过这一层——比旧实现"整棵树放弃"宽容，是有意的。
- `MediaFormats.EnumerateMediaFiles(folder, recursive)` 改成调 `Walk` 的无限参数：
  顺序、异常口径、排序都不变，本地那一侧一行没改。
- `NetworkPathImport.Run(paths, token, onFound)`：取消时当前这一条就地停、后面的路径一条都不碰
  （循环顶部与 `Import` 各有一道检查，互为冗余）；m3u 的条目也走 `onFound`，进度才看着涨。
- 界面在 `MainForm.Scan` 分部：状态栏插一个 `IsLink` 的「取消扫描」标签（**不写进 Designer**），
  文字由界面计时器每拍刷一次（`取消扫描 · 已找到 1,234 项`），**不跨线程 `BeginInvoke`**——
  每找到一个就 Post 一次的话，本地大目录扫得越快界面越卡。
- 取消之后已扫到的条目照常加入，状态栏说「已取消扫描：已加入前 N 项」，并且**不自动开播**。

### 23.3 探测：`PlaybackCoordinator` 的注册表

- `_probes`（路径 → 在飞的 Task）与 `_probeCooldowns`（路径 → 超时时刻）：
  ① 冷却内（默认 30 秒）不再真的去问；② 同一路径在飞就复用；③ 在飞满 4 条不再新起。
- 探测跑在 `TaskCreationOptions.LongRunning` 的**专用线程**上：卡住时占的是一个专用线程，
  不是线程池的工作线程（不然读标签 / 扫目录都得排队）。
- `DefaultPathProbe` 从 `Task.Run(() => File.Exists(path))` 改成同步的
  `Task.FromResult(File.Exists(path))`：真正的调用发生在上面那条专用线程上。
- 为什么不给 `File.Exists` 一个 `CancellationToken`：它本身不可取消，给 token 只是"不再等结果"，
  线程照样要跑到 OS 超时。所以这里的"取消"是**有界**，不是"立刻停"。

### 23.4 测试

- **第 28 项检查**（`Program.Scan.cs`，第 23 个运行步骤）：真实临时目录三层小树——
  深度 / 条数上限各自置 `Truncated`、取消拿到前 N 个并且不抛、`EnumerateMediaFiles` 与 `Walk`
  逐项一致、取消之后第二条路径的 `IsDirectory` 一次都没调；最后在主窗体上注入一个慢的
  `WalkFolder`，验链接可见 / 进度在涨 / 取消之后列表里是已找到的那几个。
- **第 29 项检查**（`Program.Probe.cs`，第 24 个运行步骤）：同一路径两次点击只起一条、
  冷却期内不再问（并说「刚试过」）、冷却过去会重问、在飞上限 4 条、探测跑在非线程池线程上。
  1.21.0 起这一段还包含**打开慢流的等待提示**（`Program.SlowOpen.cs`）：黑洞 / 慢流两个本地假服务器、
  死流到点提示一次且仍停在 `Opening`、按停止能退出、慢而能播的流不被停、第二条死流还会提示、
  日志有"等了很久"但没有完整地址；步骤名改成「网络等待与探测去重」。
- gated 段（`播放器_TEST_NETSLOW=1`）：用**真的** `\\192.0.2.1\share\probe.wav` 验
  "两次点击只起 1 条、界面计时器没停、8 秒后标超时、冷却期内不再问"。
- 8 条变异（去重 / 冷却 / 上限 / LongRunning / 三处取消短路 / 条数上限 / 深度上限 /
  取消丢结果）各红一次。**其中"取消短路"是两处互为冗余**：只去掉一处不会变红，
  要去掉全部才红——这是设计如此，不是断言太松。

### 23.5 边界

- `File.Exists` 不可取消：冷却 + 上限让卡住的线程有界（最多 4 条），但不能提前结束。
- 冷却期内不真的去问：文件在这 30 秒里出现了也要等过去。
- 上限会在超大目录上少加文件：状态栏必须明说「已达扫描上限」，不能静默截断。
- 本地目录扫描**仍然无上限**（1.17.0 只收口网络那一侧）。
- 取消只对枚举有效：正在返回的那一次 `Directory.GetFiles` 要等系统自己回来。
- 进度是"已找到多少"，不是"还剩多久"（总条数事先不知道）。
---

## 24. 大列表排序与自绘控件（1.18.0）

### 24.1 先量的结果（50,000 条，本机 125% DPI）

| 段 | 数字 |
| --- | --- |
| 模型排序（纯 `Playlist.Sort`，无视图） | **45 ms** |
| 建行（`AddRange` 到空视图） | 1,116 ms |
| **点一次「按名称排序」（改之前）** | **3,063 ms，整建 2 次** |
| 点一次「按名称排序」（改之后） | **1,566 ms，整建 1 次** |
| 复用现有行换次序（只量） | 1,269 ms（**比整建还慢**） |

两条结论：**排序本身不是瓶颈**（45 ms，把这段挪到后台没有意义——计划里的"后台排序"就是
这么被砍掉的）；**真正的浪费是同一次点击整建了两遍**。`ApplySort` 里删掉那一次显式
`RefreshPlaylistView()`，50k 的 3.1 秒变成 1.5 秒。

### 24.2 一处必须记住的实现细节

`List.Sort` 会发 `ContentChanged` → 界面整建一次。`ApplySort` 以前又显式调了一次
`RefreshPlaylistView()`——第二遍**走不到增量快路**（排序后"当前项没变"不成立），只能再整建。
1.18.0 起只留事件那一次，并用 `MainForm.PlaylistRebuildCount` 把"一次用户动作只整建一次"
钉进第 30 项检查。

### 24.3 `Ui/CoverView` 的缓存

- 排版结果（每行文案 + 每行高度 + 总高）按「宽度 / DPI / 三行文案 / `Font` / `TitleFont`」缓存，
  `MeasureLayout` 与 `DrawTextBlock` 共用：一帧只量 **3 次**（三行各一次），改之前是 6 次。
- 圆角路径按「矩形 + 半径」缓存，画刷 / 画笔按颜色缓存；`Dispose` 里释放。
  顺手修掉一处每帧泄漏：`Graphics.Clip` 的 getter 每次都 new 一个 `Region`，原来没释放。
- 绘制耗时：**2.473 → 1.794～1.862 ms/帧**（200 帧平均，`DrawToBitmap` 驱动）。

### 24.4 没改的（量过，不划算）

`Ui/LyricsView` 的"每帧新建当前行圆角路径 + 两支笔 + 偏移提示测量"照反馈缓存了一遍，
**4.990 → 4.963 ms/帧**（−0.5%），摊在 30 行文字绘制里是噪声。按"没有 10% 就不留"的门禁
**已回退**——这一条要连着数字一起记，不然下次有人会再"优化"一遍。

### 24.5 探针与测试

- `播放器_TEST_BIGLIST=1`（第 11 步）：除了原有的大列表基准，多打印
  **模型排序 / 建行 / 复用行重排** 三段，以及"按名称排序整建了几次"。
- `播放器_TEST_PAINT=1`（同一走）：`CoverView` / `LyricsView` 各画 200 帧，打印平均 / 最慢。
- **第 30 项检查**（`Program.Sort.cs`，第 25 个运行步骤）：50k 倒序插入 → 一次排序整建 1 次、
  抽查前 200 项升序、当前项**按引用**找回；`CoverView` 一帧量 3 次字、重复绘制不再量、
  圆角路径同尺寸不重建 / 换尺寸 +1。5 条变异都按预期变红。
- 断言里的两个坑：① 正序插入的 50k 按名称排是**空操作**，"当前项按引用找回"那条断言就抓不到变异
  （要倒序插入）；② `DrawToBitmap` 的第一帧 DPI / 尺寸还没定，计数会多一遍——所以先预热再清零，
  路径那条用"跨帧增量"而不是绝对次数。
### 24.6 收尾顺序（1.18.0 的一处挂起）

`ShutdownForm()` 原来的顺序是"先 `_engine.Dispose()`，窗体（连同 `videoView` 的 HWND）后销毁"。
libvlc 的 vout 线程在 `MediaPlayer.Stop` 期间还在往那个 HWND 上画，窗口一销毁就成了
"Stop 卡住"——Windows 记成 **Application Hang**，进程被关掉（退出码 `0xCFFFFFFF`）。
它不是访问违例，所以日志里没有异常、事件日志里也没有 `0xC0000005`。

现在的顺序是：**先 `videoView.MediaPlayer = null`**（把画面输出从 libvlc 摘下来），
再 `_engine.Dispose()`。规矩写进维护手册坑表：收尾时先摘画面输出，再放引擎；
冒烟里也不要直接调 `Engine.Stop()` 去模拟"收尾"——产品里没有那个顺序。

---

## 25. 切歌时的等待（1.19.0）

这一节讲"切到一首歌、标签还没读回来"这段时间里，谁在等、界面说什么。

### 25.1 先量

| 现象 | 数字 |
| --- | --- |
| 切歌到标签读回之间，界面挂着的**还是上一首**的封面 / 词曲 / 音量弹窗信息 | 占位状态**不存在**（全仓库搜不到「正在读取」）——不是"显示得不好"，是"没有这个状态" |
| 每切一首起几个读取任务 | **1 个 `Task.Run`**，无上限、无取消 |
| 连切 20 首实际读几次 | **20 次**（变异 1 量出来） |
| 引擎打开不可达网络流会不会冻界面 | `PlayIndex` **11～13 ms**（http）/ **5 ms**（rtsp），之后 1 秒界面计时器跳 **5 拍**——不冻；但 60 秒内状态一直停在 `Opening` |

### 25.2 `Core/MetadataLoadQueue`

三件事分开，缺一不可：

1. **没开始的就别开始**：连切 20 首时只有"第一条在飞"和"最后一条待读"会被真的读，
   中间 17 条只 `Skips++`，不读（它们也不会被补读——下次播到那一首才读）。
2. **在飞有上限**（默认 2 条）：被离线共享卡住的读取最多两条，不会越攒越多。
3. **跑在专用线程上**（`TaskCreationOptions.LongRunning`）：读文件可能卡在 SMB 上几十秒，
   不能拿线程池的工作线程去顶（1.17.0 的探测同一个理由：12 条卡住的池线程会把"第一个空任务"拖到 312 ms）。

**一个真值**：队列只按 token 比大小决定"还该不该起"；**是否应用结果一律由 `MediaSession.IsCurrent` 决定**。
两处各判一次会漂，所以只留一处。

### 25.3 占位与 150 ms 宽限

本地读标签通常几十毫秒。**那么快就没必要把上一首的封面摘掉再放回来**——每切一首闪一下比"晚半拍"更碍眼。
所以：切歌时先起一个一次性计时器；**150 ms 内读回来了就什么都不动**，超过才调用
`ApplyMetadata(..., pending: true)`：

- 侧栏封面页 / 音频卡片 / 迷你卡片：标题 = 新文件名、副标题 = 「正在读取标签…」、**封面留空**；
- 侧栏「媒体信息」：只写「状态 / 正在读取标签…」和「文件」两行——**不调 `FormatFileSize`**；
- 音量弹窗：曲名换成新文件名、封面清掉，**不查外挂封面**。

也就是说**占位期间一处磁盘都不碰**。宽限计时器在结果回来时会被撤掉，免得"占位盖在真数据上"。

> 「正在读取标签…」写在**艺术家那一行**（`CoverView.PendingText`）：复用 1.18.0 刚做好的三行排版与缓存键，
> 不新增测量路径。代价是提示出现在词曲人的位置，README 里写明了。

### 25.4 边界

1. **读取本身不可取消**：`FileStream` 打开不可中断（与 D6 同一类）；能省的只是"没开始的不开始"。
2. 被替掉的请求**不会补读**。
3. **占位可能长时间留着**（离线共享 / 极慢的盘）——比挂着上一首的封面诚实，但不设超时文案。
4. 最多 2 条在飞：两条都被卡住时，最新那条要排队。
5. 网络流 / 光盘**不打占位也不起读**（没有文件标签）；http 流不再白开一次 `FileStream`。
6. 封面解码仍在界面线程（每次切歌一次，1.18.0 量过 CoverView 一帧 1.8 ms 量级）。
7. **关窗不等**：`ShutdownForm()` 里 `_metadata.Dispose()` 只关门、不 join；后台线程随进程退，
   迟到的结果被 `IsDisposed` / `IsClosed` 挡掉。

### 25.5 测试

- **第 31 项检查**（`Program.MetadataQueue.cs`，第 26 个运行步骤）：用受闸门控制的假读取（`MetadataLoad` 接缝）
  验六件事——占位摘掉旧封面 / 副标题与信息页说「正在读取」/ 连切 20 首只读 2 条 / 放行过期结果时界面仍是占位 /
  最后停在**第 20 首** / 关窗不等也不崩。
- **5 条变异**全部按预期变红（原文见 CHANGELOG 与 [1.19.0计划.md](1.19.0计划.md) §5）。
- **`播放器_TEST_NETOPEN=秒数`**（第 29 项检查里，只量不判）：打印 `PlayIndex` 耗时、之后 1 秒的界面拍数、
  以及等待窗口内状态有没有变成 `Error`。
- **`播放器_TEST_SLOWOPEN=秒数`**（1.21.0，第 29 项检查里，只量不判）：播一条本地黑洞流，
  每 5 秒打印状态与状态栏，用来量"libvlc 自己多久才放弃"——默认 12 秒阈值靠这条数字，不靠猜。
- 两条过程教训（进维护手册坑表）：**变异备份只备份 / 只恢复被变异的那个文件**（这一轮把三个文件一起恢复，
  把备份之后才写的宽限计时器一起回退了）；**恢复之后必须 `-t:Rebuild`**（备份文件的修改时间比产物旧，
  增量构建会跳过，于是"恢复了"其实还在跑变异版）。
---

## 26. 在线歌词 / 封面的磁盘缓存（1.20.0）

### 26.1 先量

| 现象 | 数字 |
| --- | --- |
| 改之前第二次启动同一首，假服务器又收到几个请求 | **4 个**（单曲接口 / 旧版 `/lyrics` / 批量搜索 / 封面图），也就是"重启就重来一遍" |
| 缓存原本在哪 | 两个内存字典，键是**曲目路径**（`OnlineLyricsService`），关程序即丢 |
| 第二次启动（改之后） | **0 个请求**，歌词与封面都从 `online-cache` 出来 |

### 26.2 设计

- **`Core/OnlineCache`**：键 = `Path.GetFullPath` 统一大写之后的 SHA-256 前 32 位十六进制（和"按文件路径记录"的其他东西同一口径）。
  一条一个 JSON（歌词存 LRC 原文 + 来源；封面存 base64 + mime），写入走 `SafeFile`（临时文件 + 改名覆盖）。
- **读**：JSON 坏 / base64 坏 / 不是图片 / 解析出来是空歌词 → **删掉这条并返回没有**（由调用方重新联网）。
  磁盘命中会顺手填回内存——所以 `Decide` 问完"缺不缺"之后界面再取是内存命中，不会重复读盘。
- **写**：只在成功取回时写；写盘放在服务锁外面（文件 I/O 不挡其他线程问"有没有"）。失败只记一次日志。
- **上限**：默认 128 MB，每次写完量一次，超了按 `LastWriteTimeUtc` 从最旧删到 75%；单张封面 > 4 MB 不落盘。
- **两句话分得开**：`IsLyricsFromDisk` / `IsCoverFromDisk` 决定状态栏说「本地缓存」还是「本次运行已取过」——
  只看"有没有"分不出来，因为 `Decide` 自己会先读一次磁盘。
- **界面**：菜单加「重新获取当前曲目（忽略缓存）」（`ClearEntry` 后联网，**旧条目先忘掉**，新的失败也不会留着旧的）
  与「清空在线缓存（N 条 · X MB）…」（确认框；测试用 `confirm:false`）。

### 26.3 边界

1. 键是路径，不是标签：文件挪走 / 改名后命中不到，旧条目占着空间直到被上限清掉。
2. **不缓存"没找到"**：否则一次服务端抖动会让那一首永远不再重试。
3. 缓存不加密（内容就是歌词与封面图）。
4. 不会往媒体目录写任何文件（检查 16 的"没往媒体目录写文件"断言仍然绿）。

### 26.4 测试

- **第 32 项检查**（`Program.OnlineCache.cs`，第 27 个运行步骤）：第一次 4 个请求落盘 2 条 → 第二次 0 请求且时间轴逐行相同 →
  坏文件回退并重写 → 清空（内存 + 磁盘）→ 重新获取写回 → 重新获取失败时旧条目清掉且失败不落盘 → 小上限按最旧先删。
- **5 条变异**：不读磁盘 / 坏文件当有效 / 不清理上限 / 重新获取不清条目 / `ToLrcText` 丢时间轴，原文见 [1.20.0计划.md](1.20.0计划.md) §5。

---

## 27. 凭据与崩溃取证（1.20.0）

### 27.1 密钥落盘（DPAPI）

- `Core/SecretProtector`：`dpapi:` 前缀 + base64（`ProtectedData`，`CurrentUser` 作用域，固定 entropy）。
  没有前缀的按明文读（老文件），带前缀解不开 → 空串 + 一次日志（别的用户 / 别的机器）。
- **JSON 键名不变**：`AppSettings.LrcApiToken` 是 `[JsonIgnore]` 的明文，真正序列化的是
  `[JsonPropertyName("LrcApiToken")] LrcApiTokenStored`（读时解密、写时加密）。所以方案分组、抢救清单、
  `KeysOf` / `Merge` / `CountDifferences` 全都不用改。
- **导出是例外**：`SettingsLibrary.ExportTo` 把那一项换回明文（导出就是为了换机器导入），
  状态栏写着「文件里含明文鉴权密钥，注意保管」；导入两种都认，落盘自动变密文。
- 加密不可用（DPAPI 故障）→ **退回明文 + 一次日志**，不丢用户填的密钥；日志里永远只有「有 / 无」。

### 27.2 崩溃转储与"上次没正常退出"

- **注册表**：`HKCU\Software\Microsoft\Windows\Windows Error Reporting\LocalDumps\播放器.exe`，
  只写 `DumpType=1`（迷你）与 `DumpCount=3`，并把旧的 `DumpFolder` 删掉。跟 `DiagnosticLog` 开关走
  （启动对齐一次、菜单切换对齐一次）。
- **为什么没有自定目录**：实测这台机器上 HKCU 的 `DumpFolder` 不生效（三次崩溃都只出现在
  `%LocalAppData%\CrashDumps`），删掉它才按默认位置出转储。所以路径交给 Windows。
- **报告**：正常退出写 `last-exit.txt`；`AppLog` 的托管致命异常写 `fatal.txt`；启动时找
  "比 last-exit 新、且比已报告时间新"的转储或 fatal，状态栏说一句并记下已报告——**同一份崩溃只报一次**。
- **卸载**：安装器 `[Code]` 里 `RegDeleteKeyIncludingSubkeys` 删那支键；`%AppData%\播放器` 与
  `%LocalAppData%\CrashDumps` 都不碰。
- **探针**：`播放器_TEST_CRASHDUMP=秒数` 起一个 `SmokeTest.exe --crash`（`RaiseException(0xC0000005)`）子进程，
  打印转储出没出来、多大、在哪。实测一次 **2,200,889 字节**；**注册之后 WER 不是立刻生效**（第一次探针等了 20 秒也没出，
  过一会儿再跑就有），所以它是"只量不判"。

### 27.3 测试

- 密钥：第 4 项检查里的 `CheckTokenEncryption`（密文 / 迁移 / 解不开降级 / DPAPI 不可用退回明文 / 导出明文 / 日志无密钥）；
  变异 C1a～C1d。
- 转储：第 15 项检查里的 `CheckCrashCapture`（三值核对 / `Sync(false)` 撤键 / `Sync(true)` 再开 / 伪造转储只报一次 /
  干净退出不报 / `fatal` 也报）；变异 C2a～C2d。
- 测试可信度：桌面歌词右键菜单的三态判定（Ok / Skip / Fail）有纯函数自检；`foregroundOwned` 不成立时打印原因并跳过，
  成立时仍硬失败；变异 D1。
- 1.21.0 又收口了两处同类假红（第 15 步的真鼠标拖动、第 13 项的全屏进度条），
  纯判定函数 + 直接断言 + 产品变异（证明"前置成立时仍然红"），见 §28.4 与 [1.21.0计划.md](1.21.0计划.md)。

---

## 28. 打开慢流的等待提示（1.21.0）

### 28.1 为什么只提示、不自动停

- 1.19.0 量到：不可达的 `http://` / `rtsp://` 在界面线程上 `PlayIndex` 只用 **11～13 / 5 ms**，
  但 **60 秒都没有错误事件**（libvlc 自己的网络超时更长）——界面不冻，只是"连不上"没人说。
- 流慢不等于流死：**自动停会把慢而能播的流杀掉**。所以 1.21.0 只做"说一句"，
  出口是用户按 `停止`（`Stop` 命令在 `Opening` 上也点得动）。

### 28.2 状态机（`Core/SlowOpenWatch`）

- `Tick(now, state, path)`：状态不是 `Opening`、或路径不是网络流 / 网络位置 → 复位；
  一次打开记一个起点；到 `ThresholdMilliseconds`（默认 **12 000**）且没提示过 → 返回 true **一次**。
- `Applies(path)` = `MediaFormats.IsStreamUri || IsNetworkPath`：本地文件、光盘不提示。
- `MainForm.OnEngineStateChanged(Opening)` **显式复位**：不能只靠计时器里那次——
  用户"按停止、马上再播"时两次状态变化可能落在同一拍计时器里，上一次的"提示过"会被带进这一次
  （冒烟里就是这么抓到的）。

### 28.3 表现

- 状态栏：流 → 「这个网络流还没有播放起来（网络慢或对方没响应；按「停止」放弃）」；
  UNC / 网络盘 → 「这个网络位置……」。
- 日志：`网络上的媒体打开超过 X 秒仍未播放（仍在试，不自动停止）`；播起来后若提示过，
  再记一行"打开共用约 X 秒"（给以后调阈值用）。**都不含地址**。
- 顺带收口：`MediaFormats.DescribeForLog` 把日志里的网络流缩成 `scheme://host:port/…`，
  「打开媒体」与「时长解析」两处都不再写完整地址（流地址常带凭据）。
- 迷你没有状态栏 → 看不到这条提示（README 已知限制）。

### 28.4 测试

- 第 29 项检查（`Program.SlowOpen.cs`，步骤改名为「网络等待与探测去重」，不新增编号）：
  本地回环假服务器两个模式（黑洞 / 先等 2.5 秒再发 WAV），阈值调成 1 000 ms。
  断言：死流到点提示一次且仍 `Opening` → 停止退出；慢流先提示再播起来（不被停）；
  第二条死流还会提示；日志有"等了很久"、无完整地址；`SlowOpenWatch` 纯逻辑 5 组；
  回环被拦时打印原因跳过。
- 变异 A1～A7（含"到点自动停"与"日志拼上 URL"）；原文见 [1.21.0计划.md](1.21.0计划.md) §5。
---

## 29. 标签覆盖与媒体信息（1.22.0）

### 29.1 为什么先复用

Ogg（Vorbis / Opus / Speex）的评论包与 FLAC 的 VORBIS_COMMENT 是**同一套结构**
（小端序：厂商串、条数、每条"长度 + UTF-8 文本"），所以没有另写解析：
FlacTagReader.ReadVorbisComment / ApplyVorbisField / ReadFlacPicture 改成 internal，
Ogg 与 FLAC 共用；METADATA_BLOCK_PICTURE（base64 的 PICTURE 块）也在 ApplyVorbisField 里解。
APE 的文本键（Title / Artist / Year / Track…）同样走这套键名归一，只多认一个 TRACK。

### 29.2 Ogg 的边界（Core/OggTagReader）

- 只读页头（27 字节）+ 段表 + 数据；按页头"继续位"拼包，**一页最多 255 段**。
- 第一个包认编解码（\x01vorbis / OpusHead / Speex   / **\x7fFLAC / \x80theora**，1.23.0 补了后两种）；
  读到评论包就停（Ogg-FLAC 例外：评论块与图片块是两个包，读到"最后一块"才停），不扫音频页。
- 上限：**32 页 / 2 MB / 单包 8 MB**——解析跑在标签队列的专用线程上，坏文件不能把它拖住。
- Ogg-FLAC：首包尾部是 `fLaC + STREAMINFO`（采样率 / 声道 / 位深 / 时长）；之后每个包是带 4 字节块头的
  FLAC 元数据块（类型 4 = 评论、6 = 图片）。Theora：第 2 个包 `0x81 theora` 之后就是 Vorbis comment。
- 链式 Ogg（多段拼接）只读第一段。

### 29.3 APE 的边界（Core/ApeTagReader）

- 文件尾 32 字节 APETAGEX footer：版本 / 标签总长（**含 footer、不含 header**）/ 条目数 / 标志。
- 标签起点 = 文件长度 − 标签总长；"带 header"的 APEv1 形状也算得对（header 在条目之前）。
- 条目 = 值长 / 标志 / 键（ASCII + 0）/ 值；条数上限 4096，值上限 16 MB（封面沿用 12 MB 上限）。
- 封面是二进制条目 Cover Art (Front)，值是「文件名 + 0 + 图片」；坏图只丢封面。
- APE 标签也常挂在 MP3 上：本轮只按 .ape / .wv / .tta / .mpc 认，MP3 不动。

### 29.4 媒体信息（Core/MediaDescriptions + MainForm.Metadata）

- **先量后写**（2026-11-15，640×480 / 25 fps / SAR 4:3 的 mp4）：libvlc 3.0.24 报
  profile=-1、level=-1、bitrate=0、description=null。所以轨道行只写"真有的"：
  分辨率、显示比例（SAR → DAR）、帧率、语言中文名、编码全名。
- 文件级「总码率」= 文件大小 × 8 ÷ 时长（容器平均），标成「总码率」，不当成轨道码率。
- H.264 的 Profile@Level 只在 libvlc 真给了 profile / level **且 fourcc 是 H.264** 时才翻译，
  别的编码的编号含义不同，不硬套（MediaDescriptions.ProfileLevel 的判据在纯逻辑断言里）。
- 顺带修掉两个一直存在的显示错误：Media.CodecDescription 的第二个参数是**编解码器 fourcc**
  （旧代码传的是轨道 id），以及兜底四字符码的字节序（VLC 把第一个字符放在最低字节，
  旧代码从高到低取，H.264 显示成「462h」）。

### 29.5 测试

- 第 9 项：Opus（评论包 70 KB 跨页）/ Vorbis / Speex / APEv2 / APEv1（带 header）/ 坏样本
  （坏 base64、截断 footer、截断页）；gated 播放器_TEST_OGGPROBE=1 用 ffmpeg 现造真实
  .opus / .ogg 再读一遍。
- 第 13 项：MediaDescriptions 的纯逻辑边界 + 真播放样本的「媒体信息」行断言
  （含"不出现 462h / @ / 0 kbps / und"）；gated 播放器_TEST_VIDEOPROBE=1 打原始字段。
- 变异 A1～A6 / B1～B4；原文见 [1.22.0计划.md](1.22.0计划.md) §10。

---

## 30. 冒烟看门狗（1.22.0）

### 30.1 为什么

1.21.0 验收时第 13 步「音轨记忆」挂死 **15 分钟**：界面线程不响应、CPU 不动、没有对话框，
只能手动杀进程。这类挂死最缺的不是"再等一会儿"，而是"卡在哪一段 + 卡住那一刻的现场"。

### 30.2 心跳与阈值

- PumpMessages 每转一圈、Journal 每写一行都刷新一次单调时钟（Stopwatch.GetTimestamp()），
  同时记下"当前是哪一步"。
- 阈值默认 **180 秒**，播放器_TEST_WATCHDOG（秒）可改、0 关掉。
  依据：合法但很久不泵消息的操作只有 ffmpeg 等待（≤60 秒）与 Media.Parse（≤15 秒）；
  网络那几条实测 82～93 秒但都在后台线程，界面照泵——**泵消息就不算挂死**。
- 触发时：先把「疑似挂死：第 X 步 / 已 N 秒」写进 smoke-journal.txt（快、且即使写转储失败也留下），
  再用 dbghelp.dll 的 MiniDumpWriteDump（MiniDumpNormal | MiniDumpWithThreadInfo）写一份
  迷你转储到 %TEMP%\smoke-hang-<pid>-<时间>.dmp，最后 Environment.Exit(3)。
  用 Exit 而不是 FailFast：FailFast 会让 WER 再记一次崩溃、在 CrashDumps 里多一份与本问题
  无关的转储，1.20.0 的崩溃取证会被污染。
- 看门狗线程是后台线程；写转储失败也照样报红（不会悄悄放过）。

### 30.3 自检与边界

- gated 播放器_TEST_WATCHDOG_SELFTEST=1：起 SmokeTest.exe --watchdog-selftest 子进程
  （阈值 2 秒、故意睡 60 秒），断言退出码 3、有转储、子进程自己的日志里有「疑似挂死」；
  子进程用临时日志文件，不删父进程的 smoke-journal.txt。
- **本机没有 cdb / dotnet-dump**：转储当场分析不了，它的用处是把现场留下来拿到别的机器看
  ——与 1.20.0 的崩溃取证同一条口径。
- 第 6 步（进度条标签）加了一段只诊断不断言的采样（每 100 ms 记一次标签 / 滑块 / 位置 / 时长 /
  状态 / 是否在拖动），失败时整段打进日志；判据一个字没改。
- 连跑里抓到了 1.21.0 那次偶发红的根因：合成拖动会打开鼠标捕获，**真实鼠标**在按住期间一动，
  `WM_MOUSEMOVE` 就落到滑块上、把它带到真实光标的位置（拖动本来的行为，不是产品 bug）。
  收口三件：检查前把真实光标停到屏幕左上角、结束还原；真实鼠标带跑（拖动状态还在而滑块值变了）
  → 打印原因跳过；拖动状态被清掉（计时器把标签 / 滑块写回播放时间）→ 仍然硬失败。
---

## 31. 字幕外观（1.23.0）

### 31.1 先跑探针（2026-11-16）

- libvlc 3 里与字幕外观有关的只有 `--freetype-*`（内核级）：`libfreetype_plugin.dll` 确实带
  `freetype-rel-fontsize` / `fontsize` / `color` / `outline-thickness` / `outline-color` /
  `background-color` / `background-opacity` 等选项；而 `libvlc.dll` **没有**运行时 API
  （只有 `libvlc_video_set_spu` / `_spu_delay`），LibVLCSharp 3.10.2 的 `MediaPlayer` 也只有 `SetSpu`。
- 探针（`播放器_TEST_SUBTITLEPROBE=1`，640×360 黑底 + 外挂 `.srt`，2 秒处截图）实测：
  - **截图里包含字幕**：有字幕 墨迹 1859，关字幕后 0（所以效果可量，不必抓屏）。
  - `--freetype-rel-fontsize` 的语义是**分母**（画面高度 ÷ 值），不是"越大越大"：
    默认（0）字高 20px、30 → 11px、15 → 21px、12 → 27px、8 → 42px。
  - 只改 `--freetype-color`（如 16711680 红）颜色真的变（红像素 1308）。
  - **媒体级写法（`:freetype-…`）逐像素与基线相同（1859 / 无颜色）**：一条都不生效，
    与 `transform` 旋转是同一个结论。
- 结论：外观参数只能**建内核时**给。会话内不新建内核（1.5.0 之后内核按旋转值缓存，
  反复新建会重蹈 M8 的坑），所以改设置**下次启动程序生效**——对话框与状态栏都写明。

### 31.2 改动

- `Core/SubtitleAppearance.cs`：四组预设（字号 小/默认/大/特大 → rel-fontsize 30/0/12/8；
  颜色 白/黄/青/绿；描边 细/粗；背景 淡/浓）+ `Normalize`（未知值退回默认）+
  `ToCoreArguments()`（**默认一个参数都不生成**）+ `Signature`（日志 / 断言用）。
- `PlayerEngine`：构造函数多一个 `SubtitleAppearance?` 参数，`CoreArguments(rotation, appearance)`
  把它拼进内核参数；老重载保留（旋转断言仍在用）。`MainForm` 构造引擎时从设置读一次。
- `Ui/SubtitleAppearanceDialog.cs` + 「字幕 → 字幕外观…」（代码插入，不改 Designer）：
  确定后只写设置 + 状态栏说明"下次启动程序生效"；不重载媒体、不新建内核。
- 设置新增 `SubtitleFontSize` / `SubtitleColor` / `SubtitleOutline` / `SubtitleBackground`
  （只增字段；`SettingsProfile` 归到「音视频输出」组）。

### 31.3 边界（都写进 README 与介绍）

- **只影响纯文本字幕**（SRT / 内嵌文本轨）：ASS / SSA 走 libass、按字幕文件自己的样式画；
  DVD 的图形字幕是位图；桌面歌词有自己的字号 / 浓度（`DesktopLyricsAppearanceDialog`）。
- 预览板是 GDI+ 的**近似**效果，不是 libvlc 的 freetype 渲染。
- `rel-fontsize` 越小字越大；数值超出预设范围不接受（设置里坏值归一成默认）。

### 31.4 测试

- 第 8 项：默认不生成参数、坏值归一、四个值都进签名、`CoreArguments` 里外观与旋转同时出现、设置 JSON 往返。
- 第 13 项（真播放）：黑底素材量字号（小 < 默认 × 0.8、特大 ≥ 默认 × 1.8）与颜色（黄色像素 ≥ 200）；
  白底素材量描边（粗的墨迹 ≥ 细的 1.05 倍）与背景（加背景后下半区平均亮度至少低 8）。
  截图量不到时打印原因后跳过（三态）；产品变异仍必须红。
- 变异 B1～B4：不传参数 → 字号不变；颜色恒为绿 → 黄色断言红；签名不含颜色 → 第 8 项红；
  不传描边 → 粗细无差别。原文见 [1.23.0计划.md](1.23.0计划.md) §10.2。

---

## 32. 串流最近地址（1.23.0）

### 32.1 数据与隐私

- `Core/RecentStreams.cs` 是纯逻辑：只收 `MediaFormats.IsStreamUri`（本地路径 / 空串丢掉）、
  去重（完全相同的字符串）、最新在前、上限 10 条；`Describe` 去掉 userinfo / query / fragment，
  只留 `scheme://host:port/…/最后一段`（≤60 字符）——**菜单与日志里不出现账号口令**。
- `AppSettings.RecentStreams` 在内存里是明文（菜单要显示、点了要播），落盘走
  `RecentStreamsStored`：逐条 DPAPI（`SecretProtector.ProtectStream`，entropy 与 LrcApi 密钥分开）。
  解不开的那一条直接丢掉，其余设置不受影响；**导出 / 方案里也是密文**（不把口令写进要转发的文件）。
- "清除最近地址"是隐私动作：**当场 `_settings.Save()`**，不像别的设置那样等退出。

### 32.2 菜单

- `MainForm.Streams.cs`：运行时把「最近地址」插到「打开网络串流…」之后（不改 Designer），
  `DropDownOpening` 时重建；空时是灰的「（暂无记录）」；条目 `Tag` 存完整地址，
  文字只显示 `Describe` 的短标签；末尾「清除最近地址」。
- 记录点：`OpenUrlDialog` 成功加入列表之后、以及点最近地址本身（移到最前）。

### 32.3 测试

- 第 8 项：归一 / MRU / 上限 10 / 标签脱敏 / 落盘是密文 / 解不开只丢一条 / 本地路径不收 / 清除后磁盘为空。
- 第 22 项：菜单插在「打开网络串流」之后、条目数 = N + 分隔线 + 清除、文字不含凭据、
  清除后菜单变灰且**磁盘上也没有**（先落盘一次再清除，否则"只清内存"验不出来）。
- 变异 C1～C4：明文落盘 → 红；不去重 → 红；上限 11 → 红；清除不落盘 → 红。

---

## 33. 文件浏览器（1.24.0）

### 33.1 为什么是侧栏第 5 页，而不是文件夹树

侧栏默认只有 300 DIP 宽。树 + 列表会把两边都挤到不可读，所以这一版是
**单列表 + 地址栏 + 返回 / 前进 / 上级 / 刷新 + 位置菜单**：地址栏已经能到任意目录，
收藏与最近浏览补"常去的地方"，不需要再养一棵树。文件页是侧栏第 5 个标签，也可用
「视图 → 文件浏览器分离为独立窗口」单独搬出去（`SidebarTab.Files = 4`）。

### 33.2 数据所有权

| 数据 | 主人 | 规则 |
| --- | --- | --- |
| 当前目录、返回 / 前进栈、收藏、最近浏览、排序、显示所有文件 | `Core/FileBrowserState` | 纯对象，不碰磁盘；历史 50 条、收藏 20 条、最近 10 条 |
| 一次目录读取的结果 | `Core/FileBrowserService` | 阻塞读当前一层；20,000 项上限；磁盘列表不读卷标 / 不碰 `IsReady` |
| 地址归一、父目录、短标签 | `Core/FileBrowserPaths` | 纯路径逻辑，一次磁盘都不碰 |
| 动作（播放 / 添加 / 下一首 / 整文件夹） | `MainForm.FileBrowser` | 只调现有 `AddPathsWithFolders` / `AddPathsToPlaylist` / `PlayIndex` / `PlaybackQueue` |
| 视图 | `Ui/FileBrowserView` | 只发事件；后台读取由它起，但结果回 UI 线程才改控件 |

文件页**不认识 VLC**，播放列表也**不认识文件页**。这样以后换文件页的布局或换播放流程，
两边不会互相牵连。

### 33.3 UI 线程零 I/O 与过期结果

- `ReadDirectory` / `ListRoots` 是阻塞方法，`FileBrowserView.StartLoad` 在 `Task.Run` 上跑；
  导航调用只做路径归一、改状态、起任务，直接返回。
- 每次导航取消上一条的 `CancellationTokenSource`，并递增代际号；结果回到 UI 线程时
  `version != _loadVersion` 就丢掉。慢目录（离线 UNC 的 SMB 超时）不会盖掉用户后来点的目录。
- CTS **不在 `CancelLoad` 里 Dispose**：读取线程可能还在用 token 的 `WaitHandle`；
  真正的释放放在任务结束后的 `CompleteLoad`。
- 单目录最多 20,000 项；只读当前一层。超过上限时截断并在状态行说明
  "已达显示上限，只列出了一部分"。
- 错误口径：不存在 / 无权限 / 不是文件夹 / 驱动器未就绪 / IO 失败分别说清；
  第一次恢复的上次目录打不开时回「此电脑」，不反复重试。
- 键盘：焦点在文件列表时，无修饰的方向键 / PageUp / PageDown / Home / End 显式还给
  `ListView`；回车打开、Backspace 上级、F5 刷新、Alt+←/→ 后退 / 前进；
  **Delete 被吞掉**——既不删文件，也绝不能漏到播放列表的"移除"上。

### 33.4 有界递归

文件浏览器里"添加整个文件夹 / 播放整个文件夹"才递归，走
`MediaScanner.Walk(folder, MediaScanLimits.LocalBounded(), …)`：**32 层 / 200,000 文件 /
不跟重解析点**。链接 / 目录联接指回上层时不会无限递归；触到上限时状态栏说"只扫了一部分"。
`MediaScanLimits.FollowReparsePoints` 默认 true，现有本地"打开文件夹"行为不变；
网络导入默认不跟。

### 33.5 分离窗口

- 三个悬浮窗（侧栏 / 播放列表 / 文件浏览器）共用 `MainForm.Floating.cs` 的保存、吸附与全屏隐藏；
  `FloatingPanel` 枚举分派"哪一个是哪一个"。
- 文件页分离时控件搬进 owned Form，侧栏该页显示「已分离」+「归位」；
  点窗口 ✕ 等同归位。归位默认打开侧栏并切到文件页（用户动作），
  但载入设置方案时归位**不**打开侧栏（`revealInSidebar: false`），不推翻方案里的"侧栏收起"。
- 位置 / 大小 / 吸附状态存在 `FileBrowserWindowX/Y/Width/Height`、`FileBrowserSnap`、
  `FileBrowserSnapOffset`；关窗与退出都会写。
- 全屏时统一隐藏，退出全屏按设置恢复；简化形态（音频 / 迷你）里文件页随侧栏收起，
  已分离的窗口保持可用，菜单项按"是否已分离"动态可用。

### 33.6 设置与文档

新增 13 个设置字段，归「界面与主题」（分离 / 排序 / 显示所有）、
「窗口与悬浮」（几何 / 吸附）、「会话」（最后目录 / 收藏 / 最近）。
排序依据存**字符串**（`FileBrowserSort`），不用新枚举落盘——`JsonStringEnumConverter`
碰到未知值会让整份设置读不出来，这是项目里已有的坑。
设置方案与导出里是明文路径（不是凭据，和最近串流地址不同，不加密）。
唯一的前向兼容代价：`SidebarPage` 新增 `Files`，1.23 及更老版本读到会走设置抢救。

### 33.7 测试

- 第 33 项（第 28 个运行步骤）：路径归一、历史 / 收藏 / 最近、当前层读取与过滤、
  四种排序、20,000 上限截断、错误与取消、32 层有界递归、真窗体导航、假 I/O 600 ms
  证明导航 < 200 ms、慢 A / 快 B 的代际丢弃、播放 / 下一首 / 递归加文件夹、
  Delete 不误删、分离 / 吸附 / 归位 / 窗口 ✕ 归位 / 跨重启恢复。
- GATED：`播放器_TEST_FILEBROWSERPROBE=1` 造 5,000 个空文件，只量读取耗时 / 条数 / 内存。
- 变异 8 条（同步读取 / 去掉代际 / 忽略显示所有 / 文件夹不排前 / 前进栈不清 /
  收藏上限失效 / 整文件夹只加一层 / 分离状态不落盘），原文见
  [1.24.0计划.md](1.24.0计划.md) §10.2。

---

## 34. 文件页搜索 / 类型筛选 / 拖放 / 定位（1.25.0）

### 34.1 搜索与类型筛选：视图态，不碰磁盘

- `Core/FileBrowserFilter` 只做两件纯逻辑：按空白切词、**每个词都要命中文件名**
  （`OrdinalIgnoreCase`，与关系），以及按 `FileBrowserKind` 判断类型。
  **文件夹与磁盘在类型筛选下永远通过**——筛的是文件，不能把可导航的入口一起藏掉。
- 搜索词与类型筛选是 `FileBrowserView` 的临时视图态，不写设置、不发 `StateChanged`。
  目录导航（打开 / 前进 / 后退 / 上级 / 恢复设置）清空两者；F5 刷新保留。
- `FillList` 先算 `_visibleEntries = _entries.Where(过滤)`，再建行；`ListViewItem.Tag` 仍是
  `FileBrowserEntry`，所有动作按对象而不是行下标，筛选不会把"双击的是哪一项"搞错。
- 状态行的数字来自"总数 / 可见数"；有筛选时写「只看视频 · 筛选 3/12 项」，
  没有筛选时保持原来的「N 项（M 个文件夹）」。**过滤只在内存里做**，不新增任何目录 I/O。
- 键盘：搜索框是 `TextBoxBase`，已有的 `IsTypingTarget` 会让字母 / 空格 / Delete 归文本框；
  `Ctrl+F` 在 `MainForm.Shortcuts` 的文件页分支里聚焦搜索框；`Esc` 清空、`Enter` 返回列表。
  不引入 ComboBox：类型筛选用「位置」菜单，避免焦点落在下拉框后空格键的去向问题。

### 34.2 拖到播放列表：两个格式，一条有界分支

- `Ui/FileBrowserView.BuildFileDropData` 同时放：
  - `DataFormats.FileDrop`（资源管理器 / 其它程序能接）；
  - `FileBrowserDrag.Format`（`"播放器.FileBrowserPaths"`，只给本程序）。
- `MainForm.Files.HandleDrop` 先看内部格式：有就走
  `AddPathsWithFolders(..., boundedLocalFolders: true)`；没有才按外部 `FileDrop` 的旧行为。
  这样**文件页拖进来的文件夹**与右键「添加整个文件夹」共用 32 层 / 200,000 文件的有界扫描，
  不会从拖放这条路绕过 1.24.0 的边界。拖到外部程序仍按普通 `FileDrop` 处理。
- 数据对象按 `ListViewItem.Index` 排序、按完整路径去重；拖放不删除 / 不移动 / 不改名。
- 冒烟不合成真实 OLE 拖动（阻塞式拖放循环），只验数据对象与 `HandleDrop` 的接线；
  真实拖动是手工验收项。这一点在 1.25.0 计划里写明。

### 34.3 定位当前播放文件

- 入口在文件页「位置」菜单顶部，发出 `LocateRequested`；`MainForm.FileBrowser` 只认
  `_engine.HasMedia && _engine.CurrentPath`，网络流 / 光盘 / 文件已不在时分别给状态栏说明。
- `FileBrowserView.NavigateToFile` 清空临时筛选、导航到所在目录，记
  `_pendingSelectPath`；目录读完（或本来就在当前目录）后按 `FullPath` 选中并 `EnsureVisible`。
- 侧栏停靠 / 侧栏悬浮 / 文件页分离三种状态都走 `ShowFileBrowser()` 的既有入口：
  分离窗口 `Show + Activate`，悬浮侧栏打开侧栏窗口，停靠侧栏展开并切到文件页；
  音频 / 迷你窗口里若文件页不可达，只说明、不强行切换窗口形态。

### 34.4 测试与变异

- 第 33 项（第 28 个运行步骤）里新增：搜索大小写 / 多关键字与关系 / 清空恢复、
  类型筛选与"文件夹始终在"、`Ctrl+F` 与搜索框打字不被命令层抢、拖放数据两格式、
  40 层目录拖放只走有界、侧栏与分离窗口定位、状态行筛选数字。
- 冒烟口径仍是 **28 / 33**，不新增步骤编号；GATED 5,000 文件探针额外打印空查询与两词查询耗时。
- 8 条变异（搜索恒真 / 或关系 / 大小写敏感 / 忽略类型 / 隐藏文件夹 / 拖放只带一条 /
  拖放退回无界 / 定位不选中），原文见 [1.25.0计划.md](1.25.0计划.md) §6.2。

### 34.5 边界

- 搜索只筛当前一层，不递归、不建索引；类型筛选只筛文件，文件夹 / 磁盘始终可见。
  1.26.0 起可以勾选「含子文件夹」按 `Enter` 递归，见 §35；默认仍是当前层。
- 不新增设置字段（仍 7 组 92 项）；筛选是临时视图态，导航即清。
- 缩略图、文件夹树、删除 / 改名 / 移动、SMB 自动发现仍不做；缩略图需要单独一轮
  （大图标懒加载 + 图片缓存 + 网络盘超时），见 1.25.0 计划 §2。
- 已知 Application Hang 本轮未修；验收环境仍按"关掉其它播放器、每次留间隔"处理。

---

## 35. 文件页递归搜索（1.26.0）

### 35.1 为什么是“按 Enter 的显式动作”

当前层的搜索是内存过滤，敲一个字就能重排；递归搜索要读磁盘，如果也按字触发，
在几十万项的目录上就是“每敲一个字扫一遍盘”。所以：

- 未勾选「含子文件夹」：完全保持 §34 的即时过滤。
- 勾选后：打字只更新查询，**按 `Enter` 才启动**；查询一改就丢弃上一轮结果并回到当前层，
  状态行提示「按 Enter 搜索「新词」」。
- 结果是一份**快照**：不是实时视图，`F5` 才重搜；类型筛选在内存里再筛，不触发重扫。

这是有意的交互语义，不是“还没做实时”。

### 35.2 `Core/FileBrowserSearch`：有界、可取消、无界面

| 项 | 规则 |
| --- | --- |
| 遍历 | 显式栈 DFS；每个目录 `EnumerateFileSystemInfos()` 只枚举一次 |
| 分类 / 隐藏 | 复用 `FileBrowserService.CreateEntry`，不复制一套 |
| 默认隐藏 | 隐藏 / 系统项（含目录）不进入；「显示所有文件」才收 |
| 重解析点 | 不向下走；名字命中的链接可作为结果出现，但不展开 |
| 本地上限 | 32 层 / 20,000 条结果 / 200,000 个已看条目 |
| 网络上限 | 16 层 / 10,000 条 / 100,000 条（`MediaFormats.IsNetworkPath` 选） |
| 取消 | 每个条目 / 目录之间检查 token；已找到的保留，调用方丢弃 |
| 子目录失败 | 只跳过该层并累加 `UnreadableFolders`，不把整次搜索判失败 |
| 根目录失败 | 不存在 / 是文件 / 无权限 / IO 分别给用户可读文案 |
| 进度 | 约 100 ms 或每 200 条报告一次；视图用 `BeginInvoke` 搬回 UI 线程 |
| 排序 | core 不排序；视图按当前 `FileSortField` 排 |

**为什么进度不用 `Progress<T>`**：它依赖 `SynchronizationContext`；测试宿主里可能为空，
回调会跑到线程池上，晚到的进度就能把完成后的状态行盖掉。`FileBrowserView` 用
`SearchProgressRelay` + `BeginInvoke`，并在 UI 线程再校验一次代际号与 `_searching`。

### 35.3 视图数据流

- `_entries` 永远是“当前目录读到的条目”；搜索结果放 `_searchResults`，不覆盖它。
- `FillList` 按状态选源：搜索结果 → 只再应用类型筛选；递归勾选但未搜索 → 当前层全部条目
  （查询先不生效）；普通 → 查询 + 类型。
- 行仍是 `ListViewItem.Tag = FileBrowserEntry`，播放 / 添加 / 下一首 / 拖放 / 复制路径都按完整路径。
- 第三列「位置」由 `FileBrowserPaths.RelativeFolder` 算相对当前目录的父路径：
  根层为空，`nested\sub` 里的结果写 `nested\sub`。普通状态列宽 0。
- 搜索启动 / 完成 / 取消 / 进度都带 `_searchVersion`；CTS 在任务结束的续体里释放，
  不在 `CancelSearch` 里提前 `Dispose`（沿用 §33.3 的规矩）。
- 导航（打开 / 前进 / 后退 / 上级 / 恢复设置 / 定位）清空查询、类型筛选与「含子文件夹」；
  `F5` 在结果页重搜。

### 35.4 键盘

- 搜索框：`Ctrl+F` 聚焦、`Esc` 取消 / 清空、`Enter` 在勾选时启动搜索，未勾选时回列表。
- 「含子文件夹」是主窗体里新增的**可聚焦 `CheckBox`**；`IsTypingTarget` 必须把它算进去，
  否则空格会被命令层吃成播放 / 暂停、回车会被文件页当成“打开选中项”。
  第 33 项有一条“焦点在开关上时空格不被命令层接住”的断言。

### 35.5 测试与变异

- 第 33 项（第 28 个运行步骤）新增：core 三层命中 / 大小写 / 与关系 / 隐藏项 / 深度与结果上限 /
  取消 / 根目录错误 / 进度 / 本地与网络上限 / 相对位置；真窗体范围开关、位置列、类型筛选、
  改查询清结果、`Esc`、`F5` 重搜、慢搜索代际丢弃、此电脑禁用、开关空格不被抢。
- 冒烟口径仍是 **28 / 33**；新增测试文件是 partial，不新增步骤编号。
- GATED 探针加递归搜索耗时 / 文件夹数 / 命中数。
- 8 条变异（不递归 / 隐藏目录 / 忽略类型 / 位置列 / 结果上限 / 取消 / 导航不取消 / Enter 不启动），
  原文见 `docs/1.26.0计划.md` §5.4。

### 35.6 边界

- 不建索引、不自动刷新、不做实时递归；每次 `Enter` / `F5` 都是重新读盘。
- 离线 SMB 上正在返回的那次枚举不可立即取消；`Esc` 只阻止后续条目，界面不冻。
- 不跟目录联接 / 符号链接；自动化未造 junction（清理风险），代码检查 + 手工覆盖，文档写明。
- 不新增设置字段（仍 7 组 92 项）；范围是临时视图态，导航即清。
- 缩略图、文件夹树、删除 / 改名 / 移动、SMB 自动发现仍不做。
- 已知 Application Hang 本轮未修。
---

## 36. 文件页封面缩略图（1.27.0）

### 36.1 形态：平铺是"另一次排版"，不是另一套数据

- `View.Details` ↔ `View.LargeIcon` 只换列表形态；`_entries` / `_searchResults` / 排序 / 筛选 /
  拖放 / 双击 / 右键 / 键盘全部沿用原来那几段代码（`ListViewItem.Tag` 仍是 `FileBrowserEntry`）。
- 两套 ImageList 前 7 位的种类顺序相同（文件夹 / 磁盘 / 视频 / 音频 / 字幕 / 播放列表 / 其他），
  所以 `ImageIndex` 在两个形态里指同一种图标；缩略图追加在大图标 ImageList 的第 7 位之后。
- 切回详情必须把每行 `ImageIndex` 复位成小图标那一套：详情用的是 `SmallImageList`，
  缩略图索引在那里是空的。这一步由 `ApplyThumbnailMode()` 做，`FillList` 重建时也会重新赋值。
- 平铺下没有表头，`AdjustColumns` 直接返回；递归搜索结果（要显示「位置」列）强制回详情，
  清空搜索后回到平铺——**平铺里看不见的位置信息不能被静默藏掉**。

### 36.2 数据流

```
FillList → ApplyThumbnailMode（形态）→ RefreshThumbnails
  ├─ 详情 / 搜索结果：CancelThumbnails（代际号 +1、清排队）
  └─ 平铺：RequestThumbnails
        遍历 _visibleEntries（视频 / 音频、非网络、前 MaxThumbnails 个）
          ├─ 缓存命中 → 直接给行贴图
          ├─ 负缓存命中 → 跳过（不再重试）
          └─ 其余 → ThumbnailQueue.Request(key, path, edge, version)
ThumbnailQueue（专用线程）
  CoverArtLoader.Load（TagReader 内嵌图 → SidecarCover 外挂图）
  CoverThumbnails.Decode（解码 + 等比缩放 + 上限）
  Ready(result) → 视图 BeginInvoke → 校验代际号 → 加入 ImageList → 贴到行
```

- **缓存键 = 路径 + 大小 + 修改时间**：只看路径的话，换了封面 / 换了压制版本还会显示旧图。
- **负缓存**：解不开的封面记下来，重进目录不再读一遍（一个坏文件不该反复拖慢整页）。
- **上限**：每目录 300 个请求、队列 400、缓存 512 条；触到每目录上限在状态行写
  「缩略图只做了前 N 个文件」——少做了要说。
- 网络路径不做（离线共享上的读盘不可取消，与 §35 的递归搜索同一条理由）。

### 36.3 线程与所有权

- 读 + 解码都在 `ThumbnailQueue` 的**一条专用线程**上（不占线程池，与 1.19.0 标签队列同规矩）。
- 位图所有权一条线：队列生产 → 随 `Ready` 交付；交付不成就由队列释放。
  视图在丢弃（代际号不符 / 已释放 / 换形态）时释放临时位图。
- 回 UI 用控件 `BeginInvoke`，不用 `Progress<T>`（1.26.0 的老坑：测试宿主里上下文为空，
  回调会跑到线程池上与列表抢）。
- 释放顺序：先摘 `LargeImageList`，再释放位图与大图标集；主题 / DPI 变化整份重建（索引都是旧的）。
- `Dispose` 只置停止信号 + 最多等 200 ms：读盘线程可能卡在不可取消的 Read 上，
  它是后台线程，进程退出时不会被它拖住。

### 36.4 两个按钮的文字被切（同类教训）

`LayoutToolbar` / `LayoutFilterBar` 原来把「位置」写死 `Scaled(42)`、「含子文件夹」写死 `Scaled(88)`。
字号 / DPI / 字体替换任意一项偏一点，文字就比按钮宽、字被切掉一半（所有者 2026-11-20 截图：
「位置」只剩「位」）。现在 `MeasureButtonWidth` 现量 `TextRenderer.MeasureText` 再加两侧留白；
第 33 项断言"文字宽 ≤ 按钮内宽、按钮右边界 ≤ 文件页宽"。
**写死的尺寸不要拿去赌字体宽度**——这是和 §26「对话框别用行数 × 行高估算」同一族的教训。

### 36.5 测试

- 第 33 项新增：平铺形态 / 尺寸、内嵌与 MP4 covr / 外挂封面的像素断言、无封面与坏封面回类型图标、
  后台线程、正 / 负缓存、缓存键（换封面要重做）、迟到结果丢弃、队列上限、每目录预算与状态行、
  网络规则、搜索结果强制详情、切回详情复位、220×200 渲染与平铺滚轮、按钮文字宽度。
- 8 条变异，原文见 `docs/1.27.0计划.md` §5.4。
- GATED 探针：`播放器_TEST_THUMBNAILPROBE`（100 张封面读取 + 解码）、
  `播放器_TEST_LAYOUTPROBE`（文件页几何与按钮文字宽度），只量不判。

### 36.6 边界

- 只做封面，不截视频帧（第二条解码链是 F6 那一族）；不认图片文件；不落盘（退出即丢）。
- 平铺没有大小 / 位置列；搜索结果强制回详情。
- 已知 Application Hang（`0xCFFFFFFF`）本轮未修。

---

## 37. 文件页导航（文件夹树）与自动刷新（1.28.0）

### 37.1 文件夹树

- `Core/FolderTreeModel`：`ChainOf` 给出祖先链（本地盘根 / UNC 共享根都收得住），
  `ChildFolders` 只列子目录并标出 `ReparsePoint`；上限 2,000，隐藏项跟随「显示所有文件」。
- `Ui/FolderTree` 只是外观（主题 / 行高 / 无障碍）；懒加载、代际号、选中同步全在
  `Ui/FileBrowserView.Tree`：每个节点带一个占位子节点，`BeforeExpand` 时才 `Task.Run` 枚举，
  结果 `BeginInvoke` 回来（不用 `await`：测试宿主里没有同步上下文，`await` 会回到线程池碰控件）。
- 树与列表是**双向**同步：`AfterSelect` → `NavigateTo`；`ApplyLoad` → `SelectTreePath`（逐层展开，异步续跑）。
  回环用 `_syncingTree` 挡；连续导航用 `_revealTarget` 覆盖。
- 默认关且宽度 < 360 逻辑像素时置灰：默认侧栏 300 宽，塞 160 的树之后列表只剩一点点；
  "拖宽或分离"比"挤成两列都看不见"诚实。

### 37.2 自动刷新

- `Core/FolderWatch`：`FileSystemWatcher` + 尾部去抖 500 ms + 最短间隔 1 秒 + 64 KB 缓冲 +
  溢出计数；网络位置 / 此电脑不可盯（与缩略图、递归搜索同一条离线共享理由）。
- `Ui/FileBrowserView.Watch`：静默刷新**不复用 `StartLoad`**（那会清空列表、设 `_loading`、
  写「正在读取…」）。它单独读目录、比"路径 + 大小 + 修改时间"签名，只有变了才 `FillList`，
  再按路径恢复选中 / 焦点 / 顶部项；搜索页直接跳过。
- 边界：只盯一层（递归 watcher 在解压 / 下载时就是事件风暴）；目录没了停 watcher 走普通 `Reload`；
  溢出 3 次停用并说明，不在后台无限重建。

## 38. 缩略图二轮：视频首帧 / 落盘缓存 / 预算（1.28.0）

- **抓帧**（`Ui/VideoFrameGrabber`）：一个复用的 `MediaPlayer` + `vmem` 回调（不建窗口、不出声）。
  三个实测坑写进了类注释：`SetVideoCallbacks` 不给 opaque（只能静态单实例）；
  `pitches` / `lines` 必须写（不写 VLC 不往我们的缓冲写，整帧几乎全黑）；
  缓冲只增不减（播放中按尺寸 Free 旧缓冲 → 全黑，甚至 `STATUS_HEAP_CORRUPTION`）。
  只收"有亮度或有层次"的帧（起播空白帧 / 片头黑场跳过），单文件 6 秒预算，连续 3 个失败停用。
- **缓存**（`Ui/ThumbnailCache`）：`%AppData%\播放器\thumbnails`，SHA-256 键含路径 + 大小 +
  修改时间 + 边长；PNG 原子写；128 MB 上限按最旧删到 75%（最多每 5 分钟算一次）；
  坏文件删掉重做；失败结果不落盘（"没有封面"是内存里的负缓存）。
- **队列**（`Ui/ThumbnailQueue`）：两条 FIFO（封面 / 帧）、一条专用线程；封面先做——
  一个视频的 6 秒超时不能挡住后面歌曲的封面。每目录 60 帧上限在视图侧计数并写进状态行。
- **两个入口一份状态**：主菜单「视图 → 文件浏览器缩略图（平铺）」与文件页「位置」里的同一项
  都只调 `SetThumbnails`，勾选由 `UpdateFileBrowserMenuState` 从 `State.ShowThumbnails` 反推。

## 39. 音频窗口里的侧栏分离（1.28.0）

- 1.9.0 的结论不变：音频窗口**不保留停靠的侧栏 / 播放列表**（那会变成小一号的视频窗口）；
  本轮只放开"侧栏可以分离成悬浮窗"。
- `UpdateWindowModeGating`：音频里「侧栏分离为悬浮窗」可用；「显示侧栏」只在已分离时可用；
  迷你里不给新分离，但已分离的可以归位（否则出不来）。
- `SetSidebarFloating(reveal: true)`（菜单路径）顺手打开「显示侧栏」，避免"分离了却看不见"；
  启动恢复走默认 `reveal: false`，尊重上次的收起状态。
- `DockSidebar` 归位时按形态保持收起：`Panel2Collapsed = !ShowSidebar || IsAudioWindow || IsMiniWindow`。
- 文件页在音频窗口里的可用条件加 `SidebarFloating`：`ShowFileBrowser` 会亮出侧栏窗口并切到文件页。

## 40. 关窗收尾有界与分步追踪（1.29.0）

- **问题**：音频窗口关闭那一处从 1.18.0 起偶发 **Application Hang**（退出码 `0xCFFFFFFF`，Windows
  约 50 秒后把进程关掉）。现场只有"最后一条成功日志"，而它之后收尾还有十几段——没有分步记录，
  下一轮还是只能猜是卡在"放引擎"还是"放系统媒体控件"。
- **追踪**（`Ui/ShutdownTrace`）：环形容量 48，`Begin()` / `Step("摘画面输出")` / `Dump()`；
  只记名字与相对毫秒，不碰窗口、不碰引擎、不写磁盘（它夹在收尾每一步之间，自己不能再引入阻塞）。
  看门狗判挂死时把 `Dump()` 一起写进 `smoke-journal.txt`。
- **有界**（`Ui/BoundedTeardown`）：`_engine.Dispose()` 交给后台线程，界面最多等 **2 秒**；
  完成就照旧往下走，超时记一行「收尾超时」并继续关窗（后台线程是 background，进程退出时回收）。
  释放顺序**不变**：先 `videoView.MediaPlayer = null`，再放引擎（1.18.0 的规矩）。
- ⚠ **两个坑（实测）**：
  ① 第一版是"一边等一边 `DoEvents`，界面照样响应"，冒烟当场原生崩（`0xC0000005`，崩在
     `libvlc_audio_get_delay`）——后台在拆引擎，泵进来的消息里却有引擎刚投递的状态回调，
    正要去读一个已经在拆的 libvlc 对象。**等待期间一律不泵消息**：2 秒静默比拿消息泵和释放赛跑安全。
  ② 光断言"追踪里有「摘画面输出」"守不住（把那一行挪到放引擎后面，顺序照样"对"）；所以还记
     `VideoOutputDetachedBeforeTeardown`（赋值之后 `videoView.MediaPlayer` 是不是真的空了），
     两条一起才守得住 1.18.0 那条坑。
- **验证**：第 30 个运行步骤 / 第 35 项检查（6 轮真实关窗 ≤ 2500 ms、顺序、资源增量、4 秒慢收尾
  在 2 秒上界处放弃）；GATED `播放器_TEST_TEARDOWN=N` 连跑 N 轮（门槛：单轮 ≤ 2500 ms、
  关窗那一段线程 +≤ 5 / 句柄 +≤ 30）。**根因未定**，这一版修的是"不让它把界面挂住"。

## 41. 快捷键覆盖层（1.29.0）

- **唯一来源不变**：1.12.0 的命令目录仍是唯一清单；1.29.0 只把"默认键"与"生效键"拆开——
  `PlayerCommandCatalog.Defaults` 是出厂表，`All` 是"默认 + 覆盖"，`Configure(overrides)` / `Reset()`。
  菜单键串、工具栏提示、F1 说明、快捷键映射全部从 `All` 现取，所以改一处四张脸一起变。
- **文本形态**（`Ui/ShortcutKeyText`）：`Format` ↔ `TryParse` 成对，字面量与 1.11.0 起菜单上的一致
  （`Space` / `←→↑↓` / `PgUp` / `PgDn` / `Enter` / `Esc` / `Delete` / `[` `]` / 字母数字 / `F1`～`F24`）。
  只有"画得出来、读不回来"的错才会在重启之后才暴露，所以两半放在同一个类里、测试做往返。
- **落盘**（`Core/AppSettings.ShortcutOverrides`）：`"命令Id=键"`，同一命令可两行（主键 / 次键），
  `"Id="` 表示这条命令没有键；**只写与默认不同的项**（没动过的跟着以后版本的默认键走）。
  认不识的条目忽略并提示一次，不会让程序起不来。
- **校验**（`Ui/ShortcutBinding.Validate`）：撞车（一个键给两条命令）与保留键都挡在保存前；
  保留键表带原因（`F1` / `Delete` / `Esc` / `Enter` / `Tab` / `Backspace` / `F5` / `Ctrl+F` /
  `Alt+←→` / `Ctrl+Alt+D`）。1.30.0 起逐帧 / 延迟 / 歌词偏移已进目录，不再列为保留键。
- **边界**：覆盖目录里的 33 条（1.30.0 从 25 条扩到 33 条）；文件页与 DVD 菜单、Esc / Enter 等
  上下文键、全局热键与多媒体键仍固定（要改是"把上下文重新设计"，不是搬一张表）。
- **验证**：第 31 个运行步骤 / 第 36 项检查（文本往返、只存差异、撞车与保留键、真窗体新键执行 /
  旧键不执行、菜单 / 工具栏 / F1 同步、对话框行数与 DPI 不越界）；1.30.0 起再加 8 条命令的
  默认映射、菜单键串与旧键不执行。

## 42. 数据目录判定：便携模式（1.29.0）

- **顺序**（`Core/DataDirectory.Resolve`）：环境变量 `播放器_DATA_DIR` → 程序旁边有
  `portable.ini`（数据放 `<程序目录>\data`）→ `%AppData%\播放器`。
  环境变量仍最优先（冒烟整套靠它把数据指到临时目录）。
- **判定即建目录**：选便携之后真的 `CreateDirectory` 一次；建不出来（只读介质 / 权限）就
  **退回** `%AppData%\播放器`，并在状态栏说一句（"便携模式：程序目录写不进去，数据退回 …"）。
  便携模式生效时也说一句（否则用户不知道数据搬了地方）。
- **不预置 marker**：便携 zip 里刻意不放 `portable.ini`——老用户解压覆盖时数据仍留在 `%AppData%`，
  不会"凭空搬家"；想要便携就自己放一个（README / 参考手册写了怎么放）。
- **进程内只判定一次**（`DataDirectory.Current` 惰性缓存）：同一进程里数据目录必须稳定，
  否则"设置存在一半、历史存到另一半"。
- **验证**：第 32 个运行步骤 / 第 37 项检查（纯判定矩阵：环境变量优先 / marker 生效 /
  不可写退回 / 同名目录不算 marker；冒烟自己的数据目录仍是临时目录；「关于」里写的是同一处）。

## 43. 文件页缩略图的可见优先与批量贴图（1.30.0）

- **为什么改**：1.28 的管线是"一进目录把整个目录（预算 300/600/1000）排进队列 + 每张结果
  BeginInvoke + 每张遍历整个列表 + 缓存满了 `ResetThumbnails()` 里全量重排"。实测 600 项目录
  打开要 **4.76 s**、只做出 401 张（队列上限 400 把剩下的丢了），滚动到底末项没有图；
  跨目录累计到 512 条时还会整份复位重来。所有者报的"打开缩略图后浏览太卡顿"就是这一串。
- **可见优先**：`RequestVisibleThumbnails` 只排当前视口 + 前后各一屏；`ScrollBy` 后立刻补，
  原生滚动 / 键盘由 200 ms 轮询补；视频帧再等滚动停下 300 ms，避免边滚边让 libvlc 解码。
- **批量贴图**：worker 只把结果放进 `ConcurrentQueue`；UI 每 50 ms 取最多 16 张，
  一次 `BeginUpdate/EndUpdate`；**队列为空时完全不碰 ListView**（否则 20 次/秒的空包就是持续闪烁），
  `FillList` 建"路径 → 行"字典，贴图 O(1)。
- **复位**：缓存满 512 条时只清内存 + 重建 ImageList，并按"首个可见项 + Bounds.Top"恢复滚动，
  再只请求可见范围；预算集合保留，不重复扣。
- **帧取消**：`ThumbnailQueue._frameEpoch` + `IVideoFrameSource.Grab(..., isCancelled)`，
  取消的 `null` 带 `Aborted`，不记负缓存；单 worker 不变，封面优先。
- **实测**（合成 600 项、2 ms 假封面）：打开 **0.72～1.18 s**、初始请求 **24～60**（随视口宽度）、
  UI 最大停顿 **62～114 ms**；滚到底末项有图，复位 **1** 次，封面来源调用 **600**；
  预算 300 时已选 **300**、跳过 200+ 并写状态行；截帧在飞时导航首图 **174～269 ms**、取消生效。
- **验证**：第 33 个运行步骤 / 第 38 项检查（可见项全出图、初始请求 ≤300、批量 / 查找比、
  滚到底 / 复位锚点 / 预算截断 / 隐藏即停 / 截帧取消 / **空闲不重绘**）；A 部分 11 条变异。

## 44. 快捷键覆盖扩到 33 条（1.30.0）

- 逐帧 / 上一帧、音画与字幕延迟、歌词偏移 8 条从 `MainForm.Shortcuts` 的固定 switch 搬进
  `PlayerCommandCatalog`（新分组「画面与同步」）；默认键不变（`E` / `Shift+E` / `G` / `H` / `J` /
  `K` / `Ctrl+]` / `Ctrl+[`），行为不变，只是可改。
- 执行入口仍是 `ExecuteCommand`；`CanExecute` 对这 8 条为 true，具体动作在
  `StepFrame` / `StepDelay` / `AdjustLyricsOffset` 里按媒体 / 歌词状态给原因。
- 音画同步 / 逐帧菜单改成 `BindCommand`，键串随 `RefreshCommandShortcutDisplays` 走；
  歌词偏移有 4 份宿主（视图 / 歌词右键 / 桌面歌词 / 托盘），由 `RefreshLyricsOffsetItem`
  在每次刷新时从目录现取键串。
- 保留键表删掉这 8 个；F1 / Delete / Esc / Enter / Tab / Backspace / F5 / Ctrl+F / Alt+←→ /
  Ctrl+Alt+D / 多媒体键仍固定，`ShortcutDialog` 与 F1 帮助同步。
- **验证**：第 31 个运行步骤 / 第 36 项检查新增默认映射、保留表、真窗体改键 / 菜单键串 /
  旧键不执行；B 部分 6 条变异。

## 45. 主播放列表多选（1.31.0）

- **数据流不变**：`ListViewItem.Tag` 仍是播放列表**模型索引**；批量动作统一走
  `GetSelectedPlaylistIndices()`（升序、去重），筛选只影响哪些行被画出来，不影响索引含义。
- **入口**：`listViewPlaylist.MultiSelect = true`；Ctrl / Shift 用 WinForms 原生多选，
  `Ctrl+A` 由 `OnPlaylistKeyDown` 处理——只选当前 `listViewPlaylist.Items` 里看得见的行，
  避免筛选状态下把被筛掉的条目悄悄带进批量删除。
- **批量动作**：移除走已有的 `Playlist.RemoveMany`（整批只触发一次 `Changed`）；
  「下一首播放」/ 复制路径早已按多项实现；「找出重复项」本来就一次选中所有重复项，
  多选打开之后用户才真的能看见并一起删除。
- **选中清理**：`RemoveMany` 会触发 `RefreshPlaylistView`，重建前会读一次当前选中并在重建后
  按**模型索引**恢复。删除会移位，所以 `RemoveSelectedPlaylistItems` 必须在改模型前
  `SelectedIndices.Clear()`；否则恢复出来的是"本来没选"的行。
- **边界**：上移 / 下移与拖动换位当时只对一项生效（整批移动的插入语义没有定义）；
  资源管理器 `/select,` 一次只能定位第一项；`Ctrl+A` 在 50,000 行时的耗时没有量过。
  **1.32.0 已把整批移动与撤销补上，见 §46。**
- **验证**：第 34 个运行步骤 / 第 39 项检查（`MultiSelect`、Ctrl+A 全量与筛选后、
  菜单数量文本、批量移除 6 → 4 且选中清空、批量入队 2 条、复制 2 行、单项上移 / 移除）；
  7 条变异见 [1.31.0计划.md](1.31.0计划.md)。

---

## 46. 主播放列表整批移动与撤销移除（1.32.0）

- **块语义**：`Playlist.MoveMany(indexes, insertBefore)` 先把选中的条目按原相对顺序收集成一个块，
  从列表里删掉，再把插入点按"插入点前面被删了几个"修正，最后 `InsertRange` 回去。
  所以非连续选中会跨过中间未选中的项，块内相对顺序不变；整批只触发一次 `ContentChanged`。
- **当前项按对象引用重算**：`MoveMany` / `InsertRestored` 在改列表前抓住 `Current` 对象，
  改完用 `IndexOf` 找回它的新下标。正在播的那一项不会因为换位 / 撤销而指到别人身上。
- **撤销快照**：`RemoveSelectedPlaylistItems` 在改模型前保存"条目对象 + 原索引"；`Ctrl+Z`
  （列表上的固定键）或右键「撤销移除 N 项」走 `InsertRestored`。还原用"按最终位置填数组、
  再按顺序填剩余旧项"的 O(n) 做法，避免 50,000 条逐条 `Insert` 的 O(n²)。
  只保留一级，不落盘，不恢复播放；`Clear` 仍走确认框，不纳入撤销。
- **失效**：`ContentChanged` 清快照（排序 / 移动 / 载入 / 清空）；`Changed` 再按条数补一道
  （`AddRange` 只发 `Changed`，批量添加没有 `ContentChanged`）。切换当前项不清。
- **选中**：改模型前先 `SelectedIndices.Clear()`，重建后显式选中移动后的块 / 还原
  的条目；否则 `RefreshPlaylistView` 会按旧索引把"本来没选"的行选回来。
- **拖动**：`CanReorderPlaylist` 只拦筛选与空选择；多选允许。`ReorderSelectedTo` 在落点
  位于选中块范围内（含首尾边界）时不动，拖到块之前 / 之后才重排。
- **测试**：第 35 个运行步骤 / 第 40 项检查（块上移 / 下移、拖动到末尾、边界置灰、
  筛选禁用、撤销原位置 / 选中 / 一级、排序与添加后失效、模型当前项在块内 / 块外、
  `InsertRestored` 当前项）；11 条变异见 [1.32.0计划.md](1.32.0计划.md)。
- **边界**：50,000 条的移动 / 撤销仍各整建一次界面（约 1.5 秒，未专门再量）；
  真实 `DoDragDrop` 的多选路径无法在冒烟里合成鼠标，覆盖的是 `CanReorderPlaylist` +
  `ReorderSelectedTo`；不恢复播放，不跨重启。
  **1.33.0 已把清空纳入同一级撤销，并修掉 `AddRange` 只发 `Changed` 的根因，见 §47。**

## 47. 事件契约与清空撤销（1.33.0）

- **根因**：`Playlist.AddRange` 是批量添加的既有快路径，只调 `OnChanged()`，不调
  `OnContentChanged()`；而「当前歌单有没有改动」与撤销失效都只订阅 `ContentChanged`。
  批量拖入 / 文件夹 / m3u 追加不会把歌单标成「未保存」，替换载入时因此不会给「先保存」的机会。
  1.32.0 只能靠 `Changed` 后比条数兜底。
- **修法**：`AddRange` 非空时改走 `OnContentChanged()`（`ContentChanged` → `Changed` 各一次；
  空输入 / 全部重复不发）；`AddRangeDistinct` 走同一个出口。删掉 `Changed` 条数兜底与
  `ExpectedCount` 字段，撤销失效只留 `ContentChanged` 一道。
- **保持干净**：启动恢复会话、载入歌单替换、新建空歌单清空仍用 `SuppressModified` 包住；
  启动命令行 / 拖入 / m3u 追加 / 光盘 / 历史加入按用户动作标脏。
- **清空撤销**：`PlaylistUndoSnapshot` 增加 `Kind`（Removal / Clear），清空保存全部条目与
  `0..n-1` 索引，复用 `InsertRestored` 的 O(n) 还原；同一个一级槽位。确认框保留。
  撤销清空不选中行、不恢复播放、`CurrentIndex` 保持 -1、不恢复筛选；状态栏与右键菜单区分
  「撤销移除 N 项」/「撤销清空（恢复 N 项）」。
- **测试**：第 10 项事件计数、第 17 项批量添加标脏 + 重开仍干净、第 35 项清空撤销；
  不新增步骤 / 编号（仍 35 / 40）。变异见 [1.33.0计划.md](1.33.0计划.md) §5.5。
- **1.34.0 扩展**：同一套 `PlaylistUndoSnapshot` 扩成最多 8 步的双栈（撤销 + 重做），
  见 §50；1.33.0 的"一级"描述只代表当时状态。

## 48. 歌单库多选整批拖动（1.33.0）

- **缺口**：歌单窗口的 `MultiSelect` 一直用于批量删除 / 批量重命名，但 `OnRowDrag` /
  `OnRowsDragDrop` 都要求 `SelectedItems.Count == 1`，多选时只能一份份拖。
- **Core**：新增 `PlaylistLibrary.MoveMany(names, insertBefore, out moved, out error)`。
  `insertBefore` 用移动前坐标；按列表顺序收集块、删掉、修正插入点、`InsertRange` 回去；
  块内相对顺序不变，非连续选中跨过未选中项；落点在块范围内 / 全选 → no-op；
  任何名字不在库里 → 整批失败；成功只写一次 `歌单顺序.txt`，不碰 m3u8 内容。
- **窗口**：多选允许 `DoDragDrop`；落点换算成 `insertBefore` 后调 `MoveSelectedBlockTo`；
  成功后 `Reload()`、按名字重选移动后的块并滚动到末项。单选仍走 1.3.0 的
  `TargetIndex` + `MoveSelectedTo`（最终下标语义），行为不变。
- **测试**：第 17 项新增四份歌单的非连续块前移 / 后移、全选 no-op、块内 no-op、
  `List()` / 顺序文件 / 窗口显示三处一致、内容不变、名字失效整批失败；
  真实 OLE 拖动仍未合成，覆盖 `MoveSelectedBlockTo` + `MoveMany`。

## 49. 歌单库删除撤销（1.34.0）

- **缺口**：1.33.0 已让播放列表清空 / 移除可撤销，但歌单库删除确认后直接 `File.Delete`；
  歌单窗口与主菜单两个入口都没有安全网。
- **Core**：新增 `DeletedPlaylist`（名字、扩展名、原始字节、最后修改时间）与
  `DeleteCaptured` / `Restore`。删除**先完整读出来再删**；读失败就不删。恢复用
  `SafeFile.WriteAllBytes` 原子写、恢复最后修改时间（尽力而为）、拒绝同名覆盖、清条目数缓存。
  原 `Delete` 变成"捕获后丢弃快照"的薄包装，既有调用不变。
- **窗口**：删除成功后把同批 `DeletedPlaylist` 放进 `Selection`，第一行出现
  「撤销删除（N 个）」；撤销后重载并选中恢复项，删过当前歌单时把 `Selection.CurrentName`
  接回。主窗体从 `Selection` 接手，歌单菜单出现「撤销删除歌单…」；主菜单删除也走同一批。
- **边界（1.34.0 当时）**：一级、只在窗口 / 会话内、不落盘；不覆盖同名；恢复位置由顺序文件 /
  自然顺序决定，不重写 `歌单顺序.txt`。**1.35.0 已扩成落盘回收站，见 §53。**
- **测试**：第 17 项 Core 字节 / 同名冲突、窗口多选整批恢复 / 当前关联、主菜单恢复 /
  当前关联；不新增运行步骤（仍 35 / 40）。

## 50. 播放列表多级撤销 / 重做（1.34.0）

- **状态**：`_playlistUndo` / `_playlistRedo` 两个栈，最多 8 步；快照仍是
  `Kind(Removal|Clear)` + 条目 + 原始索引。`PushPlaylistUndo` 清空重做栈并裁掉最旧；
  撤销把快照移到重做栈，重做再移回来。
- **语义**：只覆盖连续移除 / 清空；撤销移除恢复选中，撤销清空不选中、当前项 -1；
  重做移除先核对索引上仍是同一批对象，重做清空停播 / 清队列 / 清筛选；都不恢复播放、不弹确认。
  任何别的列表内容变化（添加 / 排序 / 载入 / 移动）同时清空两栈。
- **入口**：右键菜单「撤销 / 重做」写明项数与步数；`Ctrl+Z` / `Ctrl+Y` 只在列表焦点上；
  `Ctrl+Y` 进 `ShortcutBinding.Reserved`，不再允许绑给命令。
- **测试**：第 40 项两次移除 → 撤销两次 → 重做两次、添加新文件清空两栈、9 次移除只留 8 步、
  清空 → 撤销 → 重做 → 再撤销；既有移除 / 清空撤销断言保留。
- **边界（1.34.0 当时）**：不落盘、不恢复播放 / 选中（清空）/ 筛选；栈上限使最旧的一步不可撤。
  **1.35.0 已扩成完整编辑历史，见 §54。**

## 51. 手动检查更新（1.34.0）

- **Core**：`UpdateChecker.CheckAsync` 请求固定 GitHub latest API（测试可换本地地址），
  解析 `tag_name` / `html_url`，用统一补成四段的 `Version` 比较；接受 `v` 前缀 / 缺段 /
  预发布后缀。网络失败、403/429、404、坏 JSON、版本读不出来都返回 `UpdateCheckResult`
  而不是抛异常；发布页只接受 `https://github.com/non266/local-player/releases...`，
  否则退回仓库 Releases 首页。
- **界面**：`MainForm.Update.cs` 在帮助菜单插入「检查更新…」，检查中置灰；
  发现新版本询问是否打开发布页；失败 / 已最新用对话框说明。启动不联网、不自动下载 / 安装、
  不新增设置字段。
- **测试**：第 22 项纯版本 / JSON / 信任地址 + 本地假 HTTP 服务的"有新版本 / 同版本 /
  403 限流 / 坏 JSON"四态 + 帮助菜单入口；不访问真 GitHub。

## 52. 全屏播放控件（1.34.0）

- **复用**：`PlaybackControls` 增加 `showStop`（默认 `true`，音频卡片不变）与
  `VisibleButtons`；全屏用 `showStop:false` 得到三个按钮。`ApplyPalette` 可传背景 / 图标色。
- **浮条**：`FullscreenProgressBar` 高度从 56 逻辑像素加到 104，上排三按钮、下排时间 + 滑块；
  按钮绑到命令层（`Previous` / `PlayPause` / `Next`），状态由 `SetTransportState` 推。
  控件 / 按钮接入悬停与点击活动计时，避免被 2.5 秒空闲计时收走；浮条仍
  `WS_EX_NOACTIVATE`，不抢前台、不进任务栏。
- **生命周期**：`FullscreenModule.ShowBar` 首次创建时 `BindCommands` 并推状态；主题变化
  `ApplyPalette` 同步；退出全屏 `DisposeBar` 连控件一起释放。
- **测试**：第 13 项三按钮可见 / 无停止、命令层计数、暂停 / 继续图标、下一首 / 上一首、
  点击不收条、前台不变、退出释放；真实鼠标 / 200% DPI 仍人工验收。

## 53. 歌单回收站（1.35.0）

- **缺口**：1.34.0 的删除撤销把原始字节放在内存里，关掉程序就失效；歌单删除是唯一一个
  “确认后即消失且重启后救不回来”的入口。
- **磁盘**：`数据目录\回收站\歌单\<id>\`，一条记录一个目录，`meta.json` + 原始
  `playlist.m3u8`（或 `.m3u`）。`id` 用 UTC 时间 + 随机后缀；`meta` 记名字、扩展名、
  删除时间、最后修改时间、大小、条目数。
- **删除**：先读原始字节，再在临时目录写 payload / meta，目录改名成最终记录，最后删源文件。
  任一步失败都清理记录并**不删源**；回收站写不进去就拒绝删除。这样不会出现“删了但无法撤销”。
- **恢复**：校验记录路径在回收根内、payload 大小与 meta 一致；名字重新走
  `SavedName` 规则；同名 `.m3u` / `.m3u8` 任一存在即拒绝；`SafeFile.WriteAllBytes` 原子写回，
  最后修改时间尽力恢复，成功后删除回收记录。
- **清理**：`List()` 跳过临时 / 损坏记录；启动时 `Prune(DateTime.UtcNow)` 按
  **30 天 / 100 条**删过期与最旧；窗口可单条永久删除或清空。
- **界面**：`Ui/PlaylistRecycleDialog`（多选、恢复 / 永久删除 / 清空、DPI / 主题）；
  `MainForm.Playlists` 在歌单菜单插入「歌单回收站（N）…」，并在恢复 / 清空后按记录 id
  对账 `_lastLibraryDeletion`。1.34.0 的窗口「撤销删除」与菜单快速撤销保持不变。
- **边界**：不覆盖同名；从回收站恢复不自动接当前歌单；回收站不参与歌单库列表；
  卸载不删数据目录，因此回收站随数据保留。

## 54. 播放列表完整编辑历史（1.35.0）

- **缺口**：1.34.0 的撤销只覆盖移除 / 清空；添加、移动、排序都会把历史清掉，
  用户误排序或误拖之后没有安全网。
- **Core**：`PlaylistEditHistory` 双栈最多 8 步；`PlaylistEditState` 保存条目引用序列、
  当前项、选中项引用、播放路径、排序字段 / 方向；`Playlist.ReplaceAll` 一次 O(n) 换回整表，
  保留条目对象（时长 / 错误 / 队列标记 / 加入顺序都不复制）。
- **记录**：移除 / 清空 / 移动 / 排序用 `BeginPlaylistEdit` / `EndPlaylistEdit` 事务，
  一次用户动作只记一步；添加在 `ContentChanged` 里按条数增长自动记 `Add`（异步文件夹扫描
  分批到货时可能分成几步）。同条数、非事务的内部变化（DVD 换 MRL）清空两栈。
- **应用**：引擎仍在播且目标表含该路径 → 当前索引跟到该路径；否则停播并置 -1；
  不重新起播。选中按对象引用恢复；清空撤销不选中；排序只恢复字段 / 菜单 / 设置，不重排。
- **边界**：历史只在内存、不跨重启；载入 / 替换 / 启动恢复 / 新歌单切空会重置历史；
  `Ctrl+Z` / `Ctrl+Y` 只在列表焦点上；`Ctrl+Y` 仍在保留键表。
- **测试**：第 40 项移除 / 清空回归，添加 / 移动 / 排序撤销 / 重做，排序菜单与方向恢复，
  9 次操作只留 8 步，添加是单独一步而不是清空历史；不新增运行步骤（仍 35 / 40）。

## 55. 在线歌词 / 封面候选手选（1.36.0）

- **缺口**：自动获取只挑“最像的一条”；同名翻唱、Live、不同版本一起返回时经常挑错，
  用户只能「重新获取」，但重新获取还是同一套打分。
- **API**：`LrcApi.SearchCandidatesAsync` 返回 `/api/v1/lyrics/advance` 的候选列表；
  `LrcApi.ScoreHit` 公开现有打分；`LrcApi.ParseHitLyrics` 把选中候选变成 `LyricsDocument`
  （来源写“手动选择”）；`LrcApi.DownloadCoverAsync` 只下载指定 `cover` 地址，仍只把
  鉴权头发给用户配置的服务。
- **服务**：`OnlineLyricsService.SearchCandidatesAsync` 只负责取消上一轮、开 CTS、调用
  `LrcApi`；不挑、不写缓存、不碰界面。
- **界面**：`Ui/OnlineCandidateDialog` 列出标题 / 歌手 / 时间轴 / 封面 / 推荐，预览前 40 行；
  两个复选框（歌词、封面）按“有没有”和“当前有没有封面”决定默认值；最多列 100 条。
  `MainForm.OnlineLyrics` 排序、开窗口、应用选中项；封面下载失败不回滚歌词。
- **缓存**：沿用 `OnlineCache` 的现有 JSON 格式与 128 MB 上限，不升版本、不迁移；
  手选结果写入后，同一首再次打开直接从缓存取。1.38.0 起手选歌词带 `manual` 标记，
  加载时压过本地 `.lrc` / 内嵌歌词（见 §57）；自动在线结果仍不压本地。
- **测试**：并入第 16 项（仍 35 / 40）：候选搜索 / 排序、选中哪条应用哪条、预览与默认勾选、
  缓存写入与再次取回、封面失败保留歌词、取消与空候选。新增 2 个冒烟分部文件。

## 56. 播放列表会话保护（1.37.0）

- **缺口**：关闭只写 `settings.json` 的 `LastPlaylist`，不询问未保存改动；默认又不恢复会话，
  所以「改了命名歌单 → 直接关窗」既不更新歌单文件，也不让用户再确认一次。
- **数据**：`Core/SessionSnapshot` 只描述列表（路径顺序、当前项、排序、歌单名 / 未保存标记），
  不碰播放位置；`Core/SessionSnapshotStore` 用 `SafeFile` 原子写两个文件：
  `session-last.json`（正常退出）与 `session-draft.json`（运行中滚动草稿）。
  版本 / 条数 / 大小都有上限，坏文件按没有处理，不抛到界面。
- **关闭**：`PlaylistLibraryController.ConfirmClose` 只对「命名歌单 + Modified + 非空」发问；
  Save 走现有 `SaveCurrentListToPlaylist`，失败就不关；Discard 不写歌单；Cancel 不关。
  退全屏放在询问之后，取消关闭不会先把全屏退掉。系统关机 / 注销 / 任务管理器不询问。
- **草稿**：`MainForm.SessionRecovery` 在 `OnShown` 的恢复判定**之后**才订阅列表事件，
  1.5 秒合并一次，抓快照交给 `Core/SessionDraftWriter` 的后台单写者；
  关闭时 `StopAndFlush` 同步写最终草稿，正常关闭**不删草稿**。只 Dispose 没 Close 时删草稿，
  避免测试 / 宿主留下假会话。
- **恢复**：下次启动先比较草稿与 `session-last`、当前列表；一致就静默删除草稿，只有不一致才问。
  Yes 应用快照（不自动播放），No 丢弃。歌单名还在但磁盘内容不同时标「未保存」，
  用 `PlaylistLibrary.MatchesSavedContent` 比较，不静默覆盖。
- **菜单**：`文件 → 播放列表 → 载入上次退出时的列表` 读 `session-last`，与自动恢复开关无关；
  载入前复用替换询问，载入后恢复列表 / 当前项 / 排序，不恢复播放、队列、筛选与撤销栈。
- **测试**：并入第 17 项（仍 35 / 40）：快照 JSON / 上限 / 坏文件、关闭三分支、
  保存失败不关、正常关闭不弹恢复、草稿恢复 Yes / No、上次列表菜单与磁盘内容不同标未保存、
  只 Dispose 清草稿。新增 3 个冒烟分部文件。

## 57. 歌单历史与手选歌词锁定（1.38.0）

- **A 的缺口**：覆盖保存只走 `PlaylistFile.Save` 的原子写，磁盘上的旧内容被直接换掉；
  歌单回收站只管“删除”，管不到“保存了一个错的内容”。所以这是最后一个“一次误点就没”的入口。
- **留版**：`Core/PlaylistVersionStore` 在 `PlaylistLibrary.Save` / `Import(overwrite:true)`
  真正写盘之前，把原文件的**原始字节**放进 `数据目录\播放列表历史\<歌单名>\version-<guid>.snapshot`。
  用 `.snapshot` 而不是 `.m3u8`：历史目录不能被歌单库列出来，也不能按历史目录解析相对路径。
  文件创建时间 = 留版时间（20 版 / 90 天清理），最后写入时间 = 原歌单的内容时间（界面显示）。
- **失败即中止**：留版抛错就阻止写盘。这是有意的取舍——宁可这次保存失败，也不能出现
  “旧内容没留、新内容写坏/写错”的组合；调用方把错误写进状态栏，原文件保持不动。
- **恢复**：先给当前磁盘版留一档，再 `SafeFile.WriteAllBytes` 写回选中版本；所以恢复本身可回退。
  坏版本（空 / 没有 `#EXTM3U`）拒绝；当前歌单有未保存改动时确认框额外说明会被丢弃。
  当前歌单恢复后走 `LoadPlaylistFromLibrary(..., replace:true)` 重新载入，会停止播放。
- **名字谱系**：改名时 `PlaylistVersionStore.Rename` 搬目录（失败只记日志，不阻止改名）；
  删除后同名新建在首次 `Save` 时 `Reset` 旧历史；从回收站恢复不经过 `Save`，历史保留。
- **界面**：`MainForm.PlaylistHistory` 在「覆盖保存」下插入「歌单历史（N 版）…」，
  `Ui/PlaylistHistoryDialog` 只做列表 / 恢复选择 / 删除；恢复确认与重载在主窗体。
- **B 的数据**：`OnlineCache` 的歌词 JSON 增加可选 `manual`，`v` 仍是 1，旧条目默认 false。
  `OnlineLyricsService` 在内存里另记 `_manualLyrics`；`StoreLyrics(..., manual:true)` 只由手选调用，
  自动获取仍写 false。`TryGetManualLyrics` 同时覆盖内存与磁盘。
- **B 的优先级**：`MainForm.ApplyMetadata` 在非 pending 阶段先查手选缓存；命中就覆盖
  `_track.Apply` 得到的本地歌词，并把这个结果传给 `QueueOnlineLookup`（因此不再联网）。
  `MainForm.UseLocalLyrics` 清歌词缓存与标记、重读本地、`allowOnlineLookup:false`，封面不动。
- **测试**：并入第 16 / 17 项（仍 35 / 40）：历史原始字节 / 20 版 90 天 / 恢复前留档 /
  历史写不进去拒绝覆盖 / 改名与同名重置；`manual` 往返 / 旧 JSON 兼容 / 自动缓存不标手选 /
  手选压过本地 / 改回本地。新增 2 个冒烟分部文件。

## 58. 手选封面锁定与歌单库视图（1.39.0）

- **手选封面的缺口**：1.38 只给歌词加了 `manual`；封面仍只在 `!tags.HasCoverArt` 时才用缓存，
  所以用户手选封面后，下次加载只要本地有内嵌 / 外挂封面就又被压回去。
- **缓存**：复用 `OnlineCache.CacheEntry.Manual`，封面 JSON 增加可选 `manual`，`v` 仍为 1。
  `TryReadCover` 多一个 `out bool manual`；`WriteCover(..., bool manual)`；新增 `ClearCoverEntry`。
  `OnlineLyricsService` 增加 `_manualCovers` 与 `TryGetManualCover` / `HasManualCover` /
  `ClearCoverEntry`；内存缓存满时连标记一起清，避免“有标记没图”。
- **优先级**：`MainForm.ApplyMetadata` 在非 pending 阶段先查手选封面，命中就把 `data` / `mime`
  写进本次 `tags`（`_track.Apply` 存的是同一个对象），再走手选歌词。系统媒体控件、侧栏、
  音频卡片、迷你卡片都读这份 effective tags；文件浏览器缩略图仍走本地封面，不受影响。
  手选封面存在时 `tags.HasCoverArt` 为真，`QueueOnlineLookup` 不再为封面联网。
- **改回**：`MainForm.UseLocalCover` 清封面缓存与标记，`TagReader.Read` 重读本地标签，
  `ApplyMetadata(..., allowOnlineLookup:false)`；只动封面，歌词与手选歌词标记不变。
- **歌单库视图**：`Core/PlaylistLibraryView` 是纯过滤 / 排序（不碰磁盘、不碰控件），
  `Filter` 空格多关键字取与、不区分大小写；`Sort` 覆盖自定义 / 名称双向 / 曲目数 /
  最后修改 / 最近使用 / 大小，未知曲目数永远最后，同值按自然名称稳定。
  `Ui/PlaylistLibraryDialog` 只负责下拉、搜索框、行与选中；搜索 / 排序时 `CanReorder == false`。
- **最近使用**：`Core/PlaylistUsage` 写 `数据目录\歌单库最近使用.json`（`v` / `sort` /
  `lastUsedUtc`，最多 500 条，原子写，坏文件按空记录）。`PlaylistLibrary` 在成功
  `Load` / `Save` / `Rename` / `Delete` 时维护它；它不参与设置方案、不是设置字段。
  排序方式随文件保留，搜索词只在窗口内。
- **测试**：并入第 16 / 17 项（仍 35 / 40）：封面 `manual` 往返 / 旧 JSON 兼容 / 手选压过内嵌 /
  改回本地且不碰歌词 / 手选存在时不联网；过滤与自然排序 / 未知曲目数最后 / 大小与修改时间 /
  最近使用回退 / 500 条上限 / 坏文件；窗口搜索、排序、拖动守卫、目标揭示与跨窗口排序保留。
  新增 2 个冒烟分部文件。

## 59. 歌单库分组与标签（1.40.0）

- **缺口**：1.39 给了搜索 / 排序 / 最近使用，但没有“把歌单归到一起”的办法；
  歌单一多只能靠名字搜索。
- **存储**：新增 `Core/PlaylistOrganizer`，文件 `数据目录\歌单库整理.json`（`v` / `entries`，
  每项 `folder` + `tags`）。UTF-8、原子写、名字不区分大小写；坏文件 / 未知版本按空记录处理。
  不是设置字段，不参与设置方案。
- **模型**：`SavedPlaylist` 增加 `Folder` / `Tags` / `TagsText`；`PlaylistLibrary.List` 与
  `Save` 填入；`PlaylistLibraryView.Filter` / `Apply` 增加 `folder` / `tag` 参数，
  搜索词匹配歌单名 / 分组路径 / 标签，分组过滤包含后代；新增 `FolderCounts` / `CountUnfiled`。
- **窗口**：`Ui/PlaylistLibraryDialog` 920 宽；左侧分组树（全部 / 未分组 / 分组，父计数含后代）、
  标签下拉、第五列「标签」、「整理…」按钮。搜索、分组、标签、排序任一非默认时禁止拖动；
  新建 / 导入 / 改名 / 撤销删除 / 整理的目标被藏起来时 `ResetView` 一次清掉全部视图条件。
- **整理**：`Ui/PlaylistOrganizeDialog` 单选默认勾两项并预填；多选默认不勾，只改勾选项。
  `PlaylistOrganizer.UpdateMany` 先组新表再原子写，失败不改内存；分组 / 标签改动不把
  当前播放列表标成「未保存」。
- **生命周期**：`PlaylistLibrary.Rename` 搬元数据；`PlaylistRecycleBin.Capture` 把分组 / 标签
  写进 `meta.json` 并清掉库里的记录；`Restore` 写回；旧记录缺字段按空处理。
- **测试**：并入第 17 项（仍 35 / 40）：归一化 / 上限 / 保留名 / 坏文件 / 批量非法不部分生效、
  写读往返、List 填字段、改名 / 删除 / 恢复、整理窗口、分组树计数、组合过滤、标签列、
  拖动守卫、目标揭示。新增 `Program.PlaylistLibrary.Organizer` 一个冒烟分部文件。

## 60. 在线歌词手动搜索（1.40.0）

- **缺口**：1.36 的候选搜索只能用当前文件标签；标签写错时（曲名是文件名、歌手为空）
  连候选都搜不出来，用户没有地方改查询。
- **查询模型**：`Core/OnlineSearchQuery`：曲名 / 专辑 / 歌手去空格，
  至少一项非空，每项最多 200 字符，拒绝控制字符；`FromTags` 用标签、曲名回退文件名 stem。
  查询只用于本次请求，不写缓存 / 设置 / 历史。
- **窗口**：`Ui/OnlineSearchDialog` 三个输入框，预填标签，窗口本身不发请求；
  取消返回 `null`。
- **主窗体**：`MainForm.OnlineLyrics` 新菜单项 `按歌名 / 歌手搜索…`；与「从候选里手选…」
  共用 `RunOnlineCandidateSearchAsync`（搜索 → 排名 → 候选窗口 → 应用）；
  手动查询只改 `OnlineLookupRequest` 的 `Title` / `Album` / `Artist`，候选排序用新值，
  应用仍走 `ApplyOnlineCandidateAsync`（`manual:true`）。切歌 / 取消 / 无地址 / 视频 /
  空列表都不写缓存；只对当前本地音频开放。
- **测试**：并入第 16 项（仍 35 / 40）：查询校验 / 窗口预填与取消 / 菜单入口 /
  假服务器收到的查询参数 / 手选缓存 / 视频与空列表禁用 / 没地址拒绝。
  新增 `Program.OnlineLyrics.ManualSearch` 一个冒烟分部文件。

## 61. Meting 在线音乐（1.41.0）

- **缺口**：程序能播网络串流，但用户手里只有"平台 + 单曲 / 歌单 ID"，没有可播放地址；
  把 Meting 的 `type=url` 地址手动粘进「打开网络串流」只能用一次，且列表里显示整条 URL。
- **数据源**：`Core/Meting`（纯逻辑）+ `Core/Meting.Http`（网络）。接口是
  `?server=netease|tencent&type=song|playlist&id=...`；成功返回 `name` / `artist` / `url` 数组。
  真实服务有两个坑：错误也返回 **HTTP 200 + {"error":...}**，而 JSON 的 Content-Type 经常是
  `text/html`，所以解析只看正文、不看 Content-Type，且先检查 `error`。
- **安全 / 上限**：只接受 http(s) 地址；拒绝账号口令、query / fragment；ID 只允许
  ASCII 字母数字 / `-` / `_`；响应 4 MiB、最多 2000 条、标题 200 字符；触顶明确说明。
  `url` 保存 Meting 的 `type=url` 代理，不解析成会过期的平台 CDN 直链。
- **窗口**：`Ui/MetingDialog` 只收集并校验地址 / 平台 / 类型 / ID，窗口本身零联网；
  服务地址默认空，测试地址由按钮填入。主窗体 `MainForm.Meting` 异步请求，成功后整批
  `AddRangeDistinct`，不自动播放；重复 / 空链接 / 超上限都在状态栏报数。
- **标题**：`PlaylistItem` 增加可选 `Title` / `Artist`，`DisplayName` 优先显示组合标题；
  `PlaylistFile` 解析 `#EXTINF` 标题，歌单库 / 另存 m3u 重新载入时只对网络流 / 光盘恢复标题，
  本地文件仍按文件名。网络流播放时用条目标题 / 歌手填 `MediaTags`，侧栏与系统媒体控件随之显示。
- **设置**：新增 `MetingBaseUrl`（默认空、明文、归「歌词与桌面歌词」组），设置从 97 → 98 项；
  不新增数据文件、缓存或会话快照字段。
- **测试**：第 36 个运行步骤 / 第 41 项检查「Meting 在线音乐」；新增
  `FakeMetingServer`（JSON 用 text/html、错误 200、坏 JSON / HTML / 500）与
  `Program.Meting`（地址 / ID / 解析 / 窗口 / 主窗体 / m3u 往返 / 真实接口 GATED）。
  真实接口用 `播放器_TEST_METING=1` 或地址打开，默认跳过。变异覆盖：去掉 server、接受
  非 http 链接、忽略 error 对象、不清洗换行、空链接不跳过、重复不去重、m3u 丢标题、打开窗口就联网。

## 62. Meting 在线音乐（1.42.0）：分享链接 / 预览勾选 / 封面歌词

- **缺口**：1.41.0 只收纯 ID、获取后整批加入，播放时只有标题 / 歌手；用户拿着分享链接要自己拆 ID，
  544 条歌单也不能只挑几首。1.41.0 明写“不解析分享链接 / 不取封面歌词”，这是有意的后续补齐。
- **分享链接**：`Core/Meting.Reference` 只在本机解析，零联网。接受网易云 `song` / `playlist`
  （含 `#/song?id=`、`y.music.163.com/m/...`）与 QQ `songDetail` / `playlist` / 旧版 `.html` /
  `playsong.html?songmid=`；链接里的平台 / 类型优先于窗口选择。短链、相册 / 歌手 / 搜索链接
  明确拒绝；不猜、不跟随重定向。窗口只做识别与校验，确认后才由主窗体请求。
- **预览**：`Ui/MetingResultDialog` 列出返回的全部条目，复选框默认只勾当前列表没有的；
  支持全选 / 全不选 / 只选可加入；取消返回 `null`，列表一个字节不改。主窗体只把选中的
  `MetingTrack` 变成 `PlaylistItem`，仍走 `AddRangeDistinct` 去重与一次内容事件，不自动播放。
- **封面 / 歌词**：`Core/Meting.Media` 从 `type=url` 推导 `type=lrc` / `type=pic`；
  `Core/Meting.Media.Http` 复用 15 秒超时，歌词 1 MiB、封面 4 MiB。真实服务实测：
  `type=pic&id=歌曲ID` 会 302 到一个 404 的 CDN 地址，真正的封面 ID 在 `type=song` 返回的
  `pic` 字段里；所以结果里的 `lrc` / `pic` 先随 `MetingTrack` → `PlaylistItem` 带进内存，
  重载 / 缺字段时再按 `type=song` 的 `pic` 兜底。封面固定 90×90（`param` / `size` 无效）。
- **数据**：结果写现有 `OnlineLyricsService` / `online-cache`，不新增设置、不改 m3u / 会话快照 /
  缓存版本。`Core/LookupKey` 让 URL 缓存键保留 path / query 大小写（QQ songmid 不能大写），
  本地路径仍不区分大小写。Meting 条目的封面 / 歌词跟「自动获取」总开关走；关掉后仍可手动取，
  且不需要 LrcAPI 地址。普通网络流、视频、本地文件不走这条；`从候选里手选` / `按歌名搜索`
  仍只属于 LrcAPI，Meting 条目上不可用。
- **并发**：`MainForm.MetingMedia` 有独立 CTS + generation；切歌 / 关窗 / 清缓存 / 新查询取消旧请求，
  迟到的歌词 / 封面按路径与 generation 丢弃。缓存命中不在 `ApplyMetadata` 的调用栈里重入，
  挪到下一个 UI 回合；另外 `InfoView.SetRows` 加了重入保护，避免 `Items.Clear()` 期间再被
  另一份结果重入（真实踩到过 `ArgumentOutOfRangeException`）。
- **测试**：仍是第 36 个运行步骤 / 第 41 项检查，但第 41 项扩成链接（12 种形状 + 坏例）、
  预览（默认勾选 / 全选 / 全不选 / 544 条 / 取消）、媒体（纯逻辑 / 假服务器 lrc·pic 坏面 /
  封面 404 兜底 / 主窗体自动取 / 二次加载零请求 / 切歌取消 / 清缓存重取）、真实接口 GATED
  （单曲 `Will - 梶浦由記`、歌单 544 项、歌词 2 行、封面 15,984 字节）。
  设置仍 7 / 98；新增 3 个冒烟分部文件（116 → 119）。

### 1.42.1：标题与结果窗口底栏（2026-12-12）

- **标题**：`MainForm.Shell.BuildWindowTitle` 对网络流按 `Playlist.IndexOfPath` 找条目，
  仅当 `Title` 非空时用 `PlaylistItem.DisplayName`，否则保留完整 URL。没有把
  `DisplayName` 无条件套到所有网络流上：无标题 URL 的 `DisplayName` 会按扩展名截断 query。
- **底栏**：`Ui/MetingResultDialog` 不再用固定 96 宽 / 30 高，按 `TextRenderer.MeasureText`
  量按钮，按 `_selection.PreferredSize.Height` 给计数行让位；`OnResize` 在可缩放窗口里重排，
  `_layingOut` 防止布局里设 `ClientSize` 递归。
- **测试**：仍是第 41 项，新增标题四态、底栏几何 / 拉大 / 544 条断言。

### 1.43.0：短链 / 会话 v2 / `http://ip/api?`（2026-12-12）

- **短链**：`Core/Meting.ShortLink` 只跟随真实重定向（最多 5 跳 / 10 秒），目标主机只允许
  `163cn.tv` / `*.music.163.com` / `*.y.qq.com`；`MetingDialog` 只在按「获取」时展开，
  打开 / 粘贴不联网。`Meting.Reference` 补 QQ `taoge` 歌单与专辑明确拒绝。
- **基地址**：`Meting.LooksLikeBaseUrl` 只放开末尾一个空 `?`；`BuildUrl` 对
  `http://ip/api?` 直接接 `server=…`，没有 `?` 时仍拼 `/?…`。非空 query / fragment /
  账号口令继续拒绝。
- **会话 v2**：`SessionSnapshot` 增加稀疏 `ItemMetadata`（索引 / 标题 / 歌手），
  `SessionSnapshotStore` 写 v2、读 v1 / v2；`MainForm.SessionRecovery` 重建
  `PlaylistItem` 时带标题 / 歌手。元数据只用于显示，路径仍是身份；m3u / `online-cache`
  格式不变。
- **测试**：仍是第 36 个运行步骤 / 第 41 项检查；第 41 项扩短链 / 基地址，第 13 项扩
  会话 v2 / v1 兼容 / 主窗体标题。短链自动测试用假 handler，不依赖会过期的真实链接。

## 63. Meting 固定查询参数与播放列表整理（1.44.0）

### 63.1 Meting 固定查询参数

- **服务地址**：`Meting.NormalizeBaseUrl` 只补开头的 http(s) 协议、只裁 `?` 之前的路径斜杠；
  `Meting.LooksLikeBaseUrl` 允许自己的非空查询，但拒绝 `server` / `type` / `id`（键解码后
  大小写不敏感）、空键 / 空段、fragment、账号口令。`Meting.Query` 严格校验固定查询，
  媒体侧另有一份宽容解析（保留服务端回传里能认出的参数，不因为一个空 `&` 就拒绝推导）。
- **组装**：`BuildUrl` 对无查询仍拼 `/?…`、空 `?` 直接接、有固定查询用 `&` 接在后续；
  `BuildMediaUrl` 只替换 `server` / `type` / `id`，其余参数原样保序；`type=song` 封面兜底
  走 `BuildMediaVariantUrl` + `Meting.Http.FetchUrlAsync`，不再只取路径重拼。
- **失败文本**：`MetingFetchResult.Fail` / `MetingMediaResult.Fail` 统一去掉文本里 http(s)
  地址的 query / fragment，状态栏与日志里不出现 `?token=…`；请求本身不带脱敏。
- **边界**：固定查询按普通设置明文保存在 `MetingBaseUrl`（也出现在设置方案导出），不做 DPAPI；
  不做地址里的账号口令 / fragment / 重复保留参数。

### 63.2 丢失媒体重新定位

- **Core**：`PlaylistRelocation.FindMissing` 跳过网络位置 / 流 / 光盘，只对本地路径探测；
  `ScanFolder` 复用 `MediaScanner.LocalBounded`（32 层 / 20 万媒体文件 / 不跟联接）；
  `Match` 按完整文件名、不区分大小写，唯一才可应用。取消 / 截断时 `Complete` 为假。
- **窗口**：`Ui/RelocateMediaDialog` 在后台做缺失检查与文件夹扫描，结果一律用 `BeginInvoke`
  回界面（`OnUi`）——冒烟宿主没有真正的 `Application.Run`，不能假设 `SynchronizationContext`
  一直存在；窗口关闭取消 CTS，代次不符的结果丢弃。唯一匹配默认勾选、同名多份 / 未找到不可勾，
  扫描不完整不应用。
- **应用**：`MainForm.Relocation` 先重新核对索引 / 旧路径 / 新路径 / 正在播放的旧路径，
  再经 `Playlist.ReplacePaths` 一次内容事件换条目（保留位置 / `AddedOrder` / 标题 / 歌手，
  清时长 / 错误）；下一首队列用 `PlaybackCoordinator.ReplaceQueuedPaths` 跟随，
  `DurationScanner` 重扫新路径。新增 `PlaylistEditKind.Relocation` 作为一步撤销 / 重做；
  队列不在历史里，撤销不还原它。

### 63.3 一键移除重复项

- `PlaylistDuplicates.FindDuplicates` 的身份改用 `LookupKey.Normalize` + `Ordinal`：
  本地路径不分大小写，URL 的 path / query 区分大小写；「找出重复项」同样适用。
- 右键「移除重复项（保留第一项）」一次 `RemoveMany`（同一步 `Removal` 历史），筛选时拒绝；
  当前项在被删重复项中时改指向保留项且不调用引擎停止，正在播放的那首继续。

### 63.4 测试

- 新增第 37 个运行步骤 / 第 42 项检查「播放列表整理」；第 41 项扩固定查询 / 媒体 / 兜底 / 脱敏。
- 设置仍 **7 组 / 98 项**，未改 m3u / 会话快照 / `online-cache` 格式。
- 2026-12-14 全量 `release-check` **364 秒全绿**（冒烟 **355.810 秒**，37 / 42）；
  **19 条变异全红**。

## 64. 重新定位二期（1.45.0）

### 64.1 搜索范围与预算

- 新增 `Core/RelocationScope`：一次窗口会话里维护按加入顺序的本地根目录与已纳入文件。
  根路径用完整路径、去尾分隔符、不区分大小写，并按分隔符边界比较（`Music` 与 `Music2` 不重叠）；
  只做词法判断，不解析联接 / 符号链接。重复、子目录、包含已有目录、网络 / 非本地、缺失、
  空媒体目录和预算用尽都拒绝；默认合计上限仍是 **200,000** 个媒体文件（测试可注入更小上限）。
- 新根只扫描自己，使用 `MediaScanner` 的 32 层、不跟重解析点，`MaxFiles` 取
  `RelocationScope.RemainingFiles`；扫描完整且确有媒体文件才提交，随后对合并后的文件重算匹配。
  取消、截断、异常、空目录和校验失败都不提交，旧范围、旧候选与人工选择保持不变。
  搜索范围不落盘、不进设置，关闭窗口即丢。

### 64.2 同名候选与人工选择

- `RelocationCandidate` 现在带回全部 `Matches`；`Kind` 仍是 `Unique / Ambiguous / NotFound`。
  `Unique` 自动有 `NewPath`；`Ambiguous` 的 `NewPath` 默认为空，`WithChoice` 只接受
  `Matches` 中的一条（不区分大小写），不会自动挑第一项，也不改原对象。
  `CanApply` 只看是否有实际 `NewPath`，因此手工选择的同名候选沿用原有应用路径。
- 新增 `Ui/RelocationChoiceDialog`：列完整路径 / 大小 / 修改时间，按路径排序、无默认选中；
  详情在后台读（读失败显示 `—`，仍可选），最终存在性仍由应用前核对。窗口不按大小 / 时间做匹配。

### 64.3 窗口状态与应用

- `Ui/RelocateMediaDialog` 可连续添加互不重叠的本地目录；按钮为「添加文件夹并查找…」/
  「取消查找」、「清除范围」、「选择找到的文件…」。范围行省略显示根路径并提供完整工具提示；
  扫描中禁用应用 / 选择 / 清除，取消或失败不改既有结果。所有后台回调仍用控件句柄 `BeginInvoke`，
  代次不符的结果丢弃。
- 增加根后重算时：人工选择若仍在匹配中则保留路径与勾选；旧自动唯一仍唯一则保留勾选；
  唯一变同名多份时自动选择与勾选失效、必须重选；新出现的唯一默认勾选；未选同名多份不能勾。
  人工选择后自动勾选。`清除范围` 清空根、文件、候选、勾选与人工选择，保留缺失项列表，回到「尚未查找」。
- `MainForm.Relocation` 的提交仍先核对索引 / 旧路径 / 新路径 / 正在播放的旧路径，再一次性
  `ReplacePaths`；人工选择的 `Ambiguous` 也走这里。标题 / 歌手 / 顺序 / 步撤销 / 下一首队列跟随
  和「不迁移历史、续播、手选缓存、缩略图缓存」都不变。

### 64.4 测试

- 第 42 项扩充：搜索范围与预算、截断扫描、同名候选 / 人工选择、独立候选窗口、
  多目录窗口（唯一变多份、失败保留、人工选择保留、清除范围）、第二根截断 / 异常，
  以及主窗体接受人工选择。新增 `Program.PlaylistCleanup.Scope` 与
  `Program.PlaylistCleanup.MultiRoot` 两个测试分部；仍是 **37 / 42**。
- 设置仍 **7 组 / 98 项**；未改 m3u / 会话快照 / `online-cache` 格式，也未打包 / 建 tag / 建 Release。
- 2026-12-15 全量 `release-check` **369 秒全绿**（冒烟 **360.657 秒**，37 / 42；播放列表整理单步
  **8.258 秒**）；Debug / Release **0 警告 0 错误**，`docs-check` 绿。
- **12 条有效变异全部变红**：范围前缀误判 / 剩余预算 0 放行 / 只保留新根文件 / 同名自动取第一项 /
  唯一变多份保留旧勾选 / 重算忽略人工选择 / 未选同名可勾 / `CanApply` 只认 Unique /
  清除范围不清根 / 失败清掉旧结果 / 候选窗口无选择也可用 / 主窗体只接受 Unique。

## 65. 倍速快捷键与全屏倍速显示（1.46.0）

### 65.1 命令与倍速档位

- 新增 `Core/PlaybackRate`：六个有序档位（0.5 / 0.75 / 1.0 / 1.25 / 1.5 / 2.0）、正常值 1.0、
  带 **0.01 容差**的 `TryFaster` / `TrySlower`。只取严格相邻的一档，不环绕、不跨档；
  当前值不在六档内时不自动归整，按它上 / 下的第一档走；没有下一档时返回假并保留当前值。
- `PlayerCommandId` 增加 `RateUp` / `RateDown` / `RateReset`，默认键分别是
  `Ctrl+↑` / `Ctrl+↓` / `Ctrl+0`，归「播放控制」，可用性恒真（与六个预设菜单项一样，
  没媒体也能先设好）。命令目录从 33 条 / 34 个键变成 **36 条 / 37 个键**。
- 六个单选档位**仍是设置**，不搬进命令目录；只有有快捷键的三个动作进来。
  `MainForm.PlaybackRate` 负责把三个动作插到「播放速度」菜单顶部、在动作后放分隔线，
  并用 `PlaybackRate.Presets` 这一份表统一六个预设菜单项的点击与勾选。`SetRate` 仍是引擎 /
  设置 / 状态栏 / 菜单勾选的唯一写入口，`ResetRate` 走它；加减档由 `StepRate` 查表，
  到边界只写状态说明与点亮全屏浮条，不写引擎。旧的六行菜单接线从 `WireEvents` 移走，
  动作菜单项由 `BindCommand` 接入命令层，改键后菜单键串与 F1 随目录更新。
- 不新增设置字段，`ShortcutOverrides` 格式和已有条目都不变；三个新默认键只属于新命令。
  若旧配置曾用手改键把同名键给别的命令，打开快捷键设置仍按现有撞车校验提示，本轮不自动迁移。

### 65.2 全屏浮条

- `IWindowSurfaceHost` 增加只读 `PlaybackRate`（主窗体返回 `_engine.Rate`），让全屏模块
  仍不需要拿引擎，只从宿主读当前值。
- `FullscreenProgressBar` 第一行右侧增加只读倍速标签，文字为 `倍速 X×`（`0.##` 规则）；
  按文字量宽重排，字号跟随现有 DPI 缩放，颜色跟随 `ThemePalette.TransportFore`，加入悬停追踪。
  它不参与焦点、不拦鼠标、不提供点击 / 滚轮动作，也不增加浮条高度。
- `FullscreenModule.ShowBar` 每次创建 / 显示浮条时用宿主当前倍速刷新标签；
  新增 `ShowRateFeedback(rate)`，只在全屏且有媒体时 `ShowBar` 再写入传入的速度。
  `WindowSurfaceController` 暴露同名薄委托；倍速命令成功后、以及到边界没改成功时都调用它。
  因此刚被空闲计时收起的浮条会因改速重新出现，空闲规则仍是原来的 2.5 秒，没有新定时器。
- 边界原因仍只有窗口状态栏那一句（全屏不可见）；浮条只保证显示当前倍速并亮起。

### 65.3 测试

- 新增 `Program.PlaybackRate`（规则 / 目录 / 主窗体的快捷键与菜单 / 自定义键）与
  `Program.PlaybackRate.Fullscreen`（96 / 120 DPI 版式与主题、全屏里的读数 / 自动点亮 / 边界）。
  分别挂在现有第 22 / 36 / 13 项里，**仍是 37 个运行步骤 / 42 项检查**。
- 未新增设置字段，设置仍 **7 组 / 98 项**；未改 m3u / 会话快照 / `online-cache` /
  安装器 / 依赖。
- 全量验收与变异结果见 1.46.0 计划与 CHANGELOG；本节的数字由 `docs-check` 现读。

## 66. 下一首队列管理与筛选内重排（1.47.0）

### 66.1 下一首队列窗口

- **缺口**：`PlaybackQueue` 从 1.3.0 起只有入队 / 出队 / 按路径移除 / 清空；界面只露
  `▶` 和菜单里的条数，无法看实际顺序，也不能只删一条或调整下一条。
- **模型**：`PlaybackQueue.IndexOf(path)` 与 `Contains` / `Remove` 同为不区分大小写；
  `Move(fromIndex, toIndex)` 的 `toIndex` 是**移出后的最终下标**，越界 / 相同 / 无效返回假且不改。
  容量 20、去重、`Dequeue`、`Remove`、`ReplacePath`、`Clear`、`Paths` 都不变；仍不落盘。
- **窗口**：新增 `Ui/PlaybackQueueDialog`，它是被动渲染器：收只读 `PlaybackQueueRow`
  （序号 / 标题 / 位置 / 路径键）与移除、移动、清空回调，不直接拿 `PlaybackQueue` /
  引擎 / 磁盘 / 网络。按真实队序显示，单条选择；上移 / 下移 / 移除 / 清空 / 关闭的启用状态
  由当前行和选中路径决定。网络流只显示 `RecentStreams.Describe` 式脱敏短标签；有列表标题的
  条目优先 `DisplayName`；不读标签、不联网、不存设置 / 几何、不用计时器。
- **接线**：`播放` 菜单与列表右键各有「查看下一首队列…」，空队列也能打开看空状态。
  `MainForm.Queue.RefreshQueueViews` 统一做 `MarkQueuedItems` + `RefreshQueueMenu` +
  刷新仍打开的窗口；协调器 `QueueChanged` 与主窗体自己的入队 / 清空 / 窗口操作都走它。
  窗口只把选中**路径**和方向交回去；`RemoveQueueEntry` / `MoveQueueEntry` 在操作当下重新
  `IndexOf` / 核边界，找不到就忽略并刷新。`RefreshRows` 按路径保留选择；路径被消费、清空
  或重新定位换掉时清选择。移除自己的选中项时优先选原位置的下一条，没有选上一条。
- **测试**：仍并入第 6 项。`Program.PlaybackQueueDialog` 覆盖 `IndexOf` / `Move` 边界、
  窗口顺序 / 标题 / 计数 / 按钮启用矩阵、上移下移、移除选择、外部刷新 / 路径换掉、
  空状态 / 清空、敏感 URL 标题脱敏；主窗体段覆盖真实菜单、右键入队、窗口改队序、
  列表 `▶` 与菜单计数、协调器 `ReplaceQueuedPaths` 刷新、自然播完消费队首后窗口实时清空。

### 66.2 筛选内移动

- **唯一规则**：`Playlist.MoveManyInView(visibleIndexes, selectedIndexes, insertBeforeVisiblePosition)`
  只在**当前可见序列**里按块移动，再把新的可见排列逐位写回原来那批可见模型槽位。
  隐藏条目的对象与下标一个不动；可见索引须严格递增、在范围内且选中项必须是可见项，
  无效输入返回空且不改模型。无筛选时就是全部下标，结果与旧 `MoveMany` 等价；旧方法保留。
  当前项按对象引用重找下标（隐藏的当前项原位不动），重建路径索引，只发一次 `ContentChanged`。
- **主窗体**：`MainForm.Playlist.CommitPlaylistViewMove` 是上下移与拖动共用的提交口；
  `MoveSelected` 用 `GetSelectedPositionsInView` 在可见坐标里算块首尾 / 目标，不再按模型下标 ±1。
  `DragOver` 的可见行边界原样交给 `ReorderSelectedTo`；后者不再把界面行号直接当模型下标。
  无变化（选中块原范围 / 全选 / 无选中）在开事务前返回，不占撤销也不清重做。
- **排序守卫**：`MovementBlockedBySort` 统一挡住按名称 / 路径 / 时长排序时的上下移与拖动
  （无筛选也禁用；这是相对旧版的明确收紧）；菜单按钮置灰，实际入口也自行拒绝。
  移动后不再需要把排序选回原始顺序，`ResetSortToAddedOrder` 在这条路径上不再可达。
- **历史**：提交口先 `BeginPlaylistEdit(Move)` 再清选择，移动成功后先按返回索引重选，
  最后 `EndPlaylistEdit(success)`，所以一步撤销带隐藏项 / 当前 / 选中。旧拖动没有事务，
  本轮一并补上；无变化不开事务，失败走 `success=false`。筛选词不属历史快照。

### 66.3 测试与变异

- 新增 `Program.PlaylistFilteredMove`，并入第 40 项，仍 **37 个运行步骤 / 42 项检查**：
  核心可见槽位 / 隐藏项 / 当前项 / 事件 / 无效输入 / 无筛选与 `MoveMany` 的逐组合等价；
  主窗体 `[A*, B, C*, D, E*]` 示例、单选可见邻居、多选下移、边界、排序守卫、筛选清空后
  真实顺序、拖动一步撤销 / 重做、无变化不占历史；旧“筛选下禁用”的过时期望已改。
- 14 条有效变异全部按预期变红：队列 `Move` 不换位 / 反序显示 / 外部变化不刷新窗口 /
  窗口操作不刷菜单和 `▶` / 按旧选择路径错删 / 队首上移仍可点；筛选拖动拿界面行号当模型下标 /
  写入隐藏槽位 / 用模型下标算可见边界 / 排序守卫丢失 / 移动不进撤销事务 /
  块内落点不再 no-op / 当前项跟旧下标 / 返回旧位置而不是新模型下标。
- 设置仍 **7 组 / 98 项**、命令目录仍 36 条 / 37 键；未新增数据文件或格式，未改 m3u /
  会话快照 / `online-cache` / 安装器 / 依赖。全量验收与实测数字见 1.47.0 计划与 CHANGELOG。

## 67. Meting 收藏 ID、备注与追加 / 覆盖当前列表（1.48.0）

### 67.1 收藏库

- 新增 `Core/MetingIds`：收藏身份是平台 + 类型 + 规范化 ID，备注可选（单行、最多 200 字）；
  同一身份只一条，重复保存只更新备注，新记录排在前面，上限 500 条。文件是数据目录的
  `Meting ID.json`（`v: 1`、`entries` 数组；每项只有 `server` / `kind` / `id` / `note`），
  不是设置字段，不随设置方案切换。API 地址、token、分享链接和播放地址都不入库。
- 每次修改先在副本上操作，原子写成功后替换内存快照；失败不报告成功。整体无法解析、未知版本、
  超大小或超条数上限时不覆盖原文件，并把保存 / 修改 / 删除全部挡回；结构性合法文件里的坏记录
  跳过并报告数量。缓存读取遇到错误后重试从磁盘载入，用户修好文件后不用重启。
- `Ui/MetingIdsDialog` 是本地管理窗口：搜索备注 / ID / 平台 / 类型，选中后回填或改备注、
  确认删除；`Ui/MetingNoteDialog` 只编辑一段备注。窗口不联网、不改设置或当前列表；
  回填只更新输入字段，仍要用户按「获取…」才发请求。

### 67.2 输入、预览与两种应用方式

- `Ui/MetingDialog` 增加备注框、「保存 ID」和「管理已保存的 ID…」。保存允许 API 地址为空；
  分享链接 / 短链先按现有规则规范化，短链只在明确按保存时展开，入库的是规范化 ID。
- `Ui/MetingResultDialog` 默认改为全选；所有行都可勾选，状态列只说明当前列表是否已有。
  返回 `MetingResultSelection`（勾选曲目 + `MetingApplyMode.Append/Replace`），不直接改列表。
  默认按钮仍是追加；覆盖按钮带省略号，实际确认由主窗体完成。
- 追加继续走原来的 `ApplyMetingTracks`：旧的去重、选中项、状态栏与一步「添加」历史都不变。
  新增 `ReplaceCurrentPlaylistWithMeting`：构造全新条目对象后，先走 `ConfirmReplacePlaylist`
  的保存 / 丢弃 / 取消规则，再 `BeginPlaylistEdit(Replace)`，停播、清待扫项、清空后加入、
  清筛选并把排序退回原始顺序；失败尝试放回旧内容且不记历史，成功后保留当前歌单关联并标未保存。
  不写歌单库、不自动播放、不清理下一首队列，命名歌单的干净副本走原有无需询问的规则。
- `PlaylistEditKind.Replace` 是单步可撤销编辑：撤销 / 重做沿用对象引用状态快照，恢复旧 / 新内容、
  顺序、当前项（按现有播放路径规则）、选中和排序；不恢复播放、不恢复筛选词，也不把这次操作
  拆成「清空 + 添加」两笔历史。

### 67.3 测试与边界

- 新增 `Program.Meting.Ids`，并入第 41 项，仍 **37 个运行步骤 / 42 项检查**：四种平台类型往返、
  去重更新备注、备注边界、搜索、删除、500 条上限、损坏 / 未知版本保持原文件、部分坏记录跳过；
  输入窗无地址保存、短链规范化、管理窗搜索 / 回填 / 改备注 / 删除、布局；主窗体覆盖与旧列表重合、
  清筛选 / 重排、命名关联 / 不写盘、单步撤销重做、取消 / 空选择。旧预览默认值测试已改。
- 设置仍 **7 组 / 98 项**、命令目录仍 36 条 / 37 键；新增的是 `Meting ID.json` v1 一份独立数据，
  未改 m3u / 会话快照 / `online-cache` / 安装器 / 依赖。全量验收与实测数字见 1.48.0 计划与 CHANGELOG。

## 68. 重新定位后的记忆迁移、Meting 收藏整理与会话恢复二期（1.49.0）

### 68.1 重新定位后的播放记忆

- `Core/PlaybackHistory.RelocatePaths`：在副本上按有序旧→新路径对迁移 `PlaybackRecord` 的全部字段；
  目标已有记录时，播放态（位置 / 时长 / `LastPlayedUtc`）整体取时间较新的一组，音画 + 字幕延迟、
  歌词偏移、旋转、两轨选择按组由源的非默认值覆盖目标。等当前后台写入收尾后只原子写一次，
  成功才替换内存；失败返回原因，内存与磁盘保持迁移前。`history.json` 格式不变。
- `Core/OnlineCache.RelocateManualEntries`：只迁移 `manual=true` 的歌词 / 封面；目标无条目或为自动
  条目时，复制成功后才删旧源；目标已有手选条目则保留两边。复制失败不删旧源，不改自动缓存，
  不联网。`online-cache` v1 与键算法不变。
- `MainForm.Relocation` 在 `Playlist.ReplacePaths` 成功后按列表索引顺序构造映射（同旧路径只认
  第一份，避免一份记忆复制到多个新路径），分别调用两个迁移并在状态栏报数。`Ctrl+Z` 只还原
  列表路径与选中 / 排序，不把已迁移记忆迁回；迁移失败不阻挡已经成功的列表操作。

### 68.2 Meting 收藏整理

- `Core/MetingIds.Batch`：`DeleteMany` 按身份去重后一次原子删除，文件读坏拒绝、写失败回滚；
  `ExportTo` 重建 v1 四字段并拒绝覆盖正在用的 `Meting ID.json`；`PreviewImport` 不改数据，
  `ImportFrom` 通过 `KeepExisting` / `OverwriteExisting` 策略处理同键备注（已有位置不变），
  新键按文件顺序插到最前。单文件 1 MiB / 500 条上限沿用；个别坏记录跳过并报数，整体坏 JSON /
  未知版本 / 超大小拒绝，导入后超 500 条整次拒绝而不截断。
- `Ui/MetingIdsDialog` 的列表变多选：使用所选 / 修改备注仍只对恰好一条，删除支持多条一次确认；
  新增 `导入…` / `导出全部…`、导入冲突询问（默认保留本机）和结果 / 失败提示。布局按字体现量，
  六按钮不重叠；窗口仍只在本机操作，不改当前列表或设置。

### 68.3 会话快照 v3

- `SessionSnapshot` 写 v3、读 v1 / v2 / v3，新增 `QueuePaths`（≤20）与 `Filter`；`SessionSnapshotStore`
  在保存与读取时按 `PlaybackQueue` 的去重 / 容量规则归一化队列，筛选词去首尾空白。缺失或空
  都按空处理；更高版本仍拒绝。`StateEqual` 同时比较路径序列、队列顺序与筛选词，`PathsEqual`
  仍只表示路径。
- `CaptureSessionSnapshot` 带上队列与筛选词；`ApplySessionSnapshot` 在恢复列表后还原队列并同步
  搜索框 / 工作区筛选，并刷新视图、标记和队列菜单；v1/v2 快照清空当前队列 / 筛选。
  不自动播放，不恢复播放位置、撤销栈、窗口几何、音量或循环。启动设置自动恢复上次列表的路径不改。
- `PlaybackQueue.Changed` 与 `PlaylistWorkspace.FilterChanged` 接进原有会话草稿 1.5 秒去抖；
  `MaybeOfferSessionDraftRecovery` 的两个“已相同 / 正常关闭”短路改用 `StateEqual` / 当前状态比对，
  只改队列或筛选词的草稿不会被静默丢掉。队列路径与列表路径一样明文写进会话快照。

### 68.4 测试与边界

- 新增 `Program.RelocationMemory`、`Program.Meting.Transfer`、`Program.PlaylistSession.V3`，挂入
  既有第 42 / 41 / 17 项检查；仍 **37 个运行步骤 / 42 项检查**。覆盖 A 的字段迁移、分组冲突、
  重复映射、写失败 / 在飞写入与手选缓存范围，B 的批量删除 / 四字段导出 / 两种冲突策略 / 容量与
  损坏文件 / 窗口多选和布局，C 的 v3 归一化、v1/v2 兼容、主窗体恢复与只改队列 / 筛词的草稿。
- 设置仍 **7 组 / 98 项**、命令目录仍 36 条 / 37 键；不改 m3u、缩略图、安装器或依赖。没有新设置字段。
  最终 release-check、docs-check 与变异结果回填到 [1.49.0计划.md](1.49.0计划.md) 与 CHANGELOG。

## 69. 下一首队列窗口二期与 Meting 来源标识（1.50.0）

### 69.1 队列模型：一次操作一次通知

- `Core/PlaybackQueue` 新增三个原子操作：`MoveMany(indexes, insertBefore)` 按移动前的边界坐标把
  选中项当成一个块，保持块内顺序；全选、空选择、越界和落点在块首尾范围内都是 no-op，返回移动后
  的新下标。`RemoveMany(indexes)` 去重越界后一次删完，返回实际删掉的条数。`ReplaceAll(paths)` 供
  撤销 / 重做恢复整个队序：空项、重复项、超 20 条整次拒绝，合法输入原样换入；相同序列接受但不发通知。
- 三个操作只在真正改动时各发一次 `Changed`，且不改变 `Enqueue` / `Dequeue` / `ReplacePath` 的原语义。
  队列模型仍只在内存里，不单独写文件；1.49.0 的快照 v3 与 1.5 秒草稿去抖照旧，批量操作走同一个
  `Changed` 出口，所以最终队序仍会被 `session-draft.json` / `session-last.json` 带上。

### 69.2 窗口：路径身份、块拖动与窗口内撤销

- `Ui/PlaybackQueueDialog` 改 `partial`，选择由单个路径改为路径集合 + 焦点路径；`MultiSelect` 打开，
  `Ui/PlaybackQueueDialog.Reorder` 处理内部行拖动，`Ui/PlaybackQueueDialog.History` 处理最多 8 步的
  `before / after / affectedPaths` 快照栈。`Ctrl+Z` / `Ctrl+Y` 由窗口的 `ProcessCmdKey` 先消费，
  没有历史也返回已处理，不穿透到播放列表撤销。
- 窗口动作仍只提交所选**路径**。`MainForm.Queue` 在执行瞬间重新查当前下标：上 / 下移把选中项当块各
  走一个队位；拖动把插入边界换算成“移动前插在哪条路径之前”（队尾用 `null`）；移除一次删所选并把
  选择交给原最大被删位置之后的第一条幸存项。`RefreshQueueViews` 仍是菜单 / 列表 `▶` / 窗口的统一刷新出口。
- 撤销 / 重做恢复整个队序之前，主窗体先核对当前序列仍等于记录的 after（重做时是 before），再
  `ReplaceAll`；核对失败只刷新、清历史，不覆盖已被自然出队等外部变化改掉的队列。窗口只在路径序列
  真的变了、且不是本次编辑时才清两栈；仅标题 / 详情刷新不清。窗口关闭、清空后历史不落盘，
  队列编辑也不进 `PlaylistEditHistory`。

### 69.3 Meting User-Agent：合法产品名与仓库地址

- `Core/Meting` 收一份 `RepositoryUrl` / `UserAgentVersion`，由它拼出
  `UserAgentClient = local-player/1.50 (Meting client; https://github.com/non266/local-player)` 与
  `UserAgentShortLink`（用途换 `Meting short link`）。API、歌词、封面及 `type=song` 兜底共用
  `Meting.Http` 的 `HttpClient`；短链展开的独立客户端也改用同一组常量。
- 旧的 `播放器/1.49 (Meting client)` 不是合法的 `ProductInfoHeaderValue`（产品名不是 ASCII token），
  `UserAgent.ParseAdd` 抛异常后被 `catch` 吞掉，真实请求没有这个头。1.50.0 改 ASCII 产品名后
  假服务器能在四路请求头里读到完整值；头里只有静态版本与公开仓库地址，不带 API 查询参数 / token、
  Cookie 或用户输入。请求地址、超时、重定向白名单与缓存都不变，非 Meting 的 UA 不动。

### 69.4 测试、边界与结果

- `Program.PlaybackQueueDialog` 扩成第 6 项的模型 / 窗口状态 / 主窗体三段：块移动、移除、拖动 no-op、
  批量接手、撤销重做 / 深度、外部刷新失配与 `Ctrl+Z` 不穿透；`Program.PlaylistSession.V3` 增加
  移动 / 移除 / 撤销都写草稿的等待断言；`Program.Meting` 的假服务器与短链 handler 读实际请求头，
  列表 / 歌词 / 封面 / 兜底 / 短链都核对版本与仓库地址。仍 **37 个运行步骤 / 42 项检查**。
- 无新设置、快捷键、依赖，不改 m3u、快照 v3 / `online-cache` / `history.json` / `Meting ID.json`
  或安装器。`ui` 多出两个 partial 产品文件（`PlaybackQueueDialog.Reorder` / `.History`）。
  17 条有效变异全部按预期变红并还原；最终 release-check、docs-check 与数字回填到
  [1.50.0计划.md](1.50.0计划.md) 与 CHANGELOG。

## 70. 随机历史回退与按文件记速 / 外挂字幕（1.51.0）

### 70.1 会话内随机轨迹

- `Core/PlaybackTrail` 是独立的纯逻辑类：按 `PlaylistItem` 对象身份记最多 100 个成功交给引擎的
  条目，游标指向“现在”；`Record` 截掉游标后的旧支路再接新项（相邻同一项只截不重记），
  回退只 `MoveBack` 不追加，`RetainOnly` 剪掉已不在列表 / 已报错的引用。当前项被剪掉时保留它
  之前的幸存项、丢掉旧前向支路；当前项还在时按删除数修正游标并保留幸存的前向项。
- `PlaybackCoordinator` 成功 `Open` 后才调用 `Record` / `MoveBack`；失败请求不记，重新加载当前
  媒体 `SuppressTrail`。`PlayNext` 仍只走原 `ShuffleBag`（回退后新抽的歌不恢复旧支路）。
  `PlayPrevious` 3 秒规则不变；随机模式先看轨迹，逐个跳过不在列表 / 有错 / 本地打不开的项，找不到
  可用历史才退回列表上一项。`BackTarget` 只在真正打开它时提交游标；顺延打开的是另一项就按新支路记。
- `_activeItem` 是最近真正打开的项（插播时可以不同于列表当前项）。列表 `Changed` 用存活对象集合
  剪枝；`RegisterError` 去掉失败项；`Stop` 清空轨迹与活动项；随机开关变化（包括设置方案 / 直接改值）
  由 `SyncShuffleTrail` 识别并重置，开启时只以当前活动项为种子。轨迹不进设置、快照与撤销。

### 70.2 `history.json` 的两个可选字段

- `PlaybackRecord.Rate`（`float?`）与 `ExternalSubtitlePath`（`string?`）都只在非空时写；
  `Rate = 1.0` 是有效覆盖，`null` 才是跟随默认。倍速只接受有限且在引擎范围 `0.25…4.0` 的值，
  坏值 / 越界按没记过读；不另立版本号或文件。
- `RecordRate` / `TryGetRate` / `ClearRate` 与 `RecordExternalSubtitle` / `TryGetExternalSubtitle` /
  `ClearExternalSubtitle` 只改现有记录（读不会建壳、不更新 `LastPlayedUtc`）。外挂路径必须是绝对、
  本地、扩展名受支持的字幕路径；不检查存在性、不读内容，成功与否由主窗体在真实加载成功后决定。
- `PerFileAdjustments` 把两条新记忆纳入现有即时落盘；`RecordTracks(..., clearExternalSubtitle)`
  可在同一次保存里把内嵌选择与外挂清除写在一起。`PlaybackHistory.RelocatePaths` 的
  `CloneRecord` / `MergeInto` 同步带两个字段；源非空才覆盖目标，目标原有值不因源为空被抹掉。
  `Clear()`（清最近播放）保留它们，和现有按文件调整同一条约定。

### 70.3 主窗体接线

- `MainForm.PlaybackRate` 在 `PlaybackOpening`（`engine.Open` 之前）按目标路径取记录覆盖或全局默认，
  直接写引擎、刷新菜单与只读标签，**不经过 `SetRate`**。只有用户显式调速才走 `SetRate`，同时更新
  全局默认与当前可记文件的覆盖；`SaveSession` 不再用引擎当前速度反写默认，内核重建后按当前文件的
  有效值铺回。菜单新增「忘记此文件的倍速」（无快捷键、非命令）：只清覆盖并回到默认；`Ctrl+0`
  仍是在当前文件设 1.0×。`PerFileAdjustments.SaveEagerly` 保证调完马上落盘。
- 外挂字幕在 `MainForm.Subtitle`：手动加载成功和自动恢复都调用同一路径，成功才写绝对路径。
  `RestoreTracksForCurrentMedia` 先尝试记住的本地文件，成功后压过内嵌轨 id；不存在 / 加载失败
  保留记录、继续内嵌回退，并留一条恢复说明（状态栏在 `Opened` 后补回，日志写一行）。
  “加载前没有、加载后出现”的正轨道 id 才认作外挂轨道；点击它本身保留记忆，`V` 不写记忆，
  改选内嵌或永久关闭则清掉外挂记忆。手动加载失败不覆盖旧路径，音频轨记忆独立。

### 70.4 测试、边界与结果

- 扩展现有第 6 / 8 / 13 / 22 / 42 项，不新增冒烟步骤：`PlaybackTrail` 纯规则 + 主窗体真实随机回退 /
  再抽新歌截支路；`history.json` 字段往返 / `1.0` / 坏值 / 即时落盘 / 清最近保留 / 重新定位迁移与
  合并；倍速覆盖和默认互不污染 / 忘记 / 退出不反写；真实视频外挂加载 / 重启自动恢复 / `V` 临时 /
  缺失回退 / 改选内嵌清除。仍 **37 个运行步骤 / 42 项检查**，无新设置、命令、快捷键、依赖、安装器、
  m3u 或会话快照字段；`history.json` 仅加上述可选字段。
- 新增一个产品文件 `Core/PlaybackTrail.cs` 与一个测试文件 `Program.PlaybackTrail.cs`；Meting 的
  `UserAgentVersion` 随产品从 1.50 升到 1.51，仍是同一组合法静态产品名 / 仓库地址。最终变异、测试与
  文档回填到 [1.51.0计划.md](1.51.0计划.md) 与 CHANGELOG。

## 71. 按文件记多个播放书签（1.52.0）

### 71.1 独立数据与冲突边界

- `Core/PlaybackBookmarks` 管 `数据目录\bookmarks.json`（v1，`files[].path` / `bookmarks[].id,ms,note`）。
  不并进 `history.json`：历史每 20 秒写一次、只留 2000 条，「清除最近播放」会清空它，而书签是
  用户明确记下的文字，要独立保留。也不进设置、设置方案、会话快照、m3u、标签或在线缓存。
- 文件路径是唯一身份：只收带盘符的完整本地路径，`Path.GetFullPath` 后用不区分大小写的字典归一；
  URL / 光盘 / UNC 不记，映射网络盘只按盘符看、不做 I/O。每条书签有稳定随机 ID，改备注与删除按
  ID；同一时刻允许不同书签，位置不参与身份。备注去掉首尾空白，控制字符压成空格，最多 200；
  空备注有效。单文件新添加上限 100、总量 5000；超出只拒绝新增，不裁掉旧记录。
- 每次增删改先在副本上完成，再整份序列化给 `SafeFile.WriteAllText`（临时文件 → 改名），成功才
  替换 `_files`。失败时内存与磁盘都不变。读不到 / 版本不识 / 大于 8 MiB / 顶层结构不对时保留原文件
  进入只读，所有修改与迁移都拒绝并说明；单条坏记录或坏路径跳过、缺 / 重 ID 补新并报告。
  书签只由界面线程同步改，没有后台写，所以不需要等历史写入或合并旧快照。

### 71.2 主窗体与两个窗口

- `MainForm.Bookmarks` 是界面接线：在当前本地媒体处于播放 / 暂停、时长已知且位置小于时长时，
  `Ctrl+B`（`PlayerCommandId.BookmarkAdd`）先捕获路径、毫秒位置与时长，再弹 `BookmarkNoteDialog`。
  弹窗期间播放继续；确认仍用捕获的快照，不重新取时间，只在还是同一文件时重新取一次现在时长
  防止文件变短。添加不暂停、不定位。保存失败由弹窗保留文字、显示错误并可重试；取消不写。
- 子菜单 `播放 → 播放书签` 列出当前文件的全部条目并直接跳转；`PlaybackBookmarksDialog` 非模态
  单实例，时间 / 备注两列，支持添加当前时间、跳转、改备注、删除。它只吃主窗体给的当前文件快照；
  刷新按稳定 ID 保留选择，删除回退到原位置的下一个幸存项，文件切换 / 停止清空旧行。书签只按
  `bookmarks.json` 中的完整路径查找，不扫描目录或按文件名猜归属。
- 跳转是当前文件的普通 `SeekTo`：播放中继续、暂停保持暂停；位置不在当前时长内只说明、保留书签，
  不截断。本程序的自然结束会调用 `PlaybackCoordinator.Stop()`，与用户停止一样已经清掉引擎媒体
  （不是“仍保有该媒体”的 `Ended`），所以此时跳转按无媒体禁用；书签仍保留，重新播放文件后可跳。
  A-B 回跳、历史写入等现有规则不变。换文件后旧窗口不会拿旧行去改新文件（回调带路径并再次核对）。
- `PlayerCommandCatalog` 多一条 `BookmarkAdd`、默认 `Ctrl+B`，命令可用性快照多一个
  `CanAddBookmark`。200 ms 计时器只在“可添加”布尔值变化时刷新命令表面与管理窗口，因为时长通常
  在 `Opened` 之后才出现；文件 / 状态变化仍由 `UpdateTransportState` 立即刷新。
- `ShortcutBinding.ResolveEffective` 让明确覆盖过宿主的键优先：老用户已把 `Ctrl+B` 分给另一条命令时，
  新命令本次没有默认键并提示，不抢旧绑定；正常启动仍是 37 条命令 / 38 个默认键。快捷键设置窗口、
  F1 和菜单都读同一份生效表，没有另存一套。

### 71.3 重新定位

- `MainForm.Relocation` 用现有“已接受的旧 → 新”去重映射调用 `PlaybackBookmarks.RelocatePaths`，
  在历史与手选缓存迁移之后。目标没有书签则搬过去，已有就合并且保留两边全部文字（不按位置 /
  备注去重），撞 ID 的后来者补新 ID；一次只写一次。写失败旧路径与目标原样、不迁一半，状态栏
  说明书签未迁移；撤销只还原列表路径，不把书签搬回旧路径。普通移动 / 改名不识别。

### 71.4 测试、边界与结果

- 新增第 38 个运行步骤 / 第 43 项检查：`Program.Bookmarks.Core` 覆盖存储往返 / 校验 / 上限 /
  写失败 / 只读 / 损坏与坏条 / 快捷键迁移 / 重新定位合并；`Program.Bookmarks.Dialogs` 覆盖备注窗
  失败重试与两个窗口的选择 / 回调 / 布局；`Program.Bookmarks.MainForm` 用 30 秒与 4 秒 WAV 走真实
  主窗体 / libvlc，覆盖命令 / 捕获时间不漂移 / 菜单 / 非模态窗口 / 增删改 / 暂停跳转 / 越界 /
  同名文件隔离 / 停止 / 自然播完 / 重新定位。不新增设置项、依赖、安装器或文件格式，只多一个
  bookmarks.json、37 条命令 / 38 个默认键；Meting 的静态 User-Agent 版本随产品到 1.52。
- 最终全量 `release-check` **433 秒全绿**（冒烟 **421,683 ms，38 / 43**；Debug / Release 0 警告
  0 错误；`docs-check` 绿）；**13 条有效变异全部按预期变红并逐字节还原**。默认快捷键生效表若与
  出厂值相同，`PlayerCommandCatalog.Configure` 恢复成“无用户覆盖”，避免后续设置测试把默认当覆盖。
  最终结果、变异清单、自然播完边界与未做项回填到 [1.52.0计划.md](1.52.0计划.md) 与 CHANGELOG。

## 72. 跨文件播放书签库（1.53.0）

### 72.1 数据与纯视图

- 1.52.0 的 `PlaybackBookmarks` 仍是唯一数据所有者与写入出口；新增只读模型
  `PlaybackBookmarkLibraryEntry`（完整路径 + `PlaybackBookmark`）与
  `PlaybackBookmarkKey`（完整路径 + 该文件内的 ID，`record struct`）。同 ID 在两个文件是两条独立
  记录；选择、回调与批量删除都传组合键，不传行号，也不拿 ID 当全局身份。
- `ListAll()` 返回全部非空文件组的数组快照，按路径、时间、ID 稳定排列；不调用 `File.Exists`，
  不扫描目录、不写盘。调用方拿到的数组改动不影响内部字典。`bookmarks.json` 仍是同一个 v1 形状，
  没有版本升级、额外字段、新数据文件或文件存在性缓存。
- `DeleteMany(keys)` 先规范化路径、按完整路径 + ID 去重并检查 ID 非空；空输入是无事可做。副本上
  逐条确认每个 key 都在，一条失效就整次拒绝（不能删一半）；全部存在才移除并删掉空文件组，最后
  只调用一次 `TryPersist`。写失败时内存与磁盘原样；成功后一次替换 `_files`。只读入口和原来的
  `Add` / `UpdateNote` / `Delete` / `RelocatePaths` 一样拒绝写入。`UpdateNote` 本来就不要求当前
  文件，书签库直接复用，不为库复制另一套写入。
- `BookmarkLibraryView` 不碰控件 / 磁盘：空白分词、每个词都须在行的「文件名 + 完整路径 + 备注」
  合并文本中找到（当前文化不区分大小写）；文件名 / 路径 / 时间（原始毫秒）/ 备注四字段升降序，
  文件名沿用 `PlaylistLibrary.CompareNatural`；主字段同值始终以路径 → 位置 → ID 升序收尾，
  所以降序只翻转主字段，不会把同组项目的次序也颠倒。计数取全部快照的不同路径数。

### 72.2 窗口、选择与主窗体

- `Ui/BookmarkLibraryDialog` 是只吃快照 / 回调的非模态窗口：每次只开一个，没有当前文件也能打开。
  搜索框变化立即重新过滤；列头按四字段切换升降；四列显示文件名 / 完整路径 / 时刻 / 备注，顶栏
  给全量条数、文件数与当前可见条数。`MultiSelect` 只影响删除：恰好一条才能改备注 / 跳转，一条
  或多条可删除；按钮文字按实际字体量，布局随 DPI / 大小重排，均不写设置。
- `_preferredKeys` 是完整路径 + ID 集合。普通数据刷新或排序保留仍在的行；删除或改备注使当前所选
  不再存在（含被当前筛选排除）时，按原最早选中位置之后第一条幸存可见行接手，没有就选前一条；
  用户改搜索导致所选不可见时直接清选择，不擅自改选第一行；首次看到数据才自动选第一行。
  删光即无选择。行只存组合键，操作时主窗体重新查真实记录；过期键被明确拒绝并刷新。
- 新增 `MainForm.BookmarkLibrary` 管窗口生命周期与库操作。原 `PlaybackBookmarksDialog` 和
  `MainForm.EditBookmarkNote`, `DeleteBookmark` 的“必须当前文件”保护原样保留；书签库的
  `EditLibraryBookmarkNote`, `DeleteLibraryBookmarks` 不比较当前路径，只按组合键重查后写数据。
  `DeleteLibraryBookmarks` 先确认所选 key，再显示带条数 / 文件数的确认框（默认否），最后才调用
  一次 `DeleteMany`；失败不乐观删行。`JumpToLibraryBookmark` 仍先确认路径是当前书签文件，再复用
  `JumpToBookmarkFromUi`；窗口禁用非当前行，双击同按钮，主窗体对绕过 UI 的旧 key 再拒绝一次。
- 唯一刷新出口 `RefreshBookmarksUi()` 依次重建菜单、刷新当前文件窗口、刷新书签库；任一窗口的
  成功编辑 / 删除都走它，所以两边同时开不会看到不同内容。换歌 / 停止只改变 `jumpablePath`
  重新计算跳转，行与选择留在全库；无当前媒体时书签库仍可读。加载警告只作为提示行；整体
  读不出 / 版本不识仍是原来的只读保护（不加载条目、不改原文件），窗口显示原因并禁改删，
  跳转仍按媒体状态决定。

### 72.3 边界与实现落点

- 新增 `Core/BookmarkLibraryView.cs`、`Ui/BookmarkLibraryDialog.cs`、`MainForm.BookmarkLibrary.cs`；
  扩 `Core/PlaybackBookmarks.cs`、`MainForm.Bookmarks.cs` / `MainForm.Shell.cs`。没有新增命令目录
  条目、快捷键、设置字段、依赖或 installer 规则；命令仍是 37 条 / 38 个默认键。
- 不查文件是否存在，因此映射网络盘不会卡界面，离线文件仍能编辑 / 删除；没有导出 / 导入 / 备份
  恢复、全库替换、自动清理孤立项、按书签打开文件、批量改备注、改时间、拖动排序或撤销删除。
  编辑或删除不要求该文件是当前媒体，但跳转仍只使用当前已加载、时长已知的本地文件毫秒位置。
- 产品版本升到 **1.53.0**，Meting 的静态 `UserAgentVersion` 随产品从 1.52 升到 1.53；数据格式、
  设置、会话快照、m3u 与安装器仍不动。

### 72.4 测试、变异与结果

- 新增第 39 个运行步骤 / 第 44 项检查，拆成 `Program.BookmarkLibrary.Core`（跨文件快照 / 批量
  去重与一次写 / 失效或写失败原子性 / 搜索四字段 / 四种排序 / 文件数）、`.Dialogs`（搜索即时
  刷新、同 ID 不同文件、选择保留与相邻接手、改出筛选后的接手、多选按钮矩阵、只读 / 空库 /
  默认 DPI 布局）、`.MainForm`（真实 WAV 与 libvlc：无播放打开、离线旧文件编辑 / 批量删、
  原单文件窗口与库双向同步、非当前跳转 / 双击 / 直接调用的拒绝、暂停跳转保持暂停、换歌停止
  不清全库）。
- **13 条定向变异全部按预期变红并逐字节还原**：`ListAll` 只留一个文件；搜索用任一关键字 / 无视备注；
  时间按显示字符串排；批量删忽略失效 key / 每条都写一次；选择只按 ID；
  删除后改选第一行；只读仍允许改删；旧文件编辑仍套当前文件守卫；单文件窗口编辑只刷新自己；
  非当前书签双击绕过按钮禁用；删除失败也从界面删行。
- 最终全量 `release-check` **437 秒全绿**（冒烟 **422,281 ms，39 / 44**；新增步骤 **2,627 ms**；
  Debug / Release / 冒烟工程 0 警告 0 错误，`docs-check` 绿）。真实鼠标 / 高 DPI 人工观感
  复核未做；实现阶段未打包，后续打包与安装验收见 [1.53.0计划.md](1.53.0计划.md) §8 与
  CHANGELOG。
  > 1.56.0 起本节的「按书签打开文件、改时间、撤销删除、导出 / 导入」限制已补齐，见 §75。

## 73. Meting 标题与歌手持久化（1.54.0）

### 73.1 根因与数据路径

- 1.43.0 的 v2 快照已经为 Meting / 网络条目稀疏保存标题与歌手，1.49.0 起草稿与手动载入
  也共用 `ApplySessionSnapshot`；但 `RestoreLastPlaylist` 的启动自动恢复仍只读设置里的
  `LastPlaylist` 路径，绕开了 `ItemMetadata`。正常关闭时同一份列表已经写进
  `session-last.json`，启动却只按路径构造条目，于是 Meting 条目退回代理 URL。
- 1.41.0 的 `PlaylistFile` 只写 `#EXTINF` 的 `DisplayName`（标题与歌手组合成一串），
  读回时也只能得到这一串。歌单库与 m3u 重载把组合文字交给 `Title`、`Artist` 传空，
  列表看似相同，但正在播放、媒体信息与系统媒体控件不再有独立歌手。旧文件无法判定分隔符
  两侧的原始字段，不能无损补回，也不能用启发式猜。

### 73.2 m3u 的可逆扩展元数据

- `PlaylistFile.Entry` 加可选 `Artist`。新文件仍在 `#EXTINF` 写完整组合显示文字，
  仅在条目同时有标题与独立歌手时，在 `#EXTINF` 与 URL 之间写
  `#PLAYER-META:{"title":"…","artist":"…"}`。它是标准 m3u 普通注释，其他播放器与旧版本
  会忽略，仍能播放并显示组合标题。JSON 转义引号 / 反斜杠 / 换行，整项保持一行；
  写出前清理控制字符，按标题 512 / 歌手 256 截断。
- 读取只为紧跟 `#EXTINF`、对应下一条路径的扩展行改变该条目的标题 / 歌手；坏 JSON、
  非字符串、缺标题、超长或无前置 `#EXTINF` 都退回旧标题，未知字段忽略，坏行不影响路径与
  后续条目。旧文件仍返回组合 `Title` + 空 `Artist`；没有任何 ` - ` 拆分。本地文件仍由
  文件名显示，载入入口不为它们采用保存的显示元数据。
- `MainForm.Files` 与 `PlaylistLibrary.Crud` 都从 `Entry` 传独立的标题 / 歌手；写仍统一
  走 `PlaylistFile.BuildText`，所以另存、覆盖保存、歌单库与版本历史保留同一扩展行。
  不新增数据文件、不改路径身份、去重、重定位、队列或撤销规则。

### 73.3 启动自动恢复

- 从 `ApplySessionSnapshot` 提取 `CreateSessionPlaylistItems` 统一校验元数据索引与构造
  `PlaylistItem`，草稿 / 手动载入 / 自动恢复共用。`MetadataForAutoRestore` 只在设置路径的
  顺序、数量、重复项及当前项与 `session-last.json` 完全一致时返回其 `ItemMetadata`；
  其他情况返回 `null`，仍走路径恢复，避免把另一份列表的标题套过来。
- `RestoreSession` 的范围仍是设置的路径、顺序、当前项与排序；只是用可信元数据构造条目。
  队列、筛选词、歌单关联维持原启动口径；自动恢复开关关闭时仍空列表启动。启动不新增网络
  或磁盘查询，快照仍 v3，设置仍 7 组 / 98 项，命令仍 37 / 38，样式仍是 39 步 / 44 检查。
- Meting 的 `lrc` / `pic` 响应地址继续只在本次运行内存中；重载后仍按播放地址推导并使用
  既有 `type=song` 封面兜底。旧歌单与旧快照的独立歌手不可无损恢复，不自动重取或改写。

### 73.4 测试、变异与验收

- 第 41 项 Meting 检查新增：自身写出 / 读回（含 ` - `、逗号、引号）、歌单库往返、旧
  `#EXTINF` 不猜歌手、混合文件里的坏扩展行 / 未知字段 / 孤儿行 / 相邻条目绑定。
  第 6 项主窗体启动恢复检查新增：设置与快照匹配时自动恢复独立标题与歌手；第 17 项核心检查
  新增：顺序 / 重复项 / 当前项 / 空快照时不得借用元数据。
- **7 条定向变异全部按预期变红并逐字节还原**：自动恢复不看路径一致性 / 当前项 / 根本不传
  元数据；m3u 写出不带扩展行 / 载入丢掉歌手 / 旧组合标题被猜拆 / 路径处忘记清空上一条歌手。
- 最终全量 `release-check` **422 秒全绿**（冒烟 **411,159 ms，39 / 44**；「Meting 在线音乐」
  **7,525 ms**；主工程 Debug / Release 与冒烟工程均 0 警告 0 错误，`docs-check` 绿）。
  打包后的全新便携载荷全量 **442,673 ms，39 / 44**；1.53.0 覆盖安装、卸载、重装 1.54.0
  与 AppData **503 文件 / 124,252,069 B 零变化**均通过，产品 647/647 与载荷哈希一致。
  真实鼠标 / 高 DPI 人工复看不适用（不改界面布局）；打包 / 安装明细与发行记录见
  [1.54.0计划.md](1.54.0计划.md) §6~§7。
  标签 `v1.54.0` → `e74e4f1`；GitHub Release id `500825280`（Latest），两个资产的服务端
  digest 与本地一致、匿名 Range 均 206 / 2048 B。

## 74. 桌面歌词外观增强与逐字卡拉 OK（1.55.0）

### 74.1 歌词模型：增强 LRC 的词时间

- `Core/Lyrics.cs` 新增 `LyricWord { Start, End, Text }` 与 `LyricLine.Words`（不可变、默认空）。
  增强 LRC 行内 `<mm:ss.xx>` 与行首时间同一套数字语法；`Text` 只留可见文字，`<` 后不是合法
  时间的文字原样保留。标签后的文字属于该标签，第一个标签前的非空文字以行开始时间起算；
  尾随 / 中间空标签是前一段的明确结束，不产生空词。
- 末段 `End` 依次取下一词 `Start`、明确结束标签、下一组不同时间的行；都没有时 `End = Start`，
  不编造时长。标签时间倒退、多行首时间戳（同一行要挂多个位置）仍清理标签文字但不启用词时间；
  这些行走整行口径。双语同时间戳分组、`CompanionOf` / `NextGroupStart` 语义不变。
- `[offset:]` 与 `Shifted(ms)` 同时平移行与词、压到行首且保持非递减；`ToLrcText()` 重新输出
  行内时间与末段结束标签，在线缓存文本往返仍保留词时间（缓存文件结构未改）。
- 新增 `Core/LyricsKaraoke.cs`：`FillAt(document, lineIndex, position)` 返回已唱到第几个字符
  （double，整数部分为整字、小数部分为字内进度）；有词时间用词，没有时用本句开始到下一组
  开始的整行近似，没有下一组 / 没有可见文字 / 未到本句返回 `null`。纯函数不依赖界面或计时器。

### 74.2 外观设置、快照与对话框

- 新增 9 个设置：`DesktopLyricsCustomColor`（空或 `#RRGGBB`）、`DesktopLyricsNextColor`
  （`follow` 或 `#RRGGBB`）、`DesktopLyricsNextFontPercent`（40~100，默认 62）、
  `DesktopLyricsLineGap`（0~24，默认 6）、`DesktopLyricsOutlineWidth`（1~4，默认 2）、
  `DesktopLyricsPlateMode`（`hover` / `always`）、`DesktopLyricsPlateOpacity`（0~100，默认 80）、
  `DesktopLyricsKaraoke`（默认 true）、`DesktopLyricsKaraokeColor`（`auto` 或 `#RRGGBB`）。
  原有 `DesktopLyricsColor` 枚举不改，旧版本仍按它读设置；全部新字段归「歌词与桌面歌词」组，
  设置 7 组 / **107 项**。命令仍 37 条 / 38 个默认键。
- `Core/DesktopLyricsAppearance` 是可克隆的外观快照（含原有字号、浓度、预设色），负责规范化与
  FromSettings / ApplyTo；`Core/DesktopLyricsColors` 新增 `#RRGGBB` 规范化、预设 / 自动已唱色
  选择（主题强调色 / 白 / 黑中取与主色 RGB 分量差之和 ≥160 的第一个）。对话框预览与正式应用
  共用 `MainForm.ApplyDesktopLyricsAppearance`，颜色解析只在主窗体做一次。
- `Ui/DesktopLyricsAppearanceDialog` 为内容可滚动的面板：6 个 `FlatSlider`（字号 / 浓度 /
  第二行比例 / 行距 / 描边 / 底板浓度）、3 组颜色（ComboBox 预设 + `ColorDialog` 自定义）、
  卡拉 OK 与常驻底板两个 CheckBox；底部恢复默认 / 确定 / 取消在滚动区外。
  拖动只回调快照并 `PreviewDesktopLyricsAppearance`，**不碰设置**；确定走
  `CommitDesktopLyricsAppearance` 写回，取消走 `CancelDesktopLyricsAppearancePreview`
  按原设置重推真实窗口（`EditDesktopLyricsAppearance` 同样只收集最后一份快照）。
- 菜单三套宿主（视图子菜单 / 桌面歌词右键 / 托盘）共用 `BuildDesktopLyricsOptions`，新增
  「卡拉 OK 染色」「始终显示底板」勾选项与颜色子菜单的「自定义颜色…」；刷新时自定义与预设
  互斥。原有颜色预设清空自定义、板式 / 扫色勾选走 `SyncDesktopLyricsChecks`。

### 74.3 窗口：底板、独立配色与卡拉 OK 绘制

- `DesktopLyricsWindow` 新增属性：`CustomTextColor`（null 回预设）、`NextLineColor`（null 跟随
  主句）、`NextFontPercent`、`LineGapDesign`、`OutlineWidthDesign`、`PlateAlways`、
  `PlateOpacityPercent`、`Karaoke`、`KaraokeColor`；全部仍由主窗体从设置推入，窗口不管持久化。
  默认悬停底板沿用原行为；`always` 在空闲与锁定时都画（锁定只去掉文字 / 控件的命中，不隐藏
  外观），悬停 / 拖动时加亮最多 12 个百分点，已 100% 时用 1 px 圆角描边提示。
- `Ui/DesktopLyricsWindow.Karaoke.cs`：卡拉 OK 开启时当前主句按字素簇 / 拉丁词边界拆视觉行
  （CJK 每字素可断、超宽单词退到逐字素），宽度上限沿用工作区 90%，用与绘制相同的字体 /
  格式量宽，行首空白丢弃但每行保存原始 UTF-16 区间。未开启时 `_mainRows = null`，继续旧
  `Measure + DrawString` 路径，避免无扫色时的排版漂移。
- `Render` 先画静态层（底板 / 描边 / 主句未唱主色 / 第二行 / 控制条）并保存 `_staticFrame`；
  随后在 `_surface` 上按 `FillAt` 的字符进度逐行裁切已唱区域，用已唱色重画同一行。裁切是对
  已排好的整行做水平裁切，不拆字形；行内进度按字素簇宽度插值，不拆代理对。第二行 / 译文、
  控制条不参与扫色。关闭卡拉 OK 时释放静态层并走原 `Render`，不创建 `_staticFrame`。
- `UpdatePosition` 在句子没变时只调用 `UpdateKaraokeFrame`：进度变化才复制静态层、重画覆盖、
  `Push`；激活状态变化（或内容 / 外观 / 悬停 / 播放图标变化）才整帧 `Render`。`_karaokeActive`
  只在 `Karaoke` 开、有时间轴、当前句有可见文字且 `FillAt` 非空时为真。
- 尺寸仍走 `ApplyContent`：卡拉 OK 开启时主句高度 / 宽度来自视觉行之和，其余沿用原测量；
  隐藏控制条 / 锁定 / 换句 / DPI 变化都让静态层与行布局一起重建，`Dispose` 释放静态层。

### 74.4 主窗体刷新与边界

- `MainForm.DesktopLyrics` 新增 33 ms 的 `_desktopLyricsFrameTimer`（主窗体唯一新增计时器）。
  `ShouldRunDesktopLyricsKaraoke(visible, karaokeEnabled, hasMedia, playing, hasActiveFrame)`
  决定启停；`SyncDesktopLyricsKaraokeTimer` 在应用外观、播放状态同步、显示 / 隐藏窗口与点击
  控制条后重新核对。每帧直接读 `_engine.Time` 推给窗口，不靠墙钟外推；倍速、暂停、拖动进度
  都与真实引擎时间对齐。
- 计时器只在五种条件同时成立时运行；关闭卡拉 OK、隐藏桌面歌词、暂停 / 停止、当前句没有
  可扫进度、没有媒体时立即停表。桌面歌词隐藏时主界面的 200 ms `_uiTimer` 不变；侧栏、音频
  卡片、SMTC 不参与扫色。锁定不停止扫色。
- 精确词时间只来自增强 LRC（本地 `.lrc`、内嵌文本或现有在线源恰好返回）；不新增歌词服务 /
  网络请求 / 依赖。现有 Meting / LrcApi 一般仍只返回整行 LRC，标准 LRC 与 SYLT 使用整行
  近似；不猜词边界、不补词时间；最后一句没有下一组时不扫。旧版本读到新格式在线缓存文本时
  可能把行内时间标签当原文显示，属降级显示限制，不丢歌词；降级也不识别自定义色 / 扫色设置。

### 74.5 测试、变异与验收

- 第 9 项（标签与歌词）新增增强 LRC 解析 / 标签清理 / 倒序与多行首时间戳降级 / `[offset:]` /
  `Shifted` / `ToLrcText` 往返 / 逐词、零时长、最后一句不编造 / 整行近似 / 颜色规范化与自动
  已唱色区分；第 8 项新增 9 个设置往返；第 15 项新增外观快照预览 / 取消 / 确定、三套菜单同步、
  6 滑块 / 3 组颜色 / 2 开关对话框、常驻底板 / 锁定 / 悬停加亮、自定义主副色、尺寸参数与
  钳制、逐字推进 / 回拖 / 跨行 / 整行近似 / 第二行不扫 / 最后一句不扫、静态层不随帧重建、
  真实播放下帧计时器启停；第 32 项新增增强 LRC 在线缓存往返。
- **18 条定向变异全部按预期变红并逐字节还原**（2026-12-29）：解析保留标签 / 不产生词、
  末段忽略结束标签、`[offset:]` 不平移词、`ToLrcText` 不回写、自动已唱色可等于主色、关闭
  卡拉 OK 的赋值仍打开、最后一句兜底仍扫、长句不折行（先在既有超长句宽度钳制断言变红）、
  常驻底板不画、悬停模式空闲也画、自定义主色被忽略、第二行被涂已唱色、计时器判定不看暂停、
  取消预览不恢复、逐帧重建静态层、预览改设置、新设置未归组、100% 常驻底板悬停描边不画。
  完整命中句子见
  [1.55.0计划.md](1.55.0计划.md) §5。
- 最终验收（2026-12-29，修复 100% 底板悬停描边后）：全量 `release-check` **461 秒全绿**
  （主工程 Debug / Release 与冒烟工程均 0 警告 0 错误，`docs-check` 绿）；全量冒烟
  **422,362 ms，39 / 44 通过**，「Meting 在线音乐」**7,508 ms**。打包后的全新便携载荷全量
  最终通过 **506,216 ms，39 / 44**；前两次只在既有「文件页缩略图性能」门槛波动（UI 最大停顿
  310 / 327 ms > 300 ms，单步复跑 283 ms 通过）。1.54.0 覆盖安装 / 卸载 / 重装 1.55.0 通过，
  产品文件 647/647 与载荷一致，AppData **484 文件 / 124,163,605 B 零变化**。真实鼠标 / 高
  DPI 人工观感复核未做；打包 / 安装明细与发行记录见 [1.55.0计划.md](1.55.0计划.md) §7~§8。
  标签 `v1.55.0`（对象 `aa5d204b`）→ `080ff32`；GitHub Release id `502397220`（Latest），
  两个资产的服务端 digest 与本地一致、匿名 Range 均 206 / 2048 B。

## 75. 播放书签库二期与 LrcApi 逐字歌词（1.56.0）

### 75.1 书签数据层

- `Core/PlaybackBookmarks` 新增 `UpdatePosition`：只改某个「路径 + ID」的毫秒数，保留 ID / 备注，
  先在副本上改、原子写成功才换内存；时间没有变化时不写盘。`ToBackupJson` 复用落盘序列化，
  导出文本与 `bookmarks.json` 同为 v1 形状、同一排序。
- 新增 `Core/PlaybackBookmarks.Backup.cs`（partial）：把 `Load` 的 v1 文档解析 / 记录规范化抽成
  `TryParseStorage`，`ParseBackup`、`Load` 共用。`ImportMany` 只追加合并：按路径 + 毫秒 +
  规范化备注跳过重复，缺失 / 非法 / 撞已有 ID 的条目补新 ID；每文件 100 条 / 总数 5000 条上限
  在合并后的副本上检查，超限整批拒绝；写盘仍只有一次 `TryPersist`。`RestoreMany` 是撤销专用，
  要求每个 key 都不存在、上限足够，原样恢复 ID / 时间 / 备注；任一失败都不改内存与磁盘。
- 撤销批只存在于 `MainForm._libraryBookmarkUndo`（库内删除成功前的快照，一步、本次运行内）。
  下一次库内删除成功替换、成功撤销清空、成功重新定位清空；单文件窗口的删除不记也不改它。

### 75.2 书签库窗口与打开流程

- `Ui/BookmarkLibraryDialog` 的动作收进 `BookmarkLibraryActions`；`RefreshView` 改为
  `(entries, canModify, undoCount, notice)`。新增「改时间…」「撤销删除」「导入…」「导出全部…」，
  「跳转」改为「打开并定位」且对任意单条可用；`Ctrl+Z` 只在列表有焦点时走 `HandleUndoShortcut`，
  搜索框保留自己的撤销。只读时写入动作禁用，导出也禁用。
- `MainForm.OpenLibraryBookmark`：当前文件仍走 `JumpToBookmarkFromUi`；否则先取当前项 / 列表中
  第一个同路径项，不在列表就直接 `_playlist.AddRangeDistinct` 单个路径（不经过目录 / m3u 分类）
  并交给时长扫描器；追加在事务外自动记一步「添加」撤销。随后调 `PlaybackCoordinator.PlayIndexAt`。
- `Core/PlaybackCoordinator` 新增 `PlayIndexAt(index, position)`：`PlayRun.OpenAt` 只附加在这次
  请求的目标项上；`TryOpen` 在普通续播排定之后覆盖待定位位置并标记为显式。`ApplyPendingResume`
  仍等「媒体正在播 + 时长已知」；显式定位额外检查 `0 <= 位置 < 时长`，越界清掉待定位、不 seek，
  触发 `OpenAtRejected`；成功触发 `OpenAtApplied`；普通续播仍只走 `ResumeApplied`。停止 /
  换歌 / 新请求 / 清理时标志一并复位；不新增计时器。
- 改时间输入复用 `BookmarkNoteDialog` 的校验回调；`TryParseBookmarkTime` 支持单段秒数（含
  ≥60 秒）、`mm:ss`、`hh:mm:ss.fff`，防溢出并四舍五入到整毫秒。导入 / 导出文件对话框只在
  主窗体；接路径版本供测试。导入先限 8 MiB、只读检查、共用解析、`ImportMany`；导出拒绝目标
  等于正在使用的 `bookmarks.json`，`SafeFile.WriteAllText` 原子写。

### 75.3 在线逐字歌词

- `Core/LxLyrics`：把 `lxlyric` 的 `[mm:ss.xxx]<行内偏移毫秒,时长毫秒>文字` 转为增强 LRC。
  每个词段同时写开始 / 结束标签以保留显式时长与空隙；坏行只保留可见文字，时间倒退 / 重叠让
  该行退回行级。`Combine(lineLrc, lxLyrics)` 复用 `LyricsDocument.Parse` 解析两边：同一毫秒
  时间戳下逐字行优先，文字相同的行级主句去掉，译文 / 额外行排在后面，未覆盖行保留；时间戳
  不做模糊匹配；行级 `[offset:]` 同步应用到逐字时间；行级文本已带词时间时不混入第二个来源。
  结果用 `LyricsDocument.FromTimedLines` 构造，元数据沿用行级文档。
- `LyricsDocument.ToLrcText` 对中间词只在「End 短于下一词 Start」时补结束标签，末词总是写结束
  标签（含零时长），使显式 End / 空隙经在线缓存往返不丢；普通解析出的文档输出不变。
- `LrcApi.FetchLyricsAsync` 对两个单曲端点先带 `response=json`。JSON 对象解析出
  `lyric` / `lxlyric` 后交给 `LxLyrics.Combine`；普通 LRC、`karaoke:false`、空 `lxlyric` 照旧。
  服务对参数返回 400 / 422 时同一端点去掉参数重试一次；其他状态 / 鉴权 / 死来源规则不变。
  有词时间的结果优先，消息区分「逐字时间轴 / 带时间轴 / 纯文本」。候选 JSON 的 `lxlyric`
  读入 `LyricHit.WordLyrics`；`HasLyrics / PreviewText / HasWordTiming` 让只有逐字的候选也可
  预览 / 应用；`ParseHitLyrics` 改走 `Combine`，`PickBest` 不再跳过只有逐字的候选，打分不变。
- 自动与手选应用都仍走 `OnlineLyricsService.StoreLyrics` → `ToLrcText` → `online-cache`；
  缓存结构 / 版本不变，读回仍走 `LyricsDocument.Parse`，桌面歌词与卡拉 OK 无需新路径。

### 75.4 边界与不变项

- `bookmarks.json` v1、在线缓存、m3u、会话快照、设置字段 / 分组、命令目录、数据目录与便携
  模式均不变；无新依赖、无新设置或命令，冒烟仍 39 个运行步骤 / 44 项检查。Meting 只升 UA 到
  `local-player/1.56`，`type=lrc` 请求与歌词路径不变。
- 在线逐字是 LrcApi 的可选扩展：上游公开文档未列出该参数，公共 `api.lrc.cx` 在 2026-12-30
  实测仍返回普通 LRC；不支持的服务、候选或参数拒绝时都退回原路径。没有新增独立歌词源，
  不解析 TTML / QRC / YRC。
- 书签撤销一步、本次运行内、仅限书签库删除；没有重做 / 清空库 / 批量改时间 / 自动备份。
  导入只追加合并，导出含完整本地路径明文。改时间不校验文件存在或真实时长。打开缺失文件
  不改列表；越界从头播放并保留书签；追加后当前筛选不清空。

### 75.5 测试、变异与验收

- 第 44 项（播放书签库）新增：`UpdatePosition` 原子与重排、备份 v1 解析 / 导出、导入幂等 /
  去重 / 撞 ID 补新 ID / 坏记录跳过 / 每文件与总数上限 / 写失败 / 只读、`RestoreMany` 原样
  恢复与冲突 / 写失败拒绝、时间输入解析；窗口按钮 / 提示 / 只读 / `Ctrl+Z` 焦点；主窗体改时间、
  撤销（含关窗重开保留、新删除替换、冲突拒绝、重新定位清空）、导出拒绝活文件、导入计数与坏
  备份；打开并定位（当前文件保持暂停、列表内切歌并压过续播记忆、不在列表追加一步撤销、缺失
  文件不改状态、越界从头播放保留书签）。
- 第 16 项（在线歌词与封面）新增：LX 相对偏移 / 时长 / 零时长 / 空隙 / `[offset:]` / 坏行
  降级、合并保留译文与未匹配行、写回往返、单曲 JSON 解析、只有 `lxlyric` 的候选、缓存空隙
  往返、假服务器的支持 / 不支持 / `karaoke:false` / 400 重试 / 候选逐字分支。
- **18 条定向变异全部按预期变红并逐字节还原**（2026-12-30）：改时间清备注 / 时间没变也写 /
  负数秒输入 / 导入不去重 / 导入重发 ID / 导入绕过每文件上限 / 撤销覆盖已有 key / 导出到活
  文件 / 打开已列表又追加 / 书签定位不压过续播 / 越界仍 seek / LX 偏移不加行首 / 写回不补
  空隙结束标签 / 合并丢译文 / 单曲不带 `response=json` / 400 不重试 / 候选不读 `lxlyric` /
  只有逐字的候选被当成无歌词。第 10 条首跑先命中后面的越界断言，暴露出打开 8 秒书签的测试
  窗口过宽（自然播放 8 秒也会过）；收紧窗口与等待上限后单独复跑，命中「没有切歌并定位」。
  完整命中句子见 [1.56.0计划.md](1.56.0计划.md) §5。
- 最终验收（2026-12-30，最终树）：全量 `release-check` **433 秒全绿**（主工程 Debug / Release
  与冒烟工程均 0 警告 0 错误，`docs-check` 绿）；全量冒烟 **426,139 ms，39 / 44 通过**，
  「Meting 在线音乐」**7,598 ms**、「播放书签库」**4,565 ms**、「播放书签」**8,381 ms**。
  全新便携载荷（647 文件 / 49 目录 / 253,258,367 B）静置后首次全量 **433,176 ms，39 / 44**，
  缩略图滚动 UI 最大停顿 145 ms；1.55.0 覆盖安装 / 卸载 / 重装 1.56.0 通过，产品文件
  647/647 与载荷一致，AppData **407 文件 / 149,437,372 B 零变化**。真实鼠标 / 高 DPI 人工
  观感与真实公共 LrcApi 逐字扩展未验；打包 / 安装明细与发行记录见
  [1.56.0计划.md](1.56.0计划.md) §7~§8。
  标签 `v1.56.0`（对象 `feb85dba`）→ `b7295d5`；GitHub Release id `504099623`（Latest），
  两个资产的服务端 digest 与本地一致、匿名 Range 均 206 / 2048 B。

## 76. 侧栏歌词升级、均衡器自定义预设与聆听统计（1.57.0）

### 76.1 侧栏歌词

- `Core/SidebarLyricsAppearance` 是字号 / 行距 / 卡拉 OK 开关的整份快照；设置新增
  `SidebarLyricsFontSize`（默认 10，8~24）、`SidebarLyricsLineGap`（默认 10，0~24 设计像素）、
  `SidebarLyricsKaraoke`（默认开），归 Lyrics 组，**7 组 / 107 项 → 7 组 / 110 项**。
  字号 / 行距只作用于 `Ui/LyricsView`，字体族仍由 `LyricsFontFamily` 推给侧栏与桌面歌词。
- `Ui/LyricsView` 在扫色开启时用 `Ui/KaraokeTextUnits` 共用字素簇 / 拉丁词边界分组，按活动粗体
  保守量宽、缓存折行与 UTF-16 区间；当前句组第一行按 `LyricsKaraoke.FillAt` 逐行裁切 / 覆画
  对比色，译文伴随行不扫，最后一句与纯文本不扫。关闭扫色或不同步时仍走原 `Measure + DrawText`。
  点击命中、滚动目标与行高共用同一份行数据。
- `Ui/SidebarLyricsAppearanceDialog` 用真实 `LyricsView` 的固定示例预览；确定才写设置，
  取消 / 恢复默认不改实际侧栏。入口是「视图 → 侧栏歌词外观…」和侧栏歌词右键菜单。
- 现有 33ms 帧计时器扩为桌面 / 侧栏共用：`ShouldRunDesktopLyricsKaraoke` 与
  `ShouldRunSidebarLyricsKaraoke` 任一为真才跑；侧栏可见性包含页签、面板显示与窗口最小化，
  `SidebarPanel.LyricsVisibilityChanged`、设置应用与 UI 节拍都会立即重算。不为侧栏另建计时器。

### 76.2 均衡器自定义预设

- `Core/EqualizerPresets.cs` 提供实例化 `EqualizerPresetStore`，独立文件 `equalizer-presets.json`
  v1：`id / name / preamp / amps[10] / updatedUtc`。上限 50 套、名称 1~40 字不区分大小写唯一、
  不能撞 VLC 自带内部名 / 显示名、增益 ±20 dB、文件 8 MiB。写操作全有或全无，损坏 / 未知版本 /
  超限只读。VLC 自带预置仍在 `EqualizerCatalog`，不动。
- 现有 `EqualizerState.PresetName` 对自定义套存 `custom:<id>`，曲线仍用 `Preamp / Amps`；因此
  预设文件丢了也能保持声音，只退回「自定义」显示。设置方案只带当前 `Equalizer` 曲线，不带库。
- `MainForm.EqualizerPresets` 持有库、刷新主菜单「自定义预设」子菜单与管理窗口；
  `Ui/EqualizerDialog` 的预置菜单混列内置 / 自定义并加「保存当前为预设…」「管理自定义预置…」。
  `Ui/EqualizerPresetNameDialog` 做名称输入，`Ui/EqualizerPresetManagerDialog` 做列表、改名、删除、
  导入、导出。保存 / 改名 / 删除 / 导入 / 导出立即写库，取消均衡器窗口不回滚；删除活跃预置
  不改曲线、不重载音频，只清名称引用；写失败不改内存或菜单。
- 导入整份严格校验后合并：同名同曲线跳过，同名不同曲线自动补 `(2)`…，撞 ID 重发，去重后
  超过 50 套整批拒绝；导出写同一 v1 形状并拒绝写到活文件。无新设置项、命令或依赖。

### 76.3 聆听统计与历史

- `Core/ListeningStats` 独立于 `history.json`，v1 文件包含全部累计 `totals`、按本地日期 `days`、
  按曲目 `tracks`；保留 5000 首曲目 / 3650 天明细，淘汰明细不改全部累计。完整路径（盘符 / UNC）
  才计入，音频和视频都算；URL / MRL 不计。写盘临时文件 + 原子替换，后台每 15 秒最多一次、
  首次计入 / 会话结束 / 清空各一次、退出同步；失败只保留脏标记并重试。
- `Core/ListeningStatsService` 负责会话：成功播放本地文件才开始；有效门槛
  `min(30 秒, 时长 ÷ 2)`（时长未知 30 秒），达到才记 1 次并补入此前已听时长；暂停 / 继续、
  seek / 倍速 / A-B 不另起，停止 / 播完 / 出错 / 换文件 / Replay / 重载结束会话。
  用单调时钟按 200ms UI 节拍累计实际播放时间（单次最多 1 秒），不用位置差值；跨本地午夜
  拆每日毫秒，次数记会话开始日；标题 / 歌手缺省回退文件名。
- `MainForm.ListeningStats` 在 UI 节拍和引擎状态 / 播完事件调用 `Sample` / `EndSession`，
  正常关闭和 Dispose 两条收尾都 `Flush`；启动把只读警告并入 `ReportLoadWarnings`。
  `Ui/ListeningStatsDialog` 是非模态单例：摘要（全部 / 今日 / 近 7 天）、曲目历史（搜索 /
  表头排序）、按日期与确认清空；只读时禁用清空并显示原因。菜单位于「文件 → 最近播放」之后。
  `Core/ListeningStatsView` 是搜索 / 排序纯逻辑。

### 76.4 不变项与测试

- 命令仍 37 条 / 38 个默认键；冒烟仍 39 个运行步骤 / 44 项检查；既有数据文件 / 缓存 / 书签 /
  Meting 收藏 / 设置方案结构与 `history.json` 不改；无新依赖或服务地址。Meting UA 升到
  `local-player/1.57`。
- 设置断言新增 3 项往返、夹范围、快照写回；侧栏歌词断言新增重复应用字号不累乘、行距生效、
  逐字 / 整行 / 译文 / 最后一句 / 关闭不重画、折行不拆代理对与组合字符、真实播放时帧计时器
  在暂停 / 切页 / 关扫色 / 停止时停、恢复后重启且不依赖桌面歌词在跑。
- 均衡器断言新增库存取 / 改名 / 删除 / 重名与自带预置碰撞 / 写失败 / 损坏只读 / 导出活文件 /
  导入幂等 / 同名补名 / 撞 ID / 满 50 套整批拒绝，窗口预置菜单、名称输入、管理窗口、主菜单
  应用与删除活跃预置保留曲线。
- 统计断言新增假时钟门槛 / 暂停 / 继续 / 结束 / 短曲目 / 重播、网络与光盘不计、跨午夜拆账、
  5000 / 3650 淘汰不动总额、只读不覆盖、落盘重载、清空；窗口摘要 / 筛选 / 刷新 / 只读；
  真实主窗体 WAV 计入且清空不影响旧最近播放。测试并入既有步骤，运行步骤数不变。
- 13 条定向变异全部按预期变红并逐字节还原；首次无效的门槛与网络变异已修正后单独复跑，
  完整命中句子见 [1.57.0计划.md](1.57.0计划.md) §5。最终 `release-check` **445 秒全绿**，
  全量冒烟 **433,702 ms，39 / 44**，主工程 Debug / Release 与冒烟 Debug 均 0 警告 0 错误，
  `docs-check` 通过。
- 便携包 **100,340,737 B**、安装包 **62,386,757 B**；全新便携载荷全量 **447,479 ms，39 / 44**。
  1.56.0 → 1.57.0 覆盖安装、卸载、重装通过，647 个产品文件与原始载荷逐文件一致，AppData
  269 文件 / 84,835,255 B 全程零变化；本机最终安装
  `1.57.0+ec7cc327585a91d9fcf29aaa17ce7d6b3f91f585`。明细见计划 §7。
- 标签 `v1.57.0`（对象 `818a53ae`）→ `9d8d7ad`，GitHub Release id `506457625`（Latest）；
  两个资产的服务端 SHA256 与本地一致，匿名 Range 均 206 / 2048 B，首 2048 字节哈希一致。
  发版前漏洞扫描当前源下没有易受攻击的包。
- 本轮未做真实公共服务的兼容性复查、真实鼠标 / 高 DPI 人工观感；统计不做逐次流水 / 迁移 /
  导出，预置库不做自动更新 / 方案打包。发行记录见计划 §9。

## 77. 数据备份与恢复、侧栏歌词配色（1.58.0）

### 77.1 备份容器与脱敏

- `Core/UserDataBackup` 登记七类用户数据：设置与字体、歌单库、历史、书签、Meting 收藏、
  均衡器预设、聆听统计。它不解析各领域文件，只按原始字节打包；设置与方案例外，必须先解析
  JSON 并移除 `LrcApiToken` / `RecentStreams` / `MetingBaseUrl` 才能进入归档。
- 外层是可检查的 ZIP：`manifest.json` 记格式、版本、程序版本、创建时间、类别以及每个载荷的
  相对路径、长度、SHA256；载荷在 `payload/`。上限 512 MiB 压缩 / 1 GiB 解压 / 10,000 条目 /
  单文件 256 MiB。创建先临时文件再改名；清单校验拒绝未知版本、重名、路径穿越、额外条目和
  不匹配的实际字节。单文件类别不存在时不是空文件类别。
- 现有各领域文件版本全部不变。恢复按类别整体替换，不做领域合并；当前多出的方案、歌单等会
  被移除，缓存 / 日志 / 会话草稿 / 回收站 / 旧版本本来就不属于备份对象。

### 77.2 下次启动的事务边界

- `UserDataBackupRestore.TryStage` 只在完整校验后把所选载荷解到 `恢复暂存`，计划包含每个
  暂存文件的长度与哈希。`Program.Main` 在拿到单实例之后、`MainForm` 读取设置之前调用
  `ApplyPendingOnStartup`；窗口存活期间不替换数据，因此不会和后台历史 / 统计写入或关闭收尾冲突。
- 启动应用先再次校验暂存哈希，创建脱敏的自动安全备份到 `备份\`（保留最近三份；失败则取消）；
  在数据目录写原始回滚副本，再写 `applying` 标记并按类别替换文件 / 目录。成功写 `committed`
  后清理；异常按同一份目标清单和回滚副本还原全部已替换对象。中断后下次启动只会回滚或收尾，
  不会把半恢复数据当正常数据加载。设置恢复后仅把本机原有三个服务字段原样写回，方案不带。
- `恢复结果.json` 是一次性报告，由主窗口 `OnShown` 取走。界面只负责预览、暂存、取消、
  提示重启与退出；恢复逻辑全部在核心层，可在独立数据目录中测试。

### 77.3 侧栏歌词颜色

- `SidebarLyricsAppearance` 新增 `ActiveColor` / `IdleColor` / `KaraokeColor`，设置归 Lyrics 组，
  共 **7 组 / 113 项**。前两项空为跟随主题；已唱色 `auto` 用 `DesktopLyricsColors.AutoHighlightRgb`
  按当前有效主句色与主题 PlayingFore 取对比色，自定义值是规范化的 `#RRGGBB`。自定义主句色
  同时驱动原来的 38 alpha 高亮底，悬停与提示仍走主题。
- `LyricsView` 同时保存主题调色板与三项外观覆盖，换主题只更新跟随项；原排版、扫色边界与
  共享帧计时器不动。现有外观窗加入三行选择 / 恢复按钮与对比、同色提示，继续用真实控件预览。

### 77.4 验证

- 第 8 项扩充设置往返 / 非法颜色回退与备份七类往返：设置和方案脱敏、当前凭据保留、
  按类别替换不动未选项、自动留底、一次性结果、越界 / 错哈希 / 截断与暂存篡改拒绝、
  安全备份失败不应用、模拟中断后先回滚。
- 第 9 项扩充三项绘制颜色、跟随主题与自定义隔离、已唱色自动对比、真实预览及低对比提示。
  断言并入既有步骤，仍 39 个运行步骤 / 44 项检查。
- 8 条定向变异全部按预期变红并逐字节还原（脱敏、本机凭据保留、按类别替换、失败回滚、
  暂存不立即应用、自定义主句色、自动已唱对比色、低对比提示）；最终 `release-check`
  **440 秒全绿**，全量冒烟 **431,243 ms，39 / 44**，主工程 Debug / Release 与冒烟 Debug
  均 0 警告 0 错误。完整命中见 [1.58.0计划.md](1.58.0计划.md) §5。
- 便携包 **100,356,832 B**、安装包 **62,400,785 B**；全新便携载荷全量 **450,456 ms，
  39 / 44**。1.57.0 → 1.58.0 覆盖安装、卸载、重装通过，647 个产品文件与原始载荷逐文件一致，
  AppData 268 文件 / 84,200,581 B 全程零变化；本机最终安装
  `1.58.0+64b32b446c316153ee5df4ff91bfa409020406e9`。明细见计划 §6。
- 标签 `v1.58.0`（对象 `df3777b9`）→ `96645af`，GitHub Release id `507601782`（Latest）；
  两个资产的服务端 SHA256 与本地一致，匿名 Range 均 206 / 2048 B，首 2048 字节哈希一致。
  发版前漏洞扫描当前源下没有易受攻击的包。
- 未做真实鼠标取色器 / 高 DPI 人工观感；不做云同步、加密、定时备份、增量或合并恢复。

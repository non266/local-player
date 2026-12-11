using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using 播放器.Core;
using 播放器.Ui;
using LyricHit = 播放器.Core.LrcApi.LyricHit;

namespace 播放器
{
    /// <summary>
    /// 在线歌词与封面（LrcAPI）。
    /// <para>
    /// 本地那一套找完之后才轮到它：外挂 <c>.lrc</c>、内嵌标签、同名 <c>.txt</c> 都没有歌词，
    /// 或者文件里没有内嵌封面、目录里也没有 <c>cover.jpg</c> 之类，
    /// 才按"曲名 + 专辑 + 歌手"去 <see cref="LrcApi"/> 上要一份。
    /// </para>
    /// <para>
    /// 1.20.0 起结果落进数据目录的 <c>online-cache</c>（重启仍可用）；1.38.0 起
    /// **手选歌词**额外带标记，下次加载压过本地 <c>.lrc</c> / 内嵌歌词，直到用户点
    /// 「改回本地歌词」。程序仍然不会往用户的音乐目录里丢文件。
    /// </para>
    /// <para>
    /// 网络请求全部是异步的：切歌时取消上一个还在飞的请求，结果回来时再核对
    /// "这首还是不是当前这首"，避免慢请求把用户已经切走的歌词糊到新歌上。
    /// </para>
    /// </summary>
    public partial class MainForm : IOnlineLookupHost
    {
        /// <summary>菜单项用它认领自己的身份（和桌面歌词那一套同样的做法）。</summary>
        private const string OnlineLookupEnabledTag = "online-lookup-enabled";

        private const string OnlineLookupAddressTag = "online-lookup-address";

        private const string OnlineLookupTokenTag = "online-lookup-token";

        private const string OnlineLookupRelookupTag = "online-lookup-relookup";

        private const string OnlineLookupChooseTag = "online-lookup-choose";

        private const string OnlineLookupSearchTag = "online-lookup-search";

        private const string OnlineLookupUseLocalTag = "online-lookup-use-local";

        private const string OnlineLookupUseLocalCoverTag = "online-lookup-use-local-cover";

        private const string OnlineLookupClearCacheTag = "online-lookup-clear-cache";

        /// <summary>
        /// 在线歌词与封面的磁盘缓存（1.20.0）：重启之后同一首不用再联网。
        /// <para>放在数据目录下（<c>%AppData%\播放器\online-cache</c>），跟着
        /// <c>播放器_DATA_DIR</c> 走，所以冒烟测试天然隔离在自己的临时目录里。</para>
        /// </summary>
        private readonly OnlineCache _onlineCache =
            new OnlineCache(Path.Combine(AppSettings.SettingsDirectory, "online-cache"));

        /// <summary>
        /// 在线歌词与封面：会话缓存、要不要联网、取消、请求编排都在它里面
        /// （见 <see cref="OnlineLyricsService"/>）。窗体只负责菜单、对话框和"把结果画出来"。
        /// </summary>
        private readonly OnlineLyricsService _online;

        /// <summary>
        /// 只读入口，给冒烟测试用（主工程里有 <c>InternalsVisibleTo("SmokeTest")</c>）。
        /// <para>
        /// 测试原来靠反射去清 <c>_onlineLyricsCache</c> / <c>_onlineCoverCache</c>
        /// （"假装这次运行还没取过"），现在直接调 <c>Clear()</c>。测试只读 / 只清缓存。
        /// </para>
        /// </summary>
        internal OnlineLyricsService Online => _online;

        /// <summary>磁盘缓存的只读入口（冒烟测试用它核对"落盘了没有、清空有没有清掉"）。</summary>
        internal OnlineCache OnlineCache => _onlineCache;

        private ToolStripMenuItem? _menuOnlineLookup;
        private ToolStripMenuItem? _menuOnlineLookupEnabled;
        private ToolStripMenuItem? _menuOnlineLookupLyrics;
        private ToolStripMenuItem? _menuOnlineLookupCover;
        private ToolStripMenuItem? _menuOnlineLookupChoose;
        private ToolStripMenuItem? _menuOnlineLookupSearch;
        private ToolStripMenuItem? _menuOnlineLookupUseLocal;
        private ToolStripMenuItem? _menuOnlineLookupUseLocalCover;
        private ToolStripMenuItem? _menuOnlineLookupRelookup;
        private ToolStripMenuItem? _menuOnlineLookupClearCache;

        /// <summary>只读入口：视图菜单里的「在线歌词与封面」（给冒烟测试用）。</summary>
        internal ToolStripMenuItem? MenuOnlineLookup => _menuOnlineLookup;

        /// <summary>只读入口：候选手选项（给冒烟测试用）。</summary>
        internal ToolStripMenuItem? MenuOnlineLookupChoose => _menuOnlineLookupChoose;

        /// <summary>只读入口：按歌名 / 歌手搜索（给冒烟测试用）。</summary>
        internal ToolStripMenuItem? MenuOnlineLookupSearch => _menuOnlineLookupSearch;

        /// <summary>只读入口：改回本地歌词（给冒烟测试用）。</summary>
        internal ToolStripMenuItem? MenuOnlineLookupUseLocal => _menuOnlineLookupUseLocal;

        /// <summary>只读入口：改回本地封面（给冒烟测试用）。</summary>
        internal ToolStripMenuItem? MenuOnlineLookupUseLocalCover => _menuOnlineLookupUseLocalCover;

        // =====================================================================
        // 菜单
        // =====================================================================

        private void ConfigureOnlineLookupMenu()
        {
            _menuOnlineLookup = new ToolStripMenuItem("在线歌词与封面(&O)");

            _menuOnlineLookupEnabled = new ToolStripMenuItem("自动获取（本地没有时）")
            {
                CheckOnClick = true,
                Tag = OnlineLookupEnabledTag
            };

            _menuOnlineLookupEnabled.Click +=
                (s, e) => SetOnlineLookupEnabled(_menuOnlineLookupEnabled.Checked);

            _menuOnlineLookupLyrics = new ToolStripMenuItem("获取当前曲目的歌词");
            _menuOnlineLookupLyrics.Click += (s, e) => LookupCurrentTrackOnline(lyrics: true, cover: false);

            _menuOnlineLookupCover = new ToolStripMenuItem("获取当前曲目的封面");
            _menuOnlineLookupCover.Click += (s, e) => LookupCurrentTrackOnline(lyrics: false, cover: true);

            // 1.36.0：自动挑的那条不对时，从服务端返回的候选里自己选。
            _menuOnlineLookupChoose = new ToolStripMenuItem("从候选里手选…")
            {
                Name = "menuOnlineLookupChoose",
                Tag = OnlineLookupChooseTag,
                ToolTipText = "自动挑的那条不对时，从服务端返回的候选里自己选；可只换歌词或只换封面"
            };
            _menuOnlineLookupChoose.Click += (s, e) => _ = ChooseOnlineCandidateAsync();

            // 1.40.0：标签里的曲名 / 歌手不对时，改一改再搜（仍按手选缓存）。
            _menuOnlineLookupSearch = new ToolStripMenuItem("按歌名 / 歌手搜索…")
            {
                Name = "menuOnlineLookupSearch",
                Tag = OnlineLookupSearchTag,
                ToolTipText = "标签里的曲名 / 歌手不对时，改一改再搜；选中结果仍按手选缓存"
            };
            _menuOnlineLookupSearch.Click += (s, e) => _ = SearchOnlineCandidateByQueryAsync();

            // 1.38.0：手选歌词会压过本地；这里给一条改回本地的路。
            _menuOnlineLookupUseLocal = new ToolStripMenuItem("改回本地歌词")
            {
                Name = "menuOnlineLookupUseLocal",
                Tag = OnlineLookupUseLocalTag,
                ToolTipText = "取消这一首的手选歌词，重新使用本地 .lrc / 内嵌歌词；封面不动"
            };
            _menuOnlineLookupUseLocal.Click += (s, e) => UseLocalLyrics();

            // 1.39.0：手选封面也会压过本地；这里给一条改回本地的路。
            _menuOnlineLookupUseLocalCover = new ToolStripMenuItem("改回本地封面")
            {
                Name = "menuOnlineLookupUseLocalCover",
                Tag = OnlineLookupUseLocalCoverTag,
                ToolTipText = "取消这一首的手选封面，重新使用本地内嵌 / 外挂封面；歌词不动"
            };
            _menuOnlineLookupUseLocalCover.Click += (s, e) => UseLocalCover();

            // 1.20.0：磁盘缓存有了"旧"的可能（挑错了版本、服务端换了内容），得给一条重来的路
            _menuOnlineLookupRelookup = new ToolStripMenuItem("重新获取当前曲目（忽略缓存）")
            {
                Tag = OnlineLookupRelookupTag
            };
            _menuOnlineLookupRelookup.Click += (s, e) => RelookupCurrentTrackIgnoringCache();

            _menuOnlineLookupClearCache = new ToolStripMenuItem("清空在线缓存…")
            {
                Tag = OnlineLookupClearCacheTag
            };
            _menuOnlineLookupClearCache.Click += (s, e) => ClearOnlineCache(confirm: true);

            var address = new ToolStripMenuItem("服务地址…") { Tag = OnlineLookupAddressTag };
            address.Click += (s, e) => EditLrcApiBaseUrl();

            // 服务端开了鉴权就必须填这个，否则封面接口一律 401
            var token = new ToolStripMenuItem("鉴权密钥…") { Tag = OnlineLookupTokenTag };
            token.Click += (s, e) => EditLrcApiToken();

            _menuOnlineLookup.DropDownOpening += (s, e) => RefreshOnlineLookupMenu();

            _menuOnlineLookup.DropDownItems.Add(_menuOnlineLookupEnabled);
            _menuOnlineLookup.DropDownItems.Add(new ToolStripSeparator());
            _menuOnlineLookup.DropDownItems.Add(_menuOnlineLookupLyrics);
            _menuOnlineLookup.DropDownItems.Add(_menuOnlineLookupCover);
            _menuOnlineLookup.DropDownItems.Add(_menuOnlineLookupChoose);
            _menuOnlineLookup.DropDownItems.Add(_menuOnlineLookupSearch);
            _menuOnlineLookup.DropDownItems.Add(_menuOnlineLookupUseLocal);
            _menuOnlineLookup.DropDownItems.Add(_menuOnlineLookupUseLocalCover);
            _menuOnlineLookup.DropDownItems.Add(_menuOnlineLookupRelookup);
            _menuOnlineLookup.DropDownItems.Add(_menuOnlineLookupClearCache);
            _menuOnlineLookup.DropDownItems.Add(new ToolStripSeparator());
            _menuOnlineLookup.DropDownItems.Add(address);
            _menuOnlineLookup.DropDownItems.Add(token);

            InsertOnlineLookupMenu();
            RefreshOnlineLookupMenu();
        }

        /// <summary>插在「桌面歌词」之后：都属于"内容从哪来"这一类。</summary>
        private void InsertOnlineLookupMenu()
        {
            if (_menuOnlineLookup == null) return;

            var index = _menuDesktopLyrics == null ? -1 : menuView.DropDownItems.IndexOf(_menuDesktopLyrics);

            if (index < 0) menuView.DropDownItems.Add(_menuOnlineLookup);
            else menuView.DropDownItems.Insert(index + 1, _menuOnlineLookup);
        }

        internal void RefreshOnlineLookupMenu()
        {
            var configured = LrcApi.LooksLikeBaseUrl(_settings.LrcApiBaseUrl);
            var hasMedia = !string.IsNullOrEmpty(_track.Path);
            var isVideo = hasMedia && IsVideoMedia(_track.Path);
            var isMeting = hasMedia && IsMetingTrack(_track.Path);
            var isLocal = hasMedia && !isVideo && !isMeting &&
                          !MediaFormats.IsStreamUri(_track.Path);

            if (_menuOnlineLookupEnabled != null)
            {
                _menuOnlineLookupEnabled.Checked = _settings.OnlineLookup;

                // 为什么没得自动查，直接写在菜单项上
                _menuOnlineLookupEnabled.Text = isVideo
                    ? "自动获取（视频不查歌词与封面）"
                    : isMeting
                        ? "自动获取（Meting 条目：封面 / 歌词）"
                        : configured
                            ? "自动获取（本地没有时）"
                            : "自动获取（本地文件需要先填服务地址）";
            }

            // 视频连手动都不查：电影名搜出来的歌词多半是另一首歌的。
            // 1.42.0：Meting 条目可以取封面 / 歌词，但不能走 LrcApi 的候选搜索。
            var canFetchFromSource = hasMedia && !isVideo && (isLocal || isMeting);
            var canSearch = hasMedia && !isVideo && isLocal;

            if (_menuOnlineLookupLyrics != null) _menuOnlineLookupLyrics.Enabled = canFetchFromSource;
            if (_menuOnlineLookupCover != null) _menuOnlineLookupCover.Enabled = canFetchFromSource;
            if (_menuOnlineLookupChoose != null) _menuOnlineLookupChoose.Enabled = canSearch;
            if (_menuOnlineLookupSearch != null) _menuOnlineLookupSearch.Enabled = canSearch;
            if (_menuOnlineLookupRelookup != null) _menuOnlineLookupRelookup.Enabled = canFetchFromSource;

            if (_menuOnlineLookupUseLocal != null)
            {
                var hasManual = isLocal && _online.HasManualLyrics(_track.Path ?? string.Empty);
                _menuOnlineLookupUseLocal.Enabled = hasManual;
                _menuOnlineLookupUseLocal.Text = hasManual
                    ? "改回本地歌词（当前用手选缓存）"
                    : "改回本地歌词（当前没有手选）";
            }

            if (_menuOnlineLookupUseLocalCover != null)
            {
                var hasManualCover = isLocal && _online.HasManualCover(_track.Path ?? string.Empty);
                _menuOnlineLookupUseLocalCover.Enabled = hasManualCover;
                _menuOnlineLookupUseLocalCover.Text = hasManualCover
                    ? "改回本地封面（当前用手选缓存）"
                    : "改回本地封面（当前没有手选）";
            }

            if (_menuOnlineLookupClearCache != null)
            {
                var count = _online.CachedCount;

                // 本来是空的就置灰：点一下什么都不发生，不如直接说明
                _menuOnlineLookupClearCache.Enabled = count > 0;
                _menuOnlineLookupClearCache.Text = count > 0
                    ? "清空在线缓存（" + count + " 条 · " + FormatCacheSize(_online.CachedBytes) + "）…"
                    : "清空在线缓存（现在是空的）";
            }

            foreach (var item in _menuOnlineLookup?.DropDownItems.OfType<ToolStripMenuItem>() ?? Enumerable.Empty<ToolStripMenuItem>())
            {
                var tag = item.Tag as string;

                if (tag == OnlineLookupAddressTag)
                {
                    // 地址直接写在菜单上：一眼能看到自己填的是什么、填没填
                    item.Text = configured
                        ? "服务地址：" + LrcApi.NormalizeBaseUrl(_settings.LrcApiBaseUrl) + "…"
                        : "服务地址：未填写（点这里填）…";
                }
                else if (tag == OnlineLookupTokenTag)
                {
                    // 密钥只显示"填没填"，绝不回显内容
                    var hasToken = LrcApi.NormalizeToken(_settings.LrcApiToken) != null;

                    item.Text = hasToken ? "鉴权密钥：已设置（点这里改）…" : "鉴权密钥：未设置（需要鉴权的服务必填）…";
                }
            }
        }

        private void SetOnlineLookupEnabled(bool enabled)
        {
            var isMeting = IsMetingTrack(_track.Path);

            if (enabled && !LrcApi.LooksLikeBaseUrl(_settings.LrcApiBaseUrl) && !isMeting)
            {
                // 开了自动获取却没有地址 → 直接把填地址的对话框弹出来。
                // 让用户自己按了确定才算数：程序不会替他挑一个服务。
                SetStatus("先填一个 LrcApi 服务地址，才能在线获取歌词与封面");
                EditLrcApiBaseUrl();

                if (!LrcApi.LooksLikeBaseUrl(_settings.LrcApiBaseUrl))
                {
                    _settings.OnlineLookup = false;
                    RefreshOnlineLookupMenu();
                    SetStatus("已取消：在线歌词与封面需要先填服务地址");
                    return;
                }
            }

            _settings.OnlineLookup = enabled;
            RefreshOnlineLookupMenu();

            if (!enabled)
            {
                _online.Cancel();
                CancelMetingMediaLookup();
                SetStatus("已关闭在线歌词与封面");
                return;
            }

            SetStatus(isMeting
                ? "已开启在线歌词与封面（Meting 条目从 Meting 取；本地文件仍需 LrcApi 地址）"
                : "已开启在线歌词与封面（本地没有时自动到 " + LrcApi.NormalizeBaseUrl(_settings.LrcApiBaseUrl) + " 查）");

            // 打开开关就顺手给当前这首补一次
            LookupCurrentTrackOnline(lyrics: true, cover: true, silent: true);
        }

        private void EditLrcApiBaseUrl()
        {
            var current = LrcApi.NormalizeBaseUrl(_settings.LrcApiBaseUrl);

            var entered = InputDialog.Show(
                this,
                "LrcApi 服务地址",
                "自己跑一个 LrcAPI（或用它提供的服务），把地址填在这里，例如：\n"
                + "    http://127.0.0.1:28883\n"
                + "    https://api.lrc.cx\n"
                + "程序不会替你选服务，填哪个就用哪个：",
                current);

            if (entered == null) return;

            var normalized = LrcApi.NormalizeBaseUrl(entered);

            if (normalized.Length == 0)
            {
                _settings.LrcApiBaseUrl = string.Empty;
                RefreshOnlineLookupMenu();
                SetStatus("已清空歌词服务地址（在线获取需要先填一个）");
                return;
            }

            if (!LrcApi.LooksLikeBaseUrl(normalized))
            {
                RefreshOnlineLookupMenu();
                SetStatus("这个地址看起来不对（要 http:// 或 https:// 开头）：" + normalized);
                return;
            }

            _settings.LrcApiBaseUrl = normalized;
            RefreshOnlineLookupMenu();

            SetStatus("歌词服务地址：" + normalized);

            // 刚填好地址，顺手按当前曲目试一次，省得用户再点一次菜单
            if (_settings.OnlineLookup) LookupCurrentTrackOnline(lyrics: true, cover: true, silent: true);
        }

        /// <summary>
        /// 填 / 改 / 清空 LrcApi 的鉴权密钥。
        /// <para>
        /// 密钥是"服务端开了鉴权才需要"的，所以这里不强制：留空就等于不带 Authorization 头。
        /// 输入框用掩码显示，状态栏也只说"已设置 / 已清空"，不回显内容。
        /// </para>
        /// </summary>
        private void EditLrcApiToken()
        {
            var current = LrcApi.NormalizeToken(_settings.LrcApiToken) ?? string.Empty;

            var entered = InputDialog.Show(
                this,
                "LrcApi 鉴权密钥",
                "服务端开了鉴权时，把密钥填在这里（会作为 Authorization 请求头发给这台服务）。\n"
                + "留空表示不用鉴权。密钥只发给上面填的那个地址，不会跟着封面图片发到别处：\n",
                current,
                mask: true);

            if (entered == null) return;

            _settings.LrcApiToken = LrcApi.NormalizeToken(entered) ?? string.Empty;
            RefreshOnlineLookupMenu();

            SetStatus(_settings.LrcApiToken.Length == 0
                ? "已清空 LrcApi 鉴权密钥（需要鉴权的服务会取不到封面）"
                : "已设置 LrcApi 鉴权密钥（不显示内容）");

            if (_settings.OnlineLookup) LookupCurrentTrackOnline(lyrics: false, cover: true, silent: true);
        }

        // =====================================================================
        // 手选候选（1.36.0）
        // =====================================================================

        /// <summary>
        /// 「从候选里手选…」：搜索、让用户选、应用选中的歌词 / 封面。
        /// <para>
        /// 自动路径的 <see cref="LookupCurrentTrackOnline"/> 一行不改；这里只在用户明确
        /// 要求时走批量搜索，并把服务端返回的候选原样交给窗口。
        /// </para>
        /// </summary>
        private async Task ChooseOnlineCandidateAsync()
        {
            try
            {
                await ChooseOnlineCandidateCoreAsync();
            }
            catch (Exception ex)
            {
                if (!IsDisposed) SetStatus("在线候选失败：" + ex.Message);
            }
        }

        private async Task ChooseOnlineCandidateCoreAsync()
        {
            if (!TryGetOnlineCandidatePath(out var path)) return;

            var endpoint = CurrentOnlineEndpoint();

            if (!endpoint.IsConfigured)
            {
                SetStatus("先填一个 LrcApi 服务地址，才能搜索候选（视图 → 在线歌词与封面 → 服务地址…）");
                return;
            }

            var request = BuildOnlineLookupRequest(path, _track.Tags);

            await RunOnlineCandidateSearchAsync(
                path, request, "正在从 LrcApi 搜索候选…", endpoint);
        }

        /// <summary>
        /// 「按歌名 / 歌手搜索…」（1.40.0）：先让用户改查询，再走与候选入口相同的搜索 / 选择 / 应用。
        /// <para>只改这一次搜索用的词；不改文件标签、不写查询历史。</para>
        /// </summary>
        private async Task SearchOnlineCandidateByQueryAsync()
        {
            try
            {
                await SearchOnlineCandidateByQueryCoreAsync();
            }
            catch (Exception ex)
            {
                if (!IsDisposed) SetStatus("在线候选搜索失败：" + ex.Message);
            }
        }

        private async Task SearchOnlineCandidateByQueryCoreAsync()
        {
            if (!TryGetOnlineCandidatePath(out var path)) return;

            var endpoint = CurrentOnlineEndpoint();

            if (!endpoint.IsConfigured)
            {
                SetStatus("先填一个 LrcApi 服务地址，才能手动搜索（视图 → 在线歌词与封面 → 服务地址…）");
                return;
            }

            var fallbackTitle = Path.GetFileNameWithoutExtension(path);
            var defaults = OnlineSearchQuery.FromTags(
                _track.Tags.Title, _track.Tags.Album, _track.Tags.Artist, fallbackTitle);

            var query = OnlineSearchDialog.Show(
                this, _palette, defaults.Title, defaults.Album, defaults.Artist);

            if (query == null)
            {
                SetStatus("已取消搜索，在线歌词与封面没有变");
                return;
            }

            if (IsDisposed || !IsHandleCreated) return;

            if (!string.Equals(path, _track.Path, StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("已经切到别的曲目，这次搜索作废");
                return;
            }

            var request = new OnlineLookupRequest(
                path,
                query.Title,
                query.Album,
                query.Artist,
                lyrics: true,
                cover: true,
                silent: false);

            await RunOnlineCandidateSearchAsync(
                path, request, $"正在按「{query.Describe}」搜索 LrcApi 候选…", endpoint);
        }

        /// <summary>
        /// 候选搜索的共用流程：搜索、成功/失败说明、排名、候选窗口、应用。
        /// 自动候选入口和手动查询入口只有 <paramref name="request"/> 与状态文案不同。
        /// </summary>
        private async Task RunOnlineCandidateSearchAsync(
            string path,
            OnlineLookupRequest request,
            string searchingStatus,
            LrcApi.Endpoint endpoint)
        {
            SetStatus(searchingStatus);

            LrcApi.Result<IReadOnlyList<LyricHit>> result;

            try
            {
                result = await _online.SearchCandidatesAsync(request, endpoint);
            }
            catch (Exception ex)
            {
                SetStatus("在线候选搜索失败：" + ex.Message);
                return;
            }

            if (IsDisposed || !IsHandleCreated) return;

            if (!string.Equals(path, _track.Path, StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("已经切到别的曲目，这次候选搜索作废");
                return;
            }

            if (!result.Ok || result.Value is null)
            {
                SetStatus("在线候选：" + result.Message);
                return;
            }

            var ranked = result.Value
                .Where(hit => LrcApi.LooksLikeLyrics(hit.Lyrics) ||
                              !string.IsNullOrWhiteSpace(hit.CoverUrl))
                .Select((hit, index) => (Hit: hit, Index: index,
                    Score: LrcApi.ScoreHit(hit, request.Title, request.Artist)))
                .OrderByDescending(item => item.Score)
                .ThenBy(item => item.Index)
                .Select(item => item.Hit)
                .ToList();

            if (ranked.Count == 0)
            {
                SetStatus($"按「{DescribeRequest(request)}」没有返回可用的歌词 / 封面候选");
                return;
            }

            var total = ranked.Count;
            var displayed = ranked.Take(100).ToList();

            var choice = OnlineCandidateDialog.Show(
                this,
                _palette,
                request.Title,
                request.Artist,
                displayed,
                HasCurrentCover(path),
                endpoint.BaseUrl,
                total);

            if (choice == null)
            {
                SetStatus("已取消选择，在线歌词与封面没有变");
                return;
            }

            await ApplyOnlineCandidateAsync(
                path, choice.Hit, choice.UseLyrics, choice.UseCover, endpoint);
        }

        private static string DescribeRequest(OnlineLookupRequest request)
        {
            var parts = new[] { request.Title, request.Album, request.Artist }
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value!.Trim())
                .ToList();

            return parts.Count == 0 ? "未填写" : string.Join(" / ", parts);
        }

        /// <summary>
        /// 应用一条手选候选。歌词先落、封面后下载；封面失败不回滚歌词。
        /// 返回是否至少应用了歌词或封面中的一样。
        /// </summary>
        internal async Task<bool> ApplyOnlineCandidateAsync(
            string path,
            LyricHit hit,
            bool useLyrics,
            bool useCover,
            LrcApi.Endpoint endpoint)
        {
            if (IsDisposed || !IsHandleCreated) return false;

            if (!string.Equals(path, _track.Path, StringComparison.OrdinalIgnoreCase))
            {
                SetStatus("已经切到别的曲目，这次选择没有应用");
                return false;
            }

            var appliedLyrics = false;
            var appliedCover = false;
            var lyricsCount = 0;
            var coverBytes = 0;
            var coverTooLarge = false;
            var coverDownloadFailed = false;
            string? coverError = null;
            string? lyricsError = null;

            if (useLyrics)
            {
                var document = LrcApi.ParseHitLyrics(hit);

                if (document == null)
                {
                    lyricsError = "这条候选没有可用的歌词";
                    SetStatus(lyricsError);
                }
                else
                {
                    _online.StoreLyrics(path, document, manual: true);
                    ApplyOnlineLyrics(path, document, "在线歌词（手动选择）");

                    lyricsCount = CountLyricsLines(document);
                    appliedLyrics = true;
                }
            }

            if (useCover)
            {
                if (string.IsNullOrWhiteSpace(hit.CoverUrl))
                {
                    coverError = "这条候选没有封面地址";
                }
                else
                {
                    SetStatus("正在下载候选封面…");

                    var image = await LrcApi.DownloadCoverAsync(hit.CoverUrl, endpoint);

                    if (IsDisposed || !IsHandleCreated) return appliedLyrics;

                    if (!string.Equals(path, _track.Path, StringComparison.OrdinalIgnoreCase))
                    {
                        SetStatus("已经切到别的曲目，封面没有应用");
                        return appliedLyrics;
                    }

                    if (image.Ok && image.Value != null && LrcApi.LooksLikeImage(image.Value))
                    {
                        coverBytes = image.Value.Length;
                        coverTooLarge = coverBytes > OnlineCache.MaximumCoverBytes;

                        _online.StoreCover(path, image.Value, LrcApi.ImageMimeType(image.Value), manual: true);
                        ApplyOnlineCover(path, image.Value, LrcApi.ImageMimeType(image.Value),
                            "在线封面（手动选择）");
                        appliedCover = true;
                    }
                    else
                    {
                        coverDownloadFailed = true;
                        coverError = image.Message;
                    }
                }
            }

            RefreshOnlineLookupMenu();

            if (appliedLyrics && appliedCover)
            {
                SetStatus($"已使用手选歌词（{lyricsCount} 行）和封面（{FormatSize(coverBytes)}）"
                          + (coverTooLarge ? "；封面超过 4 MB，没有写入磁盘缓存" : string.Empty)
                          + "；下次打开这首歌仍会使用这两条，要改回本地用「改回本地歌词」/「改回本地封面」");
            }
            else if (appliedLyrics)
            {
                SetStatus($"已使用手选歌词（{lyricsCount} 行）"
                          + (coverError == null
                              ? string.Empty
                              : (coverDownloadFailed ? "；封面下载失败：" : "；封面没有换：") + coverError)
                          + (coverTooLarge ? "；封面超过 4 MB，没有写入磁盘缓存" : string.Empty)
                          + "；下次打开这首歌仍会使用这条，要改回本地用「改回本地歌词」");
            }
            else if (appliedCover)
            {
                SetStatus($"已使用手选封面（{FormatSize(coverBytes)}）"
                          + (lyricsError == null ? string.Empty : "；歌词没有换：" + lyricsError)
                          + (coverTooLarge ? "；封面超过 4 MB，没有写入磁盘缓存" : string.Empty)
                          + "；下次打开这首歌仍会使用这条，要改回本地用「改回本地封面」");
            }
            else
            {
                SetStatus("手选没有可应用的内容："
                          + (lyricsError ?? coverError ?? "没有勾选歌词或封面"));
            }

            return appliedLyrics || appliedCover;
        }

        /// <summary>
        /// 「改回本地歌词」（1.38.0）：清掉这一首的手选标记，重新读本地 `.lrc` / 内嵌歌词。
        /// <para>只清歌词，封面缓存不动；不联网。</para>
        /// </summary>
        internal bool UseLocalLyrics()
        {
            var path = _track.Path;

            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                SetStatus("当前没有可查询的本地曲目");
                return false;
            }

            if (!_online.HasManualLyrics(path))
            {
                SetStatus("当前这首歌没有手选歌词，本来用的就是本地歌词");
                return false;
            }

            _online.ClearLyricsEntry(path);

            var local = LyricsLoader.Load(path, _track.Tags);
            ApplyMetadata(path, _track.Tags, local, allowOnlineLookup: false);
            RefreshOnlineLookupMenu();

            SetStatus(local.IsEmpty
                ? "已取消手选歌词；本地没有歌词"
                : $"已改回本地歌词（{local.Lines.Count} 行）");

            return true;
        }

        /// <summary>给冒烟测试用：走真实的「改回本地」路径。</summary>
        internal bool UseLocalLyricsForTest() => UseLocalLyrics();

        /// <summary>
        /// 「改回本地封面」（1.39.0）：清掉这一首的手选封面，重新读本地内嵌 / 外挂封面。
        /// <para>只清封面，歌词与手选歌词标记不动；不联网。</para>
        /// </summary>
        internal bool UseLocalCover()
        {
            var path = _track.Path;

            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                SetStatus("当前没有可查询的本地曲目");
                return false;
            }

            if (!_online.HasManualCover(path))
            {
                SetStatus("当前这首歌没有手选封面，本来用的就是本地封面");
                return false;
            }

            _online.ClearCoverEntry(path);

            var tags = TagReader.Read(path);
            ApplyMetadata(path, tags, _track.Lyrics, allowOnlineLookup: false);
            RefreshOnlineLookupMenu();

            SetStatus(tags.HasCoverArt
                ? "已改回本地封面"
                : "已取消手选封面；本地没有封面，显示类型图标");

            return true;
        }

        /// <summary>给冒烟测试用：走真实的「改回本地封面」路径。</summary>
        internal bool UseLocalCoverForTest() => UseLocalCover();

        /// <summary>当前是否已经有封面（内嵌或同目录外挂）：手选窗口据此决定封面默认勾不勾。</summary>
        private bool HasCurrentCover(string path) =>
            _track.Tags.HasCoverArt || HasSidecarCover(path);

        private LrcApi.Endpoint CurrentOnlineEndpoint() =>
            new LrcApi.Endpoint(_settings.LrcApiBaseUrl, _settings.LrcApiToken);

        private OnlineLookupRequest BuildOnlineLookupRequest(string path, MediaTags tags) =>
            new OnlineLookupRequest(
                path,
                FirstNonEmpty(tags.Title, Path.GetFileNameWithoutExtension(path)),
                tags.Album,
                tags.Artist,
                lyrics: true,
                cover: true,
                silent: false);

        /// <summary>手选只对本地音频开放；视频 / 网络流 / 没有当前曲目都直接说明。</summary>
        private bool TryGetOnlineCandidatePath(out string path)
        {
            path = _track.Path ?? string.Empty;

            if (path.Length == 0 || !File.Exists(path))
            {
                SetStatus("当前没有可查询的本地曲目");
                return false;
            }

            if (IsVideoMedia(path))
            {
                SetStatus("当前是视频，不查歌词与封面");
                return false;
            }

            return true;
        }

        private static int CountLyricsLines(LyricsDocument document)
        {
            if (document.IsSynchronized) return document.Lines.Count;

            return document.PlainText
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n')
                .Count(line => !string.IsNullOrWhiteSpace(line));
        }

        /// <summary>冒烟测试入口：当前曲目能不能做在线歌词 / 封面查询（含视频 / 空列表判定）。</summary>
        internal bool TryGetOnlineCandidatePathForTest(out string path) =>
            TryGetOnlineCandidatePath(out path);

        /// <summary>冒烟测试入口：按当前曲目搜索候选（不弹模态窗口）。</summary>
        internal Task<LrcApi.Result<IReadOnlyList<LyricHit>>> SearchOnlineCandidatesForTest()
        {
            if (!TryGetOnlineCandidatePath(out var path))
                return Task.FromResult(LrcApi.Result<IReadOnlyList<LyricHit>>.Fail("当前没有可查询的本地曲目"));

            return _online.SearchCandidatesAsync(
                BuildOnlineLookupRequest(path, _track.Tags), CurrentOnlineEndpoint());
        }

        /// <summary>冒烟测试入口：按指定的手动查询搜索候选（不弹查询 / 候选窗口）。</summary>
        internal Task<LrcApi.Result<IReadOnlyList<LyricHit>>> SearchOnlineCandidatesForQueryForTest(
            OnlineSearchQuery query)
        {
            if (!TryGetOnlineCandidatePath(out var path))
                return Task.FromResult(LrcApi.Result<IReadOnlyList<LyricHit>>.Fail("当前没有可查询的本地曲目"));

            if (query == null || !query.IsUsable)
                return Task.FromResult(
                    LrcApi.Result<IReadOnlyList<LyricHit>>.Fail("曲名、歌手、专辑至少要填一项。"));

            var request = new OnlineLookupRequest(
                path, query.Title, query.Album, query.Artist,
                lyrics: true, cover: true, silent: false);

            return _online.SearchCandidatesAsync(request, CurrentOnlineEndpoint());
        }

        /// <summary>冒烟测试入口：直接应用一条候选（不走候选窗口）。</summary>
        internal Task<bool> ApplyOnlineCandidateForTest(
            string path, LyricHit hit, bool useLyrics, bool useCover) =>
            ApplyOnlineCandidateAsync(path, hit, useLyrics, useCover, CurrentOnlineEndpoint());

        // =====================================================================
        // 触发
        // =====================================================================

        /// <summary>
        /// 切歌之后决定要不要联网：只在"本地真的没有"时才去要。
        /// <para>缺不缺由 <see cref="OnlineLyricsService.Decide"/> 判断（歌词 / 封面各算各的）。</para>
        /// </summary>
        private void QueueOnlineLookup(string? path, MediaTags tags, LyricsDocument lyrics)
        {
            if (!_settings.OnlineLookup) return;
            if (string.IsNullOrEmpty(path)) return;

            // 视频不去要歌词与封面：拿"某某电影.2019.1080p"这种名字去歌词服务里搜，
            // 搜回来的多半是一首同名的歌，歌词和画面八竿子打不着；
            // 封面同理（画面本身就是封面）。本地已有的 .lrc / 内嵌封面照旧会用。
            if (IsVideoMedia(path)) return;

            // 1.42.0：Meting 的 type=url 条目从同一个 Meting 服务取 lrc / pic；
            // 它是网络流，不能走下面“本地文件”那一条。
            if (Meting.TryParsePlaybackUrl(path, out var media, out _) && media != null)
            {
                QueueMetingLookup(path, media, tags, lyrics);
                return;
            }

            // 网络串流没有可靠的曲名可搜；本地文件才走这条路
            if (!File.Exists(path)) return;

            var need = _online.Decide(path, tags, lyrics);

            if (!need.Any)
            {
                // 缓存里有：直接补上，别为了已经有的东西再联网
                if (lyrics.IsEmpty && _online.TryGetLyrics(path, out var cachedLyrics))
                    ApplyOnlineLyrics(path, cachedLyrics!, _online.IsLyricsFromDisk(path)
                        ? "在线歌词（本地缓存）"
                        : "在线歌词（本次运行已取过）");

                if (!tags.HasCoverArt && _online.TryGetCover(path, out var cachedCover, out var cachedMime))
                    ApplyOnlineCover(path, cachedCover!, cachedMime ?? string.Empty, _online.IsCoverFromDisk(path)
                        ? "在线封面（本地缓存）"
                        : "在线封面（本次运行已取过）");

                return;
            }

            _ = RunOnlineLookupAsync(path, tags, need.Lyrics, need.Cover, silent: true);
        }

        /// <summary>菜单里的"获取当前曲目的歌词 / 封面"。</summary>
        internal void LookupCurrentTrackOnline(bool lyrics, bool cover, bool silent = false)
        {
            var path = _track.Path;

            if (string.IsNullOrEmpty(path))
            {
                SetStatus("当前没有可查询的本地曲目");
                return;
            }

            // 1.42.0：Meting 条目没有本地文件，但有固定的 lrc / pic 地址。
            if (Meting.TryParsePlaybackUrl(path, out var media, out _) && media != null)
            {
                _ = RunMetingLookupAsync(path, media, lyrics, cover, silent);
                return;
            }

            if (!File.Exists(path))
            {
                SetStatus("当前没有可查询的本地曲目");
                return;
            }

            if (IsVideoMedia(path))
            {
                SetStatus("当前是视频，不查歌词与封面");
                return;
            }

            _ = RunOnlineLookupAsync(path, _track.Tags, lyrics, cover, silent);
        }

        /// <summary>
        /// 「重新获取当前曲目（忽略缓存）」：先把这一首的旧结果忘掉（内存 + 磁盘），再联网要一次。
        /// <para>缓存挑错了版本、或者服务端换了内容时用这条；不点它的话，缓存会一直赢。</para>
        /// </summary>
        internal void RelookupCurrentTrackIgnoringCache()
        {
            var path = _track.Path;

            if (string.IsNullOrEmpty(path))
            {
                SetStatus("当前没有可查询的本地曲目");
                return;
            }

            if (Meting.TryParsePlaybackUrl(path, out var media, out _) && media != null)
            {
                _online.ClearEntry(path);
                RefreshOnlineLookupMenu();

                _ = RunMetingLookupAsync(path, media, lyrics: true, cover: true, silent: false);
                return;
            }

            if (!File.Exists(path))
            {
                SetStatus("当前没有可查询的本地曲目");
                return;
            }

            _online.ClearEntry(path);
            RefreshOnlineLookupMenu();

            LookupCurrentTrackOnline(lyrics: true, cover: true, silent: false);
        }

        /// <summary>
        /// 「清空在线缓存」：内存与磁盘一起清，状态栏说清删了多少。
        /// <para><paramref name="confirm"/> 为 false 时不弹对话框（冒烟测试用）。</para>
        /// </summary>
        internal bool ClearOnlineCache(bool confirm)
        {
            var count = _online.CachedCount;
            var bytes = _online.CachedBytes;

            if (confirm)
            {
                var answer = MessageBox.Show(
                    this,
                    "要清空在线歌词与封面的缓存吗？\n\n"
                    + $"现在有 {count} 条（{FormatCacheSize(bytes)}），都在数据目录的 online-cache 下。\n"
                    + "（只删缓存副本，音乐文件不动；下次播到会重新联网要。）",
                    "清空在线缓存",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (answer != DialogResult.Yes) return false;
            }

            _online.Cancel();
            CancelMetingMediaLookup();
            _online.Clear();
            RefreshOnlineLookupMenu();

            SetStatus(count == 0
                ? "在线缓存本来就是空的"
                : $"已清空在线缓存：删掉 {count} 条（{FormatCacheSize(bytes)}）");

            return true;
        }

        private static string FormatCacheSize(long bytes) =>
            bytes < 1024 * 1024
                ? (bytes < 1024 ? bytes + " 字节" : (bytes / 1024) + " KB")
                : (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";

        /// <summary>
        /// 这个是视频吗（视频不查歌词与封面，自动与手动都不查）。
        /// <para>按扩展名判断：只有真的"视频文件"才算，网络串流判断不了，仍按音频对待。</para>
        /// </summary>
        private static bool IsVideoMedia(string? path) => MediaFormats.IsVideoFile(path);

        /// <summary>
        /// 真的去要一次。编排在 <see cref="OnlineLyricsService.LookupAsync"/> 里，
        /// 这里只负责把"这次查什么、按什么查"和当前的地址 / 密钥交过去。
        /// </summary>
        private Task RunOnlineLookupAsync(string path, MediaTags tags, bool lyrics, bool cover, bool silent) =>
            _online.LookupAsync(
                new OnlineLookupRequest(
                    path,
                    FirstNonEmpty(tags.Title, Path.GetFileNameWithoutExtension(path)),
                    tags.Album,
                    tags.Artist,
                    lyrics,
                    cover,
                    silent),
                // 地址 + 鉴权密钥一起带上（密钥只发给用户自己配的那台服务）
                new LrcApi.Endpoint(_settings.LrcApiBaseUrl, _settings.LrcApiToken),
                this);

        // =====================================================================
        // 把结果画出来（IOnlineLookupHost 的实现：服务拿到的结果从这里落地）
        // =====================================================================

        bool IOnlineLookupHost.IsAlive => !IsDisposed && IsHandleCreated;

        void IOnlineLookupHost.Post(Action action) => RunOnUiThread(action);

        void IOnlineLookupHost.Status(string message) => SetStatus(message);

        void IOnlineLookupHost.ApplyLyrics(string path, LyricsDocument document, string message) =>
            ApplyOnlineLyrics(path, document, message);

        void IOnlineLookupHost.ApplyCover(string path, byte[] data, string mime, string message) =>
            ApplyOnlineCover(path, data, mime, message);

        private void ApplyOnlineLyrics(string path, LyricsDocument document, string message)
        {
            // 结局回来时这首可能已经不是当前曲目了（用户切歌很快）
            if (!string.Equals(path, _track.Path, StringComparison.OrdinalIgnoreCase)) return;

            _track.SetLyrics(document);

            sidebarPanel.ShowTrack(
                _track.Path, _track.Tags, _track.ShiftedLyrics,
                BuildInfoRows(_track.Path, _track.Tags));

            UpdateLyricsPosition();
            RefreshDesktopLyricsContent();

            SetStatus($"{message}：{document.Lines.Count} 行来自 LrcApi");
        }

        private void ApplyOnlineCover(string path, byte[] data, string mime, string message)
        {
            if (!string.Equals(path, _track.Path, StringComparison.OrdinalIgnoreCase)) return;

            // 塞进当前的标签里：侧栏封面页与「媒体信息」都是从这里取的，
            // 这样"这张封面是哪来的"只有一处来源，不用给封面单开一条链路。
            _track.ApplyCover(data, mime);

            ApplyMetadata(_track.Path, _track.Tags, _track.Lyrics, allowOnlineLookup: false);
            SetStatus($"{message}：{FormatSize(data.Length)}");
        }

        /// <summary>封面大小：不到 1 KB 时说字节数，别显示成"0 KB"。</summary>
        private static string FormatSize(int bytes) =>
            bytes < 1024 ? bytes + " 字节" : bytes / 1024 + " KB";

        /// <summary>
        /// 目录里有没有外挂封面（<c>cover.jpg</c> 之类）。
        /// <para>这一步要看文件系统，由窗体告诉 <see cref="OnlineLyricsService"/>：
        /// 那边的判断是"缓存里有没有"，这边是"磁盘上有没有"，两边都不越界。</para>
        /// </summary>
        private static bool HasSidecarCover(string path)
        {
            try
            {
                var folder = Path.GetDirectoryName(path);
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return false;

                return CoverView.HasSidecarCover(folder);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// 把一段回调送回 UI 线程。
        /// <para>
        /// 正常路径上 <c>await</c> 的续体已经回到 UI 线程了，但测试（以及任何没有消息泵的场合）
        /// 未必装了同步上下文，所以这里再兜一道：<c>InvokeRequired</c> 时才 <c>BeginInvoke</c>。
        /// </para>
        /// </summary>
        private void RunOnUiThread(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(action);
                }
                catch (Exception ex)
                {
// 窗体正在销毁
                    AppLog.Swallowed("窗体正在销毁", ex);
                }

                return;
            }

            action();
        }
    }
}

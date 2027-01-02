using System;
using System.Drawing;
using System.Windows.Forms;
using 播放器.Core;
using 播放器.Ui;

namespace 播放器
{
    /// <summary>
    /// 系统集成：托盘与任务栏按钮、全局媒体键与桌面歌词热键、窗口消息处理。
    /// <para>这些都要在句柄建好之后才能做，所以入口在 <see cref="OnHandleCreated"/>。</para>
    /// </summary>
    public partial class MainForm : Form
    {
        // =====================================================================
        // 系统集成：主题跟随、全局媒体键、任务栏缩略图按钮
        // =====================================================================

        /// <summary>
        /// 音量弹窗 / 锁屏上那几个按钮被按下了。
        /// <para>
        /// ⚠ 事件是在 <b>WinRT 的线程</b>上来的，不能直接碰控件与引擎，一律弹回 UI 线程再做事。
        /// </para>
        /// </summary>
        private void OnSystemMediaButtonPressed(SmtcButton button)
        {
            if (IsDisposed || Disposing) return;

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action(() => OnSystemMediaButtonPressed(button)));
                }
                catch (InvalidOperationException)
                {
                    // 句柄正在销毁：丢掉这一次
                }

                return;
            }

            switch (button)
            {
                case SmtcButton.Play:
                    ExecuteCommand(PlayerCommandId.Play);
                    break;

                case SmtcButton.Pause:
                    ExecuteCommand(PlayerCommandId.Pause);
                    break;

                case SmtcButton.Stop:
                    ExecuteCommand(PlayerCommandId.Stop);
                    break;

                case SmtcButton.Next:
                    ExecuteCommand(PlayerCommandId.Next);
                    break;

                case SmtcButton.Previous:
                    ExecuteCommand(PlayerCommandId.Previous);
                    break;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            ApplyNativeTheme(_palette);
            InitializeSystemIntegration();

            // 单实例靠一个窗口属性找到这个窗口，句柄就绪后登记。
            _singleInstance?.AttachWindow(Handle);

            // 句柄就绪之前，libvlc 的回调线程上攒下的事件现在可以安全地派发了
            // （构造期间就 Open 了启动参数里的媒体，那时 InvokeRequired 还不可靠）。
            _engine.FlushPendingUiActions();

            // 同一个道理：时长扫描在构造函数里就已经开跑了，句柄还没建好时收到的结果
            // 以前是直接丢掉的（那一项就永远显示 --:--）。
            FlushPendingDurations();
        }

        private void InitializeSystemIntegration()
        {
            // 任务栏缩略图按钮：这里只建对象、把句柄记下来。**按钮要等窗口可见才能加**
            // （见 Ui/TaskbarThumbnailButtons.cs 的说明——1.0～1.10 一直是在这里加，
            //  Explorer 收下调用却什么也没做，于是那排按钮从来没出现过）。
            EnsureTaskbarButtons();

            ApplyGlobalMediaKeys(_settings.GlobalMediaKeys);

            // 桌面歌词的解锁热键是**常开**的，不跟着"全局媒体键"那个开关走：
            // 那个开关是给"媒体键被别的播放器占了"用的，关掉它不该顺带把解锁出口也关掉。
            ApplyDesktopLyricsHotKey(true);
        }

        /// <summary>
        /// 建立 / 重新挂上任务栏按钮对象，并按当前主题重建图标。
        /// <para>句柄重建之后（WinForms 换过 HWND）必须 <see cref="TaskbarThumbnailButtons.Attach"/>，
        /// 否则按钮会挂在那个已经不存在的窗口上。</para>
        /// </summary>
        private void EnsureTaskbarButtons()
        {
            if (_taskbarButtons == null)
            {
                try
                {
                    _taskbarButtons = new TaskbarThumbnailButtons(Handle);
                }
                catch (Exception ex)
                {
                    // 系统不支持就算了，功能降级。
                    AppLog.Swallowed("任务栏缩略图按钮建不起来（功能降级）", ex);
                    _taskbarButtons = null;
                }
            }
            else
            {
                _taskbarButtons.Attach(Handle);
            }

            UpdateTaskbarIcons();
        }

        /// <summary>
        /// 窗口第一次真的显示出来：这时任务栏上才有它的按钮，缩略图按钮可以挂了。
        /// </summary>
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            UpdateTaskbarIcons();
            ShowRestoreResultOnce();

            // 1.37.0：先判定草稿（正常关闭留下的会在这里静默丢掉），再开始滚动写草稿。
            // 顺序不能反：启动恢复会改列表，先写草稿会把真正的崩溃现场覆盖掉。
            MaybeOfferSessionDraftRecovery();
            StartSessionDraftTracking();
        }

        /// <summary>从托盘 / 最小化回来时也补一次（可见性守卫会挡住"还没显示"的那些调用）。</summary>
        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);

            if (Visible) UpdateTaskbarIcons();
        }

        /// <summary>按当前主题重建任务栏按钮的图标（GetHicon 得到的是独立副本，位图可以立刻释放）。</summary>
        private void UpdateTaskbarIcons()
        {
            if (_taskbarButtons == null) return;

            try
            {
                using (var icons = new MediaIconSet(_palette.IconInk, _palette.Accent, TaskbarIconSize))
                {
                    _taskbarButtons.SetIcons(
                        icons.Previous, icons.Play, icons.Pause, icons.Next, icons.Stop);
                }
            }
            catch (Exception ex)
            {
// 忽略。
                AppLog.Swallowed("忽略。", ex);
            }
        }

        private void ApplyGlobalMediaKeys(bool enabled)
        {
            if (!IsHandleCreated) return;

            if (enabled)
            {
                if (_registeredMediaKeys.Count > 0) return;

                _registeredMediaKeys = MediaKeys.Register(Handle);

                // 缺一个也要说清是哪个：以前只报"成功几个"，4 个里成了 3 个时界面什么都不说，
                // 那一个键按下去没反应，用户只会以为程序坏了。
                _mediaKeyWarning = MediaKeys.DescribeMissing(_registeredMediaKeys);

                if (_mediaKeyWarning != null)
                {
                    AppLog.Info(_mediaKeyWarning);
                    SetStatus(_mediaKeyWarning);
                }
            }
            else
            {
                if (_registeredMediaKeys.Count == 0) return;

                MediaKeys.Unregister(Handle);
                _registeredMediaKeys = Array.Empty<int>();
                _mediaKeyWarning = null;
            }
        }

        /// <summary>
        /// 注册 / 注销桌面歌词的解锁热键。失败只提示一句，不影响功能——
        /// 歌词仍然可以从菜单或托盘解锁，这只是"全屏看片时的快捷出口"。
        /// </summary>
        private void ApplyDesktopLyricsHotKey(bool enabled)
        {
            if (!IsHandleCreated) return;

            if (enabled)
            {
                if (_desktopLyricsHotKeyRegistered) return;

                _desktopLyricsHotKeyRegistered = AppHotKeys.Register(Handle) > 0;

                if (!_desktopLyricsHotKeyRegistered)
                    SetStatus($"桌面歌词解锁热键（{AppHotKeys.ToggleDesktopLyricsLockText}）注册失败：可能已被其它程序占用");
            }
            else
            {
                if (!_desktopLyricsHotKeyRegistered) return;

                AppHotKeys.Unregister(Handle);
                _desktopLyricsHotKeyRegistered = false;
            }
        }

        private void HandleMediaKey(MediaKeyCommand command)
        {
            switch (command)
            {
                case MediaKeyCommand.PlayPause:
                    ExecuteCommand(PlayerCommandId.PlayPause);
                    break;
                case MediaKeyCommand.Stop:
                    ExecuteCommand(PlayerCommandId.Stop);
                    break;
                case MediaKeyCommand.Next:
                    ExecuteCommand(PlayerCommandId.Next);
                    break;
                case MediaKeyCommand.Previous:
                    ExecuteCommand(PlayerCommandId.Previous);
                    break;
            }
        }

        private void OnGlobalMediaKeysChanged(object? sender, EventArgs e)
        {
            if (_suspendUiEvents) return;

            _settings.GlobalMediaKeys = menuGlobalMediaKeys.Checked;
            ApplyGlobalMediaKeys(menuGlobalMediaKeys.Checked);

            if (menuGlobalMediaKeys.Checked && _registeredMediaKeys.Count == 0)
                return;   // 上面已经提示过失败原因

            SetStatus(menuGlobalMediaKeys.Checked ? "已启用全局媒体键" : "已停用全局媒体键");
        }

        private void OnResumePlaybackChanged(object? sender, EventArgs e)
        {
            if (_suspendUiEvents) return;

            _settings.ResumePlayback = menuResumePlayback.Checked;

            if (!_settings.ResumePlayback)
                _playback.ClearPendingResume();

            SetStatus(menuResumePlayback.Checked ? "已开启播放进度记忆" : "已关闭播放进度记忆");
        }

        /// <summary>
        /// 「启动时恢复上次播放列表」开关。
        /// <para>
        /// <b>只写设置，不动现在这张列表</b>——勾上之后当场把上次的列表塞进来才是意外，
        /// 何况那会盖掉用户正在听的东西。下次启动才生效，所以状态栏把这一点说清楚。
        /// </para>
        /// </summary>
        private void OnRestoreLastPlaylistChanged(object? sender, EventArgs e)
        {
            if (_suspendUiEvents) return;

            _settings.RestoreLastPlaylist = menuRestorePlaylist.Checked;

            SetStatus(menuRestorePlaylist.Checked
                ? "已开启：下次启动会恢复这次退出时的播放列表"
                : "已关闭：下次启动是空列表（歌单文件不动，可在「文件 → 播放列表」里载入）");
        }

        /// <summary>
        /// 给冒烟测试用：把一条窗口消息喂给窗口（等价于系统发来一条）。
        /// <para><see cref="WndProc"/> 是 <c>protected override</c>，测试要的是"发消息"这个动作本身。</para>
        /// </summary>
        internal void ProcessWindowMessage(ref Message message) => WndProc(ref message);

        protected override void WndProc(ref Message m)
        {
            // 第二个实例传来的文件走 WM_COPYDATA，必须先于基类处理。
            if (_singleInstance != null && _singleInstance.TryHandleMessage(ref m)) return;

            base.WndProc(ref m);

            const int WmSettingChange = 0x001A;
            const int WmThemeChanged = 0x031A;
            const int WmHotKey = 0x0312;
            const int WmAppCommand = 0x0319;

            // ⚠ 这里必须先按消息类型分流，再读取 wParam / lParam。
            // 64 位下这两个参数经常是句柄甚至指针，值会超出 Int32 范围，
            // 对每条消息都调用 ToInt32() 会抛 OverflowException（真实踩过）。
            // 取值一律用 ToInt64()，只在确实需要时才掩码成 int。
            switch (m.Msg)
            {
                case TaskbarThumbnailButtons.WmCommand:
                {
                    // 任务栏缩略图按钮点击：与菜单 / 快捷键 / 托盘走同一条命令。
                    switch (TaskbarThumbnailButtons.ResolveClick(m.WParam))
                    {
                        case TaskbarThumbnailButtons.ButtonPrevious:
                            ExecuteCommand(PlayerCommandId.Previous);
                            break;
                        case TaskbarThumbnailButtons.ButtonPlayPause:
                            ExecuteCommand(PlayerCommandId.PlayPause);
                            break;
                        case TaskbarThumbnailButtons.ButtonNext:
                            ExecuteCommand(PlayerCommandId.Next);
                            break;
                        case TaskbarThumbnailButtons.ButtonStop:
                            ExecuteCommand(PlayerCommandId.Stop);
                            break;
                    }

                    break;
                }

                case WmHotKey:
                {
                    // 桌面歌词的锁定 / 解锁（主界面可能缩在托盘里，这是唯一的快捷出口）
                    var appHotKey = AppHotKeys.Resolve(m.WParam);
                    if (appHotKey == AppHotKeys.ToggleDesktopLyricsLock)
                    {
                        ToggleDesktopLyricsLock();
                        break;
                    }

                    // 全局媒体键（程序不在前台也能收到）
                    var command = MediaKeys.ResolveHotKey(m.WParam);
                    if (command.HasValue)
                        HandleMediaKey(command.Value);

                    break;
                }

                case WmAppCommand:
                {
                    // 程序在前台时系统走的是 WM_APPCOMMAND
                    var command = MediaKeys.ResolveAppCommand(m.LParam);
                    if (command.HasValue)
                    {
                        HandleMediaKey(command.Value);
                        m.Result = (IntPtr)1;   // 告诉系统已经处理，别再传给别的窗口
                    }

                    break;
                }

                case WmSettingChange:
                case WmThemeChanged:
                    // 系统浅色/深色切换：只有"跟随系统"才需要响应，
                    // 且解析出来的主题确实变了才重做，避免无谓地重建图标。
                    if (_themeReady && _settings.Theme == ThemeId.Auto &&
                        Themes.Resolve(ThemeId.Auto).Id != _palette.Id)
                        ApplyTheme(ThemeId.Auto);

                    break;
            }
        }
    }
}

using System;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 「从 Meting 获取…」的输入窗口（1.41.0）。
    /// <para>
    /// 只负责收集并校验一次请求：地址 / 平台 / 单曲或歌单 / ID。窗口本身不发网络，
    /// 也不写设置；确认之后主窗体才去请求。这样"打开窗口"永远是零联网的。
    /// </para>
    /// </summary>
    internal sealed class MetingDialog : Form
    {
        private const int DesignWidth = 620;

        private readonly Label _hint = new Label();
        private readonly Label _addressLabel = new Label();
        private readonly TextBox _addressBox = new TextBox();
        private readonly Button _testAddressButton = new Button();
        private readonly Label _serverLabel = new Label();
        private readonly ComboBox _serverBox = new ComboBox();
        private readonly Label _kindLabel = new Label();
        private readonly RadioButton _songRadio = new RadioButton();
        private readonly RadioButton _playlistRadio = new RadioButton();
        private readonly Label _idLabel = new Label();
        private readonly TextBox _idBox = new TextBox();
        private readonly Label _noteLabel = new Label();
        private readonly TextBox _noteBox = new TextBox();
        private readonly Button _saveIdButton = new Button();
        private readonly Button _manageIdsButton = new Button();
        private readonly Label _detected = new Label();
        private readonly Label _error = new Label();
        private readonly Button _fetchButton = new Button();
        private readonly Button _cancelButton = new Button();

        private MetingRequest? _result;
        private ThemePalette? _palette;

        private CancellationTokenSource? _shortLinkCts;
        private bool _accepting;

        /// <summary>短链展开器；冒烟可以换成假实现，不碰外网。</summary>
        internal Func<string, CancellationToken, Task<MetingShortLinkResult>> ShortLinkResolver =
            (text, token) => Meting.ResolveShortLinkAsync(text, token);

        internal MetingDialog(string? baseUrl)
        {
            Text = "从 Meting 获取在线音乐";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _hint.AutoSize = true;
            _hint.Text = "填 Meting API 地址，选平台和类型，再填单曲 / 歌单 ID；\n"
                         + "也可以直接粘贴网易云 / QQ 分享链接或分享文案（平台和类型会按链接识别）。\n"
                         + "API 地址可以带自己的查询参数（如 http://ip/api?token=…），末尾空 ? 也认；\n"
                         + "地址里的查询参数会明文保存。程序会再追加 server / type / id。\n"
                         + "可以给 ID 加备注并保存，下次从「管理已保存的 ID…」里取回。\n"
                         + "获取后先预览勾选，再选择追加或覆盖当前列表；不下载文件、不自动播放。";

            _addressLabel.AutoSize = true;
            _addressLabel.Text = "API 地址：";

            _addressBox.MaxLength = Meting.MaximumBaseUrlLength;
            _addressBox.PlaceholderText = Meting.TestBaseUrl;
            _addressBox.Text = Meting.NormalizeBaseUrl(baseUrl);

            _testAddressButton.Text = "填入测试地址";
            _testAddressButton.Click += (s, e) =>
            {
                _addressBox.Text = Meting.TestBaseUrl;
                _addressBox.Focus();
                _addressBox.SelectAll();
                _error.Text = string.Empty;
                ApplyDpiLayout();
            };

            _serverLabel.AutoSize = true;
            _serverLabel.Text = "平台：";

            _serverBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _serverBox.Items.Add(Meting.ServerDisplayName(MetingServer.Netease));
            _serverBox.Items.Add(Meting.ServerDisplayName(MetingServer.Tencent));
            _serverBox.SelectedIndex = 0;

            _kindLabel.AutoSize = true;
            _kindLabel.Text = "类型：";

            _songRadio.AutoSize = true;
            _songRadio.Text = "单曲";
            _songRadio.Checked = true;

            _playlistRadio.AutoSize = true;
            _playlistRadio.Text = "歌单";

            _idLabel.AutoSize = true;
            _idLabel.Text = "ID / 链接：";

            _idBox.MaxLength = Meting.MaximumShareLinkLength;
            _idBox.PlaceholderText = "例如 591321，或 https://music.163.com/song?id=591321";
            _idBox.TextChanged += (s, e) => UpdateDetectedReference();

            _noteLabel.AutoSize = true;
            _noteLabel.Text = "备注：";

            _noteBox.PlaceholderText = "可选，只用于说明这条 ID（最多 "
                                       + MetingIds.MaximumNoteLength + " 个字符）";

            _saveIdButton.Text = "保存 ID";
            _saveIdButton.Click += async (s, e) => await SaveIdCoreAsync();

            _manageIdsButton.Text = "管理已保存的 ID…";
            _manageIdsButton.Click += (s, e) => ManageSavedIds();

            _detected.AutoSize = true;
            _detected.Visible = false;

            _error.AutoSize = true;
            _error.ForeColor = Color.Firebrick;
            _error.MaximumSize = new Size(Scaled(DesignWidth) - Scaled(28), 0);

            _fetchButton.Text = "获取…";
            _fetchButton.Click += (s, e) => AcceptRequest();

            _cancelButton.Text = "取消";
            _cancelButton.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                _hint, _addressLabel, _addressBox, _testAddressButton,
                _serverLabel, _serverBox, _kindLabel, _songRadio, _playlistRadio,
                _idLabel, _idBox, _noteLabel, _noteBox, _saveIdButton, _manageIdsButton,
                _detected, _error, _fetchButton, _cancelButton
            });

            AcceptButton = _fetchButton;
            CancelButton = _cancelButton;

            ApplyDpiLayout();
            ActiveControl = _addressBox.Text.Length == 0 ? _addressBox : _idBox;

            if (ActiveControl == _idBox) _idBox.SelectAll();
            else _addressBox.SelectAll();
        }

        /// <summary>打开窗口并返回请求；取消 / 校验失败返回 <c>null</c>。</summary>
        internal static MetingRequest? Show(
            IWin32Window owner, ThemePalette palette, string? baseUrl)
        {
            using var dialog = new MetingDialog(baseUrl);

            dialog.ApplyPalette(palette);
            dialog.ShowDialog(owner);

            return dialog._result;
        }

        internal MetingRequest? ResultForTest => _result;

        internal string ErrorForTest => _error.Text;

        internal string DetectedForTest => _detected.Text;

        internal string NoteForTest => _noteBox.Text;

        internal bool SaveEnabledForTest => _saveIdButton.Enabled;

        internal bool ManageEnabledForTest => _manageIdsButton.Enabled;

        internal Rectangle HintBoundsForTest => _hint.Bounds;

        internal Rectangle NoteBoundsForTest => _noteBox.Bounds;

        internal Rectangle SaveButtonBoundsForTest => _saveIdButton.Bounds;

        internal Rectangle ManageButtonBoundsForTest => _manageIdsButton.Bounds;

        internal Rectangle ErrorBoundsForTest => _error.Bounds;

        internal Rectangle FetchButtonBoundsForTest => _fetchButton.Bounds;

        internal Rectangle CancelButtonBoundsForTest => _cancelButton.Bounds;

        /// <summary>
        /// 粘贴链接时在本机做一次识别，同步平台 / 类型并把结果显示出来。
        /// 不联网；短链只显示“按获取时展开”，真正展开发生在用户按「获取」之后。
        /// </summary>
        private void UpdateDetectedReference()
        {
            var text = _idBox.Text.Trim();

            if (!Meting.TryExtractSingleLink(text, out var link, out _) || link.Length == 0)
            {
                ClearDetection();
                return;
            }

            // 这个判断只是为了不把纯 ID 也当成“链接”显示一行提示；真正的校验仍在
            // TryBuildRequest 里做。
            var looksLikeLink = link.Contains("://", StringComparison.Ordinal) ||
                                link.Contains('/') ||
                                link.Contains('?') ||
                                link.Contains('#') ||
                                link.Contains('.');

            if (!looksLikeLink)
            {
                ClearDetection();
                return;
            }

            if (Meting.IsShortLink(link))
            {
                _detected.Text = "短链：按「获取」时展开";
                _detected.Visible = true;
                _error.Text = string.Empty;
                ApplyDpiLayout();
                return;
            }

            if (!Meting.TryParseReference(link, SelectedServer, SelectedKind, out var reference, out _) ||
                reference == null)
            {
                ClearDetection();
                return;
            }

            _serverBox.SelectedIndex = reference.Server == MetingServer.Tencent ? 1 : 0;
            _playlistRadio.Checked = reference.Kind == MetingKind.Playlist;
            _songRadio.Checked = reference.Kind == MetingKind.Song;
            _detected.Text = "已识别：" + reference.Describe();
            _detected.Visible = true;
            _error.Text = string.Empty;
            ApplyDpiLayout();
        }

        private void ClearDetection()
        {
            _detected.Text = string.Empty;
            _detected.Visible = false;
            _error.Text = string.Empty;
            ApplyDpiLayout();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyDpiLayout();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            ApplyDpiLayout();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try
            {
                _shortLinkCts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // 已经收尾
            }

            base.OnFormClosing(e);
        }

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        private MetingServer SelectedServer =>
            _serverBox.SelectedIndex == 1 ? MetingServer.Tencent : MetingServer.Netease;

        private MetingKind SelectedKind =>
            _playlistRadio.Checked ? MetingKind.Playlist : MetingKind.Song;

        private async void AcceptRequest()
        {
            await AcceptRequestCoreAsync();
        }

        private async Task AcceptRequestCoreAsync()
        {
            if (_accepting) return;

            _accepting = true;

            try
            {
                _error.Text = string.Empty;

                if (!Meting.TryExtractSingleLink(_idBox.Text, out var link, out var extractError))
                {
                    ShowError(extractError);
                    return;
                }

                if (Meting.IsShortLink(link) && !await ResolveShortLinkAsync(link))
                    return;

                if (!TryBuildRequest(out var request, out var error))
                {
                    ShowError(error);
                    return;
                }

                _result = request;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                if (!IsDisposed) ShowError("处理请求失败：" + ex.Message);
            }
            finally
            {
                _accepting = false;

                if (!IsDisposed) SetBusy(false);
            }
        }

        /// <summary>
        /// 保存当前填写的 ID 与备注（1.48.0）。不要求 API 地址有效；短链和「获取」一样
        /// 只在用户明确点按钮后展开。保存成功不关闭窗口，方便接着获取。
        /// </summary>
        private async Task SaveIdCoreAsync()
        {
            if (_accepting) return;

            _accepting = true;

            try
            {
                _error.Text = string.Empty;

                if (!Meting.TryExtractSingleLink(_idBox.Text, out var link, out var extractError))
                {
                    ShowError(extractError);
                    return;
                }

                if (Meting.IsShortLink(link) && !await ResolveShortLinkAsync(link))
                    return;

                if (!Meting.TryParseReference(
                        _idBox.Text, SelectedServer, SelectedKind,
                        out var reference, out var referenceError) || reference == null)
                {
                    ShowError(referenceError);
                    return;
                }

                var result = MetingIds.Save(
                    reference.Server, reference.Kind, reference.Id, _noteBox.Text);

                if (!result.Ok)
                {
                    ShowError(result.Error);
                    return;
                }

                ApplySavedId(result.Entry!);
                _detected.Text = (result.Created ? "已保存 ID：" : "已更新备注：")
                                 + result.Entry!.Describe();
                _detected.Visible = true;
                _error.Text = string.Empty;
                ApplyDpiLayout();
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                    ShowError("保存已收藏的 ID 失败：" + ex.Message);
            }
            finally
            {
                _accepting = false;

                if (!IsDisposed) SetBusy(false);
            }
        }

        private void ManageSavedIds()
        {
            if (_accepting || _palette == null) return;

            var chosen = MetingIdsDialog.Show(this, _palette);
            if (chosen == null) return;

            ApplySavedId(chosen);
            _detected.Text = "已填入保存的 ID：" + chosen.Describe();
            _detected.Visible = true;
            _error.Text = string.Empty;
            ApplyDpiLayout();
        }

        private void ApplySavedId(MetingSavedId saved)
        {
            _serverBox.SelectedIndex = saved.Server == MetingServer.Tencent ? 1 : 0;
            _playlistRadio.Checked = saved.Kind == MetingKind.Playlist;
            _songRadio.Checked = saved.Kind == MetingKind.Song;
            _idBox.Text = saved.Id;
            _noteBox.Text = saved.Note;
        }

        private async Task<bool> ResolveShortLinkAsync(string shortLink)
        {
            using var cancellation = new CancellationTokenSource();

            _shortLinkCts?.Cancel();
            _shortLinkCts?.Dispose();
            _shortLinkCts = cancellation;

            SetBusy(true);

            try
            {
                var result = await ShortLinkResolver(shortLink, cancellation.Token);

                if (IsDisposed || cancellation.IsCancellationRequested) return false;

                if (result == null)
                {
                    ShowError("短链展开没有返回结果");
                    return false;
                }

                if (!result.Ok)
                {
                    ShowError(result.Error);
                    return false;
                }

                _idBox.Text = result.Url;
                UpdateDetectedReference();
                return true;
            }
            catch (OperationCanceledException)
            {
                if (!IsDisposed && !cancellation.IsCancellationRequested)
                    ShowError("短链展开超时");
                return false;
            }
            catch (Exception ex)
            {
                if (!IsDisposed) ShowError("展开短链失败：" + ex.Message);
                return false;
            }
            finally
            {
                if (ReferenceEquals(_shortLinkCts, cancellation)) _shortLinkCts = null;

                if (!IsDisposed) SetBusy(false);
            }
        }

        private void ShowError(string message)
        {
            _error.Text = message;
            ApplyDpiLayout();
        }

        private void SetBusy(bool busy)
        {
            if (IsDisposed) return;

            _fetchButton.Enabled = !busy;
            _addressBox.Enabled = !busy;
            _serverBox.Enabled = !busy;
            _songRadio.Enabled = !busy;
            _playlistRadio.Enabled = !busy;
            _testAddressButton.Enabled = !busy;
            _idBox.Enabled = !busy;
            _noteBox.Enabled = !busy;
            _saveIdButton.Enabled = !busy;
            _manageIdsButton.Enabled = !busy;
            _cancelButton.Enabled = true;

            if (busy)
            {
                _detected.Text = "正在展开短链…";
                _detected.Visible = true;
                _error.Text = string.Empty;
            }

            ApplyDpiLayout();
        }

        /// <summary>冒烟用：不弹模态窗口，直接走与「获取」相同的异步路径。</summary>
        internal Task AcceptRequestForTestAsync() => AcceptRequestCoreAsync();

        internal Task SaveIdForTestAsync() => SaveIdCoreAsync();

        internal void SetNoteForTest(string? note) => _noteBox.Text = note ?? string.Empty;

        internal void UseSavedIdForTest(MetingSavedId saved) => ApplySavedId(saved);

        internal bool TryBuildRequest(out MetingRequest? request, out string error) =>
            MetingRequest.TryCreate(
                _addressBox.Text, SelectedServer, SelectedKind, _idBox.Text,
                out request, out error);

        internal MetingRequest? BuildRequestForTest()
        {
            if (!TryBuildRequest(out var request, out var error))
            {
                _error.Text = error;
                ApplyDpiLayout();
                return null;
            }

            return request;
        }

        internal void SetFieldsForTest(
            string? baseUrl, MetingServer server, MetingKind kind, string? id)
        {
            _addressBox.Text = baseUrl ?? string.Empty;
            _serverBox.SelectedIndex = server == MetingServer.Tencent ? 1 : 0;
            _playlistRadio.Checked = kind == MetingKind.Playlist;
            _songRadio.Checked = kind == MetingKind.Song;
            _idBox.Text = id ?? string.Empty;
        }

        internal void UseTestAddressForTest() => _testAddressButton.PerformClick();

        internal void CancelForTest() => _cancelButton.PerformClick();

        private void ApplyPalette(ThemePalette palette)
        {
            _palette = palette;
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            foreach (var box in new[] { _addressBox, _idBox, _noteBox })
            {
                box.BackColor = palette.ListBack;
                box.ForeColor = palette.ListFore;
            }

            _serverBox.BackColor = palette.ListBack;
            _serverBox.ForeColor = palette.ListFore;

            foreach (Control control in Controls)
            {
                switch (control)
                {
                    case Button button:
                        button.FlatStyle = FlatStyle.Flat;
                        button.BackColor = palette.MenuBack;
                        button.ForeColor = palette.MenuFore;
                        button.FlatAppearance.BorderColor = palette.MenuBorder;
                        break;

                    case Label label:
                        label.ForeColor = label == _error
                            ? Color.Firebrick
                            : label == _detected
                                ? palette.HintFore
                                : palette.ListFore;
                        break;

                    case RadioButton radio:
                        radio.ForeColor = palette.ListFore;
                        break;
                }
            }
        }

        private void ApplyDpiLayout()
        {
            var padding = Scaled(14);
            var gap = Scaled(10);
            var rowGap = Scaled(9);
            var labelWidth = Scaled(88);
            var fieldHeight = Math.Max(Scaled(24), _addressBox.PreferredHeight);
            var width = Scaled(DesignWidth);
            var contentWidth = width - padding * 2;

            _hint.Location = new Point(padding, padding);
            _hint.MaximumSize = new Size(contentWidth, 0);

            var top = _hint.Bottom + Scaled(12);

            void PlaceLabel(Label label, Control control)
            {
                label.Location = new Point(padding, top + Scaled(4));
                control.Location = new Point(padding + labelWidth, top);
                top = control.Bottom + rowGap;
            }

            // 地址行：地址框 + 右侧「填入测试地址」。
            _addressLabel.Location = new Point(padding, top + Scaled(4));

            var testWidth = Scaled(112);
            _testAddressButton.Bounds = new Rectangle(
                width - padding - testWidth, top, testWidth, fieldHeight);

            _addressBox.Bounds = new Rectangle(
                padding + labelWidth,
                top,
                Math.Max(Scaled(120), _testAddressButton.Left - gap - (padding + labelWidth)),
                fieldHeight);

            top = Math.Max(_addressBox.Bottom, _testAddressButton.Bottom) + rowGap;

            PlaceLabel(_serverLabel, _serverBox);
            _serverBox.Width = Math.Min(contentWidth - labelWidth, Scaled(240));

            // 类型行：两个单选并排。
            _kindLabel.Location = new Point(padding, top + Scaled(4));
            _songRadio.Location = new Point(padding + labelWidth, top);
            _playlistRadio.Location = new Point(
                padding + labelWidth + _songRadio.PreferredSize.Width + Scaled(20), top);

            top = Math.Max(_songRadio.Bottom, _playlistRadio.Bottom) + rowGap;

            // ID / 链接行：输入框 + 下面一行「已识别：…」。
            PlaceLabel(_idLabel, _idBox);
            _idBox.Width = Math.Min(contentWidth - labelWidth, Scaled(360));

            _detected.Location = new Point(padding, top);
            _detected.MaximumSize = new Size(contentWidth, 0);

            if (_detected.Visible)
                top = _detected.Bottom + rowGap;

            // 备注与保存行：保存收藏不用填 API 地址，也不关闭窗口。
            PlaceLabel(_noteLabel, _noteBox);
            _noteBox.Width = Math.Min(contentWidth - labelWidth, Scaled(420));
            top = _noteBox.Bottom + rowGap;

            var secondaryHeight = Math.Max(
                Scaled(28), TextRenderer.MeasureText("保存 ID", Font).Height + Scaled(10));
            var saveWidth = Math.Max(
                Scaled(96), TextRenderer.MeasureText("保存 ID", Font).Width + Scaled(24));
            var manageWidth = Math.Max(
                Scaled(150),
                TextRenderer.MeasureText("管理已保存的 ID…", Font).Width + Scaled(24));

            _saveIdButton.Bounds = new Rectangle(
                padding + labelWidth, top, saveWidth, secondaryHeight);
            _manageIdsButton.Bounds = new Rectangle(
                _saveIdButton.Right + gap, top, manageWidth, secondaryHeight);
            top = _saveIdButton.Bottom + rowGap;

            _error.Location = new Point(padding, top);
            _error.MaximumSize = new Size(contentWidth, 0);

            top += Math.Max(Scaled(20), _error.PreferredSize.Height) + Scaled(8);

            var buttonTop = top;
            var buttonWidth = Math.Max(
                Scaled(96), TextRenderer.MeasureText("获取…", Font).Width + Scaled(24));
            var buttonHeight = Scaled(30);

            _cancelButton.Bounds = new Rectangle(
                width - padding - buttonWidth, buttonTop, buttonWidth, buttonHeight);
            _fetchButton.Bounds = new Rectangle(
                _cancelButton.Left - Scaled(8) - buttonWidth, buttonTop, buttonWidth, buttonHeight);

            ClientSize = new Size(width, buttonTop + buttonHeight + padding);
        }
    }
}

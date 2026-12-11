using System;
using System.Drawing;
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
        private const int DesignWidth = 580;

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
        private readonly Label _detected = new Label();
        private readonly Label _error = new Label();
        private readonly Button _fetchButton = new Button();
        private readonly Button _cancelButton = new Button();

        private MetingRequest? _result;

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
                         + "也可以直接粘贴网易云 / QQ 分享链接（平台和类型会按链接识别）。\n"
                         + "获取后先预览勾选，再决定加入哪些；不下载文件、不改文件标签、不自动播放。";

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
                _idLabel, _idBox, _detected, _error, _fetchButton, _cancelButton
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

        /// <summary>
        /// 粘贴链接时在本机做一次识别，同步平台 / 类型并把结果显示出来。
        /// 不联网；识别失败只把提示清掉，按「获取」时才报具体原因。
        /// </summary>
        private void UpdateDetectedReference()
        {
            var text = _idBox.Text.Trim();
            var looksLikeLink = text.Contains("://", StringComparison.Ordinal) ||
                                text.Contains('/') ||
                                text.Contains('?') ||
                                text.Contains('#') ||
                                text.Contains('.');

            if (!looksLikeLink || text.Length == 0)
            {
                _detected.Text = string.Empty;
                _detected.Visible = false;
                _error.Text = string.Empty;
                ApplyDpiLayout();
                return;
            }

            if (!Meting.TryParseReference(text, SelectedServer, SelectedKind, out var reference, out _) ||
                reference == null)
            {
                _detected.Text = string.Empty;
                _detected.Visible = false;
                _error.Text = string.Empty;
                ApplyDpiLayout();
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

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        private MetingServer SelectedServer =>
            _serverBox.SelectedIndex == 1 ? MetingServer.Tencent : MetingServer.Netease;

        private MetingKind SelectedKind =>
            _playlistRadio.Checked ? MetingKind.Playlist : MetingKind.Song;

        private void AcceptRequest()
        {
            if (!TryBuildRequest(out var request, out var error))
            {
                _error.Text = error;
                ApplyDpiLayout();
                return;
            }

            _result = request;
            DialogResult = DialogResult.OK;
            Close();
        }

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
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            foreach (var box in new[] { _addressBox, _idBox })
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

            _error.Location = new Point(padding, top);
            _error.MaximumSize = new Size(contentWidth, 0);

            top += Math.Max(Scaled(20), _error.PreferredSize.Height) + Scaled(8);

            var buttonTop = top;
            var buttonWidth = Scaled(96);
            var buttonHeight = Scaled(30);

            _cancelButton.Bounds = new Rectangle(
                width - padding - buttonWidth, buttonTop, buttonWidth, buttonHeight);
            _fetchButton.Bounds = new Rectangle(
                _cancelButton.Left - Scaled(8) - buttonWidth, buttonTop, buttonWidth, buttonHeight);

            ClientSize = new Size(width, buttonTop + buttonHeight + padding);
        }
    }
}

using System;
using System.Drawing;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 在线歌词手动搜索的查询框（1.40.0）。
    /// <para>
    /// 标签里的曲名 / 歌手不对时，先在这里改一改再搜；窗口本身不发请求、不写缓存，
    /// 只把 <see cref="OnlineSearchQuery"/> 交回主窗体。查询词不落盘。
    /// </para>
    /// </summary>
    internal sealed class OnlineSearchDialog : Form
    {
        private const int DesignWidth = 520;

        private readonly Label _hint = new Label();
        private readonly Label _titleLabel = new Label();
        private readonly TextBox _titleBox = new TextBox();
        private readonly Label _artistLabel = new Label();
        private readonly TextBox _artistBox = new TextBox();
        private readonly Label _albumLabel = new Label();
        private readonly TextBox _albumBox = new TextBox();
        private readonly Label _error = new Label();
        private readonly Button _searchButton = new Button();
        private readonly Button _cancelButton = new Button();

        private OnlineSearchQuery? _result;

        internal OnlineSearchQuery? ResultForTest => _result;

        internal string ErrorForTest => _error.Text;

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        internal OnlineSearchDialog(string? title, string? album, string? artist)
        {
            Text = "按歌名 / 歌手搜索";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _hint.AutoSize = true;
            _hint.Text = "标签里的曲名 / 歌手不对时，改一改再搜；至少填一项。"
                         + "结果仍按手选缓存，搜索词不会保存。";

            _titleLabel.AutoSize = true;
            _titleLabel.Text = "曲名：";

            _titleBox.MaxLength = OnlineSearchQuery.MaximumLength;
            _titleBox.Text = title ?? string.Empty;

            _artistLabel.AutoSize = true;
            _artistLabel.Text = "歌手：";

            _artistBox.MaxLength = OnlineSearchQuery.MaximumLength;
            _artistBox.Text = artist ?? string.Empty;

            _albumLabel.AutoSize = true;
            _albumLabel.Text = "专辑：";

            _albumBox.MaxLength = OnlineSearchQuery.MaximumLength;
            _albumBox.Text = album ?? string.Empty;

            _error.AutoSize = true;
            _error.ForeColor = Color.Firebrick;
            _error.MaximumSize = new Size(Scaled(DesignWidth) - Scaled(28), 0);

            _searchButton.Text = "搜索";
            _searchButton.Click += (s, e) => AcceptQuery();

            _cancelButton.Text = "取消";
            _cancelButton.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                _hint, _titleLabel, _titleBox, _artistLabel, _artistBox,
                _albumLabel, _albumBox, _error, _searchButton, _cancelButton
            });

            AcceptButton = _searchButton;
            CancelButton = _cancelButton;

            ApplyDpiLayout();
            ActiveControl = _titleBox;
            _titleBox.SelectAll();
        }

        /// <summary>打开窗口并返回查询；取消返回 <c>null</c>。</summary>
        internal static OnlineSearchQuery? Show(
            IWin32Window owner,
            ThemePalette palette,
            string? title,
            string? album,
            string? artist)
        {
            using var dialog = new OnlineSearchDialog(title, album, artist);

            dialog.ApplyPalette(palette);
            dialog.ShowDialog(owner);

            return dialog._result;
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

        private void ApplyPalette(ThemePalette palette)
        {
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            foreach (var box in new[] { _titleBox, _artistBox, _albumBox })
            {
                box.BackColor = palette.ListBack;
                box.ForeColor = palette.ListFore;
            }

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
                        label.ForeColor = label == _error ? Color.Firebrick : palette.ListFore;
                        break;
                }
            }
        }

        private void AcceptQuery()
        {
            if (!TryBuildQuery(out var query, out var error))
            {
                _error.Text = error;
                ApplyDpiLayout();
                return;
            }

            _result = query;
            DialogResult = DialogResult.OK;
            Close();
        }

        internal bool TryBuildQuery(out OnlineSearchQuery? query, out string error)
        {
            return OnlineSearchQuery.TryCreate(
                _titleBox.Text, _albumBox.Text, _artistBox.Text, out query, out error);
        }

        internal OnlineSearchQuery? BuildQueryForTest()
        {
            if (!TryBuildQuery(out var query, out var error))
            {
                _error.Text = error;
                ApplyDpiLayout();
                return null;
            }

            return query;
        }

        internal void SetFieldsForTest(string? title, string? album, string? artist)
        {
            _titleBox.Text = title ?? string.Empty;
            _albumBox.Text = album ?? string.Empty;
            _artistBox.Text = artist ?? string.Empty;
        }

        internal void CancelForTest() => _cancelButton.PerformClick();

        private void ApplyDpiLayout()
        {
            var padding = Scaled(14);
            var gap = Scaled(10);
            var fieldHeight = Math.Max(Scaled(24), _titleBox.PreferredHeight);
            var width = Scaled(DesignWidth);
            var fieldWidth = width - padding * 2 - Scaled(54);

            _hint.Location = new Point(padding, padding);
            _hint.MaximumSize = new Size(width - padding * 2, 0);

            var top = _hint.Bottom + Scaled(12);

            void Place(Label label, TextBox box)
            {
                label.Location = new Point(padding, top + Scaled(4));
                box.Bounds = new Rectangle(
                    padding + Scaled(54), top, fieldWidth, fieldHeight);
                top = box.Bottom + gap;
            }

            Place(_titleLabel, _titleBox);
            Place(_artistLabel, _artistBox);
            Place(_albumLabel, _albumBox);

            _error.Location = new Point(padding, top);
            _error.MaximumSize = new Size(width - padding * 2, 0);
            top += Math.Max(Scaled(20), _error.PreferredSize.Height) + Scaled(8);

            var buttonTop = top;
            _cancelButton.Bounds = new Rectangle(
                width - padding - Scaled(90), buttonTop, Scaled(90), Scaled(30));
            _searchButton.Bounds = new Rectangle(
                _cancelButton.Left - Scaled(8) - Scaled(90), buttonTop, Scaled(90), Scaled(30));

            ClientSize = new Size(width, buttonTop + Scaled(30) + padding);
        }
    }
}

using System;
using System.Drawing;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 添加书签 / 修改备注的小窗口（1.52.0）。
    /// <para>
    /// 备注规范化和写盘由 <see cref="PlaybackBookmarks"/> 负责，窗口只通过回调交结果。
    /// 写盘失败时窗口不关、文字不丢，错误直接显示在输入框下面，用户能重试或取消。
    /// </para>
    /// </summary>
    internal sealed class BookmarkNoteDialog : Form
    {
        private const int DesignWidth = 480;

        private readonly Label _hint = new Label();
        private readonly TextBox _noteBox = new TextBox();
        private readonly Label _error = new Label();
        private readonly Button _save = new Button();
        private readonly Button _cancel = new Button();
        private readonly Func<string, string?> _commit;

        private string? _result;
        private bool _committing;

        internal BookmarkNoteDialog(string title, string hint, string? note, Func<string, string?> commit)
        {
            _commit = commit ?? throw new ArgumentNullException(nameof(commit));

            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _hint.AutoSize = true;
            _hint.Text = hint;

            _noteBox.MaxLength = PlaybackBookmarks.MaximumNoteLength;
            _noteBox.PlaceholderText = "可选，最多 " + PlaybackBookmarks.MaximumNoteLength + " 个字符";
            _noteBox.Text = note ?? string.Empty;
            _noteBox.TextChanged += (s, e) =>
            {
                if (_error.Visible) ClearError();
            };

            _error.AutoSize = true;
            _error.Visible = false;

            _save.Text = "保存";
            _save.Click += (s, e) => AcceptNote();

            _cancel.Text = "取消";
            _cancel.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[] { _hint, _noteBox, _error, _save, _cancel });

            AcceptButton = _save;
            CancelButton = _cancel;

            ApplyDpiLayout();
            _noteBox.SelectAll();
        }

        /// <summary>确认并保存成功返回规范化后的备注；取消返回 <c>null</c>。空串是有效结果。</summary>
        internal static string? Show(
            IWin32Window owner, ThemePalette palette, string title, string hint,
            string? note, Func<string, string?> commit)
        {
            using var dialog = new BookmarkNoteDialog(title, hint, note, commit);
            dialog.ApplyPalette(palette);
            dialog.ShowDialog(owner);
            return dialog._result;
        }

        internal string? ResultForTest => _result;

        internal string ErrorForTest => _error.Text;

        internal bool ErrorVisibleForTest => _error.Visible;

        internal bool SaveEnabledForTest => _save.Enabled;

        internal string NoteForTest => _noteBox.Text;

        internal void SetNoteForTest(string? note) => _noteBox.Text = note ?? string.Empty;

        internal void AcceptForTest() => AcceptNote();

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

        private void AcceptNote()
        {
            if (_committing) return;

            if (!PlaybackBookmarks.TryNormalizeNote(_noteBox.Text, out var note, out var error))
            {
                ShowError(error);
                return;
            }

            _committing = true;
            _save.Enabled = false;

            try
            {
                error = _commit(note) ?? string.Empty;

                if (error.Length > 0)
                {
                    ShowError(error);
                    return;
                }

                _result = note;
                _error.Visible = false;
                _error.Text = string.Empty;
                DialogResult = DialogResult.OK;
                Close();
            }
            finally
            {
                _committing = false;
                if (!IsDisposed) _save.Enabled = true;
            }
        }

        private void ShowError(string error)
        {
            _error.Text = string.IsNullOrWhiteSpace(error) ? "没有保存成功，请重试" : error;
            _error.Visible = true;
            ApplyDpiLayout();
            _noteBox.Focus();
        }

        private void ClearError()
        {
            _error.Visible = false;
            _error.Text = string.Empty;
            ApplyDpiLayout();
        }

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        private void ApplyPalette(ThemePalette palette)
        {
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _hint.ForeColor = palette.HintFore;
            _error.ForeColor = palette.ErrorFore;
            _noteBox.BackColor = palette.ListBack;
            _noteBox.ForeColor = palette.ListFore;

            foreach (var button in new[] { _save, _cancel })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.MenuBack;
                button.ForeColor = palette.MenuFore;
                button.FlatAppearance.BorderColor = palette.MenuBorder;
            }

            _save.BackColor = palette.Accent;
        }

        private void ApplyDpiLayout()
        {
            var padding = Scaled(14);
            var gap = Scaled(10);
            var width = Scaled(DesignWidth);
            var contentWidth = width - padding * 2;

            _hint.Location = new Point(padding, padding);
            _hint.MaximumSize = new Size(contentWidth, 0);

            _noteBox.Location = new Point(padding, _hint.Bottom + gap);
            _noteBox.Width = contentWidth;

            var top = _noteBox.Bottom + Scaled(8);

            if (_error.Visible)
            {
                _error.Location = new Point(padding, top);
                _error.MaximumSize = new Size(contentWidth, 0);
                top = _error.Bottom + Scaled(8);
            }

            var buttonHeight = Math.Max(
                Scaled(30), TextRenderer.MeasureText("保存", Font).Height + Scaled(12));
            var buttonWidth = Math.Max(
                Scaled(92), TextRenderer.MeasureText("取消", Font).Width + Scaled(24));

            _cancel.Bounds = new Rectangle(
                width - padding - buttonWidth, top, buttonWidth, buttonHeight);
            _save.Bounds = new Rectangle(
                _cancel.Left - gap - buttonWidth, top, buttonWidth, buttonHeight);

            ClientSize = new Size(width, _save.Bottom + padding);
        }
    }
}

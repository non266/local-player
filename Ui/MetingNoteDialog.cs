using System;
using System.Drawing;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 「修改备注」小窗口（1.48.0）。只收集一段备注；空串表示清空。
    /// 备注的规范化和写盘由 <see cref="MetingIds"/> 负责，窗口不碰文件。
    /// </summary>
    internal sealed class MetingNoteDialog : Form
    {
        private const int DesignWidth = 460;

        private readonly Label _hint = new Label();
        private readonly TextBox _noteBox = new TextBox();
        private readonly Label _error = new Label();
        private readonly Button _save = new Button();
        private readonly Button _cancel = new Button();

        private string? _result;

        internal MetingNoteDialog(string? note)
        {
            Text = "修改 ID 备注";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _hint.AutoSize = true;
            _hint.Text = "备注只说明这条 ID，不会成为歌曲标题或文件名。留空可以清除备注。";

            _noteBox.PlaceholderText = "可选，最多 " + MetingIds.MaximumNoteLength + " 个字符";
            _noteBox.Text = note ?? string.Empty;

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

        /// <summary>返回规范化后的备注；取消返回 <c>null</c>。空串是有效结果。</summary>
        internal static string? Show(IWin32Window owner, ThemePalette palette, string? note)
        {
            using var dialog = new MetingNoteDialog(note);
            dialog.ApplyPalette(palette);
            dialog.ShowDialog(owner);
            return dialog._result;
        }

        internal string? ResultForTest => _result;

        internal string ErrorForTest => _error.Text;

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
            if (!MetingIds.TryNormalizeNote(_noteBox.Text, out var note, out var error))
            {
                _error.Text = error;
                _error.Visible = true;
                ApplyDpiLayout();
                return;
            }

            _result = note;
            DialogResult = DialogResult.OK;
            Close();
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

            if (_noteBox.Text.Length > 0 || _error.Visible)
            {
                _error.Location = new Point(padding, top);
                _error.MaximumSize = new Size(contentWidth, 0);
                if (_error.Visible) top = _error.Bottom + Scaled(8);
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

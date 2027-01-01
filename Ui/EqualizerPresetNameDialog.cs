using System;
using System.Drawing;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>给自定义均衡器预置起名或改名。只做本地格式校验，重名留给存储层判断。</summary>
    internal sealed class EqualizerPresetNameDialog : Form
    {
        private readonly TextBox _nameBox = new TextBox();
        private readonly Label _prompt = new Label();
        private readonly Label _error = new Label();
        private readonly FlowLayoutPanel _buttons = new FlowLayoutPanel();
        private readonly Button _okButton = new Button();
        private readonly Button _cancelButton = new Button();

        internal EqualizerPresetNameDialog(string title, string prompt, string initial, ThemePalette palette)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            Font = UiFonts.Sidebar;
            ClientSize = new Size(430, 176);
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _prompt.AutoSize = true;
            _prompt.Text = prompt;
            _prompt.Location = new Point(18, 16);

            _nameBox.Location = new Point(18, 44);
            _nameBox.Width = 394;
            _nameBox.Text = initial;
            _nameBox.MaxLength = EqualizerPresetStore.MaximumNameLength;
            _nameBox.AccessibleName = "预设名称";

            _error.AutoSize = false;
            _error.Location = new Point(18, 76);
            _error.Size = new Size(394, 36);
            _error.ForeColor = palette.ErrorFore;
            _error.Text = string.Empty;

            _buttons.Dock = DockStyle.Bottom;
            _buttons.Height = 46;
            _buttons.FlowDirection = FlowDirection.RightToLeft;
            _buttons.WrapContents = false;
            _buttons.Padding = new Padding(10, 8, 12, 4);
            _buttons.BackColor = palette.WindowBack;

            _okButton.Text = "确定";
            _okButton.AutoSize = true;
            _okButton.MinimumSize = new Size(78, 28);
            _okButton.Click += (s, e) => Confirm();

            _cancelButton.Text = "取消";
            _cancelButton.AutoSize = true;
            _cancelButton.MinimumSize = new Size(78, 28);
            _cancelButton.DialogResult = DialogResult.Cancel;

            _buttons.Controls.Add(_cancelButton);
            _buttons.Controls.Add(_okButton);

            Controls.Add(_error);
            Controls.Add(_nameBox);
            Controls.Add(_prompt);
            Controls.Add(_buttons);

            AcceptButton = _okButton;
            CancelButton = _cancelButton;

            foreach (Control control in Controls)
            {
                if (control is Button button)
                {
                    button.FlatStyle = FlatStyle.Flat;
                    button.BackColor = palette.MenuBack;
                    button.ForeColor = palette.MenuFore;
                    button.FlatAppearance.BorderColor = palette.MenuBorder;
                }
            }

            foreach (Control control in _buttons.Controls)
            {
                if (control is Button button)
                {
                    button.FlatStyle = FlatStyle.Flat;
                    button.BackColor = palette.MenuBack;
                    button.ForeColor = palette.MenuFore;
                    button.FlatAppearance.BorderColor = palette.MenuBorder;
                }
            }

            Shown += (s, e) =>
            {
                _nameBox.Focus();
                _nameBox.SelectAll();
            };
        }

        private void Confirm()
        {
            var name = _nameBox.Text.Trim();
            if (name.Length == 0)
            {
                _error.Text = "预设名称不能为空";
                _nameBox.Focus();
                return;
            }

            if (name.Length > EqualizerPresetStore.MaximumNameLength)
            {
                _error.Text = $"预设名称最多 {EqualizerPresetStore.MaximumNameLength} 个字";
                _nameBox.Focus();
                return;
            }

            foreach (var ch in name)
            {
                if (char.IsControl(ch))
                {
                    _error.Text = "预设名称不能包含换行或控制字符";
                    _nameBox.Focus();
                    return;
                }
            }

            DialogResult = DialogResult.OK;
            Close();
        }

        public static string? Ask(
            IWin32Window owner,
            string title,
            string prompt,
            string initial,
            ThemePalette palette)
        {
            using var dialog = new EqualizerPresetNameDialog(title, prompt, initial, palette);
            return dialog.ShowDialog(owner) == DialogResult.OK ? dialog._nameBox.Text.Trim() : null;
        }

        internal TextBox NameBoxForTest => _nameBox;

        internal Label ErrorForTest => _error;

        internal void ConfirmForTest() => Confirm();
    }
}

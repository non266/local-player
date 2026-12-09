using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 整理歌单（1.40.0）：给选中的一份或几份歌单改虚拟分组 / 标签。
    /// <para>
    /// 窗口只负责收集“要改什么”；写盘、批量原子更新在 <see cref="PlaylistOrganizer.UpdateMany"/>。
    /// 多选时两个复选框默认都不勾：没勾的那一项保持每份歌单原样。
    /// </para>
    /// </summary>
    internal sealed class PlaylistOrganizeDialog : Form
    {
        private const int DesignWidth = 560;

        internal sealed class Plan
        {
            internal Plan(bool changeFolder, string folder, bool changeTags, IReadOnlyList<string> tags)
            {
                ChangeFolder = changeFolder;
                Folder = folder;
                ChangeTags = changeTags;
                Tags = tags;
            }

            internal bool ChangeFolder { get; }

            internal string Folder { get; }

            internal bool ChangeTags { get; }

            internal IReadOnlyList<string> Tags { get; }
        }

        private readonly Label _hint = new Label();
        private readonly CheckBox _changeFolder = new CheckBox();
        private readonly Label _folderLabel = new Label();
        private readonly ComboBox _folderBox = new ComboBox();
        private readonly CheckBox _changeTags = new CheckBox();
        private readonly Label _tagsLabel = new Label();
        private readonly TextBox _tagsBox = new TextBox();
        private readonly Label _error = new Label();
        private readonly Button _okButton = new Button();
        private readonly Button _cancelButton = new Button();

        private Plan? _result;

        internal Plan? ResultForTest => _result;

        internal string ErrorForTest => _error.Text;

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        internal PlaylistOrganizeDialog(
            int selectedCount,
            IReadOnlyList<string> folders,
            string? folder,
            IReadOnlyList<string> tags,
            bool multiple)
        {
            Text = "整理歌单";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowInTaskbar = false;
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _hint.AutoSize = true;
            _hint.Text = "分组和标签只记在歌单库里，不会移动磁盘上的 m3u8 文件。"
                         + Environment.NewLine
                         + (multiple
                             ? $"选中 {selectedCount} 份歌单；勾选要改的项，没勾的保持每份原样。"
                             : "选中 1 份歌单。");

            _changeFolder.Text = "修改分组";
            _changeFolder.AutoSize = true;

            _folderLabel.AutoSize = true;
            _folderLabel.Text = "分组：";

            _folderBox.DropDownStyle = ComboBoxStyle.DropDown;

            // 不按上限截断输入：超长 / 超层要在 TryNormalizeFolder 里明确报错，
            // 而不是悄悄截成合法值。
            _folderBox.MaxLength = 512;

            foreach (var item in (folders ?? Array.Empty<string>())
                         .Where(value => !string.IsNullOrWhiteSpace(value))
                         .Distinct(StringComparer.CurrentCultureIgnoreCase)
                         .OrderBy(value => value, StringComparer.CurrentCultureIgnoreCase))
            {
                _folderBox.Items.Add(item);
            }

            _changeTags.Text = "修改标签（留空 = 清空）";
            _changeTags.AutoSize = true;

            _tagsLabel.AutoSize = true;
            _tagsLabel.Text = "标签：";

            _tagsBox.MaxLength = 1024;
            _tagsBox.PlaceholderText = "多个标签用逗号 / 分号分隔";

            _error.AutoSize = true;
            _error.ForeColor = Color.Firebrick;
            _error.MaximumSize = new Size(Scaled(DesignWidth) - Scaled(28), 0);

            _okButton.Text = "确定";
            _okButton.Click += (s, e) => AcceptPlan();

            _cancelButton.Text = "取消";
            _cancelButton.DialogResult = DialogResult.Cancel;

            _changeFolder.Checked = !multiple;
            _changeTags.Checked = !multiple;
            _folderBox.Text = folder ?? string.Empty;
            _tagsBox.Text = string.Join(", ", tags ?? Array.Empty<string>());

            _changeFolder.CheckedChanged += (s, e) => UpdateEnabledState();
            _changeTags.CheckedChanged += (s, e) => UpdateEnabledState();

            Controls.AddRange(new Control[]
            {
                _hint, _changeFolder, _folderLabel, _folderBox,
                _changeTags, _tagsLabel, _tagsBox, _error, _okButton, _cancelButton
            });

            AcceptButton = _okButton;
            CancelButton = _cancelButton;

            UpdateEnabledState();
            ApplyDpiLayout();
        }

        /// <summary>打开窗口并返回用户计划；取消返回 <c>null</c>。</summary>
        internal static Plan? Show(
            IWin32Window owner,
            ThemePalette palette,
            int selectedCount,
            IReadOnlyList<string> folders,
            string? folder,
            IReadOnlyList<string> tags,
            bool multiple)
        {
            using var dialog = new PlaylistOrganizeDialog(
                selectedCount, folders, folder, tags, multiple);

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

            _folderBox.BackColor = palette.ListBack;
            _folderBox.ForeColor = palette.ListFore;

            _tagsBox.BackColor = palette.ListBack;
            _tagsBox.ForeColor = palette.ListFore;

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

                    case CheckBox check:
                        check.ForeColor = palette.ListFore;
                        break;
                }
            }
        }

        private void UpdateEnabledState()
        {
            _folderBox.Enabled = _changeFolder.Checked;
            _tagsBox.Enabled = _changeTags.Checked;
        }

        private void AcceptPlan()
        {
            if (!TryBuildPlan(out var plan, out var error))
            {
                _error.Text = error;
                ApplyDpiLayout();
                return;
            }

            _result = plan;
            DialogResult = DialogResult.OK;
            Close();
        }

        internal bool TryBuildPlan(out Plan? plan, out string error)
        {
            plan = null;
            error = string.Empty;

            if (!_changeFolder.Checked && !_changeTags.Checked)
            {
                error = "至少勾选「修改分组」或「修改标签」其中一项。";
                return false;
            }

            var folder = string.Empty;

            if (_changeFolder.Checked &&
                !PlaylistOrganizer.TryNormalizeFolder(_folderBox.Text, out folder, out error))
            {
                return false;
            }

            IReadOnlyList<string> tags = Array.Empty<string>();

            if (_changeTags.Checked &&
                !PlaylistOrganizer.TryParseTags(_tagsBox.Text, out tags, out error))
            {
                return false;
            }

            plan = new Plan(_changeFolder.Checked, folder, _changeTags.Checked, tags);
            return true;
        }

        internal Plan? BuildPlanForTest()
        {
            if (!TryBuildPlan(out var plan, out var error))
            {
                _error.Text = error;
                ApplyDpiLayout();
                return null;
            }

            return plan;
        }

        internal void SetFieldsForTest(
            bool changeFolder, string folder, bool changeTags, string tags)
        {
            _changeFolder.Checked = changeFolder;
            _changeTags.Checked = changeTags;
            _folderBox.Text = folder;
            _tagsBox.Text = tags;
            UpdateEnabledState();
        }

        internal void CancelForTest() => _cancelButton.PerformClick();

        private void ApplyDpiLayout()
        {
            var padding = Scaled(14);
            var gap = Scaled(8);
            var width = Scaled(DesignWidth);
            var fieldHeight = Scaled(26);

            _hint.Location = new Point(padding, Scaled(12));
            _hint.MaximumSize = new Size(width - padding * 2, 0);

            var top = _hint.Bottom + Scaled(12);

            _changeFolder.Location = new Point(padding, top);
            top += _changeFolder.PreferredSize.Height + Scaled(6);

            _folderLabel.Location = new Point(padding, top + Scaled(4));
            _folderBox.Bounds = new Rectangle(
                _folderLabel.Right + gap, top, width - padding * 2 - _folderLabel.Width - gap, fieldHeight);
            top += fieldHeight + Scaled(12);

            _changeTags.Location = new Point(padding, top);
            top += _changeTags.PreferredSize.Height + Scaled(6);

            _tagsLabel.Location = new Point(padding, top + Scaled(4));
            _tagsBox.Bounds = new Rectangle(
                _tagsLabel.Right + gap, top, width - padding * 2 - _tagsLabel.Width - gap, fieldHeight);
            top += fieldHeight + Scaled(10);

            _error.Location = new Point(padding, top);
            _error.MaximumSize = new Size(width - padding * 2, 0);
            top += Math.Max(Scaled(20), _error.PreferredSize.Height) + Scaled(10);

            var buttonTop = top;
            _okButton.Bounds = new Rectangle(
                width - padding - Scaled(90) - gap - Scaled(90), buttonTop, Scaled(90), Scaled(30));
            _cancelButton.Bounds = new Rectangle(
                width - padding - Scaled(90), buttonTop, Scaled(90), Scaled(30));

            ClientSize = new Size(width, buttonTop + Scaled(30) + Scaled(14));
        }
    }
}

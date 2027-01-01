using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 自定义均衡器预置的管理窗口。它只管预置库：应用哪一套仍在均衡器窗口 / 主菜单里选。
    /// 每次操作直接写库，失败时显示原因并保持原列表。
    /// </summary>
    internal sealed class EqualizerPresetManagerDialog : Form
    {
        private readonly EqualizerPresetStore _store;
        private readonly ThemePalette _palette;
        private readonly Label _notice = new Label();
        private readonly ListView _list = new ListView();
        private readonly FlowLayoutPanel _buttons = new FlowLayoutPanel();
        private readonly Button _renameButton = new Button();
        private readonly Button _deleteButton = new Button();
        private readonly Button _importButton = new Button();
        private readonly Button _exportButton = new Button();
        private readonly Button _closeButton = new Button();

        public EqualizerPresetManagerDialog(EqualizerPresetStore store, ThemePalette palette)
        {
            _store = store;
            _palette = palette;

            Text = "自定义均衡器预置";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;
            MaximizeBox = true;
            Font = UiFonts.Sidebar;
            ClientSize = new Size(760, 440);
            MinimumSize = new Size(620, 340);
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _notice.Dock = DockStyle.Top;
            _notice.Height = 46;
            _notice.Padding = new Padding(12, 10, 12, 6);
            _notice.TextAlign = ContentAlignment.MiddleLeft;
            _notice.ForeColor = palette.HintFore;
            _notice.Text = _store.IsReadOnly
                ? _store.LoadError
                : "预置单独保存；应用、保存当前曲线在均衡器窗口或「播放 → 均衡器」里操作。";

            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.HideSelection = false;
            _list.MultiSelect = false;
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _list.AccessibleName = "自定义均衡器预置列表";
            _list.Columns.Add("名称", 220);
            _list.Columns.Add("前置增益", 100);
            _list.Columns.Add("频段曲线（dB）", 290);
            _list.Columns.Add("修改时间", 140);
            _list.SelectedIndexChanged += (s, e) => UpdateButtonState();
            _list.DoubleClick += (s, e) => RenameSelected();

            _buttons.Dock = DockStyle.Bottom;
            _buttons.Height = 52;
            _buttons.FlowDirection = FlowDirection.RightToLeft;
            _buttons.WrapContents = false;
            _buttons.Padding = new Padding(12, 10, 12, 6);
            _buttons.BackColor = palette.WindowBack;

            _renameButton.Text = "重命名…";
            _renameButton.Click += (s, e) => RenameSelected();

            _deleteButton.Text = "删除";
            _deleteButton.Click += (s, e) => DeleteSelected();

            _importButton.Text = "导入…";
            _importButton.Click += (s, e) => ImportPresets();

            _exportButton.Text = "导出全部…";
            _exportButton.Click += (s, e) => ExportPresets();

            _closeButton.Text = "关闭";
            _closeButton.DialogResult = DialogResult.OK;

            foreach (var button in new[] { _renameButton, _deleteButton, _importButton, _exportButton, _closeButton })
            {
                button.AutoSize = true;
                button.MinimumSize = new Size(86, 30);
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.MenuBack;
                button.ForeColor = palette.MenuFore;
                button.FlatAppearance.BorderColor = palette.MenuBorder;
                _buttons.Controls.Add(button);
            }

            Controls.Add(_list);
            Controls.Add(_notice);
            Controls.Add(_buttons);
            AcceptButton = _closeButton;
            CancelButton = _closeButton;

            RefreshList();
        }

        public bool Changed { get; private set; }

        private EqualizerCustomPreset? Selected =>
            _list.SelectedItems.Count == 1
                ? _list.SelectedItems[0].Tag as EqualizerCustomPreset
                : null;

        private void RefreshList(string? selectId = null)
        {
            _list.BeginUpdate();

            try
            {
                _list.Items.Clear();

                foreach (var preset in _store.Presets
                             .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase))
                {
                    var item = new ListViewItem(preset.Name) { Tag = preset };
                    item.SubItems.Add(FormatGain(preset.Preamp));
                    item.SubItems.Add(string.Join(" / ", preset.Amps.Select(a =>
                        (a > 0 ? "+" : string.Empty) + a.ToString("0.#", System.Globalization.CultureInfo.CurrentCulture))));
                    item.SubItems.Add(FormatTime(preset.UpdatedUtc));
                    _list.Items.Add(item);

                    if (selectId != null &&
                        string.Equals(preset.Id, selectId, StringComparison.OrdinalIgnoreCase))
                        item.Selected = true;
                }
            }
            finally
            {
                _list.EndUpdate();
            }

            if (_store.IsReadOnly)
            {
                _notice.Text = _store.LoadError;
                _notice.ForeColor = _palette.ErrorFore;
            }

            UpdateButtonState();
        }

        private void UpdateButtonState()
        {
            var has = Selected != null;
            _renameButton.Enabled = has && !_store.IsReadOnly;
            _deleteButton.Enabled = has && !_store.IsReadOnly;
            _importButton.Enabled = !_store.IsReadOnly;
            _exportButton.Enabled = _store.Presets.Count > 0;
        }

        private void RenameSelected()
        {
            var preset = Selected;
            if (preset == null || _store.IsReadOnly) return;

            var name = EqualizerPresetNameDialog.Ask(
                this,
                "重命名均衡器预置",
                "新的预设名称：",
                preset.Name,
                _palette);

            if (name == null) return;

            if (!_store.Rename(preset.Id, name, out var error))
            {
                MessageBox.Show(this, error, "重命名失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Changed = true;
            RefreshList(preset.Id);
        }

        private void DeleteSelected()
        {
            var preset = Selected;
            if (preset == null || _store.IsReadOnly) return;

            if (MessageBox.Show(
                    this,
                    $"删除自定义预置「{preset.Name}」？\n当前声音曲线不会被改成别的值。",
                    "删除均衡器预置",
                    MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Question) != DialogResult.OK)
                return;

            if (!_store.Delete(preset.Id, out var error))
            {
                MessageBox.Show(this, error, "删除失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Changed = true;
            RefreshList();
        }

        private void ImportPresets()
        {
            if (_store.IsReadOnly) return;

            using var dialog = new OpenFileDialog
            {
                Title = "导入自定义均衡器预置",
                Filter = "均衡器预置 (*.json)|*.json|所有文件|*.*",
                CheckFileExists = true
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            if (!_store.ImportFrom(dialog.FileName, out var added, out var skipped, out var error))
            {
                MessageBox.Show(this, error, "导入失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Changed = true;
            RefreshList();
            var message = $"导入完成：新增 {added} 套，跳过相同 {skipped} 套。";
            _notice.Text = message;
            _notice.ForeColor = _palette.HintFore;
            MessageBox.Show(this, message, "导入均衡器预置", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ExportPresets()
        {
            if (_store.Presets.Count == 0) return;

            using var dialog = new SaveFileDialog
            {
                Title = "导出全部自定义均衡器预置",
                Filter = "均衡器预置 (*.json)|*.json|所有文件|*.*",
                DefaultExt = "json",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = EqualizerPresetStore.FileName
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            if (!_store.ExportTo(dialog.FileName, out var error))
            {
                MessageBox.Show(this, error, "导出失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _notice.Text = "已导出 " + _store.Presets.Count + " 套自定义预置。";
            _notice.ForeColor = _palette.HintFore;
        }

        private static string FormatGain(float value)
        {
            var rounded = MathF.Round(value, 1);
            return (rounded > 0 ? "+" : string.Empty) + rounded.ToString("0.#") + " dB";
        }

        private static string FormatTime(DateTime utc) =>
            utc == default ? "—" : utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

        internal IReadOnlyList<EqualizerCustomPreset> PresetsForTest =>
            _list.Items.Cast<ListViewItem>().Select(i => (EqualizerCustomPreset)i.Tag!).ToList();

        internal void SelectForTest(string id)
        {
            foreach (ListViewItem item in _list.Items)
            {
                if (string.Equals(((EqualizerCustomPreset)item.Tag!).Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    item.Selected = true;
                    item.Focused = true;
                    _list.FocusedItem = item;
                    break;
                }
            }
        }

        internal void RefreshForTest() => RefreshList();
    }
}

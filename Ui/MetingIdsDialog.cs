using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 已保存的 Meting ID（1.48.0）：搜索、回填、改备注、删除。
    /// 它只是个本地窗口；不联网、不改设置、不修改当前播放列表。
    /// </summary>
    internal sealed class MetingIdsDialog : Form
    {
        private const int DesignWidth = 840;
        private const int DesignHeight = 520;

        private readonly TextBox _search = new TextBox();
        private readonly ListView _list = new ListView();
        private readonly Label _summary = new Label();
        private readonly Label _error = new Label();
        private readonly Label _notice = new Label();
        private readonly Button _use = new Button();
        private readonly Button _edit = new Button();
        private readonly Button _delete = new Button();
        private readonly Button _import = new Button();
        private readonly Button _export = new Button();
        private readonly Button _close = new Button();

        private ThemePalette? _palette;
        private MetingSavedId? _chosen;
        private bool _layingOut;
        private bool _updating;
        private int _totalCount;

        /// <summary>测试可注入“已存在时用哪种策略”；正常入口弹 Yes / No / Cancel。</summary>
        internal Func<MetingIdBatchResult, MetingIdImportConflictPolicy?>? ImportConflictPrompt;

        internal MetingIdsDialog()
        {
            Text = "已保存的 Meting ID";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            MinimumSize = new Size(720, 400);
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _search.PlaceholderText = "搜索备注、ID、平台或类型（本机搜索，不联网）";
            _search.TextChanged += (s, e) => RefreshRows(null);

            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.MultiSelect = true;
            _list.HideSelection = false;
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _list.ShowItemToolTips = true;
            _list.Columns.Add("备注", 330);
            _list.Columns.Add("类型", 84);
            _list.Columns.Add("平台", 114);
            _list.Columns.Add("ID", 190);
            _list.SelectedIndexChanged += (s, e) => UpdateSelection();
            _list.DoubleClick += (s, e) => UseSelected();
            _list.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete)
                {
                    DeleteSelected(confirm: true);
                    e.Handled = true;
                }
                else if (e.KeyCode == Keys.F2)
                {
                    EditSelected();
                    e.Handled = true;
                }
            };

            _summary.AutoSize = true;

            _error.AutoSize = true;
            _error.ForeColor = Color.Firebrick;

            _notice.AutoSize = true;

            _use.Text = "使用所选";
            _use.Click += (s, e) => UseSelected();

            _edit.Text = "修改备注…";
            _edit.Click += (s, e) => EditSelected();

            _delete.Text = "删除所选…";
            _delete.Click += (s, e) => DeleteSelected(confirm: true);

            _import.Text = "导入…";
            _import.Click += (s, e) => ImportFromFile();

            _export.Text = "导出全部…";
            _export.Click += (s, e) => ExportAllToFile();

            _close.Text = "关闭";
            _close.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                _search, _list, _summary, _notice, _error, _use, _edit, _delete,
                _import, _export, _close
            });

            AcceptButton = _use;
            CancelButton = _close;

            RefreshRows(null);
            ApplyDpiLayout();
        }

        /// <summary>返回要填回获取窗口的记录；取消 / 关闭返回 <c>null</c>。</summary>
        internal static MetingSavedId? Show(
            IWin32Window owner, ThemePalette palette)
        {
            using var dialog = new MetingIdsDialog();
            dialog.ApplyPalette(palette);
            dialog.ShowDialog(owner);
            return dialog._chosen;
        }

        internal int RowCountForTest => _list.Items.Count;

        internal string SummaryForTest => _summary.Text;

        internal string ErrorForTest => _error.Text;

        internal MetingSavedId? ChosenForTest => _chosen;

        internal bool UseEnabledForTest => _use.Enabled;

        internal bool EditEnabledForTest => _edit.Enabled;

        internal bool DeleteEnabledForTest => _delete.Enabled;

        internal bool ImportEnabledForTest => _import.Enabled;

        internal bool ExportEnabledForTest => _export.Enabled;

        internal string NoticeForTest => _notice.Text;

        internal void SetImportConflictPromptForTest(
            Func<MetingIdBatchResult, MetingIdImportConflictPolicy?> prompt) =>
            ImportConflictPrompt = prompt;

        internal void SetSearchForTest(string? text) => _search.Text = text ?? string.Empty;

        internal void SelectRowForTest(int index)
        {
            if (index < 0 || index >= _list.Items.Count)
            {
                _list.SelectedItems.Clear();
                return;
            }

            _list.Items[index].Selected = true;
            _list.Items[index].Focused = true;
        }

        internal void SelectRowsForTest(params int[] indexes)
        {
            _list.BeginUpdate();
            try
            {
                foreach (ListViewItem item in _list.Items) item.Selected = false;

                var first = true;
                foreach (var index in indexes.Distinct())
                {
                    if (index < 0 || index >= _list.Items.Count) continue;
                    _list.Items[index].Selected = true;
                    if (first)
                    {
                        _list.Items[index].Focused = true;
                        first = false;
                    }
                }
            }
            finally
            {
                _list.EndUpdate();
            }
        }

        internal int IndexOfForTest(MetingServer server, MetingKind kind, string id)
        {
            for (var i = 0; i < _list.Items.Count; i++)
            {
                if (_list.Items[i].Tag is MetingSavedId saved && SameId(saved, server, kind, id))
                    return i;
            }

            return -1;
        }

        internal void UseSelectedForTest() => UseSelected();

        internal bool DeleteSelectedForTest() => DeleteSelected(confirm: false);

        internal bool ImportFromPathForTest(string path) => ImportFromPath(path);

        internal bool ExportToPathForTest(string path) => ExportToPath(path);

        internal bool LayoutOkForTest()
        {
            var controls = new Control[]
            {
                _search, _list, _summary, _notice, _error, _use, _edit, _delete, _import, _export, _close
            }.Where(control => control.Visible).ToArray();

            foreach (var control in controls)
            {
                if (control.Left < 0 || control.Top < 0 ||
                    control.Right > ClientSize.Width || control.Bottom > ClientSize.Height)
                {
                    return false;
                }
            }

            for (var i = 0; i < controls.Length; i++)
            {
                for (var j = i + 1; j < controls.Length; j++)
                {
                    var bounds = Rectangle.Intersect(controls[i].Bounds, controls[j].Bounds);
                    if (bounds.Width > 0 && bounds.Height > 0) return false;
                }
            }

            foreach (var button in new[] { _use, _edit, _delete, _import, _export, _close })
            {
                if (TextRenderer.MeasureText(button.Text, button.Font).Width + Scaled(24) > button.Width)
                    return false;
            }

            return true;
        }

        internal bool ApplyNoteForTest(string? note)
        {
            var selected = Selected();
            if (selected == null) return false;

            var result = MetingIds.UpdateNote(selected.Server, selected.Kind, selected.Id, note);
            if (!result.Ok)
            {
                ShowError(result.Error);
                ApplyDpiLayout();
                return false;
            }

            ShowError(string.Empty);
            RefreshRows(new[] { selected });
            return true;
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

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            if (_layingOut || !IsHandleCreated || WindowState == FormWindowState.Minimized)
                return;

            ApplyDpiLayout();
        }

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        private MetingSavedId? Selected() =>
            _list.SelectedItems.Count == 1 ? _list.SelectedItems[0].Tag as MetingSavedId : null;

        private List<MetingSavedId> SelectedMany() =>
            _list.SelectedItems.Cast<ListViewItem>()
                .Select(item => item.Tag as MetingSavedId)
                .Where(item => item != null)
                .Select(item => item!)
                .ToList();

        private void RefreshRows(IReadOnlyCollection<MetingSavedId>? keepSelected = null)
        {
            if (_updating) return;

            _updating = true;

            try
            {
                var loadError = MetingIds.LoadError;
                var warning = MetingIds.LoadWarning;
                IReadOnlyList<MetingSavedId> rows;

                if (loadError != null)
                {
                    rows = Array.Empty<MetingSavedId>();
                    _totalCount = 0;
                }
                else
                {
                    var all = MetingIds.List();
                    _totalCount = all.Count;
                    rows = _search.Text.Trim().Length == 0 ? all : MetingIds.Search(_search.Text);
                }

                _list.BeginUpdate();
                try
                {
                    _list.Items.Clear();

                    foreach (var row in rows)
                    {
                        var item = new ListViewItem(
                            string.IsNullOrWhiteSpace(row.Note) ? "—" : row.Note)
                        {
                            Tag = row,
                            ToolTipText = row.Describe()
                        };
                        item.SubItems.Add(Meting.KindDisplayName(row.Kind));
                        item.SubItems.Add(Meting.ServerDisplayName(row.Server));
                        item.SubItems.Add(row.Id);
                        _list.Items.Add(item);

                        if (keepSelected != null && keepSelected.Any(item => SameId(row, item)))
                            item.Selected = true;
                    }
                }
                finally
                {
                    _list.EndUpdate();
                }

                _search.Enabled = loadError == null;
                _list.Enabled = loadError == null;

                if (loadError != null)
                {
                    ShowError("无法读取已保存的 ID：" + loadError + "。原文件没有改动。");
                    ShowNotice(string.Empty);
                    _summary.Text = "未读取到记录";
                }
                else
                {
                    ShowError(string.Empty);
                    ShowNotice(string.Empty);
                    _summary.Text = "显示 " + rows.Count + " 条，共 " + _totalCount + " 条"
                                    + (warning.Length > 0 ? "；" + warning : string.Empty);
                }
            }
            finally
            {
                _updating = false;
            }

            UpdateSelection();
            ApplyDpiLayout();
        }

        private void UpdateSelection()
        {
            var loadable = MetingIds.LoadError == null;
            var selectedCount = loadable ? _list.SelectedItems.Count : 0;
            _use.Enabled = selectedCount == 1;
            _edit.Enabled = selectedCount == 1;
            _delete.Enabled = selectedCount > 0;
            _delete.Text = selectedCount > 0 ? "删除所选（" + selectedCount + "）…" : "删除所选…";
            _import.Enabled = loadable;
            _export.Enabled = loadable && _totalCount > 0;
        }

        private void UseSelected()
        {
            var selected = Selected();
            if (selected == null) return;

            _chosen = selected;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void EditSelected()
        {
            var selected = Selected();
            if (selected == null || _palette == null) return;

            var note = MetingNoteDialog.Show(this, _palette, selected.Note);
            if (note == null) return;

            var result = MetingIds.UpdateNote(selected.Server, selected.Kind, selected.Id, note);
            if (!result.Ok)
            {
                ShowError(result.Error);
                ApplyDpiLayout();
                return;
            }

            ShowError(string.Empty);
            RefreshRows(new[] { selected });
        }

        private bool DeleteSelected(bool confirm)
        {
            var selected = SelectedMany();
            if (selected.Count == 0 || MetingIds.LoadError != null) return false;

            if (confirm)
            {
                var what = selected.Count == 1
                    ? SelectedForMessage(selected[0])
                    : "选中的 " + selected.Count + " 条已保存的 ID";
                var answer = MessageBox.Show(
                    this,
                    "要删除" + what + "吗？\n\n"
                    + "只删除这些收藏，不删除播放列表里的条目，也不影响正在播放的内容。",
                    "删除已保存的 ID",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return false;
            }

            var result = MetingIds.DeleteMany(selected);
            if (!result.Ok)
            {
                ShowError(result.Error);
                ApplyDpiLayout();
                return false;
            }

            ShowError(string.Empty);
            RefreshRows();

            return true;
        }

        private static string SelectedForMessage(MetingSavedId selected) =>
            string.IsNullOrWhiteSpace(selected.Note)
                ? selected.Describe()
                : "「" + selected.Note + "」" + selected.Describe();

        private void ImportFromFile()
        {
            using var dialog = new OpenFileDialog
            {
                Title = "导入已保存的 Meting ID",
                Filter = "Meting ID 导出 (*.json)|*.json|所有文件 (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            ImportFromPath(dialog.FileName);
        }

        private bool ImportFromPath(string path)
        {
            var preview = MetingIds.PreviewImport(path);
            if (!preview.Ok)
            {
                ShowError(preview.Error);
                ApplyDpiLayout();
                return false;
            }

            var policy = MetingIdImportConflictPolicy.KeepExisting;

            if (preview.Existing > 0)
            {
                var answer = ImportConflictPrompt != null
                    ? ImportConflictPrompt(preview)
                    : AskImportConflict(preview);

                if (answer == null) return false;
                policy = answer.Value;
            }

            var result = MetingIds.ImportFrom(path, policy);
            if (!result.Ok)
            {
                ShowError(result.Error);
                ApplyDpiLayout();
                return false;
            }

            ShowError(string.Empty);
            RefreshRows();

            var parts = new List<string>();
            if (result.Added > 0) parts.Add("新增 " + result.Added + " 条");
            if (result.Updated > 0) parts.Add("更新备注 " + result.Updated + " 条");
            if (result.Unchanged > 0) parts.Add("保留已有 " + result.Unchanged + " 条");
            if (result.Invalid > 0) parts.Add("跳过无效 " + result.Invalid + " 条");
            if (result.Duplicates > 0) parts.Add("合并重复 " + result.Duplicates + " 条");

            ShowNotice("已导入：" + (parts.Count > 0 ? string.Join("；", parts) : "没有变化"));
            ApplyDpiLayout();
            return true;
        }

        private MetingIdImportConflictPolicy? AskImportConflict(MetingIdBatchResult preview)
        {
            var answer = MessageBox.Show(
                this,
                "导入文件中有 " + preview.Existing + " 条与本机收藏重复。\n\n"
                + "「是」：用导入文件里的备注覆盖本机备注（位置不变）\n"
                + "「否」：保留本机备注，只添加新的记录\n"
                + "「取消」：这次不导入",
                "导入已保存的 Meting ID",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);

            return answer switch
            {
                DialogResult.Yes => MetingIdImportConflictPolicy.OverwriteExisting,
                DialogResult.No => MetingIdImportConflictPolicy.KeepExisting,
                _ => null
            };
        }

        private void ExportAllToFile()
        {
            using var dialog = new SaveFileDialog
            {
                Title = "导出全部已保存的 Meting ID",
                Filter = "Meting ID 导出 (*.json)|*.json|所有文件 (*.*)|*.*",
                AddExtension = true,
                DefaultExt = "json",
                OverwritePrompt = true,
                FileName = "Meting ID.json"
            };

            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            ExportToPath(dialog.FileName);
        }

        private bool ExportToPath(string path)
        {
            var result = MetingIds.ExportTo(path);
            if (!result.Ok)
            {
                ShowError(result.Error);
                ApplyDpiLayout();
                return false;
            }

            ShowError(string.Empty);
            ShowNotice("已导出全部 " + result.Exported + " 条已保存的 ID");
            ApplyDpiLayout();
            return true;
        }

        private void ShowError(string message)
        {
            _error.Text = message;
            _error.Visible = message.Length > 0;
            if (message.Length > 0) ShowNotice(string.Empty);
        }

        private void ShowNotice(string message)
        {
            _notice.Text = message;
            _notice.Visible = message.Length > 0;
        }

        private static bool SameId(MetingSavedId left, MetingSavedId right) =>
            SameId(left, right.Server, right.Kind, right.Id);

        private static bool SameId(
            MetingSavedId saved, MetingServer server, MetingKind kind, string id) =>
            saved.Server == server && saved.Kind == kind &&
            string.Equals(saved.Id, id, StringComparison.Ordinal);

        private void ApplyPalette(ThemePalette palette)
        {
            _palette = palette;
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _search.BackColor = palette.ListBack;
            _search.ForeColor = palette.ListFore;
            _list.BackColor = palette.ListBack;
            _list.ForeColor = palette.ListFore;
            _summary.ForeColor = palette.HintFore;
            _error.ForeColor = palette.ErrorFore;
            _notice.ForeColor = palette.Accent;

            foreach (var button in new[] { _use, _edit, _delete, _import, _export, _close })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.MenuBack;
                button.ForeColor = palette.MenuFore;
                button.FlatAppearance.BorderColor = palette.MenuBorder;
            }

            _use.BackColor = palette.Accent;
        }

        private void ApplyDpiLayout()
        {
            if (_layingOut) return;

            _layingOut = true;

            try
            {
                var padding = Scaled(14);
                var gap = Scaled(10);
                var width = Math.Max(ClientSize.Width, Scaled(DesignWidth));
                var height = Math.Max(ClientSize.Height, Scaled(DesignHeight));
                var contentWidth = width - padding * 2;

                _search.Location = new Point(padding, padding);
                _search.Width = contentWidth;

                var summaryHeight = Math.Max(Scaled(18), _summary.PreferredSize.Height);
                var errorHeight = Math.Max(Scaled(18), _error.PreferredSize.Height);
                var noticeHeight = Math.Max(Scaled(18), _notice.PreferredSize.Height);
                var buttonHeight = Math.Max(
                    Scaled(30),
                    TextRenderer.MeasureText("修改备注…", Font).Height + Scaled(12));
                var buttonWidths = new Dictionary<Button, int>
                {
                    [_use] = ButtonWidth("使用所选", 96),
                    [_edit] = ButtonWidth("修改备注…", 112),
                    [_delete] = ButtonWidth("删除所选（500）…", 112),
                    [_import] = ButtonWidth("导入…", 76),
                    [_export] = ButtonWidth("导出全部…", 112),
                    [_close] = ButtonWidth("关闭", 76)
                };

                var buttonTop = height - padding - buttonHeight;
                var summaryTop = buttonTop - gap - summaryHeight;
                var errorTop = summaryTop - Scaled(4) - errorHeight;
                var noticeTop = errorTop - Scaled(4) - noticeHeight;
                var listBottom = noticeTop - Scaled(6);

                _list.Bounds = new Rectangle(
                    padding,
                    _search.Bottom + gap,
                    contentWidth,
                    Math.Max(Scaled(120), listBottom - (_search.Bottom + gap)));

                _summary.Location = new Point(padding, summaryTop);
                _summary.MaximumSize = new Size(contentWidth, 0);
                _error.Location = new Point(padding, errorTop);
                _error.MaximumSize = new Size(contentWidth, 0);
                _notice.Location = new Point(padding, noticeTop);
                _notice.MaximumSize = new Size(contentWidth, 0);

                _close.Bounds = new Rectangle(
                    width - padding - buttonWidths[_close], buttonTop,
                    buttonWidths[_close], buttonHeight);
                _export.Bounds = new Rectangle(
                    _close.Left - gap - buttonWidths[_export], buttonTop,
                    buttonWidths[_export], buttonHeight);
                _import.Bounds = new Rectangle(
                    _export.Left - gap - buttonWidths[_import], buttonTop,
                    buttonWidths[_import], buttonHeight);
                _delete.Bounds = new Rectangle(
                    _import.Left - gap - buttonWidths[_delete], buttonTop,
                    buttonWidths[_delete], buttonHeight);
                _edit.Bounds = new Rectangle(
                    _delete.Left - gap - buttonWidths[_edit], buttonTop,
                    buttonWidths[_edit], buttonHeight);
                _use.Bounds = new Rectangle(
                    padding, buttonTop, buttonWidths[_use], buttonHeight);

                _list.Columns[0].Width = Math.Max(
                    Scaled(160), contentWidth - Scaled(84) - Scaled(114) - Scaled(190) - Scaled(24));
                _list.Columns[1].Width = Scaled(84);
                _list.Columns[2].Width = Scaled(114);
                _list.Columns[3].Width = Scaled(190);

                var target = new Size(width, height);
                if (ClientSize != target) ClientSize = target;
            }
            finally
            {
                _layingOut = false;
            }
        }

        private int ButtonWidth(string text, int designWidth) =>
            Math.Max(Scaled(designWidth),
                TextRenderer.MeasureText(text, Font).Width + Scaled(24));
    }
}

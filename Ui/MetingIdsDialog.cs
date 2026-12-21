using System;
using System.Collections.Generic;
using System.Drawing;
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
        private const int DesignWidth = 800;
        private const int DesignHeight = 500;

        private readonly TextBox _search = new TextBox();
        private readonly ListView _list = new ListView();
        private readonly Label _summary = new Label();
        private readonly Label _error = new Label();
        private readonly Button _use = new Button();
        private readonly Button _edit = new Button();
        private readonly Button _delete = new Button();
        private readonly Button _close = new Button();

        private ThemePalette? _palette;
        private MetingSavedId? _chosen;
        private bool _layingOut;
        private bool _updating;

        internal MetingIdsDialog()
        {
            Text = "已保存的 Meting ID";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            MinimumSize = new Size(620, 380);
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _search.PlaceholderText = "搜索备注、ID、平台或类型（本机搜索，不联网）";
            _search.TextChanged += (s, e) => RefreshRows(null);

            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.MultiSelect = false;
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

            _use.Text = "使用所选";
            _use.Click += (s, e) => UseSelected();

            _edit.Text = "修改备注…";
            _edit.Click += (s, e) => EditSelected();

            _delete.Text = "删除";
            _delete.Click += (s, e) => DeleteSelected(confirm: true);

            _close.Text = "关闭";
            _close.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                _search, _list, _summary, _error, _use, _edit, _delete, _close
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
            RefreshRows(selected);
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

        private void RefreshRows(MetingSavedId? keepSelected)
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
                }
                else
                {
                    rows = _search.Text.Trim().Length == 0
                        ? MetingIds.List()
                        : MetingIds.Search(_search.Text);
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

                        if (keepSelected != null && SameId(row, keepSelected))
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
                    _summary.Text = "未读取到记录";
                }
                else
                {
                    ShowError(string.Empty);
                    var total = MetingIds.List().Count;
                    _summary.Text = "显示 " + rows.Count + " 条，共 " + total + " 条"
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
            var hasSelection = Selected() != null && MetingIds.LoadError == null;
            _use.Enabled = hasSelection;
            _edit.Enabled = hasSelection;
            _delete.Enabled = hasSelection;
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
            RefreshRows(selected);
        }

        private bool DeleteSelected(bool confirm)
        {
            var selected = Selected();
            if (selected == null) return false;

            if (confirm)
            {
                var label = string.IsNullOrWhiteSpace(selected.Note)
                    ? selected.Describe()
                    : "「" + selected.Note + "」" + selected.Describe();
                var answer = MessageBox.Show(
                    this,
                    "要删除已保存的 ID " + label + " 吗？\n\n"
                    + "只删除这条收藏，不删除播放列表里的条目，也不影响正在播放的内容。",
                    "删除已保存的 ID",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return false;
            }

            var index = _list.SelectedIndices.Count > 0 ? _list.SelectedIndices[0] : -1;
            var result = MetingIds.Delete(selected.Server, selected.Kind, selected.Id);
            if (!result.Ok)
            {
                ShowError(result.Error);
                ApplyDpiLayout();
                return false;
            }

            ShowError(string.Empty);
            RefreshRows(null);

            if (_list.Items.Count > 0)
                SelectRowForTest(Math.Min(Math.Max(index, 0), _list.Items.Count - 1));

            return true;
        }

        private void ShowError(string message)
        {
            _error.Text = message;
            _error.Visible = message.Length > 0;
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

            foreach (var button in new[] { _use, _edit, _delete, _close })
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
                var buttonHeight = Math.Max(
                    Scaled(30),
                    TextRenderer.MeasureText("修改备注…", Font).Height + Scaled(12));
                var buttonWidths = new Dictionary<Button, int>
                {
                    [_use] = ButtonWidth("使用所选", 96),
                    [_edit] = ButtonWidth("修改备注…", 112),
                    [_delete] = ButtonWidth("删除", 76),
                    [_close] = ButtonWidth("关闭", 76)
                };

                var buttonTop = height - padding - buttonHeight;
                var summaryTop = buttonTop - gap - summaryHeight;
                var errorTop = summaryTop - Scaled(4) - errorHeight;
                var listBottom = errorTop - Scaled(6);

                _list.Bounds = new Rectangle(
                    padding,
                    _search.Bottom + gap,
                    contentWidth,
                    Math.Max(Scaled(120), listBottom - (_search.Bottom + gap)));

                _summary.Location = new Point(padding, summaryTop);
                _summary.MaximumSize = new Size(contentWidth, 0);
                _error.Location = new Point(padding, errorTop);
                _error.MaximumSize = new Size(contentWidth, 0);

                _close.Bounds = new Rectangle(
                    width - padding - buttonWidths[_close], buttonTop,
                    buttonWidths[_close], buttonHeight);
                _delete.Bounds = new Rectangle(
                    _close.Left - gap - buttonWidths[_delete], buttonTop,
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

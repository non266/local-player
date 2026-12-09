using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

// 布局：建控件、按 DPI 摆一遍、上色。

namespace 播放器.Ui
{
    internal sealed partial class PlaylistLibraryDialog
    {
        // ---- 布局 -------------------------------------------------------------

        private void BuildLayout()
        {
            _hint.AutoSize = true;
            _hint.Text = "歌单存在数据目录的「播放列表」文件夹里，一个歌单一个 m3u8 文件。"
                         + "双击一行就能载入；按住 Ctrl / Shift 可以多选，多选之后「删除」会一次删掉这几个、"
                         + "「批量重命名…」会按这里的顺序把它们改成「基名 1」「基名 2」…。"
                         + "左边是虚拟分组，不会移动磁盘上的歌单文件；上面的搜索框按歌单名 / 分组 / 标签筛"
                         + "（空格分隔多关键字），标签下拉再按标签筛。"
                         + "拖动选中的一行或几行可以调整歌单顺序；多选时按一个块移动，块内相对顺序不变。"
                         + "顺序记在同一个文件夹的「" + PlaylistLibrary.OrderFileName
                         + "」里，删掉它就回到按名字排。"
                         + "删掉的歌单会进「歌单回收站」，关掉程序之后也还能恢复（同名不覆盖）。"
                         + "搜索、分组或标签过滤、非自定义排序时不能拖动换位。"
                         + "外面的 m3u / m3u8 也可以直接拖进来收进歌单库。";
            _searchLabel.AutoSize = true;
            _searchLabel.Text = "搜索：";

            _searchBox.PlaceholderText = "歌单名 / 分组 / 标签（空格分隔多关键字，Esc 清空）";
            _searchBox.TextChanged += (s, e) =>
            {
                if (_applyingView) return;
                ApplyView();
            };
            _searchBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Escape || _searchBox.Text.Length == 0) return;

                _searchBox.Clear();
                e.Handled = true;
                e.SuppressKeyPress = true;
            };

            _sortLabel.AutoSize = true;
            _sortLabel.Text = "排序：";

            _sortBox.DropDownStyle = ComboBoxStyle.DropDownList;

            _applyingView = true;
            try
            {
                foreach (PlaylistSort sort in Enum.GetValues<PlaylistSort>())
                {
                    _sortValues.Add(sort);
                    _sortBox.Items.Add(PlaylistLibraryView.DescribeSort(sort));
                }

                var index = _sortValues.IndexOf(_sort);
                _sortBox.SelectedIndex = index < 0 ? 0 : index;
            }
            finally
            {
                _applyingView = false;
            }

            _sortBox.SelectedIndexChanged += (s, e) =>
            {
                if (_applyingView || _sortBox.SelectedIndex < 0 ||
                    _sortBox.SelectedIndex >= _sortValues.Count)
                    return;

                _sort = _sortValues[_sortBox.SelectedIndex];
                PlaylistUsage.SetSort(_sort);
                ApplyView();
            };

            _tagLabel.AutoSize = true;
            _tagLabel.Text = "标签：";

            _tagBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _tagBox.SelectedIndexChanged += (s, e) =>
            {
                if (_applyingView || _tagBox.SelectedIndex < 0) return;

                _tagFilter = _tagBox.SelectedIndex == 0 ? null : _tagValues[_tagBox.SelectedIndex];
                ApplyView();
            };

            _folderTree.BorderStyle = BorderStyle.FixedSingle;
            _folderTree.FullRowSelect = true;
            _folderTree.HideSelection = false;
            _folderTree.ShowNodeToolTips = true;
            _folderTree.ShowLines = true;
            _folderTree.AfterSelect += (s, e) =>
            {
                if (_applyingView) return;

                _folderFilter = e.Node?.Tag as string;
                ApplyView();
            };

            _list.View = View.Details;
            _list.FullRowSelect = true;

            // 多选只为"批量删除 / 批量整理"：载入 / 追加 / 重命名 都是针对一份歌单的动作，
            // 多选时它们会点不动（见 OnSelectionChanged）
            _list.MultiSelect = true;
            _list.HideSelection = false;
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _list.ShowItemToolTips = true;
            _list.UseCompatibleStateImageBehavior = false;
            _list.BorderStyle = BorderStyle.FixedSingle;
            _list.AllowDrop = true;
            _list.Columns.Add("歌单", 240, HorizontalAlignment.Left);
            _list.Columns.Add("曲目", 60, HorizontalAlignment.Right);
            _list.Columns.Add("最后修改", 140, HorizontalAlignment.Left);
            _list.Columns.Add("大小", 75, HorizontalAlignment.Right);
            _list.Columns.Add("标签", 140, HorizontalAlignment.Left);

            _list.SelectedIndexChanged += (s, e) => OnSelectionChanged();
            _list.DoubleClick += (s, e) => LoadSelected();
            _list.DragEnter += OnDragEnter;
            _list.DragDrop += OnDragDrop;

            // 拖动自己的一行 = 调整歌单顺序（和"从外面拖文件进来"是两条路，见 _draggingRow）
            _list.ItemDrag += OnRowDrag;
            _list.DragOver += OnRowsDragOver;
            _list.DragDrop += OnRowsDragDrop;
            _list.DragLeave += (s, e) => _list.InsertionMark.Index = -1;

            _detail.AutoSize = true;

            _loadButton.Text = "载入（替换当前列表）";
            _loadButton.Click += (s, e) => LoadSelected();

            _appendButton.Text = "追加到当前列表";
            _appendButton.Click += (s, e) => AppendSelected();

            _newButton.Text = "新建空歌单…";
            _newButton.Click += (s, e) => CreateNew();

            _renameButton.Text = "重命名…";
            _renameButton.Click += (s, e) => RenameSelected();

            _batchButton.Text = "批量重命名…";
            _batchButton.Click += (s, e) => BatchRename(null);

            _organizeButton.Text = "整理…";
            _organizeButton.Click += (s, e) => OrganizeSelected();

            _deleteButton.Text = "删除";
            _deleteButton.Click += (s, e) => DeleteSelected(confirm: true);

            _undoDeleteButton.Text = "撤销删除";
            _undoDeleteButton.Enabled = false;
            _undoDeleteButton.Click += (s, e) => UndoDelete(interactive: true);

            _folderButton.Text = "打开歌单文件夹";
            _folderButton.Click += (s, e) => OpenFolder();

            _closeButton.Text = "关闭";
            _closeButton.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                _hint, _searchLabel, _searchBox, _sortLabel, _sortBox,
                _tagLabel, _tagBox, _folderTree, _list, _detail,
                _loadButton, _appendButton, _undoDeleteButton, _newButton, _renameButton, _batchButton,
                _organizeButton, _deleteButton, _folderButton, _closeButton
            });

            AcceptButton = _loadButton;
            CancelButton = _closeButton;

            // 拖到窗口空白处也要能导入
            DragEnter += OnDragEnter;
            DragDrop += OnDragDrop;
        }

        /// <summary>
        /// 按测量结果摆一遍：提示文字可能是一行也可能是三行（DPI 越大行数越多），
        /// 列表要接在它的真实高度下面，不能按"固定 40 像素"估。
        /// <para>
        /// 窗口 920 宽：左边分组树 180，右边列表 / 详情；按钮两行。
        /// </para>
        /// </summary>
        private void ApplyDpiLayout()
        {
            var padding = Scaled(14);
            var gap = Scaled(8);
            var buttonHeight = Scaled(30);
            var width = Scaled(DesignWidth);

            _hint.Location = new Point(padding, Scaled(12));
            _hint.MaximumSize = new Size(width - padding * 2, 0);

            var hintHeight = Math.Max(Scaled(30), _hint.PreferredSize.Height);
            var searchTop = _hint.Top + hintHeight + Scaled(10);
            var searchHeight = Scaled(26);

            _searchLabel.Location = new Point(padding, searchTop + Scaled(4));
            var searchLeft = padding + _searchLabel.PreferredSize.Width + gap;
            var searchWidth = Scaled(230);

            _searchBox.Bounds = new Rectangle(searchLeft, searchTop, searchWidth, searchHeight);

            _sortLabel.Location = new Point(_searchBox.Right + gap * 2, searchTop + Scaled(4));
            _sortBox.Bounds = new Rectangle(
                _sortLabel.Right + gap, searchTop, Scaled(160), searchHeight);

            _tagLabel.Location = new Point(_sortBox.Right + gap * 2, searchTop + Scaled(4));
            _tagBox.Bounds = new Rectangle(
                _tagLabel.Right + gap, searchTop, Scaled(130), searchHeight);

            var listTop = searchTop + searchHeight + Scaled(10);

            var treeWidth = Scaled(180);
            var treeGap = Scaled(12);
            var listLeft = padding + treeWidth + treeGap;
            var listWidth = width - padding - listLeft;

            _folderTree.Bounds = new Rectangle(padding, listTop, treeWidth, Scaled(300));
            _list.Bounds = new Rectangle(listLeft, listTop, listWidth, Scaled(300));

            _list.Columns[0].Width = Math.Max(
                Scaled(120),
                listWidth - Scaled(60) - Scaled(140) - Scaled(75) - Scaled(140) - Scaled(24));
            _list.Columns[1].Width = Scaled(60);
            _list.Columns[2].Width = Scaled(140);
            _list.Columns[3].Width = Scaled(75);
            _list.Columns[4].Width = Scaled(140);

            // 明细那一行里有完整路径，必须限宽让它折行：
            // AutoSize 的 Label 不限宽就会一路撑到 1000 多像素、直接超出窗口（实测踩到过）。
            _detail.MaximumSize = new Size(width - padding * 2, 0);
            _detail.Location = new Point(padding, _list.Bottom + gap);

            var firstRow = Math.Max(_list.Bottom + Scaled(30), _detail.Bottom + gap + Scaled(6));
            var secondRow = firstRow + buttonHeight + gap;

            var loadWidth = Scaled(160);
            var appendWidth = Scaled(140);
            var undoWidth = Scaled(112);
            var closeWidth = Scaled(90);
            var newWidth = Scaled(110);
            var renameWidth = Scaled(90);
            var batchWidth = Scaled(130);
            var organizeWidth = Scaled(90);
            var deleteWidth = Scaled(76);
            var folderWidth = Scaled(140);

            _loadButton.Bounds = new Rectangle(padding, firstRow, loadWidth, buttonHeight);

            _appendButton.Bounds = new Rectangle(
                _loadButton.Right + gap, firstRow, appendWidth, buttonHeight);

            // 撤销删除放在"载入 / 追加"这一行：第二行已经挤了 6 个按钮，
            // 125% 下再加一个会顶出窗口（实测布局余量不够）。
            _undoDeleteButton.Bounds = new Rectangle(
                _appendButton.Right + gap, firstRow, undoWidth, buttonHeight);

            _closeButton.Bounds = new Rectangle(
                width - padding - closeWidth, firstRow, closeWidth, buttonHeight);

            _newButton.Bounds = new Rectangle(padding, secondRow, newWidth, buttonHeight);

            _renameButton.Bounds = new Rectangle(
                _newButton.Right + gap, secondRow, renameWidth, buttonHeight);

            _batchButton.Bounds = new Rectangle(
                _renameButton.Right + gap, secondRow, batchWidth, buttonHeight);

            _organizeButton.Bounds = new Rectangle(
                _batchButton.Right + gap, secondRow, organizeWidth, buttonHeight);

            _deleteButton.Bounds = new Rectangle(
                _organizeButton.Right + gap, secondRow, deleteWidth, buttonHeight);

            _folderButton.Bounds = new Rectangle(
                _deleteButton.Right + gap, secondRow, folderWidth, buttonHeight);

            ClientSize = new Size(width, secondRow + buttonHeight + Scaled(14));
        }
    }
}

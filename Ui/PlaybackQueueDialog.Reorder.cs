using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

// 队列窗口的整块拖动（1.50.0）：只重排队列本身；落点仍以路径交给主窗体重新核对。

namespace 播放器.Ui
{
    internal sealed partial class PlaybackQueueDialog
    {
        private void OnRowDrag(object? sender, ItemDragEventArgs e)
        {
            if (e.Button != MouseButtons.Left || e.Item is not ListViewItem row) return;

            if (row.Tag is string path && !_selectedPaths.Contains(path))
            {
                _selectedPaths.Clear();
                _selectedPaths.Add(path);
                _focusPath = path;
                SyncListSelection();
            }

            if (_selectedPaths.Count == 0) return;

            _draggingRows = true;

            try
            {
                _list.DoDragDrop(row, DragDropEffects.Move);
            }
            finally
            {
                _draggingRows = false;
                _list.InsertionMark.Index = -1;
            }
        }

        private void OnRowsDragOver(object? sender, DragEventArgs e)
        {
            if (!_draggingRows)
            {
                e.Effect = DragDropEffects.None;
                return;
            }

            var point = _list.PointToClient(new Point(e.X, e.Y));
            var target = _list.InsertionMark.NearestIndex(point);

            if (target > -1 && target < _list.Items.Count)
            {
                var bounds = _list.GetItemRect(target);
                _list.InsertionMark.AppearsAfterItem = point.Y > bounds.Top + bounds.Height / 2;
                _list.InsertionMark.Index = target;
            }
            else
            {
                _list.InsertionMark.Index = -1;
            }

            e.Effect = DragDropEffects.Move;
        }

        private void OnRowsDragDrop(object? sender, DragEventArgs e)
        {
            if (!_draggingRows) return;

            var insertAt = _list.InsertionMark.Index;
            var after = _list.InsertionMark.AppearsAfterItem;
            _list.InsertionMark.Index = -1;

            if (insertAt < 0 || insertAt >= _list.Items.Count) return;

            MoveSelectedBlockTo(insertAt, after);
        }

        /// <summary>
        /// 把选中的条目当成一个块，插到当前窗口第 <paramref name="insertAt"/> 行之前 /
        /// 之后。落点换算成“移动前插到哪条路径之前”，把路径交给主窗体重新核对；
        /// 落点在选中块内、路径已消失都由主窗体 / Core 当 no-op，不按旧行号硬改。
        /// </summary>
        internal bool MoveSelectedBlockToForTest(int insertAt, bool after) =>
            MoveSelectedBlockTo(insertAt, after);

        private bool MoveSelectedBlockTo(int insertAt, bool after)
        {
            if (insertAt < 0 || insertAt > _rows.Count) return false;

            var boundary = after ? insertAt + 1 : insertAt;
            if (boundary < 0 || boundary > _rows.Count) return false;

            var beforePath = boundary < _rows.Count ? _rows[boundary].Path : null;
            return MoveSelectedBefore(beforePath);
        }

        private bool MoveSelectedBefore(string? beforePath)
        {
            var paths = SelectedPaths();
            if (paths.Count == 0) return false;

            var before = CurrentPaths();
            var changed = false;
            _editInProgress = true;

            try
            {
                var accepted = _moveBefore(paths, beforePath);
                var after = CurrentPaths();

                if (accepted && !PathsEqual(before, after))
                {
                    RecordEdit(before, after, paths);
                    changed = true;
                }
                else if (!PathsEqual(before, after))
                {
                    ClearHistory();
                    changed = true;
                }
            }
            finally
            {
                _editInProgress = false;
            }

            SyncListSelection();
            return changed;
        }
    }
}

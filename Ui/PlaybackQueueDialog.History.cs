using System;
using System.Collections.Generic;
using System.Windows.Forms;

// 队列窗口内的撤销 / 重做（1.50.0）。历史只活在这个窗口里；不进设置、快照或磁盘。

namespace 播放器.Ui
{
    internal sealed partial class PlaybackQueueDialog
    {
        private const int HistoryLimit = 8;

        private sealed class QueueEditEntry
        {
            internal QueueEditEntry(
                IReadOnlyList<string> before,
                IReadOnlyList<string> after,
                IReadOnlyList<string> affectedPaths)
            {
                Before = before;
                After = after;
                AffectedPaths = affectedPaths;
            }

            internal IReadOnlyList<string> Before { get; }

            internal IReadOnlyList<string> After { get; }

            internal IReadOnlyList<string> AffectedPaths { get; }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Z))
            {
                UndoEdit();
                return true;
            }

            if (keyData == (Keys.Control | Keys.Y))
            {
                RedoEdit();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void RecordEdit(
            IReadOnlyList<string> before,
            IReadOnlyList<string> after,
            IReadOnlyList<string> affectedPaths)
        {
            if (PathsEqual(before, after)) return;

            _undo.Add(new QueueEditEntry(
                new List<string>(before), new List<string>(after), new List<string>(affectedPaths)));

            while (_undo.Count > HistoryLimit) _undo.RemoveAt(0);
            _redo.Clear();
        }

        private void ClearHistory()
        {
            _undo.Clear();
            _redo.Clear();
        }

        private void UndoEdit() => StepHistory(undo: true);

        private void RedoEdit() => StepHistory(undo: false);

        private void StepHistory(bool undo)
        {
            var from = undo ? _undo : _redo;
            var to = undo ? _redo : _undo;
            if (from.Count == 0) return;

            var entry = from[^1];
            var expected = undo ? entry.After : entry.Before;
            var target = undo ? entry.Before : entry.After;

            if (!PathsEqual(CurrentPaths(), expected))
            {
                ClearHistory();
                SyncListSelection();
                return;
            }

            var accepted = false;
            _editInProgress = true;

            try
            {
                accepted = _restore(expected, target);
            }
            finally
            {
                _editInProgress = false;
            }

            if (!accepted || !PathsEqual(CurrentPaths(), target))
            {
                ClearHistory();
                SyncListSelection();
                return;
            }

            from.RemoveAt(from.Count - 1);
            to.Add(entry);

            var available = new HashSet<string>(target, StringComparer.OrdinalIgnoreCase);
            _selectedPaths.Clear();
            foreach (var path in entry.AffectedPaths)
                if (available.Contains(path)) _selectedPaths.Add(path);

            _focusPath = FirstSelectedPath();
            SyncListSelection();
        }
    }
}

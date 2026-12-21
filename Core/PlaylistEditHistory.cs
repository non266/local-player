using System;
using System.Collections.Generic;

namespace 播放器.Core
{
    /// <summary>一次播放列表编辑的类型（决定菜单文案与撤销后的选中规则）。</summary>
    public enum PlaylistEditKind
    {
        /// <summary>添加条目。</summary>
        Add,

        /// <summary>移除条目。</summary>
        Removal,

        /// <summary>清空列表。</summary>
        Clear,

        /// <summary>上移 / 下移 / 拖动整批移动。</summary>
        Move,

        /// <summary>按名称 / 路径 / 时长排序。</summary>
        Sort,

        /// <summary>把条目的路径换到新位置（1.44.0 重新定位丢失的媒体）。</summary>
        Relocation,

        /// <summary>用另一批条目覆盖整个当前列表（1.48.0 Meting 覆盖）。</summary>
        Replace,

        /// <summary>其它同条数内容变化（不记录，只用于识别）。</summary>
        Other
    }

    /// <summary>
    /// 播放列表在某一刻的编辑状态（1.35.0）。
    /// <para>
    /// 条目只保存**对象引用**，不复制时长 / 错误标记 / 队列标记；撤销 / 重做把同一批对象放回去。
    /// 选中项也按对象引用保存：排序之后按索引恢复会选到别的行，按引用才稳。
    /// </para>
    /// </summary>
    public sealed class PlaylistEditState
    {
        internal PlaylistEditState(
            IReadOnlyList<PlaylistItem> items,
            PlaylistItem? currentItem,
            IReadOnlyList<PlaylistItem> selectedItems,
            string? playingPath,
            PlaylistSortField sortField,
            bool sortDescending)
        {
            Items = items ?? throw new ArgumentNullException(nameof(items));
            CurrentItem = currentItem;
            SelectedItems = selectedItems ?? throw new ArgumentNullException(nameof(selectedItems));
            PlayingPath = playingPath;
            SortField = sortField;
            SortDescending = sortDescending;
        }

        /// <summary>列表内容（对象引用）。</summary>
        public IReadOnlyList<PlaylistItem> Items { get; }

        /// <summary>当前项（按对象引用；可能不在 <see cref="Items"/> 里）。</summary>
        public PlaylistItem? CurrentItem { get; }

        /// <summary>当时的选中项（按对象引用）。</summary>
        public IReadOnlyList<PlaylistItem> SelectedItems { get; }

        /// <summary>捕获时引擎正在播的路径；空表示当时没有在播。</summary>
        public string? PlayingPath { get; }

        /// <summary>捕获时的排序字段。</summary>
        public PlaylistSortField SortField { get; }

        /// <summary>捕获时的排序方向。</summary>
        public bool SortDescending { get; }
    }

    /// <summary>一条撤销 / 重做记录：编辑类型 + 编辑前 / 后状态。</summary>
    public sealed class PlaylistEditEntry
    {
        internal PlaylistEditEntry(
            PlaylistEditKind kind, PlaylistEditState before, PlaylistEditState after)
        {
            Kind = kind;
            Before = before;
            After = after;
        }

        public PlaylistEditKind Kind { get; }

        public PlaylistEditState Before { get; }

        public PlaylistEditState After { get; }
    }

    /// <summary>
    /// 播放列表撤销 / 重做双栈（1.35.0，最多 8 步）。
    /// <para>
    /// 只做栈的进出与裁剪，不碰界面、不碰播放器；状态捕获与应用在 MainForm。
    /// 新记录清空重做栈；撤销把条目移到重做栈，重做移回来，互不清空对方。
    /// </para>
    /// </summary>
    public sealed class PlaylistEditHistory
    {
        /// <summary>最多保留多少步。</summary>
        public const int Limit = 8;

        private readonly List<PlaylistEditEntry> _undo = new List<PlaylistEditEntry>();
        private readonly List<PlaylistEditEntry> _redo = new List<PlaylistEditEntry>();

        public int UndoDepth => _undo.Count;

        public int RedoDepth => _redo.Count;

        public bool CanUndo => _undo.Count > 0;

        public bool CanRedo => _redo.Count > 0;

        /// <summary>最近一条可撤销记录（没有时为 <c>null</c>）。</summary>
        public PlaylistEditEntry? PeekUndo => _undo.Count > 0 ? _undo[^1] : null;

        /// <summary>最近一条可重做记录（没有时为 <c>null</c>）。</summary>
        public PlaylistEditEntry? PeekRedo => _redo.Count > 0 ? _redo[^1] : null;

        /// <summary>
        /// 记录一次编辑。内容状态没有变化时忽略；新记录清空重做栈，并裁掉最旧的一步。
        /// </summary>
        public void Record(PlaylistEditKind kind, PlaylistEditState before, PlaylistEditState after)
        {
            if (before == null) throw new ArgumentNullException(nameof(before));
            if (after == null) throw new ArgumentNullException(nameof(after));
            if (StatesEqual(before, after)) return;

            _undo.Add(new PlaylistEditEntry(kind, before, after));

            while (_undo.Count > Limit) _undo.RemoveAt(0);

            _redo.Clear();
        }

        /// <summary>弹出一条撤销记录并移到重做栈。调用方负责应用 <see cref="PlaylistEditEntry.Before"/>。</summary>
        public bool TryUndo(out PlaylistEditEntry? entry)
        {
            if (_undo.Count == 0)
            {
                entry = null;
                return false;
            }

            entry = _undo[^1];
            _undo.RemoveAt(_undo.Count - 1);
            _redo.Add(entry);
            return true;
        }

        /// <summary>弹出一条重做记录并移回撤销栈。调用方负责应用 <see cref="PlaylistEditEntry.After"/>。</summary>
        public bool TryRedo(out PlaylistEditEntry? entry)
        {
            if (_redo.Count == 0)
            {
                entry = null;
                return false;
            }

            entry = _redo[^1];
            _redo.RemoveAt(_redo.Count - 1);
            _undo.Add(entry);
            return true;
        }

        public void Clear()
        {
            _undo.Clear();
            _redo.Clear();
        }

        /// <summary>
        /// 两个状态在“内容”上是否相同：条目引用序列、当前项、选中项、播放路径。
        /// <para>
        /// 刻意不比排序字段：只改排序菜单、内容没变时不该产生一步撤销；
        /// 排序真正改变顺序时条目序列已经不同，照样会记录。
        /// </para>
        /// </summary>
        internal static bool StatesEqual(PlaylistEditState left, PlaylistEditState right)
        {
            if (left.Items.Count != right.Items.Count) return false;

            for (var i = 0; i < left.Items.Count; i++)
            {
                if (!ReferenceEquals(left.Items[i], right.Items[i])) return false;
            }

            if (!ReferenceEquals(left.CurrentItem, right.CurrentItem)) return false;

            if (left.SelectedItems.Count != right.SelectedItems.Count) return false;

            for (var i = 0; i < left.SelectedItems.Count; i++)
            {
                if (!ReferenceEquals(left.SelectedItems[i], right.SelectedItems[i])) return false;
            }

            return string.Equals(left.PlayingPath, right.PlayingPath, StringComparison.OrdinalIgnoreCase);
        }
    }
}

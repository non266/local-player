using System;
using System.Collections.Generic;

namespace 播放器.Core
{
    /// <summary>
    /// 本次运行里随机播放实际走过的条目轨迹。
    /// <para>
    /// 轨迹只认 <see cref="PlaylistItem"/> 的对象身份：同一路径可以在列表里有两行，
    /// 列表也会重排；按路径或旧下标回退都会找错。它不落盘，也不决定“下一个是谁”；
    /// 随机下一首仍由 <see cref="ShuffleBag"/> 决定。
    /// </para>
    /// <para>
    /// “上一个”只把游标往回移，保留前向支路；只有在当前位置之后又成功打开了一项，
    /// 才截掉前向支路。这样连按“上一个”能一直往回走，回退后再按“下一个”仍是重新抽，
    /// 不会拿旧支路冒充随机结果。
    /// </para>
    /// </summary>
    public sealed class PlaybackTrail
    {
        /// <summary>只保留最近这么多次成功打开，避免长时间运行时无限留引用。</summary>
        public const int Capacity = 100;

        private readonly List<PlaylistItem> _items = new List<PlaylistItem>();
        private int _cursor = -1;

        public int Count => _items.Count;

        public int Cursor => _cursor;

        public bool CanGoBack => _cursor > 0;

        /// <summary>某一项（按对象身份）在轨迹里的位置；不在时为 -1。</summary>
        public int IndexOf(PlaylistItem item)
        {
            for (var i = 0; i < _items.Count; i++)
                if (ReferenceEquals(_items[i], item)) return i;

            return -1;
        }

        /// <summary>当前游标指向的条目；空轨迹为 null。</summary>
        public PlaylistItem? Current =>
            _cursor >= 0 && _cursor < _items.Count ? _items[_cursor] : null;

        /// <summary>清空轨迹；给一个当前项时把它作为唯一的第一项。</summary>
        public void Reset(PlaylistItem? current = null)
        {
            _items.Clear();
            _cursor = -1;

            if (current != null)
            {
                _items.Add(current);
                _cursor = 0;
            }
        }

        /// <summary>
        /// 成功打开一个新条目后调用。相邻同一项不重复记入；其它情况先截掉游标后的旧支路，
        /// 再接上新项。超过上限时丢最旧的一项并保持游标指向原来的当前项。
        /// </summary>
        public void Record(PlaylistItem item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));

            if (_cursor < 0 || _cursor >= _items.Count)
            {
                _items.Clear();
                _items.Add(item);
                _cursor = 0;
                return;
            }

            if (_cursor + 1 < _items.Count)
                _items.RemoveRange(_cursor + 1, _items.Count - _cursor - 1);

            if (!ReferenceEquals(_items[_cursor], item))
            {
                _items.Add(item);
                _cursor = _items.Count - 1;
            }

            while (_items.Count > Capacity)
            {
                _items.RemoveAt(0);
                _cursor--;
            }
        }

        /// <summary>查看上一个条目，先不动游标；真正打开成功后才由 <see cref="MoveBack"/> 提交。</summary>
        public bool TryPeekPrevious(out PlaylistItem? item)
        {
            item = null;
            if (_cursor <= 0 || _cursor >= _items.Count) return false;

            item = _items[_cursor - 1];
            return true;
        }

        /// <summary>上一项已经交给引擎后调用，只回移一格。</summary>
        public bool MoveBack()
        {
            if (!CanGoBack) return false;

            _cursor--;
            return true;
        }

        /// <summary>
        /// 按“还在这次列表里、且这次能试”的条件修剪。当前项被移除时只保留它之前的幸存项，
        /// 游标落到最后一个；当前项之后只属于旧的前向支路，不拿来当前进候选。
        /// </summary>
        public void RetainOnly(Predicate<PlaylistItem> keep)
        {
            if (keep == null) throw new ArgumentNullException(nameof(keep));
            if (_items.Count == 0 || _cursor < 0) return;

            var rebuilt = new List<PlaylistItem>(_items.Count);
            var rebuiltCursor = -1;

            for (var i = 0; i <= _cursor && i < _items.Count; i++)
            {
                var item = _items[i];
                if (!keep(item)) continue;

                rebuilt.Add(item);
                if (i == _cursor) rebuiltCursor = rebuilt.Count - 1;
            }

            if (rebuiltCursor >= 0 && _cursor + 1 < _items.Count)
            {
                for (var i = _cursor + 1; i < _items.Count; i++)
                {
                    var item = _items[i];
                    if (keep(item)) rebuilt.Add(item);
                }
            }

            _items.Clear();
            _items.AddRange(rebuilt);
            _cursor = rebuiltCursor >= 0 ? rebuiltCursor : rebuilt.Count - 1;
        }

        /// <summary>移除一个引用（失败、已删等）；其它项的游标位置随之修正。</summary>
        public void Remove(PlaylistItem item) => RetainOnly(candidate => !ReferenceEquals(candidate, item));

        /// <summary>测试用：按实际顺序取快照。</summary>
        public IReadOnlyList<PlaylistItem> Snapshot() => new List<PlaylistItem>(_items);
    }
}

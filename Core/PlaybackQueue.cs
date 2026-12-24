using System;
using System.Collections.Generic;

namespace 播放器.Core
{
    /// <summary>入队的结果（界面按它给一句人话）。</summary>
    public enum QueueAddResult
    {
        /// <summary>进队了。</summary>
        Added,

        /// <summary>已经在队里（不重复排）。</summary>
        AlreadyQueued,

        /// <summary>队列满了。</summary>
        Full,

        /// <summary>路径不成立（空串之类），没收。</summary>
        Rejected
    }

    /// <summary>
    /// 「下一首播放」队列：临时插播用的队伍。
    /// <para>
    /// <b>纯逻辑，只认路径</b>：它不碰播放列表、也不直接写文件——队列是"这一次听的时候想插播什么"。
    /// 模型本身只在内存里；1.49.0 起，主窗体会把队序随会话快照（v3）保存和恢复，
    /// 但这不是模型的职责，也不另写一份队列文件。
    /// 入队时去重、有条数上限（再多就不是"插播"而是"重排整个列表"了）。
    /// </para>
    /// <para>
    /// 顺序就是<b>入队顺序</b>：后来的排在队尾，播完一首再从队首取下一条。
    /// </para>
    /// </summary>
    public sealed class PlaybackQueue
    {
        /// <summary>队里最多几条。</summary>
        public const int Capacity = 20;

        private readonly List<string> _paths = new List<string>();

        /// <summary>队列内容真的改变后发一次（不表示界面已刷新；界面仍走自己的汇总出口）。</summary>
        public event EventHandler? Changed;

        /// <summary>队里现在有几条。</summary>
        public int Count => _paths.Count;

        /// <summary>队里的路径，从队首到队尾（只读，给界面标记用）。</summary>
        public IReadOnlyList<string> Paths => _paths;

        /// <summary>入队一条。</summary>
        public QueueAddResult Enqueue(string path)
        {
            if (string.IsNullOrEmpty(path)) return QueueAddResult.Rejected;
            if (Contains(path)) return QueueAddResult.AlreadyQueued;
            if (_paths.Count >= Capacity) return QueueAddResult.Full;

            _paths.Add(path);
            Changed?.Invoke(this, EventArgs.Empty);
            return QueueAddResult.Added;
        }

        /// <summary>这条在不在队里。</summary>
        public bool Contains(string path)
        {
            return IndexOf(path) >= 0;
        }

        /// <summary>
        /// 这条在队里的下标（队首为 0）；不在、空路径时返回 -1。
        /// <para>比较口径与 <see cref="Contains"/> / <see cref="Remove"/> 一致：不区分大小写。</para>
        /// </summary>
        public int IndexOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return -1;

            for (var i = 0; i < _paths.Count; i++)
            {
                if (string.Equals(_paths[i], path, StringComparison.OrdinalIgnoreCase)) return i;
            }

            return -1;
        }

        /// <summary>
        /// 把下标 <paramref name="fromIndex"/> 的条目移到最终下标 <paramref name="toIndex"/>。
        /// <para>
        /// 只调整既有条目，不改变条数、路径或去重规则。越界 / 相同下标不改动并返回假。
        /// </para>
        /// </summary>
        public bool Move(int fromIndex, int toIndex)
        {
            if (fromIndex < 0 || fromIndex >= _paths.Count) return false;
            if (toIndex < 0 || toIndex >= _paths.Count) return false;
            if (fromIndex == toIndex) return false;

            var path = _paths[fromIndex];
            _paths.RemoveAt(fromIndex);
            _paths.Insert(toIndex, path);
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }

        /// <summary>
        /// 把 <paramref name="indexes"/> 选中的条目当成一个块移走，按原相对顺序插到
        /// 移动前的 <paramref name="insertBefore"/> 之前（1.50.0）。
        /// <para>
        /// 与 <see cref="Playlist.MoveMany"/> 一样，落点用移动前的坐标；落点还在选中块的
        /// 首尾范围里（含两端）就不压缩中间未选中的条目，算一次 no-op。全选、空选择、
        /// 越界下标也都不改。返回值是移动后这些条目的新下标（升序）；没有移动返回空表。
        /// 真正移动时只发一次 <see cref="Changed"/>。
        /// </para>
        /// </summary>
        public IReadOnlyList<int> MoveMany(IEnumerable<int> indexes, int insertBefore)
        {
            if (indexes == null || insertBefore < 0 || insertBefore > _paths.Count)
                return Array.Empty<int>();

            var targets = new List<int>();
            var seen = new HashSet<int>();

            foreach (var index in indexes)
            {
                if (index < 0 || index >= _paths.Count || !seen.Add(index)) continue;
                targets.Add(index);
            }

            if (targets.Count == 0 || targets.Count == _paths.Count) return Array.Empty<int>();

            targets.Sort();

            // 落点仍在块的跨度里，不算移动；否则非连续选择会把中间未选中的条目压走。
            if (insertBefore >= targets[0] && insertBefore <= targets[^1] + 1)
                return Array.Empty<int>();

            var block = new List<string>(targets.Count);
            foreach (var index in targets) block.Add(_paths[index]);

            var removedBefore = 0;
            foreach (var index in targets) if (index < insertBefore) removedBefore++;

            for (var i = targets.Count - 1; i >= 0; i--) _paths.RemoveAt(targets[i]);

            var at = insertBefore - removedBefore;
            _paths.InsertRange(at, block);
            Changed?.Invoke(this, EventArgs.Empty);

            var moved = new List<int>(block.Count);
            for (var i = 0; i < block.Count; i++) moved.Add(at + i);
            return moved;
        }

        /// <summary>
        /// 按下标一次移除多条（1.50.0）。越界与重复下标忽略；真正删掉至少一条才发一次
        /// <see cref="Changed"/>，返回删掉的条数。空列表与不存在的下标是 no-op。
        /// </summary>
        public int RemoveMany(IEnumerable<int> indexes)
        {
            if (indexes == null) return 0;

            var targets = new HashSet<int>();

            foreach (var index in indexes)
                if (index >= 0 && index < _paths.Count) targets.Add(index);

            if (targets.Count == 0) return 0;

            var sorted = new List<int>(targets);
            sorted.Sort();
            for (var i = sorted.Count - 1; i >= 0; i--) _paths.RemoveAt(sorted[i]);

            Changed?.Invoke(this, EventArgs.Empty);
            return sorted.Count;
        }

        /// <summary>
        /// 原子换成一整个队序（1.50.0）：窗口撤销 / 重做恢复快照时使用。
        /// <para>
        /// 空项、重复路径（按现有不区分大小写的口径）或超过 <see cref="Capacity"/> 都整次拒绝，
        /// 队列与 <see cref="Changed"/> 都不动，返回假。合法输入会原样换入（不裁剪空白）；
        /// 空表可以清空。接受即返回真，但只有实际顺序 / 路径内容变了才发一次
        /// <see cref="Changed"/>。
        /// </para>
        /// </summary>
        public bool ReplaceAll(IReadOnlyList<string>? paths)
        {
            if (paths == null || paths.Count > Capacity) return false;

            var accepted = new List<string>(paths.Count);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var path in paths)
            {
                if (string.IsNullOrEmpty(path) || !seen.Add(path)) return false;
                accepted.Add(path);
            }

            var same = accepted.Count == _paths.Count;

            if (same)
            {
                for (var i = 0; i < accepted.Count; i++)
                {
                    if (string.Equals(accepted[i], _paths[i], StringComparison.Ordinal)) continue;
                    same = false;
                    break;
                }
            }

            if (same) return true;

            _paths.Clear();
            _paths.AddRange(accepted);
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }

        /// <summary>取队首并把它移出队列；队空返回 <c>null</c>。</summary>
        public string? Dequeue()
        {
            if (_paths.Count == 0) return null;

            var path = _paths[0];
            _paths.RemoveAt(0);
            Changed?.Invoke(this, EventArgs.Empty);
            return path;
        }

        /// <summary>把某一条移出队列（例如它已经被手动播到了）。返回是否真的移掉了一条。</summary>
        public bool Remove(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;

            for (var i = 0; i < _paths.Count; i++)
            {
                if (!string.Equals(_paths[i], path, StringComparison.OrdinalIgnoreCase)) continue;

                _paths.RemoveAt(i);
                Changed?.Invoke(this, EventArgs.Empty);
                return true;
            }

            return false;
        }

        /// <summary>
        /// 把队里某一条的路径换成新路径（1.44.0 重新定位丢失媒体）。
        /// <para>
        /// 保持它在队里的位置；新路径已经在队里时只去掉旧的那条，不再制造重复。
        /// 返回是否真的改了队列。
        /// </para>
        /// </summary>
        public bool ReplacePath(string oldPath, string newPath)
        {
            if (string.IsNullOrEmpty(oldPath) || string.IsNullOrEmpty(newPath)) return false;
            if (string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase)) return false;

            var oldIndex = -1;

            for (var i = 0; i < _paths.Count; i++)
            {
                if (!string.Equals(_paths[i], oldPath, StringComparison.OrdinalIgnoreCase)) continue;

                oldIndex = i;
                break;
            }

            if (oldIndex < 0) return false;

            for (var i = 0; i < _paths.Count; i++)
            {
                if (i == oldIndex) continue;

                if (string.Equals(_paths[i], newPath, StringComparison.OrdinalIgnoreCase))
                {
                    _paths.RemoveAt(oldIndex);
                    Changed?.Invoke(this, EventArgs.Empty);
                    return true;
                }
            }

            _paths[oldIndex] = newPath;
            Changed?.Invoke(this, EventArgs.Empty);
            return true;
        }

        /// <summary>清空。</summary>
        public void Clear()
        {
            if (_paths.Count == 0) return;
            _paths.Clear();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}

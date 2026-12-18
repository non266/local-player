using System;
using System.Collections.Generic;
using System.Linq;

namespace 播放器.Core
{
    /// <summary>播放列表排序依据。</summary>
    public enum PlaylistSortField
    {
        /// <summary>按加入顺序，用于"恢复原始顺序"。</summary>
        AddedOrder,

        Name,

        Path,

        Duration
    }

    /// <summary>
    /// 有序的播放列表模型。内容变更（增删改、换位、排序、清空）会先触发
    /// <see cref="ContentChanged"/>、再触发 <see cref="Changed"/>；只切换当前项时只触发
    /// <see cref="Changed"/>。界面据此整体刷新（列表规模在本地播放场景下完全够用）。
    /// </summary>
    public sealed class Playlist
    {
        private readonly List<PlaylistItem> _items = new List<PlaylistItem>();
        private int _nextOrder;

        /// <summary>
        /// 路径 → 索引的索引表。
        /// <para>
        /// 时长扫描是<b>逐条</b>回填的，每回填一条都要按路径找条目。以前是线性扫描，
        /// 于是给 n 条记录补全时长就要 O(n²) 次字符串比较（外加重复扫描 ListView），
        /// 列表上千条时后面几条每次都要几百万次比较。这里用字典把查找压成 O(1)。
        /// </para>
        /// <para>任何改变顺序或数量的操作都必须重建它（见 <see cref="RebuildIndex"/>）。</para>
        /// </summary>
        private readonly Dictionary<string, int> _indexByPath =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        /// <summary>列表内容或当前项发生变化。</summary>
        public event EventHandler? Changed;

        /// <summary>
        /// <b>列表内容</b>发生变化（增删改、换位、排序、清空），但切换当前项不算。
        /// <para>
        /// <see cref="Changed"/> 把"开始播下一首"也当成一次变化，界面据此整体刷新是对的。
        /// 但歌单的"有没有改动过"不能用它判断：播放一首歌就会把当前项挪一格，
        /// 那样每播一首歌单都会被标成"已修改"，提示就变成噪音了。
        /// </para>
        /// </summary>
        public event EventHandler? ContentChanged;

        /// <summary>只读的条目集合，索引即列表序号。</summary>
        public IReadOnlyList<PlaylistItem> Items => _items;

        public int Count => _items.Count;

        /// <summary>当前（正在播放的）条目索引，-1 表示无。</summary>
        public int CurrentIndex { get; private set; } = -1;

        /// <summary>当前条目。</summary>
        public PlaylistItem? Current =>
            CurrentIndex >= 0 && CurrentIndex < _items.Count ? _items[CurrentIndex] : null;

        /// <summary>
        /// 添加单个文件。返回其索引。
        /// </summary>
        public int Add(string filePath)
        {
            _items.Add(new PlaylistItem(filePath) { AddedOrder = _nextOrder++ });
            RememberFirst(filePath, _items.Count - 1);
            OnContentChanged();
            return _items.Count - 1;
        }

        /// <summary>
        /// 添加一个已经带显示标题 / 歌手的条目（1.41.0，Meting 用）。
        /// <para>
        /// 标题不是路径的一部分，但会话快照 v2（1.43.0）会为标题非空的条目保存
        /// 标题 / 歌手，避免重启后 Meting 条目退化成代理 URL。
        /// </para>
        /// </summary>
        internal int Add(PlaylistItem item)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));

            item.AddedOrder = _nextOrder++;
            _items.Add(item);
            RememberFirst(item.FilePath, _items.Count - 1);
            OnContentChanged();

            return _items.Count - 1;
        }

        /// <summary>
        /// 批量添加带标题的条目（1.41.0）。整批只触发一次
        /// <see cref="ContentChanged"/>；标题 / 歌手跟着对象走。
        /// </summary>
        internal IReadOnlyList<int> AddRange(IEnumerable<PlaylistItem> items)
        {
            var added = new List<int>();

            if (items != null)
            {
                foreach (var item in items)
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.FilePath)) continue;

                    item.AddedOrder = _nextOrder++;
                    _items.Add(item);
                    added.Add(_items.Count - 1);
                    RememberFirst(item.FilePath, _items.Count - 1);
                }
            }

            if (added.Count > 0) OnContentChanged();
            return added;
        }

        /// <summary>
        /// 批量添加带标题的条目并跳过已存在的路径（1.41.0）。
        /// 同一批内重复的路径也只保留第一次出现的那一项。
        /// </summary>
        internal IReadOnlyList<int> AddRangeDistinct(IEnumerable<PlaylistItem> items)
        {
            var batch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var fresh = new List<PlaylistItem>();

            if (items != null)
            {
                foreach (var item in items)
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.FilePath)) continue;
                    if (_indexByPath.ContainsKey(item.FilePath)) continue;
                    if (!batch.Add(item.FilePath)) continue;

                    fresh.Add(item);
                }
            }

            return AddRange(fresh);
        }

        /// <summary>
        /// 批量添加，返回新增条目的索引列表。整批只触发一次
        /// <see cref="ContentChanged"/>（随后触发一次 <see cref="Changed"/>）。
        /// <para>
        /// 1.33.0 起和 <see cref="Add"/> 保持同一套事件契约：批量加入也要让
        /// 「当前歌单有没有改动」与撤销快照失效逻辑看得到。以前这里只发
        /// <see cref="Changed"/>，拖入多个文件 / m3u 追加不会把歌单标成「未保存」。
        /// </para>
        /// </summary>
        public IReadOnlyList<int> AddRange(IEnumerable<string> filePaths)
        {
            var added = new List<int>();
            foreach (var path in filePaths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                _items.Add(new PlaylistItem(path) { AddedOrder = _nextOrder++ });
                added.Add(_items.Count - 1);
                RememberFirst(path, _items.Count - 1);
            }

            if (added.Count > 0) OnContentChanged();
            return added;
        }

        /// <summary>
        /// 批量添加并跳过已存在的路径，用于"打开文件夹"这类容易重复的场景。
        /// </summary>
        public IReadOnlyList<int> AddRangeDistinct(IEnumerable<string> filePaths)
        {
            // 同一批里也可能有重复（比如选了互相重叠的两个目录），所以还需要一个批内集合。
            var batch = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var fresh = new List<string>();

            foreach (var path in filePaths)
            {
                if (string.IsNullOrWhiteSpace(path)) continue;
                if (_indexByPath.ContainsKey(path)) continue;
                if (!batch.Add(path)) continue;

                fresh.Add(path);
            }

            return AddRange(fresh);
        }

        /// <summary>在指定位置插入。</summary>
        public void Insert(int index, string filePath)
        {
            index = Math.Clamp(index, 0, _items.Count);
            _items.Insert(index, new PlaylistItem(filePath) { AddedOrder = _nextOrder++ });

            if (CurrentIndex >= index) CurrentIndex++;
            RebuildIndex();
            OnContentChanged();
        }

        /// <summary>
        /// 把某一项的地址换成另一个，**条目的位置与"加入顺序"都不变**。
        /// <para>
        /// 用途只有一个：DVD 在 <c>dvd://</c>（菜单）与 <c>dvdsimple://</c>（直接放主标题）之间切换时，
        /// 就地改当前那一行——不能 <see cref="Add"/> 一条新的，否则列表里会出现两行「DVD 光盘 (L:)」，
        /// 上一首 / 下一首也会莫名其妙地停在同一个盘上。
        /// </para>
        /// <para>
        /// <see cref="PlaylistItem.FilePath"/> 是只读的，所以这里是**换一个新条目对象**、把
        /// <see cref="PlaylistItem.AddedOrder"/> 带过去；条目上的时长 / 错误标记不保留（光盘本来也没有）。
        /// 会触发一次 <see cref="ContentChanged"/>（"列表内容变了"的那一类）。
        /// </para>
        /// </summary>
        public void SetPath(int index, string filePath)
        {
            if (index < 0 || index >= _items.Count) return;
            if (string.IsNullOrWhiteSpace(filePath)) return;

            var old = _items[index];
            if (string.Equals(old.FilePath, filePath, StringComparison.OrdinalIgnoreCase)) return;

            _items[index] = new PlaylistItem(filePath) { AddedOrder = old.AddedOrder };
            RebuildIndex();
            OnContentChanged();
        }

        /// <summary>
        /// 成批把条目换到新路径（1.44.0「重新定位丢失的媒体」）。
        /// <para>
        /// 保留位置、<see cref="PlaylistItem.AddedOrder"/>、标题 / 歌手；换路径后时长要重新读，
        /// 旧的错误标记也不成立，所以这两样清空。整批只触发一次内容事件；索引越界 / 空路径 /
        /// 与旧路径相同的项直接跳过。这里不检查文件是否存在——调用方必须先用真实磁盘核对过。
        /// </para>
        /// </summary>
        public int ReplacePaths(IReadOnlyDictionary<int, string> replacements)
        {
            if (replacements == null || replacements.Count == 0) return 0;

            var changes = new List<(int Index, string Path)>();

            foreach (var pair in replacements.OrderBy(p => p.Key))
            {
                if (pair.Key < 0 || pair.Key >= _items.Count) continue;
                if (string.IsNullOrWhiteSpace(pair.Value)) continue;

                var old = _items[pair.Key];
                if (string.Equals(old.FilePath, pair.Value, StringComparison.OrdinalIgnoreCase))
                    continue;

                changes.Add((pair.Key, pair.Value));
            }

            if (changes.Count == 0) return 0;

            foreach (var (index, path) in changes)
            {
                var old = _items[index];

                _items[index] = new PlaylistItem(path, old.Title, old.Artist)
                {
                    AddedOrder = old.AddedOrder
                };
            }

            RebuildIndex();
            OnContentChanged();
            return changes.Count;
        }

        /// <summary>
        /// 移除指定索引。若移除的是当前项，则当前索引回到 -1（由调用方决定是否停止播放）。
        /// </summary>
        public void RemoveAt(int index)
        {
            if (index < 0 || index >= _items.Count) return;

            _items.RemoveAt(index);

            if (index == CurrentIndex)
            {
                CurrentIndex = -1;
            }
            else if (index < CurrentIndex)
            {
                CurrentIndex--;
            }

            RebuildIndex();
            OnContentChanged();
        }

        /// <summary>
        /// 批量移除（内部按索引倒序删除）。
        /// <para>
        /// <b>整批只触发一次 <see cref="Changed"/></b>：以前是每个索引走一次
        /// <see cref="RemoveAt"/>，界面收到 n 次通知就要整体重建 n 次列表，
        /// 一次删掉几百项会让窗口明显卡住。
        /// </para>
        /// </summary>
        public void RemoveMany(IEnumerable<int> indexes)
        {
            var targets = indexes.Distinct().Where(i => i >= 0 && i < _items.Count).ToList();
            if (targets.Count == 0) return;

            var removedCurrent = targets.Contains(CurrentIndex);

            // 从后往前删，前面的索引才不会失效。
            targets.Sort();
            for (var i = targets.Count - 1; i >= 0; i--)
                _items.RemoveAt(targets[i]);

            if (removedCurrent)
            {
                CurrentIndex = -1;
            }
            else if (CurrentIndex >= 0)
            {
                // 数一数当前项前面被删掉了几个。
                var before = 0;
                foreach (var index in targets)
                {
                    if (index < CurrentIndex) before++;
                }

                CurrentIndex -= before;
            }

            RebuildIndex();
            OnContentChanged();
        }

        /// <summary>把条目从 <paramref name="from"/> 移到 <paramref name="to"/>。</summary>
        public void Move(int from, int to)
        {
            if (from < 0 || from >= _items.Count) return;
            to = Math.Clamp(to, 0, _items.Count - 1);
            if (from == to) return;

            var item = _items[from];
            _items.RemoveAt(from);
            _items.Insert(to, item);

            // 同步当前索引，保证正在播放的条目不会因为拖动而错位。
            if (CurrentIndex == from)
            {
                CurrentIndex = to;
            }
            else if (from < CurrentIndex && to >= CurrentIndex)
            {
                CurrentIndex--;
            }
            else if (from > CurrentIndex && to <= CurrentIndex)
            {
                CurrentIndex++;
            }

            RebuildIndex();
            OnContentChanged();
        }

        /// <summary>
        /// 整批移动（1.32.0）：把 <paramref name="indexes"/> 选中的条目当成一个块，
        /// 按它们原来的相对顺序插到 <paramref name="insertBefore"/> 之前。
        /// <para>
        /// <paramref name="insertBefore"/> 用的是<b>移动前</b>的索引坐标：例如 6 项里选
        /// <c>[1,3]</c>、插到 5 之前，等价于"删掉这两项之后插到剩下 4 项的索引 3"。
        /// 整批只触发一次 <see cref="ContentChanged"/>。
        /// </para>
        /// <para>
        /// 返回值是移动之后这些条目的新索引（升序）；全选时没有可移动的东西，返回空表。
        /// 当前项按对象引用重算，正在播的那一条不会因为换位而指到别人身上。
        /// </para>
        /// </summary>
        public IReadOnlyList<int> MoveMany(IEnumerable<int> indexes, int insertBefore)
        {
            var targets = indexes.Distinct().Where(i => i >= 0 && i < _items.Count).ToList();
            if (targets.Count == 0) return Array.Empty<int>();

            // 全选时"移动"没有意义；直接返回，免得白重建一次界面。
            if (targets.Count == _items.Count) return Array.Empty<int>();

            targets.Sort();
            insertBefore = Math.Clamp(insertBefore, 0, _items.Count);

            var current = Current;
            var block = targets.Select(i => _items[i]).ToList();

            // 删掉之后，插入点前面少了几个被选中的条目，要把这部分补回来。
            var removedBefore = targets.Count(i => i < insertBefore);

            for (var i = targets.Count - 1; i >= 0; i--)
                _items.RemoveAt(targets[i]);

            var at = Math.Clamp(insertBefore - removedBefore, 0, _items.Count);
            _items.InsertRange(at, block);

            CurrentIndex = current == null ? -1 : _items.IndexOf(current);
            RebuildIndex();
            OnContentChanged();

            var moved = new List<int>(block.Count);
            for (var i = 0; i < block.Count; i++) moved.Add(at + i);
            return moved;
        }

        /// <summary>
        /// 在筛选结果内整批换位（1.47.0）：只重排 <paramref name="visibleIndexes"/> 这些**槽位**
        /// 里的条目，其它槽位（被筛选隐藏的条目）的对象与下标都不动。
        /// <para>
        /// 坐标分两层：<paramref name="selectedIndexes"/> 是模型下标（必须都在可见集合里）；
        /// <paramref name="insertBeforeVisiblePosition"/> 是**可见顺序**里的插入边界，
        /// 0 表示第一条之前，<c>visibleIndexes.Count</c> 表示最后一条之后。与
        /// <see cref="MoveMany"/> 一样按块移动：块内顺序不变；落点还在选中块原来的首尾范围里
        /// （含两端）就不动，避免把非连续选中的空隙压掉。
        /// </para>
        /// <para>
        /// 无筛选时 <paramref name="visibleIndexes"/> 就是全部下标，结果与 <see cref="MoveMany"/>
        /// 等价。这里只把可见条目重新摆进原有可见槽位：隐藏条目不参与搬运。
        /// 可见索引必须严格递增、不重复且在范围内，选中项也必须是可见项；输入不成立时不改动并返回空。
        /// 当前项按对象引用重找下标，正在播的条目不会换到别的对象上。
        /// 返回选中块移动后的模型下标（按块内顺序）；没有移动也返回空。
        /// </para>
        /// </summary>
        public IReadOnlyList<int> MoveManyInView(
            IReadOnlyList<int> visibleIndexes,
            IEnumerable<int> selectedIndexes,
            int insertBeforeVisiblePosition)
        {
            if (visibleIndexes == null || selectedIndexes == null) return Array.Empty<int>();
            if (insertBeforeVisiblePosition < 0 || insertBeforeVisiblePosition > visibleIndexes.Count)
                return Array.Empty<int>();

            var visible = new List<int>(visibleIndexes.Count);
            var visibleSet = new HashSet<int>();

            for (var i = 0; i < visibleIndexes.Count; i++)
            {
                var index = visibleIndexes[i];
                if (index < 0 || index >= _items.Count) return Array.Empty<int>();
                if (i > 0 && index <= visible[i - 1]) return Array.Empty<int>();

                visible.Add(index);
                visibleSet.Add(index);
            }

            var selected = new HashSet<int>();

            foreach (var index in selectedIndexes)
            {
                if (!visibleSet.Contains(index)) return Array.Empty<int>();
                selected.Add(index);
            }

            if (selected.Count == 0 || selected.Count == visible.Count) return Array.Empty<int>();

            var selectedPositions = new List<int>(selected.Count);

            for (var i = 0; i < visible.Count; i++)
            {
                if (selected.Contains(visible[i])) selectedPositions.Add(i);
            }

            if (selectedPositions.Count == 0) return Array.Empty<int>();

            // 与原拖动入口同一个边界：落点仍在选中块的跨度内（含两端）就不改变。
            if (insertBeforeVisiblePosition >= selectedPositions[0]
                && insertBeforeVisiblePosition <= selectedPositions[^1] + 1)
            {
                return Array.Empty<int>();
            }

            var current = Current;
            var before = new List<PlaylistItem>(visible.Count);
            var block = new List<PlaylistItem>(selectedPositions.Count);

            foreach (var index in visible)
            {
                if (selected.Contains(index))
                    block.Add(_items[index]);
                else
                    before.Add(_items[index]);
            }

            var removedBefore = selectedPositions.Count(position => position < insertBeforeVisiblePosition);
            var at = insertBeforeVisiblePosition - removedBefore;
            before.InsertRange(at, block);

            for (var i = 0; i < visible.Count; i++)
                _items[visible[i]] = before[i];

            CurrentIndex = current == null ? -1 : _items.IndexOf(current);
            RebuildIndex();
            OnContentChanged();

            var moved = new List<int>(block.Count);
            for (var i = 0; i < block.Count; i++) moved.Add(visible[at + i]);
            return moved;
        }

        /// <summary>
        /// 用一整套已存在的条目对象整体替换列表（1.35.0 的完整编辑撤销 / 重做用）。
        /// <para>
        /// 条目对象<b>原样保留</b>：时长、错误标记、队列标记、加入顺序都不复制、不重建。
        /// 整批只触发一次 <see cref="ContentChanged"/>；路径索引按新顺序重建。
        /// </para>
        /// <para>
        /// <paramref name="currentIndex"/> 由调用方按“当前正在播的条目在新列表里的位置”算好；
        /// 越界或 -1 表示没有当前项。这里不猜、不按路径找。
        /// </para>
        /// </summary>
        public void ReplaceAll(IReadOnlyList<PlaylistItem> items, int currentIndex)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));

            for (var i = 0; i < items.Count; i++)
            {
                if (items[i] == null)
                    throw new ArgumentException("列表里不能有空条目", nameof(items));
            }

            _items.Clear();
            _items.AddRange(items);

            CurrentIndex = currentIndex >= 0 && currentIndex < _items.Count ? currentIndex : -1;

            RebuildIndex();
            OnContentChanged();
        }

        /// <summary>
        /// 把一批条目按<b>最终位置</b>还原回列表（1.32.0 的"撤销移除"与 1.33.0 的"撤销清空"用）。
        /// <para>
        /// <paramref name="indexes"/> 是这些条目在还原之后的索引。实现是"先按索引把还原项填进
        /// 一个定长数组，再按顺序把原来的项填进剩下的空位"，所以是一次 O(n)，不会在 50,000 条时
        /// 变成逐条 <see cref="Insert"/> 的 O(n²)。
        /// </para>
        /// <para>
        /// 条目对象原样保留（<see cref="PlaylistItem.AddedOrder"/>、时长、错误标记都不丢）；
        /// 整批只触发一次 <see cref="ContentChanged"/>。当前项按对象引用重算：它若没被删，
        /// 索引跟着移位；它若本来就不在列表里（被删掉了），保持 -1，**不假装恢复播放**。
        /// </para>
        /// </summary>
        public IReadOnlyList<int> InsertRestored(
            IReadOnlyList<PlaylistItem> items, IReadOnlyList<int> indexes)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (indexes == null) throw new ArgumentNullException(nameof(indexes));
            if (items.Count != indexes.Count)
                throw new ArgumentException("还原项与索引的数量必须一致", nameof(indexes));
            if (items.Count == 0) return Array.Empty<int>();

            var total = _items.Count + items.Count;
            var slots = new PlaylistItem?[total];
            var restored = new List<(int Index, PlaylistItem Item)>(items.Count);

            for (var i = 0; i < items.Count; i++)
            {
                var index = indexes[i];

                if (index < 0 || index >= total)
                    throw new ArgumentOutOfRangeException(nameof(indexes), index, "还原索引越界");

                if (slots[index] != null)
                    throw new ArgumentException("还原索引不能重复", nameof(indexes));

                slots[index] = items[i];
                restored.Add((index, items[i]));
            }

            var current = Current;

            var oldIndex = 0;
            for (var i = 0; i < total; i++)
            {
                if (slots[i] != null) continue;

                if (oldIndex >= _items.Count)
                    throw new ArgumentException("还原索引与现有条目数量对不上", nameof(indexes));

                slots[i] = _items[oldIndex++];
            }

            if (oldIndex != _items.Count)
                throw new ArgumentException("还原索引与现有条目数量对不上", nameof(indexes));

            _items.Clear();
            foreach (var item in slots) _items.Add(item!);

            CurrentIndex = current == null ? -1 : _items.IndexOf(current);
            RebuildIndex();
            OnContentChanged();

            restored.Sort((a, b) => a.Index.CompareTo(b.Index));
            return restored.Select(pair => pair.Index).ToList();
        }

        /// <summary>
        /// 按指定依据重排列表。当前播放项会跟着走，不会因为排序而错位。
        /// </summary>
        public void Sort(PlaylistSortField field, bool descending)
        {
            if (_items.Count <= 1) return;

            var current = Current;

            IOrderedEnumerable<PlaylistItem> ordered = field switch
            {
                PlaylistSortField.Name => _items.OrderBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase),
                PlaylistSortField.Path => _items.OrderBy(i => i.FilePath, StringComparer.CurrentCultureIgnoreCase),
                PlaylistSortField.Duration => _items.OrderBy(i => i.Duration ?? TimeSpan.Zero),
                _ => _items.OrderBy(i => i.AddedOrder)
            };

            var sorted = (descending ? ordered.Reverse() : ordered).ToList();

            _items.Clear();
            _items.AddRange(sorted);

            // 用引用找回来，避免依赖 PlaylistItem 的 Equals。
            CurrentIndex = current == null ? -1 : _items.IndexOf(current);

            RebuildIndex();
            OnContentChanged();
        }

        /// <summary>清空列表。</summary>
        public void Clear()
        {
            if (_items.Count == 0 && CurrentIndex == -1) return;
            _items.Clear();
            _indexByPath.Clear();
            CurrentIndex = -1;
            OnContentChanged();
        }

        /// <summary>设置当前条目索引（不触发播放，仅更新模型）。</summary>
        public void SetCurrent(int index)
        {
            var value = index >= 0 && index < _items.Count ? index : -1;
            if (value == CurrentIndex) return;
            CurrentIndex = value;
            OnChanged();
        }

        /// <summary>按路径查找首个匹配项。O(1)（走 <see cref="_indexByPath"/>）。</summary>
        public int IndexOfPath(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return -1;
            return _indexByPath.TryGetValue(filePath, out var index) ? index : -1;
        }

        /// <summary>
        /// 更新某个条目的时长（由后台扫描器回调）。
        /// <para>
        /// 这里刻意<b>不</b>触发 <see cref="Changed"/>：扫描是逐条完成的，
        /// 整体重建列表会不断重置滚动位置并造成闪烁，界面改为直接更新对应行。
        /// </para>
        /// </summary>
        public bool SetDuration(string filePath, TimeSpan duration)
        {
            var index = IndexOfPath(filePath);
            if (index < 0) return false;

            var item = _items[index];
            if (item.Duration.HasValue) return false;

            item.Duration = duration;
            return true;
        }

        // ---- 路径索引的维护 ---------------------------------------------------

        /// <summary>登记路径对应的索引，<b>只记第一次出现的位置</b>（与旧的线性查找语义一致）。</summary>
        private void RememberFirst(string filePath, int index)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            if (!_indexByPath.ContainsKey(filePath)) _indexByPath[filePath] = index;
        }

        /// <summary>数量或顺序发生位移后重建索引表。插入/删除/移动/排序本来就已经是 O(n)。</summary>
        private void RebuildIndex()
        {
            _indexByPath.Clear();

            for (var i = 0; i < _items.Count; i++)
                RememberFirst(_items[i].FilePath, i);
        }

        /// <summary>取出所有条目路径。</summary>
        public List<string> GetPaths() => _items.Select(i => i.FilePath).ToList();

        /// <summary>
        /// 汇总列表时长：已知时长之和，以及尚未解析出时长的条目数。
        /// 时长由后台扫描器逐条补全，所以这两个值会随着扫描推进而变化。
        /// </summary>
        public (TimeSpan Total, int Known, int Unknown) GetDurationSummary()
        {
            var total = TimeSpan.Zero;
            var known = 0;

            foreach (var item in _items)
            {
                if (item.Duration.HasValue)
                {
                    total += item.Duration.Value;
                    known++;
                }
            }

            return (total, known, _items.Count - known);
        }

        private void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

        /// <summary>
        /// 内容变了：先通知"内容有改动"，再通知界面整体刷新。
        /// <para>顺序固定成这样，"已修改"标记一定先于重新渲染的那一次发生。</para>
        /// </summary>
        private void OnContentChanged()
        {
            ContentChanged?.Invoke(this, EventArgs.Empty);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}

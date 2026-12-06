using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

// 列表：重新载入、选中项、多选按钮状态与下面那行详情。

namespace 播放器.Ui
{
    internal sealed partial class PlaylistLibraryDialog
    {
        // ---- 列表 -------------------------------------------------------------

        private void Reload(string? selectName = null)
        {
            _allPlaylists = PlaylistLibrary.List().ToList();
            _note = null;

            ApplyView(selectName, revealTarget: true);
        }

        /// <summary>
        /// 按当前搜索词与排序重建行；<b>不重新读盘</b>（打字时每次读盘太贵）。
        /// <para>
        /// <paramref name="selectName"/> 是新建 / 导入 / 改名 / 撤销删除的目标；它可能被当前
        /// 搜索或排序藏起来，这时清掉搜索并回到自定义顺序再选一次，避免“操作成功但看不见”。
        /// </para>
        /// </summary>
        private void ApplyView(string? selectName = null, bool revealTarget = false)
        {
            var wanted = new List<string>();

            if (!string.IsNullOrEmpty(selectName))
            {
                wanted.Add(selectName!);
            }
            else
            {
                wanted.AddRange(SelectedPlaylists().Select(playlist => playlist.Name));

                if (wanted.Count == 0 && !string.IsNullOrEmpty(_result.CurrentName))
                    wanted.Add(_result.CurrentName!);
            }

            var view = PlaylistLibraryView
                .Apply(_allPlaylists, _searchBox.Text, _sort, PlaylistUsage.LastUsedUtc)
                .ToList();

            if (revealTarget && !string.IsNullOrEmpty(selectName) &&
                !view.Any(playlist => SameName(playlist.Name, selectName)))
            {
                ResetView();
                view = PlaylistLibraryView
                    .Apply(_allPlaylists, _searchBox.Text, _sort, PlaylistUsage.LastUsedUtc)
                    .ToList();
            }

            _playlists = view;
            FillRows();
            SelectRows(wanted);

            OnSelectionChanged();
        }

        private void FillRows()
        {
            _list.BeginUpdate();

            try
            {
                _list.Items.Clear();

                foreach (var playlist in _playlists)
                {
                    var isCurrent = IsCurrent(playlist.Name);

                    // 当前歌单加"●"并加粗：一眼知道现在列表对应的是哪一份
                    var row = new ListViewItem(isCurrent ? "● " + playlist.Name : playlist.Name)
                    {
                        Tag = playlist,
                        ToolTipText = playlist.FilePath,
                        Font = isCurrent ? _currentFont : UiFonts.Sidebar
                    };

                    row.SubItems.Add(playlist.TrackCount < 0 ? "?" : playlist.TrackCount.ToString());
                    row.SubItems.Add(playlist.ModifiedLocal.ToString("yyyy-MM-dd HH:mm"));
                    row.SubItems.Add(FormatSize(playlist.Size));

                    _list.Items.Add(row);
                }
            }
            finally
            {
                _list.EndUpdate();
            }
        }

        /// <summary>
        /// 按名字重新选中；一份都没找到时选第一行（和旧行为一致）。
        /// <para>过滤后原来的选中项可能已经不可见，这时不能强行把它算成“还选着”。</para>
        /// </summary>
        private void SelectRows(IReadOnlyList<string> names)
        {
            _list.SelectedItems.Clear();

            ListViewItem? first = null;
            ListViewItem? last = null;

            foreach (ListViewItem row in _list.Items)
            {
                if (row.Tag is not SavedPlaylist playlist) continue;

                first ??= row;

                if (!names.Any(name => SameName(name, playlist.Name))) continue;

                row.Selected = true;
                last = row;
            }

            if (last == null && first != null) first.Selected = true;

            (last ?? first)?.EnsureVisible();
        }

        private static bool SameName(string? left, string? right) =>
            string.Equals(left, right, StringComparison.CurrentCultureIgnoreCase);

        /// <summary>回到“自定义顺序 + 空搜索”，并同步下拉与落盘偏好。</summary>
        private void ResetView()
        {
            _applyingView = true;

            try
            {
                _searchBox.Clear();
                _sort = PlaylistSort.Custom;
                _sortBox.SelectedIndex = _sortValues.IndexOf(PlaylistSort.Custom);
            }
            finally
            {
                _applyingView = false;
            }

            PlaylistUsage.SetSort(PlaylistSort.Custom);
        }

        private bool CanReorder =>
            _sort == PlaylistSort.Custom && string.IsNullOrWhiteSpace(_searchBox.Text);

        /// <summary>测试入口：搜索 / 排序时不能拖动。</summary>
        internal bool CanReorderForTest => CanReorder;

        /// <summary>测试入口：当前可见行（按显示顺序）。</summary>
        internal IReadOnlyList<string> VisibleNamesForTest =>
            _list.Items.Cast<ListViewItem>()
                .Select(row => row.SubItems[0].Text.Replace("● ", string.Empty))
                .ToList();

        /// <summary>测试入口：直接摆搜索词（走真实 TextChanged）。</summary>
        internal void SearchForTest(string text) => _searchBox.Text = text;

        /// <summary>测试入口：直接摆排序（走真实下拉事件）。</summary>
        internal void SortForTest(PlaylistSort sort)
        {
            var index = _sortValues.IndexOf(sort);
            if (index >= 0) _sortBox.SelectedIndex = index;
        }

        /// <summary>测试入口：清空搜索并回自定义顺序。</summary>
        internal void ResetViewForTest() => ResetView();

        /// <summary>测试入口：当前排序方式。</summary>
        internal PlaylistSort CurrentSortForTest => _sort;

        /// <summary>测试入口：按目标名字重载（走真实的“目标被过滤掉就清视图”路径）。</summary>
        internal void ReloadForTest(string? selectName = null) => Reload(selectName);

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            if (bytes < 1024L * 1024) return $"{bytes / 1024.0:0.#} KB";
            if (bytes < 1024L * 1024 * 1024) return $"{bytes / (1024.0 * 1024):0.#} MB";
            return $"{bytes / (1024.0 * 1024 * 1024):0.#} GB";
        }

        private SavedPlaylist? SelectedPlaylist() =>
            _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as SavedPlaylist : null;

        /// <summary>选中的那几份（按列表顺序）；多选时只有"删除"用得上。</summary>
        private List<SavedPlaylist> SelectedPlaylists()
        {
            var selected = new List<SavedPlaylist>();

            foreach (ListViewItem row in _list.SelectedItems)
            {
                if (row.Tag is SavedPlaylist playlist) selected.Add(playlist);
            }

            return selected;
        }

        private bool IsCurrent(string name) =>
            _result.CurrentName != null &&
            string.Equals(name, _result.CurrentName, StringComparison.CurrentCultureIgnoreCase);

        /// <summary>
        /// 按一组名字重新选中（1.33.0 的整批拖动之后要选中移动后的块）。
        /// <para>窗口刷新后行对象会重建，所以按名字找，不缓存 ListViewItem。</para>
        /// </summary>
        private void SelectPlaylistRows(IReadOnlyList<string> names)
        {
            if (names.Count == 0) return;

            var wanted = new HashSet<string>(names, StringComparer.CurrentCultureIgnoreCase);
            ListViewItem? last = null;

            _list.SelectedItems.Clear();

            foreach (ListViewItem row in _list.Items)
            {
                if (row.Tag is not SavedPlaylist playlist) continue;
                if (!wanted.Contains(playlist.Name)) continue;

                row.Selected = true;
                last = row;
            }

            last?.EnsureVisible();
            OnSelectionChanged();
        }

        private void OnSelectionChanged()
        {
            _note = null;

            var count = _list.SelectedItems.Count;

            // 载入 / 追加 / 重命名 针对"一份歌单"：选了两份以上就点不动（点哪一个都不明确）
            _loadButton.Enabled = count == 1;
            _appendButton.Enabled = count == 1;
            _renameButton.Enabled = count == 1;

            // 批量重命名要的就是"选了好几份"：一份直接点「重命名…」就够了
            _batchButton.Enabled = count > 1;

            // 删除支持多选：选中几个就删几个，按钮上直接写出个数
            _deleteButton.Enabled = count > 0;
            _deleteButton.Text = count > 1 ? $"删除选中的 {count} 个" : "删除";

            UpdateUndoDeleteButton();
            UpdateDetail();
        }

        /// <summary>
        /// 「撤销删除」按钮：只在本次窗口里删过东西时可点，文本直接写出还能恢复几份。
        /// </summary>
        private void UpdateUndoDeleteButton()
        {
            var count = _result.Deleted.Count;

            _undoDeleteButton.Enabled = count > 0;
            _undoDeleteButton.Text = count > 0 ? $"撤销删除（{count} 个）" : "撤销删除";
        }

        private void UpdateDetail()
        {
            if (_note != null)
            {
                _detail.Text = _note;
                return;
            }

            var selected = SelectedPlaylist();

            if (selected == null)
            {
                if (_allPlaylists.Count == 0)
                {
                    _detail.Text = "歌单库里还没有歌单。先回主窗口保存一个，或者把 m3u 文件拖进来。";
                    return;
                }

                var noMatch = string.IsNullOrWhiteSpace(_searchBox.Text)
                    ? string.Empty
                    : " · 没有匹配的歌单";

                _detail.Text = $"显示 {_playlists.Count} / 共 {_allPlaylists.Count}{noMatch}"
                               + (CanReorder ? string.Empty : " · 搜索或非自定义排序时不能拖动")
                               + " · 歌单文件夹：" + PlaylistLibrary.Directory;
                return;
            }

            var count = selected.TrackCount < 0 ? "读不出条目数" : $"{selected.TrackCount} 项";
            var used = PlaylistUsage.LastUsedUtc(selected.Name);

            _detail.Text = $"{selected.Name} · {count} · {selected.ModifiedLocal:yyyy-MM-dd HH:mm}"
                           + $" · {FormatSize(selected.Size)}"
                           + (used == null ? string.Empty : $" · 最近使用 {used.Value.ToLocalTime():yyyy-MM-dd HH:mm}")
                           + $" · {selected.FilePath}"
                           + (IsCurrent(selected.Name) ? "　（当前列表对应的歌单）" : string.Empty);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

// 批量整理：选中的歌单改虚拟分组 / 标签。

namespace 播放器.Ui
{
    internal sealed partial class PlaylistLibraryDialog
    {
        private void OrganizeSelected()
        {
            var selected = SelectedPlaylists();
            if (selected.Count == 0) return;

            var folders = _allPlaylists
                .Select(playlist => playlist.Folder)
                .Where(folder => !string.IsNullOrWhiteSpace(folder))
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(folder => folder, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            var single = selected.Count == 1;
            var initialFolder = single ? selected[0].Folder : string.Empty;
            var initialTags = single ? selected[0].Tags : Array.Empty<string>();

            var plan = PlaylistOrganizeDialog.Show(
                this,
                _palette ?? Themes.Light,
                selected.Count,
                folders,
                initialFolder,
                initialTags,
                multiple: !single);

            if (plan == null) return;

            ApplyOrganization(selected, plan);
        }

        private void ApplyOrganization(
            IReadOnlyList<SavedPlaylist> selected, PlaylistOrganizeDialog.Plan plan)
        {
            if (selected.Count == 0) return;

            var names = selected.Select(playlist => playlist.Name).ToList();
            var changes = new List<PlaylistOrganization>(selected.Count);
            var changed = false;

            foreach (var playlist in selected)
            {
                var folder = plan.ChangeFolder ? plan.Folder : playlist.Folder;
                var tags = plan.ChangeTags ? plan.Tags : playlist.Tags;

                if (!string.Equals(folder, playlist.Folder, StringComparison.CurrentCultureIgnoreCase) ||
                    !TagsEqual(tags, playlist.Tags))
                {
                    changed = true;
                }

                changes.Add(new PlaylistOrganization(playlist.Name, folder, tags));
            }

            if (!changed)
            {
                _note = "分组和标签没有变化。";
                UpdateDetail();
                return;
            }

            if (!PlaylistOrganizer.UpdateMany(changes, out var error))
            {
                MessageBox.Show(this, error, "整理歌单失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _result.Changed = true;
            Reload(names[0]);
            SelectPlaylistRows(names);

            _note = $"已更新 {names.Count} 个歌单的分组 / 标签（没有移动磁盘文件）。";
            UpdateDetail();
        }

        /// <summary>冒烟测试入口：跳过模态对话框，直接按给定值整理当前选中的歌单。</summary>
        internal bool OrganizeSelectedForTest(
            string folder, IReadOnlyList<string> tags, bool changeFolder = true, bool changeTags = true)
        {
            var selected = SelectedPlaylists();
            if (selected.Count == 0) return false;

            var plan = new PlaylistOrganizeDialog.Plan(
                changeFolder, folder, changeTags, tags);

            var before = _allPlaylists
                .Select(playlist => (playlist.Name, playlist.Folder, playlist.TagsText))
                .ToList();

            ApplyOrganization(selected, plan);

            var after = _allPlaylists
                .Select(playlist => (playlist.Name, playlist.Folder, playlist.TagsText))
                .ToList();

            return !before.SequenceEqual(after);
        }

        private static bool TagsEqual(
            IReadOnlyList<string> left, IReadOnlyList<string> right)
        {
            if (left.Count != right.Count) return false;

            for (var i = 0; i < left.Count; i++)
            {
                if (!string.Equals(left[i], right[i], StringComparison.CurrentCultureIgnoreCase))
                    return false;
            }

            return true;
        }
    }
}

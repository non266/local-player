using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using 播放器.Core;

// 单份操作：载入 / 追加 / 新建 / 改名 / 删除 / 打开文件夹。

namespace 播放器.Ui
{
    internal sealed partial class PlaylistLibraryDialog
    {
        // ---- 操作 -------------------------------------------------------------

        internal void LoadSelected()
        {
            var selected = SelectedPlaylist();
            if (selected == null) return;

            _result.LoadName = selected.Name;
            _result.Append = false;
            _result.NewName = null;      // 选了别的歌单，之前新建的那份就不切过去了

            DialogResult = DialogResult.OK;
            Close();
        }

        private void AppendSelected()
        {
            var selected = SelectedPlaylist();
            if (selected == null) return;

            _result.LoadName = selected.Name;
            _result.Append = true;
            _result.NewName = null;

            DialogResult = DialogResult.OK;
            Close();
        }

        /// <summary>
        /// 新建一个空歌单。文件在这里就建好（这本来就是"新建"该做的事），
        /// 至于要不要把当前播放列表切过去，等窗口关掉之后由主窗体问过用户再决定——
        /// 清空当前列表会打断正在放的东西，不该由一个"管理歌单"的窗口替用户决定。
        /// </summary>
        private void CreateNew()
        {
            var raw = InputDialog.Show(this, "新建歌单", "新歌单的名字：", SuggestName());
            if (raw == null) return;

            if (!PlaylistLibrary.TryNormalizeName(raw, out var name, out var error))
            {
                MessageBox.Show(this, error, "歌单名不可用", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (PlaylistLibrary.Exists(name))
            {
                MessageBox.Show(
                    this,
                    $"已经有一个叫「{name}」的歌单了。",
                    "新建歌单失败",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);

                return;
            }

            try
            {
                PlaylistLibrary.Create(name);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "新建歌单失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _result.NewName = name;
            _result.Changed = true;

            Reload(name);

            _note = $"已新建空歌单「{name}」；关掉本窗口后会问你要不要切过去。";
            UpdateDetail();
        }

        /// <summary>新歌单的默认名：新歌单 / 新歌单 2 / …（避开已经用掉的名字）。</summary>
        private static string SuggestName()
        {
            const string stem = "新歌单";

            var candidate = stem;

            for (var suffix = 2; suffix <= 99 && PlaylistLibrary.Exists(candidate); suffix++)
                candidate = $"{stem} {suffix}";

            return candidate;
        }

        private void RenameSelected()
        {
            var selected = SelectedPlaylist();
            if (selected == null) return;

            var raw = InputDialog.Show(this, "重命名歌单", "新的名字：", selected.Name);
            if (raw == null) return;

            if (!PlaylistLibrary.Rename(selected.Name, raw, out var actual, out var error))
            {
                MessageBox.Show(this, error, "重命名歌单失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (IsCurrent(selected.Name)) _result.CurrentName = actual;

            _result.Changed = true;
            Reload(actual);

            _note = $"「{selected.Name}」已改名为「{actual}」。";
            UpdateDetail();
        }

        /// <summary>
        /// 删除选中的歌单（支持多选）：<b>一次确认，逐个删</b>，删不掉的说清是哪一个、为什么。
        /// <para>返回真的删掉了几个。<paramref name="confirm"/> 为 false 时不弹确认框（给冒烟测试用）。</para>
        /// </summary>
        internal int DeleteSelected(bool confirm)
        {
            var selected = SelectedPlaylists();
            if (selected.Count == 0) return 0;

            if (confirm)
            {
                var what = selected.Count == 1
                    ? $"要删除歌单「{selected[0].Name}」吗？"
                    : $"要删除这 {selected.Count} 个歌单吗？\n\n"
                      + string.Join("\n", selected.Select(playlist => "· " + playlist.Name));

                var answer = MessageBox.Show(
                    this,
                    what + "\n\n（只删这些歌单文件，里面的歌曲、视频一个都不会动。"
                    + "删完会放进歌单回收站，关掉程序之后也还能恢复。）",
                    "删除歌单",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (answer != DialogResult.Yes) return 0;
            }

            // 一次删除只保留一批撤销快照：再次删除会替换上一批（一级）。
            var currentWasDeleted = selected.Any(playlist => IsCurrent(playlist.Name));
            var deletedCurrentName = currentWasDeleted ? _result.CurrentName : null;

            var deleted = new List<DeletedPlaylist>();
            var deletedNames = new List<string>();
            var failures = new List<string>();

            foreach (var playlist in selected)
            {
                if (PlaylistLibrary.DeleteCaptured(playlist.Name, out var snapshot, out var error))
                {
                    deleted.Add(snapshot!);
                    deletedNames.Add(playlist.Name);
                }
                else
                {
                    failures.Add($"「{playlist.Name}」：{error}");
                }
            }

            if (deleted.Count == 0)
            {
                MessageBox.Show(this, string.Join("\n", failures), "删除歌单失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);

                return 0;
            }

            // 删掉的正好是"当前歌单"时，主窗体的关联要跟着断开；撤销时再试着接回来。
            if (currentWasDeleted) _result.CurrentName = null;

            _result.Deleted.Clear();
            _result.Deleted.AddRange(deleted);
            _result.DeletedCurrentName = deletedCurrentName;

            _result.Changed = true;
            Reload();

            _note = deletedNames.Count == 1
                ? $"已删除歌单「{deletedNames[0]}」；可点「撤销删除」恢复，也已放进歌单回收站。"
                : $"已删除 {deletedNames.Count} 个歌单：{string.Join("、", deletedNames)}；"
                  + "可点「撤销删除」恢复，也已放进歌单回收站。";

            if (failures.Count > 0)
            {
                _note += $" 另有 {failures.Count} 个没删掉：{string.Join("；", failures)}";

                MessageBox.Show(this, string.Join("\n", failures), "部分歌单没删掉",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            UpdateUndoDeleteButton();
            UpdateDetail();
            return deletedNames.Count;
        }

        /// <summary>
        /// 撤销本次窗口里最近一次删除（1.34.0）。<b>不弹确认框</b>：撤销本身就是安全方向，
        /// 而且这个入口就是紧跟在删除后面的按钮 / 主菜单项。
        /// <para>
        /// 部分失败时只移走真正恢复成功的那几份，失败项留在快照里可以再试；
        /// 当前歌单被删掉时，若主窗体现在仍没有关联，就把它接回来。
        /// </para>
        /// </summary>
        internal int UndoDelete(bool interactive)
        {
            if (_result.Deleted.Count == 0)
            {
                _note = "没有可撤销的删除。";
                UpdateDetail();
                return 0;
            }

            var pending = _result.Deleted.ToList();
            var restored = new List<string>();
            var failures = new List<string>();

            foreach (var deleted in pending)
            {
                if (PlaylistLibrary.Restore(deleted, out var restoredName, out var error))
                    restored.Add(restoredName);
                else
                    failures.Add($"「{deleted.Name}」：{error}");
            }

            if (restored.Count == 0)
            {
                _note = "撤销删除失败：" + string.Join("；", failures);
                UpdateDetail();

                if (interactive)
                {
                    MessageBox.Show(this, string.Join("\n", failures), "撤销删除失败",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }

                return 0;
            }

            _result.Changed = true;

            if (!string.IsNullOrEmpty(_result.DeletedCurrentName) &&
                string.IsNullOrEmpty(_result.CurrentName) &&
                restored.Any(name => string.Equals(name, _result.DeletedCurrentName,
                    StringComparison.CurrentCultureIgnoreCase)))
            {
                _result.CurrentName = _result.DeletedCurrentName;
            }

            _result.Deleted.RemoveAll(deleted => restored.Any(name =>
                string.Equals(name, deleted.Name, StringComparison.CurrentCultureIgnoreCase)));

            if (_result.Deleted.Count == 0) _result.DeletedCurrentName = null;

            Reload(restored[0]);
            SelectPlaylistRows(restored);

            _note = restored.Count == 1
                ? $"已撤销删除：恢复「{restored[0]}」。"
                : $"已撤销删除：恢复 {restored.Count} 个歌单（{string.Join("、", restored)}）。";

            if (failures.Count > 0)
            {
                _note += $" 另有 {failures.Count} 个没能恢复：{string.Join("；", failures)}";

                if (interactive)
                {
                    MessageBox.Show(this, string.Join("\n", failures), "部分歌单没能恢复",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }

            UpdateUndoDeleteButton();
            UpdateDetail();
            return restored.Count;
        }

        internal int UndoDeleteForTest() => UndoDelete(interactive: false);

        private void OpenFolder()
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    "explorer.exe", $"\"{PlaylistLibrary.EnsureDirectory()}\"")
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "打开歌单文件夹失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}

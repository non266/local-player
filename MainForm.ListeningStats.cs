using System;
using System.IO;
using System.Windows.Forms;
using 播放器.Core;
using 播放器.Ui;

namespace 播放器
{
    /// <summary>
    /// 播放统计的接线：每拍采样、会话边界、启动警告和「文件 → 聆听统计与历史…」窗口。
    /// 统计与续播用的 history.json 是两套数据，清空统计不碰续播、书签或按文件调整。
    /// </summary>
    public partial class MainForm
    {
        private readonly ListeningStatsService _listeningStats = new ListeningStatsService();
        private ToolStripMenuItem? _menuListeningStats;
        private ListeningStatsDialog? _listeningStatsDialog;

        internal ListeningStatsService ListeningStats => _listeningStats;

        internal ToolStripMenuItem? MenuListeningStatsForTest => _menuListeningStats;

        internal ListeningStatsDialog? ListeningStatsDialogForTest => _listeningStatsDialog;

        private void ConfigureListeningStatsMenu()
        {
            _menuListeningStats = new ToolStripMenuItem("聆听统计与历史…");
            _menuListeningStats.Click += (s, e) => OpenListeningStats();

            var index = menuFile.DropDownItems.IndexOf(menuFileRecent);
            if (index < 0) menuFile.DropDownItems.Add(_menuListeningStats);
            else menuFile.DropDownItems.Insert(index + 1, _menuListeningStats);
        }

        internal void OpenListeningStats()
        {
            if (_listeningStatsDialog != null && !_listeningStatsDialog.IsDisposed)
            {
                _listeningStatsDialog.Activate();
                return;
            }

            var dialog = new ListeningStatsDialog(_listeningStats, _palette);
            _listeningStatsDialog = dialog;
            dialog.FormClosed += (s, e) =>
            {
                if (ReferenceEquals(_listeningStatsDialog, dialog))
                    _listeningStatsDialog = null;
            };
            dialog.Show(this);
        }

        /// <summary>200ms 界面节拍和引擎状态变化时都调：正在播放才累计。</summary>
        private void RecordListeningSample()
        {
            var path = _engine.HasMedia ? _engine.CurrentPath : null;

            _listeningStats.Sample(
                path,
                CurrentStatsTitle(path),
                CurrentStatsArtist(),
                _engine.IsPlaying,
                _engine.HasMedia ? _engine.Length : 0);
        }

        private string? CurrentStatsTitle(string? path)
        {
            var item = _playlist.Current;
            var tagged = _track.Tags.Title;

            if (!string.IsNullOrWhiteSpace(tagged)) return tagged;
            if (item != null && string.Equals(item.FilePath, path, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(item.Title))
                return item.Title;
            if (item != null && string.Equals(item.FilePath, path, StringComparison.OrdinalIgnoreCase))
                return item.DisplayName;

            return string.IsNullOrWhiteSpace(path) ? null : Path.GetFileNameWithoutExtension(path);
        }

        private string? CurrentStatsArtist()
        {
            if (!string.IsNullOrWhiteSpace(_track.Tags.Artist)) return _track.Tags.Artist;

            var item = _playlist.Current;
            return item == null ? null : item.Artist;
        }

        private void FlushListeningStats() => _listeningStats.Flush();
    }
}

using System;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器
{
    public partial class MainForm
    {
        // =====================================================================
        // 询问器
        // =====================================================================

        private IPlaylistClosePrompter ClosePrompter =>
            _closePrompter ??= new MessageBoxClosePrompter(this);

        private ISessionRecoveryPrompter RecoveryPrompter =>
            _recoveryPrompter ??= new MessageBoxRecoveryPrompter(this);

        private sealed class MessageBoxClosePrompter : IPlaylistClosePrompter
        {
            private readonly MainForm _form;

            public MessageBoxClosePrompter(MainForm form) => _form = form;

            public PlaylistCloseAnswer Ask(string playlistName, int itemCount)
            {
                var answer = MessageBox.Show(
                    _form,
                    $"歌单「{playlistName}」有 {itemCount} 项未保存的改动。\n\n"
                    + "是：保存并退出\n"
                    + "否：不保存到歌单，直接退出（本次列表仍会写入“上次退出时的列表”，下次可手动载入）\n"
                    + "取消：不退出，继续使用",
                    "当前歌单有未保存的改动",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button3);

                return answer switch
                {
                    DialogResult.Yes => PlaylistCloseAnswer.Save,
                    DialogResult.No => PlaylistCloseAnswer.Discard,
                    _ => PlaylistCloseAnswer.Cancel
                };
            }
        }

        private sealed class MessageBoxRecoveryPrompter : ISessionRecoveryPrompter
        {
            private readonly MainForm _form;

            public MessageBoxRecoveryPrompter(MainForm form) => _form = form;

            public SessionRecoveryAnswer Ask(SessionSnapshot snapshot, bool currentHasItems)
            {
                var what = string.IsNullOrWhiteSpace(snapshot.PlaylistName)
                    ? "未命名列表"
                    : $"歌单「{snapshot.PlaylistName}」";

                var current = currentHasItems
                    ? "恢复会用草稿替换当前列表；选「否」保留当前列表。"
                    : "当前列表为空。";

                var answer = MessageBox.Show(
                    _form,
                    $"上次没有正常退出。\n"
                    + $"检测到一份 {snapshot.Paths.Count} 项的播放列表（{what}，"
                    + $"{snapshot.SavedAtUtc.ToLocalTime():HH:mm:ss}）。\n\n"
                    + current + "\n\n"
                    + "是：恢复草稿\n"
                    + "否：丢弃草稿",
                    "恢复上次未保存的播放列表",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2);

                return answer == DialogResult.Yes
                    ? SessionRecoveryAnswer.Restore
                    : SessionRecoveryAnswer.Discard;
            }
        }

        // =====================================================================
        // 清理
        // =====================================================================

        private void TryDeleteDraftQuietly()
        {
            if (_snapshots == null) return;

            if (!_snapshots.TryDeleteDraft(out var error))
                AppLog.Warn("删除会话草稿失败：" + error);
        }

        // =====================================================================
        // 测试钩子
        // =====================================================================

        internal SessionSnapshot? LastSessionSnapshotForTest => _lastSessionSnapshot;

        internal bool SessionFinalizedForTest => _sessionFinalized;

        internal void SetClosePrompterForTest(IPlaylistClosePrompter? prompter) => _closePrompter = prompter;

        internal void SetRecoveryPrompterForTest(ISessionRecoveryPrompter? prompter) => _recoveryPrompter = prompter;

        internal void LoadLastSessionForTest() => LoadLastSessionSnapshot();

        internal void FlushSessionDraftForTest() => FlushSessionDraftForClose(finalized: false);

        internal void DeleteSessionSnapshotsForTest()
        {
            TryDeleteDraftQuietly();

            if (_snapshots != null && !_snapshots.TryDeleteLast(out var error))
                AppLog.Warn("删除上次会话快照失败：" + error);

            _lastSessionSnapshot = null;
        }
    }
}
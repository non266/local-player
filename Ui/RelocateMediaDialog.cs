using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using 播放器.Core;

namespace 播放器.Ui
{
    /// <summary>
    /// 丢失媒体重新定位窗口（1.44.0）。
    /// <para>
    /// 只负责挑文件夹、找唯一同名文件、让人确认；不改播放列表、不移动文件。真正换路径由
    /// 主窗体在窗口关闭后统一核对并作为一次可撤销编辑提交。
    /// </para>
    /// </summary>
    internal sealed class RelocateMediaDialog : Form
    {
        private const int DesignWidth = 860;
        private const int DesignHeight = 560;

        private readonly IReadOnlyList<PlaylistItem> _items;
        private readonly Func<string, bool>? _exists;
        private readonly Func<string, CancellationToken, Action<int>?, RelocationFolderScan> _scanner;
        private readonly Func<string?> _folderPicker;
        private readonly Label _summary = new Label();
        private readonly Label _status = new Label();
        private readonly ListView _list = new ListView();
        private readonly Button _search = new Button();
        private readonly Button _apply = new Button();
        private readonly Button _close = new Button();

        private MissingMediaScan? _missing;
        private IReadOnlyList<RelocationCandidate> _candidates = Array.Empty<RelocationCandidate>();
        private List<RelocationCandidate>? _selected;
        private Task? _missingTask;
        private CancellationTokenSource? _missingCts;
        private CancellationTokenSource? _scanCts;
        private bool _scanning;
        private bool _updating;
        private bool _layingOut;
        private int _scanGeneration;
        private Color _disabledForeColor = SystemColors.GrayText;

        internal RelocateMediaDialog(
            IReadOnlyList<PlaylistItem> items,
            Func<string, bool>? exists = null,
            Func<string, CancellationToken, Action<int>?, RelocationFolderScan>? scanner = null,
            Func<string?>? folderPicker = null)
        {
            _items = (items ?? Array.Empty<PlaylistItem>()).ToList();
            _exists = exists;
            _scanner = scanner ?? ((folder, token, progress) =>
                PlaylistRelocation.ScanFolder(folder, token, progress));
            _folderPicker = folderPicker ?? PickFolder;

            Text = "重新定位丢失的媒体";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            MinimumSize = new Size(720, 420);
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _summary.AutoSize = true;
            _summary.Text = "正在检查本地媒体…";
            _status.AutoSize = true;
            _status.Text = "只检查本地的媒体文件；网络位置、网络流和光盘不参与。";

            _list.View = View.Details;
            _list.CheckBoxes = true;
            _list.FullRowSelect = true;
            _list.MultiSelect = false;
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _list.HideSelection = false;
            _list.ShowItemToolTips = true;
            _list.Columns.Add("文件", 170);
            _list.Columns.Add("原位置", 310);
            _list.Columns.Add("找到的位置", 330);
            _list.ItemCheck += OnItemCheck;
            _list.ItemChecked += (s, e) =>
            {
                if (!_updating) UpdateSelection();
            };

            _search.Text = "选择文件夹并查找…";
            _search.Enabled = false;
            _search.Click += (s, e) =>
            {
                if (_scanning)
                {
                    _search.Enabled = false;
                    SetStatus("正在取消查找…");
                    _scanCts?.Cancel();
                    return;
                }

                if (_missing is not { Items.Count: > 0 }) return;

                string? folder;

                try
                {
                    folder = _folderPicker();
                }
                catch (Exception ex)
                {
                    SetStatus("选择文件夹失败：" + ex.Message);
                    return;
                }

                if (string.IsNullOrWhiteSpace(folder)) return;

                _ = ScanFolderAsync(folder);
            };

            _apply.Text = "应用";
            _apply.Enabled = false;
            _apply.Click += (s, e) => AcceptSelection();

            _close.Text = "关闭";
            _close.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                _summary, _status, _list, _search, _apply, _close
            });

            AcceptButton = _apply;
            CancelButton = _close;

            ApplyDpiLayout();
        }

        /// <summary>打开窗口；返回用户勾选的重新定位项，取消返回 <c>null</c>。</summary>
        internal static IReadOnlyList<RelocationCandidate>? Show(
            IWin32Window owner, ThemePalette palette, IReadOnlyList<PlaylistItem> items)
        {
            using var dialog = new RelocateMediaDialog(items);

            dialog.ApplyPalette(palette);
            dialog.ShowDialog(owner);

            return dialog._selected;
        }

        internal string SummaryForTest => _summary.Text;

        internal string StatusForTest => _status.Text;

        internal bool ApplyEnabledForTest => _apply.Enabled;

        internal int CheckedCountForTest => _list.CheckedItems.Count;

        internal bool ScanBusyForTest => _scanning;

        internal bool MissingLoadedForTest => _missing != null;

        internal int ListCountForTest => _list.Items.Count;

        internal ListView ListForTest => _list;

        internal Button SearchButtonForTest => _search;

        internal Button ApplyButtonForTest => _apply;

        internal IReadOnlyList<RelocationCandidate>? SelectedForTest => _selected;

        internal Task LoadMissingForTestAsync() =>
            _missingTask ??= LoadMissingAsync();

        internal Task ScanFolderForTestAsync(string folder) => ScanFolderAsync(folder);

        internal bool ApplyForTest() => CollectSelection();

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _ = LoadMissingForTestAsync();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try
            {
                _missingCts?.Cancel();
                _scanCts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // 已经收尾
            }

            base.OnFormClosing(e);
        }

        /// <summary>
        /// 把界面动作送回窗口线程。后台线程不能直接碰控件；测试里没有真正的消息循环，
        /// 也必须靠窗口句柄的 BeginInvoke，而不能假设 SynchronizationContext 一直存在。
        /// </summary>
        private bool OnUi(Action action)
        {
            if (IsDisposed) return false;

            try
            {
                if (InvokeRequired)
                {
                    if (!IsHandleCreated) return false;
                    BeginInvoke(action);
                    return true;
                }

                action();
                return true;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private Task LoadMissingAsync()
        {
            _missingCts = new CancellationTokenSource();
            var token = _missingCts.Token;
            var completion = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            _search.Enabled = false;
            _apply.Enabled = false;

            Task.Run(() =>
            {
                try
                {
                    var scan = PlaylistRelocation.FindMissing(_items, _exists, token);

                    if (!OnUi(() =>
                        {
                            if (!IsDisposed && !token.IsCancellationRequested)
                            {
                                _missing = scan;
                                ShowMissing(scan);
                            }

                            FinishMissingLoad();
                            completion.TrySetResult(true);
                        }))
                    {
                        completion.TrySetResult(false);
                    }
                }
                catch (Exception ex)
                {
                    if (!OnUi(() =>
                        {
                            if (!IsDisposed) SetStatus("检查本地媒体失败：" + ex.Message);
                            FinishMissingLoad();
                            completion.TrySetResult(true);
                        }))
                    {
                        completion.TrySetResult(false);
                    }
                }
            });

            return completion.Task;
        }

        private void FinishMissingLoad()
        {
            if (IsDisposed) return;

            _search.Enabled = _missing is { Items.Count: > 0 } && !_scanning;
            UpdateSelection();
        }

        private void ShowMissing(MissingMediaScan scan)
        {
            var parts = new List<string>();

            if (scan.Cancelled)
            {
                _summary.Text = "检查已取消";
                SetStatus("没有要重新定位的项目。");
                _missing = null;
                ClearList();
                _search.Enabled = false;
                return;
            }

            if (scan.Items.Count == 0)
            {
                _summary.Text = "没有丢失的本地媒体";
                parts.Add("未检查 " + scan.SkippedNonLocal + " 项网络位置 / 流 / 光盘");
                SetStatus(string.Join("；", parts));
                ClearList();
                _search.Enabled = false;
                UpdateSelection();
                return;
            }

            _summary.Text = "本地丢失 " + scan.Items.Count + " 项";

            if (scan.SkippedNonLocal > 0)
                _summary.Text += "；另有 " + scan.SkippedNonLocal + " 项网络位置 / 流 / 光盘不检查";

            SetStatus("选择一个本地文件夹，按完整文件名查找唯一匹配。");
            FillPendingRows("尚未查找");
            _search.Enabled = true;
            UpdateSelection();
        }

        private Task ScanFolderAsync(string folder)
        {
            var completion = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            if (_missing is not { Items.Count: > 0 })
            {
                completion.SetResult(false);
                return completion.Task;
            }

            _scanCts?.Cancel();

            var cts = new CancellationTokenSource();
            _scanCts = cts;
            var generation = ++_scanGeneration;

            _scanning = true;
            _candidates = Array.Empty<RelocationCandidate>();
            _selected = null;
            _apply.Enabled = false;
            _search.Enabled = true;
            _search.Text = "取消查找";
            SetStatus("正在查找同名文件…");
            FillPendingRows("正在查找…");

            Task.Run(() =>
            {
                RelocationFolderScan result;

                try
                {
                    result = _scanner(folder, cts.Token, count =>
                    {
                        if (count % 500 != 0) return;

                        OnUi(() =>
                        {
                            if (_scanning && generation == _scanGeneration)
                            {
                                SetStatus(
                                    "正在查找同名文件… 已看 " + count + " 个媒体文件",
                                    relayout: false);
                            }
                        });
                    });
                }
                catch (OperationCanceledException)
                {
                    if (!OnUi(() => CompleteScan(
                            new RelocationFolderScan(
                                Array.Empty<string>(), truncated: false, cancelled: true, error: null),
                            generation, cts, completion)))
                    {
                        completion.TrySetResult(false);
                    }

                    return;
                }
                catch (Exception ex)
                {
                    if (!OnUi(() => CompleteScanError(ex, generation, cts, completion)))
                        completion.TrySetResult(false);

                    return;
                }

                if (!OnUi(() => CompleteScan(result, generation, cts, completion)))
                    completion.TrySetResult(false);
            });

            return completion.Task;
        }

        private void CompleteScan(
            RelocationFolderScan result,
            int generation,
            CancellationTokenSource cts,
            TaskCompletionSource<bool> completion)
        {
            if (IsDisposed || generation != _scanGeneration)
            {
                if (ReferenceEquals(_scanCts, cts)) _scanCts = null;
                cts.Dispose();
                completion.TrySetResult(false);
                return;
            }

            try
            {
                if (!string.IsNullOrEmpty(result.Error))
                {
                    _candidates = Array.Empty<RelocationCandidate>();
                    FillPendingRows(result.Error);
                    SetStatus(result.Error);
                }
                else if (result.Cancelled)
                {
                    _candidates = Array.Empty<RelocationCandidate>();
                    FillPendingRows("已取消");
                    SetStatus("已取消查找，没有应用任何改动。");
                }
                else if (result.Truncated)
                {
                    _candidates = Array.Empty<RelocationCandidate>();
                    FillPendingRows("扫描不完整");
                    SetStatus("搜索结果不完整（超过 32 层或 20 万个文件）；请换更窄的文件夹重试。没有应用任何改动。");
                }
                else
                {
                    _candidates = PlaylistRelocation.Match(_missing!.Items, result.Files);
                    FillCandidates(_candidates);

                    var unique = _candidates.Count(c => c.Kind == RelocationMatchKind.Unique);
                    var ambiguous = _candidates.Count(c => c.Kind == RelocationMatchKind.Ambiguous);
                    var notFound = _candidates.Count(c => c.Kind == RelocationMatchKind.NotFound);

                    SetStatus("查找完成：唯一匹配 " + unique + " 项，同名多份 " + ambiguous
                              + " 项，未找到 " + notFound + " 项。勾选要应用的项目后点「应用」。");
                }
            }
            finally
            {
                FinishScan(generation, cts);
                completion.TrySetResult(true);
            }
        }

        private void CompleteScanError(
            Exception ex,
            int generation,
            CancellationTokenSource cts,
            TaskCompletionSource<bool> completion)
        {
            if (IsDisposed || generation != _scanGeneration)
            {
                if (ReferenceEquals(_scanCts, cts)) _scanCts = null;
                cts.Dispose();
                completion.TrySetResult(false);
                return;
            }

            try
            {
                _candidates = Array.Empty<RelocationCandidate>();
                FillPendingRows("查找失败");
                SetStatus("查找同名文件失败：" + ex.Message);
            }
            finally
            {
                FinishScan(generation, cts);
                completion.TrySetResult(true);
            }
        }

        private void FinishScan(int generation, CancellationTokenSource cts)
        {
            if (!IsDisposed && generation == _scanGeneration)
            {
                _scanning = false;
                _search.Text = "选择文件夹并查找…";
                _search.Enabled = _missing is { Items.Count: > 0 };
                UpdateSelection();
            }

            if (ReferenceEquals(_scanCts, cts)) _scanCts = null;
            cts.Dispose();
        }

        private void ClearList()
        {
            _updating = true;

            try
            {
                _list.BeginUpdate();
                _list.Items.Clear();
                _candidates = Array.Empty<RelocationCandidate>();
            }
            finally
            {
                _list.EndUpdate();
                _updating = false;
            }
        }

        private void SetStatus(string text, bool relayout = true)
        {
            if (string.Equals(_status.Text, text, StringComparison.Ordinal)) return;

            _status.Text = text;

            if (relayout) ApplyDpiLayout();
        }

        private void FillPendingRows(string state)
        {
            _updating = true;

            try
            {
                _list.BeginUpdate();
                _list.Items.Clear();

                if (_missing != null)
                {
                    foreach (var item in _missing.Items)
                    {
                        var row = new ListViewItem(item.FileName)
                        {
                            Tag = null,
                            ToolTipText = item.OldPath + Environment.NewLine
                                           + "尚未找到可替换的文件",
                            Checked = false
                        };

                        row.SubItems.Add(item.OldPath);
                        row.SubItems.Add(state);
                        _list.Items.Add(row);
                    }
                }
            }
            finally
            {
                _list.EndUpdate();
                _updating = false;
            }

            UpdateSelection();
        }

        private void FillCandidates(IReadOnlyList<RelocationCandidate> candidates)
        {
            _updating = true;

            try
            {
                _list.BeginUpdate();
                _list.Items.Clear();

                foreach (var candidate in candidates)
                {
                    var oldPath = candidate.Missing.OldPath;
                    var state = candidate.Kind switch
                    {
                        RelocationMatchKind.Unique => candidate.NewPath ?? "找到",
                        RelocationMatchKind.Ambiguous => "同名 " + candidate.MatchCount + " 份，未自动选",
                        _ => "未找到"
                    };

                    var row = new ListViewItem(candidate.Missing.FileName)
                    {
                        Tag = candidate,
                        Checked = candidate.CanApply,
                        ToolTipText = oldPath + (candidate.CanApply
                            ? Environment.NewLine + "找到：" + candidate.NewPath
                            : Environment.NewLine + "这条不会应用"),
                        ForeColor = candidate.CanApply ? _list.ForeColor : _disabledForeColor
                    };

                    row.SubItems.Add(oldPath);
                    row.SubItems.Add(state);
                    _list.Items.Add(row);
                }
            }
            finally
            {
                _list.EndUpdate();
                _updating = false;
            }

            UpdateSelection();
        }

        private void OnItemCheck(object? sender, ItemCheckEventArgs e)
        {
            if (_updating) return;

            if (e.Index < 0 ||
                _list.Items[e.Index].Tag is not RelocationCandidate candidate ||
                !candidate.CanApply ||
                _scanning)
            {
                // 同名多份 / 未找到的行不能被勾上，也不能在扫描进行中预先勾选。
                e.NewValue = e.CurrentValue;
            }
        }

        private void UpdateSelection()
        {
            // 不读 CheckedItems：批量勾选（BeginUpdate 内）之后原生 CheckedItems 的更新
            // 可能比这里晚一拍，按条目自己的 Checked 算才不会让「应用」一直灰着。
            var count = _list.Items
                .Cast<ListViewItem>()
                .Count(item => item.Checked &&
                               item.Tag is RelocationCandidate { CanApply: true });

            _apply.Enabled = !_scanning && count > 0;
            _apply.Text = count > 0 ? "应用（" + count + " 项）" : "应用";
        }

        private bool CollectSelection()
        {
            if (_scanning) return false;

            var selected = _list.Items
                .Cast<ListViewItem>()
                .Where(item => item.Checked)
                .Select(item => item.Tag)
                .OfType<RelocationCandidate>()
                .Where(candidate => candidate.CanApply)
                .ToList();

            if (selected.Count == 0) return false;

            _selected = selected;
            return true;
        }

        private void AcceptSelection()
        {
            if (!CollectSelection()) return;

            DialogResult = DialogResult.OK;
            Close();
        }

        private string? PickFolder()
        {
            using var dialog = new FolderBrowserDialog
            {
                Description = "选择原来放这些媒体文件的文件夹（含子文件夹）",
                ShowNewFolderButton = false
            };

            return dialog.ShowDialog(this) == DialogResult.OK ? dialog.SelectedPath : null;
        }

        private void ApplyPalette(ThemePalette palette)
        {
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _summary.ForeColor = palette.HintFore;
            _status.ForeColor = palette.HintFore;
            _list.BackColor = palette.ListBack;
            _list.ForeColor = palette.ListFore;
            _disabledForeColor = palette.HintFore;

            foreach (var button in new[] { _search, _apply, _close })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.MenuBack;
                button.ForeColor = palette.MenuFore;
                button.FlatAppearance.BorderColor = palette.MenuBorder;
            }

            _apply.BackColor = palette.Accent;
            _apply.ForeColor = palette.MenuFore;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyDpiLayout();
        }

        protected override void OnDpiChangedAfterParent(EventArgs e)
        {
            base.OnDpiChangedAfterParent(e);
            ApplyDpiLayout();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);

            if (_layingOut || !IsHandleCreated || _list.Columns.Count < 3 ||
                WindowState == FormWindowState.Minimized)
            {
                return;
            }

            ApplyDpiLayout();
        }

        private float DpiScale => DeviceDpi / 96f;

        private int Scaled(int value) => (int)Math.Round(value * DpiScale);

        private void ApplyDpiLayout()
        {
            if (_layingOut) return;

            _layingOut = true;

            try
            {
                var padding = Scaled(14);
                var gap = Scaled(10);
                var searchWidth = Math.Max(
                    Scaled(170), TextRenderer.MeasureText("选择文件夹并查找…", Font).Width + Scaled(26));
                var applyWidth = Math.Max(
                    Scaled(150), TextRenderer.MeasureText("应用（9999 项）", Font).Width + Scaled(26));
                var closeWidth = Math.Max(
                    Scaled(88), TextRenderer.MeasureText("关闭", Font).Width + Scaled(26));
                var buttonHeight = Math.Max(
                    Scaled(30), TextRenderer.MeasureText("选择文件夹并查找…", Font).Height + Scaled(12));
                var requiredWidth = padding * 2 + searchWidth + gap + applyWidth + gap + closeWidth;

                var width = Math.Max(ClientSize.Width, Math.Max(Scaled(DesignWidth), requiredWidth));
                var height = Math.Max(ClientSize.Height, Scaled(DesignHeight));
                var contentWidth = width - padding * 2;

                _summary.Location = new Point(padding, padding);
                _summary.MaximumSize = new Size(contentWidth, 0);
                _status.Location = new Point(padding, _summary.Bottom + Scaled(4));
                _status.MaximumSize = new Size(contentWidth, 0);

                var buttonTop = height - padding - buttonHeight;
                var listTop = _status.Bottom + Scaled(8);
                var listBottom = buttonTop - gap;

                _list.Bounds = new Rectangle(
                    padding,
                    listTop,
                    contentWidth,
                    Math.Max(Scaled(110), listBottom - listTop));

                var right = width - padding;

                _close.Bounds = new Rectangle(
                    right - closeWidth, buttonTop, closeWidth, buttonHeight);
                _apply.Bounds = new Rectangle(
                    _close.Left - gap - applyWidth, buttonTop, applyWidth, buttonHeight);
                _search.Bounds = new Rectangle(
                    padding, buttonTop, searchWidth, buttonHeight);

                _list.Columns[0].Width = Scaled(160);
                _list.Columns[1].Width = Scaled(290);
                _list.Columns[2].Width = Math.Max(
                    Scaled(190), contentWidth - Scaled(160) - Scaled(290));

                var target = new Size(width, height);

                if (ClientSize != target) ClientSize = target;
            }
            finally
            {
                _layingOut = false;
            }
        }
    }
}

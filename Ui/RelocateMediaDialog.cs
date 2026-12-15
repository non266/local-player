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
    /// 丢失媒体重新定位窗口（1.44.0；1.45.0 支持多个搜索文件夹与同名候选人工选择）。
    /// <para>
    /// 只负责累计搜索文件夹、找同名文件、让人确认（唯一默认选，同名多份必须手选）；
    /// 不改播放列表、不移动文件。真正换路径由主窗体在窗口关闭后统一核对并作为一次
    /// 可撤销编辑提交。
    /// </para>
    /// </summary>
    internal sealed class RelocateMediaDialog : Form
    {
        private const int DesignWidth = 860;
        private const int DesignHeight = 560;

        private readonly IReadOnlyList<PlaylistItem> _items;
        private readonly Func<string, bool>? _exists;
        private readonly Func<string, int, CancellationToken, Action<int>?, RelocationFolderScan> _scanner;
        private readonly Func<string?> _folderPicker;
        private readonly Func<string, IReadOnlyList<string>, string?>? _candidateChooser;
        private readonly RelocationScope _scope = new RelocationScope();
        private readonly Dictionary<int, string> _manualChoices = new Dictionary<int, string>();
        private readonly Label _summary = new Label();
        private readonly Label _scopeLabel = new Label();
        private readonly Label _status = new Label();
        private readonly ListView _list = new ListView();
        private readonly Button _search = new Button();
        private readonly Button _clear = new Button();
        private readonly Button _choose = new Button();
        private readonly Button _apply = new Button();
        private readonly Button _close = new Button();
        private readonly ToolTip _toolTip = new ToolTip();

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
        private ThemePalette? _palette;

        internal RelocateMediaDialog(
            IReadOnlyList<PlaylistItem> items,
            Func<string, bool>? exists = null,
            Func<string, int, CancellationToken, Action<int>?, RelocationFolderScan>? scanner = null,
            Func<string?>? folderPicker = null,
            Func<string, IReadOnlyList<string>, string?>? candidateChooser = null)
        {
            _items = (items ?? Array.Empty<PlaylistItem>()).ToList();
            _exists = exists;
            _scanner = scanner ?? ((folder, remainingFiles, token, progress) =>
                PlaylistRelocation.ScanRoot(folder, remainingFiles, token, progress));
            _folderPicker = folderPicker ?? PickFolder;
            _candidateChooser = candidateChooser;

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

            _scopeLabel.AutoSize = false;
            _scopeLabel.AutoEllipsis = true;
            _scopeLabel.TextAlign = ContentAlignment.MiddleLeft;
            _scopeLabel.Text = "搜索范围：尚未添加文件夹";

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
            _list.SelectedIndexChanged += (s, e) => UpdateSelection();

            _search.Text = "添加文件夹并查找…";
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

            _clear.Text = "清除范围";
            _clear.Enabled = false;
            _clear.Click += (s, e) => ClearScope();

            _choose.Text = "选择找到的文件…";
            _choose.Enabled = false;
            _choose.Click += (s, e) => ChooseForSelectedRow();

            _apply.Text = "应用";
            _apply.Enabled = false;
            _apply.Click += (s, e) => AcceptSelection();

            _close.Text = "关闭";
            _close.DialogResult = DialogResult.Cancel;

            Controls.AddRange(new Control[]
            {
                _summary, _scopeLabel, _status, _list, _search, _clear, _choose, _apply, _close
            });

            AcceptButton = _apply;
            CancelButton = _close;

            RefreshScopeLabel();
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

        internal Button ClearButtonForTest => _clear;

        internal Button ChooseButtonForTest => _choose;

        internal Button ApplyButtonForTest => _apply;

        internal IReadOnlyList<RelocationCandidate>? SelectedForTest => _selected;

        internal IReadOnlyList<string> ScopeRootsForTest => _scope.Roots;

        internal int ScopeFileCountForTest => _scope.FileCount;

        internal string ScopeLabelForTest => _scopeLabel.Text;

        internal Task LoadMissingForTestAsync() =>
            _missingTask ??= LoadMissingAsync();

        internal Task ScanFolderForTestAsync(string folder) => ScanFolderAsync(folder);

        internal bool ApplyForTest() => CollectSelection();

        internal void SelectRowForTest(int index)
        {
            if (index < 0 || index >= _list.Items.Count) return;

            _list.SelectedItems.Clear();
            _list.Items[index].Selected = true;
            _list.Items[index].Focused = true;
            _list.Focus();
            UpdateSelection();
        }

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
            RefreshScopeLabel();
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

            SetStatus("添加本地文件夹，按完整文件名查找；同名多份可以手动选择。");
            FillPendingRows("尚未查找");
            _search.Enabled = true;
            UpdateSelection();
        }

        private Task ScanFolderAsync(string folder)
        {
            var completion = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            if (_scanning || _missing is not { Items.Count: > 0 })
            {
                completion.SetResult(false);
                return completion.Task;
            }

            _scanCts?.Cancel();

            var cts = new CancellationTokenSource();
            _scanCts = cts;
            var generation = ++_scanGeneration;

            _scanning = true;
            _selected = null;
            _apply.Enabled = false;
            _choose.Enabled = false;
            _clear.Enabled = false;
            _search.Enabled = true;
            _search.Text = "取消查找";
            UpdateSelection();
            SetStatus("正在查找同名文件…");

            var missingItems = _missing.Items;
            var scope = _scope;

            Task.Run(() =>
            {
                var check = scope.CheckAdd(folder);

                if (!check.IsAccepted || check.Root == null)
                {
                    if (!OnUi(() => CompleteScopeRejected(check, generation, cts, completion)))
                    {
                        completion.TrySetResult(false);
                    }

                    return;
                }

                RelocationFolderScan result;

                try
                {
                    result = _scanner(check.Root, check.RemainingFiles, cts.Token, count =>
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
                    if (!OnUi(() => CompleteScopeStopped(
                            "已取消查找，搜索范围和已有结果未变。",
                            generation, cts, completion)))
                    {
                        completion.TrySetResult(false);
                    }

                    return;
                }
                catch (Exception ex)
                {
                    if (!OnUi(() => CompleteScopeStopped(
                            "新文件夹未加入，查找同名文件失败：" + ex.Message,
                            generation, cts, completion)))
                        completion.TrySetResult(false);

                    return;
                }

                if (result.Cancelled || cts.Token.IsCancellationRequested)
                {
                    if (!OnUi(() => CompleteScopeStopped(
                            "已取消查找，搜索范围和已有结果未变。",
                            generation, cts, completion)))
                        completion.TrySetResult(false);
                    return;
                }

                if (!string.IsNullOrEmpty(result.Error))
                {
                    if (!OnUi(() => CompleteScopeStopped(
                            "新文件夹未加入：" + result.Error,
                            generation, cts, completion)))
                        completion.TrySetResult(false);
                    return;
                }

                if (result.Truncated)
                {
                    if (!OnUi(() => CompleteScopeStopped(
                            "新文件夹扫描不完整（超过 32 层或剩余文件额度），未加入搜索范围；"
                            + "已有结果未变。请换更窄的文件夹重试。",
                            generation, cts, completion)))
                        completion.TrySetResult(false);
                    return;
                }

                if (result.Files.Count == 0)
                {
                    if (!OnUi(() => CompleteScopeStopped(
                            "这个文件夹里没有媒体文件，未加入搜索范围。",
                            generation, cts, completion)))
                        completion.TrySetResult(false);
                    return;
                }

                // 先在内存里构造合并后的候选，确认匹配本身不抛错，再提交范围；
                // 这样扫描之后的任何失败都不会留下"范围加了、界面没加"的半状态。
                IReadOnlyList<RelocationCandidate> found;

                try
                {
                    var combined = new List<string>(scope.Files);
                    var seen = new HashSet<string>(combined, StringComparer.OrdinalIgnoreCase);

                    foreach (var file in result.Files)
                    {
                        if (!string.IsNullOrWhiteSpace(file) && seen.Add(file))
                            combined.Add(file);
                    }

                    found = PlaylistRelocation.Match(missingItems, combined);
                }
                catch (Exception ex)
                {
                    if (!OnUi(() => CompleteScopeStopped(
                            "新文件夹未加入，查找同名文件失败：" + ex.Message,
                            generation, cts, completion)))
                        completion.TrySetResult(false);
                    return;
                }

                if (cts.Token.IsCancellationRequested)
                {
                    if (!OnUi(() => CompleteScopeStopped(
                            "已取消查找，搜索范围和已有结果未变。",
                            generation, cts, completion)))
                        completion.TrySetResult(false);
                    return;
                }

                if (!scope.TryAdd(check.Root, result.Files))
                {
                    if (!OnUi(() => CompleteScopeStopped(
                            "新文件夹未加入（搜索范围已变化或已达到文件上限）。",
                            generation, cts, completion)))
                        completion.TrySetResult(false);
                    return;
                }

                if (!OnUi(() => CompleteScopeAdded(found, generation, cts, completion)))
                    completion.TrySetResult(false);
            });

            return completion.Task;
        }

        private void CompleteScopeRejected(
            RelocationRootCheck check,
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
                SetStatus(check.Message ?? "这个文件夹不能加入搜索范围");
            }
            finally
            {
                FinishScan(generation, cts);
                completion.TrySetResult(true);
            }
        }

        private void CompleteScopeStopped(
            string message,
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
                SetStatus(message);
            }
            finally
            {
                FinishScan(generation, cts);
                completion.TrySetResult(true);
            }
        }

        private void CompleteScopeAdded(
            IReadOnlyList<RelocationCandidate> found,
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
                var newlyAmbiguous = ReplaceCandidates(found);
                var unique = _candidates.Count(c => c.Kind == RelocationMatchKind.Unique);
                var ambiguous = _candidates.Count(c => c.Kind == RelocationMatchKind.Ambiguous);
                var resolved = _candidates.Count(c =>
                    c.Kind == RelocationMatchKind.Ambiguous && c.CanApply);
                var notFound = _candidates.Count(c => c.Kind == RelocationMatchKind.NotFound);

                var message = "查找完成：搜索范围 " + _scope.Roots.Count + " 个文件夹；唯一匹配 "
                              + unique + " 项，同名多份 " + ambiguous + " 项（已选 " + resolved
                              + " 项 / 待选 " + (ambiguous - resolved) + " 项），未找到 "
                              + notFound + " 项";

                if (newlyAmbiguous > 0)
                {
                    message += "；其中 " + newlyAmbiguous + " 项由唯一变为同名多份，需要重新选择";
                }

                SetStatus(message + "。勾选要应用的项目后点「应用」。");
                RefreshScopeLabel();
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
                _search.Text = "添加文件夹并查找…";
                _search.Enabled = _missing is { Items.Count: > 0 };
                RefreshScopeLabel();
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

        /// <summary>
        /// 用新匹配替换当前候选。保留人工选择；旧的自动唯一选择只有在仍然唯一时才沿用勾选，
        /// 一旦变成同名多份就失效并等用户重新选择。返回由「唯一变同名多份」的项数。
        /// </summary>
        private int ReplaceCandidates(IReadOnlyList<RelocationCandidate> fresh)
        {
            var previous = new Dictionary<int, RowState>();

            foreach (ListViewItem row in _list.Items)
            {
                if (row.Tag is RelocationCandidate old)
                {
                    previous[old.Missing.Index] = new RowState(old.Kind, row.Checked);
                }
            }

            var desiredChecked = new Dictionary<int, bool>();
            var resolved = new List<RelocationCandidate>();
            var newlyAmbiguous = 0;

            foreach (var candidate in fresh)
            {
                var index = candidate.Missing.Index;
                var chosen = candidate;
                var isChecked = false;
                var manuallyChosen = false;

                if (candidate.Kind == RelocationMatchKind.Ambiguous &&
                    _manualChoices.TryGetValue(index, out var path))
                {
                    var with = candidate.WithChoice(path);

                    if (with != null)
                    {
                        chosen = with;
                        manuallyChosen = true;
                        isChecked = !previous.TryGetValue(index, out var oldManual) ||
                                    oldManual.Checked;
                    }
                    else
                    {
                        _manualChoices.Remove(index);
                    }
                }
                else if (candidate.Kind != RelocationMatchKind.Ambiguous)
                {
                    _manualChoices.Remove(index);
                }

                if (!manuallyChosen)
                {
                    if (candidate.Kind == RelocationMatchKind.Unique)
                    {
                        isChecked = previous.TryGetValue(index, out var oldUnique) &&
                                    oldUnique.Kind == RelocationMatchKind.Unique
                            ? oldUnique.Checked
                            : true;
                    }
                    else
                    {
                        isChecked = false;
                    }
                }

                if (candidate.Kind == RelocationMatchKind.Ambiguous &&
                    previous.TryGetValue(index, out var oldState) &&
                    oldState.Kind == RelocationMatchKind.Unique)
                {
                    newlyAmbiguous++;
                }

                resolved.Add(chosen);
                desiredChecked[index] = isChecked;
            }

            _candidates = resolved;
            _selected = null;
            FillCandidates(resolved, desiredChecked);
            return newlyAmbiguous;
        }

        private void FillCandidates(
            IReadOnlyList<RelocationCandidate> candidates,
            IReadOnlyDictionary<int, bool>? desiredChecked = null)
        {
            _updating = true;

            try
            {
                _list.BeginUpdate();
                _list.Items.Clear();

                foreach (var candidate in candidates)
                {
                    var oldPath = candidate.Missing.OldPath;
                    var canCheck = candidate.CanApply &&
                                   (desiredChecked == null ||
                                    !desiredChecked.TryGetValue(candidate.Missing.Index, out var wanted) ||
                                    wanted);

                    var row = new ListViewItem(candidate.Missing.FileName)
                    {
                        Tag = candidate,
                        Checked = canCheck,
                        ToolTipText = CandidateToolTip(candidate),
                        ForeColor = candidate.CanApply ? _list.ForeColor : _disabledForeColor
                    };

                    row.SubItems.Add(oldPath);
                    row.SubItems.Add(CandidateStateText(candidate));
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

        private static string CandidateStateText(RelocationCandidate candidate)
        {
            return candidate.Kind switch
            {
                RelocationMatchKind.Unique => candidate.NewPath ?? "找到",
                RelocationMatchKind.Ambiguous when candidate.CanApply =>
                    candidate.NewPath ?? "已选择",
                RelocationMatchKind.Ambiguous =>
                    "同名 " + candidate.MatchCount + " 份，需手动选择",
                _ => "未找到"
            };
        }

        private static string CandidateToolTip(RelocationCandidate candidate)
        {
            var oldPath = candidate.Missing.OldPath;

            if (candidate.Kind == RelocationMatchKind.NotFound)
                return oldPath + Environment.NewLine + "这条不会应用";

            if (candidate.Kind == RelocationMatchKind.Ambiguous && !candidate.CanApply)
            {
                return oldPath + Environment.NewLine
                       + "同名 " + candidate.MatchCount + " 份；先点「选择找到的文件…」选一份";
            }

            var prefix = candidate.Kind == RelocationMatchKind.Ambiguous
                ? "已从同名 " + candidate.MatchCount + " 份中人工选择："
                : "找到：";

            return oldPath + Environment.NewLine + prefix + candidate.NewPath;
        }

        private void OnItemCheck(object? sender, ItemCheckEventArgs e)
        {
            if (_updating) return;

            if (e.Index < 0) return;

            var candidate = _list.Items[e.Index].Tag as RelocationCandidate;

            if (e.NewValue == CheckState.Checked &&
                !_scanning &&
                candidate != null &&
                !candidate.CanApply)
            {
                e.NewValue = e.CurrentValue;

                SetStatus(candidate.Kind == RelocationMatchKind.Ambiguous
                    ? "这一项有 " + candidate.MatchCount
                      + " 个同名文件，请先用「选择找到的文件…」选一份"
                    : "这一项没有可应用的文件");
                return;
            }

            // 同名多份未选择 / 未找到的行不能被勾上，也不能在扫描进行中预先勾选。
            if (_scanning || candidate == null || !candidate.CanApply)
                e.NewValue = e.CurrentValue;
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

            _choose.Enabled = !_scanning &&
                              _list.SelectedItems.Count == 1 &&
                              _list.SelectedItems[0].Tag is RelocationCandidate
                              {
                                  Kind: RelocationMatchKind.Ambiguous
                              };

            _clear.Enabled = !_scanning && _scope.Roots.Count > 0;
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

        private void ChooseForSelectedRow()
        {
            if (_scanning || _list.SelectedItems.Count != 1) return;

            var row = _list.SelectedItems[0];

            if (row.Tag is not RelocationCandidate candidate ||
                candidate.Kind != RelocationMatchKind.Ambiguous)
            {
                return;
            }

            string? choice;

            try
            {
                choice = _candidateChooser != null
                    ? _candidateChooser(candidate.Missing.FileName, candidate.Matches)
                    : PickCandidate(candidate.Missing.FileName, candidate.Matches);
            }
            catch (Exception ex)
            {
                SetStatus("选择候选文件失败：" + ex.Message);
                return;
            }

            if (string.IsNullOrWhiteSpace(choice)) return;

            var resolved = candidate.WithChoice(choice);

            if (resolved == null)
            {
                SetStatus("所选文件不在这个同名候选里，没有更改选择。");
                return;
            }

            _manualChoices[candidate.Missing.Index] = resolved.NewPath!;

            var updated = _candidates.ToList();

            for (var i = 0; i < updated.Count; i++)
            {
                if (updated[i].Missing.Index == candidate.Missing.Index)
                {
                    updated[i] = resolved;
                    break;
                }
            }

            _candidates = updated;
            row.Tag = resolved;
            row.SubItems[2].Text = CandidateStateText(resolved);
            row.ToolTipText = CandidateToolTip(resolved);
            row.ForeColor = _list.ForeColor;
            row.Checked = true;
            UpdateSelection();

            SetStatus("已为「" + candidate.Missing.FileName + "」选择：" + resolved.NewPath
                      + "（同名 " + candidate.MatchCount + " 份）");
        }

        private string? PickCandidate(string fileName, IReadOnlyList<string> matches)
        {
            return RelocationChoiceDialog.Show(
                this, _palette ?? Themes.Light, fileName, matches);
        }

        private void ClearScope()
        {
            if (_scanning || _scope.Roots.Count == 0) return;

            _scope.Clear();
            _manualChoices.Clear();
            _candidates = Array.Empty<RelocationCandidate>();
            _selected = null;

            if (_missing is { Items.Count: > 0 })
                FillPendingRows("尚未查找");
            else
                ClearList();

            RefreshScopeLabel();
            UpdateSelection();
            SetStatus("已清除搜索范围；缺失项仍保留，重新添加文件夹即可再查找。");
        }

        private void RefreshScopeLabel()
        {
            if (_scope.Roots.Count == 0)
            {
                _scopeLabel.Text = "搜索范围：尚未添加文件夹";
                _toolTip.SetToolTip(_scopeLabel, "添加一个或多个互不重叠的本地文件夹");
                return;
            }

            _scopeLabel.Text = "搜索范围（" + _scope.Roots.Count + " 个文件夹）："
                               + string.Join("；", _scope.Roots);
            _toolTip.SetToolTip(
                _scopeLabel,
                "搜索文件夹（按加入顺序）：" + Environment.NewLine
                + string.Join(Environment.NewLine, _scope.Roots));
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
            _palette = palette;

            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _summary.ForeColor = palette.HintFore;
            _scopeLabel.ForeColor = palette.HintFore;
            _status.ForeColor = palette.HintFore;
            _list.BackColor = palette.ListBack;
            _list.ForeColor = palette.ListFore;
            _disabledForeColor = palette.HintFore;

            foreach (var button in new[] { _search, _clear, _choose, _apply, _close })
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
                    Scaled(170), TextRenderer.MeasureText("添加文件夹并查找…", Font).Width + Scaled(26));
                var clearWidth = Math.Max(
                    Scaled(84), TextRenderer.MeasureText("清除范围", Font).Width + Scaled(26));
                var chooseWidth = Math.Max(
                    Scaled(136), TextRenderer.MeasureText("选择找到的文件…", Font).Width + Scaled(26));
                var applyWidth = Math.Max(
                    Scaled(150), TextRenderer.MeasureText("应用（9999 项）", Font).Width + Scaled(26));
                var closeWidth = Math.Max(
                    Scaled(88), TextRenderer.MeasureText("关闭", Font).Width + Scaled(26));
                var buttonHeight = Math.Max(
                    Scaled(30),
                    Math.Max(
                        TextRenderer.MeasureText("添加文件夹并查找…", Font).Height,
                        TextRenderer.MeasureText("选择找到的文件…", Font).Height) + Scaled(12));
                var requiredWidth = padding * 2 + searchWidth + clearWidth + chooseWidth
                                    + applyWidth + closeWidth + gap * 4;

                var width = Math.Max(ClientSize.Width, Math.Max(Scaled(DesignWidth), requiredWidth));
                var height = Math.Max(ClientSize.Height, Scaled(DesignHeight));
                var contentWidth = width - padding * 2;

                _summary.Location = new Point(padding, padding);
                _summary.MaximumSize = new Size(contentWidth, 0);

                var scopeHeight = Math.Max(
                    Scaled(18), TextRenderer.MeasureText("搜索范围", Font).Height + Scaled(4));
                _scopeLabel.Bounds = new Rectangle(
                    padding, _summary.Bottom + Scaled(4), contentWidth, scopeHeight);

                _status.Location = new Point(padding, _scopeLabel.Bottom + Scaled(4));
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
                _choose.Bounds = new Rectangle(
                    _apply.Left - gap - chooseWidth, buttonTop, chooseWidth, buttonHeight);
                _search.Bounds = new Rectangle(
                    padding, buttonTop, searchWidth, buttonHeight);
                _clear.Bounds = new Rectangle(
                    _search.Right + gap, buttonTop, clearWidth, buttonHeight);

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

        protected override void Dispose(bool disposing)
        {
            if (disposing) _toolTip.Dispose();
            base.Dispose(disposing);
        }

        private sealed class RowState
        {
            internal RowState(RelocationMatchKind kind, bool isChecked)
            {
                Kind = kind;
                Checked = isChecked;
            }

            internal RelocationMatchKind Kind { get; }

            internal bool Checked { get; }
        }
    }
}

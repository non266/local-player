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
    /// 同名多份时让用户明确选一份（1.45.0）。
    /// <para>
    /// 只有路径来自 <see cref="RelocationCandidate.Matches"/>；大小 / 修改时间只供辨认，
    /// 读不到时显示占位，不阻止选择。真正能不能用仍由应用前的主窗体核对。
    /// </para>
    /// </summary>
    internal sealed class RelocationChoiceDialog : Form
    {
        private const int DesignWidth = 820;
        private const int DesignHeight = 480;

        private readonly IReadOnlyList<string> _paths;
        private readonly Func<string, RelocationFileDetails?> _describe;
        private readonly Label _hint = new Label();
        private readonly Label _status = new Label();
        private readonly ListView _list = new ListView();
        private readonly Button _use = new Button();
        private readonly Button _cancel = new Button();

        private CancellationTokenSource? _loadCts;
        private int _loadGeneration;
        private bool _layingOut;
        private bool _loaded;
        private string? _selected;

        internal RelocationChoiceDialog(
            string fileName,
            IReadOnlyList<string> paths,
            Func<string, RelocationFileDetails?>? describe = null)
        {
            _paths = NormalizePaths(paths);
            _describe = describe ?? PlaylistRelocation.TryReadFileDetails;

            var titleName = string.IsNullOrWhiteSpace(fileName) ? "丢失的媒体" : fileName!.Trim();

            Text = "为「" + titleName + "」选择文件";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = true;
            ShowInTaskbar = false;
            MinimumSize = new Size(720, 400);
            Font = UiFonts.Sidebar;
            DoubleBuffered = true;

            _hint.AutoSize = true;
            _hint.Text = _paths.Count == 0
                ? "这个文件名没有可选的匹配文件。"
                : "同名 " + _paths.Count + " 份：请选择与原来那份对应的一份。"
                  + "程序不会根据大小或修改时间自动猜。";

            _status.AutoSize = true;
            _status.Text = _paths.Count == 0 ? "没有候选。" : "正在读取文件信息…";

            _list.View = View.Details;
            _list.FullRowSelect = true;
            _list.MultiSelect = false;
            _list.HideSelection = false;
            _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
            _list.ShowItemToolTips = true;
            _list.Columns.Add("找到的文件", 400);
            _list.Columns.Add("大小", 100);
            _list.Columns.Add("修改时间", 150);
            _list.SelectedIndexChanged += (s, e) => UpdateUseButton();

            _use.Text = "使用所选";
            _use.Enabled = false;
            _use.Click += (s, e) => AcceptSelection();

            _cancel.Text = "取消";
            _cancel.DialogResult = DialogResult.Cancel;

            foreach (var path in _paths)
            {
                var row = new ListViewItem(path)
                {
                    Tag = path,
                    ToolTipText = path
                };

                row.SubItems.Add("读取中…");
                row.SubItems.Add("…");
                _list.Items.Add(row);
            }

            _list.SelectedItems.Clear();

            Controls.AddRange(new Control[]
            {
                _hint, _status, _list, _use, _cancel
            });

            AcceptButton = _use;
            CancelButton = _cancel;

            ApplyDpiLayout();
        }

        /// <summary>打开窗口；返回选中的完整路径，取消 / 关闭返回 <c>null</c>。</summary>
        internal static string? Show(
            IWin32Window owner,
            ThemePalette palette,
            string fileName,
            IReadOnlyList<string> paths,
            Func<string, RelocationFileDetails?>? describe = null)
        {
            using var dialog = new RelocationChoiceDialog(fileName, paths, describe);
            dialog.ApplyPalette(palette);
            dialog.ShowDialog(owner);
            return dialog._selected;
        }

        internal string? SelectedPathForTest => _selected;

        internal string HintForTest => _hint.Text;

        internal string StatusForTest => _status.Text;

        internal bool LoadedForTest => _loaded;

        internal bool UseEnabledForTest => _use.Enabled;

        internal ListView ListForTest => _list;

        internal Button UseButtonForTest => _use;

        internal int PathCountForTest => _paths.Count;

        internal void SelectRowForTest(int index)
        {
            if (index < 0 || index >= _list.Items.Count) return;

            _list.SelectedItems.Clear();
            _list.Items[index].Selected = true;
            _list.Items[index].Focused = true;
            _list.Focus();
            UpdateUseButton();
        }

        internal Task LoadForTestAsync() => LoadDetailsAsync();

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            if (_paths.Count > 0) _ = LoadDetailsAsync();
            else
            {
                _loaded = true;
                _status.Text = "没有候选。";
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            try
            {
                _loadCts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // 已经收尾
            }

            base.OnFormClosing(e);
        }

        private static IReadOnlyList<string> NormalizePaths(IReadOnlyList<string>? paths)
        {
            if (paths == null || paths.Count == 0) return Array.Empty<string>();

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();

            foreach (var path in paths)
            {
                if (string.IsNullOrWhiteSpace(path) || !seen.Add(path)) continue;
                result.Add(path);
            }

            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        private Task LoadDetailsAsync()
        {
            var completion = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            try
            {
                _loadCts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // 上一轮已经收尾
            }

            var cts = new CancellationTokenSource();
            _loadCts = cts;
            var token = cts.Token;
            var generation = ++_loadGeneration;
            var paths = _paths.ToList();

            Task.Run(() =>
            {
                var loaded = new List<KeyValuePair<string, RelocationFileDetails?>>();

                foreach (var path in paths)
                {
                    if (token.IsCancellationRequested) break;

                    RelocationFileDetails? details;

                    try
                    {
                        details = _describe(path);
                    }
                    catch (Exception)
                    {
                        details = null;
                    }

                    loaded.Add(new KeyValuePair<string, RelocationFileDetails?>(path, details));
                }

                if (token.IsCancellationRequested)
                {
                    completion.TrySetResult(false);
                    return;
                }

                if (!OnUi(() => ApplyDetails(loaded, generation, cts, completion)))
                {
                    if (ReferenceEquals(_loadCts, cts)) _loadCts = null;
                    cts.Dispose();
                    completion.TrySetResult(false);
                }
            });

            return completion.Task;
        }

        private void ApplyDetails(
            IReadOnlyList<KeyValuePair<string, RelocationFileDetails?>> loaded,
            int generation,
            CancellationTokenSource cts,
            TaskCompletionSource<bool> completion)
        {
            try
            {
                if (IsDisposed || generation != _loadGeneration)
                {
                    completion.TrySetResult(false);
                    return;
                }

                var byPath = new Dictionary<string, RelocationFileDetails?>(
                    StringComparer.OrdinalIgnoreCase);

                foreach (var pair in loaded) byPath[pair.Key] = pair.Value;

                var unknown = 0;

                foreach (ListViewItem row in _list.Items)
                {
                    if (row.Tag is not string path) continue;

                    if (byPath.TryGetValue(path, out var details) && details != null)
                    {
                        row.SubItems[1].Text = FormatSize(details.Size);
                        row.SubItems[2].Text = FormatTime(details.LastWriteTimeUtc);
                    }
                    else
                    {
                        row.SubItems[1].Text = "—";
                        row.SubItems[2].Text = "—";
                        unknown++;
                    }
                }

                _loaded = true;
                _status.Text = unknown > 0
                    ? "共 " + _list.Items.Count + " 个候选；其中 " + unknown + " 个读不到大小 / 时间。"
                    : "共 " + _list.Items.Count + " 个候选；选择一份后点「使用所选」。";

                UpdateUseButton();
                completion.TrySetResult(true);
            }
            finally
            {
                if (ReferenceEquals(_loadCts, cts)) _loadCts = null;
                cts.Dispose();
            }
        }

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

        private void UpdateUseButton()
        {
            _use.Enabled = _list.SelectedItems.Count == 1 &&
                           _list.SelectedItems[0].Tag is string;
        }

        private void AcceptSelection()
        {
            if (_list.SelectedItems.Count != 1 ||
                _list.SelectedItems[0].Tag is not string path ||
                string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            _selected = path;
            DialogResult = DialogResult.OK;
            Close();
        }

        private void ApplyPalette(ThemePalette palette)
        {
            BackColor = palette.WindowBack;
            ForeColor = palette.ListFore;

            _hint.ForeColor = palette.HintFore;
            _status.ForeColor = palette.HintFore;
            _list.BackColor = palette.ListBack;
            _list.ForeColor = palette.ListFore;

            foreach (var button in new[] { _use, _cancel })
            {
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = palette.MenuBack;
                button.ForeColor = palette.MenuFore;
                button.FlatAppearance.BorderColor = palette.MenuBorder;
            }

            _use.BackColor = palette.Accent;
            _use.ForeColor = palette.MenuFore;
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
                var useWidth = Math.Max(
                    Scaled(120), TextRenderer.MeasureText("使用所选", Font).Width + Scaled(28));
                var cancelWidth = Math.Max(
                    Scaled(88), TextRenderer.MeasureText("取消", Font).Width + Scaled(26));
                var buttonHeight = Math.Max(
                    Scaled(30), TextRenderer.MeasureText("使用所选", Font).Height + Scaled(12));

                var width = Math.Max(
                    ClientSize.Width,
                    Math.Max(Scaled(DesignWidth), padding * 2 + useWidth + gap + cancelWidth));
                var height = Math.Max(ClientSize.Height, Scaled(DesignHeight));
                var contentWidth = width - padding * 2;

                _hint.Location = new Point(padding, padding);
                _hint.MaximumSize = new Size(contentWidth, 0);
                _status.Location = new Point(padding, _hint.Bottom + Scaled(4));
                _status.MaximumSize = new Size(contentWidth, 0);

                var buttonTop = height - padding - buttonHeight;
                var listTop = _status.Bottom + Scaled(8);
                var listBottom = buttonTop - gap;

                _list.Bounds = new Rectangle(
                    padding,
                    listTop,
                    contentWidth,
                    Math.Max(Scaled(100), listBottom - listTop));

                var right = width - padding;

                _cancel.Bounds = new Rectangle(
                    right - cancelWidth, buttonTop, cancelWidth, buttonHeight);
                _use.Bounds = new Rectangle(
                    _cancel.Left - gap - useWidth, buttonTop, useWidth, buttonHeight);

                _list.Columns[1].Width = Scaled(100);
                _list.Columns[2].Width = Scaled(150);
                _list.Columns[0].Width = Math.Max(
                    Scaled(260),
                    contentWidth - Scaled(100) - Scaled(150) - SystemInformation.VerticalScrollBarWidth);

                var target = new Size(width, height);
                if (ClientSize != target) ClientSize = target;
            }
            finally
            {
                _layingOut = false;
            }
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024L * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            if (bytes < 1024L * 1024 * 1024)
                return (bytes / (1024.0 * 1024)).ToString("0.0") + " MB";
            return (bytes / (1024.0 * 1024 * 1024)).ToString("0.0") + " GB";
        }

        private static string FormatTime(DateTime utc) =>
            utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    }
}

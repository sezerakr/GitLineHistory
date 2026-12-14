using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.UI
{
    /// <summary>Commits of the active file (following renames); follows the editor unless pinned.</summary>
    public sealed class HistoryWindow : BaseToolWindow<HistoryWindow>
    {
        public const string PaneGuid = "f83521a1-d26e-4952-9fd7-80335492c887";

        internal static FollowHistoryControl? Control { get; private set; }
        private static bool _pendingRefresh;
        private static string? _pendingPath;

        public override string GetTitle(int toolWindowId) => "Git File History";

        public override Type PaneType => typeof(Pane);

        public override Task<FrameworkElement> CreateAsync(int toolWindowId, CancellationToken cancellationToken)
        {
            Control = new FollowHistoryControl(lineMode: false);
            if (_pendingPath != null) Control.ShowFile(_pendingPath);
            else if (_pendingRefresh) Control.Refresh(unpin: true);
            _pendingRefresh = false;
            _pendingPath = null;
            return Task.FromResult<FrameworkElement>(Control);
        }

        /// <summary>Shows the history of a file chosen outside the editor (Solution Explorer), pinned to it.</summary>
        internal static async Task ShowFileAsync(string path)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (Control != null) Control.ShowFile(path);
            else _pendingPath = path;
            await ToolWindowShower.ShowAsync(PaneGuid, activate: true);
        }

        /// <summary>Shows the window for the active document.</summary>
        internal static async Task ShowForActiveAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (Control != null) Control.Refresh(unpin: true);
            else _pendingRefresh = true;
            await ToolWindowShower.ShowAsync(PaneGuid, activate: true);
        }

        [Guid(PaneGuid)]
        internal sealed class Pane : ToolWindowPane
        {
            public Pane() => BitmapImageMoniker = KnownMonikers.History;
        }
    }

    /// <summary>Commits that changed the caret line or selected lines; follows the editor unless pinned.</summary>
    public sealed class LineHistoryWindow : BaseToolWindow<LineHistoryWindow>
    {
        public const string PaneGuid = "4b3f6f0e-2a8c-4d77-9a0e-6c1f3e2b9d41";

        internal static FollowHistoryControl? Control { get; private set; }
        private static bool _pendingRefresh;

        public override string GetTitle(int toolWindowId) => "Git Line History";

        public override Type PaneType => typeof(Pane);

        public override Task<FrameworkElement> CreateAsync(int toolWindowId, CancellationToken cancellationToken)
        {
            Control = new FollowHistoryControl(lineMode: true);
            if (_pendingRefresh) Control.Refresh(unpin: true);
            _pendingRefresh = false;
            return Task.FromResult<FrameworkElement>(Control);
        }

        internal static async Task ShowForActiveAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (Control != null) Control.Refresh(unpin: true);
            else _pendingRefresh = true;
            await ToolWindowShower.ShowAsync(PaneGuid, activate: true);
        }

        [Guid(PaneGuid)]
        internal sealed class Pane : ToolWindowPane
        {
            public Pane() => BitmapImageMoniker = KnownMonikers.History;
        }
    }

    /// <summary>File or line history of the editor's caret position, reloaded as it moves.</summary>
    internal sealed class FollowHistoryControl : UserControl
    {
        public const string LinesNotCommittedText = "These lines aren't committed yet";

        private readonly bool _lineMode;
        private readonly ToggleButton _follow;
        private readonly ToggleButton _pin;
        private readonly TextBox _filter = Ui.SearchBox("Filter commits by message, author or SHA (Esc clears)", 180);
        private readonly CrispImage _icon = new CrispImage { Width = 16, Height = 16, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        private readonly TextBlock _title = Ui.Text("", bold: true);
        private readonly TextBlock _info = Ui.Text("", muted: true);
        private readonly CommitList _list = new CommitList();
        private readonly DispatcherTimer _lineDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        private string? _key;
        private string? _loadedTitle;
        private string _folder = "";
        private CancellationTokenSource? _cts;

        public FollowHistoryControl(bool lineMode)
        {
            _lineMode = lineMode;
            Ui.ThemeRoot(this);
            (_follow, _pin) = Ui.FollowAndPin(
                lineMode ? "Follow the caret: show the history of the caret line or selection as it changes" : "Follow the editor: show the history of the active file",
                "Pin: keep showing this history",
                () => Refresh());
            _filter.TextChanged += (_, _) =>
            {
                _list.SetFilter(_filter.Text);
                UpdateTitle();
            };

            var toolbar = Ui.ToolbarWithFill(_filter, _follow, _pin, Ui.IconButton(KnownMonikers.Refresh, "Refresh", () => Refresh(force: true)));
            var header = new DockPanel { Margin = new Thickness(10, 8, 10, 2) };
            _title.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(_icon, Dock.Left);
            DockPanel.SetDock(_title, Dock.Left);
            header.Children.Add(_icon);
            header.Children.Add(_title);
            header.Children.Add(_info);
            Content = Ui.Frame(toolbar, _list, header);
            SetHeader(null, lineMode ? "Move the caret or select lines in a file under git." : "Open a file under git, or right-click one in Solution Explorer.");

            _lineDelay.Tick += (_, _) =>
            {
                _lineDelay.Stop();
                Refresh();
            };
            EditorActivity.Changed += (_, _) =>
            {
                if (!IsVisible || _follow.IsChecked != true || _pin.IsChecked == true) return;
                if (_lineMode)
                {
                    _lineDelay.Stop();
                    _lineDelay.Start();
                }
                else
                {
                    Refresh();
                }
            };
            IsVisibleChanged += (_, _) => { if (IsVisible && _pin.IsChecked != true) Refresh(); };
        }

        /// <summary>Header: file icon, bold title, dimmed details (folder, commit count, status).</summary>
        private void SetHeader(string? title, string info, string? iconPath = null)
        {
            _title.Text = title ?? "";
            _title.Visibility = title == null ? Visibility.Collapsed : Visibility.Visible;
            _info.Text = info;
            if (iconPath != null) _icon.Moniker = Ui.FileIcon(iconPath);
            _icon.Visibility = iconPath != null ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>History of <paramref name="path"/>, pinned so the editor doesn't replace it (file mode only).</summary>
        public void ShowFile(string path)
        {
            _pin.IsChecked = true;
            ShowFileAsync(path).FileAndForget("GitLineHistory/ShowFile");
        }

        private async Task ShowFileAsync(string path)
        {
            var history = CoreServices.Instance.History;
            var repos = CoreServices.Instance.Repos;
            if (history == null || repos == null)
            {
                SetHeader(null, CoreServices.MissingGitText);
                return;
            }
            await TaskScheduler.Default;
            var repo = await repos.FindAsync(path, default);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (repo == null)
            {
                SetHeader(Path.GetFileName(path), "isn't in a git repository.", path);
                _list.Clear();
                return;
            }
            _key = repo.Root + "|" + repo.RelativePath + "|";
            Load(repo, Path.GetFileName(repo.RelativePath), ct => history.FileHistoryAsync(repo, ct), withWorking: true);
        }

        /// <summary>Reloads for the editor's current file or lines; skips the reload when nothing changed.</summary>
        public void Refresh(bool force = false, bool unpin = false)
        {
            if (unpin)
            {
                _pin.IsChecked = false;
                force = true;
            }
            RefreshAsync(force).FileAndForget("GitLineHistory/FollowHistoryRefresh");
        }

        private async Task RefreshAsync(bool force)
        {
            if (EditorActivity.LastView is not { } view || ActiveBlame.ForView(view) is not { } ctx) return;
            var history = CoreServices.Instance.History;
            var commits = CoreServices.Instance.Commits;
            var target = history == null || commits == null ? null : await HistoryTarget.ResolveAsync(ctx);
            if (target == null || history == null || commits == null)
            {
                if (force) SetHeader(null, CoreServices.Instance.IsAvailable ? "This file isn't in a git repository." : CoreServices.MissingGitText);
                return;
            }
            var repo = target.Repo;
            var revision = target.Revision;
            var fileName = Path.GetFileName(repo.RelativePath) + (revision != null ? " @ " + DiffOpener.Short(revision) : "");
            if (!_lineMode)
            {
                var key = repo.Root + "|" + repo.RelativePath + "|" + revision;
                if (!force && key == _key) return;
                _key = key;
                Load(repo, fileName, ct => history.FileHistoryAsync(repo, ct, revision), withWorking: revision == null);
                return;
            }

            if (view.IsClosed) return;
            var (start, end) = ActiveBlame.SelectedLines(ctx);
            var snapshot = ctx.DocLine.Snapshot;
            // Reload when the lines or their text change, not on every edit elsewhere in the file.
            var selectedText = snapshot.GetText(Span.FromBounds(
                snapshot.GetLineFromLineNumber(Math.Min(start, snapshot.LineCount) - 1).Start,
                snapshot.GetLineFromLineNumber(Math.Min(end, snapshot.LineCount) - 1).End));
            var lineKey = $"{repo.Root}|{repo.RelativePath}|{revision}|{start}|{end}|{selectedText.GetHashCode()}|{selectedText.Length}";
            if (!force && lineKey == _key) return;
            _key = lineKey;
            var label = start == end ? $"line {start}" : $"lines {start}–{end}";
            if (revision != null)
            {
                // A revision document is read-only and is that commit's content: its line numbers are the commit's.
                Load(repo, $"{fileName} — {label}", ct => history.LineHistoryAsync(repo, start, end, ct, revision));
                return;
            }
            var bufferText = snapshot.GetText();
            Load(repo, $"{fileName} — {label}", async ct =>
            {
                var headText = await commits.GetFileAtAsync(repo.Root, "HEAD", repo.RelativePath, ct);
                var mapped = headText == null ? null : LineMapper.MapToHead(headText, bufferText, start, end);
                if (mapped == null) throw new InvalidOperationException(LinesNotCommittedText);
                return await history.LineHistoryAsync(repo, mapped.Value.Start, mapped.Value.End, ct);
            });
        }

        /// <summary>"src/Core · 12 commits", or "src/Core · 3 of 12 commits match".</summary>
        private void UpdateTitle()
        {
            if (_loadedTitle == null) return;
            var total = _list.Count;
            var noun = $"commit{(total == 1 ? "" : "s")}";
            var count = _filter.Text.Trim().Length == 0 ? $"{total} {noun}" : $"{_list.VisibleCount} of {total} {noun} match";
            _info.Text = _folder.Length > 0 ? $"{_folder}  ·  {count}" : count;
        }

        private void Load(RepoInfo repo, string title, Func<CancellationToken, Task<IReadOnlyList<HistoryEntry>>> load, bool withWorking = false)
        {
            _cts?.Cancel();
            var cts = _cts = new CancellationTokenSource();
            _loadedTitle = null;
            _folder = Path.GetDirectoryName(repo.RelativePath.Replace('/', Path.DirectorySeparatorChar))?.Replace(Path.DirectorySeparatorChar, '/') ?? "";
            SetHeader(title, "Loading…", repo.RelativePath);
            LoadAsync(repo, title, load, withWorking && !_lineMode, cts.Token).FileAndForget("GitLineHistory/FollowHistory");
        }

        private async Task LoadAsync(RepoInfo repo, string title, Func<CancellationToken, Task<IReadOnlyList<HistoryEntry>>> load, bool withWorking, CancellationToken ct)
        {
            await TaskScheduler.Default;
            IReadOnlyList<HistoryEntry>? entries = null;
            ChangedFile? working = null;
            string? error = null;
            try
            {
                entries = await load(ct);
                if (withWorking && CoreServices.Instance.Status is { } status)
                {
                    var changes = await status.GetChangesAsync(repo.Root, ct);
                    working = changes.FirstOrDefault(c => string.Equals(c.Path, repo.RelativePath, StringComparison.OrdinalIgnoreCase));
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e) { error = e.Message; }
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (ct.IsCancellationRequested) return;
            if (entries == null)
            {
                _list.Clear();
                SetHeader(title, error ?? "", repo.RelativePath);
                return;
            }
            _list.SetEntries(repo.Root, entries, working);
            _loadedTitle = title;
            UpdateTitle();
        }
    }
}

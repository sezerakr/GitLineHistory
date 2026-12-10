using System;
using System.Collections.Generic;
using System.IO;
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

        public override string GetTitle(int toolWindowId) => "Git File History";

        public override Type PaneType => typeof(Pane);

        public override Task<FrameworkElement> CreateAsync(int toolWindowId, CancellationToken cancellationToken)
        {
            Control = new FollowHistoryControl(lineMode: false);
            if (_pendingRefresh) Control.Refresh(unpin: true);
            _pendingRefresh = false;
            return Task.FromResult<FrameworkElement>(Control);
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
        private readonly TextBox _filter = Ui.SearchBox("Filter by subject, author or SHA", 180);
        private readonly TextBlock _title = Ui.Text("", bold: true, bottom: 6);
        private readonly CommitList _list = new CommitList();
        private readonly DispatcherTimer _lineDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        private string? _key;
        private string? _loadedTitle;
        private CancellationTokenSource? _cts;

        public FollowHistoryControl(bool lineMode)
        {
            _lineMode = lineMode;
            Ui.ThemeRoot(this);
            _follow = Ui.Toggle("Follow editor", true, on => { if (on) Refresh(); }, lineMode ? "Show the history of the caret line or selection as it changes" : "Show the history of the active file");
            _pin = Ui.Toggle("Pin", false, on => { if (!on) Refresh(); }, "Keep showing this history");
            _filter.TextChanged += (_, _) =>
            {
                _list.SetFilter(_filter.Text);
                UpdateTitle();
            };

            var dock = new DockPanel { Margin = new Thickness(8) };
            var toolbar = Ui.Toolbar(_follow, _pin, Ui.Button("Refresh", () => Refresh(force: true)), Ui.Text("Filter:", muted: true), _filter);
            ((FrameworkElement)toolbar.Children[3]).Margin = new Thickness(6, 0, 4, 0);
            DockPanel.SetDock(toolbar, Dock.Top);
            DockPanel.SetDock(_title, Dock.Top);
            dock.Children.Add(toolbar);
            dock.Children.Add(_title);
            dock.Children.Add(_list);
            Content = dock;
            _title.Text = lineMode
                ? "Move the caret or select lines in a file under git."
                : "Open a file under git to see its history.";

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
                if (force) _title.Text = CoreServices.Instance.IsAvailable ? "This file isn't in a git repository." : CoreServices.MissingGitText;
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
                Load(repo, fileName, ct => history.FileHistoryAsync(repo, ct, revision));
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

        /// <summary>"file — 12 commits", or "file — 3 of 12 commits match the filter".</summary>
        private void UpdateTitle()
        {
            if (_loadedTitle == null) return;
            var total = _list.Count;
            var noun = $"commit{(total == 1 ? "" : "s")}";
            _title.Text = _filter.Text.Trim().Length == 0
                ? $"{_loadedTitle} — {total} {noun}"
                : $"{_loadedTitle} — {_list.VisibleCount} of {total} {noun} match the filter";
        }

        private void Load(RepoInfo repo, string title, Func<CancellationToken, Task<IReadOnlyList<HistoryEntry>>> load)
        {
            _cts?.Cancel();
            var cts = _cts = new CancellationTokenSource();
            _loadedTitle = null;
            _title.Text = $"{title} — loading…";
            LoadAsync(repo, title, load, cts.Token).FileAndForget("GitLineHistory/FollowHistory");
        }

        private async Task LoadAsync(RepoInfo repo, string title, Func<CancellationToken, Task<IReadOnlyList<HistoryEntry>>> load, CancellationToken ct)
        {
            await TaskScheduler.Default;
            IReadOnlyList<HistoryEntry>? entries = null;
            string? error = null;
            try { entries = await load(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e) { error = e.Message; }
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (ct.IsCancellationRequested) return;
            if (entries == null)
            {
                _list.Clear();
                _title.Text = $"{title} — {error}";
                return;
            }
            _list.SetEntries(repo.Root, entries);
            _loadedTitle = title;
            UpdateTitle();
        }
    }
}

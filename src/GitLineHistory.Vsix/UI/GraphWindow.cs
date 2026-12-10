using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Formatting;
using GitLineHistory.Core.Graph;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.UI
{
    /// <summary>GitLens-style commit graph: lanes, branch and tag badges, search, and links to Inspect.</summary>
    public sealed class GraphWindow : BaseToolWindow<GraphWindow>
    {
        public const string PaneGuid = "9e1d5b37-0c84-4f2a-b6e3-5d2a8c7f1e90";

        internal static GraphControl? Control { get; private set; }
        private static (string Root, string? Sha)? _pending;

        public override string GetTitle(int toolWindowId) => "Git Commit Graph";

        public override Type PaneType => typeof(Pane);

        public override Task<FrameworkElement> CreateAsync(int toolWindowId, CancellationToken cancellationToken)
        {
            Control = new GraphControl();
            if (_pending is { } p)
            {
                _pending = null;
                Control.Open(p.Root, p.Sha);
            }
            return Task.FromResult<FrameworkElement>(Control);
        }

        /// <summary>Opens the graph of <paramref name="root"/> and selects <paramref name="sha"/> (loading more history if needed).</summary>
        internal static async Task ShowCommitAsync(string root, string? sha)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (Control != null) Control.Open(root, sha);
            else _pending = (root, sha);
            await ToolWindowShower.ShowAsync(PaneGuid, activate: true);
        }

        /// <summary>Opens the graph of the current repository.</summary>
        internal static async Task ShowCurrentAsync()
        {
            var root = await RepoContext.CurrentRootAsync();
            if (root == null)
            {
                await VS.StatusBar.ShowMessageAsync(CoreServices.Explain("open a file or solution in a git repository first."));
                return;
            }
            await ShowCommitAsync(root, null);
        }

        [Guid(PaneGuid)]
        internal sealed class Pane : ToolWindowPane
        {
            public Pane() => BitmapImageMoniker = KnownMonikers.GraphLeftToRight;
        }
    }

    internal sealed class GraphItem
    {
        public GraphItem(GraphCommit commit, GraphRow row, bool isWorking, int workingCount, DateTimeOffset now)
        {
            Commit = commit;
            Row = row;
            IsWorking = isWorking;
            IsHead = commit.Refs.Any(r => r.Kind == RefKind.Head || r.Kind == RefKind.DetachedHead);
            Message = isWorking ? $"Uncommitted changes ({workingCount} file{(workingCount == 1 ? "" : "s")})" : commit.Subject;
            Author = isWorking ? "" : commit.AuthorName;
            Date = isWorking ? "" : RelativeDate.Format(commit.AuthorTime, now);
            DateTooltip = isWorking ? "" : BlameText.Absolute(commit.AuthorTime);
            ShortSha = isWorking ? "" : DiffOpener.Short(commit.Sha);
        }

        public GraphCommit Commit { get; }
        public GraphRow Row { get; }
        public bool IsWorking { get; }
        public bool IsHead { get; }
        public string Message { get; }
        public string Author { get; }
        public string Date { get; }
        public string DateTooltip { get; }
        public string ShortSha { get; }
        public GraphItem Self => this;

        public bool Matches(string text) =>
            !IsWorking && (Commit.Subject.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0
                || Commit.AuthorName.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0
                || Commit.Sha.StartsWith(text, StringComparison.OrdinalIgnoreCase)
                || Commit.Refs.Any(r => r.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0));
    }

    internal sealed class GraphControl : UserControl
    {
        private const int PageSize = 500;
        private const int MaxAutoLoad = 5000;
        private const string WorkingSha = "0000000000000000000000000000000000000000";

        private readonly ListView _list = new ListView();
        private readonly ObservableCollection<GraphItem> _items = new ObservableCollection<GraphItem>();
        private readonly ToggleButton _allBranches;
        private readonly TextBox _search = Ui.SearchBox("Find by message, author, SHA, branch or tag (Enter = next)", 240);
        private readonly TextBlock _status = Ui.Text("", muted: true);
        private readonly GridViewColumn _graphColumn;
        private readonly DispatcherTimer _refreshDelay = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };

        private string? _root;
        private GraphLayout _layout = new GraphLayout();
        private bool _hasMore;
        private bool _loading;
        private Task _inflight = Task.CompletedTask;
        private bool _quietSelection;
        private int _loadVersion;
        private bool _dirty;
        private FileSystemWatcher? _watcher;
        private ScrollViewer? _scroll;

        public GraphControl()
        {
            Ui.ThemeRoot(this);
            Ui.ThemeList(_list);
            _allBranches = Ui.Toggle("All branches", true, _ => Reload(), "Show every branch, or only the history of HEAD");

            var grid = new GridView();
            _graphColumn = new GridViewColumn { Header = "Graph", Width = 60, CellTemplate = CellTemplate(typeof(GraphCell), GraphCell.ItemProperty) };
            grid.Columns.Add(_graphColumn);
            grid.Columns.Add(new GridViewColumn { Header = "Branch / Tag", Width = 170, CellTemplate = CellTemplate(typeof(RefBadges), RefBadges.ItemProperty) });
            grid.Columns.Add(TextColumn("Message", nameof(GraphItem.Message), 420));
            grid.Columns.Add(TextColumn("Author", nameof(GraphItem.Author), 140));
            grid.Columns.Add(TextColumn("Date", nameof(GraphItem.Date), 110));
            grid.Columns.Add(TextColumn("SHA", nameof(GraphItem.ShortSha), 80));
            _list.View = grid;
            _list.ItemsSource = _items;
            _list.SelectionMode = SelectionMode.Single;
            VirtualizingPanel.SetIsVirtualizing(_list, true);
            VirtualizingPanel.SetVirtualizationMode(_list, VirtualizationMode.Recycling);
            _list.ItemContainerStyle = RowStyle();
            _list.SelectionChanged += (_, _) => OnSelected(activate: false);
            _list.MouseDoubleClick += (_, e) => { if (e.ChangedButton == MouseButton.Left) OnSelected(activate: true); };
            _list.ContextMenu = BuildMenu();
            _list.Loaded += (_, _) => HookScroll();

            _search.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                FindNext(backwards: Keyboard.Modifiers.HasFlag(ModifierKeys.Shift));
                e.Handled = true;
            };

            var dock = new DockPanel { Margin = new Thickness(8) };
            var toolbar = Ui.Toolbar(_allBranches, Ui.Button("Refresh", Reload), Ui.Text("Find:", muted: true), _search,
                Ui.Button("Next", () => FindNext(false), "Next match (Enter)"), Ui.Button("Previous", () => FindNext(true), "Previous match (Shift+Enter)"), _status);
            ((FrameworkElement)toolbar.Children[2]).Margin = new Thickness(12, 0, 4, 0);
            DockPanel.SetDock(toolbar, Dock.Top);
            dock.Children.Add(toolbar);
            dock.Children.Add(_list);
            Content = dock;
            _status.Text = "Open a file or solution in a git repository.";

            _refreshDelay.Tick += (_, _) =>
            {
                _refreshDelay.Stop();
                if (IsVisible) Reload(selectSha: (_list.SelectedItem as GraphItem)?.Commit.Sha, quiet: true);
                else _dirty = true;
            };
            IsVisibleChanged += (_, _) =>
            {
                if (!IsVisible) return;
                if (_root == null) OpenCurrentAsync().FileAndForget("GitLineHistory/GraphOpen");
                else if (_dirty) Reload(selectSha: (_list.SelectedItem as GraphItem)?.Commit.Sha, quiet: true);
            };

            // Saving a file can add or remove the "Uncommitted changes" row; git's index isn't watched
            // because running git status rewrites it, which would loop.
            VS.Events.DocumentEvents.Saved += path =>
            {
                if (_root != null && path != null && path.StartsWith(_root, StringComparison.OrdinalIgnoreCase)) Poke();
            };
        }

        public void Open(string root, string? sha)
        {
            if (!string.Equals(root, _root, StringComparison.OrdinalIgnoreCase))
            {
                _root = root;
                Watch(root);
                Reload(selectSha: sha);
                return;
            }
            if (sha != null) SelectAsync(sha).FileAndForget("GitLineHistory/GraphSelect");
        }

        private async Task OpenCurrentAsync()
        {
            var root = await RepoContext.CurrentRootAsync();
            if (root != null && _root == null) Open(root, null);
        }

        private void Reload() => Reload(selectSha: (_list.SelectedItem as GraphItem)?.Commit.Sha);

        private void Reload(string? selectSha, bool quiet = false)
        {
            if (_root == null) return;
            _dirty = false;
            var version = ++_loadVersion;
            _layout = new GraphLayout();
            _items.Clear();
            _hasMore = false;
            _status.Text = "Loading…";
            var load = LoadFirstAsync(_root, _allBranches.IsChecked == true, version);
            _inflight = load;
            load.FileAndForget("GitLineHistory/GraphLoad");
            if (selectSha != null) SelectAsync(selectSha, quiet).FileAndForget("GitLineHistory/GraphSelect");
        }

        private async Task LoadFirstAsync(string root, bool all, int version)
        {
            var graph = CoreServices.Instance.Graph;
            var status = CoreServices.Instance.Status;
            if (graph == null || status == null) return;
            _loading = true;
            try
            {
                await TaskScheduler.Default;
                IReadOnlyList<GraphCommit> page;
                try { page = await graph.GetPageAsync(root, all, 0, PageSize, default); }
                catch (Exception e)
                {
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    if (version == _loadVersion) _status.Text = "Couldn't load the graph: " + e.Message;
                    return;
                }
                IReadOnlyList<Core.History.ChangedFile> changes;
                try { changes = await status.GetChangesAsync(root, default); }
                catch (Exception) { changes = Array.Empty<Core.History.ChangedFile>(); } // no working row rather than no graph
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (version != _loadVersion) return;

                var head = page.FirstOrDefault(c => c.Refs.Any(r => r.Kind == RefKind.Head || r.Kind == RefKind.DetachedHead));
                var commits = page.ToList();
                GraphCommit? working = null;
                if (changes.Count > 0 && head != null)
                {
                    working = new GraphCommit(WorkingSha, new[] { head.Sha }, "", "", DateTimeOffset.Now, "", Array.Empty<GitRef>());
                    commits.Insert(0, working);
                }
                Append(commits, working != null ? changes.Count : 0);
                _hasMore = page.Count == PageSize;
                UpdateStatus();
            }
            finally
            {
                if (version == _loadVersion) _loading = false;
            }
        }

        /// <summary>Loads the next page; false when there is nothing more, a load is already running, or it failed.</summary>
        private async Task<bool> LoadMoreAsync()
        {
            if (_root == null || !_hasMore || _loading) return false;
            var load = LoadMoreCoreAsync(_root, _allBranches.IsChecked == true, _loadVersion);
            _inflight = load;
            return await load;
        }

        private async Task<bool> LoadMoreCoreAsync(string root, bool all, int version)
        {
            var graph = CoreServices.Instance.Graph;
            if (graph == null) return false;
            var skip = _items.Count(i => !i.IsWorking);
            _loading = true;
            try
            {
                _status.Text = "Loading more…";
                await TaskScheduler.Default;
                IReadOnlyList<GraphCommit> page;
                try { page = await graph.GetPageAsync(root, all, skip, PageSize, default); }
                catch (Exception e)
                {
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    if (version == _loadVersion) _status.Text = "Couldn't load more commits: " + e.Message;
                    return false;
                }
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (version != _loadVersion) return false;
                Append(page, 0);
                _hasMore = page.Count == PageSize;
                UpdateStatus();
                return page.Count > 0;
            }
            finally
            {
                if (version == _loadVersion) _loading = false;
            }
        }

        /// <summary>Waits until no page is loading.</summary>
        private async Task WaitIdleAsync()
        {
            var deadline = DateTime.UtcNow.AddMinutes(2);
            while (_loading && DateTime.UtcNow < deadline)
            {
                try { await _inflight; }
                catch (Exception) { } // reported by the load itself
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (_inflight.IsCompleted && _loading) await Task.Delay(50);
            }
        }

        private void Append(IReadOnlyList<GraphCommit> commits, int workingCount)
        {
            var rows = _layout.Add(commits.Select(c => (c.Sha, c.Parents)).ToList());
            var now = DateTimeOffset.Now;
            var maxWidth = 1;
            for (var i = 0; i < commits.Count; i++)
            {
                var isWorking = commits[i].Sha == WorkingSha;
                _items.Add(new GraphItem(commits[i], rows[i], isWorking, workingCount, now));
                maxWidth = Math.Max(maxWidth, rows[i].Width);
            }
            var wanted = Math.Min(320, GraphCell.LaneWidth * Math.Max(maxWidth, (int)((_graphColumn.Width - 12) / GraphCell.LaneWidth)) + 12);
            if (wanted > _graphColumn.Width) _graphColumn.Width = wanted;
        }

        private void UpdateStatus()
        {
            var count = _items.Count(i => !i.IsWorking);
            _status.Text = $"{Path.GetFileName(_root?.TrimEnd('\\', '/'))} — {count} commit{(count == 1 ? "" : "s")}{(_hasMore ? " (scroll for more)" : "")}";
        }

        /// <param name="quiet">Restore the selection after a refresh without moving Inspect away from what it shows.</param>
        private async Task SelectAsync(string sha, bool quiet = false)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            await WaitIdleAsync();
            var root = _root;
            var version = _loadVersion;
            if (root == null) return;

            // With only HEAD's history shown, find out first instead of walking thousands of commits.
            if (_allBranches.IsChecked != true && CoreServices.Instance.Runner is { } runner && Core.Git.RefGuard.IsSafe(sha))
            {
                await TaskScheduler.Default;
                var r = await runner.RunAsync(root, new[] { "merge-base", "--is-ancestor", sha, "HEAD" });
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (version != _loadVersion) return;
                if (r.ExitCode != 0)
                {
                    _status.Text = "That commit isn't in HEAD's history. Turn on \"All branches\" to look for it on other branches.";
                    return;
                }
            }

            for (var pages = 0; ; pages++)
            {
                if (version != _loadVersion) return; // a newer reload took over
                var item = _items.FirstOrDefault(i => !i.IsWorking && i.Commit.Sha.StartsWith(sha, StringComparison.OrdinalIgnoreCase));
                if (item != null)
                {
                    _quietSelection = quiet;
                    try { _list.SelectedItem = item; }
                    finally { _quietSelection = false; }
                    _list.ScrollIntoView(item);
                    return;
                }
                if (!_hasMore || pages >= MaxAutoLoad / PageSize) break;
                await WaitIdleAsync();
                if (!_hasMore) continue;
                if (!await LoadMoreAsync() && !_loading) break;
            }
            if (version == _loadVersion)
                _status.Text = _hasMore
                    ? $"That commit isn't in the newest {_items.Count} commits; scroll down to load more."
                    : "That commit isn't in the graph (it isn't reachable from the branches shown).";
        }

        private void FindNext(bool backwards)
        {
            var text = _search.Text.Trim();
            if (text.Length == 0 || _items.Count == 0) return;
            var start = _list.SelectedIndex;
            var n = _items.Count;
            for (var step = 1; step <= n; step++)
            {
                var i = backwards ? ((start - step) % n + n) % n : (start + step) % n;
                if (!_items[i].Matches(text)) continue;
                _list.SelectedIndex = i;
                _list.ScrollIntoView(_items[i]);
                var total = _items.Count(x => x.Matches(text));
                _status.Text = $"{total} match{(total == 1 ? "" : "es")} in the loaded commits{(_hasMore ? " (scroll to load more)" : "")}";
                return;
            }
            _status.Text = _hasMore ? "No match in the loaded commits — scroll down to load more." : "No match.";
        }

        private void OnSelected(bool activate)
        {
            if (_quietSelection) return;
            if (_root == null || _list.SelectedItem is not GraphItem item) return;
            if (item.IsWorking) Navigator.ShowWorkingChanges(_root);
            else Navigator.ShowInInspect(_root, item.Commit.Sha, activate);
        }

        private void HookScroll()
        {
            if (_scroll != null) return;
            _scroll = FindChild<ScrollViewer>(_list);
            if (_scroll == null) return;
            _scroll.ScrollChanged += (_, e) =>
            {
                if (_hasMore && !_loading && e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 20)
                    LoadMoreAsync().FileAndForget("GitLineHistory/GraphMore");
            };
        }

        private void Watch(string root)
        {
            _watcher?.Dispose();
            _watcher = null;
            WatchAsync(root).FileAndForget("GitLineHistory/GraphWatch");
        }

        private async Task WatchAsync(string root)
        {
            var runner = CoreServices.Instance.Runner;
            if (runner == null) return;
            await TaskScheduler.Default;
            var r = await runner.RunAsync(root, new[] { "rev-parse", "--path-format=absolute", "--git-common-dir" });
            if (!r.Success) r = await runner.RunAsync(root, new[] { "rev-parse", "--absolute-git-dir" }); // git older than 2.31
            var dir = r.StdOut.Trim();
            if (!r.Success || !Directory.Exists(dir)) return;
            dir = Path.GetFullPath(dir);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (root != _root) return;
            var watcher = new FileSystemWatcher(dir)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.DirectoryName,
            };
            FileSystemEventHandler onChange = (_, e) => { if (IsRefChange(dir, e.FullPath)) Poke(); };
            watcher.Changed += onChange;
            watcher.Created += onChange;
            watcher.Deleted += onChange;
            watcher.Renamed += (_, e) => { if (IsRefChange(dir, e.FullPath)) Poke(); };
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }

        private static bool IsRefChange(string gitDir, string path)
        {
            if (path.EndsWith(".lock", StringComparison.OrdinalIgnoreCase)) return false;
            var rel = path.Length > gitDir.Length ? path.Substring(gitDir.Length).TrimStart('\\', '/') : "";
            return rel.Equals("HEAD", StringComparison.OrdinalIgnoreCase)
                || rel.Equals("packed-refs", StringComparison.OrdinalIgnoreCase)
                || rel.StartsWith("refs", StringComparison.OrdinalIgnoreCase)
                || rel.StartsWith("worktrees", StringComparison.OrdinalIgnoreCase) && rel.EndsWith("HEAD", StringComparison.OrdinalIgnoreCase);
        }

        private void Poke()
        {
            ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                _refreshDelay.Stop();
                _refreshDelay.Start();
            }).FileAndForget("GitLineHistory/GraphPoke");
        }

        private ContextMenu BuildMenu()
        {
            var menu = new ContextMenu();
            void Item(string header, Action<string, GraphItem> run, bool forWorking = false)
            {
                var item = new MenuItem { Header = header, Tag = forWorking };
                item.Click += (_, _) =>
                {
                    if (_root != null && _list.SelectedItem is GraphItem g) run(_root, g);
                };
                menu.Items.Add(item);
            }

            Item("Show in Inspect", (r, g) => Navigator.ShowInInspect(r, g.Commit.Sha, activate: true));
            Item("Show working changes", (r, _) => Navigator.ShowWorkingChanges(r), forWorking: true);
            Item("Compare with HEAD", (r, g) => Navigator.Compare(r, g.Commit.Sha, "HEAD"));
            Item("Compare with working tree", (r, g) => Navigator.Compare(r, g.Commit.Sha, null));
            Item("Copy SHA", (_, g) => ClipboardHelper.TrySetText(g.Commit.Sha));
            Item("Copy message", (_, g) => ClipboardHelper.TrySetText(g.Commit.Subject));
            Item("Open commit in GitLab", (r, g) => Navigator.OpenCommitInGitLab(r, g.Commit.Sha));
            menu.Opened += (_, _) =>
            {
                var selected = _list.SelectedItem as GraphItem;
                foreach (var item in menu.Items.OfType<MenuItem>())
                {
                    var forWorking = (bool)item.Tag;
                    item.Visibility = selected != null && selected.IsWorking == forWorking ? Visibility.Visible : Visibility.Collapsed;
                }
            };
            return menu;
        }

        private static Style RowStyle()
        {
            var style = new Style(typeof(ListViewItem));
            style.Setters.Add(new Setter(PaddingProperty, new Thickness(0)));
            style.Setters.Add(new Setter(MarginProperty, new Thickness(0)));
            style.Setters.Add(new Setter(BorderThicknessProperty, new Thickness(0)));
            style.Setters.Add(new Setter(HeightProperty, GraphCell.RowHeight));
            style.Setters.Add(new Setter(MinHeightProperty, 0.0));
            style.Setters.Add(new Setter(VerticalContentAlignmentProperty, VerticalAlignment.Stretch));
            style.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            return style;
        }

        private static DataTemplate CellTemplate(Type elementType, DependencyProperty itemProperty)
        {
            var factory = new FrameworkElementFactory(elementType);
            factory.SetBinding(itemProperty, new Binding(nameof(GraphItem.Self)));
            return new DataTemplate { VisualTree = factory };
        }

        private static GridViewColumn TextColumn(string header, string property, double width) =>
            new GridViewColumn { Header = header, DisplayMemberBinding = new Binding(property), Width = width };

        private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match) return match;
                var deeper = FindChild<T>(child);
                if (deeper != null) return deeper;
            }
            return null;
        }
    }

    /// <summary>Draws one row of the graph: lane lines through the row and the commit dot.</summary>
    internal sealed class GraphCell : FrameworkElement
    {
        public const double LaneWidth = 14;
        public const double RowHeight = 24;
        private const double Dot = 4.5;

        public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
            nameof(Item), typeof(GraphItem), typeof(GraphCell),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public GraphItem? Item
        {
            get => (GraphItem?)GetValue(ItemProperty);
            set => SetValue(ItemProperty, value);
        }

        private static double X(int lane) => 7 + lane * LaneWidth;

        protected override Size MeasureOverride(Size availableSize) => new Size(0, RowHeight);

        protected override void OnRender(DrawingContext dc)
        {
            if (Item is not { } item) return;
            var h = ActualHeight > 0 ? ActualHeight : RowHeight;
            // Lines extend a little past the cell so rows join without gaps, but never into the next column.
            const double over = 2;
            dc.PushClip(new RectangleGeometry(new Rect(0, -over - 1, Math.Max(0, ActualWidth), h + 2 * over + 2)));
            try { Draw(dc, item, h, over); }
            finally { dc.Pop(); }
        }

        private void Draw(DrawingContext dc, GraphItem item, double h, double over)
        {
            var mid = h / 2;
            foreach (var s in item.Row.Segments)
            {
                var pen = Palette.Pen(Palette.Get(s.Color), 1.6);
                if (s.IsTop) Curve(dc, pen, new Point(X(s.From), -over), new Point(X(s.To), mid));
                else Curve(dc, pen, new Point(X(s.From), mid), new Point(X(s.To), h + over));
            }

            var color = Palette.Get(item.Row.Color);
            var center = new Point(X(item.Row.Column), mid);
            if (item.IsWorking)
            {
                var dashed = new Pen(Palette.Brush(color), 1.6) { DashStyle = DashStyles.Dash };
                dc.DrawEllipse(null, dashed, center, Dot, Dot);
                return;
            }
            if (item.IsHead) dc.DrawEllipse(null, Palette.Pen(color, 1.6), center, Dot + 3, Dot + 3);
            var merge = item.Commit.Parents.Count > 1;
            dc.DrawEllipse(merge ? null : Palette.Brush(color), Palette.Pen(color, merge ? 2.5 : 1), center, merge ? Dot - 1 : Dot, merge ? Dot - 1 : Dot);
        }

        private static void Curve(DrawingContext dc, Pen pen, Point a, Point b)
        {
            if (Math.Abs(a.X - b.X) < 0.1)
            {
                dc.DrawLine(pen, a, b);
                return;
            }
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                var my = (a.Y + b.Y) / 2;
                ctx.BeginFigure(a, false, false);
                ctx.BezierTo(new Point(a.X, my), new Point(b.X, my), b, true, true);
            }
            geometry.Freeze();
            dc.DrawGeometry(null, pen, geometry);
        }
    }

    /// <summary>Branch and tag badges of a graph row (at most three, then "+n").</summary>
    internal sealed class RefBadges : StackPanel
    {
        public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
            nameof(Item), typeof(GraphItem), typeof(RefBadges), new PropertyMetadata(null, (d, _) => ((RefBadges)d).Rebuild()));

        public RefBadges()
        {
            Orientation = Orientation.Horizontal;
            VerticalAlignment = VerticalAlignment.Center;
        }

        public GraphItem? Item
        {
            get => (GraphItem?)GetValue(ItemProperty);
            set => SetValue(ItemProperty, value);
        }

        private void Rebuild()
        {
            Children.Clear();
            if (Item is not { } item || item.IsWorking) return;
            var refs = item.Commit.Refs;
            var detachedHead = refs.Any(r => r.Kind == RefKind.DetachedHead);
            var shown = refs.Where(r => r.Kind != RefKind.Head && r.Kind != RefKind.DetachedHead).ToList();
            if (detachedHead) Children.Add(Badge("HEAD", Palette.Get(1), bold: true, tooltip: "Detached HEAD"));
            foreach (var r in shown.Take(3))
            {
                var isCurrent = item.IsHead && r.Kind == RefKind.LocalBranch && !detachedHead && r == shown.First(x => x.Kind == RefKind.LocalBranch);
                var (prefix, color, kind) = r.Kind switch
                {
                    RefKind.LocalBranch => (isCurrent ? "✓ " : "", Palette.Added, "Local branch"),
                    RefKind.RemoteBranch => ("☁ ", Palette.Colors[0], "Remote branch"),
                    _ => ("◈ ", Palette.Colors[3], "Tag"),
                };
                Children.Add(Badge(prefix + r.Name, color, isCurrent, $"{kind}: {r.Name}{(isCurrent ? " (current)" : "")}"));
            }
            if (shown.Count > 3)
                Children.Add(new TextBlock { Text = $"+{shown.Count - 3}", Margin = new Thickness(2, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = string.Join("\n", shown.Skip(3).Select(r => r.Name)) });
        }

        private static Border Badge(string text, Color color, bool bold, string tooltip)
        {
            var label = new TextBlock { Text = text, FontSize = 11, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 140 };
            return new Border
            {
                Child = label,
                Background = Palette.Brush(color, 60),
                BorderBrush = Palette.Brush(color),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(4, 0, 4, 0),
                Margin = new Thickness(0, 0, 3, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = tooltip,
            };
        }
    }
}

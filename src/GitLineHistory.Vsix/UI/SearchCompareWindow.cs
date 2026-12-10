using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Compare;
using GitLineHistory.Core.History;
using GitLineHistory.Core.Search;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.UI
{
    /// <summary>Search commits and compare branches, tags, commits or the working tree.</summary>
    public sealed class SearchCompareWindow : BaseToolWindow<SearchCompareWindow>
    {
        public const string PaneGuid = "5a8e2c61-93d4-4f0b-a7c5-1e6b9d3f0a28";

        internal static SearchCompareControl? Control { get; private set; }
        private static Action<SearchCompareControl>? _pending;

        public override string GetTitle(int toolWindowId) => "Git Search & Compare";

        public override Type PaneType => typeof(Pane);

        public override Task<FrameworkElement> CreateAsync(int toolWindowId, CancellationToken cancellationToken)
        {
            Control = new SearchCompareControl();
            _pending?.Invoke(Control);
            _pending = null;
            return Task.FromResult<FrameworkElement>(Control);
        }

        private static async Task ShowAsync(Action<SearchCompareControl> action)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (Control != null) action(Control);
            else _pending = action;
            await ToolWindowShower.ShowAsync(PaneGuid, activate: true);
        }

        /// <param name="right">A ref, or null for the working tree.</param>
        internal static Task ShowCompareAsync(string root, string left, string? right) => ShowAsync(c => c.StartCompare(root, left, right));

        internal static Task ShowSearchAsync(string root, SearchMode mode, string text) => ShowAsync(c => c.StartSearch(root, mode, text));

        internal static Task ShowCurrentAsync() => ShowAsync(c => c.UseCurrentRepo());

        [Guid(PaneGuid)]
        internal sealed class Pane : ToolWindowPane
        {
            public Pane() => BitmapImageMoniker = KnownMonikers.Search;
        }
    }

    internal sealed class SearchCompareControl : UserControl
    {
        private const string WorkingTree = "(working tree)";
        private const int SearchLimit = 500;

        private static readonly (string Label, SearchMode Mode)[] Modes =
        {
            ("Message", SearchMode.Message), ("Author", SearchMode.Author), ("SHA", SearchMode.Sha),
            ("File path", SearchMode.File), ("Changes (text added or removed)", SearchMode.Changes), ("Changes (regex)", SearchMode.ChangesRegex),
        };

        private readonly TabControl _tabs = new TabControl();
        private readonly TextBlock _repoLabel = Ui.Text("", muted: true, bottom: 6);

        private readonly ComboBox _mode = new ComboBox { Width = 210, Margin = new Thickness(0, 0, 6, 0) };
        private readonly TextBox _query = Ui.SearchBox("Text to search for (Enter = search)", 260);
        private readonly CheckBox _allBranches = new CheckBox { Content = "All branches", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        private readonly TextBlock _searchStatus = Ui.Text("", muted: true, bottom: 4);
        private readonly CommitList _searchResults = new CommitList();

        private readonly ComboBox _left = new ComboBox { IsEditable = true, Width = 200, Margin = new Thickness(0, 0, 6, 0), ToolTip = "Branch, tag or commit" };
        private readonly ComboBox _right = new ComboBox { IsEditable = true, Width = 200, Margin = new Thickness(0, 0, 6, 0), ToolTip = "Branch, tag, commit or the working tree" };
        private readonly TextBlock _compareStatus = Ui.Text("", muted: true, bottom: 4);
        private readonly TabControl _compareTabs = new TabControl();
        private readonly CommitList _onlyLeft = new CommitList();
        private readonly CommitList _onlyRight = new CommitList();
        private readonly ListBox _files = new ListBox();
        private readonly TabItem _onlyLeftTab = new TabItem();
        private readonly TabItem _onlyRightTab = new TabItem();
        private readonly TabItem _filesTab = new TabItem();

        private string? _root;
        private string? _comparedLeft;
        private string? _comparedRight;
        private int _searchVersion;
        private CancellationTokenSource? _searchCts;
        private CancellationTokenSource? _compareCts;
        private int _compareVersion;

        public SearchCompareControl()
        {
            Ui.ThemeRoot(this);
            Ui.ThemeList(_files);
            foreach (var (label, _) in Modes) _mode.Items.Add(label);
            _mode.SelectedIndex = 0;
            _query.Width = 260;
            _query.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                RunSearch();
                e.Handled = true;
            };

            var searchPanel = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var searchBar = Ui.Toolbar(_mode, _query, _allBranches, Ui.Button("Search", RunSearch));
            DockPanel.SetDock(searchBar, Dock.Top);
            DockPanel.SetDock(_searchStatus, Dock.Top);
            searchPanel.Children.Add(searchBar);
            searchPanel.Children.Add(_searchStatus);
            searchPanel.Children.Add(_searchResults);

            _onlyLeftTab.Content = _onlyLeft;
            _onlyRightTab.Content = _onlyRight;
            _filesTab.Content = _files;
            _compareTabs.Items.Add(_filesTab);
            _compareTabs.Items.Add(_onlyLeftTab);
            _compareTabs.Items.Add(_onlyRightTab);
            SetCompareHeaders(null);
            _files.MouseDoubleClick += (_, e) => { if (e.ChangedButton == MouseButton.Left) OpenFileDiff(); };
            _files.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) OpenFileDiff(); };
            foreach (var box in new[] { _left, _right })
                box.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key != Key.Enter) return;
                    RunCompare();
                    e.Handled = true;
                };

            var comparePanel = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            var compareBar = Ui.Toolbar(_left, Ui.Text("↔", muted: true), _right,
                Ui.Button("Swap", Swap, "Swap the two sides (the working tree can only be on the right)"),
                Ui.Button("Compare", RunCompare));
            ((FrameworkElement)compareBar.Children[1]).Margin = new Thickness(0, 0, 6, 0);
            DockPanel.SetDock(compareBar, Dock.Top);
            DockPanel.SetDock(_compareStatus, Dock.Top);
            comparePanel.Children.Add(compareBar);
            comparePanel.Children.Add(_compareStatus);
            comparePanel.Children.Add(_compareTabs);

            _tabs.Items.Add(new TabItem { Header = "Search commits", Content = searchPanel });
            _tabs.Items.Add(new TabItem { Header = "Compare", Content = comparePanel });

            var dock = new DockPanel { Margin = new Thickness(8) };
            DockPanel.SetDock(_repoLabel, Dock.Top);
            dock.Children.Add(_repoLabel);
            dock.Children.Add(_tabs);
            Content = dock;
            _searchStatus.Text = "Search the current branch (or all branches) by message, author, SHA, file path or changed text.";
            _compareStatus.Text = "Pick two branches, tags or commits, or a ref and the working tree.";

            IsVisibleChanged += (_, _) => { if (IsVisible && _root == null) UseCurrentRepo(); };
        }

        private void Swap()
        {
            if (_right.Text.Trim() == WorkingTree)
            {
                _compareStatus.Text = "The working tree can only be on the right side.";
                return;
            }
            var l = _left.Text;
            _left.Text = _right.Text;
            _right.Text = l;
        }

        public void UseCurrentRepo() => UseCurrentRepoAsync().FileAndForget("GitLineHistory/SearchRepo");

        private async Task UseCurrentRepoAsync()
        {
            var root = await RepoContext.CurrentRootAsync();
            if (root != null) SetRepo(root);
            else _repoLabel.Text = "Open a file or solution in a git repository.";
        }

        private void SetRepo(string root)
        {
            if (string.Equals(root, _root, StringComparison.OrdinalIgnoreCase)) return;
            _root = root;
            _repoLabel.Text = "Repository: " + Path.GetFileName(root.TrimEnd('\\', '/')) + "  (" + root + ")";
            FillRefsAsync(root).FileAndForget("GitLineHistory/SearchRefs");
        }

        private async Task FillRefsAsync(string root)
        {
            var refs = CoreServices.Instance.Refs;
            if (refs == null) return;
            await TaskScheduler.Default;
            var branches = await refs.GetBranchesAsync(root, default);
            var tags = await refs.GetTagsAsync(root, default);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (root != _root) return;
            var names = new List<string> { "HEAD" };
            names.AddRange(branches.Where(b => !b.IsRemote).OrderByDescending(b => b.IsCurrent).ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase).Select(b => b.Name));
            names.AddRange(branches.Where(b => b.IsRemote).Select(b => b.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
            names.AddRange(tags.Select(t => t.Name));
            Fill(_left, names, null);
            Fill(_right, names, WorkingTree);
        }

        private static void Fill(ComboBox box, IEnumerable<string> names, string? extra)
        {
            var text = box.Text;
            box.Items.Clear();
            if (extra != null) box.Items.Add(extra);
            foreach (var n in names) box.Items.Add(n);
            box.Text = text;
        }

        public void StartSearch(string root, SearchMode mode, string text)
        {
            SetRepo(root);
            _tabs.SelectedIndex = 0;
            _mode.SelectedIndex = Array.FindIndex(Modes, m => m.Mode == mode);
            _query.Text = text;
            RunSearch();
        }

        public void StartCompare(string root, string left, string? right)
        {
            SetRepo(root);
            _tabs.SelectedIndex = 1;
            _left.Text = left;
            _right.Text = right ?? WorkingTree;
            RunCompare();
        }

        private void RunSearch()
        {
            var search = CoreServices.Instance.Search;
            if (_root == null || search == null) return;
            var text = _query.Text.Trim();
            if (text.Length == 0)
            {
                _searchStatus.Text = "Type something to search for.";
                return;
            }
            var query = new SearchQuery(Modes[Math.Max(0, _mode.SelectedIndex)].Mode, text, _allBranches.IsChecked == true);
            var root = _root;
            var version = ++_searchVersion;
            _searchStatus.Text = "Searching…";
            _searchResults.Clear();
            _searchCts?.Cancel();
            _searchCts = new CancellationTokenSource();
            SearchAsync(search, root, query, version, _searchCts.Token).FileAndForget("GitLineHistory/Search");
        }

        private async Task SearchAsync(SearchService search, string root, SearchQuery query, int version, CancellationToken ct)
        {
            await TaskScheduler.Default;
            IReadOnlyList<HistoryEntry>? results = null;
            string? error = null;
            try { results = await search.SearchAsync(root, query, SearchLimit, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e) { error = e.Message; }
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (version != _searchVersion) return;
            if (results == null)
            {
                _searchStatus.Text = error ?? "Search failed.";
                return;
            }
            _searchResults.SetEntries(root, results);
            _searchStatus.Text = results.Count == 0
                ? "No commits found."
                : $"{results.Count} commit{(results.Count == 1 ? "" : "s")}{(results.Count >= SearchLimit ? $" (first {SearchLimit} shown)" : "")}. Select one to inspect it.";
        }

        private void RunCompare()
        {
            var compare = CoreServices.Instance.Compare;
            if (_root == null || compare == null) return;
            var left = _left.Text.Trim();
            var rightText = _right.Text.Trim();
            if (left.Length == 0 || rightText.Length == 0)
            {
                _compareStatus.Text = "Pick both sides to compare.";
                return;
            }
            if (left == WorkingTree)
            {
                _compareStatus.Text = "The working tree can only be on the right side.";
                return;
            }
            var right = rightText == WorkingTree ? null : rightText;
            var root = _root;
            var version = ++_compareVersion;
            _compareStatus.Text = "Comparing…";
            _files.Items.Clear();
            _onlyLeft.Clear();
            _onlyRight.Clear();
            _compareCts?.Cancel();
            _compareCts = new CancellationTokenSource();
            CompareAsync(compare, root, left, right, version, _compareCts.Token).FileAndForget("GitLineHistory/Compare");
        }

        private async Task CompareAsync(CompareService compare, string root, string left, string? right, int version, CancellationToken ct)
        {
            await TaskScheduler.Default;
            CompareResult? result = null;
            string? error = null;
            try { result = await compare.CompareAsync(root, left, right, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e) { error = e.Message; }
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (version != _compareVersion) return;
            if (result == null)
            {
                _compareStatus.Text = error ?? "Compare failed.";
                SetCompareHeaders(null);
                return;
            }
            _comparedLeft = left;
            _comparedRight = right;
            _onlyLeft.SetEntries(root, result.OnlyLeft);
            _onlyRight.SetEntries(root, result.OnlyRight);
            foreach (var f in result.Files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)) _files.Items.Add(Ui.FileItem(f));
            SetCompareHeaders(result);
            var rightLabel = right ?? "the working tree";
            _compareStatus.Text = $"{left} → {rightLabel}: {result.Files.Count} file{(result.Files.Count == 1 ? "" : "s")} changed"
                + (right == null ? "" : $", {result.OnlyLeft.Count} commit{(result.OnlyLeft.Count == 1 ? "" : "s")} only in {left}, {result.OnlyRight.Count} only in {right}")
                + ". Double-click a file for its diff.";
            _compareTabs.SelectedItem = _filesTab;
        }

        private void SetCompareHeaders(CompareResult? r)
        {
            _filesTab.Header = r == null ? "Files" : $"Files ({r.Files.Count})";
            _onlyLeftTab.Header = r == null ? "Only in left" : $"Only in {_comparedLeft} ({r.OnlyLeft.Count})";
            _onlyRightTab.Header = r == null ? "Only in right" : $"Only in {_comparedRight ?? "right"} ({r.OnlyRight.Count})";
            _onlyRightTab.Visibility = r != null && _comparedRight == null ? Visibility.Collapsed : Visibility.Visible;
        }

        private void OpenFileDiff()
        {
            if (_root == null || _comparedLeft == null || (_files.SelectedItem as ListBoxItem)?.Tag is not ChangedFile file) return;
            if (_comparedRight == null) DiffOpener.OpenWorkingAsync(_root, file, _comparedLeft).FileAndForget("GitLineHistory/CompareDiff");
            else DiffOpener.OpenAsync(_root, file, _comparedRight, _comparedLeft).FileAndForget("GitLineHistory/CompareDiff");
        }
    }
}

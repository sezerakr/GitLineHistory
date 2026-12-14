using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.UI
{
    /// <summary>
    /// GitLens-style list of commits (history, search or compare results): one row per commit with avatar,
    /// subject and "author, 3 days ago"; expanding a commit lists the files it changed. Shared commit actions
    /// are on the right-click menu.
    /// </summary>
    internal sealed class CommitList : UserControl
    {
        private readonly ListBox _list = new ListBox();
        private readonly ObservableCollection<object> _rows = new ObservableCollection<object>();
        private List<CommitNode> _all = new List<CommitNode>();
        private CommitNode? _working;
        private string _filter = "";
        private int _version;

        public CommitList()
        {
            Ui.ThemeList(_list);
            _list.ItemsSource = _rows;
            _list.SelectionMode = SelectionMode.Single;
            VirtualizingPanel.SetScrollUnit(_list, ScrollUnit.Pixel);
            _list.SelectionChanged += (_, _) =>
            {
                if (Root != null && InspectOnSelect)
                {
                    if (SelectedNode is { IsWorking: true }) Navigator.ShowWorkingChanges(Root);
                    else if (Selected is { } entry) Navigator.ShowInInspect(Root, entry.Sha);
                }
                SelectedEntryChanged?.Invoke(this, Selected);
            };
            _list.MouseDoubleClick += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.Left || IsOnChevron(e.OriginalSource as DependencyObject)) return;
                Activate();
            };
            _list.PreviewKeyDown += OnKeyDown;
            _list.ContextMenu = BuildMenu();
            Content = _list;
        }

        /// <summary>Repository the entries belong to.</summary>
        public string? Root { get; private set; }

        /// <summary>Show the selected commit in Inspect (without focusing it).</summary>
        public bool InspectOnSelect { get; set; } = true;

        public event EventHandler<HistoryEntry?>? SelectedEntryChanged;

        /// <summary>The selected commit, or the commit of the selected file row.</summary>
        public HistoryEntry? Selected => SelectedNode?.Entry;

        public int Count => _all.Count;

        public int VisibleCount => _rows.OfType<CommitNode>().Count(n => !n.IsWorking);

        private CommitNode? SelectedNode => _list.SelectedItem switch
        {
            CommitNode c => c,
            FileNode { Parent: { } p } => p,
            MessageNode m => m.Parent,
            _ => null,
        };

        public void SetEntries(string? root, IReadOnlyList<HistoryEntry> entries, ChangedFile? workingFile = null)
        {
            _version++;
            Root = root;
            var now = DateTimeOffset.Now;
            foreach (var old in _all) old.PropertyChanged -= OnNodeChanged;
            _all = entries.Select(e => new CommitNode(e, now)).ToList();
            foreach (var node in _all) node.PropertyChanged += OnNodeChanged;
            _working = workingFile == null ? null : new CommitNode(workingFile);
            Rebuild();
        }

        public void Clear() => SetEntries(null, Array.Empty<HistoryEntry>());

        /// <summary>Keeps commits whose subject, author or SHA contains <paramref name="text"/>.</summary>
        public void SetFilter(string text)
        {
            _filter = text?.Trim() ?? "";
            Rebuild();
        }

        private void Rebuild()
        {
            var selected = _list.SelectedItem;
            _rows.Clear();
            if (_working != null && _filter.Length == 0) _rows.Add(_working);
            foreach (var node in _all.Where(Matches))
            {
                _rows.Add(node);
                if (node.IsExpanded) AddChildren(node, _rows.Count);
            }
            if (selected != null && _rows.Contains(selected)) _list.SelectedItem = selected;
        }

        private bool Matches(CommitNode n)
        {
            if (_filter.Length == 0 || n.Entry is not { } e) return true;
            return Contains(e.Subject) || Contains(e.AuthorName) || e.Sha.StartsWith(_filter, StringComparison.OrdinalIgnoreCase);
        }

        private bool Contains(string s) => s.IndexOf(_filter, StringComparison.CurrentCultureIgnoreCase) >= 0;

        private void OnNodeChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(CommitNode.IsExpanded) || sender is not CommitNode node) return;
            var index = _rows.IndexOf(node);
            if (index < 0) return;
            if (node.IsExpanded)
            {
                AddChildren(node, index + 1);
                if (node.Files == null) LoadFilesAsync(node, _version).FileAndForget("GitLineHistory/CommitFiles");
            }
            else
            {
                RemoveChildren(node);
            }
        }

        private void AddChildren(CommitNode node, int at)
        {
            if (node.Files == null)
            {
                _rows.Insert(at, new MessageNode(node, "Loading…"));
                return;
            }
            if (node.Files.Count == 0)
            {
                _rows.Insert(at, new MessageNode(node, "No file changes."));
                return;
            }
            foreach (var f in node.Files) _rows.Insert(at++, f);
        }

        private void RemoveChildren(CommitNode node)
        {
            var index = _rows.IndexOf(node);
            if (index < 0) return;
            while (index + 1 < _rows.Count && IsChildOf(_rows[index + 1], node)) _rows.RemoveAt(index + 1);
        }

        private static bool IsChildOf(object row, CommitNode node) =>
            (row is FileNode f && f.Parent == node) || (row is MessageNode m && m.Parent == node);

        private async Task LoadFilesAsync(CommitNode node, int version)
        {
            var root = Root;
            var commits = CoreServices.Instance.Commits;
            if (root == null || commits == null || node.Entry is not { } entry) return;
            await TaskScheduler.Default;
            CommitDetails? details = null;
            string? error = null;
            try { details = await commits.GetAsync(root, entry.Sha, default); }
            catch (Exception e) { error = e.Message; }
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (version != _version) return;
            if (details == null)
            {
                RemoveChildren(node);
                var at = _rows.IndexOf(node);
                if (at >= 0 && node.IsExpanded) _rows.Insert(at + 1, new MessageNode(node, "Couldn't read this commit: " + error));
                return;
            }
            node.Details = details;
            node.Files = details.Files
                .OrderByDescending(f => f.Path == entry.PathAtCommit)
                .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .Select(f => new FileNode(f, node, indent: true, highlight: f.Path == entry.PathAtCommit))
                .ToList();
            if (!node.IsExpanded) return;
            RemoveChildren(node);
            var index = _rows.IndexOf(node);
            if (index >= 0) AddChildren(node, index + 1);
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    Activate();
                    e.Handled = true;
                    break;
                case Key.Right when _list.SelectedItem is CommitNode { IsWorking: false } c:
                    if (!c.IsExpanded) c.IsExpanded = true;
                    e.Handled = true;
                    break;
                case Key.Left when _list.SelectedItem is CommitNode { IsExpanded: true } c:
                    c.IsExpanded = false;
                    e.Handled = true;
                    break;
                case Key.Left when _list.SelectedItem is FileNode { Parent: { } p }:
                    SelectRow(p);
                    e.Handled = true;
                    break;
                case Key.Left when _list.SelectedItem is MessageNode m:
                    SelectRow(m.Parent);
                    e.Handled = true;
                    break;
            }
        }

        private void SelectRow(object row)
        {
            _list.SelectedItem = row;
            if (_list.ItemContainerGenerator.ContainerFromItem(row) is ListBoxItem item) item.Focus();
        }

        /// <summary>Double-click / Enter: a commit opens its diff of the followed file (or Inspect); a file row opens that file's diff.</summary>
        private void Activate()
        {
            if (Root is not { } root) return;
            switch (_list.SelectedItem)
            {
                case CommitNode { WorkingFile: { } working }:
                    DiffOpener.OpenWorkingAsync(root, working, "HEAD").FileAndForget("GitLineHistory/WorkingDiff");
                    break;
                case CommitNode { Entry: { } e }:
                    if (e.PathAtCommit.Length > 0) OpenDiffAsync(root, e).FileAndForget("GitLineHistory/ListDiff");
                    else Navigator.ShowInInspect(root, e.Sha, activate: true);
                    break;
                case FileNode { Parent: { Entry: { } e, Details: { } d } } f:
                    DiffOpener.OpenAsync(root, f.File, e.Sha, d.Parents.Count > 0 ? d.Parents[0] : null).FileAndForget("GitLineHistory/FileDiff");
                    break;
            }
        }

        private static bool IsOnChevron(DependencyObject? source)
        {
            for (var d = source; d != null && d is not ListBoxItem; d = System.Windows.Media.VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d))
                if (d is System.Windows.Controls.Primitives.ToggleButton) return true;
            return false;
        }

        private ContextMenu BuildMenu()
        {
            var menu = new ContextMenu();
            void Item(string header, Action<string, HistoryEntry> run, Func<HistoryEntry, bool>? visible = null)
            {
                var item = new MenuItem { Header = header, Tag = visible };
                item.Click += (_, _) =>
                {
                    if (Root != null && Selected is { } e) run(Root, e);
                };
                menu.Items.Add(item);
            }

            Func<HistoryEntry, bool> hasPath = e => e.PathAtCommit.Length > 0;
            Item("Show in Inspect", (r, e) => Navigator.ShowInInspect(r, e.Sha, activate: true));
            Item("Open changes to this file", (r, e) => OpenDiffAsync(r, e).FileAndForget("GitLineHistory/ListDiff"), hasPath);
            Item("Open file at this revision", (r, e) => RevisionDocumentOpener.OpenAsync(new RepoInfo(r, e.PathAtCommit), e.Sha, e.PathAtCommit, 1).FileAndForget("GitLineHistory/OpenAtRev"), hasPath);
            Item("Blame before this change", (r, e) => RevisionDocumentOpener.OpenAsync(new RepoInfo(r, e.PathAtCommit), e.Sha + "^", e.PathAtCommit, 1).FileAndForget("GitLineHistory/BlameBeforeRow"), hasPath);
            menu.Items.Add(new Separator());
            Item("Show in Commit Graph", (r, e) => Navigator.ShowInGraph(r, e.Sha));
            Item("Compare with HEAD", (r, e) => Navigator.Compare(r, e.Sha, "HEAD"));
            Item("Compare with working tree", (r, e) => Navigator.Compare(r, e.Sha, null));
            menu.Items.Add(new Separator());
            Item("Copy SHA", (_, e) => ClipboardHelper.TrySetText(e.Sha));
            Item("Copy subject", (_, e) => ClipboardHelper.TrySetText(e.Subject));
            Item("Open commit in GitLab", (r, e) => Navigator.OpenCommitInGitLab(r, e.Sha));

            menu.Opened += (_, _) =>
            {
                var e = Selected;
                foreach (var item in menu.Items.OfType<MenuItem>())
                {
                    item.IsEnabled = e != null;
                    if (item.Tag is Func<HistoryEntry, bool> visible)
                        item.Visibility = e != null && visible(e) ? Visibility.Visible : Visibility.Collapsed;
                }
            };
            return menu;
        }

        internal static async Task OpenDiffAsync(string root, HistoryEntry entry)
        {
            var commits = CoreServices.Instance.Commits;
            if (commits == null) return;
            await TaskScheduler.Default;
            var details = await commits.GetAsync(root, entry.Sha, default);
            var file = details.Files.FirstOrDefault(f => f.Path == entry.PathAtCommit)
                       ?? new ChangedFile(ChangeKind.Modified, entry.PathAtCommit, null, null, null);
            await DiffOpener.OpenAsync(root, file, details.Sha, details.Parents.Count > 0 ? details.Parents[0] : null);
        }
    }
}

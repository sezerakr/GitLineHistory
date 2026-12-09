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
using System.Windows.Documents;
using System.Windows.Input;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Formatting;
using GitLineHistory.Core.History;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.UI
{
    /// <summary>GitLens-style Inspect: the commit of the caret line, following the editor unless pinned.</summary>
    public sealed class CommitDetailsWindow : BaseToolWindow<CommitDetailsWindow>
    {
        public const string PaneGuid = "8d7a8365-d7ca-442b-a9fd-32a8205b58b1";

        internal static InspectControl? Control { get; private set; }

        /// <summary>Request made before the (async) window content existed; consumed by <see cref="CreateAsync"/>.</summary>
        private static (string Root, string Sha)? _pending;

        public override string GetTitle(int toolWindowId) => "Git Inspect";

        public override Type PaneType => typeof(Pane);

        public override Task<FrameworkElement> CreateAsync(int toolWindowId, CancellationToken cancellationToken)
        {
            Control = new InspectControl();
            if (_pending is { } p)
            {
                _pending = null;
                Control.ShowCommit(p.Root, p.Sha);
            }
            return Task.FromResult<FrameworkElement>(Control);
        }

        /// <summary>Shows the window (loading the package if needed) with <paramref name="sha"/>.</summary>
        internal static async Task ShowCommitAsync(string repoRoot, string sha, bool activate = true)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (Control != null) Control.ShowCommit(repoRoot, sha);
            else _pending = (repoRoot, sha);
            await ToolWindowShower.ShowAsync(PaneGuid, activate);
        }

        /// <summary>Shows the uncommitted changes of <paramref name="repoRoot"/>.</summary>
        internal static async Task ShowWorkingAsync(string repoRoot, bool activate = false)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            await ToolWindowShower.ShowAsync(PaneGuid, activate);
            Control?.ShowWorking(repoRoot);
        }

        [Guid(PaneGuid)]
        internal sealed class Pane : ToolWindowPane
        {
            public Pane() => BitmapImageMoniker = KnownMonikers.Inspect;
        }
    }

    internal sealed class InspectControl : UserControl
    {
        private const string Hint = "Move the caret to a line in a file under git to see its commit.";

        private readonly ToggleButton _follow;
        private readonly ToggleButton _pin;
        private readonly TextBlock _source = Ui.Text("", muted: true);
        private readonly TextBlock _header = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        private readonly WrapPanel _links = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        private readonly TextBox _message = new TextBox
        {
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = 220,
            Margin = new Thickness(0, 0, 0, 6),
        };
        private readonly TextBlock _filesLabel = Ui.Text("Changed files", bold: true, bottom: 4);
        private readonly ListBox _files = new ListBox();

        private CommitDetails? _details;
        private string? _root;
        private string? _shownSha;
        private bool _workingMode;
        private bool _hasHead;
        private int _loadVersion;

        public InspectControl()
        {
            Ui.ThemeRoot(this);
            Ui.ThemeList(_message);
            Ui.ThemeList(_files);

            _follow = Ui.Toggle("Follow caret", true, on => { if (on) FollowCaret(); }, "Show the commit of the line under the caret as it moves");
            _pin = Ui.Toggle("Pin", false, on => { if (!on) FollowCaret(); }, "Keep showing this commit");

            var grid = new Grid { Margin = new Thickness(8) };
            for (var i = 0; i < 6; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions[5].Height = new GridLength(1, GridUnitType.Star);
            Add(grid, Ui.Toolbar(_follow, _pin, Ui.Button("Refresh", Refresh), _source), 0);
            Add(grid, _header, 1);
            Add(grid, _links, 2);
            Add(grid, _message, 3);
            Add(grid, _filesLabel, 4);
            Add(grid, _files, 5);
            Content = grid;

            _header.Text = Hint;
            _message.Visibility = Visibility.Collapsed;
            _filesLabel.Visibility = Visibility.Collapsed;
            _files.MouseDoubleClick += (_, e) => { if (e.ChangedButton == MouseButton.Left) OpenSelectedDiff(); };
            _files.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) OpenSelectedDiff(); };
            _files.ContextMenu = FileMenu();

            EditorActivity.Changed += (_, _) => { if (IsVisible && _follow.IsChecked == true && _pin.IsChecked != true) FollowCaret(); };
            IsVisibleChanged += (_, _) => { if (IsVisible && _shownSha == null && !_workingMode) FollowCaret(); };
        }

        private static void Add(Grid grid, UIElement e, int row)
        {
            Grid.SetRow(e, row);
            grid.Children.Add(e);
        }

        /// <summary>Shows a commit chosen elsewhere (history, graph, hover); the caret takes over again when it moves.</summary>
        public void ShowCommit(string root, string sha)
        {
            _source.Text = "Selected commit";
            Load(root, sha, force: true);
        }

        public void ShowWorking(string root)
        {
            _source.Text = "Selected: working changes";
            ShowWorkingChanges(root, force: true);
        }

        private void FollowCaret()
        {
            if (EditorActivity.LastView is not { } view || ActiveBlame.ForView(view) is not { } ctx)
            {
                if (_shownSha == null && !_workingMode) _header.Text = Hint;
                return;
            }
            var root = ctx.Tracker.Repo?.Root ?? ctx.Tracker.Revision?.Repo.Root;
            var name = Path.GetFileName(ctx.Tracker.Repo?.RelativePath ?? ctx.Tracker.Revision?.RelPath ?? "");
            if (root == null) return;
            _source.Text = $"Line {ctx.DocLine.LineNumber + 1} of {name}";
            var line = ctx.BlameLine;
            if (line == null) return; // blame not ready yet; BlameChanged brings us back
            if (line.Commit.IsUncommitted) ShowWorkingChanges(root);
            else Load(root, line.Commit.Sha, force: false);
        }

        private void Refresh()
        {
            if (_workingMode && _root != null) ShowWorkingChanges(_root, force: true);
            else if (_root != null && _shownSha != null) Load(_root, _shownSha, force: true);
            else FollowCaret();
        }

        private void Load(string root, string sha, bool force)
        {
            if (!force && !_workingMode && _root == root && _shownSha == sha) return;
            var version = ++_loadVersion;
            _workingMode = false;
            _root = root;
            _shownSha = sha;
            _header.Text = $"Loading {DiffOpener.Short(sha)}…";
            LoadAsync(root, sha, version).FileAndForget("GitLineHistory/Inspect");
        }

        private async Task LoadAsync(string root, string sha, int version)
        {
            var commits = CoreServices.Instance.Commits;
            if (commits == null) return;
            await TaskScheduler.Default;
            CommitDetails? details = null;
            string? error = null;
            try { details = await commits.GetAsync(root, sha, default); }
            catch (Exception e) { error = e.Message; }
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (version != _loadVersion) return;
            if (details == null)
            {
                _header.Text = error ?? "Commit not found.";
                return;
            }
            Show(details);
        }

        private void Show(CommitDetails d)
        {
            _details = d;
            var now = DateTimeOffset.Now;
            _header.Inlines.Clear();
            _header.Inlines.Add(new Run(d.Sha) { FontFamily = Ui.Mono });
            _header.Inlines.Add(new LineBreak());
            _header.Inlines.Add(new Run($"{d.AuthorName} <{d.AuthorEmail}>") { FontWeight = FontWeights.SemiBold });
            _header.Inlines.Add(new Run($", {BlameText.Absolute(d.AuthorTime)} ({RelativeDate.Format(d.AuthorTime, now)})"));
            if (d.CommitterName != d.AuthorName || d.CommitterTime != d.AuthorTime)
            {
                _header.Inlines.Add(new LineBreak());
                _header.Inlines.Add(new Run($"Committed by {d.CommitterName}, {BlameText.Absolute(d.CommitterTime)}"));
            }
            _header.Inlines.Add(new LineBreak());
            _header.Inlines.Add(new Run(d.Parents.Count == 0
                ? "Parents: none (first commit)"
                : (d.Parents.Count > 1 ? "Merge of " : "Parent: ") + string.Join(", ", d.Parents.Select(DiffOpener.Short))));

            var root = _root!;
            _links.Children.Clear();
            _links.Children.Add(Ui.Link("Show in Commit Graph", () => Navigator.ShowInGraph(root, d.Sha)));
            _links.Children.Add(Ui.Link("Compare with HEAD", () => Navigator.Compare(root, d.Sha, "HEAD")));
            _links.Children.Add(Ui.Link("Compare with working tree", () => Navigator.Compare(root, d.Sha, null)));
            _links.Children.Add(Ui.Link("Open in GitLab", () => Navigator.OpenCommitInGitLab(root, d.Sha)));
            _links.Children.Add(Ui.Link("Copy SHA", () => ClipboardHelper.TrySetText(d.Sha)));
            _links.Children.Add(Ui.Link("Copy message", () => ClipboardHelper.TrySetText(d.Message)));

            _message.Text = d.Message;
            _message.Visibility = Visibility.Visible;
            _filesLabel.Text = $"Changed files ({d.Files.Count}) — double-click for diff";
            _filesLabel.Visibility = Visibility.Visible;
            FillFiles(d.Files);
        }

        private void ShowWorkingChanges(string root, bool force = false)
        {
            if (!force && _workingMode && _root == root) return;
            var version = ++_loadVersion;
            _workingMode = true;
            _root = root;
            _shownSha = null;
            _details = null;
            _header.Text = "Uncommitted changes — loading…";
            _links.Children.Clear();
            _message.Visibility = Visibility.Collapsed;
            LoadWorkingAsync(root, version).FileAndForget("GitLineHistory/InspectWorking");
        }

        private async Task LoadWorkingAsync(string root, int version)
        {
            var status = CoreServices.Instance.Status;
            var repos = CoreServices.Instance.Repos;
            if (status == null || repos == null) return;
            await TaskScheduler.Default;
            var changes = await status.GetChangesAsync(root, default);
            var head = await repos.GetHeadAsync(root, default);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (version != _loadVersion) return;
            _hasHead = head != null;
            _header.Inlines.Clear();
            _header.Inlines.Add(new Run("Uncommitted changes") { FontWeight = FontWeights.SemiBold });
            _header.Inlines.Add(new Run($" — {changes.Count} file{(changes.Count == 1 ? "" : "s")} differ from HEAD (staged and unstaged)."));
            _links.Children.Clear();
            if (_hasHead) _links.Children.Add(Ui.Link("Compare HEAD with working tree", () => Navigator.Compare(root, "HEAD", null)));
            _filesLabel.Text = "Working tree changes — double-click for diff";
            _filesLabel.Visibility = Visibility.Visible;
            FillFiles(changes);
        }

        private void FillFiles(IReadOnlyList<ChangedFile> files)
        {
            _files.Items.Clear();
            foreach (var f in files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase))
                _files.Items.Add(Ui.FileItem(f));
        }

        private ChangedFile? SelectedFile => (_files.SelectedItem as ListBoxItem)?.Tag as ChangedFile;

        private void OpenSelectedDiff()
        {
            if (_root == null || SelectedFile is not { } file) return;
            if (_workingMode)
            {
                DiffOpener.OpenWorkingAsync(_root, file, _hasHead ? "HEAD" : null).FileAndForget("GitLineHistory/WorkingDiff");
                return;
            }
            if (_details == null) return;
            var parent = _details.Parents.Count > 0 ? _details.Parents[0] : null;
            DiffOpener.OpenAsync(_root, file, _details.Sha, parent).FileAndForget("GitLineHistory/Diff");
        }

        private ContextMenu FileMenu()
        {
            var menu = new ContextMenu();
            var diff = new MenuItem { Header = "Open diff" };
            diff.Click += (_, _) => OpenSelectedDiff();
            var open = new MenuItem { Header = "Open file at this revision" };
            open.Click += (_, _) =>
            {
                if (_root != null && _details != null && SelectedFile is { } f && f.Kind != ChangeKind.Deleted)
                    RevisionDocumentOpener.OpenAsync(new Core.Git.RepoInfo(_root, f.Path), _details.Sha, f.Path, 1).FileAndForget("GitLineHistory/InspectOpenRev");
            };
            var working = new MenuItem { Header = "Compare with working file" };
            working.Click += (_, _) =>
            {
                if (_root != null && _details != null && SelectedFile is { } f)
                    DiffOpener.OpenWorkingAsync(_root, new ChangedFile(ChangeKind.Modified, f.Path, null, null, null), _details.Sha)
                        .FileAndForget("GitLineHistory/InspectWorkingDiff");
            };
            var copy = new MenuItem { Header = "Copy path" };
            copy.Click += (_, _) => { if (SelectedFile is { } f) ClipboardHelper.TrySetText(f.Path); };
            menu.Items.Add(diff);
            menu.Items.Add(open);
            menu.Items.Add(working);
            menu.Items.Add(copy);
            menu.Opened += (_, _) =>
            {
                var commitMode = !_workingMode && _details != null;
                open.Visibility = commitMode ? Visibility.Visible : Visibility.Collapsed;
                working.Visibility = commitMode ? Visibility.Visible : Visibility.Collapsed;
            };
            return menu;
        }
    }
}

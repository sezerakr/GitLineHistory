using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Formatting;
using GitLineHistory.Core.History;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.UI
{
    public sealed class CommitDetailsWindow : BaseToolWindow<CommitDetailsWindow>
    {
        public const string PaneGuid = "8d7a8365-d7ca-442b-a9fd-32a8205b58b1";

        internal static CommitDetailsControl? Control { get; private set; }

        /// <summary>Request made before the (async) window content existed; consumed by <see cref="CreateAsync"/>.</summary>
        private static (string Root, string Sha)? _pending;

        public override string GetTitle(int toolWindowId) => "Git Commit Details";

        public override Type PaneType => typeof(Pane);

        public override Task<FrameworkElement> CreateAsync(int toolWindowId, CancellationToken cancellationToken)
        {
            Control = new CommitDetailsControl();
            if (_pending is { } p)
            {
                _pending = null;
                Control.Load(p.Root, p.Sha);
            }
            return Task.FromResult<FrameworkElement>(Control);
        }

        /// <summary>Shows the window (loading the package if needed) with <paramref name="sha"/>.</summary>
        internal static async Task ShowCommitAsync(string repoRoot, string sha, bool activate = true)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (Control != null) Control.Load(repoRoot, sha);
            else _pending = (repoRoot, sha);
            await ToolWindowShower.ShowAsync(PaneGuid, activate);
        }

        [Guid(PaneGuid)]
        internal sealed class Pane : ToolWindowPane
        {
            public Pane() => BitmapImageMoniker = KnownMonikers.Commit;
        }
    }

    /// <summary>Commit header, message and changed files; double-click a file to diff it.</summary>
    internal sealed class CommitDetailsControl : UserControl
    {
        private readonly TextBlock _header = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        private readonly TextBox _message = new TextBox
        {
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            BorderThickness = new Thickness(0),
            MaxHeight = 200,
            Margin = new Thickness(0, 0, 0, 6),
        };
        private readonly ListBox _files = new ListBox { BorderThickness = new Thickness(0) };
        private CommitDetails? _details;
        private string? _root;
        private int _loadVersion;

        public CommitDetailsControl()
        {
            Themes.SetUseVsTheme(this, true);
            _message.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            _message.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            _files.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            _files.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);

            var grid = new Grid { Margin = new Thickness(8) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(_header, 0);
            Grid.SetRow(_message, 1);
            var filesLabel = new TextBlock { Text = "Changed files (double-click for diff)", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 4) };
            Grid.SetRow(filesLabel, 2);
            Grid.SetRow(_files, 3);
            grid.Children.Add(_header);
            grid.Children.Add(_message);
            grid.Children.Add(filesLabel);
            grid.Children.Add(_files);
            Content = grid;

            _header.Text = "Hover a blamed line and choose \"Show commit details\".";
            _files.MouseDoubleClick += (_, _) => OpenSelectedDiff();
            _files.KeyDown += (_, e) => { if (e.Key == Key.Enter) OpenSelectedDiff(); };
        }

        public void Load(string repoRoot, string sha)
        {
            var version = ++_loadVersion;
            _root = repoRoot;
            _header.Text = $"Loading {DiffOpener.Short(sha)}…";
            _message.Text = "";
            _files.Items.Clear();
            LoadAsync(repoRoot, sha, version).FileAndForget("GitLineHistory/CommitDetails");
        }

        private async Task LoadAsync(string repoRoot, string sha, int version)
        {
            var commits = CoreServices.Instance.Commits;
            if (commits == null) return;
            await System.Threading.Tasks.TaskScheduler.Default;
            CommitDetails? details = null;
            string? error = null;
            try { details = await commits.GetAsync(repoRoot, sha, default); }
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
            _header.Inlines.Add(new Run(d.Sha) { FontFamily = new System.Windows.Media.FontFamily("Consolas") });
            _header.Inlines.Add(new LineBreak());
            _header.Inlines.Add(new Run($"Author: {d.AuthorName} <{d.AuthorEmail}>, {BlameText.Absolute(d.AuthorTime)} ({RelativeDate.Format(d.AuthorTime, now)})"));
            if (d.CommitterName != d.AuthorName || d.CommitterTime != d.AuthorTime)
            {
                _header.Inlines.Add(new LineBreak());
                _header.Inlines.Add(new Run($"Committer: {d.CommitterName} <{d.CommitterEmail}>, {BlameText.Absolute(d.CommitterTime)}"));
            }
            _header.Inlines.Add(new LineBreak());
            _header.Inlines.Add(new Run(d.Parents.Count == 0
                ? "Parents: none (first commit)"
                : "Parents: " + string.Join(", ", d.Parents.Select(DiffOpener.Short))));
            _message.Text = d.Message;

            _files.Items.Clear();
            foreach (var f in d.Files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase))
            {
                var counts = f.Added == null ? "binary" : $"+{f.Added} −{f.Deleted}";
                var path = f.OldPath != null ? $"{f.OldPath} → {f.Path}" : f.Path;
                _files.Items.Add(new ListBoxItem
                {
                    Content = $"{KindLetter(f.Kind)}  {path}   {counts}",
                    Tag = f,
                    ToolTip = path,
                });
            }
        }

        private void OpenSelectedDiff()
        {
            if (_details == null || _root == null || (_files.SelectedItem as ListBoxItem)?.Tag is not ChangedFile file) return;
            var parent = _details.Parents.Count > 0 ? _details.Parents[0] : null;
            DiffOpener.OpenAsync(_root, file, _details.Sha, parent).FileAndForget("GitLineHistory/Diff");
        }

        private static string KindLetter(ChangeKind k) => k switch
        {
            ChangeKind.Added => "A",
            ChangeKind.Deleted => "D",
            ChangeKind.Renamed => "R",
            ChangeKind.Copied => "C",
            ChangeKind.TypeChanged => "T",
            _ => "M",
        };
    }
}

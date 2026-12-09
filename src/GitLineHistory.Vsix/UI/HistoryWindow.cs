using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Formatting;
using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.UI
{
    public sealed class HistoryWindow : BaseToolWindow<HistoryWindow>
    {
        public const string PaneGuid = "f83521a1-d26e-4952-9fd7-80335492c887";

        internal static HistoryControl? Control { get; private set; }

        /// <summary>Request made before the (async) window content existed; consumed by <see cref="CreateAsync"/>.</summary>
        private static (RepoInfo Repo, string Title, Func<CancellationToken, Task<IReadOnlyList<HistoryEntry>>> Load)? _pending;

        public override string GetTitle(int toolWindowId) => "Git Line History";

        public override Type PaneType => typeof(Pane);

        public override Task<FrameworkElement> CreateAsync(int toolWindowId, CancellationToken cancellationToken)
        {
            Control = new HistoryControl();
            if (_pending is { } p)
            {
                _pending = null;
                Control.Load(p.Repo, p.Title, p.Load);
            }
            return Task.FromResult<FrameworkElement>(Control);
        }

        /// <summary>Shows the window and loads entries produced by <paramref name="load"/>.</summary>
        internal static async Task ShowAsync(RepoInfo repo, string title, Func<CancellationToken, Task<IReadOnlyList<HistoryEntry>>> load)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (Control != null) Control.Load(repo, title, load);
            else _pending = (repo, title, load);
            await ToolWindowShower.ShowAsync(PaneGuid, activate: true);
        }

        [Guid(PaneGuid)]
        internal sealed class Pane : ToolWindowPane
        {
            public Pane() => BitmapImageMoniker = KnownMonikers.History;
        }
    }

    internal sealed class HistoryRow
    {
        public HistoryRow(HistoryEntry e, DateTimeOffset now)
        {
            Entry = e;
            ShortSha = DiffOpener.Short(e.Sha);
            Date = RelativeDate.Format(e.AuthorTime, now);
            DateTooltip = BlameText.Absolute(e.AuthorTime);
        }

        public HistoryEntry Entry { get; }
        public string ShortSha { get; }
        public string Subject => Entry.Subject;
        public string Author => Entry.AuthorName;
        public string Date { get; }
        public string DateTooltip { get; }
    }

    /// <summary>List of commits for a file or a range of lines; selecting one shows its details.</summary>
    internal sealed class HistoryControl : UserControl
    {
        private readonly TextBlock _title = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly ListView _list = new ListView { BorderThickness = new Thickness(0) };
        private readonly MenuItem _openDiff = new MenuItem { Header = "Open diff of this file" };
        private readonly MenuItem _blameBefore = new MenuItem { Header = "Blame before this change" };
        private readonly MenuItem _copySha = new MenuItem { Header = "Copy SHA" };
        private RepoInfo? _repo;
        private int _loadVersion;

        public HistoryControl()
        {
            Themes.SetUseVsTheme(this, true);
            _list.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            _list.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);

            var grid = new GridView();
            grid.Columns.Add(Column("Commit", nameof(HistoryRow.ShortSha), 80));
            grid.Columns.Add(Column("Subject", nameof(HistoryRow.Subject), 360));
            grid.Columns.Add(Column("Author", nameof(HistoryRow.Author), 140));
            grid.Columns.Add(Column("Date", nameof(HistoryRow.Date), 110));
            _list.View = grid;
            _list.SelectionMode = SelectionMode.Single;
            _list.SelectionChanged += (_, _) => ShowSelectedCommit();

            _openDiff.Click += (_, _) => OpenSelectedDiff();
            _blameBefore.Click += (_, _) =>
            {
                if (_repo != null && Selected is { } row)
                    HoverCardActions.BlameRevisionBefore?.Invoke(_repo, row.Entry.Sha, row.Entry.PathAtCommit);
            };
            _copySha.Click += (_, _) => { if (Selected is { } row) ClipboardHelper.TrySetText(row.Entry.Sha); };
            var menu = new ContextMenu();
            menu.Items.Add(_openDiff);
            menu.Items.Add(_blameBefore);
            menu.Items.Add(_copySha);
            menu.Opened += (_, _) => _blameBefore.Visibility = HoverCardActions.BlameRevisionBefore != null ? Visibility.Visible : Visibility.Collapsed;
            _list.ContextMenu = menu;

            var dock = new DockPanel { Margin = new Thickness(8) };
            DockPanel.SetDock(_title, Dock.Top);
            dock.Children.Add(_title);
            dock.Children.Add(_list);
            Content = dock;
            _title.Text = "Use Git Line History → Show File History or Show Line History in the editor.";
        }

        private HistoryRow? Selected => _list.SelectedItem as HistoryRow;

        public void Load(RepoInfo repo, string title, Func<CancellationToken, Task<IReadOnlyList<HistoryEntry>>> load)
        {
            var version = ++_loadVersion;
            _repo = repo;
            _title.Text = $"{title} — loading…";
            _list.ItemsSource = null;
            LoadAsync(title, load, version).FileAndForget("GitLineHistory/History");
        }

        private async Task LoadAsync(string title, Func<CancellationToken, Task<IReadOnlyList<HistoryEntry>>> load, int version)
        {
            await TaskScheduler.Default;
            IReadOnlyList<HistoryEntry> entries;
            try { entries = await load(default); }
            catch (Exception e)
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (version == _loadVersion) _title.Text = $"{title} — {e.Message}";
                return;
            }
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (version != _loadVersion) return;
            var now = DateTimeOffset.Now;
            _list.ItemsSource = entries.Select(e => new HistoryRow(e, now)).ToList();
            _title.Text = $"{title} — {entries.Count} commit{(entries.Count == 1 ? "" : "s")}";
        }

        private void ShowSelectedCommit()
        {
            if (_repo != null && Selected is { } row)
                CommitDetailsWindow.ShowCommitAsync(_repo.Root, row.Entry.Sha, activate: false).FileAndForget("GitLineHistory/HistoryShowCommit");
        }

        private void OpenSelectedDiff()
        {
            if (_repo == null || Selected is not { } row) return;
            OpenDiffAsync(_repo.Root, row.Entry).FileAndForget("GitLineHistory/HistoryDiff");
        }

        private static async Task OpenDiffAsync(string root, HistoryEntry entry)
        {
            var commits = CoreServices.Instance.Commits;
            if (commits == null) return;
            await TaskScheduler.Default;
            var details = await commits.GetAsync(root, entry.Sha, default);
            var file = details.Files.FirstOrDefault(f => f.Path == entry.PathAtCommit)
                       ?? new ChangedFile(ChangeKind.Modified, entry.PathAtCommit, null, null, null);
            await DiffOpener.OpenAsync(root, file, details.Sha, details.Parents.Count > 0 ? details.Parents[0] : null);
        }

        private static GridViewColumn Column(string header, string property, double width) =>
            new GridViewColumn { Header = header, DisplayMemberBinding = new Binding(property), Width = width };
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Formatting;
using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.UI
{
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

    /// <summary>A list of commits (history, search or compare results) with the shared commit actions.</summary>
    internal sealed class CommitList : UserControl
    {
        private readonly ListView _list = new ListView();
        private List<HistoryRow> _all = new List<HistoryRow>();
        private string _filter = "";

        public CommitList()
        {
            Ui.ThemeList(_list);
            var grid = new GridView();
            grid.Columns.Add(Column("Commit", nameof(HistoryRow.ShortSha), 80));
            grid.Columns.Add(Column("Subject", nameof(HistoryRow.Subject), 380));
            grid.Columns.Add(Column("Author", nameof(HistoryRow.Author), 140));
            grid.Columns.Add(Column("Date", nameof(HistoryRow.Date), 110));
            _list.View = grid;
            _list.SelectionMode = SelectionMode.Single;
            _list.SelectionChanged += (_, _) =>
            {
                var entry = Selected;
                if (entry != null && Root != null && InspectOnSelect) Navigator.ShowInInspect(Root, entry.Sha);
                SelectedEntryChanged?.Invoke(this, entry);
            };
            _list.MouseDoubleClick += (_, e) => { if (e.ChangedButton == MouseButton.Left) Activate(); };
            _list.KeyDown += (_, e) => { if (e.Key == Key.Enter) Activate(); };
            _list.ContextMenu = BuildMenu();
            Content = _list;
        }

        /// <summary>Repository the entries belong to.</summary>
        public string? Root { get; private set; }

        /// <summary>Show the selected commit in Inspect (without focusing it).</summary>
        public bool InspectOnSelect { get; set; } = true;

        public event EventHandler<HistoryEntry?>? SelectedEntryChanged;

        public HistoryEntry? Selected => (_list.SelectedItem as HistoryRow)?.Entry;

        public int Count => _all.Count;

        public int VisibleCount => _list.Items.Count;

        public void SetEntries(string? root, IReadOnlyList<HistoryEntry> entries)
        {
            Root = root;
            var now = DateTimeOffset.Now;
            _all = entries.Select(e => new HistoryRow(e, now)).ToList();
            ApplyFilter();
        }

        public void Clear() => SetEntries(null, Array.Empty<HistoryEntry>());

        /// <summary>Keeps rows whose subject, author or SHA contains <paramref name="text"/>.</summary>
        public void SetFilter(string text)
        {
            _filter = text?.Trim() ?? "";
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            _list.ItemsSource = _filter.Length == 0
                ? _all
                : _all.Where(r => Contains(r.Subject) || Contains(r.Author) || r.Entry.Sha.StartsWith(_filter, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        private bool Contains(string s) => s.IndexOf(_filter, StringComparison.CurrentCultureIgnoreCase) >= 0;

        private void Activate()
        {
            if (Root == null || Selected is not { } e) return;
            if (e.PathAtCommit.Length > 0) OpenDiffAsync(Root, e).FileAndForget("GitLineHistory/ListDiff");
            else Navigator.ShowInInspect(Root, e.Sha, activate: true);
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

        private static GridViewColumn Column(string header, string property, double width) =>
            new GridViewColumn { Header = header, DisplayMemberBinding = new Binding(property), Width = width };
    }
}

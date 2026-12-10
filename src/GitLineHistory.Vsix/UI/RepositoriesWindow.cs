using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Formatting;
using GitLineHistory.Core.History;
using GitLineHistory.Core.Repository;
using GitLineHistory.Core.Search;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.UI
{
    /// <summary>Branches, remote branches, tags, stashes, contributors, worktrees and remotes of the current repository.</summary>
    public sealed class RepositoriesWindow : BaseToolWindow<RepositoriesWindow>
    {
        public const string PaneGuid = "d6f4b2a9-71e3-4c5d-8b0f-2e9a6c4d7b13";

        internal static RepositoriesControl? Control { get; private set; }

        public override string GetTitle(int toolWindowId) => "Git Repositories";

        public override Type PaneType => typeof(Pane);

        public override Task<FrameworkElement> CreateAsync(int toolWindowId, CancellationToken cancellationToken)
        {
            Control = new RepositoriesControl();
            return Task.FromResult<FrameworkElement>(Control);
        }

        internal static async Task ShowCurrentAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            // Becoming visible refreshes by itself; an already visible window is refreshed on request.
            if (Control?.IsVisible == true) Control.Refresh();
            await ToolWindowShower.ShowAsync(PaneGuid, activate: true);
        }

        [Guid(PaneGuid)]
        internal sealed class Pane : ToolWindowPane
        {
            public Pane() => BitmapImageMoniker = KnownMonikers.GitRepository;
        }
    }

    internal sealed class RepositoriesControl : UserControl
    {
        private readonly TextBlock _header = Ui.Text("", bold: true);
        private readonly TreeView _tree = new TreeView();
        private string? _root;
        private int _version;
        private DateTime _loadedAt = DateTime.MinValue;

        public RepositoriesControl()
        {
            Ui.ThemeRoot(this);
            Ui.ThemeList(_tree);
            var dock = new DockPanel { Margin = new Thickness(8) };
            var toolbar = Ui.Toolbar(Ui.Button("Refresh", Refresh), _header);
            DockPanel.SetDock(toolbar, Dock.Top);
            dock.Children.Add(toolbar);
            dock.Children.Add(_tree);
            Content = dock;
            _header.Text = "Open a file or solution in a git repository.";
            _tree.MouseDoubleClick += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.Left || _tree.SelectedItem is not TreeViewItem item || item.Tag is not Node node) return;
                node.Activate?.Invoke();
                e.Handled = node.Activate != null;
            };
            _tree.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter && _tree.SelectedItem is TreeViewItem { Tag: Node { Activate: { } run } }) run();
            };

            IsVisibleChanged += (_, _) =>
            {
                // Switching tabs shouldn't rebuild a big tree every time; refresh when stale.
                if (IsVisible && DateTime.UtcNow - _loadedAt > TimeSpan.FromSeconds(30)) Refresh();
            };
            EditorActivity.Changed += (_, _) =>
            {
                if (IsVisible) CheckRepoChangedAsync().FileAndForget("GitLineHistory/ReposFollow");
            };
        }

        /// <summary>A tree entry's actions.</summary>
        private sealed class Node
        {
            public Action? Activate;
            public List<(string Header, Action Run)> Menu = new List<(string, Action)>();
        }

        private async Task CheckRepoChangedAsync()
        {
            var root = await RepoContext.CurrentRootAsync();
            if (root != null && !string.Equals(root, _root, StringComparison.OrdinalIgnoreCase)) await RefreshAsync();
        }

        public void Refresh() => RefreshAsync().FileAndForget("GitLineHistory/Repos");

        private async Task RefreshAsync()
        {
            var refs = CoreServices.Instance.Refs;
            var root = await RepoContext.CurrentRootAsync();
            if (refs == null || root == null) return;
            var version = ++_version;
            _root = root;
            _header.Text = Path.GetFileName(root.TrimEnd('\\', '/')) + " — loading…";

            await TaskScheduler.Default;
            // Each section loads on its own: one slow or failing git command must not blank the whole tree.
            var failed = new List<string>();
            async Task<IReadOnlyList<T>> SectionAsync<T>(string name, Func<Task<IReadOnlyList<T>>> load)
            {
                try { return await load(); }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    lock (failed) failed.Add($"{name} ({e.Message})");
                    return Array.Empty<T>();
                }
            }
            var branchesTask = SectionAsync("branches", () => refs.GetBranchesAsync(root, default));
            var tagsTask = SectionAsync("tags", () => refs.GetTagsAsync(root, default));
            var stashesTask = SectionAsync("stashes", () => refs.GetStashesAsync(root, default));
            var peopleTask = SectionAsync("contributors", () => refs.GetContributorsAsync(root, default));
            var worktreesTask = SectionAsync("worktrees", () => refs.GetWorktreesAsync(root, default));
            var remotesTask = SectionAsync("remotes", () => refs.GetRemoteNamesAsync(root, default));
            string? current = null;
            try { current = await refs.GetCurrentBranchAsync(root, default); }
            catch (Exception e) when (e is not OutOfMemoryException) { lock (failed) failed.Add($"current branch ({e.Message})"); }
            var branches = await branchesTask;
            var tags = await tagsTask;
            var stashes = await stashesTask;
            var people = await peopleTask;
            var worktrees = await worktreesTask;
            var remotes = await remotesTask;
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (version != _version) return;

            var currentInfo = branches.FirstOrDefault(b => b.IsCurrent);
            _header.Text = Path.GetFileName(root.TrimEnd('\\', '/'))
                + (current != null ? $" — on {current}" : " — detached HEAD")
                + (currentInfo?.Upstream != null ? $"  {Track(currentInfo)} {currentInfo.Upstream}" : "");
            if (failed.Count > 0)
            {
                _header.Text += "   — couldn't load: " + string.Join(", ", failed);
                _header.ToolTip = string.Join("\n", failed);
            }
            else
            {
                _header.ToolTip = null;
            }

            _loadedAt = DateTime.UtcNow;
            var expanded = new HashSet<string>(_tree.Items.OfType<TreeViewItem>().Where(i => i.IsExpanded).Select(i => i.Header?.ToString()?.Split(' ')[0] ?? ""));
            _tree.Items.Clear();
            var now = DateTimeOffset.Now;

            var local = branches.Where(b => !b.IsRemote).OrderByDescending(b => b.IsCurrent).ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ToList();
            Group("Branches", local.Count, expanded, g => { foreach (var b in local) g.Items.Add(BranchItem(root, b, now)); }, defaultExpanded: true);

            Group("Remote", branches.Count(b => b.IsRemote), expanded, item =>
            {
                foreach (var g in branches.Where(b => b.IsRemote).GroupBy(b => b.Name.Split('/')[0]).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
                {
                    var list = g.OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ToList();
                    var remote = new TreeViewItem { Header = $"{g.Key} ({list.Count})" };
                    Lazy(remote, r => { foreach (var b in list) r.Items.Add(BranchItem(root, b, now)); });
                    item.Items.Add(remote);
                }
            });

            Group("Tags", tags.Count, expanded, g => { foreach (var t in tags) g.Items.Add(TagItem(root, t, now)); });

            Group("Stashes", stashes.Count, expanded, g => { foreach (var s in stashes) g.Items.Add(StashItem(root, s, now)); });

            Group("Contributors", people.Count, expanded, g => { foreach (var p in people) g.Items.Add(ContributorItem(root, p)); });

            Group("Worktrees", worktrees.Count, expanded, g => { foreach (var w in worktrees) g.Items.Add(WorktreeItem(w)); });

            Group("Remotes", remotes.Count, expanded, g =>
            {
                foreach (var r in remotes) g.Items.Add(Item(r, "Remote " + r + " (its URL is not shown)", new Node { Menu = { ("Copy name", () => ClipboardHelper.TrySetText(r)) } }));
            });
        }

        /// <summary>Adds a top-level group whose children are built the first time it is expanded.</summary>
        private void Group(string name, int count, HashSet<string> expanded, Action<TreeViewItem> fill, bool defaultExpanded = false)
        {
            var item = new TreeViewItem { Header = $"{name} ({count})", FontWeight = FontWeights.SemiBold };
            item.Selected += (_, e) => e.Handled = true;
            if (count > 0) Lazy(item, fill);
            item.IsExpanded = count > 0 && (expanded.Count == 0 ? defaultExpanded : expanded.Contains(name));
            _tree.Items.Add(item);
        }

        /// <summary>Builds <paramref name="item"/>'s children on first expansion, so large ref lists cost nothing until opened.</summary>
        private static void Lazy(TreeViewItem item, Action<TreeViewItem> fill)
        {
            item.Items.Add(new TreeViewItem { Header = "Loading…" });
            var filled = false;
            void Fill()
            {
                if (filled) return;
                filled = true;
                item.Items.Clear();
                fill(item);
            }
            item.Expanded += (_, e) => { if (e.OriginalSource == item) Fill(); };
            if (item.IsExpanded) Fill();
        }

        private static string Track(BranchInfo b) =>
            b.UpstreamGone ? "(upstream gone)" : b.Ahead == 0 && b.Behind == 0 ? "≡" : $"↑{b.Ahead} ↓{b.Behind}";

        private TreeViewItem BranchItem(string root, BranchInfo b, DateTimeOffset now)
        {
            var label = (b.IsCurrent ? "✓ " : "") + b.Name;
            if (!b.IsRemote && b.Upstream != null) label += $"   {Track(b)} {b.Upstream}";
            if (b.Date is { } d) label += $"   · {RelativeDate.Format(d, now)}";
            var gitLabRef = b.IsRemote && b.Name.Contains("/") ? b.Name.Substring(b.Name.IndexOf('/') + 1) : b.Name;
            var node = new Node
            {
                Activate = () => Navigator.ShowInGraph(root, b.Sha),
                Menu =
                {
                    ("Show in Commit Graph", () => Navigator.ShowInGraph(root, b.Sha)),
                    ("Show tip commit in Inspect", () => Navigator.ShowInInspect(root, b.Sha, activate: true)),
                    ("Compare with HEAD", () => Navigator.Compare(root, b.Name, "HEAD")),
                    ("Compare with working tree", () => Navigator.Compare(root, b.Name, null)),
                    ("Copy name", () => ClipboardHelper.TrySetText(b.Name)),
                    ("Open branch in GitLab", () => GitLabOpener.OpenTreeAsync(root, gitLabRef).FileAndForget("GitLineHistory/OpenBranch")),
                },
            };
            var item = Item(label, $"{b.Name}\n{b.Subject}", node);
            if (b.IsCurrent) item.FontWeight = FontWeights.SemiBold;
            return item;
        }

        private TreeViewItem TagItem(string root, TagInfo t, DateTimeOffset now)
        {
            var label = t.Name + (t.Date is { } d ? $"   · {RelativeDate.Format(d, now)}" : "") + (t.Subject.Length > 0 ? $"   — {t.Subject}" : "");
            var node = new Node
            {
                Activate = () => Navigator.ShowInGraph(root, t.Sha),
                Menu =
                {
                    ("Show in Commit Graph", () => Navigator.ShowInGraph(root, t.Sha)),
                    ("Show commit in Inspect", () => Navigator.ShowInInspect(root, t.Sha, activate: true)),
                    ("Compare with HEAD", () => Navigator.Compare(root, t.Name, "HEAD")),
                    ("Compare with working tree", () => Navigator.Compare(root, t.Name, null)),
                    ("Copy name", () => ClipboardHelper.TrySetText(t.Name)),
                    ("Open tag in GitLab", () => GitLabOpener.OpenTreeAsync(root, t.Name).FileAndForget("GitLineHistory/OpenTag")),
                },
            };
            return Item(label, t.Name, node);
        }

        private TreeViewItem StashItem(string root, StashInfo s, DateTimeOffset now)
        {
            var node = new Node
            {
                Menu =
                {
                    ("Show in Inspect", () => Navigator.ShowInInspect(root, s.Sha, activate: true)),
                    ("Compare with working tree", () => Navigator.Compare(root, s.Sha, null)),
                    ("Copy name", () => ClipboardHelper.TrySetText(s.Name)),
                },
            };
            var item = Item($"{s.Name}: {s.Message}   · {RelativeDate.Format(s.Date, now)}", "Expand to see the stashed files; double-click a file for its diff", node);
            item.Items.Add(new TreeViewItem { Header = "Loading…" });
            var loaded = false;
            item.Expanded += (_, e) =>
            {
                if (loaded || e.OriginalSource != item) return;
                loaded = true;
                LoadStashFilesAsync(root, s, item).FileAndForget("GitLineHistory/StashFiles");
            };
            return item;
        }

        private async Task LoadStashFilesAsync(string root, StashInfo s, TreeViewItem parent)
        {
            var commits = CoreServices.Instance.Commits;
            if (commits == null) return;
            await TaskScheduler.Default;
            CommitDetails? details = null;
            try { details = await commits.GetAsync(root, s.Sha, default); }
            catch (InvalidOperationException) { }
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            parent.Items.Clear();
            if (details == null)
            {
                parent.Items.Add(new TreeViewItem { Header = "Couldn't read this stash." });
                return;
            }
            var baseSha = details.Parents.Count > 0 ? details.Parents[0] : null;
            foreach (var f in details.Files.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase))
            {
                var file = f;
                var open = new Action(() => DiffOpener.OpenAsync(root, file, s.Sha, baseSha).FileAndForget("GitLineHistory/StashDiff"));
                parent.Items.Add(Item($"{Ui.KindLetter(f.Kind)}  {f.Path}", f.Path, new Node { Activate = open, Menu = { ("Open diff", open), ("Copy path", () => ClipboardHelper.TrySetText(file.Path)) } }));
            }
            if (details.Files.Count == 0) parent.Items.Add(new TreeViewItem { Header = "No tracked changes (untracked files aren't listed)." });
        }

        private TreeViewItem ContributorItem(string root, ContributorInfo p)
        {
            var node = new Node
            {
                Activate = () => SearchCompareWindow.ShowSearchAsync(root, SearchMode.Author, p.Email.Length > 0 ? p.Email : p.Name).FileAndForget("GitLineHistory/AuthorSearch"),
                Menu =
                {
                    ("Show commits by this author", () => SearchCompareWindow.ShowSearchAsync(root, SearchMode.Author, p.Email.Length > 0 ? p.Email : p.Name).FileAndForget("GitLineHistory/AuthorSearch")),
                    ("Copy name", () => ClipboardHelper.TrySetText(p.Name)),
                },
            };
            return Item($"{p.Name}   — {p.Commits} commit{(p.Commits == 1 ? "" : "s")}", p.Email, node);
        }

        private TreeViewItem WorktreeItem(WorktreeInfo w)
        {
            var label = (w.IsMain ? "(main) " : "") + w.Path + (w.Branch != null ? $"   [{w.Branch}]" : "   [detached]");
            var node = new Node
            {
                Activate = () => OpenFolder(w.Path),
                Menu =
                {
                    ("Open folder in File Explorer", () => OpenFolder(w.Path)),
                    ("Copy path", () => ClipboardHelper.TrySetText(w.Path)),
                },
            };
            return Item(label, w.Path, node);
        }

        private static void OpenFolder(string path)
        {
            if (Directory.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", "\"" + path + "\"") { UseShellExecute = true });
        }

        private static TreeViewItem Item(string header, string tooltip, Node node)
        {
            var item = new TreeViewItem { Header = header, ToolTip = tooltip, Tag = node, FontWeight = FontWeights.Normal };
            if (node.Menu.Count > 0)
            {
                var menu = new ContextMenu();
                foreach (var (text, run) in node.Menu)
                {
                    var mi = new MenuItem { Header = text };
                    mi.Click += (_, _) =>
                    {
                        try { run(); }
                        catch (Exception e) { e.Log(); }
                    };
                    menu.Items.Add(mi);
                }
                item.ContextMenu = menu;
            }
            return item;
        }
    }
}

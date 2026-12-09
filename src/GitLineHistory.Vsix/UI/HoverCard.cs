using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Blame;
using GitLineHistory.Core.Formatting;
using GitLineHistory.Core.Git;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.UI
{
    /// <summary>Commit summary card: message, author, date, SHA with copy, and action links.</summary>
    internal sealed class HoverCard : Border
    {
        public const string NotCommittedText = "This line isn't committed yet";

        public HoverCard(CommitInfo commit, RepoInfo repo, int originalLine)
        {
            Padding = new Thickness(10, 8, 10, 8);
            BorderThickness = new Thickness(1);
            MaxWidth = 560;
            SetResourceReference(BackgroundProperty, EnvironmentColors.ToolTipBrushKey);
            SetResourceReference(BorderBrushProperty, EnvironmentColors.ToolTipBorderBrushKey);
            SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ToolTipTextBrushKey);

            var stack = new StackPanel();
            Child = stack;

            if (commit.IsUncommitted)
            {
                stack.Children.Add(new TextBlock { Text = NotCommittedText });
                return;
            }

            var message = new TextBlock { Text = commit.Summary, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            stack.Children.Add(message);
            LoadFullMessageAsync(message, repo.Root, commit.Sha).FileAndForget("GitLineHistory/HoverMessage");

            stack.Children.Add(new TextBlock
            {
                Text = $"{commit.AuthorName} <{commit.AuthorEmail}>",
                Margin = new Thickness(0, 6, 0, 0),
            });
            stack.Children.Add(new TextBlock
            {
                Text = $"{BlameText.Absolute(commit.AuthorTime)}  ({RelativeDate.Format(commit.AuthorTime, DateTimeOffset.Now)})",
                Opacity = 0.8,
            });

            var shaRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            shaRow.Children.Add(new TextBlock { Text = commit.ShortSha, FontFamily = new System.Windows.Media.FontFamily("Consolas"), VerticalAlignment = VerticalAlignment.Center });
            shaRow.Children.Add(Link("Copy SHA", () => ClipboardHelper.TrySetText(commit.Sha), new Thickness(8, 0, 0, 0)));
            stack.Children.Add(shaRow);

            var links = new WrapPanel { Margin = new Thickness(0, 6, 0, 0), MaxWidth = 540 };
            if (HoverCardActions.ShowCommitDetails is { } details)
                links.Children.Add(Link("Show in Inspect", () => details(repo, commit.Sha)));
            if (HoverCardActions.OpenChanges is { } changes)
                links.Children.Add(Link("Open changes", () => changes(repo, commit)));
            if (HoverCardActions.BlameBeforeChange is { } before)
                links.Children.Add(Link("Blame before this change", () => before(repo, commit, originalLine)));
            if (HoverCardActions.OpenInGitLab is { } gitlab)
                links.Children.Add(Link("Open in GitLab", () => gitlab(repo, commit, originalLine)));
            if (HoverCardActions.ShowInGraph is { } graph)
                links.Children.Add(Link("Show in Commit Graph", () => graph(repo, commit.Sha)));
            if (links.Children.Count > 0) stack.Children.Add(links);
        }

        /// <summary>Raised after a link was used, so the popup can close.</summary>
        public event EventHandler? ActionInvoked;

        private FrameworkElement Link(string text, Action action, Thickness? margin = null)
        {
            var hyperlink = new Hyperlink(new Run(text));
            hyperlink.SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ControlLinkTextBrushKey);
            hyperlink.Click += (_, _) =>
            {
                try { action(); }
                catch (Exception e) { e.Log(); }
                ActionInvoked?.Invoke(this, EventArgs.Empty);
            };
            return new TextBlock(hyperlink) { Margin = margin ?? new Thickness(0, 0, 12, 0), Cursor = Cursors.Hand };
        }

        private static async System.Threading.Tasks.Task LoadFullMessageAsync(TextBlock target, string root, string sha)
        {
            var commits = CoreServices.Instance.Commits;
            if (commits == null) return;
            await TaskScheduler.Default;
            var full = await commits.GetMessageAsync(root, sha, default);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (!string.IsNullOrEmpty(full)) target.Text = full;
        }
    }

    /// <summary>Shows one <see cref="HoverCard"/> at a time; it stays open while the mouse is over it.</summary>
    internal sealed class HoverCardPopup
    {
        private readonly Popup _popup = new Popup { StaysOpen = true, AllowsTransparency = true, Placement = PlacementMode.Relative };
        private readonly DispatcherTimer _openTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        private readonly DispatcherTimer _closeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        private object? _key;
        private Func<HoverCard>? _pending;

        public HoverCardPopup()
        {
            _openTimer.Tick += (_, _) =>
            {
                _openTimer.Stop();
                if (_pending == null) return;
                var card = _pending();
                card.ActionInvoked += (_, _) => Close();
                card.MouseLeave += (_, _) => _closeTimer.Start();
                card.MouseEnter += (_, _) => _closeTimer.Stop();
                _popup.Child = card;
                _popup.IsOpen = true;
            };
            _closeTimer.Tick += (_, _) =>
            {
                _closeTimer.Stop();
                if (_popup.Child is UIElement c && c.IsMouseOver) return;
                Close();
            };
        }

        /// <summary>Requests the card for <paramref name="key"/> next to <paramref name="target"/> at <paramref name="offset"/>.</summary>
        public void Hover(object key, UIElement target, Point offset, Func<HoverCard> createCard)
        {
            _closeTimer.Stop();
            if (Equals(key, _key) && (_popup.IsOpen || _openTimer.IsEnabled)) return;
            Close();
            _key = key;
            _pending = createCard;
            _popup.PlacementTarget = target;
            _popup.HorizontalOffset = offset.X;
            _popup.VerticalOffset = offset.Y;
            _openTimer.Start();
        }

        public void HoverEnded()
        {
            _openTimer.Stop();
            if (_popup.IsOpen) _closeTimer.Start();
            else _key = null;
        }

        public void Close()
        {
            _openTimer.Stop();
            _closeTimer.Stop();
            _popup.IsOpen = false;
            _popup.Child = null;
            _key = null;
            _pending = null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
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
using System.Windows.Media;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Charts;
using GitLineHistory.Core.Formatting;
using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.UI
{
    /// <summary>Bubble timeline of the active file's commits: when, by whom and how big.</summary>
    public sealed class VisualHistoryWindow : BaseToolWindow<VisualHistoryWindow>
    {
        public const string PaneGuid = "c2a7d0e4-5f61-4b8e-9b3d-7e0a4c8f2d15";

        internal static VisualHistoryControl? Control { get; private set; }
        private static bool _pendingRefresh;
        private static string? _pendingPath;

        public override string GetTitle(int toolWindowId) => "Git Visual File History";

        public override Type PaneType => typeof(Pane);

        public override Task<FrameworkElement> CreateAsync(int toolWindowId, CancellationToken cancellationToken)
        {
            Control = new VisualHistoryControl();
            if (_pendingPath != null) Control.ShowFile(_pendingPath);
            else if (_pendingRefresh) Control.Refresh(unpin: true);
            _pendingRefresh = false;
            _pendingPath = null;
            return Task.FromResult<FrameworkElement>(Control);
        }

        /// <summary>Shows a file chosen outside the editor (Solution Explorer), pinned to it.</summary>
        internal static async Task ShowFileAsync(string path)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (Control != null) Control.ShowFile(path);
            else _pendingPath = path;
            await ToolWindowShower.ShowAsync(PaneGuid, activate: true);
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
            public Pane() => BitmapImageMoniker = KnownMonikers.LineChart;
        }
    }

    internal static class Palette
    {
        public static readonly Color[] Colors =
        {
            Color.FromRgb(0x4E, 0x9B, 0xE6), Color.FromRgb(0xE5, 0x53, 0x4B), Color.FromRgb(0x3F, 0xB9, 0x50), Color.FromRgb(0xD2, 0x99, 0x22),
            Color.FromRgb(0xA3, 0x71, 0xF7), Color.FromRgb(0xDB, 0x61, 0xA2), Color.FromRgb(0x39, 0xC5, 0xCF), Color.FromRgb(0xF0, 0x88, 0x3E),
        };

        public static readonly Color Others = Color.FromRgb(0x8B, 0x94, 0x9E);
        public static readonly Color Added = Color.FromRgb(0x3F, 0xB9, 0x50);
        public static readonly Color Deleted = Color.FromRgb(0xE5, 0x53, 0x4B);

        private static readonly Dictionary<Color, SolidColorBrush> Brushes = new Dictionary<Color, SolidColorBrush>();
        private static readonly Dictionary<(Color, double), Pen> Pens = new Dictionary<(Color, double), Pen>();

        public static Color Get(int index) => Colors[((index % Colors.Length) + Colors.Length) % Colors.Length];

        public static SolidColorBrush Brush(Color c, byte alpha = 255)
        {
            var key = Color.FromArgb(alpha, c.R, c.G, c.B);
            if (!Brushes.TryGetValue(key, out var b))
            {
                b = new SolidColorBrush(key);
                b.Freeze();
                Brushes[key] = b;
            }
            return b;
        }

        public static Pen Pen(Color c, double thickness = 2)
        {
            var key = (c, thickness);
            if (!Pens.TryGetValue(key, out var p))
            {
                p = new Pen(Brush(c), thickness);
                p.Freeze();
                Pens[key] = p;
            }
            return p;
        }
    }

    internal sealed class VisualHistoryControl : UserControl
    {
        private readonly ToggleButton _follow;
        private readonly ToggleButton _pin;
        private readonly List<ToggleButton> _ranges = new List<ToggleButton>();
        private readonly TextBlock _title = Ui.Text("", bold: true, bottom: 4);
        private readonly TextBlock _summary = Ui.Text("", muted: true, bottom: 4);
        private readonly TimelineChart _chart = new TimelineChart();
        private RepoInfo? _repo;
        private string? _key;
        private CancellationTokenSource? _cts;

        public VisualHistoryControl()
        {
            Ui.ThemeRoot(this);
            (_follow, _pin) = Ui.FollowAndPin("Follow the editor: show the active file", "Pin: keep showing this file", () => Refresh());

            var items = new List<UIElement> { _follow, _pin, Ui.IconButton(KnownMonikers.Refresh, "Refresh", () => Refresh(force: true)), Ui.ToolbarSeparator() };
            foreach (var (label, days) in new[] { ("All", 0), ("1 year", 365), ("6 months", 182), ("3 months", 91), ("1 month", 30) })
            {
                ToggleButton? button = null;
                button = Ui.Toggle(label, days == 0, on =>
                {
                    if (!on)
                    {
                        // Clicking the active range again keeps it: one range is always chosen.
                        if (!_ranges.Any(r => r.IsChecked == true)) button!.IsChecked = true;
                        return;
                    }
                    foreach (var other in _ranges) if (other != button) other.IsChecked = false;
                    _chart.Range = days == 0 ? (TimeSpan?)null : TimeSpan.FromDays(days);
                    UpdateSummary();
                }, days == 0 ? "Whole history" : "Only the last " + label);
                _ranges.Add(button);
                items.Add(button);
            }
            var toolbar = Ui.Toolbar(items.ToArray());
            _title.Margin = new Thickness(10, 8, 10, 0);
            _summary.Margin = new Thickness(10, 2, 10, 4);
            _chart.Margin = new Thickness(6, 4, 6, 6);
            Content = Ui.Frame(toolbar, _chart, _title, _summary);
            _title.Text = "Open a file under git, or right-click one in Solution Explorer, to see when and by whom it changed.";
            _summary.Text = "Bubble size = lines changed. Click a bubble to inspect the commit, double-click to open its diff.";

            _chart.PointClicked += p => { if (_repo != null) Navigator.ShowInInspect(_repo.Root, p.Sha); };
            _chart.PointDoubleClicked += p =>
            {
                if (_repo != null)
                    CommitList.OpenDiffAsync(_repo.Root, new HistoryEntry(p.Sha, p.AuthorName, p.Time, p.Subject, p.Path)).FileAndForget("GitLineHistory/VisualDiff");
            };

            EditorActivity.Changed += (_, _) => { if (IsVisible && _follow.IsChecked == true && _pin.IsChecked != true) Refresh(); };
            IsVisibleChanged += (_, _) => { if (IsVisible && _pin.IsChecked != true) Refresh(); };
        }

        public void Refresh(bool force = false, bool unpin = false)
        {
            if (unpin)
            {
                _pin.IsChecked = false;
                force = true;
            }
            RefreshAsync(force).FileAndForget("GitLineHistory/VisualRefresh");
        }

        /// <summary>Shows <paramref name="path"/>, pinned so the editor doesn't replace it.</summary>
        public void ShowFile(string path)
        {
            _pin.IsChecked = true;
            ShowFileAsync(path).FileAndForget("GitLineHistory/VisualShowFile");
        }

        private async Task ShowFileAsync(string path)
        {
            var service = CoreServices.Instance.VisualHistory;
            var repos = CoreServices.Instance.Repos;
            if (service == null || repos == null)
            {
                _title.Text = CoreServices.MissingGitText;
                return;
            }
            await TaskScheduler.Default;
            var repo = await repos.FindAsync(path, default);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (repo == null)
            {
                _title.Text = $"{Path.GetFileName(path)} isn't in a git repository.";
                return;
            }
            _key = repo.Root + "|" + repo.RelativePath;
            _repo = repo;
            _cts?.Cancel();
            var cts = _cts = new CancellationTokenSource();
            var name = Path.GetFileName(repo.RelativePath);
            _title.Text = $"{name} — loading…";
            await LoadAsync(service, repo, name, cts.Token);
        }

        private async Task RefreshAsync(bool force)
        {
            if (EditorActivity.LastView is not { } view || ActiveBlame.ForView(view) is not { } ctx) return;
            var service = CoreServices.Instance.VisualHistory;
            var target = service == null ? null : await HistoryTarget.ResolveAsync(ctx);
            if (target == null || service == null)
            {
                if (force) _title.Text = CoreServices.Instance.IsAvailable ? "This file isn't in a git repository." : CoreServices.MissingGitText;
                return;
            }
            var repo = target.Repo;
            var key = repo.Root + "|" + repo.RelativePath;
            if (!force && key == _key) return;
            _key = key;
            _repo = repo;
            _cts?.Cancel();
            var cts = _cts = new CancellationTokenSource();
            var name = Path.GetFileName(repo.RelativePath);
            _title.Text = $"{name} — loading…";
            await LoadAsync(service, repo, name, cts.Token);
        }

        private async Task LoadAsync(VisualHistoryService service, RepoInfo repo, string name, CancellationToken ct)
        {
            await TaskScheduler.Default;
            IReadOnlyList<TimelinePoint>? points = null;
            string? error = null;
            try { points = await service.GetAsync(repo, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception e) { error = e.Message; }
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (ct.IsCancellationRequested) return;
            _title.Text = error != null ? $"{name} — {error}" : name;
            _chart.Points = points ?? Array.Empty<TimelinePoint>();
            UpdateSummary();
        }

        private void UpdateSummary()
        {
            var range = _chart.Range;
            var now = DateTimeOffset.Now;
            var visible = _chart.Points.Where(p => range == null || p.Time >= now - range.Value).ToList();
            if (visible.Count == 0)
            {
                _summary.Text = _chart.Points.Count == 0 ? "No commits." : "No commits in this period.";
                return;
            }
            var authors = visible.Select(p => p.AuthorEmail.Length > 0 ? p.AuthorEmail.ToLowerInvariant() : "name:" + p.AuthorName).Distinct().Count();
            _summary.Text = string.Format(CultureInfo.CurrentCulture,
                "{0} commit{1} by {2} author{3}, +{4} −{5} lines. Click a bubble to inspect, double-click for its diff.",
                visible.Count, visible.Count == 1 ? "" : "s", authors, authors == 1 ? "" : "s",
                visible.Sum(p => p.Added), visible.Sum(p => p.Deleted));
        }
    }

    /// <summary>Draws a <see cref="TimelineModel"/>; hover shows a tooltip, click and double-click raise events.</summary>
    internal sealed class TimelineChart : FrameworkElement
    {
        private IReadOnlyList<TimelinePoint> _points = Array.Empty<TimelinePoint>();
        private TimeSpan? _range;
        private TimelineModel? _model;
        private PlacedBubble? _hover;
        private readonly ToolTip _tip = new ToolTip { Placement = PlacementMode.Relative };

        public TimelineChart()
        {
            ClipToBounds = true;
            Cursor = Cursors.Arrow;
            SizeChanged += (_, _) => Rebuild();
        }

        public event Action<TimelinePoint>? PointClicked;
        public event Action<TimelinePoint>? PointDoubleClicked;

        public IReadOnlyList<TimelinePoint> Points
        {
            get => _points;
            set
            {
                _points = value;
                Rebuild();
            }
        }

        public TimeSpan? Range
        {
            get => _range;
            set
            {
                _range = value;
                Rebuild();
            }
        }

        private void Rebuild()
        {
            _model = ActualWidth > 0 && ActualHeight > 0
                ? TimelineLayout.Compute(_points, DateTimeOffset.Now, _range, ActualWidth, ActualHeight)
                : null;
            _hover = null;
            InvalidateVisual();
        }

        private Brush TextBrush => (Brush)GetValue(TextElement.ForegroundProperty) ?? System.Windows.Media.Brushes.Gray;

        private FormattedText Label(string text, double size, Brush brush, bool bold = false) =>
            new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
                size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            var m = _model;
            if (m == null || m.Bubbles.Count == 0) return;
            var text = TextBrush;
            var faint = new Pen(text, 0.5) { DashStyle = DashStyles.Dot };
            faint.Freeze();
            var axis = new Pen(text, 0.8);
            axis.Freeze();

            for (var i = 0; i < m.Authors.Count; i++)
            {
                var y = m.LaneY[i];
                dc.DrawLine(faint, new Point(m.PlotLeft, y), new Point(m.PlotRight, y));
                var color = i == TimelineLayout.MaxAuthorLanes && m.Authors[i] == TimelineLayout.OthersLabel ? Palette.Others : Palette.Get(i);
                dc.DrawEllipse(Palette.Brush(color), null, new Point(10, y), 4, 4);
                var label = Label(m.Authors[i], 12, text);
                label.MaxTextWidth = m.PlotLeft - 26;
                label.MaxLineCount = 1;
                label.Trimming = TextTrimming.CharacterEllipsis;
                dc.DrawText(label, new Point(20, y - label.Height / 2));
            }

            dc.DrawLine(axis, new Point(m.PlotLeft, m.BubbleBottom), new Point(m.PlotRight, m.BubbleBottom));
            foreach (var t in m.Ticks)
            {
                dc.DrawLine(faint, new Point(t.X, m.BubbleTop), new Point(t.X, m.BarMidY + m.BarHalfHeight));
                var label = Label(t.Label, 11, text);
                dc.DrawText(label, new Point(t.X - label.Width / 2, m.TickY));
            }

            dc.DrawLine(faint, new Point(m.PlotLeft, m.BarMidY), new Point(m.PlotRight, m.BarMidY));
            foreach (var bar in m.Bars)
            {
                if (bar.AddHeight > 0)
                    dc.DrawRectangle(Palette.Brush(Palette.Added, 200), null, new Rect(bar.X - 2, m.BarMidY - bar.AddHeight, 4, bar.AddHeight));
                if (bar.DeleteHeight > 0)
                    dc.DrawRectangle(Palette.Brush(Palette.Deleted, 200), null, new Rect(bar.X - 2, m.BarMidY, 4, bar.DeleteHeight));
            }

            foreach (var b in m.Bubbles)
            {
                var color = b.AuthorIndex == TimelineLayout.MaxAuthorLanes && m.Authors[b.AuthorIndex] == TimelineLayout.OthersLabel ? Palette.Others : Palette.Get(b.AuthorIndex);
                var hovered = ReferenceEquals(b, _hover);
                dc.DrawEllipse(Palette.Brush(color, hovered ? (byte)255 : (byte)170), Palette.Pen(color, hovered ? 2.5 : 1), new Point(b.X, b.Y), b.R, b.R);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var pos = e.GetPosition(this);
            var hit = _model?.HitTest(pos.X, pos.Y);
            if (ReferenceEquals(hit, _hover)) return;
            _hover = hit;
            Cursor = hit != null ? Cursors.Hand : Cursors.Arrow;
            if (hit != null)
            {
                var p = hit.Point;
                _tip.Content = $"{p.Subject}\n{p.AuthorName}, {BlameText.Absolute(p.Time)} ({RelativeDate.Format(p.Time, DateTimeOffset.Now)})\n{DiffOpener.Short(p.Sha)}   +{p.Added} −{p.Deleted}   {p.Path}";
                _tip.PlacementTarget = this;
                _tip.HorizontalOffset = hit.X + hit.R + 6;
                _tip.VerticalOffset = hit.Y + 6;
                _tip.IsOpen = true;
            }
            else
            {
                _tip.IsOpen = false;
            }
            InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _tip.IsOpen = false;
            if (_hover == null) return;
            _hover = null;
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            var pos = e.GetPosition(this);
            if (_model?.HitTest(pos.X, pos.Y) is not { } hit) return;
            if (e.ClickCount >= 2) PointDoubleClicked?.Invoke(hit.Point);
            else PointClicked?.Invoke(hit.Point);
            e.Handled = true;
        }
    }
}

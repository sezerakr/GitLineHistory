using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using GitLineHistory.Core.Blame;
using GitLineHistory.Core.Formatting;
using GitLineHistory.Vsix.Services;
using GitLineHistory.Vsix.UI;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Formatting;
using Microsoft.VisualStudio.Utilities;

namespace GitLineHistory.Vsix.Editor
{
    [Export(typeof(IWpfTextViewMarginProvider))]
    [Name(BlameMargin.MarginName)]
    [Order(Before = PredefinedMarginNames.LineNumber)]
    [MarginContainer(PredefinedMarginNames.Left)]
    [ContentType("text")]
    [TextViewRole(PredefinedTextViewRoles.Document)]
    internal sealed class BlameMarginProvider : IWpfTextViewMarginProvider
    {
        [Import] internal CoreServices Services = null!;
        [Import] internal ITextDocumentFactoryService DocumentFactory = null!;
        [Import] internal IEditorFormatMapService FormatMapService = null!;

        public IWpfTextViewMargin CreateMargin(IWpfTextViewHost wpfTextViewHost, IWpfTextViewMargin marginContainer)
        {
            var view = wpfTextViewHost.TextView;
            var tracker = TrackerFactory.ForView(view, Services, DocumentFactory);
            var margin = new BlameMargin(view, tracker, Services, FormatMapService.GetEditorFormatMap(view));
            var popup = new HoverCardPopup();

            margin.BlockHovered += (block, blameLine, position) =>
            {
                var repo = tracker.Repo;
                if (repo == null || blameLine < 1 || blameLine > tracker.Result.Lines.Count) return;
                var line = tracker.Result.Lines[blameLine - 1];
                popup.Hover((block.StartLine, block.Commit.Sha), margin, new Point(margin.ActualWidth + 4, position.Y + 12),
                    () => new HoverCard(line.Commit, repo, line.OriginalLine));
            };
            margin.BlockHoverEnded += (_, _) => popup.HoverEnded();
            margin.BlockClicked += (block, _) =>
            {
                if (tracker.Repo != null && !block.Commit.IsUncommitted)
                    HoverCardActions.ShowCommitDetails?.Invoke(tracker.Repo, block.Commit.Sha);
            };
            view.Closed += (_, _) => popup.Close();
            return margin;
        }
    }

    /// <summary>GitLab-style blame column: one label per block of lines from the same commit, plus an age colour bar.</summary>
    internal sealed class BlameMargin : Canvas, IWpfTextViewMargin
    {
        public const string MarginName = "GitLineHistory.BlameMargin";
        private const double MarginWidth = 180;
        private const double HeatBarWidth = 3;

        private readonly IWpfTextView _view;
        private readonly DocumentBlameTracker _tracker;
        private readonly CoreServices _services;
        private readonly IEditorFormatMap _formatMap;
        private readonly List<(double Top, double Bottom, BlameBlock Block, int BlameLine)> _hitAreas = new List<(double, double, BlameBlock, int)>();
        private IReadOnlyDictionary<string, double> _heat = new Dictionary<string, double>();
        private bool _disposed;

        public BlameMargin(IWpfTextView view, DocumentBlameTracker tracker, CoreServices services, IEditorFormatMap formatMap)
        {
            _view = view;
            _tracker = tracker;
            _services = services;
            _formatMap = formatMap;
            ClipToBounds = true;
            Background = Brushes.Transparent; // receive mouse events everywhere
            Cursor = Cursors.Hand;

            _view.LayoutChanged += OnLayoutChanged;
            _tracker.BlameChanged += OnBlameChanged;
            _services.SettingsChanged += OnSettingsChanged;
            _formatMap.FormatMappingChanged += OnFormatChanged;
            VSColorTheme.ThemeChanged += OnThemeChanged;
            MouseMove += OnMouseMove;
            MouseLeave += (_, _) => BlockHoverEnded?.Invoke(this, EventArgs.Empty);
            MouseLeftButtonUp += OnMouseUp;

            RecomputeHeat();
            Redraw();
        }

        /// <summary>Mouse is over a block: the block, its first blamed line, and the position relative to the margin.</summary>
        public event Action<BlameBlock, int, Point>? BlockHovered;
        public event EventHandler? BlockHoverEnded;
        public event Action<BlameBlock, int>? BlockClicked;

        public DocumentBlameTracker Tracker => _tracker;
        public IWpfTextView View => _view;

        public FrameworkElement VisualElement => this;
        public double MarginSize => ActualWidth;
        public bool Enabled => true;

        public ITextViewMargin? GetTextViewMargin(string marginName) => marginName == MarginName ? this : null;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _view.LayoutChanged -= OnLayoutChanged;
            _tracker.BlameChanged -= OnBlameChanged;
            _services.SettingsChanged -= OnSettingsChanged;
            _formatMap.FormatMappingChanged -= OnFormatChanged;
            VSColorTheme.ThemeChanged -= OnThemeChanged;
        }

        private void OnLayoutChanged(object sender, TextViewLayoutChangedEventArgs e) => Redraw();
        private void OnSettingsChanged(object sender, EventArgs e) => Redraw();
        private void OnFormatChanged(object sender, FormatItemsEventArgs e) => Redraw();
        private void OnThemeChanged(ThemeChangedEventArgs e) => Redraw();

        private void OnBlameChanged(object sender, EventArgs e)
        {
            RecomputeHeat();
            Redraw();
        }

        private void RecomputeHeat() => _heat = HeatScale.Compute(_tracker.Result.Lines.Select(l => l.Commit));

        private bool ShouldShow => _services.Settings.MarginEnabled && _tracker.Result.Lines.Count > 0;

        private void Redraw()
        {
            if (_disposed || _view.IsClosed || _view.InLayout || _view.TextViewLines == null) return;
            Children.Clear();
            _hitAreas.Clear();

            if (!ShouldShow)
            {
                Width = 0;
                Visibility = Visibility.Collapsed;
                return;
            }
            Width = MarginWidth;
            Visibility = Visibility.Visible;

            var textBrush = ForegroundBrush("Line Number") ?? Brushes.Gray;
            var separatorBrush = textBrush.Clone();
            separatorBrush.Opacity = 0.25;
            var accent = ToMedia(VSColorTheme.GetThemedColor(EnvironmentColors.SystemHighlightColorKey));
            var background = ToMedia(VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey));
            var typeface = _view.FormattedLineSource?.DefaultTextProperties.Typeface.FontFamily ?? new FontFamily("Consolas");
            var fontSize = (_view.FormattedLineSource?.DefaultTextProperties.FontRenderingEmSize ?? 12) * 0.9;
            var now = DateTimeOffset.Now;
            var format = _services.Settings.DateFormat;
            var showHeat = _services.Settings.HeatBarEnabled;

            string? previousSha = null;
            int previousBlockStart = -1;

            foreach (var viewLine in _view.TextViewLines)
            {
                if (viewLine.VisibilityState == VisibilityState.Unattached) continue;
                var docPoint = _view.BufferGraph.MapDownToBuffer(viewLine.Start, PointTrackingMode.Positive, _tracker.Buffer, PositionAffinity.Successor);
                if (docPoint == null) { previousSha = null; continue; }
                var docLine = docPoint.Value.GetContainingLine();
                var isFirstSegment = docLine.Start == docPoint.Value;

                var blameLine = isFirstSegment ? _tracker.GetBlameLine(docLine) : null;
                var block = isFirstSegment ? _tracker.GetBlockForLine(docLine) : null;
                var top = viewLine.Top - _view.ViewportTop;

                if (blameLine == null || block == null)
                {
                    if (isFirstSegment) previousSha = null;
                    continue;
                }

                var commit = blameLine.Commit;
                var newBlock = commit.Sha != previousSha || block.StartLine != previousBlockStart;

                if (showHeat)
                {
                    _heat.TryGetValue(commit.Sha, out var heat);
                    var bar = new Rectangle
                    {
                        Width = HeatBarWidth,
                        Height = viewLine.Height,
                        Fill = new SolidColorBrush(Lerp(background, accent, 0.15 + 0.85 * heat)),
                    };
                    SetLeft(bar, 0);
                    SetTop(bar, top);
                    Children.Add(bar);
                }

                if (newBlock)
                {
                    if (block.StartLine == blameLine.FinalLine && top > 0)
                    {
                        var separator = new Rectangle { Width = MarginWidth, Height = 1, Fill = separatorBrush };
                        SetLeft(separator, 0);
                        SetTop(separator, top);
                        Children.Add(separator);
                    }

                    var label = new TextBlock
                    {
                        Text = BlameText.MarginLabel(commit, now, format),
                        Foreground = textBrush,
                        FontFamily = typeface,
                        FontSize = fontSize,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Width = MarginWidth - HeatBarWidth - 10,
                        IsHitTestVisible = false,
                    };
                    SetLeft(label, HeatBarWidth + 5);
                    SetTop(label, top + Math.Max(0, (viewLine.TextHeight - fontSize * 1.3) / 2));
                    Children.Add(label);
                }

                _hitAreas.Add((top, top + viewLine.Height, block, blameLine.FinalLine));
                previousSha = commit.Sha;
                previousBlockStart = block.StartLine;
            }
        }

        private (BlameBlock Block, int BlameLine)? HitTest(Point p)
        {
            foreach (var area in _hitAreas)
                if (p.Y >= area.Top && p.Y < area.Bottom) return (area.Block, area.BlameLine);
            return null;
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            var hit = HitTest(p);
            if (hit == null) BlockHoverEnded?.Invoke(this, EventArgs.Empty);
            else BlockHovered?.Invoke(hit.Value.Block, hit.Value.BlameLine, p);
        }

        private void OnMouseUp(object sender, MouseButtonEventArgs e)
        {
            var hit = HitTest(e.GetPosition(this));
            if (hit != null) BlockClicked?.Invoke(hit.Value.Block, hit.Value.BlameLine);
        }

        private Brush? ForegroundBrush(string key) =>
            _formatMap.GetProperties(key)[EditorFormatDefinition.ForegroundBrushId] as Brush;

        private static Color ToMedia(System.Drawing.Color c) => Color.FromArgb(c.A, c.R, c.G, c.B);

        private static Color Lerp(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            byte L(byte x, byte y) => (byte)(x + (y - x) * t);
            return Color.FromRgb(L(a.R, b.R), L(a.G, b.G), L(a.B, b.B));
        }
    }
}

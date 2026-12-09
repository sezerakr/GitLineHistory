using System;
using System.ComponentModel.Composition;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GitLineHistory.Core.Formatting;
using GitLineHistory.Vsix.Services;
using GitLineHistory.Vsix.UI;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Classification;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Text.Formatting;
using Microsoft.VisualStudio.Utilities;

namespace GitLineHistory.Vsix.Editor
{
    [Export(typeof(IWpfTextViewCreationListener))]
    [ContentType("text")]
    [TextViewRole(PredefinedTextViewRoles.Document)]
    internal sealed class InlineBlameAdornmentFactory : IWpfTextViewCreationListener
    {
        public const string LayerName = "GitLineHistory.Inline";

#pragma warning disable CS0649 // assigned by MEF
        [Export(typeof(AdornmentLayerDefinition))]
        [Name(LayerName)]
        [Order(After = PredefinedAdornmentLayers.Text)]
        public AdornmentLayerDefinition? Layer;
#pragma warning restore CS0649

        [Import] internal CoreServices Services = null!;
        [Import] internal ITextDocumentFactoryService DocumentFactory = null!;
        [Import] internal IEditorFormatMapService FormatMapService = null!;

        public void TextViewCreated(IWpfTextView textView)
        {
            var tracker = TrackerFactory.ForView(textView, Services, DocumentFactory);
            textView.Properties.GetOrCreateSingletonProperty(() =>
                new InlineBlameAdornment(textView, tracker, Services, FormatMapService.GetEditorFormatMap(textView)));
        }
    }

    internal static class TrackerFactory
    {
        /// <summary>The tracker of the view's document buffer, attached for the view's lifetime.</summary>
        public static DocumentBlameTracker ForView(ITextView view, CoreServices services, ITextDocumentFactoryService documents)
        {
            return view.Properties.GetOrCreateSingletonProperty(typeof(DocumentBlameTracker), () =>
            {
                var buffer = view.TextDataModel.DocumentBuffer;
                documents.TryGetTextDocument(buffer, out var document);
                var tracker = DocumentBlameTracker.GetOrCreate(buffer, document, services);
                tracker.AttachView();
                view.Closed += (_, _) => tracker.DetachView();
                view.GotAggregateFocus += (_, _) => tracker.OnViewFocused();
                if (view is IWpfTextView wpf) EditorActivity.Attach(wpf, tracker);
                return tracker;
            });
        }
    }

    /// <summary>Dimmed "Author, 3 days ago • Subject" after the end of the caret line.</summary>
    internal sealed class InlineBlameAdornment
    {
        private readonly IWpfTextView _view;
        private readonly DocumentBlameTracker _tracker;
        private readonly CoreServices _services;
        private readonly IEditorFormatMap _formatMap;
        private readonly IAdornmentLayer _layer;
        private readonly HoverCardPopup _popup = new HoverCardPopup();

        public InlineBlameAdornment(IWpfTextView view, DocumentBlameTracker tracker, CoreServices services, IEditorFormatMap formatMap)
        {
            _view = view;
            _tracker = tracker;
            _services = services;
            _formatMap = formatMap;
            _layer = view.GetAdornmentLayer(InlineBlameAdornmentFactory.LayerName);

            _view.Caret.PositionChanged += OnCaretMoved;
            _view.LayoutChanged += OnLayoutChanged;
            _tracker.BlameChanged += OnBlameChanged;
            _services.SettingsChanged += OnBlameChanged;
            _formatMap.FormatMappingChanged += OnFormatChanged;
            _view.Closed += OnClosed;
        }

        /// <summary>Screen area of the inline text, used by quick info to know when the mouse is over it.</summary>
        public Rect? TextBounds { get; private set; }

        private void OnCaretMoved(object sender, CaretPositionChangedEventArgs e) => Update();
        private void OnLayoutChanged(object sender, TextViewLayoutChangedEventArgs e) => Update();
        private void OnBlameChanged(object sender, EventArgs e) => Update();
        private void OnFormatChanged(object sender, FormatItemsEventArgs e) => Update();

        private void OnClosed(object sender, EventArgs e)
        {
            _view.Caret.PositionChanged -= OnCaretMoved;
            _view.LayoutChanged -= OnLayoutChanged;
            _tracker.BlameChanged -= OnBlameChanged;
            _services.SettingsChanged -= OnBlameChanged;
            _formatMap.FormatMappingChanged -= OnFormatChanged;
            _popup.Close();
        }

        private void Update()
        {
            _layer.RemoveAllAdornments();
            TextBounds = null;
            if (!_services.Settings.InlineBlameEnabled || _view.IsClosed || _view.InLayout || _view.TextViewLines == null) return;

            var docPoint = _view.Caret.Position.Point.GetPoint(_tracker.Buffer, PositionAffinity.Successor);
            if (docPoint == null) return;
            var blameLine = _tracker.GetBlameLine(docPoint.Value.GetContainingLine());
            var repo = _tracker.Repo;
            if (blameLine == null || repo == null) return;
            var commit = blameLine.Commit;

            var viewLine = _view.Caret.ContainingTextViewLine;
            if (viewLine == null || viewLine.VisibilityState == VisibilityState.Unattached) return;

            var text = BlameText.Inline(commit, DateTimeOffset.Now, _services.Settings.DateFormat);
            var block = new TextBlock
            {
                Text = text,
                FontStyle = FontStyles.Italic,
                Foreground = DimBrush(),
                FontFamily = _view.FormattedLineSource?.DefaultTextProperties.Typeface.FontFamily ?? new FontFamily("Consolas"),
                FontSize = _view.FormattedLineSource?.DefaultTextProperties.FontRenderingEmSize ?? 12,
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            var left = viewLine.TextRight + 3 * (_view.FormattedLineSource?.ColumnWidth ?? 7);
            Canvas.SetLeft(block, left);
            Canvas.SetTop(block, viewLine.TextTop);
            block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            TextBounds = new Rect(left, viewLine.Top, block.DesiredSize.Width, viewLine.Height);
            var cardOffset = new Point(left - _view.ViewportLeft, viewLine.Bottom - _view.ViewportTop + 2);
            block.MouseEnter += (_, _) => _popup.Hover((commit.Sha, blameLine.FinalLine), _view.VisualElement, cardOffset,
                () => new HoverCard(commit, repo, blameLine.OriginalLine));
            block.MouseLeave += (_, _) => _popup.HoverEnded();

            _layer.AddAdornment(AdornmentPositioningBehavior.TextRelative, viewLine.Extent, "inline-blame", block, null);
        }

        private Brush DimBrush()
        {
            var excluded = _formatMap.GetProperties("Excluded Code");
            if (excluded[EditorFormatDefinition.ForegroundBrushId] is Brush b) return b;
            var comment = _formatMap.GetProperties("Comment");
            if (comment[EditorFormatDefinition.ForegroundBrushId] is SolidColorBrush c)
                return new SolidColorBrush(c.Color) { Opacity = 0.6 };
            return new SolidColorBrush(Colors.Gray) { Opacity = 0.8 };
        }
    }
}

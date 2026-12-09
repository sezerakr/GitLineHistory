using System;
using System.Threading.Tasks;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Blame;
using GitLineHistory.Vsix.Editor;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;

namespace GitLineHistory.Vsix.Services
{
    /// <summary>The active editor's blame context at the caret.</summary>
    internal sealed record ActiveBlameContext(IWpfTextView View, DocumentBlameTracker Tracker, ITextSnapshotLine DocLine, BlameLine? BlameLine);

    internal static class ActiveBlame
    {
        public static async Task<ActiveBlameContext?> GetAsync()
        {
            var docView = await VS.Documents.GetActiveDocumentViewAsync();
            if (docView?.TextView is not IWpfTextView view) return null;
            return ForView(view);
        }

        /// <summary>The blame context at the caret of <paramref name="view"/> (UI thread).</summary>
        public static ActiveBlameContext? ForView(IWpfTextView view)
        {
            if (view.IsClosed) return null;
            if (!view.Properties.TryGetProperty(typeof(DocumentBlameTracker), out DocumentBlameTracker tracker)) return null;
            var point = view.Caret.Position.Point.GetPoint(tracker.Buffer, PositionAffinity.Successor);
            if (point == null) return null;
            var line = point.Value.GetContainingLine();
            return new ActiveBlameContext(view, tracker, line, tracker.GetBlameLine(line));
        }

        /// <summary>1-based document lines of the selection, or of the caret line when nothing is selected.</summary>
        public static (int Start, int End) SelectedLines(ActiveBlameContext ctx)
        {
            var selection = ctx.View.Selection;
            if (selection.IsEmpty) return (ctx.DocLine.LineNumber + 1, ctx.DocLine.LineNumber + 1);

            var buffer = ctx.Tracker.Buffer;
            var graph = ctx.View.BufferGraph;
            var first = graph.MapDownToBuffer(selection.Start.Position, PointTrackingMode.Positive, buffer, PositionAffinity.Successor) ?? ctx.DocLine.Start;
            var last = graph.MapDownToBuffer(selection.End.Position, PointTrackingMode.Negative, buffer, PositionAffinity.Predecessor) ?? ctx.DocLine.End;
            var startLine = first.GetContainingLine().LineNumber;
            var endLine = last.GetContainingLine();
            var endNumber = endLine.LineNumber;
            // A selection ending at column 0 doesn't include that line.
            if (last == endLine.Start && endNumber > startLine) endNumber--;
            return (startLine + 1, Math.Max(startLine, endNumber) + 1);
        }
    }
}

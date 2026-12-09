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
            if (!view.Properties.TryGetProperty(typeof(DocumentBlameTracker), out DocumentBlameTracker tracker)) return null;
            var point = view.Caret.Position.Point.GetPoint(tracker.Buffer, PositionAffinity.Successor);
            if (point == null) return null;
            var line = point.Value.GetContainingLine();
            return new ActiveBlameContext(view, tracker, line, tracker.GetBlameLine(line));
        }
    }
}

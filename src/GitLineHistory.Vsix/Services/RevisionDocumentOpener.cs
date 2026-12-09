using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading.Tasks;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Git;
using GitLineHistory.Vsix.Editor;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Text.Editor;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.Services
{
    /// <summary>Opens a read-only "file @ revision" document whose blame is computed at that revision.</summary>
    internal static class RevisionDocumentOpener
    {
        public const string NoEarlierVersionText = "No earlier version of this line";

        private static readonly ConcurrentDictionary<string, RevisionTag> Registry =
            new ConcurrentDictionary<string, RevisionTag>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The revision shown by a file this opener wrote, if any.</summary>
        public static bool TryGetTag(string? filePath, out RevisionTag tag)
        {
            tag = null!;
            return filePath != null && Registry.TryGetValue(Path.GetFullPath(filePath), out tag!);
        }

        public static async Task OpenAsync(RepoInfo repo, string revision, string relPath, int lineToReveal)
        {
            var commits = CoreServices.Instance.Commits;
            if (commits == null) return;

            await TaskScheduler.Default;
            var content = await commits.GetFileAtAsync(repo.Root, revision, relPath, default);
            if (content == null)
            {
                await VS.StatusBar.ShowMessageAsync(NoEarlierVersionText);
                return;
            }

            var shortRev = DiffOpener.Short(revision.TrimEnd('^')) + (revision.EndsWith("^", StringComparison.Ordinal) ? "^" : "");
            var name = Path.GetFileNameWithoutExtension(relPath) + " @ " + shortRev + Path.GetExtension(relPath);
            var path = Path.GetFullPath(DiffOpener.WriteTemp(Path.Combine("rev", Guid.NewGuid().ToString("N").Substring(0, 8)), name, content));
            Registry[path] = new RevisionTag(repo, revision, relPath);

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            var docView = await VS.Documents.OpenAsync(path);
            if (docView?.TextView is not IWpfTextView view) return;

            var snapshot = view.TextSnapshot;
            var lineNumber = Math.Max(0, Math.Min(snapshot.LineCount - 1, lineToReveal - 1));
            var line = snapshot.GetLineFromLineNumber(lineNumber);
            view.Caret.MoveTo(line.Start);
            view.ViewScroller.EnsureSpanVisible(new SnapshotSpan(line.Start, 0), EnsureSpanVisibleOptions.AlwaysCenter);
        }
    }
}

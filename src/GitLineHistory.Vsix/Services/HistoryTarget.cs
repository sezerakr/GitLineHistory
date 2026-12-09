using System.Threading.Tasks;
using GitLineHistory.Core.Git;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.Services
{
    /// <summary>The file whose history the history windows show.</summary>
    /// <param name="Revision">For a "file @ revision" document: history starts at that commit (null = HEAD).</param>
    internal sealed record HistoryTarget(RepoInfo Repo, string? Revision)
    {
        /// <summary>
        /// The document's repo and path, also for files too large to blame (their tracker has no Repo);
        /// for revision documents, the revision's path and commit. Null when the file isn't under git.
        /// </summary>
        public static async Task<HistoryTarget?> ResolveAsync(ActiveBlameContext ctx)
        {
            if (ctx.Tracker.Revision is { } rev) return new HistoryTarget(new RepoInfo(rev.Repo.Root, rev.RelPath), rev.Revision);
            if (ctx.Tracker.Repo is { } repo) return new HistoryTarget(repo, null);
            var path = ctx.Tracker.FilePath;
            var repos = CoreServices.Instance.Repos;
            if (string.IsNullOrEmpty(path) || repos == null) return null;
            await TaskScheduler.Default;
            var found = await repos.FindAsync(path!, default);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            return found == null ? null : new HistoryTarget(found, null);
        }
    }
}

using System.Linq;
using System.Threading.Tasks;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Blame;
using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;
using GitLineHistory.Vsix.UI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.Services
{
    /// <summary>Connects hover-card links to the features that handle them.</summary>
    internal static class FeatureRegistry
    {
        private static bool _done;

        public static void RegisterAll()
        {
            if (_done) return;
            _done = true;
            HoverCardActions.ShowCommitDetails = (repo, sha) => Navigator.ShowInInspect(repo.Root, sha, activate: true);

            HoverCardActions.BlameBeforeChange = (repo, commit, originalLine) =>
            {
                if (commit.PreviousSha == null || commit.PreviousPath == null)
                {
                    VS.StatusBar.ShowMessageAsync(RevisionDocumentOpener.NoEarlierVersionText).FireAndForget();
                    return;
                }
                RevisionDocumentOpener.OpenAsync(repo, commit.PreviousSha, commit.PreviousPath, originalLine)
                    .FileAndForget("GitLineHistory/BlameBefore");
            };

            HoverCardActions.OpenInGitLab = (repo, commit, originalLine) =>
                GitLabOpener.OpenLineAsync(repo, commit, originalLine, originalLine).FileAndForget("GitLineHistory/OpenInGitLab");

            HoverCardActions.OpenChanges = (repo, commit) =>
                OpenChangesAsync(repo, commit).FileAndForget("GitLineHistory/OpenChanges");

            HoverCardActions.ShowInGraph = (repo, sha) => Navigator.ShowInGraph(repo.Root, sha);

            HoverCardActions.BlameRevisionBefore = (repo, sha, path) =>
                RevisionDocumentOpener.OpenAsync(repo, sha + "^", path, 1).FileAndForget("GitLineHistory/BlameBeforeRow");
        }

        /// <summary>Diff of the blamed file in that commit against its first parent.</summary>
        private static async Task OpenChangesAsync(RepoInfo repo, CommitInfo commit)
        {
            var commits = CoreServices.Instance.Commits;
            if (commits == null || commit.IsUncommitted) return;
            await TaskScheduler.Default;
            var details = await commits.GetAsync(repo.Root, commit.Sha, default);
            var file = details.Files.FirstOrDefault(f => f.Path == commit.Filename)
                       ?? new ChangedFile(ChangeKind.Modified, commit.Filename, null, null, null);
            await DiffOpener.OpenAsync(repo.Root, file, details.Sha, details.Parents.Count > 0 ? details.Parents[0] : null);
        }
    }
}

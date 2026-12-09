using Community.VisualStudio.Toolkit;
using GitLineHistory.Vsix.UI;
using Microsoft.VisualStudio.Shell;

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
            HoverCardActions.ShowCommitDetails = (repo, sha) =>
                CommitDetailsWindow.ShowCommitAsync(repo.Root, sha).FileAndForget("GitLineHistory/ShowCommit");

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

            HoverCardActions.BlameRevisionBefore = (repo, sha, path) =>
                RevisionDocumentOpener.OpenAsync(repo, sha + "^", path, 1).FileAndForget("GitLineHistory/BlameBeforeRow");
        }
    }
}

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
        }
    }
}

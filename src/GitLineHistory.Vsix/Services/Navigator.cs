using System.Threading.Tasks;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Vsix.UI;
using Microsoft.VisualStudio.Shell;

namespace GitLineHistory.Vsix.Services
{
    /// <summary>Cross-window navigation, so windows don't depend on each other directly.</summary>
    internal static class Navigator
    {
        public static void ShowInInspect(string root, string sha, bool activate = false) =>
            CommitDetailsWindow.ShowCommitAsync(root, sha, activate).FileAndForget("GitLineHistory/Inspect");

        public static void ShowWorkingChanges(string root) =>
            CommitDetailsWindow.ShowWorkingAsync(root).FileAndForget("GitLineHistory/InspectWorking");

        public static void ShowInGraph(string root, string sha) =>
            GraphWindow.ShowCommitAsync(root, sha).FileAndForget("GitLineHistory/ShowInGraph");

        public static void Compare(string root, string left, string? right) =>
            SearchCompareWindow.ShowCompareAsync(root, left, right).FileAndForget("GitLineHistory/Compare");

        public static void OpenCommitInGitLab(string root, string sha) =>
            GitLabOpener.OpenCommitAsync(root, sha).FileAndForget("GitLineHistory/OpenCommit");

        public static void Status(string message) => VS.StatusBar.ShowMessageAsync(message).FireAndForget();
    }
}

using System;
using System.IO;
using System.Threading.Tasks;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Vsix.Editor;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.Services
{
    /// <summary>Which repository the repo-wide windows (graph, search, repositories) show.</summary>
    internal static class RepoContext
    {
        /// <summary>The focused document's repo, else the solution's or open folder's, else the last one used.</summary>
        public static async Task<string?> CurrentRootAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (EditorActivity.LastView is { } view
                && view.Properties.TryGetProperty(typeof(DocumentBlameTracker), out DocumentBlameTracker tracker))
            {
                var root = tracker.Repo?.Root ?? tracker.Revision?.Repo.Root;
                if (root != null) return Last = root;
            }

            var solution = await VS.Solutions.GetCurrentSolutionAsync();
            var path = solution?.FullPath;
            var repos = CoreServices.Instance.Repos;
            if (!string.IsNullOrEmpty(path) && repos != null)
            {
                // FindAsync looks at the file's folder; for an open folder, point at a file inside it.
                var probe = Directory.Exists(path) ? Path.Combine(path, "_") : path!;
                // Remember "not a repository" for a while, so following the editor doesn't run git on every caret pause.
                if (probe == _notRepoPath && DateTime.UtcNow < _notRepoUntil) return Last;
                await TaskScheduler.Default;
                var repo = await repos.FindAsync(probe, default);
                if (repo != null) return Last = repo.Root;
                _notRepoPath = probe;
                _notRepoUntil = DateTime.UtcNow.AddSeconds(30);
            }
            return Last;
        }

        public static string? Last { get; private set; }

        private static string? _notRepoPath;
        private static DateTime _notRepoUntil;
    }
}

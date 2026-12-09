using System.Diagnostics;
using System.Threading.Tasks;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Blame;
using GitLineHistory.Core.Git;
using GitLineHistory.Core.Remote;
using GitLineHistory.Vsix.UI;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.Services
{
    /// <summary>Opens a commit's version of a file on GitLab in the default browser.</summary>
    internal static class GitLabOpener
    {
        public const string NotPushedText = "This commit hasn't been pushed yet";

        /// <param name="start">First line in the commit's version of the file (blame's original line).</param>
        public static async Task OpenLineAsync(RepoInfo repo, CommitInfo commit, int start, int end)
        {
            if (commit.IsUncommitted)
            {
                await VS.StatusBar.ShowMessageAsync(HoverCard.NotCommittedText);
                return;
            }
            var push = CoreServices.Instance.Push;
            if (push == null) return;
            await TaskScheduler.Default;
            var project = await ResolveProjectAsync(repo.Root);
            if (project == null) return;
            if (!await push.IsPushedAsync(repo.Root, commit.Sha, default))
            {
                await VS.StatusBar.ShowMessageAsync(NotPushedText);
                return;
            }

            var url = GitLabUrlBuilder.LineUrl(project, commit.Sha, commit.Filename, start, end);
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }

        /// <summary>Opens the commit page.</summary>
        public static async Task OpenCommitAsync(string root, string sha)
        {
            var push = CoreServices.Instance.Push;
            if (push == null) return;
            await TaskScheduler.Default;
            var project = await ResolveProjectAsync(root);
            if (project == null) return;
            if (!await push.IsPushedAsync(root, sha, default))
            {
                await VS.StatusBar.ShowMessageAsync(NotPushedText);
                return;
            }
            Process.Start(new ProcessStartInfo(GitLabUrlBuilder.CommitUrl(project, sha)) { UseShellExecute = true });
        }

        /// <summary>Opens the files of a branch or tag (its name as GitLab knows it, without the remote prefix).</summary>
        public static async Task OpenTreeAsync(string root, string refName)
        {
            await TaskScheduler.Default;
            var project = await ResolveProjectAsync(root);
            if (project == null) return;
            Process.Start(new ProcessStartInfo(GitLabUrlBuilder.TreeUrl(project, refName)) { UseShellExecute = true });
        }

        /// <summary>The GitLab project page of the configured remote; reports on the status bar and returns null when there is none.</summary>
        private static async Task<string?> ResolveProjectAsync(string root)
        {
            var services = CoreServices.Instance;
            var push = services.Push;
            if (push == null) return null;
            var settings = services.Settings;
            var remote = await push.GetRemoteUrlAsync(root, settings.RemoteName, default);
            if (remote == null)
            {
                await VS.StatusBar.ShowMessageAsync($"Git Line History: remote '{settings.RemoteName}' not found. Set the remote name in Tools → Options → Git Line History.");
                return null;
            }
            var project = GitLabUrlBuilder.ProjectWebUrl(remote, settings.GitLabWebBaseUrl);
            if (project == null)
                await VS.StatusBar.ShowMessageAsync($"Git Line History: can't build a GitLab link from remote '{settings.RemoteName}'. Set the GitLab web base URL in Tools → Options → Git Line History.");
            return project;
        }
    }
}

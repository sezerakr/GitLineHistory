using System.Threading;
using System.Threading.Tasks;
using GitLineHistory.Core.Git;

namespace GitLineHistory.Core.Remote
{
    public sealed class PushCheck
    {
        private readonly IGitRunner _git;

        public PushCheck(IGitRunner git) => _git = git;

        /// <summary>True when a remote-tracking branch contains <paramref name="sha"/> (as of the last fetch).</summary>
        public async Task<bool> IsPushedAsync(string repoRoot, string sha, CancellationToken ct)
        {
            var r = await _git.RunAsync(repoRoot, new[] { "branch", "-r", "--contains", sha }, null, ct).ConfigureAwait(false);
            return r.Success && r.StdOut.Trim().Length > 0;
        }

        /// <summary>URL of the remote, or null when it doesn't exist.</summary>
        public async Task<string?> GetRemoteUrlAsync(string repoRoot, string remoteName, CancellationToken ct)
        {
            var r = await _git.RunAsync(repoRoot, new[] { "remote", "get-url", remoteName }, null, ct).ConfigureAwait(false);
            var url = r.StdOut.Trim();
            return r.Success && url.Length > 0 ? url : null;
        }
    }
}

using System.Threading;
using System.Threading.Tasks;
using GitLineHistory.Core.Git;

namespace GitLineHistory.Core.History
{
    public sealed class CommitDetailsService
    {
        private readonly IGitRunner _git;

        public CommitDetailsService(IGitRunner git) => _git = git;

        /// <summary>Full commit message (subject and body), or null if the commit doesn't exist.</summary>
        public async Task<string?> GetMessageAsync(string repoRoot, string sha, CancellationToken ct)
        {
            var r = await _git.RunAsync(repoRoot, new[] { "show", "-s", "--format=%B", sha, "--" }, null, ct).ConfigureAwait(false);
            return r.Success ? r.StdOut.Replace("\r\n", "\n").TrimEnd('\n') : null;
        }
    }
}

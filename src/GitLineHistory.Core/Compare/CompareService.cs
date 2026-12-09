using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;

namespace GitLineHistory.Core.Compare
{
    /// <param name="OnlyLeft">Commits reachable from the left ref but not the right.</param>
    /// <param name="OnlyRight">Commits reachable from the right ref but not the left (empty for the working tree).</param>
    /// <param name="Files">Files that differ from left to right.</param>
    public sealed record CompareResult(IReadOnlyList<HistoryEntry> OnlyLeft, IReadOnlyList<HistoryEntry> OnlyRight, IReadOnlyList<ChangedFile> Files);

    public sealed class CompareService
    {
        private const int MaxCommits = 1000;
        private readonly IGitRunner _git;

        public CompareService(IGitRunner git) => _git = git;

        /// <param name="right">A ref, or null for the working tree.</param>
        /// <exception cref="ArgumentException">A ref is unsafe or doesn't name a commit.</exception>
        public async Task<CompareResult> CompareAsync(string root, string left, string? right, CancellationToken ct)
        {
            var leftSha = await ResolveAsync(root, left, ct).ConfigureAwait(false);
            var rightSha = right == null ? null : await ResolveAsync(root, right, ct).ConfigureAwait(false);

            IReadOnlyList<HistoryEntry> onlyLeft = Array.Empty<HistoryEntry>();
            IReadOnlyList<HistoryEntry> onlyRight = Array.Empty<HistoryEntry>();
            string[] range;
            if (rightSha != null)
            {
                onlyLeft = await LogAsync(root, rightSha + ".." + leftSha, ct).ConfigureAwait(false);
                onlyRight = await LogAsync(root, leftSha + ".." + rightSha, ct).ConfigureAwait(false);
                range = new[] { leftSha, rightSha };
            }
            else
            {
                range = new[] { leftSha };
            }

            var nameStatus = await _git.RunAsync(root, Diff("--name-status", range), ct).ConfigureAwait(false);
            var numstat = await _git.RunAsync(root, Diff("--numstat", range), ct).ConfigureAwait(false);
            var files = nameStatus.Success
                ? CommitDetailsService.Combine(nameStatus.StdOut, numstat.Success ? numstat.StdOut : "")
                : new List<ChangedFile>();
            return new CompareResult(onlyLeft, onlyRight, files);
        }

        private static string[] Diff(string mode, string[] range)
        {
            var args = new List<string> { "diff", "-M", mode, "-z" };
            args.AddRange(range);
            args.Add("--");
            return args.ToArray();
        }

        private async Task<IReadOnlyList<HistoryEntry>> LogAsync(string root, string range, CancellationToken ct)
        {
            var r = await _git.RunAsync(root, new[] { "log", "--max-count=" + MaxCommits, HistoryService.Format, range, "--" }, ct).ConfigureAwait(false);
            return r.Success ? HistoryService.Parse(r.StdOut, "", _ => "") : Array.Empty<HistoryEntry>();
        }

        private async Task<string> ResolveAsync(string root, string rev, CancellationToken ct)
        {
            if (RefGuard.IsSafe(rev))
            {
                var r = await _git.RunAsync(root, new[] { "rev-parse", "--verify", "-q", rev + "^{commit}" }, ct).ConfigureAwait(false);
                var sha = r.StdOut.Trim();
                if (r.Success && sha.Length >= 40) return sha;
            }
            throw new ArgumentException("Unknown ref: " + rev);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;

namespace GitLineHistory.Core.WorkingTree
{
    /// <summary>Uncommitted changes (staged and unstaged) against HEAD, including untracked files.</summary>
    public sealed class StatusService
    {
        private readonly IGitRunner _git;

        public StatusService(IGitRunner git) => _git = git;

        public async Task<IReadOnlyList<ChangedFile>> GetChangesAsync(string root, CancellationToken ct)
        {
            var status = await _git.RunAsync(root,
                new[] { "status", "--porcelain=v1", "-z", "--untracked-files=all" }, ct).ConfigureAwait(false);
            if (!status.Success) return Array.Empty<ChangedFile>();

            var head = await _git.RunAsync(root, new[] { "rev-parse", "--verify", "-q", "HEAD" }, ct).ConfigureAwait(false);
            var counts = new Dictionary<string, (int? Added, int? Deleted)>(StringComparer.Ordinal);
            if (head.Success)
            {
                var numstat = await _git.RunAsync(root, new[] { "diff", "HEAD", "-M", "--numstat", "-z" }, ct).ConfigureAwait(false);
                if (numstat.Success) counts = CommitDetailsService.ParseNumstat(numstat.StdOut);
            }

            var result = new List<ChangedFile>();
            var parts = status.StdOut.Split('\0');
            for (var i = 0; i < parts.Length; i++)
            {
                var entry = parts[i];
                if (entry.Length < 4) continue;
                var x = entry[0];
                var y = entry[1];
                var path = entry.Substring(3);
                string? oldPath = null;
                if (x == 'R' || x == 'C') oldPath = i + 1 < parts.Length ? parts[++i] : null;

                ChangeKind kind;
                if (x == '?' && y == '?') kind = ChangeKind.Untracked;
                else if (x == '!') continue;
                else if (x == 'R') kind = ChangeKind.Renamed;
                else if (x == 'C') kind = ChangeKind.Copied;
                else if (x == 'A') kind = ChangeKind.Added;
                else if (x == 'D' || y == 'D') kind = ChangeKind.Deleted;
                else kind = ChangeKind.Modified;

                counts.TryGetValue(path, out var c);
                result.Add(new ChangedFile(kind, path, oldPath, c.Added, c.Deleted));
            }
            return result;
        }
    }
}

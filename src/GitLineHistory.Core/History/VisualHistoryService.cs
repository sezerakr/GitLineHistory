using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GitLineHistory.Core.Git;

namespace GitLineHistory.Core.History
{
    public sealed record TimelinePoint(
        string Sha, string AuthorName, string AuthorEmail, DateTimeOffset Time,
        int Added, int Deleted, string Subject, string Path);

    /// <summary>Commits of one file (following renames) with the lines each one added and deleted.</summary>
    public sealed class VisualHistoryService
    {
        private readonly IGitRunner _git;
        private readonly HistoryService _history;

        public VisualHistoryService(IGitRunner git, HistoryService history)
        {
            _git = git;
            _history = history;
        }

        public async Task<IReadOnlyList<TimelinePoint>> GetAsync(RepoInfo repo, CancellationToken ct)
        {
            var entries = await _history.FileHistoryAsync(repo, ct).ConfigureAwait(false);
            if (entries.Count == 0) return Array.Empty<TimelinePoint>();

            var r = await _git.RunAsync(repo.Root,
                new[] { "log", "--follow", "--numstat", "--format=%x1e%H%x1f%ae", "--", repo.RelativePath }, ct).ConfigureAwait(false);
            var stats = new Dictionary<string, (int Added, int Deleted, string Email)>(StringComparer.Ordinal);
            if (r.Success)
            {
                foreach (var record in r.StdOut.Replace("\r\n", "\n").Split('\x1e'))
                {
                    var lines = record.Split('\n');
                    var head = lines[0].Split('\x1f');
                    if (head.Length < 2) continue;
                    int added = 0, deleted = 0;
                    for (var i = 1; i < lines.Length; i++)
                    {
                        var f = lines[i].Split('\t');
                        if (f.Length < 3) continue;
                        if (int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var a)) added += a;
                        if (int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var d)) deleted += d;
                    }
                    stats[head[0]] = (added, deleted, head[1]);
                }
            }

            return entries.Select(e =>
            {
                stats.TryGetValue(e.Sha, out var s);
                return new TimelinePoint(e.Sha, e.AuthorName, s.Email ?? "", e.AuthorTime, s.Added, s.Deleted, e.Subject, e.PathAtCommit);
            }).ToList();
        }
    }
}

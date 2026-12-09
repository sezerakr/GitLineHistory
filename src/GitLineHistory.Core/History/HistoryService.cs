using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using GitLineHistory.Core.Git;

namespace GitLineHistory.Core.History
{
    public sealed record HistoryEntry(string Sha, string AuthorName, DateTimeOffset AuthorTime, string Subject, string PathAtCommit);

    public sealed class HistoryService
    {
        private const string Format = "--format=%x1e%H%x1f%an%x1f%aI%x1f%s";
        private readonly IGitRunner _git;

        public HistoryService(IGitRunner git) => _git = git;

        /// <summary>Commits that touched the file, newest first, following renames.</summary>
        public async Task<IReadOnlyList<HistoryEntry>> FileHistoryAsync(RepoInfo repo, CancellationToken ct)
        {
            var r = await _git.RunAsync(repo.Root,
                new[] { "log", "--follow", "--name-only", Format, "--", repo.RelativePath }, null, ct).ConfigureAwait(false);
            if (!r.Success) return Array.Empty<HistoryEntry>();

            return Parse(r.StdOut, repo.RelativePath, body =>
            {
                string? path = null;
                foreach (var line in body)
                    if (line.Length > 0) path = line;
                return path;
            });
        }

        /// <summary>Commits that changed HEAD lines <paramref name="headStart"/>..<paramref name="headEnd"/>, newest first.</summary>
        public async Task<IReadOnlyList<HistoryEntry>> LineHistoryAsync(RepoInfo repo, int headStart, int headEnd, CancellationToken ct)
        {
            var r = await _git.RunAsync(repo.Root,
                new[] { "log", $"-L{headStart},{headEnd}:{repo.RelativePath}", Format }, null, ct).ConfigureAwait(false);
            if (!r.Success) return Array.Empty<HistoryEntry>();

            return Parse(r.StdOut, repo.RelativePath, body =>
            {
                foreach (var line in body)
                    if (line.StartsWith("+++ b/", StringComparison.Ordinal))
                        return line.Substring(6).TrimEnd('\t');
                return null;
            });
        }

        private static IReadOnlyList<HistoryEntry> Parse(string output, string fallbackPath, Func<IEnumerable<string>, string?> pathFromBody)
        {
            var entries = new List<HistoryEntry>();
            foreach (var record in output.Replace("\r\n", "\n").Split('\x1e'))
            {
                if (record.Length == 0) continue;
                var lines = record.Split('\n');
                var f = lines[0].Split('\x1f');
                if (f.Length < 4) continue;
                var path = pathFromBody(Skip1(lines)) ?? fallbackPath;
                entries.Add(new HistoryEntry(f[0], f[1],
                    DateTimeOffset.Parse(f[2], CultureInfo.InvariantCulture, DateTimeStyles.None), f[3], path));
            }
            return entries;
        }

        private static IEnumerable<string> Skip1(string[] lines)
        {
            for (var i = 1; i < lines.Length; i++) yield return lines[i];
        }
    }
}

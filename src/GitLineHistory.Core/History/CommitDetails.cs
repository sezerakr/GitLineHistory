using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GitLineHistory.Core.Git;

namespace GitLineHistory.Core.History
{
    public enum ChangeKind
    {
        Added,
        Modified,
        Deleted,
        Renamed,
        Copied,
        TypeChanged,
        /// <summary>Not tracked by git yet (working tree only).</summary>
        Untracked,
    }

    /// <param name="Added">Lines added, or null for binary files.</param>
    /// <param name="Deleted">Lines deleted, or null for binary files.</param>
    public sealed record ChangedFile(ChangeKind Kind, string Path, string? OldPath, int? Added, int? Deleted);

    public sealed record CommitDetails(
        string Sha,
        IReadOnlyList<string> Parents,
        string AuthorName,
        string AuthorEmail,
        DateTimeOffset AuthorTime,
        string CommitterName,
        string CommitterEmail,
        DateTimeOffset CommitterTime,
        string Message,
        IReadOnlyList<ChangedFile> Files);

    public sealed class CommitDetailsService
    {
        private readonly IGitRunner _git;

        public CommitDetailsService(IGitRunner git) => _git = git;

        /// <summary>Full commit message (subject and body), or null if the commit doesn't exist.</summary>
        public async Task<string?> GetMessageAsync(string repoRoot, string sha, CancellationToken ct)
        {
            var r = await _git.RunAsync(repoRoot, new[] { "show", "-s", "--format=%B", sha, "--" }, ct).ConfigureAwait(false);
            return r.Success ? NormalizeMessage(r.StdOut) : null;
        }

        /// <summary>Header, message and changed files (against the first parent) of <paramref name="sha"/>.</summary>
        public async Task<CommitDetails> GetAsync(string repoRoot, string sha, CancellationToken ct)
        {
            var show = await _git.RunAsync(repoRoot,
                new[] { "show", "-s", "--format=%H%x00%P%x00%an%x00%ae%x00%aI%x00%cn%x00%ce%x00%cI%x00%B", sha, "--" },
                ct).ConfigureAwait(false);
            if (!show.Success) throw new InvalidOperationException($"Commit {sha} not found: {show.StdErr.Trim()}");

            var f = show.StdOut.Split('\0');
            var parents = f[1].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

            var range = parents.Length == 0
                ? new[] { "--root", f[0] }
                : new[] { parents[0], f[0] };
            var status = await _git.RunAsync(repoRoot,
                new[] { "diff-tree", "-r", "-M", "--no-commit-id", "--name-status", "-z" }.Concat(range).ToArray(), ct).ConfigureAwait(false);
            var numstat = await _git.RunAsync(repoRoot,
                new[] { "diff-tree", "-r", "-M", "--no-commit-id", "--numstat", "-z" }.Concat(range).ToArray(), ct).ConfigureAwait(false);

            var counts = ParseNumstat(numstat.StdOut);
            var files = ParseNameStatus(status.StdOut)
                .Select(x =>
                {
                    counts.TryGetValue(x.Path, out var c);
                    return new ChangedFile(x.Kind, x.Path, x.OldPath, c.Added, c.Deleted);
                })
                .ToList();

            return new CommitDetails(
                f[0], parents, f[2], f[3], ParseIso(f[4]), f[5], f[6], ParseIso(f[7]),
                NormalizeMessage(f.Length > 8 ? f[8] : ""), files);
        }

        /// <summary>Joins <c>--name-status -z</c> and <c>--numstat -z</c> output into changed files.</summary>
        internal static List<ChangedFile> Combine(string nameStatus, string numstat)
        {
            var counts = ParseNumstat(numstat);
            return ParseNameStatus(nameStatus)
                .Select(x =>
                {
                    counts.TryGetValue(x.Path, out var c);
                    return new ChangedFile(x.Kind, x.Path, x.OldPath, c.Added, c.Deleted);
                })
                .ToList();
        }

        /// <summary>Content of <paramref name="path"/> at <paramref name="revision"/>, or null if it doesn't exist there.</summary>
        public async Task<string?> GetFileAtAsync(string repoRoot, string revision, string path, CancellationToken ct)
        {
            var r = await _git.RunAsync(repoRoot, new[] { "show", $"{revision}:{path}" }, ct).ConfigureAwait(false);
            return r.Success ? r.StdOut : null;
        }

        private static string NormalizeMessage(string raw) => raw.Replace("\r\n", "\n").TrimEnd('\n');

        private static DateTimeOffset ParseIso(string s) =>
            DateTimeOffset.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.None);

        internal static IEnumerable<(ChangeKind Kind, string Path, string? OldPath)> ParseNameStatus(string z)
        {
            var parts = z.Split('\0');
            var i = 0;
            while (i < parts.Length && parts[i].Length > 0)
            {
                var code = parts[i++];
                switch (code[0])
                {
                    case 'R':
                    case 'C':
                        var oldPath = parts[i++];
                        var newPath = parts[i++];
                        yield return (code[0] == 'R' ? ChangeKind.Renamed : ChangeKind.Copied, newPath, oldPath);
                        break;
                    default:
                        yield return (code[0] switch
                        {
                            'A' => ChangeKind.Added,
                            'D' => ChangeKind.Deleted,
                            'T' => ChangeKind.TypeChanged,
                            _ => ChangeKind.Modified,
                        }, parts[i++], null);
                        break;
                }
            }
        }

        /// <summary>Maps new path to (added, deleted); binary files map to (null, null).</summary>
        internal static Dictionary<string, (int? Added, int? Deleted)> ParseNumstat(string z)
        {
            var result = new Dictionary<string, (int?, int?)>(StringComparer.Ordinal);
            var parts = z.Split('\0');
            var i = 0;
            while (i < parts.Length && parts[i].Length > 0)
            {
                // "<added>\t<deleted>\t<path>" or, for renames, "<added>\t<deleted>\t" followed by old and new path entries.
                var fields = parts[i++].Split('\t');
                var added = ParseCount(fields[0]);
                var deleted = ParseCount(fields[1]);
                string path;
                if (fields.Length > 2 && fields[2].Length > 0)
                {
                    path = fields[2];
                }
                else
                {
                    i++; // old path
                    path = parts[i++];
                }
                result[path] = (added, deleted);
            }
            return result;
        }

        private static int? ParseCount(string s) =>
            int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : (int?)null;
    }
}

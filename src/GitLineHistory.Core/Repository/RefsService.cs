using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using GitLineHistory.Core.Git;

namespace GitLineHistory.Core.Repository
{
    public sealed record BranchInfo(
        string Name, string Sha, bool IsCurrent, bool IsRemote, string? Upstream,
        int Ahead, int Behind, bool UpstreamGone, DateTimeOffset? Date, string Subject);

    public sealed record TagInfo(string Name, string Sha, DateTimeOffset? Date, string Subject);

    public sealed record StashInfo(string Name, string Sha, DateTimeOffset Date, string Message);

    public sealed record ContributorInfo(string Name, string Email, int Commits);

    public sealed record WorktreeInfo(string Path, string? Branch, string? Sha, bool IsMain);

    /// <summary>Branches, tags, stashes, contributors, worktrees and remote names of a repository (read-only).</summary>
    public sealed class RefsService
    {
        private const string RefFormat =
            "--format=%(refname)%1f%(objectname)%1f%(*objectname)%1f%(upstream:short)%1f%(upstream:track,nobracket)%1f%(creatordate:iso-strict)%1f%(HEAD)%1f%(contents:subject)";

        private static readonly Regex Ahead = new Regex(@"ahead (\d+)", RegexOptions.CultureInvariant);
        private static readonly Regex Behind = new Regex(@"behind (\d+)", RegexOptions.CultureInvariant);
        private static readonly Regex Shortlog = new Regex(@"^\s*(\d+)\t(.*?)\s*<([^>]*)>\s*$", RegexOptions.CultureInvariant);

        private readonly IGitRunner _git;

        public RefsService(IGitRunner git) => _git = git;

        public async Task<IReadOnlyList<BranchInfo>> GetBranchesAsync(string root, CancellationToken ct)
        {
            var refs = await ForEachRefAsync(root, new[] { "refs/heads", "refs/remotes" }, ct).ConfigureAwait(false);
            var result = new List<BranchInfo>();
            foreach (var f in refs)
            {
                var isRemote = f[0].StartsWith("refs/remotes/", StringComparison.Ordinal);
                var name = isRemote ? f[0].Substring("refs/remotes/".Length) : f[0].Substring("refs/heads/".Length);
                if (isRemote && (name.EndsWith("/HEAD", StringComparison.Ordinal) || !name.Contains("/"))) continue;
                var track = f[4];
                result.Add(new BranchInfo(
                    name, f[1], f[6] == "*", isRemote, f[3].Length > 0 ? f[3] : null,
                    Count(Ahead, track), Count(Behind, track), track == "gone",
                    ParseDate(f[5]), f[7]));
            }
            return result;
        }

        public async Task<IReadOnlyList<TagInfo>> GetTagsAsync(string root, CancellationToken ct)
        {
            var refs = await ForEachRefAsync(root, new[] { "refs/tags" }, ct).ConfigureAwait(false);
            return refs
                .Select(f => new TagInfo(f[0].Substring("refs/tags/".Length), f[2].Length > 0 ? f[2] : f[1], ParseDate(f[5]), f[7]))
                .OrderByDescending(t => t.Date ?? DateTimeOffset.MinValue)
                .ThenBy(t => t.Name, StringComparer.Ordinal)
                .ToList();
        }

        public async Task<IReadOnlyList<StashInfo>> GetStashesAsync(string root, CancellationToken ct)
        {
            var r = await _git.RunAsync(root, new[] { "stash", "list", "--format=%gd%x1f%H%x1f%aI%x1f%gs" }, ct).ConfigureAwait(false);
            if (!r.Success) return Array.Empty<StashInfo>();
            var result = new List<StashInfo>();
            foreach (var line in Lines(r.StdOut))
            {
                var f = line.Split('\x1f');
                if (f.Length < 4) continue;
                result.Add(new StashInfo(f[0], f[1], ParseDate(f[2]) ?? DateTimeOffset.MinValue, f[3]));
            }
            return result;
        }

        public async Task<IReadOnlyList<ContributorInfo>> GetContributorsAsync(string root, CancellationToken ct)
        {
            var r = await _git.RunAsync(root, new[] { "shortlog", "-sne", "HEAD", "--" }, ct).ConfigureAwait(false);
            if (!r.Success) return Array.Empty<ContributorInfo>();
            var result = new List<ContributorInfo>();
            foreach (var line in Lines(r.StdOut))
            {
                var m = Shortlog.Match(line);
                if (m.Success)
                    result.Add(new ContributorInfo(m.Groups[2].Value, m.Groups[3].Value,
                        int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)));
            }
            return result.OrderByDescending(c => c.Commits).ThenBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public async Task<IReadOnlyList<WorktreeInfo>> GetWorktreesAsync(string root, CancellationToken ct)
        {
            var r = await _git.RunAsync(root, new[] { "worktree", "list", "--porcelain" }, ct).ConfigureAwait(false);
            if (!r.Success) return Array.Empty<WorktreeInfo>();
            var result = new List<WorktreeInfo>();
            string? path = null, branch = null, sha = null;
            void Flush()
            {
                if (path != null) result.Add(new WorktreeInfo(path, branch, sha, result.Count == 0));
                path = branch = sha = null;
            }
            foreach (var line in r.StdOut.Replace("\r", "").Split('\n'))
            {
                if (line.Length == 0) { Flush(); continue; }
                if (line.StartsWith("worktree ", StringComparison.Ordinal)) path = NormalizePath(line.Substring(9));
                else if (line.StartsWith("HEAD ", StringComparison.Ordinal)) sha = line.Substring(5);
                else if (line.StartsWith("branch refs/heads/", StringComparison.Ordinal)) branch = line.Substring("branch refs/heads/".Length);
            }
            Flush();
            return result;
        }

        public async Task<IReadOnlyList<string>> GetRemoteNamesAsync(string root, CancellationToken ct)
        {
            var r = await _git.RunAsync(root, new[] { "remote" }, ct).ConfigureAwait(false);
            return r.Success ? Lines(r.StdOut).ToList() : (IReadOnlyList<string>)Array.Empty<string>();
        }

        /// <summary>Short name of the checked-out branch, or null when HEAD is detached.</summary>
        public async Task<string?> GetCurrentBranchAsync(string root, CancellationToken ct)
        {
            var r = await _git.RunAsync(root, new[] { "symbolic-ref", "-q", "--short", "HEAD" }, ct).ConfigureAwait(false);
            var name = r.StdOut.Trim();
            return r.Success && name.Length > 0 ? name : null;
        }

        private async Task<List<string[]>> ForEachRefAsync(string root, string[] patterns, CancellationToken ct)
        {
            var r = await _git.RunAsync(root, new[] { "for-each-ref", RefFormat }.Concat(patterns).ToArray(), ct).ConfigureAwait(false);
            var result = new List<string[]>();
            if (!r.Success) return result;
            foreach (var line in Lines(r.StdOut))
            {
                var f = line.Split('\x1f');
                if (f.Length >= 8) result.Add(f);
            }
            return result;
        }

        private static IEnumerable<string> Lines(string s) =>
            s.Replace("\r", "").Split('\n').Where(l => l.Length > 0);

        private static int Count(Regex re, string track)
        {
            var m = re.Match(track);
            return m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        }

        private static DateTimeOffset? ParseDate(string s) =>
            DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateTimeOffset?)null;

        private static string NormalizePath(string p)
        {
            try { return Path.GetFullPath(p); }
            catch (ArgumentException) { return p; }
            catch (NotSupportedException) { return p; }
        }
    }
}

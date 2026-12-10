using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using GitLineHistory.Core.Git;

namespace GitLineHistory.Core.Graph
{
    public enum RefKind
    {
        /// <summary>HEAD with a branch checked out (that branch follows in the list).</summary>
        Head,
        /// <summary>HEAD pointing straight at a commit.</summary>
        DetachedHead,
        LocalBranch,
        RemoteBranch,
        Tag,
    }

    public sealed record GitRef(string Name, RefKind Kind);

    public sealed record GraphCommit(
        string Sha,
        IReadOnlyList<string> Parents,
        string AuthorName,
        string AuthorEmail,
        DateTimeOffset AuthorTime,
        string Subject,
        IReadOnlyList<GitRef> Refs);

    /// <summary>Pages of commits in topological order, with parents and ref decorations, for the commit graph.</summary>
    public sealed class GraphService
    {
        internal static readonly string[] AllRefs = { "--branches", "--remotes", "--tags", "HEAD" };

        private readonly IGitRunner _git;

        public GraphService(IGitRunner git) => _git = git;

        public async Task<IReadOnlyList<GraphCommit>> GetPageAsync(string root, bool allBranches, int skip, int count, CancellationToken ct)
        {
            var args = new List<string> { "log" };
            if (allBranches)
            {
                // Branches, remote branches, tags and HEAD only: not the stash, notes or refs/original backups.
                args.AddRange(AllRefs);
            }
            else
            {
                args.Add("HEAD");
            }
            args.AddRange(new[]
            {
                "--topo-order", "--decorate=full",
                "--skip=" + skip.ToString(CultureInfo.InvariantCulture),
                "--max-count=" + count.ToString(CultureInfo.InvariantCulture),
                "--format=%x1e%H%x1f%P%x1f%an%x1f%ae%x1f%aI%x1f%D%x1f%s",
                "--",
            });

            var r = await _git.RunAsync(root, args, ct).ConfigureAwait(false);
            if (!r.Success) return Array.Empty<GraphCommit>();

            var result = new List<GraphCommit>();
            foreach (var record in r.StdOut.Split('\x1e'))
            {
                var f = record.TrimEnd('\r', '\n').Split('\x1f');
                if (f.Length < 7) continue;
                result.Add(new GraphCommit(
                    f[0],
                    f[1].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries),
                    f[2],
                    f[3],
                    DateTimeOffset.Parse(f[4], CultureInfo.InvariantCulture, DateTimeStyles.None),
                    string.Join("\x1f", f, 6, f.Length - 6),
                    ParseDecorations(f[5])));
            }
            return result;
        }

        /// <summary>Parses a full <c>%D</c> decoration list; remote HEAD pointers and the stash are left out.</summary>
        public static IReadOnlyList<GitRef> ParseDecorations(string decorations)
        {
            var refs = new List<GitRef>();
            foreach (var raw in decorations.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries))
            {
                var d = raw.Trim();
                if (d == "HEAD")
                {
                    refs.Add(new GitRef("HEAD", RefKind.DetachedHead));
                    continue;
                }
                if (d.StartsWith("HEAD -> ", StringComparison.Ordinal))
                {
                    refs.Add(new GitRef("HEAD", RefKind.Head));
                    d = d.Substring("HEAD -> ".Length);
                }
                if (d.StartsWith("tag: ", StringComparison.Ordinal)) d = d.Substring("tag: ".Length);

                if (d.StartsWith("refs/heads/", StringComparison.Ordinal))
                    refs.Add(new GitRef(d.Substring("refs/heads/".Length), RefKind.LocalBranch));
                else if (d.StartsWith("refs/tags/", StringComparison.Ordinal))
                    refs.Add(new GitRef(d.Substring("refs/tags/".Length), RefKind.Tag));
                else if (d.StartsWith("refs/remotes/", StringComparison.Ordinal) && !d.EndsWith("/HEAD", StringComparison.Ordinal))
                    refs.Add(new GitRef(d.Substring("refs/remotes/".Length), RefKind.RemoteBranch));
            }
            return refs;
        }
    }
}

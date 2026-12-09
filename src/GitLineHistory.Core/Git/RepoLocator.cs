using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GitLineHistory.Core.Git
{
    /// <param name="Root">Full path of the working tree root.</param>
    /// <param name="RelativePath">Path of the file inside the repo, '/'-separated.</param>
    public sealed record RepoInfo(string Root, string RelativePath);

    public sealed class RepoLocator
    {
        private readonly IGitRunner _git;
        private readonly ConcurrentDictionary<string, (string Root, string Prefix)> _byDirectory =
            new ConcurrentDictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);

        public RepoLocator(IGitRunner git) => _git = git;

        /// <summary>The repo containing <paramref name="filePath"/> (innermost), or null when it is not in a repo.</summary>
        public async Task<RepoInfo?> FindAsync(string filePath, CancellationToken ct)
        {
            var full = Path.GetFullPath(filePath);
            var dir = Path.GetDirectoryName(full);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;

            if (!_byDirectory.TryGetValue(dir, out var entry))
            {
                var r = await _git.RunAsync(dir, new[] { "rev-parse", "--show-toplevel", "--show-prefix" }, null, ct).ConfigureAwait(false);
                if (!r.Success) return null;
                var lines = r.StdOut.Replace("\r", "").Split('\n');
                if (lines.Length < 1 || lines[0].Length == 0) return null;
                entry = (Path.GetFullPath(lines[0]), lines.Length > 1 ? lines[1] : "");
                _byDirectory[dir] = entry;
            }

            return new RepoInfo(entry.Root, entry.Prefix + Path.GetFileName(full));
        }

        /// <summary>Full SHA of HEAD, or null for an unborn branch or on error.</summary>
        public async Task<string?> GetHeadAsync(string root, CancellationToken ct)
        {
            var r = await _git.RunAsync(root, new[] { "rev-parse", "--verify", "-q", "HEAD" }, null, ct).ConfigureAwait(false);
            var sha = r.StdOut.Trim();
            return r.Success && sha.Length == 40 ? sha : null;
        }
    }
}

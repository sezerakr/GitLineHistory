using System.Threading;
using System.Threading.Tasks;
using GitLineHistory.Core.Git;

namespace GitLineHistory.Core.Blame
{
    public sealed class BlameService
    {
        private readonly IGitRunner _git;

        public BlameService(IGitRunner git) => _git = git;

        /// <summary>Blames the editor's current text, so line numbers match unsaved edits. Empty when git can't blame the file.</summary>
        public async Task<BlameResult> BlameBufferAsync(RepoInfo repo, string bufferText, CancellationToken ct)
        {
            // core.autocrlf=true makes git normalise a CRLF buffer like it would on 'git add', so a CRLF editor
            // buffer of an LF-committed file isn't reported as entirely uncommitted. Files committed with CRLF are
            // left alone by git's safe-crlf rule. .gitattributes still wins.
            var r = await _git.RunAsync(repo.Root,
                new[] { "-c", "core.autocrlf=true", "blame", "--porcelain", "--contents", "-", "--", repo.RelativePath },
                bufferText, ct).ConfigureAwait(false);
            return r.Success ? BlameParser.Parse(r.StdOut) : BlameResult.Empty;
        }

        /// <summary>Blames <paramref name="relPath"/> as of <paramref name="revision"/>. Empty when git can't blame it.</summary>
        public async Task<BlameResult> BlameRevisionAsync(RepoInfo repo, string revision, string relPath, CancellationToken ct)
        {
            var r = await _git.RunAsync(repo.Root,
                new[] { "blame", "--porcelain", revision, "--", relPath }, null, ct).ConfigureAwait(false);
            return r.Success ? BlameParser.Parse(r.StdOut) : BlameResult.Empty;
        }
    }
}

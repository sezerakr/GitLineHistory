using System;
using System.IO;
using System.Text;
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
            // The editor also breaks lines at a lone CR and at U+0085/U+2028/U+2029; git doesn't. Line i of the
            // blame would then not be editor line i, so show no blame rather than wrong blame.
            if (HasNonGitLineBreaks(bufferText)) return BlameResult.Empty;

            var contents = Path.Combine(Path.GetTempPath(), "GitLineHistory", "contents-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.GetDirectoryName(contents)!);
            File.WriteAllText(contents, bufferText, new UTF8Encoding(false));
            try
            {
                var r = await _git.RunAsync(repo.Root,
                    new[] { "-c", "core.autocrlf=true", "blame", "--porcelain", "--contents", contents, "--", repo.RelativePath },
                    ct).ConfigureAwait(false);
                if (!r.Success) return BlameResult.Empty;
                var result = BlameParser.Parse(r.StdOut);
                return result.Lines.Count == GitLineCount(bufferText) ? result : BlameResult.Empty;
            }
            finally
            {
                try { File.Delete(contents); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        internal static bool HasNonGitLineBreaks(string text)
        {
            for (var i = 0; i < text.Length; i++)
            {
                switch (text[i])
                {
                    case '\r' when i + 1 >= text.Length || text[i + 1] != '\n':
                    case '\u0085':
                    case '\u2028':
                    case '\u2029':
                        return true;
                }
            }
            return false;
        }

        /// <summary>Lines as git counts them: only '\n' ends a line; a final unterminated line counts.</summary>
        public static int GitLineCount(string text)
        {
            var count = 0;
            foreach (var c in text) if (c == '\n') count++;
            return text.Length > 0 && text[text.Length - 1] != '\n' ? count + 1 : count;
        }

        /// <summary>Blames <paramref name="relPath"/> as of <paramref name="revision"/>. Empty when git can't blame it.</summary>
        public async Task<BlameResult> BlameRevisionAsync(RepoInfo repo, string revision, string relPath, CancellationToken ct)
        {
            var r = await _git.RunAsync(repo.Root,
                new[] { "blame", "--porcelain", revision, "--", relPath }, ct).ConfigureAwait(false);
            return r.Success ? BlameParser.Parse(r.StdOut) : BlameResult.Empty;
        }
    }
}

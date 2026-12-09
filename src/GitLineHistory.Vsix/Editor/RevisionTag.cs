using GitLineHistory.Core.Git;

namespace GitLineHistory.Vsix.Editor
{
    /// <summary>Marks a read-only buffer that shows <see cref="RelPath"/> at <see cref="Revision"/>.</summary>
    internal sealed record RevisionTag(RepoInfo Repo, string Revision, string RelPath)
    {
        public const string PropertyKey = "GitLineHistory.Revision";
    }
}

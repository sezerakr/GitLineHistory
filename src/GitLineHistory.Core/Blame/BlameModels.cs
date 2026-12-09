using System;
using System.Collections.Generic;

namespace GitLineHistory.Core.Blame
{
    public static class BlameConstants
    {
        public const string UncommittedSha = "0000000000000000000000000000000000000000";
    }

    public sealed record CommitInfo(
        string Sha,
        string AuthorName,
        string AuthorEmail,
        DateTimeOffset AuthorTime,
        string CommitterName,
        DateTimeOffset CommitterTime,
        string Summary,
        string? PreviousSha,
        string? PreviousPath,
        string Filename)
    {
        public bool IsUncommitted => Sha == BlameConstants.UncommittedSha;
        public string ShortSha => Sha.Length >= 8 ? Sha.Substring(0, 8) : Sha;
    }

    /// <param name="FinalLine">1-based line in the blamed content.</param>
    /// <param name="OriginalLine">1-based line in <see cref="CommitInfo.Filename"/> at that commit.</param>
    public sealed record BlameLine(int FinalLine, int OriginalLine, CommitInfo Commit);

    public sealed record BlameResult(IReadOnlyList<BlameLine> Lines)
    {
        public static BlameResult Empty { get; } = new BlameResult(Array.Empty<BlameLine>());
    }

    /// <summary>Consecutive lines (1-based, inclusive) last changed by the same commit.</summary>
    public sealed record BlameBlock(int StartLine, int EndLine, CommitInfo Commit);
}

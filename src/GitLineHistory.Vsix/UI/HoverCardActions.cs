using System;
using GitLineHistory.Core.Blame;
using GitLineHistory.Core.Git;

namespace GitLineHistory.Vsix.UI
{
    /// <summary>Hover-card link targets. Features register a handler; links without one are hidden.</summary>
    internal static class HoverCardActions
    {
        public static Action<RepoInfo, string>? ShowCommitDetails;
        public static Action<RepoInfo, CommitInfo, int>? BlameBeforeChange;
        public static Action<RepoInfo, CommitInfo, int>? OpenInGitLab;
    }
}

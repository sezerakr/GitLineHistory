using System;

namespace GitLineHistory.Vsix
{
    internal static class Vsix
    {
        public const string Id = "GitLineHistory.f0d44311-9b47-4ae2-bd42-4643950cf986";
        public const string Name = "Git Line History";
        public const string Description = "GitLab-style line-by-line blame, commit details, file and line history inside Visual Studio.";
        public const string Version = "0.1.0";
    }

    /// <summary>Mirrors the GuidSymbols in VSCommandTable.vsct.</summary>
    internal static class PackageGuids
    {
        public const string GitLineHistoryString = "e0c5a316-1d00-47ce-8507-028ef7b161c9";
        public static readonly Guid GitLineHistory = new Guid(GitLineHistoryString);

        public const string GitLineHistoryCmdSetString = "e7c6546c-53b6-4c10-a25c-c5f03bc8dabe";
        public static readonly Guid GitLineHistoryCmdSet = new Guid(GitLineHistoryCmdSetString);
    }

    /// <summary>Mirrors the IDSymbols in VSCommandTable.vsct.</summary>
    internal static class PackageIds
    {
        public const int EditorContextGroup = 0x1000;
        public const int GitLineHistoryMenu = 0x1001;
        public const int GitLineHistoryGroup = 0x1002;
        public const int ToggleInlineBlame = 0x0100;
        public const int ToggleBlameMargin = 0x0101;
        public const int CopyCommitSha = 0x0110;
        public const int ShowCommitDetails = 0x0120;
        public const int ShowFileHistory = 0x0130;
        public const int ShowLineHistory = 0x0131;
        public const int OpenLineInGitLab = 0x0140;
    }
}

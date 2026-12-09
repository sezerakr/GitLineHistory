namespace GitLineHistory.Core.Settings
{
    public enum DateFormat
    {
        Relative,
        Absolute,
        Both,
    }

    /// <summary>Plain settings snapshot shared by Core and the VSIX options page.</summary>
    public sealed class GitLineHistorySettings
    {
        public bool InlineBlameEnabled { get; set; } = true;
        public bool MarginEnabled { get; set; } = false;
        public DateFormat DateFormat { get; set; } = DateFormat.Relative;
        public bool HeatBarEnabled { get; set; } = true;
        public string RemoteName { get; set; } = "origin";
        public string GitLabWebBaseUrl { get; set; } = "";
        public string GitPath { get; set; } = "";
        public long MaxFileSizeBytes { get; set; } = 1048576;
        public int DebounceMs { get; set; } = 500;
    }
}

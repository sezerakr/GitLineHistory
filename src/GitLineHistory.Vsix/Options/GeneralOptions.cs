using System.ComponentModel;
using System.Runtime.InteropServices;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Settings;

namespace GitLineHistory.Vsix.Options
{
    internal partial class OptionsProvider
    {
        [ComVisible(true)]
        public class GeneralOptionsPage : BaseOptionPage<GeneralOptions> { }
    }

    public class GeneralOptions : BaseOptionModel<GeneralOptions>
    {
        [Category("Blame")]
        [DisplayName("Show inline blame")]
        [Description("Show author, date and commit subject at the end of the caret line.")]
        [DefaultValue(true)]
        public bool InlineBlameEnabled { get; set; } = true;

        [Category("Blame")]
        [DisplayName("Show blame margin")]
        [Description("Show author and date for each block of lines in a margin beside the line numbers. Off by default; inline blame is the main view.")]
        [DefaultValue(false)]
        public bool MarginEnabled { get; set; } = false;

        [Category("Blame")]
        [DisplayName("Date format")]
        [Description("Relative (3 days ago), Absolute (2026-12-09 14:30) or Both.")]
        [DefaultValue(DateFormat.Relative)]
        [TypeConverter(typeof(EnumConverter))]
        public DateFormat DateFormat { get; set; } = DateFormat.Relative;

        [Category("Blame")]
        [DisplayName("Show age colour bar")]
        [Description("Colour bar in the margin: newer changes are brighter.")]
        [DefaultValue(true)]
        public bool HeatBarEnabled { get; set; } = true;

        [Category("Blame")]
        [DisplayName("Maximum file size (bytes)")]
        [Description("Files larger than this are not blamed automatically.")]
        [DefaultValue(1048576L)]
        public long MaxFileSizeBytes { get; set; } = 1048576;

        [Category("GitLab")]
        [DisplayName("Remote name")]
        [Description("Git remote used to build GitLab links.")]
        [DefaultValue("origin")]
        public string RemoteName { get; set; } = "origin";

        [Category("GitLab")]
        [DisplayName("GitLab web base URL")]
        [Description("Optional, e.g. https://gitlab.example.com/gitlab. Leave empty to derive it from the remote URL.")]
        [DefaultValue("")]
        public string GitLabWebBaseUrl { get; set; } = "";

        [Category("Git")]
        [DisplayName("git.exe path")]
        [Description("Optional full path to git.exe. Leave empty to use git from PATH.")]
        [DefaultValue("")]
        public string GitPath { get; set; } = "";

        public GitLineHistorySettings ToSettings() => new GitLineHistorySettings
        {
            InlineBlameEnabled = InlineBlameEnabled,
            MarginEnabled = MarginEnabled,
            DateFormat = DateFormat,
            HeatBarEnabled = HeatBarEnabled,
            MaxFileSizeBytes = MaxFileSizeBytes,
            RemoteName = string.IsNullOrWhiteSpace(RemoteName) ? "origin" : RemoteName.Trim(),
            GitLabWebBaseUrl = GitLabWebBaseUrl?.Trim() ?? "",
            GitPath = GitPath?.Trim() ?? "",
        };
    }
}

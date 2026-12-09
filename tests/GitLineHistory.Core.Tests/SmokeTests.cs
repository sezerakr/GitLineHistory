using GitLineHistory.Core.Settings;

namespace GitLineHistory.Core.Tests;

public class SmokeTests
{
    [Fact]
    public void Core_assembly_loads()
    {
        Assert.NotNull(typeof(GitLineHistorySettings).Assembly);
    }

    [Fact]
    public void Settings_have_spec_defaults()
    {
        var s = new GitLineHistorySettings();
        Assert.True(s.InlineBlameEnabled);
        Assert.False(s.MarginEnabled); // GitLens-style: inline only by default
        Assert.Equal(DateFormat.Relative, s.DateFormat);
        Assert.True(s.HeatBarEnabled);
        Assert.Equal("origin", s.RemoteName);
        Assert.Equal("", s.GitLabWebBaseUrl);
        Assert.Equal("", s.GitPath);
        Assert.Equal(1048576, s.MaxFileSizeBytes);
        Assert.Equal(500, s.DebounceMs);
    }
}

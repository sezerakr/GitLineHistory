using GitLineHistory.Core.Remote;

namespace GitLineHistory.Core.Tests;

public class GitLabUrlBuilderTests
{
    [Theory]
    [InlineData("git@gitlab.com:group/sub/proj.git", "https://gitlab.com/group/sub/proj")]
    [InlineData("https://gitlab.com/group/proj.git", "https://gitlab.com/group/proj")]
    [InlineData("https://user@gitlab.corp.local/group/proj", "https://gitlab.corp.local/group/proj")]
    [InlineData("https://user:secret@gitlab.corp.local/group/proj.git", "https://gitlab.corp.local/group/proj")]
    [InlineData("ssh://git@gitlab.corp.local:2222/group/proj.git", "https://gitlab.corp.local/group/proj")]
    [InlineData("http://gitlab.corp.local:8080/group/proj.git", "http://gitlab.corp.local:8080/group/proj")]
    [InlineData("  https://gitlab.com/group/proj/  ", "https://gitlab.com/group/proj")]
    public void ProjectWebUrl_from_remote(string remote, string expected)
    {
        Assert.Equal(expected, GitLabUrlBuilder.ProjectWebUrl(remote, null));
    }

    [Fact]
    public void ProjectWebUrl_uses_override_base()
    {
        Assert.Equal("https://gitlab.corp.local/gitlab/group/proj",
            GitLabUrlBuilder.ProjectWebUrl("git@ssh.gitlab.corp.local:group/proj.git", "https://gitlab.corp.local/gitlab/"));
    }

    [Theory]
    [InlineData("https://gitlab.corp.local/gitlab/group/proj.git")]
    [InlineData("https://gitlab.corp.local/GitLab/group/proj")]
    public void ProjectWebUrl_override_subpath_not_doubled_for_https_remote(string remote)
    {
        Assert.Equal("https://gitlab.corp.local/gitlab/group/proj",
            GitLabUrlBuilder.ProjectWebUrl(remote, "https://gitlab.corp.local/gitlab"));
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("")]
    [InlineData("C:\\repos\\local")]
    public void ProjectWebUrl_garbage_is_null(string remote)
    {
        Assert.Null(GitLabUrlBuilder.ProjectWebUrl(remote, null));
    }

    [Fact]
    public void CommitUrl_format()
    {
        Assert.Equal("https://gitlab.com/g/p/-/commit/abc123", GitLabUrlBuilder.CommitUrl("https://gitlab.com/g/p", "abc123"));
    }

    [Fact]
    public void LineUrl_escapes_segments_and_formats_range()
    {
        const string p = "https://gitlab.com/g/p";
        Assert.Equal(p + "/-/blob/abc/src/M%C3%BC%C5%9Fteri%20Raporu.cs#L10-12",
            GitLabUrlBuilder.LineUrl(p, "abc", "src/Müşteri Raporu.cs", 10, 12));
        Assert.Equal(p + "/-/blob/abc/a.cs#L7", GitLabUrlBuilder.LineUrl(p, "abc", "a.cs", 7, 7));
    }

    [Fact]
    public void TreeUrl_escapes_each_segment_of_the_ref()
    {
        Assert.Equal("https://g.example.com/x/y/-/tree/feat/a%20b",
            GitLabUrlBuilder.TreeUrl("https://g.example.com/x/y", "feat/a b"));
    }
}

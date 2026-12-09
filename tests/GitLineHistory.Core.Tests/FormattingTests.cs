using GitLineHistory.Core.Blame;
using GitLineHistory.Core.Formatting;
using GitLineHistory.Core.Settings;

namespace GitLineHistory.Core.Tests;

public class FormattingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.FromHours(3));

    private static CommitInfo C(DateTimeOffset when, string summary = "Fix parser", string sha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa") =>
        new(sha, "Alice Example", "alice@example.com", when, "Alice Example", when, summary, null, null, "a.cs");

    [Theory]
    [InlineData(10, "just now")]
    [InlineData(60, "1 minute ago")]
    [InlineData(300, "5 minutes ago")]
    [InlineData(3 * 3600, "3 hours ago")]
    [InlineData(3600, "1 hour ago")]
    [InlineData(86400, "1 day ago")]
    [InlineData(3 * 86400, "3 days ago")]
    [InlineData(65 * 86400, "2 months ago")]
    [InlineData(400 * 86400, "1 year ago")]
    [InlineData(800 * 86400, "2 years ago")]
    public void RelativeDate_formats(int secondsAgo, string expected)
    {
        Assert.Equal(expected, RelativeDate.Format(Now.AddSeconds(-secondsAgo), Now));
    }

    [Fact]
    public void RelativeDate_future_is_just_now()
    {
        Assert.Equal("just now", RelativeDate.Format(Now.AddHours(2), Now));
    }

    [Fact]
    public void Inline_relative()
    {
        Assert.Equal("Alice Example, 3 days ago • Fix parser", BlameText.Inline(C(Now.AddDays(-3)), Now, DateFormat.Relative));
    }

    [Fact]
    public void Inline_absolute_and_both()
    {
        var when = Now.AddDays(-3);
        var abs = when.ToLocalTime().ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal($"Alice Example, {abs} • Fix parser", BlameText.Inline(C(when), Now, DateFormat.Absolute));
        Assert.Equal($"Alice Example, 3 days ago ({abs}) • Fix parser", BlameText.Inline(C(when), Now, DateFormat.Both));
    }

    [Fact]
    public void Inline_uncommitted()
    {
        Assert.Equal("You • Uncommitted change", BlameText.Inline(C(Now, sha: BlameConstants.UncommittedSha), Now, DateFormat.Relative));
    }

    [Fact]
    public void Inline_empty_summary_has_no_separator()
    {
        Assert.Equal("Alice Example, 3 days ago", BlameText.Inline(C(Now.AddDays(-3), summary: ""), Now, DateFormat.Relative));
    }

    [Fact]
    public void MarginLabel_formats()
    {
        Assert.Equal("Alice Example  3 days ago", BlameText.MarginLabel(C(Now.AddDays(-3)), Now, DateFormat.Relative));
        Assert.Equal("You", BlameText.MarginLabel(C(Now, sha: BlameConstants.UncommittedSha), Now, DateFormat.Relative));
    }

    [Fact]
    public void Heat_is_linear_between_oldest_and_newest()
    {
        var t0 = Now.AddDays(-30);
        var a = C(t0, sha: new string('a', 40));
        var b = C(t0.AddDays(10), sha: new string('b', 40));
        var c = C(t0.AddDays(20), sha: new string('c', 40));

        var heat = HeatScale.Compute(new[] { a, b, c, a });

        Assert.Equal(0.0, heat[a.Sha], 6);
        Assert.Equal(0.5, heat[b.Sha], 6);
        Assert.Equal(1.0, heat[c.Sha], 6);
    }

    [Fact]
    public void Heat_single_commit_and_uncommitted_are_hot()
    {
        var a = C(Now.AddDays(-5));
        var u = C(Now.AddDays(-100), sha: BlameConstants.UncommittedSha);
        var heat = HeatScale.Compute(new[] { a, u });
        Assert.Equal(1.0, heat[a.Sha], 6);
        Assert.Equal(1.0, heat[u.Sha], 6);
    }
}

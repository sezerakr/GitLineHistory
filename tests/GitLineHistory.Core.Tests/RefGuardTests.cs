using GitLineHistory.Core.Git;

namespace GitLineHistory.Core.Tests;

public class RefGuardTests
{
    [Theory]
    [InlineData("main", true)]
    [InlineData("origin/feature/x", true)]
    [InlineData("v1.0^{commit}", true)]
    [InlineData("HEAD~2", true)]
    [InlineData("-x", false)]
    [InlineData("--output=evil", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("a\nb", false)]
    [InlineData("a b", false)]
    public void IsSafe(string? value, bool expected) => Assert.Equal(expected, RefGuard.IsSafe(value));
}

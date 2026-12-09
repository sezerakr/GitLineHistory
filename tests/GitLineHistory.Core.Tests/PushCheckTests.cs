using GitLineHistory.Core.Git;
using GitLineHistory.Core.Remote;

namespace GitLineHistory.Core.Tests;

public class PushCheckTests
{
    private static PushCheck NewCheck() => new(new GitRunner(TestRepo.GitExe));

    [Fact]
    public async Task IsPushedAsync_true_for_fetched_commit_false_for_local_one()
    {
        using var repo = TestRepo.Create();
        using var bare = TestRepo.Create(init: false);
        repo.WriteFile("a.txt", "a\n");
        var pushed = repo.Commit("pushed");
        repo.Git("clone", "-q", "--bare", repo.Root, Path.Combine(bare.Root, "origin.git"));
        repo.Git("remote", "add", "origin", Path.Combine(bare.Root, "origin.git"));
        repo.Git("fetch", "-q", "origin");
        repo.WriteFile("a.txt", "b\n");
        var local = repo.Commit("local");

        var check = NewCheck();
        Assert.True(await check.IsPushedAsync(repo.Root, pushed, default));
        Assert.False(await check.IsPushedAsync(repo.Root, local, default));
    }

    [Fact]
    public async Task GetRemoteUrlAsync_returns_url_or_null()
    {
        using var repo = TestRepo.Create();
        repo.Git("remote", "add", "origin", "git@gitlab.com:g/p.git");

        var check = NewCheck();
        Assert.Equal("git@gitlab.com:g/p.git", await check.GetRemoteUrlAsync(repo.Root, "origin", default));
        Assert.Null(await check.GetRemoteUrlAsync(repo.Root, "upstream", default));
    }
}

using GitLineHistory.Core.Git;

namespace GitLineHistory.Core.Tests;

public class RepoLocatorTests
{
    private static RepoLocator NewLocator() => new(new GitRunner(TestRepo.GitExe));

    private static string Norm(string p) => Path.GetFullPath(p).TrimEnd('\\', '/');

    [Fact]
    public async Task FindAsync_returns_root_and_forward_slash_relative_path()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("src/Müşteri Raporu.cs", "x\n");

        var info = await NewLocator().FindAsync(repo.FullPath("src/Müşteri Raporu.cs"), default);

        Assert.NotNull(info);
        Assert.Equal("src/Müşteri Raporu.cs", info!.RelativePath);
        Assert.Equal(Norm(repo.Root), Norm(info.Root), ignoreCase: true);
    }

    [Fact]
    public async Task FindAsync_returns_null_outside_repo()
    {
        using var dir = TestRepo.Create(init: false);
        dir.WriteFile("a.txt", "x\n");
        Assert.Null(await NewLocator().FindAsync(dir.FullPath("a.txt"), default));
    }

    [Fact]
    public async Task FindAsync_uses_innermost_repo()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("inner/a.txt", "x\n");
        repo.Git("init", "-q", "inner");

        var info = await NewLocator().FindAsync(repo.FullPath("inner/a.txt"), default);

        Assert.NotNull(info);
        Assert.EndsWith("inner", Norm(info!.Root));
        Assert.Equal("a.txt", info.RelativePath);
    }

    [Fact]
    public async Task GetHeadAsync_null_for_empty_repo()
    {
        using var repo = TestRepo.Create();
        Assert.Null(await NewLocator().GetHeadAsync(repo.Root, default));
    }

    [Fact]
    public async Task GetHeadAsync_returns_sha_after_commit()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "x\n");
        var sha = repo.Commit("first");
        Assert.Equal(sha, await NewLocator().GetHeadAsync(repo.Root, default));
    }
}

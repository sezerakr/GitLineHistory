using GitLineHistory.Core.Git;

namespace GitLineHistory.Core.Tests;

public class GitRunnerTests
{
    private static GitRunner NewRunner() => new(TestRepo.GitExe);

    [Fact]
    public async Task RunAsync_returns_stdout_of_rev_parse()
    {
        using var repo = TestRepo.Create();
        var r = await NewRunner().RunAsync(repo.Root, new[] { "rev-parse", "--is-inside-work-tree" });
        Assert.True(r.Success);
        Assert.Equal("true", r.StdOut.Trim());
    }

    [Fact]
    public async Task RunAsync_passes_utf8_stdin()
    {
        using var repo = TestRepo.Create();
        const string text = "ğüşİöç\n";
        repo.WriteFile("t.txt", text);
        var expected = repo.Git("hash-object", "t.txt").Trim();

        var r = await NewRunner().RunAsync(repo.Root, new[] { "hash-object", "--stdin" }, text);

        Assert.True(r.Success, r.StdErr);
        Assert.Equal(expected, r.StdOut.Trim());
    }

    [Fact]
    public async Task RunAsync_throws_on_cancel()
    {
        using var repo = TestRepo.Create();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => NewRunner().RunAsync(repo.Root, new[] { "status" }, null, cts.Token));
    }

    [Fact]
    public async Task RunAsync_missing_exe_throws_GitNotFoundException()
    {
        using var repo = TestRepo.Create();
        var runner = new GitRunner(@"C:\nope\git.exe");
        await Assert.ThrowsAsync<GitNotFoundException>(() => runner.RunAsync(repo.Root, new[] { "status" }));
    }

    [Fact]
    public void GitLocator_uses_existing_override()
    {
        Assert.Equal(TestRepo.GitExe, GitLocator.Find(TestRepo.GitExe));
    }

    [Fact]
    public void GitLocator_ignores_missing_override_and_falls_back()
    {
        var found = GitLocator.Find(@"C:\nope\git.exe");
        Assert.NotNull(found);
        Assert.True(File.Exists(found));
    }
}

using GitLineHistory.Core.Git;
using GitLineHistory.Core.Repository;

namespace GitLineHistory.Core.Tests;

public class RefsServiceTests
{
    private static RefsService NewService() => new(new GitRunner(TestRepo.GitExe));
    private static DateTimeOffset Day(int d) => new(2026, 4, d, 9, 0, 0, TimeSpan.Zero);

    private static string RepoWithUpstream(TestRepo repo)
    {
        repo.WriteFile("a.txt", "1\n");
        var c1 = repo.Commit("c1", TestRepo.Alice, Day(1));
        repo.Git("tag", "light");
        repo.WriteFile("a.txt", "1\n2\n");
        repo.Commit("c2", TestRepo.Alice, Day(2));
        repo.Git("tag", "-a", "v1", "-m", "release one");

        var bare = repo.Root + "-origin.git";
        repo.Git("clone", "-q", "--bare", repo.Root, bare);
        repo.Git("remote", "add", "origin", bare);
        repo.Git("fetch", "-q", "origin");
        repo.Git("branch", "-q", "-u", "origin/main");

        repo.Git("checkout", "-q", "-b", "tmp");
        repo.WriteFile("x.txt", "x\n");
        repo.Commit("remote only", TestRepo.Bob, Day(3));
        repo.Git("push", "-q", "origin", "tmp:main");
        repo.Git("checkout", "-q", "main");
        repo.Git("branch", "-q", "-D", "tmp");
        repo.Git("fetch", "-q", "origin");

        repo.WriteFile("b.txt", "b\n");
        repo.Commit("local only", TestRepo.Bob, Day(4));
        repo.Git("branch", "feature/x", c1);
        return bare;
    }

    [Fact]
    public async Task Branches_report_current_upstream_and_ahead_behind()
    {
        using var repo = TestRepo.Create();
        var bare = RepoWithUpstream(repo);
        try
        {
            var branches = await NewService().GetBranchesAsync(repo.Root, default);

            var main = branches.Single(b => b.Name == "main");
            Assert.True(main.IsCurrent);
            Assert.False(main.IsRemote);
            Assert.Equal("origin/main", main.Upstream);
            Assert.Equal(1, main.Ahead);
            Assert.Equal(1, main.Behind);
            Assert.Equal("local only", main.Subject);
            Assert.Equal(Day(4), main.Date);

            var feature = branches.Single(b => b.Name == "feature/x");
            Assert.False(feature.IsCurrent);
            Assert.Null(feature.Upstream);

            var remote = branches.Single(b => b.Name == "origin/main");
            Assert.True(remote.IsRemote);
            Assert.DoesNotContain(branches, b => b.Name.EndsWith("/HEAD"));

            Assert.Equal("main", await NewService().GetCurrentBranchAsync(repo.Root, default));
            Assert.Equal(new[] { "origin" }, await NewService().GetRemoteNamesAsync(repo.Root, default));
        }
        finally { TryDelete(bare); }
    }

    [Fact]
    public async Task Tags_are_peeled_and_newest_first()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "1\n");
        var c1 = repo.Commit("c1", TestRepo.Alice, Day(1));
        repo.Git("tag", "light");
        repo.WriteFile("a.txt", "2\n");
        var c2 = repo.Commit("c2", TestRepo.Alice, Day(2));
        repo.Git("tag", "-a", "v1", "-m", "release one");

        var tags = await NewService().GetTagsAsync(repo.Root, default);

        Assert.Equal(new[] { "v1", "light" }, tags.Select(t => t.Name));
        Assert.Equal(c2, tags[0].Sha);
        Assert.Equal("release one", tags[0].Subject);
        Assert.Equal(c1, tags[1].Sha);
    }

    [Fact]
    public async Task Stashes_newest_first()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "1\n");
        repo.Commit("c1");
        repo.WriteFile("a.txt", "2\n");
        repo.Git("stash", "push", "-q", "-m", "first");
        repo.WriteFile("a.txt", "3\n");
        repo.Git("stash", "push", "-q", "-m", "second");

        var stashes = await NewService().GetStashesAsync(repo.Root, default);

        Assert.Equal(new[] { "stash@{0}", "stash@{1}" }, stashes.Select(s => s.Name));
        Assert.Equal("On main: second", stashes[0].Message);
        Assert.Equal(40, stashes[0].Sha.Length);
    }

    [Fact]
    public async Task Contributors_are_counted_on_head()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "1\n");
        repo.Commit("c1", TestRepo.Alice);
        repo.WriteFile("a.txt", "2\n");
        repo.Commit("c2", TestRepo.Bob);
        repo.WriteFile("a.txt", "3\n");
        repo.Commit("c3", TestRepo.Alice);

        var people = await NewService().GetContributorsAsync(repo.Root, default);

        Assert.Equal(new[] { ("Alice Example", "alice@example.com", 2), ("Bob Example", "bob@example.com", 1) },
            people.Select(p => (p.Name, p.Email, p.Commits)));
    }

    [Fact]
    public async Task Worktrees_list_main_first()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "1\n");
        repo.Commit("c1");
        var wt = repo.Root + "-wt";
        repo.Git("worktree", "add", "-q", "-b", "wt", wt);
        try
        {
            var list = await NewService().GetWorktreesAsync(repo.Root, default);
            Assert.Equal(2, list.Count);
            Assert.True(list[0].IsMain);
            Assert.Equal(Path.GetFullPath(repo.Root), list[0].Path, ignoreCase: true);
            Assert.Equal("main", list[0].Branch);
            Assert.Equal(Path.GetFullPath(wt), list[1].Path, ignoreCase: true);
            Assert.Equal("wt", list[1].Branch);
        }
        finally
        {
            repo.Git("worktree", "remove", "--force", wt);
        }
    }

    [Fact]
    public async Task Detached_head_has_no_current_branch()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "1\n");
        var c1 = repo.Commit("c1");
        repo.Git("checkout", "-q", "--detach", c1);
        Assert.Null(await NewService().GetCurrentBranchAsync(repo.Root, default));
        Assert.DoesNotContain(await NewService().GetBranchesAsync(repo.Root, default), b => b.IsCurrent);
    }

    [Fact]
    public async Task Empty_repo_returns_empty_lists()
    {
        using var repo = TestRepo.Create();
        var s = NewService();
        Assert.Empty(await s.GetBranchesAsync(repo.Root, default));
        Assert.Empty(await s.GetTagsAsync(repo.Root, default));
        Assert.Empty(await s.GetStashesAsync(repo.Root, default));
        Assert.Empty(await s.GetContributorsAsync(repo.Root, default));
        Assert.Empty(await s.GetRemoteNamesAsync(repo.Root, default));
    }

    private static void TryDelete(string dir)
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(dir, true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

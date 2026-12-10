using GitLineHistory.Core.Git;
using GitLineHistory.Core.Graph;

namespace GitLineHistory.Core.Tests;

public class GraphServiceTests
{
    private static GraphService NewService() => new(new GitRunner(TestRepo.GitExe));
    private static DateTimeOffset Day(int d) => new(2026, 3, d, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ParseDecorations_reads_head_branches_remotes_and_tags()
    {
        var refs = GraphService.ParseDecorations(
            "HEAD -> refs/heads/main, refs/remotes/origin/main, refs/remotes/origin/HEAD, tag: refs/tags/v1, refs/heads/feature/x, refs/stash");
        Assert.Equal(new[]
        {
            new GitRef("HEAD", RefKind.Head),
            new GitRef("main", RefKind.LocalBranch),
            new GitRef("origin/main", RefKind.RemoteBranch),
            new GitRef("v1", RefKind.Tag),
            new GitRef("feature/x", RefKind.LocalBranch),
        }, refs);
    }

    [Fact]
    public void ParseDecorations_tells_detached_head_from_checked_out_branch()
    {
        Assert.Equal(new[] { new GitRef("HEAD", RefKind.DetachedHead), new GitRef("main", RefKind.LocalBranch) },
            GraphService.ParseDecorations("HEAD, refs/heads/main"));
        Assert.Equal(new[] { new GitRef("HEAD", RefKind.DetachedHead) }, GraphService.ParseDecorations("HEAD"));
        Assert.Equal(RefKind.Head, GraphService.ParseDecorations("HEAD -> refs/heads/main")[0].Kind);
    }

    [Theory]
    [InlineData("HEAD", 1)]
    [InlineData("", 0)]
    [InlineData("refs/stash", 0)]
    public void ParseDecorations_edge_cases(string d, int count) => Assert.Equal(count, GraphService.ParseDecorations(d).Count);

    internal sealed record Shas(string C1, string C2, string F1, string C3, string M, string W1);

    internal static Shas BuildHistory(TestRepo repo)
    {
        repo.WriteFile("a.txt", "1\n");
        var c1 = repo.Commit("c1", TestRepo.Alice, Day(1));
        repo.WriteFile("a.txt", "1\n2\n");
        var c2 = repo.Commit("c2", TestRepo.Alice, Day(2));
        repo.Git("tag", "-a", "v1", "-m", "release one");
        repo.Git("checkout", "-q", "-b", "feature/x", c1);
        repo.WriteFile("f.txt", "f\n");
        var f1 = repo.Commit("f1", TestRepo.Bob, Day(3));
        repo.Git("checkout", "-q", "main");
        repo.WriteFile("b.txt", "b\n");
        var c3 = repo.Commit("c3", TestRepo.Alice, Day(4));
        repo.Git("-c", "user.name=Test Runner", "merge", "-q", "--no-ff", "-m", "merge feature", "feature/x");
        var m = repo.Git("rev-parse", "HEAD").Trim();
        repo.Git("checkout", "-q", "-b", "wip", m);
        repo.WriteFile("w.txt", "w\n");
        var w1 = repo.Commit("w1", TestRepo.Bob, Day(6));
        repo.Git("checkout", "-q", "main");
        repo.WriteFile("a.txt", "dirty\n");
        repo.Git("stash", "-q");
        return new Shas(c1, c2, f1, c3, m, w1);
    }

    [Fact]
    public async Task All_branches_page_has_topo_order_parents_and_refs()
    {
        using var repo = TestRepo.Create();
        var s = BuildHistory(repo);

        var page = await NewService().GetPageAsync(repo.Root, allBranches: true, skip: 0, count: 100, default);
        var shas = page.Select(c => c.Sha).ToList();

        Assert.Equal(6, page.Count); // stash excluded
        Assert.True(shas.IndexOf(s.M) < shas.IndexOf(s.C3));
        Assert.True(shas.IndexOf(s.M) < shas.IndexOf(s.F1));
        Assert.True(shas.IndexOf(s.W1) < shas.IndexOf(s.M));
        var m = page.Single(c => c.Sha == s.M);
        Assert.Equal(new[] { s.C3, s.F1 }, m.Parents);
        Assert.Contains(new GitRef("HEAD", RefKind.Head), m.Refs);
        Assert.Contains(new GitRef("main", RefKind.LocalBranch), m.Refs);
        Assert.Equal("merge feature", m.Subject);
        Assert.Contains(new GitRef("v1", RefKind.Tag), page.Single(c => c.Sha == s.C2).Refs);
        Assert.Contains(new GitRef("feature/x", RefKind.LocalBranch), page.Single(c => c.Sha == s.F1).Refs);
        var f1 = page.Single(c => c.Sha == s.F1);
        Assert.Equal("Bob Example", f1.AuthorName);
        Assert.Equal("bob@example.com", f1.AuthorEmail);
        Assert.Equal(Day(3), f1.AuthorTime);
        Assert.Empty(page.Single(c => c.Sha == s.C1).Parents);
    }

    [Fact]
    public async Task Current_branch_only_hides_unmerged_branches()
    {
        using var repo = TestRepo.Create();
        var s = BuildHistory(repo);
        var page = await NewService().GetPageAsync(repo.Root, allBranches: false, skip: 0, count: 100, default);
        Assert.Equal(5, page.Count);
        Assert.DoesNotContain(page, c => c.Sha == s.W1);
    }

    [Fact]
    public async Task Pages_are_slices_of_the_full_list()
    {
        using var repo = TestRepo.Create();
        BuildHistory(repo);
        var svc = NewService();
        var all = await svc.GetPageAsync(repo.Root, true, 0, 100, default);
        var page = await svc.GetPageAsync(repo.Root, true, 2, 2, default);
        Assert.Equal(all.Skip(2).Take(2).Select(c => c.Sha), page.Select(c => c.Sha));
    }

    [Fact]
    public async Task Unborn_repo_is_empty()
    {
        using var repo = TestRepo.Create();
        Assert.Empty(await NewService().GetPageAsync(repo.Root, true, 0, 100, default));
    }

    [Fact]
    public async Task Notes_and_other_internal_refs_are_not_listed()
    {
        using var repo = TestRepo.Create();
        var s = BuildHistory(repo);
        repo.Git("notes", "add", "-m", "a note", s.C1);
        repo.Git("update-ref", "refs/original/refs/heads/main", s.C2);
        var page = await NewService().GetPageAsync(repo.Root, allBranches: true, skip: 0, count: 100, default);
        Assert.Equal(6, page.Count);
    }
}

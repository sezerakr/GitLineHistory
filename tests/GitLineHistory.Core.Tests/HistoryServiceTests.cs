using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;

namespace GitLineHistory.Core.Tests;

public class HistoryServiceTests
{
    private static readonly GitRunner Runner = new(TestRepo.GitExe);
    private static HistoryService NewService() => new(Runner);
    private static async Task<RepoInfo> Info(TestRepo repo, string rel) =>
        (await new RepoLocator(Runner).FindAsync(repo.FullPath(rel), default))!;

    [Fact]
    public async Task FileHistoryAsync_follows_renames_newest_first()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("old.cs", "a\nb\nc\nd\n");
        var c1 = repo.Commit("add", TestRepo.Alice);
        repo.WriteFile("old.cs", "a\nB\nc\nd\n");
        var c2 = repo.Commit("edit", TestRepo.Alice);
        repo.Git("mv", "old.cs", "new.cs");
        var c3 = repo.Commit("rename", TestRepo.Bob);
        repo.WriteFile("new.cs", "a\nB\nc\nD\n");
        var c4 = repo.Commit("edit again • ünicode", TestRepo.Bob);

        var h = await NewService().FileHistoryAsync(await Info(repo, "new.cs"), default);

        Assert.Equal(new[] { c4, c3, c2, c1 }, h.Select(e => e.Sha));
        Assert.Equal("old.cs", h[3].PathAtCommit);
        Assert.Equal("new.cs", h[0].PathAtCommit);
        Assert.Equal("Bob Example", h[0].AuthorName);
        Assert.Equal("edit again • ünicode", h[0].Subject);
    }

    [Fact]
    public async Task LineHistoryAsync_lists_only_commits_touching_the_lines()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "1\n2\n3\n4\n5\n");
        var c1 = repo.Commit("c1");
        repo.WriteFile("a.txt", "1\nTWO\n3\n4\n5\n");
        var c2 = repo.Commit("c2");
        repo.WriteFile("a.txt", "1\nTWO\n3\n4\nFIVE\n");
        repo.Commit("c3");

        var h = await NewService().LineHistoryAsync(await Info(repo, "a.txt"), 2, 2, default);

        Assert.Equal(new[] { c2, c1 }, h.Select(e => e.Sha));
        Assert.All(h, e => Assert.Equal("a.txt", e.PathAtCommit));
    }

    [Fact]
    public async Task LineHistoryAsync_reports_path_before_rename()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("Müşteri Raporu.cs", "1\n2\n3\n");
        var c1 = repo.Commit("c1");
        repo.Git("mv", "Müşteri Raporu.cs", "Rapor.cs");
        repo.Commit("rename");
        repo.WriteFile("Rapor.cs", "1\nTWO\n3\n");
        var c3 = repo.Commit("c3");

        var h = await NewService().LineHistoryAsync(await Info(repo, "Rapor.cs"), 2, 2, default);

        Assert.Equal(new[] { c3, c1 }, h.Select(e => e.Sha));
        Assert.Equal("Rapor.cs", h[0].PathAtCommit);
        Assert.Equal("Müşteri Raporu.cs", h[1].PathAtCommit);
    }

    [Fact]
    public async Task FileHistoryAsync_untracked_file_is_empty()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "a\n");
        repo.Commit("one");
        repo.WriteFile("new.txt", "n\n");

        Assert.Empty(await NewService().FileHistoryAsync(await Info(repo, "new.txt"), default));
    }

    [Fact]
    public async Task Histories_at_a_revision_ignore_later_commits()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "one\ntwo\nthree\n");
        var c1 = repo.Commit("c1");
        repo.WriteFile("a.txt", "one\nTWO\nthree\n");
        var c2 = repo.Commit("c2");
        repo.WriteFile("a.txt", "one\nTwo!\nthree\n");
        repo.Commit("c3");
        var info = new RepoInfo(repo.Root, "a.txt");

        var lines = await NewService().LineHistoryAsync(info, 2, 2, default, revision: c2);
        var file = await NewService().FileHistoryAsync(info, default, revision: c2);

        Assert.Equal(new[] { c2, c1 }, lines.Select(e => e.Sha));
        Assert.Equal(new[] { c2, c1 }, file.Select(e => e.Sha));
    }
}

using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;

namespace GitLineHistory.Core.Tests;

public class CommitDetailsTests
{
    private static CommitDetailsService NewService() => new(new GitRunner(TestRepo.GitExe));

    [Fact]
    public async Task GetMessageAsync_returns_full_multiline_message()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "a\n");
        const string message = "Başlık: düzeltme\n\nGövde satırı 1\nGövde satırı 2";
        var sha = repo.Commit(message);

        Assert.Equal(message, await NewService().GetMessageAsync(repo.Root, sha, default));
    }

    [Fact]
    public async Task GetMessageAsync_unknown_sha_is_null()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "a\n");
        repo.Commit("one");

        Assert.Null(await NewService().GetMessageAsync(repo.Root, new string('1', 40), default));
    }

    private static (TestRepo Repo, string C1, string C2) TwoCommits()
    {
        var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "one\ntwo\n");
        repo.WriteBytes("b.bin", Enumerable.Range(0, 256).Select(i => (byte)i).ToArray());
        repo.WriteFile("c.txt", "rename me\nline 2\nline 3\n");
        var c1 = repo.Commit("first", TestRepo.Alice, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(3)));
        repo.WriteFile("a.txt", "one\nTWO\n");
        File.Delete(repo.FullPath("b.bin"));
        repo.Git("mv", "c.txt", "d.txt");
        repo.WriteFile("Müşteri.cs", "class M {}\n");
        var c2 = repo.Commit("İkinci commit\n\nAçıklama\n\nson satır", TestRepo.Bob);
        return (repo, c1, c2);
    }

    [Fact]
    public async Task GetAsync_lists_changed_files_with_kinds_and_counts()
    {
        var (repo, c1, c2) = TwoCommits();
        using var _ = repo;

        var d = await NewService().GetAsync(repo.Root, c2, default);

        Assert.Equal(c2, d.Sha);
        Assert.Equal(new[] { c1 }, d.Parents);
        Assert.Equal("Bob Example", d.AuthorName);
        Assert.Equal("bob@example.com", d.AuthorEmail);
        Assert.Contains(new ChangedFile(ChangeKind.Modified, "a.txt", null, 1, 1), d.Files);
        Assert.Contains(new ChangedFile(ChangeKind.Deleted, "b.bin", null, null, null), d.Files);
        Assert.Contains(new ChangedFile(ChangeKind.Renamed, "d.txt", "c.txt", 0, 0), d.Files);
        Assert.Contains(new ChangedFile(ChangeKind.Added, "Müşteri.cs", null, 1, 0), d.Files);
        Assert.Equal(4, d.Files.Count);
    }

    [Fact]
    public async Task GetAsync_root_commit_has_no_parents_and_lists_files()
    {
        var (repo, c1, _) = TwoCommits();
        using var _r = repo;

        var d = await NewService().GetAsync(repo.Root, c1, default);

        Assert.Empty(d.Parents);
        Assert.Equal(3, d.Files.Count);
        Assert.All(d.Files, f => Assert.Equal(ChangeKind.Added, f.Kind));
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(3)), d.AuthorTime);
    }

    [Fact]
    public async Task GetAsync_message_round_trips_exactly()
    {
        var (repo, _, c2) = TwoCommits();
        using var _r = repo;

        var d = await NewService().GetAsync(repo.Root, c2, default);

        Assert.Equal("İkinci commit\n\nAçıklama\n\nson satır", d.Message);
    }

    [Fact]
    public async Task GetFileAtAsync_returns_content_or_null()
    {
        var (repo, c1, _) = TwoCommits();
        using var _r = repo;
        var svc = NewService();

        Assert.Equal("one\ntwo\n", await svc.GetFileAtAsync(repo.Root, c1, "a.txt", default));
        Assert.Null(await svc.GetFileAtAsync(repo.Root, c1, "missing.txt", default));
    }
}

using GitLineHistory.Core.Compare;
using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;
using GitLineHistory.Core.Search;

namespace GitLineHistory.Core.Tests;

public class SearchCompareTests
{
    private static GitRunner Runner() => new(TestRepo.GitExe);
    private static DateTimeOffset Day(int d) => new(2026, 5, d, 9, 0, 0, TimeSpan.Zero);

    private sealed record Shas(string C1, string C2, string C3, string O1);

    private static Shas Build(TestRepo repo)
    {
        repo.WriteFile("src/Login.cs", "class Login {}\n");
        var c1 = repo.Commit("Add login form", TestRepo.Alice, Day(1));
        repo.WriteFile("tools/cli.txt", "parse -v\n");
        var c2 = repo.Commit("Fix -v flag parsing", TestRepo.Bob, Day(2));
        repo.WriteFile("src/Login.cs", "class Login { TokenValidator v; }\n");
        var c3 = repo.Commit("refactor", TestRepo.Alice, Day(3));
        repo.Git("checkout", "-q", "-b", "other", c1);
        repo.WriteFile("other.txt", "o\n");
        var o1 = repo.Commit("Other work", TestRepo.Bob, Day(4));
        repo.Git("checkout", "-q", "main");
        return new Shas(c1, c2, c3, o1);
    }

    private static async Task<string[]> Search(TestRepo repo, SearchMode mode, string text, bool all = false) =>
        (await new SearchService(Runner()).SearchAsync(repo.Root, new SearchQuery(mode, text, all), 500, default))
        .Select(e => e.Sha).ToArray();

    [Fact]
    public async Task Search_modes_find_the_right_commits()
    {
        using var repo = TestRepo.Create();
        var s = Build(repo);

        Assert.Equal(new[] { s.C1 }, await Search(repo, SearchMode.Message, "LOGIN"));
        Assert.Equal(new[] { s.C2 }, await Search(repo, SearchMode.Message, "-v"));
        Assert.Equal(new[] { s.C2 }, await Search(repo, SearchMode.Author, "bob"));
        Assert.Equal(new[] { s.O1, s.C2 }, await Search(repo, SearchMode.Author, "bob", all: true));
        Assert.Equal(new[] { s.C2 }, await Search(repo, SearchMode.Sha, s.C2.Substring(0, 7)));
        Assert.Equal(new[] { s.C3, s.C1 }, await Search(repo, SearchMode.File, "login"));
        Assert.Equal(new[] { s.C3 }, await Search(repo, SearchMode.Changes, "TokenValidator"));
        Assert.Equal(new[] { s.C3 }, await Search(repo, SearchMode.ChangesRegex, "Token[A-Z]alidator"));
    }

    [Theory]
    [InlineData(SearchMode.Sha, "zzzz")]
    [InlineData(SearchMode.Sha, "-v")]
    [InlineData(SearchMode.Message, "")]
    [InlineData(SearchMode.Message, "no such words")]
    public async Task Search_without_matches_is_empty(SearchMode mode, string text)
    {
        using var repo = TestRepo.Create();
        Build(repo);
        Assert.Empty(await Search(repo, mode, text));
    }

    [Fact]
    public async Task Search_result_has_author_date_and_subject()
    {
        using var repo = TestRepo.Create();
        var s = Build(repo);
        var e = (await new SearchService(Runner()).SearchAsync(repo.Root, new SearchQuery(SearchMode.Sha, s.C2, false), 500, default)).Single();
        Assert.Equal("Bob Example", e.AuthorName);
        Assert.Equal(Day(2), e.AuthorTime);
        Assert.Equal("Fix -v flag parsing", e.Subject);
    }

    [Fact]
    public async Task Compare_two_branches()
    {
        using var repo = TestRepo.Create();
        var s = Build(repo);

        var r = await new CompareService(Runner()).CompareAsync(repo.Root, "main", "other", default);

        Assert.Equal(new[] { s.C3, s.C2 }, r.OnlyLeft.Select(e => e.Sha));
        Assert.Equal(new[] { s.O1 }, r.OnlyRight.Select(e => e.Sha));
        var files = r.Files.ToDictionary(f => f.Path);
        Assert.Equal(3, files.Count);
        Assert.Equal(ChangeKind.Added, files["other.txt"].Kind);
        Assert.Equal(1, files["other.txt"].Added);
        Assert.Equal(ChangeKind.Deleted, files["tools/cli.txt"].Kind);
        Assert.Equal(ChangeKind.Modified, files["src/Login.cs"].Kind);
    }

    [Fact]
    public async Task Compare_with_working_tree()
    {
        using var repo = TestRepo.Create();
        Build(repo);
        repo.WriteFile("tools/cli.txt", "parse -v\nparse -q\n");

        var r = await new CompareService(Runner()).CompareAsync(repo.Root, "HEAD", null, default);

        Assert.Empty(r.OnlyLeft);
        Assert.Empty(r.OnlyRight);
        var f = Assert.Single(r.Files);
        Assert.Equal("tools/cli.txt", f.Path);
        Assert.Equal(ChangeKind.Modified, f.Kind);
        Assert.Equal(1, f.Added);
    }

    [Theory]
    [InlineData("-x")]
    [InlineData("--output=x")]
    [InlineData("nope")]
    [InlineData("")]
    public async Task Compare_rejects_unsafe_or_unknown_refs(string bad)
    {
        using var repo = TestRepo.Create();
        Build(repo);
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => new CompareService(Runner()).CompareAsync(repo.Root, bad, "main", default));
        Assert.Contains("Unknown ref", ex.Message);
    }

    [Fact]
    public async Task Invalid_regex_is_reported_not_treated_as_no_match()
    {
        using var repo = TestRepo.Create();
        Build(repo);
        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            new SearchService(Runner()).SearchAsync(repo.Root, new SearchQuery(SearchMode.ChangesRegex, "Token[", false), 500, default));
        Assert.Contains("Invalid search pattern", ex.Message);
    }

    [Fact]
    public async Task Search_all_branches_skips_notes()
    {
        using var repo = TestRepo.Create();
        var s = Build(repo);
        repo.Git("notes", "add", "-m", "Fix -v flag parsing note", s.C1);
        Assert.Equal(new[] { s.C2 }, await Search(repo, SearchMode.Message, "flag parsing", all: true));
    }
}

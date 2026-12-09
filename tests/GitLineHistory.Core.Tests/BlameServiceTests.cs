using GitLineHistory.Core.Blame;
using GitLineHistory.Core.Git;

namespace GitLineHistory.Core.Tests;

public class BlameServiceTests
{
    private static readonly GitRunner Runner = new(TestRepo.GitExe);
    private static BlameService NewService() => new(Runner);
    private static async Task<RepoInfo> Info(TestRepo repo, string rel) =>
        (await new RepoLocator(Runner).FindAsync(repo.FullPath(rel), default))!;

    [Fact]
    public async Task BlameBufferAsync_attributes_lines_to_commits()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "a\nb\n");
        repo.Commit("one", TestRepo.Alice);
        repo.WriteFile("a.txt", "a\nb\nc\n");
        repo.Commit("two", TestRepo.Bob);

        var r = await NewService().BlameBufferAsync(await Info(repo, "a.txt"), "a\nb\nc\n", default);

        Assert.Equal(3, r.Lines.Count);
        Assert.Equal("Alice Example", r.Lines[0].Commit.AuthorName);
        Assert.Equal("Bob Example", r.Lines[2].Commit.AuthorName);
        Assert.Equal("two", r.Lines[2].Commit.Summary);
    }

    [Fact]
    public async Task BlameBufferAsync_marks_unsaved_inserted_line_uncommitted()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "a\nb\nc\n");
        repo.Commit("one");

        var r = await NewService().BlameBufferAsync(await Info(repo, "a.txt"), "a\nNEW\nb\nc\n", default);

        Assert.Equal(4, r.Lines.Count);
        Assert.True(r.Lines[1].Commit.IsUncommitted);
        Assert.Equal("Alice Example", r.Lines[2].Commit.AuthorName);
        Assert.Equal(2, r.Lines[2].OriginalLine);
    }

    [Fact]
    public async Task BlameBufferAsync_handles_crlf_buffer()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "a\nb\n");
        repo.Commit("one");

        var r = await NewService().BlameBufferAsync(await Info(repo, "a.txt"), "a\r\nb\r\n", default);

        Assert.Equal(2, r.Lines.Count);
        Assert.DoesNotContain(r.Lines, l => l.Commit.IsUncommitted);
    }

    [Fact]
    public async Task BlameBufferAsync_handles_crlf_committed_file()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "a\r\nb\r\n");
        repo.Commit("one");

        var r = await NewService().BlameBufferAsync(await Info(repo, "a.txt"), "a\r\nb\r\n", default);

        Assert.Equal(2, r.Lines.Count);
        Assert.DoesNotContain(r.Lines, l => l.Commit.IsUncommitted);
    }

    [Fact]
    public async Task BlameBufferAsync_path_with_spaces_and_turkish_chars()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("src/Müşteri Raporu.cs", "x\ny\n");
        repo.Commit("add");

        var r = await NewService().BlameBufferAsync(await Info(repo, "src/Müşteri Raporu.cs"), "x\ny\n", default);

        Assert.Equal(2, r.Lines.Count);
        Assert.Equal("src/Müşteri Raporu.cs", r.Lines[0].Commit.Filename);
    }

    [Fact]
    public async Task BlameBufferAsync_untracked_file_returns_empty()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "a\n");
        repo.Commit("one");
        repo.WriteFile("new.txt", "n\n");

        var r = await NewService().BlameBufferAsync(await Info(repo, "new.txt"), "n\n", default);

        Assert.Empty(r.Lines);
    }

    [Fact]
    public async Task BlameRevisionAsync_follows_previous_path_after_rename()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("old.cs", "one\ntwo\n");
        repo.Commit("add old");
        repo.Git("mv", "old.cs", "new.cs");
        repo.Commit("rename");
        repo.WriteFile("new.cs", "ONE\ntwo\n");
        var head = repo.Commit("edit");

        var svc = NewService();
        var info = await Info(repo, "new.cs");
        var now = await svc.BlameRevisionAsync(info, head, "new.cs", default);
        var line1 = now.Lines[0].Commit;

        Assert.Equal(head, line1.Sha);
        Assert.Equal("new.cs", line1.PreviousPath);
        var mid = await svc.BlameRevisionAsync(info, line1.PreviousSha!, line1.PreviousPath!, default);
        Assert.Equal("old.cs", mid.Lines[0].Commit.Filename);
        Assert.Equal(2, mid.Lines.Count);
    }

    [Fact]
    public async Task BlameBufferAsync_unaffected_by_utf8_console_input_encoding()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "ğüş\nb\n");
        repo.Commit("one");

        var original = Console.InputEncoding;
        try
        {
            try { Console.InputEncoding = new System.Text.UTF8Encoding(true); }
            catch (IOException) { return; } // no console attached: nothing to prove here

            var r = await NewService().BlameBufferAsync(await Info(repo, "a.txt"), "ğüş\nb\n", default);

            Assert.Equal(2, r.Lines.Count);
            Assert.DoesNotContain(r.Lines, l => l.Commit.IsUncommitted);
        }
        finally
        {
            try { Console.InputEncoding = original; } catch (IOException) { }
        }
    }

    [Theory]
    [InlineData("a\rX\nb\n")]
    [InlineData("a\u2028X\nb\n")]
    [InlineData("a\u2029X\nb\n")]
    [InlineData("a\u0085X\nb\n")]
    public async Task BlameBufferAsync_returns_empty_when_editor_and_git_count_lines_differently(string buffer)
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "a\nb\n");
        repo.Commit("one");

        var r = await NewService().BlameBufferAsync(await Info(repo, "a.txt"), buffer, default);

        Assert.Empty(r.Lines);
    }

    [Fact]
    public void ExpectedLineCount_matches_git_counting()
    {
        Assert.Equal(2, BlameService.GitLineCount("a\nb\n"));
        Assert.Equal(2, BlameService.GitLineCount("a\r\nb"));
        Assert.Equal(0, BlameService.GitLineCount(""));
    }
}

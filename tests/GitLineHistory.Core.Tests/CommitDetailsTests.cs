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
}

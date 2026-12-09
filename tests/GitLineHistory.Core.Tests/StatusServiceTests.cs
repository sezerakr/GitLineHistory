using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;
using GitLineHistory.Core.WorkingTree;

namespace GitLineHistory.Core.Tests;

public class StatusServiceTests
{
    private static StatusService NewService() => new(new GitRunner(TestRepo.GitExe));

    [Fact]
    public async Task Clean_repo_has_no_changes()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "a\n");
        repo.Commit("one");
        Assert.Empty(await NewService().GetChangesAsync(repo.Root, default));
    }

    [Fact]
    public async Task Lists_modified_staged_deleted_renamed_and_untracked()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("mod file.txt", "1\n2\n");
        repo.WriteFile("staged.txt", "s\n");
        repo.WriteFile("gone.txt", "g\n");
        repo.WriteFile("old.txt", "rename me\nline 2\nline 3\nline 4\n");
        repo.Commit("one");

        repo.WriteFile("mod file.txt", "1\nTWO\n3\n");
        repo.WriteFile("staged.txt", "s\nmore\n");
        repo.Git("add", "staged.txt");
        File.Delete(repo.FullPath("gone.txt"));
        repo.Git("mv", "old.txt", "new.txt");
        repo.WriteFile("new dir/üntracked.txt", "u\n");

        var changes = (await NewService().GetChangesAsync(repo.Root, default)).ToDictionary(c => c.Path);

        Assert.Equal(ChangeKind.Modified, changes["mod file.txt"].Kind);
        Assert.Equal(2, changes["mod file.txt"].Added);
        Assert.Equal(1, changes["mod file.txt"].Deleted);
        Assert.Equal(ChangeKind.Modified, changes["staged.txt"].Kind);
        Assert.Equal(1, changes["staged.txt"].Added);
        Assert.Equal(ChangeKind.Deleted, changes["gone.txt"].Kind);
        Assert.Equal(ChangeKind.Renamed, changes["new.txt"].Kind);
        Assert.Equal("old.txt", changes["new.txt"].OldPath);
        Assert.Equal(ChangeKind.Untracked, changes["new dir/üntracked.txt"].Kind);
        Assert.Null(changes["new dir/üntracked.txt"].Added);
        Assert.Equal(5, changes.Count);
    }

    [Fact]
    public async Task Unborn_repo_lists_new_files()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "a\n");
        repo.WriteFile("b.txt", "b\n");
        repo.Git("add", "b.txt");

        var changes = (await NewService().GetChangesAsync(repo.Root, default)).ToDictionary(c => c.Path);

        Assert.Equal(ChangeKind.Untracked, changes["a.txt"].Kind);
        Assert.Equal(ChangeKind.Added, changes["b.txt"].Kind);
    }
}

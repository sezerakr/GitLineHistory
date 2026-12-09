using GitLineHistory.Core.Blame;

namespace GitLineHistory.Core.Tests;

public class BlameBlocksTests
{
    private static readonly DateTimeOffset Epoch = new(1970, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static CommitInfo C(string sha) =>
        new(sha, "n", "e", Epoch, "n", Epoch, "s", null, null, "f");

    [Fact]
    public void Group_merges_consecutive_lines_of_same_commit()
    {
        var a = C(new string('a', 40));
        var b = C(new string('b', 40));
        var r = new BlameResult(new[] { new BlameLine(1, 1, a), new BlameLine(2, 2, a), new BlameLine(3, 1, b), new BlameLine(4, 3, a) });

        var blocks = BlameBlocks.Group(r);

        Assert.Equal(new[] { (1, 2, a.Sha), (3, 3, b.Sha), (4, 4, a.Sha) },
            blocks.Select(x => (x.StartLine, x.EndLine, x.Commit.Sha)));
    }

    [Fact]
    public void Group_empty_result_is_empty()
    {
        Assert.Empty(BlameBlocks.Group(BlameResult.Empty));
    }
}

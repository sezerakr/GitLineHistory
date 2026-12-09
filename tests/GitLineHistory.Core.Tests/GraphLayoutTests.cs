using GitLineHistory.Core.Graph;

namespace GitLineHistory.Core.Tests;

public class GraphLayoutTests
{
    private static (string, IReadOnlyList<string>) C(string sha, params string[] parents) => (sha, parents);

    private static GraphSegment Top(int from, int to) => new(from, to, 0, true);
    private static GraphSegment Bottom(int from, int to) => new(from, to, 0, false);

    /// <summary>Segments without colours, for shape assertions.</summary>
    private static IEnumerable<GraphSegment> Shape(GraphRow row) => row.Segments.Select(s => s with { Color = 0 });

    [Fact]
    public void Linear_history_stays_in_column_zero()
    {
        var rows = new GraphLayout().Add(new[] { C("a", "b"), C("b", "c"), C("c") });
        Assert.All(rows, r => Assert.Equal(0, r.Column));
        Assert.Equal(new[] { Bottom(0, 0) }, Shape(rows[0]));
        Assert.Equal(new[] { Top(0, 0), Bottom(0, 0) }, Shape(rows[1]));
        Assert.Equal(new[] { Top(0, 0) }, Shape(rows[2]));
        Assert.All(rows, r => Assert.Equal(1, r.Width));
    }

    [Fact]
    public void Merge_opens_a_lane_that_rejoins_at_the_fork()
    {
        var rows = new GraphLayout().Add(new[] { C("m", "c3", "f1"), C("c3", "c1"), C("f1", "c1"), C("c1") });

        Assert.Equal(new[] { Bottom(0, 0), Bottom(0, 1) }, Shape(rows[0]));
        Assert.Equal(0, rows[1].Column);
        Assert.Equal(new[] { Top(0, 0), Top(1, 1), Bottom(0, 0), Bottom(1, 1) }, Shape(rows[1]).OrderBy(s => !s.IsTop).ThenBy(s => s.From));
        Assert.Equal(1, rows[2].Column);
        Assert.Equal(new[] { Top(0, 0), Top(1, 1), Bottom(0, 0), Bottom(1, 0) }, Shape(rows[2]).OrderBy(s => !s.IsTop).ThenBy(s => s.From));
        Assert.Equal(0, rows[3].Column);
        Assert.Equal(new[] { Top(0, 0) }, Shape(rows[3]));
        Assert.Equal(2, rows[0].Width);
        Assert.Equal(1, rows[3].Width);
    }

    [Fact]
    public void Branch_lane_has_its_own_colour()
    {
        var rows = new GraphLayout().Add(new[] { C("m", "c3", "f1"), C("c3", "c1"), C("f1", "c1"), C("c1") });
        Assert.NotEqual(rows[1].Color, rows[2].Color);
        Assert.Equal(rows[2].Color, rows[0].Segments.Single(s => s.To == 1).Color);
    }

    [Fact]
    public void Octopus_merge_opens_two_lanes()
    {
        var rows = new GraphLayout().Add(new[] { C("o", "a", "b", "c"), C("a"), C("b"), C("c") });
        Assert.Equal(new[] { Bottom(0, 0), Bottom(0, 1), Bottom(0, 2) }, Shape(rows[0]));
        Assert.Equal(new[] { 0, 1, 2 }, rows.Skip(1).Select(r => r.Column));
    }

    [Fact]
    public void Second_branch_tip_gets_a_new_column()
    {
        var rows = new GraphLayout().Add(new[] { C("w", "m"), C("t", "x"), C("m", "x"), C("x") });
        Assert.Equal(0, rows[0].Column);
        Assert.Equal(1, rows[1].Column);
        Assert.Equal(0, rows[2].Column);
        Assert.Contains(Top(1, 0), Shape(rows[3]));
    }

    [Fact]
    public void Layout_continues_across_pages()
    {
        var all = new[] { C("m", "c3", "f1"), C("c3", "c1"), C("f1", "c1"), C("c1") };
        var whole = new GraphLayout().Add(all);
        var paged = new GraphLayout();
        var rows = paged.Add(all.Take(2).ToList()).Concat(paged.Add(all.Skip(2).ToList())).ToList();
        Assert.Equal(whole.Count, rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            Assert.Equal(whole[i].Column, rows[i].Column);
            Assert.Equal(whole[i].Segments, rows[i].Segments);
        }
    }
}

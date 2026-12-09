using GitLineHistory.Core.Charts;
using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;

namespace GitLineHistory.Core.Tests;

public class VisualHistoryTests
{
    private static DateTimeOffset Day(int d) => new(2026, 6, d, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Service_returns_line_counts_per_commit_across_a_rename()
    {
        using var repo = TestRepo.Create();
        repo.WriteFile("a.txt", "one\ntwo\nthree\n");
        var c1 = repo.Commit("add", TestRepo.Alice, Day(1));
        repo.WriteFile("a.txt", "one\nTWO\nthree\n");
        var c2 = repo.Commit("edit", TestRepo.Bob, Day(2));
        repo.Git("mv", "a.txt", "b.txt");
        repo.WriteFile("b.txt", "one\nTWO\nthree\nfour\n");
        var c3 = repo.Commit("rename", TestRepo.Alice, Day(3));

        var runner = new GitRunner(TestRepo.GitExe);
        var points = await new VisualHistoryService(runner, new HistoryService(runner))
            .GetAsync(new RepoInfo(repo.Root, "b.txt"), default);

        Assert.Equal(new[] { c3, c2, c1 }, points.Select(p => p.Sha));
        Assert.Equal((1, 0), (points[0].Added, points[0].Deleted));
        Assert.Equal((1, 1), (points[1].Added, points[1].Deleted));
        Assert.Equal((3, 0), (points[2].Added, points[2].Deleted));
        Assert.Equal("bob@example.com", points[1].AuthorEmail);
        Assert.Equal("Bob Example", points[1].AuthorName);
        Assert.Equal("a.txt", points[2].Path);
        Assert.Equal("b.txt", points[0].Path);
        Assert.Equal("edit", points[1].Subject);
    }

    private static TimelinePoint P(string author, DateTimeOffset t, int added = 1, int deleted = 0) =>
        new(Guid.NewGuid().ToString("N"), author, author.ToLowerInvariant() + "@example.com", t, added, deleted, "s", "f");

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void X_grows_with_time_inside_the_plot()
    {
        var m = TimelineLayout.Compute(new[] { P("A", Now.AddDays(-30)), P("A", Now.AddDays(-20)), P("B", Now.AddDays(-1)) }, Now, null, 800, 300);
        var xs = m.Bubbles.OrderBy(b => b.Point.Time).Select(b => b.X).ToList();
        Assert.True(xs[0] < xs[1] && xs[1] < xs[2]);
        Assert.All(xs, x => Assert.InRange(x, m.PlotLeft, m.PlotRight));
    }

    [Fact]
    public void Range_drops_older_points()
    {
        var m = TimelineLayout.Compute(new[] { P("A", Now.AddDays(-400)), P("A", Now.AddDays(-10)) }, Now, TimeSpan.FromDays(365), 800, 300);
        Assert.Single(m.Bubbles);
    }

    [Fact]
    public void Authors_beyond_eight_go_to_others()
    {
        var points = Enumerable.Range(0, 10).Select(i => P("Author" + i, Now.AddDays(-i))).ToList();
        points.Add(P("Top", Now.AddDays(-3)));
        points.Add(P("Top", Now.AddDays(-4)));
        var m = TimelineLayout.Compute(points, Now, null, 800, 300);
        Assert.Equal(9, m.Authors.Count);
        Assert.Equal("Top", m.Authors[0]);
        Assert.Equal("Others", m.Authors[8]);
        Assert.Equal(9, m.LaneY.Count);
        Assert.All(m.Bubbles, b => Assert.Equal(m.LaneY[b.AuthorIndex], b.Y));
    }

    [Theory]
    [InlineData(0, 0, 3)]
    [InlineData(4, 0, 6)]
    [InlineData(9000, 1000, 16)]
    public void Radius_grows_with_changes_and_is_clamped(int added, int deleted, double radius)
    {
        var m = TimelineLayout.Compute(new[] { P("A", Now, added, deleted) }, Now, null, 800, 300);
        Assert.Equal(radius, m.Bubbles[0].R, 3);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(40)]
    [InlineData(365)]
    [InlineData(3650)]
    public void Ticks_are_few_and_inside_the_plot(int spanDays)
    {
        var m = TimelineLayout.Compute(new[] { P("A", Now.AddDays(-spanDays)), P("A", Now) }, Now, null, 800, 300);
        Assert.InRange(m.Ticks.Count, 1, 8);
        Assert.All(m.Ticks, t => Assert.InRange(t.X, m.PlotLeft, m.PlotRight));
    }

    [Fact]
    public void Single_point_is_centred_and_hit_testable()
    {
        var m = TimelineLayout.Compute(new[] { P("A", Now) }, Now, null, 800, 300);
        var b = Assert.Single(m.Bubbles);
        Assert.Equal((m.PlotLeft + m.PlotRight) / 2, b.X, 3);
        Assert.Same(b, m.HitTest(b.X + 1, b.Y - 1));
        Assert.Null(m.HitTest(b.X + 100, b.Y));
    }

    [Fact]
    public void Bars_scale_to_the_largest_change()
    {
        var m = TimelineLayout.Compute(new[] { P("A", Now.AddDays(-1), 10, 5), P("A", Now, 2, 0) }, Now, null, 800, 300);
        var big = m.Bars.Single(b => b.AddHeight > 0 && b.DeleteHeight > 0);
        Assert.Equal(big.AddHeight, 2 * big.DeleteHeight, 3);
        Assert.True(m.Bars.Max(b => b.AddHeight) <= m.BarHalfHeight + 0.001);
    }

    [Fact]
    public void No_points_gives_an_empty_model()
    {
        var m = TimelineLayout.Compute(Array.Empty<TimelinePoint>(), Now, null, 800, 300);
        Assert.Empty(m.Bubbles);
        Assert.Empty(m.Ticks);
    }
}

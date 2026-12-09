using GitLineHistory.Core.Blame;

namespace GitLineHistory.Core.Tests;

public class BlameParserTests
{
    private const string A = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string B = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string P = "cccccccccccccccccccccccccccccccccccccccc";

    private static BlameResult Sample() =>
        BlameParser.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "porcelain-sample.txt")));

    [Fact]
    public void Parse_reuses_commit_headers_seen_once()
    {
        var r = Sample();
        Assert.Equal(4, r.Lines.Count);
        Assert.Equal(new[] { A, A, B, A }, r.Lines.Select(l => l.Commit.Sha));
        Assert.Equal("Alice Example", r.Lines[3].Commit.AuthorName);
        Assert.Equal(Enumerable.Range(1, 4), r.Lines.Select(l => l.FinalLine));
    }

    [Fact]
    public void Parse_reads_times_with_timezone()
    {
        var r = Sample();
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000).ToOffset(TimeSpan.FromHours(3)), r.Lines[0].Commit.AuthorTime);
        Assert.Equal(TimeSpan.FromHours(3), r.Lines[0].Commit.AuthorTime.Offset);
        Assert.Equal(-TimeSpan.FromMinutes(90), r.Lines[2].Commit.AuthorTime.Offset);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000100), r.Lines[0].Commit.CommitterTime);
    }

    [Fact]
    public void Parse_reads_previous_email_summary_and_original_line()
    {
        var r = Sample();
        var a = r.Lines[1].Commit;
        Assert.Equal(P, a.PreviousSha);
        Assert.Equal("old/name.cs", a.PreviousPath);
        Assert.Equal("alice@example.com", a.AuthorEmail);
        Assert.Equal("First commit", a.Summary);
        Assert.Equal("src/name.cs", a.Filename);
        Assert.Null(r.Lines[2].Commit.PreviousSha);
        Assert.Equal(2, r.Lines[1].OriginalLine);
        Assert.Equal("aaaaaaaa", a.ShortSha);
    }

    [Fact]
    public void Parse_unicode_author_and_empty_summary()
    {
        var text = string.Join("\n",
            $"{A} 1 1 1", "author Şükrü Örnek", "author-mail <sukru@example.com>", "author-time 1700000000", "author-tz +0000",
            "committer Şükrü Örnek", "committer-mail <sukru@example.com>", "committer-time 1700000000", "committer-tz +0000",
            "summary ", "filename a.txt", "\tx",
            $"{B} 1 2 1", "author Bob Example", "author-mail <bob@example.com>", "author-time 1700000000", "author-tz +0000",
            "committer Bob Example", "committer-mail <bob@example.com>", "committer-time 1700000000", "committer-tz +0000",
            "summary fix • tabs\there", "filename a.txt", "\ty") + "\n";

        var r = BlameParser.Parse(text);

        Assert.Equal("Şükrü Örnek", r.Lines[0].Commit.AuthorName);
        Assert.Equal("", r.Lines[0].Commit.Summary);
        Assert.Equal("fix • tabs\there", r.Lines[1].Commit.Summary);
    }

    [Fact]
    public void Parse_uncommitted_line()
    {
        var text = string.Join("\n",
            $"{BlameConstants.UncommittedSha} 1 1 1", "author External file (--contents)", "author-mail <external.file>",
            "author-time 1700000000", "author-tz +0000", "committer External file (--contents)", "committer-mail <external.file>",
            "committer-time 1700000000", "committer-tz +0000", "summary Version of a.txt from -", "filename a.txt", "\tnew") + "\n";

        Assert.True(BlameParser.Parse(text).Lines[0].Commit.IsUncommitted);
    }

    [Fact]
    public void Parse_empty_input_is_empty()
    {
        Assert.Empty(BlameParser.Parse("").Lines);
    }
}

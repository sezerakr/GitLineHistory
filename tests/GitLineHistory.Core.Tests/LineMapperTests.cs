using GitLineHistory.Core.History;

namespace GitLineHistory.Core.Tests;

public class LineMapperTests
{
    private const string Head = "L1\nL2\nL3\nL4\nL5\n";

    [Fact]
    public void Unchanged_maps_identically() =>
        Assert.Equal((2, 4), LineMapper.MapToHead(Head, Head, 2, 4));

    [Fact]
    public void Insertion_above_shifts_range() =>
        Assert.Equal((2, 4), LineMapper.MapToHead(Head, "NEW\nL1\nL2\nL3\nL4\nL5\n", 3, 5));

    [Fact]
    public void Insertion_inside_range_is_dropped() =>
        Assert.Equal((2, 3), LineMapper.MapToHead(Head, "L1\nL2\nX\nL3\nL4\nL5\n", 2, 4));

    [Fact]
    public void Deletion_inside_range_spans_the_gap() =>
        Assert.Equal((2, 4), LineMapper.MapToHead(Head, "L1\nL2\nL4\nL5\n", 2, 3));

    [Fact]
    public void Only_new_lines_maps_to_null() =>
        Assert.Null(LineMapper.MapToHead(Head, "NEW\nL1\nL2\nL3\nL4\nL5\n", 1, 1));

    [Fact]
    public void Crlf_buffer_matches_lf_head() =>
        Assert.Equal((2, 4), LineMapper.MapToHead(Head, Head.Replace("\n", "\r\n"), 2, 4));

    [Fact]
    public void Modified_line_in_range_is_dropped() =>
        Assert.Equal((1, 3), LineMapper.MapToHead(Head, "L1\nCHANGED\nL3\nL4\nL5\n", 1, 3));

    [Fact]
    public void Range_is_clamped_to_buffer() =>
        Assert.Equal((4, 5), LineMapper.MapToHead(Head, Head, 4, 99));
}

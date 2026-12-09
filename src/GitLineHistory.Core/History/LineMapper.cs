using System;
using System.Collections.Generic;

namespace GitLineHistory.Core.History
{
    /// <summary>Maps editor (buffer) line numbers to HEAD line numbers through a line diff.</summary>
    public static class LineMapper
    {
        /// <summary>Above this many cells the middle of the diff isn't aligned; only the common prefix/suffix map.</summary>
        private const long MaxDiffCells = 4_000_000;

        /// <summary>
        /// Maps the 1-based inclusive buffer range to the smallest HEAD range covering its unchanged lines,
        /// or null when none of the lines exist in HEAD.
        /// </summary>
        public static (int Start, int End)? MapToHead(string headText, string bufferText, int bufferStart, int bufferEnd)
        {
            var head = SplitLines(headText);
            var buffer = SplitLines(bufferText);
            var map = Map(head, buffer);

            var start = Math.Max(1, bufferStart);
            var end = Math.Min(buffer.Count, bufferEnd);
            int? min = null, max = null;
            for (var i = start; i <= end; i++)
            {
                var h = map[i - 1];
                if (h == 0) continue;
                min = min == null ? h : Math.Min(min.Value, h);
                max = max == null ? h : Math.Max(max.Value, h);
            }
            return min == null ? null : (min.Value, max!.Value);
        }

        /// <summary>For each buffer line (0-based index), the 1-based HEAD line it is unchanged from, or 0.</summary>
        internal static int[] Map(IReadOnlyList<string> head, IReadOnlyList<string> buffer)
        {
            var map = new int[buffer.Count];
            var prefix = 0;
            while (prefix < head.Count && prefix < buffer.Count && head[prefix] == buffer[prefix])
            {
                map[prefix] = prefix + 1;
                prefix++;
            }

            var suffix = 0;
            while (suffix < head.Count - prefix && suffix < buffer.Count - prefix &&
                   head[head.Count - 1 - suffix] == buffer[buffer.Count - 1 - suffix])
            {
                map[buffer.Count - 1 - suffix] = head.Count - suffix;
                suffix++;
            }

            int n = head.Count - prefix - suffix, m = buffer.Count - prefix - suffix;
            if (n > 0 && m > 0 && (long)n * m <= MaxDiffCells)
                AlignMiddle(head, buffer, prefix, n, m, map);
            return map;
        }

        /// <summary>Longest-common-subsequence alignment of head[prefix..prefix+n) with buffer[prefix..prefix+m).</summary>
        private static void AlignMiddle(IReadOnlyList<string> head, IReadOnlyList<string> buffer, int prefix, int n, int m, int[] map)
        {
            var lcs = new int[n + 1, m + 1];
            for (var i = n - 1; i >= 0; i--)
                for (var j = m - 1; j >= 0; j--)
                    lcs[i, j] = head[prefix + i] == buffer[prefix + j]
                        ? lcs[i + 1, j + 1] + 1
                        : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);

            int x = 0, y = 0;
            while (x < n && y < m)
            {
                if (head[prefix + x] == buffer[prefix + y])
                {
                    map[prefix + y] = prefix + x + 1;
                    x++;
                    y++;
                }
                else if (lcs[x + 1, y] >= lcs[x, y + 1]) x++;
                else y++;
            }
        }

        internal static List<string> SplitLines(string text)
        {
            var lines = new List<string>(text.Replace("\r\n", "\n").Split('\n'));
            if (lines.Count > 0 && lines[lines.Count - 1].Length == 0) lines.RemoveAt(lines.Count - 1);
            return lines;
        }
    }
}

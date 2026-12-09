using System;
using System.Collections.Generic;
using System.Globalization;

namespace GitLineHistory.Core.Blame
{
    /// <summary>Parses <c>git blame --porcelain</c> output.</summary>
    public static class BlameParser
    {
        private sealed class Builder
        {
            public string Sha = "";
            public string AuthorName = "", AuthorEmail = "", CommitterName = "", Summary = "", Filename = "";
            public long AuthorTime, CommitterTime;
            public TimeSpan AuthorTz, CommitterTz;
            public string? PreviousSha, PreviousPath;
            public CommitInfo? Built;

            public CommitInfo Build() => Built ??= new CommitInfo(
                Sha, AuthorName, AuthorEmail,
                DateTimeOffset.FromUnixTimeSeconds(AuthorTime).ToOffset(AuthorTz),
                CommitterName,
                DateTimeOffset.FromUnixTimeSeconds(CommitterTime).ToOffset(CommitterTz),
                Summary, PreviousSha, PreviousPath, Filename);
        }

        public static BlameResult Parse(string porcelain)
        {
            if (string.IsNullOrEmpty(porcelain)) return BlameResult.Empty;

            var commits = new Dictionary<string, Builder>(StringComparer.Ordinal);
            var lines = new List<BlameLine>();
            Builder? current = null;
            int originalLine = 0, finalLine = 0;

            foreach (var line in SplitLines(porcelain))
            {
                if (line.Length > 0 && line[0] == '\t')
                {
                    if (current != null)
                        lines.Add(new BlameLine(finalLine, originalLine, current.Build()));
                    current = null;
                    continue;
                }

                if (current == null)
                {
                    // Header: <sha> <orig> <final> [<count>]
                    var parts = line.Split(' ');
                    if (parts.Length < 3 || parts[0].Length != 40) continue;
                    if (!commits.TryGetValue(parts[0], out current))
                    {
                        current = new Builder { Sha = parts[0] };
                        commits[parts[0]] = current;
                    }
                    originalLine = int.Parse(parts[1], CultureInfo.InvariantCulture);
                    finalLine = int.Parse(parts[2], CultureInfo.InvariantCulture);
                    continue;
                }

                if (current.Built != null) continue; // details already known; e.g. repeated 'filename'

                var space = line.IndexOf(' ');
                var key = space < 0 ? line : line.Substring(0, space);
                var value = space < 0 ? "" : line.Substring(space + 1);
                switch (key)
                {
                    case "author": current.AuthorName = value; break;
                    case "author-mail": current.AuthorEmail = value.Trim('<', '>'); break;
                    case "author-time": current.AuthorTime = long.Parse(value, CultureInfo.InvariantCulture); break;
                    case "author-tz": current.AuthorTz = ParseTz(value); break;
                    case "committer": current.CommitterName = value; break;
                    case "committer-time": current.CommitterTime = long.Parse(value, CultureInfo.InvariantCulture); break;
                    case "committer-tz": current.CommitterTz = ParseTz(value); break;
                    case "summary": current.Summary = value; break;
                    case "filename": current.Filename = value; break;
                    case "previous":
                        var sp = value.IndexOf(' ');
                        if (sp > 0)
                        {
                            current.PreviousSha = value.Substring(0, sp);
                            current.PreviousPath = value.Substring(sp + 1);
                        }
                        break;
                }
            }

            return new BlameResult(lines);
        }

        private static IEnumerable<string> SplitLines(string text)
        {
            var start = 0;
            while (start < text.Length)
            {
                var nl = text.IndexOf('\n', start);
                if (nl < 0)
                {
                    yield return text.Substring(start);
                    yield break;
                }
                yield return text.Substring(start, nl - start);
                start = nl + 1;
            }
        }

        private static TimeSpan ParseTz(string tz)
        {
            if (tz.Length != 5) return TimeSpan.Zero;
            var sign = tz[0] == '-' ? -1 : 1;
            var hours = int.Parse(tz.Substring(1, 2), CultureInfo.InvariantCulture);
            var minutes = int.Parse(tz.Substring(3, 2), CultureInfo.InvariantCulture);
            return TimeSpan.FromMinutes(sign * (hours * 60 + minutes));
        }
    }
}

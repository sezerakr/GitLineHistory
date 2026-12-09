using System;
using System.Globalization;
using GitLineHistory.Core.Blame;
using GitLineHistory.Core.Settings;

namespace GitLineHistory.Core.Formatting
{
    public static class BlameText
    {
        public const string UncommittedInline = "You • Uncommitted change";

        /// <summary>"Author, 3 days ago • Subject" for the end of the caret line.</summary>
        public static string Inline(CommitInfo c, DateTimeOffset now, DateFormat format)
        {
            if (c.IsUncommitted) return UncommittedInline;
            var text = $"{c.AuthorName}, {Date(c.AuthorTime, now, format)}";
            return c.Summary.Length == 0 ? text : $"{text} • {c.Summary}";
        }

        /// <summary>"Author  3 days ago" for the first line of a margin block.</summary>
        public static string MarginLabel(CommitInfo c, DateTimeOffset now, DateFormat format) =>
            c.IsUncommitted ? "You" : $"{c.AuthorName}  {Date(c.AuthorTime, now, format)}";

        public static string Absolute(DateTimeOffset when) =>
            when.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

        public static string Date(DateTimeOffset when, DateTimeOffset now, DateFormat format) => format switch
        {
            DateFormat.Absolute => Absolute(when),
            DateFormat.Both => $"{RelativeDate.Format(when, now)} ({Absolute(when)})",
            _ => RelativeDate.Format(when, now),
        };
    }
}

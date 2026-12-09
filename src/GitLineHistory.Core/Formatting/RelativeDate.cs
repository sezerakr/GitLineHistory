using System;

namespace GitLineHistory.Core.Formatting
{
    public static class RelativeDate
    {
        public static string Format(DateTimeOffset when, DateTimeOffset now)
        {
            var seconds = (now - when).TotalSeconds;
            if (seconds < 45) return "just now";

            var minutes = (int)Math.Max(1, Math.Round(seconds / 60));
            if (minutes < 60) return Plural(minutes, "minute");

            var hours = (int)(seconds / 3600);
            if (hours < 24) return Plural(hours, "hour");

            var days = (int)(seconds / 86400);
            if (days < 30) return Plural(days, "day");

            var months = days / 30;
            if (months < 12) return Plural(months, "month");

            return Plural(Math.Max(1, days / 365), "year");
        }

        private static string Plural(int n, string unit) => n == 1 ? $"1 {unit} ago" : $"{n} {unit}s ago";
    }
}

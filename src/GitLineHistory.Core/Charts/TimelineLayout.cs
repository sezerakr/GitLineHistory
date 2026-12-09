using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GitLineHistory.Core.History;

namespace GitLineHistory.Core.Charts
{
    public sealed record PlacedBubble(TimelinePoint Point, double X, double Y, double R, int AuthorIndex);

    /// <summary>Additions drawn up from <see cref="TimelineModel.BarMidY"/>, deletions down.</summary>
    public sealed record PlacedBar(double X, double AddHeight, double DeleteHeight, int AuthorIndex);

    public sealed record TimelineTick(double X, string Label);

    public sealed class TimelineModel
    {
        public IReadOnlyList<PlacedBubble> Bubbles { get; internal set; } = Array.Empty<PlacedBubble>();
        public IReadOnlyList<string> Authors { get; internal set; } = Array.Empty<string>();
        public IReadOnlyList<double> LaneY { get; internal set; } = Array.Empty<double>();
        public IReadOnlyList<TimelineTick> Ticks { get; internal set; } = Array.Empty<TimelineTick>();
        public IReadOnlyList<PlacedBar> Bars { get; internal set; } = Array.Empty<PlacedBar>();
        public double PlotLeft { get; internal set; }
        public double PlotRight { get; internal set; }
        public double BubbleTop { get; internal set; }
        public double BubbleBottom { get; internal set; }
        public double BarMidY { get; internal set; }
        public double BarHalfHeight { get; internal set; }
        public double TickY { get; internal set; }

        /// <summary>The bubble under (x, y), nearest first, with a few pixels of slack.</summary>
        public PlacedBubble? HitTest(double x, double y)
        {
            PlacedBubble? best = null;
            var bestDistance = double.MaxValue;
            foreach (var b in Bubbles)
            {
                var d = Math.Sqrt((b.X - x) * (b.X - x) + (b.Y - y) * (b.Y - y));
                if (d <= b.R + 3 && d < bestDistance)
                {
                    best = b;
                    bestDistance = d;
                }
            }
            return best;
        }
    }

    /// <summary>Places a file's commits on a time axis: one lane per author, bubble size by lines changed.</summary>
    public static class TimelineLayout
    {
        public const int MaxAuthorLanes = 8;
        public const string OthersLabel = "Others";
        private const double LeftMargin = 130, RightMargin = 16, TopMargin = 12, Padding = 18;

        public static TimelineModel Compute(IReadOnlyList<TimelinePoint> points, DateTimeOffset now, TimeSpan? range, double width, double height)
        {
            var model = new TimelineModel
            {
                PlotLeft = LeftMargin,
                PlotRight = Math.Max(LeftMargin + 1, width - RightMargin),
                BubbleTop = TopMargin,
                BubbleBottom = Math.Max(TopMargin + 1, height - 80),
                BarMidY = height - 50,
                BarHalfHeight = 18,
                TickY = height - 22,
            };

            var visible = range is { } r ? points.Where(p => p.Time >= now - r).ToList() : points.ToList();
            if (visible.Count == 0) return model;

            // Author lanes: most commits first; the rest share an "Others" lane.
            var groups = visible
                .GroupBy(p => p.AuthorEmail.Length > 0 ? p.AuthorEmail.ToLowerInvariant() : p.AuthorName)
                .Select(g => (Key: g.Key, Name: g.First().AuthorName, Count: g.Count()))
                .OrderByDescending(g => g.Count).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            var authors = new List<string>();
            var laneOf = new Dictionary<string, int>(StringComparer.Ordinal);
            var hasOthers = groups.Count > MaxAuthorLanes + 1;
            for (var i = 0; i < groups.Count; i++)
            {
                if (hasOthers && i >= MaxAuthorLanes)
                {
                    laneOf[groups[i].Key] = MaxAuthorLanes;
                    continue;
                }
                laneOf[groups[i].Key] = authors.Count;
                authors.Add(groups[i].Name);
            }
            if (hasOthers) authors.Add(OthersLabel);

            var laneHeight = (model.BubbleBottom - model.BubbleTop) / authors.Count;
            model.LaneY = Enumerable.Range(0, authors.Count).Select(i => model.BubbleTop + laneHeight * (i + 0.5)).ToList();
            model.Authors = authors;

            var min = range is { } rr ? now - rr : visible.Min(p => p.Time);
            var max = range != null ? now : visible.Max(p => p.Time);
            if (max < min) max = min;
            double X(DateTimeOffset t)
            {
                if (max == min) return (model.PlotLeft + model.PlotRight) / 2;
                var span = (max - min).TotalSeconds;
                var usable = model.PlotRight - model.PlotLeft - 2 * Padding;
                return model.PlotLeft + Padding + (t - min).TotalSeconds / span * Math.Max(0, usable);
            }

            var maxChange = Math.Max(1, visible.Max(p => Math.Max(p.Added, p.Deleted)));
            var bubbles = new List<PlacedBubble>();
            var bars = new List<PlacedBar>();
            foreach (var p in visible)
            {
                var lane = laneOf[p.AuthorEmail.Length > 0 ? p.AuthorEmail.ToLowerInvariant() : p.AuthorName];
                var x = X(p.Time);
                var radius = Math.Min(16, Math.Max(3, 3 + 1.5 * Math.Sqrt(p.Added + p.Deleted)));
                bubbles.Add(new PlacedBubble(p, x, model.LaneY[lane], radius, lane));
                bars.Add(new PlacedBar(x, model.BarHalfHeight * p.Added / maxChange, model.BarHalfHeight * p.Deleted / maxChange, lane));
            }
            // Big bubbles first so small ones stay visible and clickable on top.
            model.Bubbles = bubbles.OrderByDescending(b => b.R).ToList();
            model.Bars = bars;
            model.Ticks = Ticks(min, max).Select(t => new TimelineTick(X(t.Time), t.Label)).ToList();
            return model;
        }

        private static IEnumerable<(DateTimeOffset Time, string Label)> Ticks(DateTimeOffset min, DateTimeOffset max)
        {
            if (max == min) return new[] { (min, min.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)) };

            var steps = new (int Days, int Months, string Format)[]
            {
                (1, 0, "MMM d"), (7, 0, "MMM d"), (0, 1, "MMM yyyy"), (0, 3, "MMM yyyy"), (0, 6, "MMM yyyy"),
                (0, 12, "yyyy"), (0, 24, "yyyy"), (0, 60, "yyyy"), (0, 120, "yyyy"), (0, 240, "yyyy"),
            };
            foreach (var step in steps)
            {
                var ticks = Generate(min, max, step.Days, step.Months).ToList();
                if (ticks.Count <= 8 && ticks.Count > 0)
                    return ticks.Select(t => (t, t.ToString(step.Format, CultureInfo.InvariantCulture)));
            }
            return new[] { (min, min.ToString("yyyy", CultureInfo.InvariantCulture)) };
        }

        private static IEnumerable<DateTimeOffset> Generate(DateTimeOffset min, DateTimeOffset max, int days, int months)
        {
            var u = min.UtcDateTime;
            DateTime t;
            if (days > 0)
            {
                t = u.Date;
                if (t < u) t = t.AddDays(1);
            }
            else
            {
                var monthsPerYear = months >= 12 ? months / 12 : 0;
                t = new DateTime(u.Year, u.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                if (monthsPerYear > 0)
                {
                    t = new DateTime(u.Year - u.Year % monthsPerYear, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                }
                else
                {
                    t = t.AddMonths(-((t.Month - 1) % months));
                }
                while (t < u) t = t.AddMonths(months);
            }
            var end = max.UtcDateTime;
            var count = 0;
            for (; t <= end && count < 9; count++)
            {
                yield return new DateTimeOffset(t, TimeSpan.Zero);
                t = days > 0 ? t.AddDays(days) : t.AddMonths(months);
            }
        }
    }
}

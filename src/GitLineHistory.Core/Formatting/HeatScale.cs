using System;
using System.Collections.Generic;
using System.Linq;
using GitLineHistory.Core.Blame;

namespace GitLineHistory.Core.Formatting
{
    public static class HeatScale
    {
        /// <summary>Per-SHA age heat in 0..1: oldest committed 0, newest 1; uncommitted and single-commit files are 1.</summary>
        public static IReadOnlyDictionary<string, double> Compute(IEnumerable<CommitInfo> commits)
        {
            var distinct = commits.GroupBy(c => c.Sha).Select(g => g.First()).ToList();
            var committed = distinct.Where(c => !c.IsUncommitted).ToList();
            var result = new Dictionary<string, double>(StringComparer.Ordinal);
            if (committed.Count > 0)
            {
                var min = committed.Min(c => c.AuthorTime.UtcTicks);
                var max = committed.Max(c => c.AuthorTime.UtcTicks);
                foreach (var c in committed)
                    result[c.Sha] = max == min ? 1.0 : (double)(c.AuthorTime.UtcTicks - min) / (max - min);
            }
            foreach (var c in distinct.Where(c => c.IsUncommitted)) result[c.Sha] = 1.0;
            return result;
        }
    }
}

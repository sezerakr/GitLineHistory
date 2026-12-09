using System;
using System.Collections.Generic;
using System.Linq;

namespace GitLineHistory.Core.Graph
{
    /// <summary>A line in one row: top half runs from lane <see cref="From"/> at the row's top edge to lane <see cref="To"/> at its middle; bottom half from the middle to the bottom edge.</summary>
    public sealed record GraphSegment(int From, int To, int Color, bool IsTop);

    public sealed record GraphRow(int Column, int Color, int Width, IReadOnlyList<GraphSegment> Segments);

    /// <summary>Assigns commits (newest first, topological order) to lanes. Feed pages in order; state carries over.</summary>
    public sealed class GraphLayout
    {
        public const int ColorCount = 8;

        private readonly List<(string Sha, int Color)?> _lanes = new List<(string, int)?>();
        private int _nextColor;

        public IReadOnlyList<GraphRow> Add(IReadOnlyList<(string Sha, IReadOnlyList<string> Parents)> commits)
        {
            var rows = new List<GraphRow>(commits.Count);
            foreach (var (sha, parents) in commits) rows.Add(AddOne(sha, parents));
            return rows;
        }

        private GraphRow AddOne(string sha, IReadOnlyList<string> parents)
        {
            var segments = new List<GraphSegment>();
            var before = _lanes.ToList();

            var col = IndexOf(sha);
            if (col < 0)
            {
                col = FreeSlot();
                _lanes[col] = (sha, NewColor());
            }
            var color = _lanes[col]!.Value.Color;

            // Top half: lanes coming down into this row.
            for (var i = 0; i < before.Count; i++)
            {
                if (before[i] is not { } lane) continue;
                segments.Add(lane.Sha == sha
                    ? new GraphSegment(i, col, lane.Color, true)
                    : new GraphSegment(i, i, lane.Color, true));
                if (lane.Sha == sha && i != col) _lanes[i] = null;
            }

            // Bottom half: lanes leaving this commit toward its parents.
            var created = new HashSet<int>();
            if (parents.Count == 0)
            {
                _lanes[col] = null;
            }
            else
            {
                var k = IndexOf(parents[0]);
                if (k >= 0 && k < col)
                {
                    segments.Add(new GraphSegment(col, k, _lanes[k]!.Value.Color, false));
                    _lanes[col] = null;
                }
                else
                {
                    _lanes[col] = (parents[0], color);
                    segments.Add(new GraphSegment(col, col, color, false));
                }
                for (var p = 1; p < parents.Count; p++)
                {
                    var target = IndexOf(parents[p]);
                    if (target < 0)
                    {
                        target = FreeSlot();
                        _lanes[target] = (parents[p], NewColor());
                        created.Add(target);
                    }
                    segments.Add(new GraphSegment(col, target, _lanes[target]!.Value.Color, false));
                }
            }

            for (var i = 0; i < _lanes.Count; i++)
            {
                if (i == col || created.Contains(i) || _lanes[i] is not { } lane) continue;
                if (i < before.Count && before[i] is { } old && old.Sha == lane.Sha)
                    segments.Add(new GraphSegment(i, i, lane.Color, false));
            }

            while (_lanes.Count > 0 && _lanes[_lanes.Count - 1] == null) _lanes.RemoveAt(_lanes.Count - 1);

            var width = col + 1;
            foreach (var s in segments) width = Math.Max(width, Math.Max(s.From, s.To) + 1);
            return new GraphRow(col, color, width, segments);
        }

        private int IndexOf(string sha)
        {
            for (var i = 0; i < _lanes.Count; i++)
                if (_lanes[i] is { } lane && lane.Sha == sha) return i;
            return -1;
        }

        private int FreeSlot()
        {
            for (var i = 0; i < _lanes.Count; i++)
                if (_lanes[i] == null) return i;
            _lanes.Add(null);
            return _lanes.Count - 1;
        }

        private int NewColor() => _nextColor++ % ColorCount;
    }
}

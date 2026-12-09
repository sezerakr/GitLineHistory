using System.Collections.Generic;

namespace GitLineHistory.Core.Blame
{
    public static class BlameBlocks
    {
        public static IReadOnlyList<BlameBlock> Group(BlameResult result)
        {
            var blocks = new List<BlameBlock>();
            var lines = result.Lines;
            var i = 0;
            while (i < lines.Count)
            {
                var start = i;
                var sha = lines[i].Commit.Sha;
                while (i + 1 < lines.Count && lines[i + 1].Commit.Sha == sha) i++;
                blocks.Add(new BlameBlock(lines[start].FinalLine, lines[i].FinalLine, lines[start].Commit));
                i++;
            }
            return blocks;
        }
    }
}

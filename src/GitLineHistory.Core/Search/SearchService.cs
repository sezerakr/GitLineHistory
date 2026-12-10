using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using GitLineHistory.Core.Git;
using GitLineHistory.Core.History;

namespace GitLineHistory.Core.Search
{
    public enum SearchMode
    {
        Message,
        Author,
        Sha,
        File,
        Changes,
        ChangesRegex,
    }

    public sealed record SearchQuery(SearchMode Mode, string Text, bool AllBranches);

    /// <summary>Finds commits by message, author, SHA, file or changed text. Results are newest first; PathAtCommit is empty.</summary>
    public sealed class SearchService
    {
        private static readonly Regex HexSha = new Regex("^[0-9a-fA-F]{4,40}$", RegexOptions.CultureInvariant);
        private readonly IGitRunner _git;

        public SearchService(IGitRunner git) => _git = git;

        public async Task<IReadOnlyList<HistoryEntry>> SearchAsync(string root, SearchQuery query, int limit, CancellationToken ct)
        {
            var text = query.Text ?? "";
            if (text.Length == 0) return Array.Empty<HistoryEntry>();

            var args = new List<string> { "log" };
            if (query.Mode == SearchMode.Sha)
            {
                if (!HexSha.IsMatch(text)) return Array.Empty<HistoryEntry>();
                var verify = await _git.RunAsync(root, new[] { "rev-parse", "--verify", "-q", text + "^{commit}" }, ct).ConfigureAwait(false);
                if (!verify.Success) return Array.Empty<HistoryEntry>();
                args.AddRange(new[] { "-1", HistoryService.Format, verify.StdOut.Trim(), "--" });
            }
            else
            {
                if (query.AllBranches) args.AddRange(Graph.GraphService.AllRefs);
                else args.Add("HEAD");
                args.Add("--max-count=" + limit.ToString(CultureInfo.InvariantCulture));
                args.Add(HistoryService.Format);
                switch (query.Mode)
                {
                    case SearchMode.Message:
                        args.AddRange(new[] { "-i", "-F", "--grep=" + text });
                        break;
                    case SearchMode.Author:
                        args.AddRange(new[] { "-i", "-F", "--author=" + text });
                        break;
                    case SearchMode.Changes:
                        args.Add("-S" + text);
                        break;
                    case SearchMode.ChangesRegex:
                        args.Add("-G" + text);
                        break;
                }
                args.Add("--");
                if (query.Mode == SearchMode.File) args.Add(":(glob,icase)**/*" + text + "*");
            }

            var r = await _git.RunAsync(root, args, ct).ConfigureAwait(false);
            if (!r.Success && r.StdErr.IndexOf("regex", StringComparison.OrdinalIgnoreCase) >= 0)
                throw new ArgumentException("Invalid search pattern: " + r.StdErr.Trim().Replace("fatal: ", ""));
            return r.Success ? HistoryService.Parse(r.StdOut, "", _ => "") : Array.Empty<HistoryEntry>();
        }
    }
}

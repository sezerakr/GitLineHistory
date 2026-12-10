using System;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace GitLineHistory.Vsix.Commands
{
    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.OpenLineInGitLab)]
    internal sealed class OpenLineInGitLabCommand : BaseCommand<OpenLineInGitLabCommand>
    {
        protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
        {
            var ctx = await ActiveBlame.GetAsync();
            var caret = ctx?.BlameLine;
            var repo = ctx?.Tracker.Repo;
            if (ctx == null || caret == null || repo == null)
            {
                await VS.StatusBar.ShowMessageAsync(CoreServices.Explain("no blame for this line."));
                return;
            }

            // Selected lines around the caret that come from the same commit, as lines of that commit's file.
            var (selStart, selEnd) = ActiveBlame.SelectedLines(ctx);
            var snapshot = ctx.DocLine.Snapshot;
            int min = caret.OriginalLine, max = caret.OriginalLine;
            for (var dir = -1; dir <= 1; dir += 2)
            {
                for (var n = ctx.DocLine.LineNumber + 1 + dir; n >= selStart && n <= selEnd; n += dir)
                {
                    var bl = ctx.Tracker.GetBlameLine(snapshot.GetLineFromLineNumber(n - 1));
                    if (bl == null || bl.Commit.Sha != caret.Commit.Sha) break;
                    min = Math.Min(min, bl.OriginalLine);
                    max = Math.Max(max, bl.OriginalLine);
                }
            }
            await GitLabOpener.OpenLineAsync(repo, caret.Commit, min, max);
        }
    }
}

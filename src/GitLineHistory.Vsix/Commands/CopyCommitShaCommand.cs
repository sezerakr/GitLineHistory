using System.Windows;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Vsix.Services;
using GitLineHistory.Vsix.UI;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace GitLineHistory.Vsix.Commands
{
    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.CopyCommitSha)]
    internal sealed class CopyCommitShaCommand : BaseCommand<CopyCommitShaCommand>
    {
        protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
        {
            var ctx = await ActiveBlame.GetAsync();
            var commit = ctx?.BlameLine?.Commit;
            if (commit == null)
            {
                await VS.StatusBar.ShowMessageAsync(CoreServices.Explain("no blame for this line."));
                return;
            }
            if (commit.IsUncommitted)
            {
                await VS.StatusBar.ShowMessageAsync(HoverCard.NotCommittedText);
                return;
            }
            if (ClipboardHelper.TrySetText(commit.Sha))
                await VS.StatusBar.ShowMessageAsync($"Copied {commit.Sha}");
        }
    }
}

using Community.VisualStudio.Toolkit;
using GitLineHistory.Vsix.Services;
using GitLineHistory.Vsix.UI;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace GitLineHistory.Vsix.Commands
{
    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.ShowCommitDetails)]
    internal sealed class ShowCommitDetailsCommand : BaseCommand<ShowCommitDetailsCommand>
    {
        protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
        {
            var ctx = await ActiveBlame.GetAsync();
            var commit = ctx?.BlameLine?.Commit;
            var repo = ctx?.Tracker.Repo;
            if (commit == null || repo == null)
            {
                await VS.StatusBar.ShowMessageAsync(CoreServices.Explain("no blame for this line."));
                return;
            }
            if (commit.IsUncommitted)
            {
                await VS.StatusBar.ShowMessageAsync(HoverCard.NotCommittedText);
                return;
            }
            await CommitDetailsWindow.ShowCommitAsync(repo.Root, commit.Sha);
        }
    }
}

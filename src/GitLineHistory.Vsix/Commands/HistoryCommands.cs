using Community.VisualStudio.Toolkit;
using GitLineHistory.Vsix.UI;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace GitLineHistory.Vsix.Commands
{
    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.ShowFileHistory)]
    internal sealed class ShowFileHistoryCommand : BaseCommand<ShowFileHistoryCommand>
    {
        protected override Task ExecuteAsync(OleMenuCmdEventArgs e) => HistoryWindow.ShowForActiveAsync();
    }

    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.ShowLineHistory)]
    internal sealed class ShowLineHistoryCommand : BaseCommand<ShowLineHistoryCommand>
    {
        protected override Task ExecuteAsync(OleMenuCmdEventArgs e) => LineHistoryWindow.ShowForActiveAsync();
    }
}

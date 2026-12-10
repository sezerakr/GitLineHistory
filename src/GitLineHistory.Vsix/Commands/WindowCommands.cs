using Community.VisualStudio.Toolkit;
using GitLineHistory.Vsix.Services;
using GitLineHistory.Vsix.UI;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace GitLineHistory.Vsix.Commands
{
    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.OpenInspect)]
    internal sealed class OpenInspectCommand : BaseCommand<OpenInspectCommand>
    {
        protected override Task ExecuteAsync(OleMenuCmdEventArgs e) => ToolWindowShower.ShowAsync(CommitDetailsWindow.PaneGuid, activate: true);
    }

    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.OpenFileHistory)]
    internal sealed class OpenFileHistoryCommand : BaseCommand<OpenFileHistoryCommand>
    {
        protected override Task ExecuteAsync(OleMenuCmdEventArgs e) => HistoryWindow.ShowForActiveAsync();
    }

    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.OpenLineHistory)]
    internal sealed class OpenLineHistoryCommand : BaseCommand<OpenLineHistoryCommand>
    {
        protected override Task ExecuteAsync(OleMenuCmdEventArgs e) => LineHistoryWindow.ShowForActiveAsync();
    }

    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.OpenVisualFileHistory)]
    internal sealed class OpenVisualFileHistoryCommand : BaseCommand<OpenVisualFileHistoryCommand>
    {
        protected override Task ExecuteAsync(OleMenuCmdEventArgs e) => VisualHistoryWindow.ShowForActiveAsync();
    }

    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.ShowVisualFileHistory)]
    internal sealed class ShowVisualFileHistoryCommand : BaseCommand<ShowVisualFileHistoryCommand>
    {
        protected override Task ExecuteAsync(OleMenuCmdEventArgs e) => VisualHistoryWindow.ShowForActiveAsync();
    }

    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.OpenCommitGraph)]
    internal sealed class OpenCommitGraphCommand : BaseCommand<OpenCommitGraphCommand>
    {
        protected override Task ExecuteAsync(OleMenuCmdEventArgs e) => GraphWindow.ShowCurrentAsync();
    }

    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.ShowInCommitGraph)]
    internal sealed class ShowInCommitGraphCommand : BaseCommand<ShowInCommitGraphCommand>
    {
        protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
        {
            var ctx = await ActiveBlame.GetAsync();
            var root = ctx?.Tracker.Repo?.Root ?? ctx?.Tracker.Revision?.Repo.Root;
            var line = ctx?.BlameLine;
            if (root == null || line == null)
            {
                await VS.StatusBar.ShowMessageAsync(CoreServices.Explain("no blame for this line yet."));
                return;
            }
            if (line.Commit.IsUncommitted)
            {
                await GraphWindow.ShowCommitAsync(root, null);
                return;
            }
            await GraphWindow.ShowCommitAsync(root, line.Commit.Sha);
        }
    }

    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.OpenSearchCompare)]
    internal sealed class OpenSearchCompareCommand : BaseCommand<OpenSearchCompareCommand>
    {
        protected override Task ExecuteAsync(OleMenuCmdEventArgs e) => SearchCompareWindow.ShowCurrentAsync();
    }

    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.OpenRepositories)]
    internal sealed class OpenRepositoriesCommand : BaseCommand<OpenRepositoriesCommand>
    {
        protected override Task ExecuteAsync(OleMenuCmdEventArgs e) => RepositoriesWindow.ShowCurrentAsync();
    }
}

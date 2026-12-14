using System.IO;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Vsix.UI;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace GitLineHistory.Vsix.Commands
{
    /// <summary>Solution Explorer → right-click a file → Git Line History.</summary>
    internal static class SolutionSelection
    {
        /// <summary>Full path of the file selected in Solution Explorer, or null (with a status-bar hint).</summary>
        public static async System.Threading.Tasks.Task<string?> SelectedFileAsync()
        {
            var item = await VS.Solutions.GetActiveItemAsync();
            var path = item?.FullPath;
            if (item?.Type == SolutionItemType.PhysicalFile && !string.IsNullOrEmpty(path) && File.Exists(path)) return path;
            await VS.StatusBar.ShowMessageAsync("Git Line History: select a file in Solution Explorer.");
            return null;
        }
    }

    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.SolutionFileHistory)]
    internal sealed class SolutionFileHistoryCommand : BaseCommand<SolutionFileHistoryCommand>
    {
        protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
        {
            if (await SolutionSelection.SelectedFileAsync() is { } path) await HistoryWindow.ShowFileAsync(path);
        }
    }

    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.SolutionVisualFileHistory)]
    internal sealed class SolutionVisualFileHistoryCommand : BaseCommand<SolutionVisualFileHistoryCommand>
    {
        protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
        {
            if (await SolutionSelection.SelectedFileAsync() is { } path) await VisualHistoryWindow.ShowFileAsync(path);
        }
    }
}

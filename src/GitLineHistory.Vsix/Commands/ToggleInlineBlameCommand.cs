using Community.VisualStudio.Toolkit;
using GitLineHistory.Vsix.Options;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace GitLineHistory.Vsix.Commands
{
    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.ToggleInlineBlame)]
    internal sealed class ToggleInlineBlameCommand : BaseCommand<ToggleInlineBlameCommand>
    {
        protected override void BeforeQueryStatus(System.EventArgs e) =>
            Command.Checked = GeneralOptions.Instance.InlineBlameEnabled;

        protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
        {
            var options = GeneralOptions.Instance;
            options.InlineBlameEnabled = !options.InlineBlameEnabled;
            await options.SaveAsync();
        }
    }
}

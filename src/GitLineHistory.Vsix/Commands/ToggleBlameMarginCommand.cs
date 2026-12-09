using Community.VisualStudio.Toolkit;
using GitLineHistory.Vsix.Options;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace GitLineHistory.Vsix.Commands
{
    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.ToggleBlameMargin)]
    internal sealed class ToggleBlameMarginCommand : BaseCommand<ToggleBlameMarginCommand>
    {
        protected override void BeforeQueryStatus(System.EventArgs e) =>
            Command.Checked = GeneralOptions.Instance.MarginEnabled;

        protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
        {
            var options = GeneralOptions.Instance;
            options.MarginEnabled = !options.MarginEnabled;
            await options.SaveAsync();
        }
    }
}

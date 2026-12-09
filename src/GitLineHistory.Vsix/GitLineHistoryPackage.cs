using System;
using System.Runtime.InteropServices;
using System.Threading;
using Community.VisualStudio.Toolkit;
using Microsoft.VisualStudio.Shell;
using Task = System.Threading.Tasks.Task;

namespace GitLineHistory.Vsix
{
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [InstalledProductRegistration(Vsix.Name, Vsix.Description, Vsix.Version)]
    [ProvideMenuResource("Menus.ctmenu", 1)]
    [ProvideOptionPage(typeof(Options.OptionsProvider.GeneralOptionsPage), "Git Line History", "General", 0, 0, true, SupportsProfiles = true)]
    [ProvideProfile(typeof(Options.OptionsProvider.GeneralOptionsPage), "Git Line History", "General", 0, 0, true)]
    [ProvideToolWindow(typeof(UI.CommitDetailsWindow.Pane), Style = VsDockStyle.Tabbed, Window = WindowGuids.SolutionExplorer)]
    [ProvideToolWindow(typeof(UI.HistoryWindow.Pane), Style = VsDockStyle.Tabbed, Window = WindowGuids.OutputWindow)]
    [ProvideToolWindow(typeof(UI.LineHistoryWindow.Pane), Style = VsDockStyle.Tabbed, Window = WindowGuids.OutputWindow)]
    [ProvideToolWindow(typeof(UI.VisualHistoryWindow.Pane), Style = VsDockStyle.Tabbed, Window = WindowGuids.OutputWindow)]
    [ProvideToolWindow(typeof(UI.SearchCompareWindow.Pane), Style = VsDockStyle.Tabbed, Window = WindowGuids.OutputWindow)]
    [ProvideToolWindow(typeof(UI.RepositoriesWindow.Pane), Style = VsDockStyle.Tabbed, Window = WindowGuids.SolutionExplorer)]
    [ProvideToolWindow(typeof(UI.GraphWindow.Pane), Style = VsDockStyle.MDI, MultiInstances = false)]
    [Guid(PackageGuids.GitLineHistoryString)]
    public sealed class GitLineHistoryPackage : ToolkitPackage
    {
        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            this.RegisterToolWindows();
            await this.RegisterCommandsAsync();
        }
    }
}

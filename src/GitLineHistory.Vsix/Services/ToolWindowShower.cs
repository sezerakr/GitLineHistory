using System;
using System.Threading.Tasks;
using Community.VisualStudio.Toolkit;
using Microsoft.VisualStudio;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace GitLineHistory.Vsix.Services
{
    internal static class ToolWindowShower
    {
        /// <summary>Creates the tool window if needed (loading the package) and shows it, optionally without taking focus.</summary>
        public static async Task ShowAsync(string paneGuid, bool activate)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            var shell = await VS.Services.GetUIShellAsync();
            var guid = new Guid(paneGuid);
            if (ErrorHandler.Failed(shell.FindToolWindow((uint)__VSFINDTOOLWIN.FTW_fForceCreate, ref guid, out var frame)) || frame == null)
                return;
            if (activate) frame.Show();
            else frame.ShowNoActivate();
        }
    }

    internal static class ClipboardHelper
    {
        /// <summary>Copies text; a clipboard held by another app is reported instead of throwing.</summary>
        public static bool TrySetText(string text)
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                return true;
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                VS.StatusBar.ShowMessageAsync("Git Line History: the clipboard is busy, try again.").FireAndForget();
                return false;
            }
        }
    }
}

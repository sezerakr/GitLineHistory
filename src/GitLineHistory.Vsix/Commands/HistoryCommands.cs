using System;
using System.IO;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.History;
using GitLineHistory.Vsix.Services;
using GitLineHistory.Vsix.UI;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Threading;
using Task = System.Threading.Tasks.Task;

namespace GitLineHistory.Vsix.Commands
{
    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.ShowFileHistory)]
    internal sealed class ShowFileHistoryCommand : BaseCommand<ShowFileHistoryCommand>
    {
        protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
        {
            var ctx = await ActiveBlame.GetAsync();
            var repo = ctx?.Tracker.Repo;
            var history = CoreServices.Instance.History;
            if (repo == null || history == null)
            {
                await VS.StatusBar.ShowMessageAsync("Git Line History: this file isn't in a git repository.");
                return;
            }
            await HistoryWindow.ShowAsync(repo, Path.GetFileName(repo.RelativePath), ct => history.FileHistoryAsync(repo, ct));
        }
    }

    [Command(PackageGuids.GitLineHistoryCmdSetString, PackageIds.ShowLineHistory)]
    internal sealed class ShowLineHistoryCommand : BaseCommand<ShowLineHistoryCommand>
    {
        public const string NotCommittedText = "These lines aren't committed yet";

        protected override async Task ExecuteAsync(OleMenuCmdEventArgs e)
        {
            var ctx = await ActiveBlame.GetAsync();
            var repo = ctx?.Tracker.Repo;
            var history = CoreServices.Instance.History;
            var commits = CoreServices.Instance.Commits;
            if (ctx == null || repo == null || history == null || commits == null)
            {
                await VS.StatusBar.ShowMessageAsync("Git Line History: this file isn't in a git repository.");
                return;
            }

            var (start, end) = ActiveBlame.SelectedLines(ctx);
            var bufferText = ctx.DocLine.Snapshot.GetText();
            await System.Threading.Tasks.TaskScheduler.Default;
            var headText = await commits.GetFileAtAsync(repo.Root, "HEAD", repo.RelativePath, default);
            var mapped = headText == null ? null : LineMapper.MapToHead(headText, bufferText, start, end);
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (mapped == null)
            {
                await VS.StatusBar.ShowMessageAsync(NotCommittedText);
                return;
            }

            var label = start == end ? $"line {start}" : $"lines {start}–{end}";
            var (headStart, headEnd) = mapped.Value;
            await HistoryWindow.ShowAsync(repo, $"{Path.GetFileName(repo.RelativePath)} — {label}",
                ct => history.LineHistoryAsync(repo, headStart, headEnd, ct));
        }
    }
}

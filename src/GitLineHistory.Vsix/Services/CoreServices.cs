using System;
using System.ComponentModel.Composition;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Blame;
using GitLineHistory.Core.Compare;
using GitLineHistory.Core.Git;
using GitLineHistory.Core.Graph;
using GitLineHistory.Core.Repository;
using GitLineHistory.Core.Search;
using GitLineHistory.Core.WorkingTree;
using GitLineHistory.Core.History;
using GitLineHistory.Core.Remote;
using GitLineHistory.Core.Settings;
using GitLineHistory.Vsix.Options;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Shell;

namespace GitLineHistory.Vsix.Services
{
    /// <summary>Process-wide Core services, rebuilt when the options change.</summary>
    [Export(typeof(CoreServices))]
    [PartCreationPolicy(CreationPolicy.Shared)]
    internal sealed class CoreServices
    {
        private static bool _warnedMissingGit; // static: a second instance must not warn again

        [ImportingConstructor]
        public CoreServices()
        {
            _instance ??= this;
            FeatureRegistry.RegisterAll();
            System.Threading.Tasks.Task.Run(TempCleanup.DeleteOldFiles).FileAndForget("GitLineHistory/TempCleanup"); // background, best effort
            Reload();
            GeneralOptions.Saved += _ =>
            {
                Reload();
                SettingsChanged?.Invoke(this, EventArgs.Empty);
            };
        }

        /// <summary>Instance for non-MEF code (commands, tool windows).</summary>
        public static CoreServices Instance => _instance ??= new CoreServices();
        private static CoreServices? _instance;

        public event EventHandler? SettingsChanged;

        public GitLineHistorySettings Settings { get; private set; } = new GitLineHistorySettings();
        public IGitRunner? Runner { get; private set; }
        public RepoLocator? Repos { get; private set; }
        public BlameService? Blame { get; private set; }
        public CommitDetailsService? Commits { get; private set; }
        public HistoryService? History { get; private set; }
        public PushCheck? Push { get; private set; }
        public GraphService? Graph { get; private set; }
        public RefsService? Refs { get; private set; }
        public SearchService? Search { get; private set; }
        public CompareService? Compare { get; private set; }
        public StatusService? Status { get; private set; }
        public VisualHistoryService? VisualHistory { get; private set; }

        /// <summary>Timeout for commands that walk a lot of history (graph pages, search, compare).</summary>
        private static readonly TimeSpan SlowTimeout = TimeSpan.FromSeconds(60);

        public bool IsAvailable => Runner != null;

        public const string MissingGitText = "Git Line History: git was not found. Set its path in Tools → Options → Git Line History.";

        /// <summary>The message for a feature that found nothing: explains a missing git instead of blaming the file.</summary>
        public static string Explain(string message) =>
            Instance.IsAvailable ? "Git Line History: " + message : MissingGitText;

        private void Reload()
        {
            Settings = GeneralOptions.Instance.ToSettings();
            var exe = GitLocator.Find(Settings.GitPath);
            if (exe == null)
            {
                Runner = null;
                Repos = null;
                Blame = null;
                Commits = null;
                History = null;
                Push = null;
                Graph = null;
                Refs = null;
                Search = null;
                Compare = null;
                Status = null;
                VisualHistory = null;
                WarnMissingGitOnce();
                return;
            }
            Runner = new GitRunner(exe);
            Repos = new RepoLocator(Runner);
            Blame = new BlameService(Runner);
            Commits = new CommitDetailsService(Runner);
            History = new HistoryService(Runner);
            Push = new PushCheck(Runner);
            var slow = new GitRunner(exe, SlowTimeout);
            Graph = new GraphService(slow);
            Refs = new RefsService(slow); // shortlog and ahead/behind walk history
            Search = new SearchService(slow);
            Compare = new CompareService(slow);
            Status = new StatusService(Runner);
            VisualHistory = new VisualHistoryService(slow, new HistoryService(slow));
        }

        private void WarnMissingGitOnce()
        {
            if (_warnedMissingGit) return;
            _warnedMissingGit = true;
            ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                var model = new InfoBarModel(
                    MissingGitText,
                    KnownMonikers.StatusWarning);
                var bar = await VS.InfoBar.CreateAsync(model);
                if (bar != null) await bar.TryShowInfoBarUIAsync();
            }).FileAndForget("GitLineHistory/MissingGit");
        }
    }
}

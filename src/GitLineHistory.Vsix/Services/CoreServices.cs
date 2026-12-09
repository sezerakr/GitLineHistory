using System;
using System.ComponentModel.Composition;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Blame;
using GitLineHistory.Core.Git;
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
        private bool _warnedMissingGit;

        [ImportingConstructor]
        public CoreServices()
        {
            _instance ??= this;
            FeatureRegistry.RegisterAll();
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

        public bool IsAvailable => Runner != null;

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
                WarnMissingGitOnce();
                return;
            }
            Runner = new GitRunner(exe);
            Repos = new RepoLocator(Runner);
            Blame = new BlameService(Runner);
            Commits = new CommitDetailsService(Runner);
            History = new HistoryService(Runner);
            Push = new PushCheck(Runner);
        }

        private void WarnMissingGitOnce()
        {
            if (_warnedMissingGit) return;
            _warnedMissingGit = true;
            ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                var model = new InfoBarModel(
                    "Git Line History: git was not found. Set its path in Tools → Options → Git Line History.",
                    KnownMonikers.StatusWarning);
                var bar = await VS.InfoBar.CreateAsync(model);
                if (bar != null) await bar.TryShowInfoBarUIAsync();
            }).FileAndForget("GitLineHistory/MissingGit");
        }
    }
}

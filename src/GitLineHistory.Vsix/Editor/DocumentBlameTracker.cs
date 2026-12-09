using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.Blame;
using GitLineHistory.Core.Git;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Text;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.Editor
{
    /// <summary>
    /// Blame state for one document buffer. All members are used on the UI thread; git runs in the background.
    /// Lines touched by edits made after the blamed snapshot report no blame until the next refresh.
    /// </summary>
    internal sealed class DocumentBlameTracker
    {
        private sealed record BlameRun(ITextSnapshot Snapshot, BlameResult Result, RepoInfo? Repo, string? Head);

        private readonly ITextBuffer _buffer;
        private readonly ITextDocument? _document;
        private readonly CoreServices _services;
        private readonly RevisionTag? _revision;
        private readonly BlameScheduler _scheduler;
        private readonly List<(int Version, ITrackingSpan Span)> _changes = new List<(int, ITrackingSpan)>();

        private int _viewCount;
        private ITextSnapshot? _blameSnapshot;
        private string? _head;
        private bool _revisionLoaded;

        private DocumentBlameTracker(ITextBuffer buffer, ITextDocument? document, CoreServices services)
        {
            _buffer = buffer;
            _document = document;
            _services = services;
            if (!buffer.Properties.TryGetProperty(RevisionTag.PropertyKey, out _revision) &&
                RevisionDocumentOpener.TryGetTag(document?.FilePath, out var tag))
            {
                _revision = tag;
                buffer.Properties[RevisionTag.PropertyKey] = tag;
            }
            if (_revision != null) MakeReadOnly(buffer);
            _scheduler = new BlameScheduler(TimeSpan.FromMilliseconds(services.Settings.DebounceMs));
            _scheduler.Error += e => e.Log();
        }

        private static void MakeReadOnly(ITextBuffer buffer)
        {
            using var edit = buffer.CreateReadOnlyRegionEdit();
            edit.CreateReadOnlyRegion(new Span(0, buffer.CurrentSnapshot.Length), SpanTrackingMode.EdgeInclusive, EdgeInsertionMode.Deny);
            edit.Apply();
        }

        public static DocumentBlameTracker GetOrCreate(ITextBuffer buffer, ITextDocument? document, CoreServices services) =>
            buffer.Properties.GetOrCreateSingletonProperty(typeof(DocumentBlameTracker),
                () => new DocumentBlameTracker(buffer, document, services));

        public event EventHandler? BlameChanged;

        public ITextBuffer Buffer => _buffer;
        public RepoInfo? Repo { get; private set; }
        public RevisionTag? Revision => _revision;

        /// <summary>Path of the document on disk, if it has one.</summary>
        public string? FilePath => _document?.FilePath;
        public BlameResult Result { get; private set; } = BlameResult.Empty;
        public IReadOnlyList<BlameBlock> Blocks { get; private set; } = Array.Empty<BlameBlock>();

        /// <summary>Called by each view showing the buffer; the first one starts tracking.</summary>
        public void AttachView()
        {
            if (_viewCount++ > 0) return;
            _buffer.Changed += OnBufferChanged;
            if (_document != null) _document.FileActionOccurred += OnFileAction;
            _services.SettingsChanged += OnSettingsChanged;
            Refresh(immediate: true);
        }

        public void DetachView()
        {
            if (--_viewCount > 0) return;
            _buffer.Changed -= OnBufferChanged;
            if (_document != null) _document.FileActionOccurred -= OnFileAction;
            _services.SettingsChanged -= OnSettingsChanged;
            _scheduler.Cancel();
        }

        /// <summary>A view of this document got focus: re-blame if HEAD moved (commit, checkout, pull).</summary>
        public void OnViewFocused()
        {
            if (Repo == null || _revision != null || _services.Repos == null) return;
            var repos = _services.Repos;
            var root = Repo.Root;
            ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                await TaskScheduler.Default;
                var head = await repos.GetHeadAsync(root, default);
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                if (head != _head) Refresh(immediate: true);
            }).FileAndForget("GitLineHistory/HeadCheck");
        }

        /// <summary>The 1-based blame line for <paramref name="line"/>, or null if unknown or edited since the blame.</summary>
        public BlameLine? GetBlameLine(ITextSnapshotLine line)
        {
            var n = MapToBlameLine(line);
            return n == null ? null : Result.Lines[n.Value - 1];
        }

        public CommitInfo? GetCommitForLine(ITextSnapshotLine line) => GetBlameLine(line)?.Commit;

        public BlameBlock? GetBlockForLine(ITextSnapshotLine line)
        {
            var n = MapToBlameLine(line);
            if (n == null) return null;
            foreach (var b in Blocks)
                if (n >= b.StartLine && n <= b.EndLine) return b;
            return null;
        }

        /// <summary>Maps a line of the current snapshot to its 1-based line in the blamed snapshot.</summary>
        public int? MapToBlameLine(ITextSnapshotLine line)
        {
            var blamed = _blameSnapshot;
            if (blamed == null || Result.Lines.Count == 0) return null;
            var current = line.Snapshot;
            if (current.TextBuffer != _buffer) return null;

            int number;
            if (current == blamed)
            {
                number = line.LineNumber;
            }
            else
            {
                if (current.Version.VersionNumber < blamed.Version.VersionNumber) return null;
                if (IsDirty(line)) return null;
                var start = current.CreateTrackingPoint(line.Start, PointTrackingMode.Negative).GetPosition(blamed);
                number = blamed.GetLineNumberFromPosition(start);
            }

            return number < Result.Lines.Count ? number + 1 : (int?)null;
        }

        /// <summary>Maps a 1-based blamed line to a 0-based line number in <paramref name="current"/>, or null if it was edited.</summary>
        public int? MapToCurrentLine(int blameLine, ITextSnapshot current)
        {
            var blamed = _blameSnapshot;
            if (blamed == null || blameLine < 1 || blameLine > blamed.LineCount) return null;
            if (current == blamed) return blameLine - 1;
            var start = blamed.GetLineFromLineNumber(blameLine - 1).Start;
            var pos = blamed.CreateTrackingPoint(start, PointTrackingMode.Positive).GetPosition(current);
            var line = current.GetLineFromPosition(pos);
            return IsDirty(line) ? null : line.LineNumber;
        }

        private bool IsDirty(ITextSnapshotLine line)
        {
            var extent = line.Extent.Span;
            foreach (var (_, span) in _changes)
            {
                if (span.GetSpan(line.Snapshot).Span.IntersectsWith(extent)) return true;
            }
            return false;
        }

        private void OnBufferChanged(object sender, TextContentChangedEventArgs e)
        {
            if (_revision != null) return;
            var version = e.After.Version.VersionNumber;
            foreach (var change in e.Changes)
                _changes.Add((version, e.After.CreateTrackingSpan(change.NewSpan, SpanTrackingMode.EdgeInclusive)));
            Refresh(immediate: false);
        }

        private void OnFileAction(object sender, TextDocumentFileActionEventArgs e)
        {
            if (e.FileActionType.HasFlag(FileActionTypes.DocumentRenamed)) Repo = null;
            if (e.FileActionType.HasFlag(FileActionTypes.ContentSavedToDisk) || e.FileActionType.HasFlag(FileActionTypes.DocumentRenamed))
                Refresh(immediate: true);
        }

        private void OnSettingsChanged(object sender, EventArgs e)
        {
            Repo = null;
            Refresh(immediate: true);
        }

        private void Refresh(bool immediate)
        {
            var repos = _services.Repos;
            var blame = _services.Blame;
            var path = _document?.FilePath;
            if (repos == null || blame == null || (_revision == null && string.IsNullOrEmpty(path)))
            {
                Apply(null, BlameResult.Empty, null, null);
                return;
            }
            if (_revision != null && _revisionLoaded) return;

            var snapshot = _buffer.CurrentSnapshot;
            if (_revision == null && snapshot.Length > _services.Settings.MaxFileSizeBytes)
            {
                Apply(null, BlameResult.Empty, null, null);
                return;
            }

            var knownRepo = Repo;
            var revision = _revision;
            _scheduler.Request(async ct =>
            {
                await TaskScheduler.Default;
                if (revision != null)
                {
                    var rev = await blame.BlameRevisionAsync(revision.Repo, revision.Revision, revision.RelPath, ct);
                    return new BlameRun(snapshot, rev, revision.Repo, null);
                }

                var repo = knownRepo ?? await repos.FindAsync(path!, ct);
                if (repo == null || !File.Exists(path)) return new BlameRun(snapshot, BlameResult.Empty, repo, null);
                var head = await repos.GetHeadAsync(repo.Root, ct);
                var result = await blame.BlameBufferAsync(repo, snapshot.GetText(), ct);
                return new BlameRun(snapshot, result, repo, head);
            },
            r => ThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                Apply(r.Snapshot, r.Result, r.Repo, r.Head);
                if (revision != null) _revisionLoaded = true;
            }).FileAndForget("GitLineHistory/ApplyBlame"),
            immediate);
        }

        /// <summary>Editor lines excluding a final empty line, which is how git counts them.</summary>
        private static int GitLineCount(ITextSnapshot snapshot)
        {
            var count = snapshot.LineCount;
            return snapshot.GetLineFromLineNumber(count - 1).Length == 0 ? count - 1 : count;
        }

        private void Apply(ITextSnapshot? snapshot, BlameResult result, RepoInfo? repo, string? head)
        {
            // Ignore results older than what we already show.
            if (snapshot != null && _blameSnapshot != null &&
                snapshot.Version.VersionNumber < _blameSnapshot.Version.VersionNumber) return;

            if (snapshot != null && result.Lines.Count > 0 && result.Lines.Count != GitLineCount(snapshot))
                result = BlameResult.Empty; // line i of the blame wouldn't be editor line i

            _blameSnapshot = snapshot;
            Result = result;
            Blocks = BlameBlocks.Group(result);
            Repo = repo;
            _head = head;
            var blamedVersion = snapshot?.Version.VersionNumber ?? int.MaxValue;
            _changes.RemoveAll(c => c.Version <= blamedVersion);
            BlameChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}

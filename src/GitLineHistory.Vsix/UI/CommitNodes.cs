using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media;
using GitLineHistory.Core.Formatting;
using GitLineHistory.Core.History;
using GitLineHistory.Vsix.Services;
using Microsoft.VisualStudio.Imaging.Interop;

namespace GitLineHistory.Vsix.UI
{
    /// <summary>
    /// A commit row in a GitLens-style history list: avatar, subject, "author, 3 days ago", short SHA;
    /// expands to the files the commit changed. Also used for the "Uncommitted changes" row.
    /// Public only so WPF bindings in Theme.xaml can see it.
    /// </summary>
    public sealed class CommitNode : INotifyPropertyChanged
    {
        private bool _isExpanded;

        internal CommitNode(HistoryEntry entry, DateTimeOffset now)
        {
            Entry = entry;
            Subject = entry.Subject.Length > 0 ? entry.Subject : "(no message)";
            Description = $"{entry.AuthorName}, {RelativeDate.Format(entry.AuthorTime, now)}";
            ShortSha = DiffOpener.Short(entry.Sha);
            Initials = MakeInitials(entry.AuthorName);
            AvatarBrush = Palette.Brush(Palette.Get(StableHash(entry.AuthorName)));
            ToolTipText = $"{entry.Subject}\n\n{entry.AuthorName}, {BlameText.Absolute(entry.AuthorTime)} ({RelativeDate.Format(entry.AuthorTime, now)})\n{entry.Sha}";
        }

        /// <summary>The "Uncommitted changes" row for a file with working-tree changes.</summary>
        internal CommitNode(ChangedFile working)
        {
            WorkingFile = working;
            Subject = "Uncommitted changes";
            Description = $"{Ui.KindName(working.Kind)} in the working tree";
            ShortSha = "";
            Initials = "";
            AvatarBrush = Brushes.Transparent;
            ToolTipText = "Changes to this file that aren't committed yet. Double-click to compare with HEAD.";
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        internal HistoryEntry? Entry { get; }

        internal ChangedFile? WorkingFile { get; }

        /// <summary>Files of the commit once loaded (null until first expanded).</summary>
        internal IReadOnlyList<FileNode>? Files { get; set; }

        internal CommitDetails? Details { get; set; }

        public bool IsWorking => WorkingFile != null;

        public string Subject { get; }

        public string Description { get; }

        public string ShortSha { get; }

        public string Initials { get; }

        public Brush AvatarBrush { get; }

        public string ToolTipText { get; }

        public Visibility ChevronVisibility => IsWorking ? Visibility.Hidden : Visibility.Visible;

        public Visibility AvatarVisibility => IsWorking ? Visibility.Collapsed : Visibility.Visible;

        public Visibility WorkingIconVisibility => IsWorking ? Visibility.Visible : Visibility.Collapsed;

        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (_isExpanded == value || IsWorking) return;
                _isExpanded = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            }
        }

        private static string MakeInitials(string name)
        {
            var parts = name.Split(new[] { ' ', '.', '_', '-' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "?";
            var first = char.ToUpperInvariant(parts[0][0]).ToString();
            return parts.Length == 1 ? first : first + char.ToUpperInvariant(parts[parts.Length - 1][0]);
        }

        /// <summary>Same author → same colour on every run (string.GetHashCode isn't stable).</summary>
        private static int StableHash(string s)
        {
            unchecked
            {
                var h = 23;
                foreach (var c in s) h = (h * 31) + c;
                return h & 0x7FFFFFFF;
            }
        }
    }

    /// <summary>A changed-file row: file icon, name, dimmed folder, coloured status letter, +/− counts.</summary>
    public sealed class FileNode
    {
        internal FileNode(ChangedFile file, CommitNode? parent, bool indent, bool highlight = false)
        {
            File = file;
            Parent = parent;
            Icon = Ui.FileIcon(file.Path);
            FileName = Path.GetFileName(file.Path);
            var dir = Path.GetDirectoryName(file.Path.Replace('/', Path.DirectorySeparatorChar))?.Replace(Path.DirectorySeparatorChar, '/') ?? "";
            Folder = file.OldPath != null && file.OldPath != file.Path ? $"{dir}  ← {file.OldPath}" : dir;
            Letter = Ui.KindLetter(file.Kind);
            LetterBrush = Palette.Brush(file.Kind switch
            {
                ChangeKind.Added or ChangeKind.Untracked => Palette.Added,
                ChangeKind.Deleted => Palette.Deleted,
                ChangeKind.Renamed or ChangeKind.Copied => Palette.Colors[0],
                _ => Palette.Colors[3],
            });
            Counts = file.Kind == ChangeKind.Untracked ? "new" : file.Added == null ? (file.Kind is ChangeKind.Deleted or ChangeKind.Added ? "" : "binary") : $"+{file.Added} −{file.Deleted}";
            Indent = new Thickness(indent ? 38 : 0, 0, 0, 0);
            Weight = highlight ? FontWeights.SemiBold : FontWeights.Normal;
            ToolTipText = $"{Ui.KindName(file.Kind)}: {(file.OldPath != null ? file.OldPath + " → " : "")}{file.Path}";
        }

        internal ChangedFile File { get; }

        internal CommitNode? Parent { get; }

        public ImageMoniker Icon { get; }

        public string FileName { get; }

        public string Folder { get; }

        public string Letter { get; }

        public Brush LetterBrush { get; }

        public string Counts { get; }

        public Thickness Indent { get; }

        public FontWeight Weight { get; }

        public string ToolTipText { get; }
    }

    /// <summary>A muted one-line row ("Loading…", errors) inside an expanded commit.</summary>
    public sealed class MessageNode
    {
        internal MessageNode(CommitNode parent, string text)
        {
            Parent = parent;
            Text = text;
        }

        internal CommitNode Parent { get; }

        public string Text { get; }
    }
}

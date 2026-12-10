using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Community.VisualStudio.Toolkit;
using GitLineHistory.Core.History;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;
using Microsoft.VisualStudio.Threading;

namespace GitLineHistory.Vsix.Services
{
    /// <summary>Opens Visual Studio's diff viewer for one file of a commit.</summary>
    internal static class DiffOpener
    {
        public static async Task OpenAsync(string repoRoot, ChangedFile file, string sha, string? parentSha)
        {
            var commits = CoreServices.Instance.Commits;
            if (commits == null) return;

            await TaskScheduler.Default;
            var left = parentSha == null || file.Kind == ChangeKind.Added
                ? ""
                : await commits.GetFileAtAsync(repoRoot, parentSha, file.OldPath ?? file.Path, default) ?? "";
            var right = file.Kind == ChangeKind.Deleted
                ? ""
                : await commits.GetFileAtAsync(repoRoot, sha, file.Path, default) ?? "";

            if (IsBinary(left) || IsBinary(right))
            {
                await VS.StatusBar.ShowMessageAsync($"Git Line History: {Path.GetFileName(file.Path)} is a binary file; there's no text diff to show.");
                return;
            }

            var shortSha = Short(sha);
            var shortParent = parentSha == null ? "empty" : Short(parentSha);
            var fileName = Path.GetFileName(file.Path);
            var folder = Path.Combine(SafeName(shortSha), Guid.NewGuid().ToString("N").Substring(0, 8));
            var leftFile = WriteTemp(Path.Combine(folder, "before"), fileName, left);
            var rightFile = WriteTemp(Path.Combine(folder, "after"), fileName, right);

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            var diff = await VS.GetRequiredServiceAsync<SVsDifferenceService, IVsDifferenceService>();
            var leftPath = file.OldPath ?? file.Path;
            diff.OpenComparisonWindow2(
                leftFile,
                rightFile,
                $"{fileName} ({shortParent} → {shortSha})",
                $"{file.Path}: {shortParent} → {shortSha}",
                $"{leftPath} @ {shortParent}",
                $"{file.Path} @ {shortSha}",
                $"{file.Path}",
                null,
                (uint)(__VSDIFFSERVICEOPTIONS.VSDIFFOPT_LeftFileIsTemporary | __VSDIFFSERVICEOPTIONS.VSDIFFOPT_RightFileIsTemporary));
        }

        /// <summary>Writes <paramref name="content"/> to %TEMP%\GitLineHistory\<paramref name="folder"/>\<paramref name="fileName"/>, read-only.</summary>
        public static string WriteTemp(string folder, string fileName, string content)
        {
            var dir = Path.Combine(Path.GetTempPath(), "GitLineHistory", folder);
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, fileName);
            if (File.Exists(path)) File.SetAttributes(path, FileAttributes.Normal);
            File.WriteAllText(path, content, new UTF8Encoding(false));
            File.SetAttributes(path, FileAttributes.ReadOnly);
            return path;
        }

        /// <summary>Opens <paramref name="leftRev"/>'s version of the file against the file on disk (editable).</summary>
        /// <param name="leftRev">A revision, or null to compare with an empty file.</param>
        public static async Task OpenWorkingAsync(string repoRoot, ChangedFile file, string? leftRev)
        {
            var commits = CoreServices.Instance.Commits;
            if (commits == null) return;

            await TaskScheduler.Default;
            var left = leftRev == null || file.Kind == ChangeKind.Added || file.Kind == ChangeKind.Untracked
                ? ""
                : await commits.GetFileAtAsync(repoRoot, leftRev, file.OldPath ?? file.Path, default) ?? "";
            var diskPathForCheck = Path.Combine(repoRoot, file.Path.Replace('/', Path.DirectorySeparatorChar));
            if (IsBinary(left) || (File.Exists(diskPathForCheck) && FileLooksBinary(diskPathForCheck)))
            {
                await VS.StatusBar.ShowMessageAsync($"Git Line History: {Path.GetFileName(file.Path)} is a binary file; there's no text diff to show.");
                return;
            }
            var label = leftRev == null ? "empty" : Short(leftRev);
            var fileName = Path.GetFileName(file.Path);
            var folder = Path.Combine("working", Guid.NewGuid().ToString("N").Substring(0, 8));
            var leftFile = WriteTemp(Path.Combine(folder, "before"), fileName, left);
            var diskPath = Path.Combine(repoRoot, file.Path.Replace('/', Path.DirectorySeparatorChar));
            var rightIsTemp = file.Kind == ChangeKind.Deleted || !File.Exists(diskPath);
            var rightFile = rightIsTemp ? WriteTemp(Path.Combine(folder, "after"), fileName, "") : diskPath;

            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            var diff = await VS.GetRequiredServiceAsync<SVsDifferenceService, IVsDifferenceService>();
            var flags = __VSDIFFSERVICEOPTIONS.VSDIFFOPT_LeftFileIsTemporary;
            if (rightIsTemp) flags |= __VSDIFFSERVICEOPTIONS.VSDIFFOPT_RightFileIsTemporary;
            diff.OpenComparisonWindow2(
                leftFile,
                rightFile,
                $"{fileName} ({label} → working tree)",
                $"{file.Path}: {label} → working tree",
                $"{file.OldPath ?? file.Path} @ {label}",
                $"{file.Path} (working tree)",
                file.Path,
                null,
                (uint)flags);
        }

        /// <summary>git's own test: a NUL character in the first 8000 characters means binary.</summary>
        private static bool IsBinary(string content) => content.IndexOf('\0', 0, Math.Min(content.Length, 8000)) >= 0;

        private static bool FileLooksBinary(string path)
        {
            try
            {
                using var stream = File.OpenRead(path);
                var buffer = new byte[8000];
                var read = stream.Read(buffer, 0, buffer.Length);
                return Array.IndexOf(buffer, (byte)0, 0, read) >= 0;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>First 8 characters of a full SHA; branch and tag names are kept whole.</summary>
        public static string Short(string rev) =>
            rev.Length == 40 && IsHex(rev) ? rev.Substring(0, 8) : rev;

        private static bool IsHex(string s)
        {
            foreach (var c in s)
                if (!Uri.IsHexDigit(c)) return false;
            return true;
        }

        private static string SafeName(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }
    }
}

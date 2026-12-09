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

            var shortSha = Short(sha);
            var shortParent = parentSha == null ? "empty" : Short(parentSha);
            var fileName = Path.GetFileName(file.Path);
            var folder = Path.Combine(shortSha, Guid.NewGuid().ToString("N").Substring(0, 8));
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

        public static string Short(string sha) => sha.Length > 8 ? sha.Substring(0, 8) : sha;
    }
}

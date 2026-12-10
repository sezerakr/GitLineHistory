using System;
using System.IO;

namespace GitLineHistory.Vsix.Services
{
    /// <summary>Removes diff and "file @ revision" copies left in %TEMP%\GitLineHistory by earlier sessions.</summary>
    internal static class TempCleanup
    {
        private static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

        /// <summary>Best effort and silent: a file that is open or locked simply stays until next time.</summary>
        public static void DeleteOldFiles()
        {
            var root = Path.Combine(Path.GetTempPath(), "GitLineHistory");
            if (!Directory.Exists(root)) return;
            var cutoff = DateTime.UtcNow - MaxAge;
            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    try
                    {
                        if (File.GetLastWriteTimeUtc(file) >= cutoff) continue;
                        File.SetAttributes(file, FileAttributes.Normal);
                        File.Delete(file);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                // Empty folders, deepest first.
                var dirs = Directory.GetDirectories(root, "*", SearchOption.AllDirectories);
                Array.Sort(dirs, (a, b) => b.Length.CompareTo(a.Length));
                foreach (var dir in dirs)
                {
                    try
                    {
                        if (Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}

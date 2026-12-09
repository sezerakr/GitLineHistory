using System;
using System.IO;

namespace GitLineHistory.Core.Git
{
    public static class GitLocator
    {
        /// <summary>Override (if it exists), else git.exe on PATH, else %ProgramFiles%\Git\cmd\git.exe, else null.</summary>
        public static string? Find(string? overridePath)
        {
            if (!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath))
                return Path.GetFullPath(overridePath);

            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (var raw in path.Split(Path.PathSeparator))
            {
                var dir = raw.Trim().Trim('"');
                if (dir.Length == 0) continue;
                try
                {
                    var candidate = Path.Combine(dir, "git.exe");
                    if (File.Exists(candidate)) return candidate;
                }
                catch (ArgumentException)
                {
                    // malformed PATH entry
                }
            }

            var programFiles = Environment.GetEnvironmentVariable("ProgramFiles");
            if (!string.IsNullOrEmpty(programFiles))
            {
                var fallback = Path.Combine(programFiles, "Git", "cmd", "git.exe");
                if (File.Exists(fallback)) return fallback;
            }
            return null;
        }
    }
}

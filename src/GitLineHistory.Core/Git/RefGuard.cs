namespace GitLineHistory.Core.Git
{
    /// <summary>Rejects user-typed revisions that git could read as options or that can't be a single argument.</summary>
    public static class RefGuard
    {
        public static bool IsSafe(string? value)
        {
            if (string.IsNullOrEmpty(value) || value![0] == '-') return false;
            foreach (var c in value)
                if (c <= ' ' || c == '\x7f') return false;
            return true;
        }
    }
}

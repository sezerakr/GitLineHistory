using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace GitLineHistory.Core.Remote
{
    /// <summary>Builds GitLab web URLs from a git remote URL. No network access.</summary>
    public static class GitLabUrlBuilder
    {
        private static readonly Regex ScpLike = new Regex(@"^[^@\s/]+@(?<host>[^:/\s]+):(?<path>[^\s]+)$", RegexOptions.CultureInvariant);

        /// <summary>
        /// Project web URL, e.g. https://gitlab.com/group/proj. When <paramref name="webBaseOverride"/> is set it
        /// replaces scheme, host and port (for sub-path installs or a different SSH host). Null if unrecognised.
        /// </summary>
        public static string? ProjectWebUrl(string remoteUrl, string? webBaseOverride)
        {
            var remote = remoteUrl?.Trim() ?? "";
            if (remote.Length == 0) return null;

            string scheme, host, path;
            int port = -1;
            var scp = ScpLike.Match(remote);
            if (scp.Success)
            {
                scheme = "https";
                host = scp.Groups["host"].Value;
                path = scp.Groups["path"].Value;
            }
            else if (Uri.TryCreate(remote, UriKind.Absolute, out var uri) && uri.Host.Length > 0)
            {
                switch (uri.Scheme)
                {
                    case "http":
                    case "https":
                        scheme = uri.Scheme;
                        if (!uri.IsDefaultPort) port = uri.Port;
                        break;
                    case "ssh":
                    case "git":
                    case "git+ssh":
                        scheme = "https"; // the SSH/git port says nothing about the web port
                        break;
                    default:
                        return null;
                }
                host = uri.Host;
                path = Uri.UnescapeDataString(uri.AbsolutePath);
            }
            else
            {
                return null;
            }

            path = path.Trim('/');
            if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) path = path.Substring(0, path.Length - 4);
            path = path.Trim('/');
            if (path.Length == 0) return null;

            if (string.IsNullOrWhiteSpace(webBaseOverride))
                return port > 0 ? $"{scheme}://{host}:{port}/{path}" : $"{scheme}://{host}/{path}";

            var webBase = webBaseOverride!.Trim().TrimEnd('/');
            // An HTTP(S) remote of a sub-path install already starts with that sub-path: don't repeat it.
            if (Uri.TryCreate(webBase, UriKind.Absolute, out var baseUri))
            {
                var prefix = baseUri.AbsolutePath.Trim('/');
                if (prefix.Length > 0 && path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
                    path = path.Substring(prefix.Length + 1);
            }
            return $"{webBase}/{path}";
        }

        public static string CommitUrl(string projectUrl, string sha) => $"{projectUrl}/-/commit/{sha}";

        /// <summary>Files of a branch or tag.</summary>
        public static string TreeUrl(string projectUrl, string refName) =>
            $"{projectUrl}/-/tree/{string.Join("/", refName.Split('/').Select(Uri.EscapeDataString))}";

        /// <summary>File at a commit with lines highlighted: #L5 or #L5-9.</summary>
        public static string LineUrl(string projectUrl, string sha, string path, int start, int end)
        {
            var escaped = string.Join("/", path.Split('/').Select(Uri.EscapeDataString));
            var anchor = end > start ? $"#L{start}-{end}" : $"#L{start}";
            return $"{projectUrl}/-/blob/{sha}/{escaped}{anchor}";
        }
    }
}

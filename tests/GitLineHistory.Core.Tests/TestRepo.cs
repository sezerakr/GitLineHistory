using System.Diagnostics;
using System.Text;

namespace GitLineHistory.Core.Tests;

/// <summary>A throwaway git repository in %TEMP% with invented identities.</summary>
public sealed class TestRepo : IDisposable
{
    public const string Alice = "Alice Example <alice@example.com>";
    public const string Bob = "Bob Example <bob@example.com>";

    public string Root { get; }

    private TestRepo(string root) => Root = root;

    public static TestRepo Create(bool init = true)
    {
        var root = Path.Combine(Path.GetTempPath(), "glh-tests", Guid.NewGuid().ToString("N").Substring(0, 10));
        Directory.CreateDirectory(root);
        var repo = new TestRepo(root);
        if (init)
        {
            repo.Git("init", "-q", "-b", "main");
            repo.Git("config", "user.name", "Test Runner");
            repo.Git("config", "user.email", "runner@example.com");
            repo.Git("config", "core.autocrlf", "false");
        }
        return repo;
    }

    public static string GitExe => GitLineHistory.Core.Git.GitLocator.Find(null)
        ?? throw new InvalidOperationException("git not found for tests");

    public string FullPath(string relPath) => Path.Combine(Root, relPath.Replace('/', Path.DirectorySeparatorChar));

    public void WriteFile(string relPath, string content)
    {
        var full = FullPath(relPath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(false));
    }

    public void WriteBytes(string relPath, byte[] content)
    {
        var full = FullPath(relPath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, content);
    }

    /// <summary>Stages everything and commits; returns the full SHA.</summary>
    public string Commit(string message, string author = Alice, DateTimeOffset? date = null)
    {
        Git("add", "-A");
        var when = (date ?? DateTimeOffset.Now).ToString("yyyy-MM-ddTHH:mm:sszzz");
        var env = new Dictionary<string, string> { ["GIT_AUTHOR_DATE"] = when, ["GIT_COMMITTER_DATE"] = when };
        GitWithEnv(env, "commit", "-q", "--allow-empty-message", "--author", author, "-m", message);
        return Git("rev-parse", "HEAD").Trim();
    }

    public string Git(params string[] args) => GitWithEnv(null, args);

    private string GitWithEnv(Dictionary<string, string>? env, params string[] args)
    {
        var psi = new ProcessStartInfo(GitExe)
        {
            WorkingDirectory = Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add("core.quotepath=off");
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (env != null) foreach (var kv in env) psi.Environment[kv.Key] = kv.Value;
        using var p = Process.Start(psi)!;
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        p.WaitForExit();
        if (p.ExitCode != 0)
            throw new InvalidOperationException($"git {string.Join(" ", args)} failed: {stderr.Result}");
        return stdout.Result;
    }

    public void Dispose()
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
                File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(Root, true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

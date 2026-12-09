using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GitLineHistory.Core.Git
{
    public sealed record GitResult(int ExitCode, string StdOut, string StdErr)
    {
        public bool Success => ExitCode == 0;
    }

    public interface IGitRunner
    {
        Task<GitResult> RunAsync(string workingDirectory, IReadOnlyList<string> args, string? stdin = null, CancellationToken ct = default);
    }

    public sealed class GitNotFoundException : Exception
    {
        public GitNotFoundException(string path, Exception inner)
            : base($"git could not be started from '{path}'.", inner) { }
    }

    /// <summary>Runs the git CLI off the calling thread with UTF-8 I/O, a timeout and cancellation.</summary>
    public sealed class GitRunner : IGitRunner
    {
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private readonly string _gitExePath;
        private readonly TimeSpan _timeout;

        public GitRunner(string gitExePath, TimeSpan? timeout = null)
        {
            _gitExePath = gitExePath;
            _timeout = timeout ?? TimeSpan.FromSeconds(15);
        }

        public async Task<GitResult> RunAsync(string workingDirectory, IReadOnlyList<string> args, string? stdin = null, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();

            var allArgs = new List<string>(args.Count + 2) { "-c", "core.quotepath=off" };
            allArgs.AddRange(args);

            var psi = new ProcessStartInfo(_gitExePath)
            {
                Arguments = CommandLine.Join(allArgs),
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Utf8NoBom,
                StandardErrorEncoding = Utf8NoBom,
            };
            psi.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";

            using var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var exited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            process.Exited += (_, _) => exited.TrySetResult(true);

            try
            {
                process.Start();
            }
            catch (Win32Exception e)
            {
                throw new GitNotFoundException(_gitExePath, e);
            }

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();

            using var timeoutCts = new CancellationTokenSource(_timeout);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);
            using (linked.Token.Register(() => exited.TrySetCanceled()))
            {
                try
                {
                    var input = process.StandardInput.BaseStream;
                    if (stdin != null)
                    {
                        var bytes = Utf8NoBom.GetBytes(stdin);
                        await input.WriteAsync(bytes, 0, bytes.Length, linked.Token).ConfigureAwait(false);
                    }
                    input.Close();
                }
                catch (IOException)
                {
                    // git exited before reading all input; its exit code and stderr tell the story.
                }
                catch (OperationCanceledException)
                {
                    // handled by awaiting 'exited' below
                }

                try
                {
                    await exited.Task.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    TryKill(process);
                    ct.ThrowIfCancellationRequested();
                    throw new OperationCanceledException($"git {string.Join(" ", args)} timed out after {_timeout.TotalSeconds:0} s.");
                }
            }

            process.WaitForExit(); // flushes async output readers
            return new GitResult(process.ExitCode, await stdoutTask.ConfigureAwait(false), await stderrTask.ConfigureAwait(false));
        }

        private static void TryKill(Process p)
        {
            try
            {
                if (!p.HasExited) p.Kill();
            }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
        }
    }

    /// <summary>Quotes arguments per the Windows CommandLineToArgvW rules.</summary>
    internal static class CommandLine
    {
        public static string Join(IEnumerable<string> args)
        {
            var sb = new StringBuilder();
            foreach (var a in args)
            {
                if (sb.Length > 0) sb.Append(' ');
                Append(sb, a);
            }
            return sb.ToString();
        }

        private static void Append(StringBuilder sb, string arg)
        {
            if (arg.Length > 0 && arg.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0)
            {
                sb.Append(arg);
                return;
            }

            sb.Append('"');
            var backslashes = 0;
            foreach (var c in arg)
            {
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }
                if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1);
                }
                else
                {
                    sb.Append('\\', backslashes);
                }
                backslashes = 0;
                sb.Append(c);
            }
            sb.Append('\\', backslashes * 2);
            sb.Append('"');
        }
    }
}

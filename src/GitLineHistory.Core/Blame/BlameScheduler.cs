using System;
using System.Threading;
using System.Threading.Tasks;

namespace GitLineHistory.Core.Blame
{
    /// <summary>
    /// Debounces work requests: a new request cancels the pending or running one, and only the latest
    /// request's result is delivered.
    /// </summary>
    public sealed class BlameScheduler : IDisposable
    {
        private readonly TimeSpan _debounce;
        private readonly Func<TimeSpan, CancellationToken, Task> _delay;
        private readonly object _gate = new object();
        private CancellationTokenSource? _cts;
        private long _version;

        public BlameScheduler(TimeSpan debounce, Func<TimeSpan, CancellationToken, Task>? delay = null)
        {
            _debounce = debounce;
            _delay = delay ?? Task.Delay;
        }

        /// <summary>Raised for failures of the latest request other than cancellation.</summary>
        public event Action<Exception>? Error;

        public void Request<T>(Func<CancellationToken, Task<T>> work, Action<T> onResult, bool immediate = false)
        {
            CancellationTokenSource cts;
            long version;
            lock (_gate)
            {
                _cts?.Cancel();
                _cts?.Dispose();
                _cts = cts = new CancellationTokenSource();
                version = ++_version;
            }
            _ = RunAsync(work, onResult, immediate, cts.Token, version);
        }

        public void Cancel()
        {
            lock (_gate)
            {
                _cts?.Cancel();
                _version++;
            }
        }

        private async Task RunAsync<T>(Func<CancellationToken, Task<T>> work, Action<T> onResult, bool immediate, CancellationToken ct, long version)
        {
            try
            {
                if (!immediate && _debounce > TimeSpan.Zero)
                    await _delay(_debounce, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();

                var result = await work(ct).ConfigureAwait(false);
                if (IsCurrent(version)) onResult(result);
            }
            catch (OperationCanceledException)
            {
                // superseded or cancelled
            }
            catch (Exception e)
            {
                if (IsCurrent(version)) Error?.Invoke(e);
            }
        }

        private bool IsCurrent(long version)
        {
            lock (_gate) return version == _version;
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _cts?.Cancel();
                _cts?.Dispose();
                _cts = null;
                _version++;
            }
        }
    }
}

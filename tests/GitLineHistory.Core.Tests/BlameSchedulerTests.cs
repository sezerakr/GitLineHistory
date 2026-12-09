using GitLineHistory.Core.Blame;

namespace GitLineHistory.Core.Tests;

public class BlameSchedulerTests
{
    /// <summary>Delay controlled by the test: each call is recorded and completes when released or cancelled.</summary>
    private sealed class FakeDelay
    {
        public readonly List<TaskCompletionSource<bool>> Calls = new();

        public Task Delay(TimeSpan _, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            ct.Register(() => tcs.TrySetCanceled(ct));
            lock (Calls) Calls.Add(tcs);
            return tcs.Task;
        }
    }

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Second_request_within_debounce_cancels_first()
    {
        var delay = new FakeDelay();
        using var s = new BlameScheduler(TimeSpan.FromMilliseconds(500), delay.Delay);
        var started = new List<int>();
        var result = new TaskCompletionSource<int>();

        s.Request(ct => { started.Add(1); return Task.FromResult(1); }, r => result.TrySetResult(r));
        s.Request(ct => { started.Add(2); return Task.FromResult(2); }, r => result.TrySetResult(r));
        Assert.True(delay.Calls[0].Task.IsCanceled);
        delay.Calls[1].SetResult(true);

        Assert.Equal(2, await result.Task.Within(Timeout));
        Assert.Equal(new[] { 2 }, started);
    }

    [Fact]
    public async Task In_flight_work_superseded_result_dropped()
    {
        using var s = new BlameScheduler(TimeSpan.FromMilliseconds(500));
        var slow = new TaskCompletionSource<int>();
        var results = new List<int>();
        var second = new TaskCompletionSource<bool>();

        s.Request(ct => slow.Task, r => { lock (results) results.Add(r); }, immediate: true);
        s.Request(ct => Task.FromResult(2), r => { lock (results) results.Add(r); second.TrySetResult(true); }, immediate: true);
        await second.Task.Within(Timeout);
        slow.SetResult(1);
        await Task.Delay(100);

        Assert.Equal(new[] { 2 }, results);
    }

    [Fact]
    public async Task Immediate_skips_delay()
    {
        var delay = new FakeDelay();
        using var s = new BlameScheduler(TimeSpan.FromMilliseconds(500), delay.Delay);
        var result = new TaskCompletionSource<int>();

        s.Request(ct => Task.FromResult(7), r => result.TrySetResult(r), immediate: true);

        Assert.Equal(7, await result.Task.Within(Timeout));
        Assert.Empty(delay.Calls);
    }

    [Fact]
    public async Task Exception_raises_Error_and_no_result()
    {
        using var s = new BlameScheduler(TimeSpan.Zero);
        var error = new TaskCompletionSource<Exception>();
        var gotResult = false;
        s.Error += e => error.TrySetResult(e);

        s.Request<int>(ct => throw new InvalidOperationException("boom"), _ => gotResult = true, immediate: true);

        var e = await error.Task.Within(Timeout);
        Assert.Equal("boom", e.Message);
        Assert.False(gotResult);
    }

    [Fact]
    public async Task Cancel_drops_pending_request()
    {
        var delay = new FakeDelay();
        using var s = new BlameScheduler(TimeSpan.FromMilliseconds(500), delay.Delay);
        var gotResult = false;

        s.Request(ct => Task.FromResult(1), _ => gotResult = true);
        s.Cancel();
        await Task.Delay(50);

        Assert.True(delay.Calls[0].Task.IsCanceled);
        Assert.False(gotResult);
    }
}

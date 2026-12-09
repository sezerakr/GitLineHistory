namespace GitLineHistory.Core.Tests;

internal static class TaskTestExtensions
{
    /// <summary>Task.WaitAsync equivalent that also works on .NET Framework.</summary>
    public static async Task<T> Within<T>(this Task<T> task, TimeSpan timeout)
    {
        var done = await Task.WhenAny(task, Task.Delay(timeout));
        if (done != task) throw new TimeoutException();
        return await task;
    }

    public static async Task Within(this Task task, TimeSpan timeout)
    {
        var done = await Task.WhenAny(task, Task.Delay(timeout));
        if (done != task) throw new TimeoutException();
        await task;
    }
}

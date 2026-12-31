// Work the network layer starts and nobody awaits where it starts: a character leaving without a connection, a background
// save, a ban the macro detector asked for. The stop of the server waits for it (IServerNetwork.FlushAsync, code review
// R9-3). Writes that must keep an order go through Core/Primitives/WriteQueue.cs instead.
using System.Collections.Concurrent;

namespace RoServer.Modules.Network;

internal sealed class RunningTasks
{
    private readonly ConcurrentDictionary<Task, byte> _tasks = new();

    /// <summary>Counts the task as running until it ends; returns it.</summary>
    public Task Add(Task task)
    {
        _tasks.TryAdd(task, 0);
        task.ContinueWith(t => _tasks.TryRemove(t, out _), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        return task;
    }

    /// <summary>Waits until none is running, also for those added while it waits. A failure is the task's own to report.</summary>
    public async Task DrainAsync()
    {
        while (_tasks.Keys is { Count: > 0 } running)
        {
            await Task.WhenAll(running).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            foreach (var task in running) _tasks.TryRemove(task, out _); // this may run before Add's own removal
        }
    }
}

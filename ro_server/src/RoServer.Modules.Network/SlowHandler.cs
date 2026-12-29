// A line in the log for a client packet whose handler does not come back (written for ro_server; rathena has no awaits).
// PacketConnection.RunAsync reads the next packet only after the handler of the last one, so a handler that hangs (a
// database that does not answer, an Ask to a map that no longer runs) makes that one connection deaf while the map goes
// on sending to it: from outside it looked like nothing at all. The wait itself is not cut short, because the packets of a
// connection are handled in order and the rest of a half-run handler could still change the player.
namespace RoServer.Modules.Network;

internal static class SlowHandler
{
    /// <summary>How long a handler may take before the first line; every next line comes after twice the time.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Waits for the handler (its exception goes to the caller) and logs while it is still running after limit, 2 * limit
    /// more and so on, and once more when it came back after all. who names the connection, the player and the packet.
    /// </summary>
    public static async Task WatchAsync(Task handler, Func<string> who, TimeSpan limit, Action<string> log)
    {
        if (!handler.IsCompleted)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            string Seconds() => System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
            var wait = limit;
            var late = false;
            while (true)
            {
                using var done = new CancellationTokenSource();
                var first = await Task.WhenAny(handler, Task.Delay(wait, done.Token)).ConfigureAwait(false);
                done.Cancel(); // no timer stays behind
                if (first == handler) break;
                late = true;
                log($"map: {who()} is still being handled after {Seconds()} s; this client gets no answers until it is done");
                wait *= 2;
            }
            if (late) log($"map: {who()} was done after {Seconds()} s");
        }
        await handler.ConfigureAwait(false);
    }
}

// The database side of Core's economy commit (RoServer.Core/Items/EconomyCommit.cs): every player
// of one trade, storage move or NPC sale is written in ONE transaction (PRD §3.2 #8, §5.8).
// Runs synchronously on the map actor: the map waits for the transaction so that no other job
// changes these players between the change and the write.
using RoServer.Bootstrap;
using RoServer.Core.Items;
using RoServer.Core.Units;

namespace RoServer.Modules.Persistence;

public sealed class EconomyStore(PlayerStore players) : IEconomyStore
{
    public void Commit(IReadOnlyList<Player> list)
    {
        var snaps = list.Select(p => new SaveSnapshot(p)).ToList();
        players.SaveManyAsync(snaps).GetAwaiter().GetResult();
        foreach (var s in snaps) s.Apply();
    }

    /// <summary>A cross-map trade (Core/Items/Trade.Remote.cs): the partner's snapshot is taken on its own map actor.</summary>
    public IEconomySnapshot Capture(Player p) => new SaveSnapshot(p);

    /// <summary>
    /// The players taken now and the snapshots taken on other actors, in one transaction. Only the players taken here
    /// get their row ids now; a captured snapshot's Apply runs later on its own player's map actor.
    /// </summary>
    public void Commit(IReadOnlyList<Player> list, IReadOnlyList<IEconomySnapshot> captured)
    {
        var snaps = list.Select(p => new SaveSnapshot(p)).ToList();
        players.SaveManyAsync([.. snaps, .. captured.Cast<SaveSnapshot>()]).GetAwaiter().GetResult();
        foreach (var s in snaps) s.Apply();
    }
}

/// <summary>
/// Fault injection for tests (MCP fault_inject / fault_clear, test database only): while armed,
/// economy transactions throw before COMMIT, so the database rolls back. db_kill instead ends the whole
/// process at that point (PRD §10 layer 7 "提交前殺程序", M4-2): every row of the transaction is written, COMMIT
/// is not sent, the process is gone, and PostgreSQL rolls the open transaction back when the connection drops.
/// </summary>
public sealed class DbFaults : IDbFaults
{
    private int _remaining;
    private int _killAt;

    /// <summary>Fails the next count economy commits (-1: until cleared).</summary>
    public void Arm(int count = -1) => Volatile.Write(ref _remaining, count);

    /// <summary>The nth economy commit from now kills the process before COMMIT (1: the next one).</summary>
    public void ArmKill(int nth) => Volatile.Write(ref _killAt, nth);

    public void Clear()
    {
        Volatile.Write(ref _remaining, 0);
        Volatile.Write(ref _killAt, 0);
    }

    public bool Armed => Volatile.Read(ref _remaining) != 0 || Volatile.Read(ref _killAt) != 0;

    /// <summary>What the process does for db_kill: TerminateProcess / SIGKILL, no shutdown save (tests may replace it).</summary>
    public Action Kill { get; set; } = static () =>
    {
        Console.Out.WriteLine("fault_inject db_kill: killing the process before COMMIT");
        Console.Out.Flush();
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    };

    public void ThrowIfArmed()
    {
        while (true)
        {
            var k = Volatile.Read(ref _killAt);
            if (k == 0) break;
            if (Interlocked.CompareExchange(ref _killAt, k - 1, k) != k) continue;
            if (k == 1) Kill();
            break;
        }
        while (true)
        {
            var n = Volatile.Read(ref _remaining);
            if (n == 0) return;
            if (n < 0 || Interlocked.CompareExchange(ref _remaining, n - 1, n) == n)
                throw new InvalidOperationException("injected database failure (fault_inject db_fail)");
        }
    }
}

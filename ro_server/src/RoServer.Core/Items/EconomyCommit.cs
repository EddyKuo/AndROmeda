// Economy changes (NPC buy/sell, storage, trade) are written in one database transaction and the
// client is answered only after the write succeeded (PRD §3.2 #8, §5.8; ro-server-plan §5.3 rule 6).
//
// How: on the map actor, remember the players' items, zeny and storage, run the change in memory with
// their packets held back (Player.HeldPackets), then write every involved player in one transaction
// (IEconomyStore, implemented by RoServer.Host). On success the held packets go out; on failure the
// memory is put back as it was, the held packets are dropped and the caller answers "failed".
//
// The write runs synchronously on the map actor: the map waits for one transaction (a few ms) instead
// of letting other jobs change the same players between the change and the write. rathena saves after
// the change (trade.cpp:681-685 chrif_save for each side separately); this makes both sides one write.
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>Writes the given players (character row, inventory, storage, quests...) in one transaction.</summary>
public interface IEconomyStore
{
    /// <summary>Throws when the transaction failed; nothing was written then.</summary>
    void Commit(IReadOnlyList<Player> players);

    /// <summary>
    /// What Commit would write for p, taken now on p's map actor, for a commit that runs on another actor (a cross-map
    /// trade, Items/Trade.Remote.cs). The default keeps the player itself (test stores that only count players).
    /// </summary>
    IEconomySnapshot Capture(Player p) => new LivePlayer(p);

    /// <summary>Commit for the players (taken now) and the snapshots taken on other actors, in one transaction.</summary>
    void Commit(IReadOnlyList<Player> players, IReadOnlyList<IEconomySnapshot> captured) =>
        Commit([.. players, .. captured.OfType<LivePlayer>().Select(c => c.Player)]);
}

/// <summary>A player's state taken on its map actor for IEconomyStore.Commit on another actor.</summary>
public interface IEconomySnapshot
{
    /// <summary>On the player's map actor after the write: live items take the row ids the write gave them.</summary>
    void Apply();
}

/// <summary>IEconomyStore.Capture's default: the player itself.</summary>
public sealed class LivePlayer(Player player) : IEconomySnapshot
{
    public Player Player { get; } = player;
    public void Apply() { }
}

public static class EconomyCommit
{
    private sealed record Saved(Player Player, List<InventoryItem> Inventory, int Zeny, int Weight, List<InventoryItem> Storage, int StorageAmount);

    /// <summary>
    /// Runs change (true = something changed and must be written; false = a game failure, nothing changed) and
    /// writes the players with store. Returns false when change failed or the write failed (memory restored).
    /// </summary>
    public static bool Run(IEconomyStore? store, IReadOnlyList<Player> players, Func<bool> change) => Run(store, players, [], change);

    /// <summary>
    /// Run with snapshots of players on other map actors written in the same transaction (a cross-map trade,
    /// Items/Trade.Remote.cs). A player whose cross-map trade is not settled yet is not changed: false.
    /// </summary>
    public static bool Run(IEconomyStore? store, IReadOnlyList<Player> players, IReadOnlyList<IEconomySnapshot> captured, Func<bool> change)
    {
        if (players.Any(p => Trade.Unsettled(p) is not null)) return false;
        var saved = players.Select(p => new Saved(p, p.Inventory.Select(i => i.Clone()).ToList(), p.Character.Zeny, p.Status.Weight,
            StorageState.Of(p).Items.Select(i => i.Clone()).ToList(), StorageState.Of(p).Items.Count)).ToList();
        foreach (var p in players) p.HeldPackets = [];
        bool ok;
        try
        {
            ok = change();
            if (ok && store is not null)
            {
                if (captured.Count == 0) store.Commit(players);
                else store.Commit(players, captured);
            }
        }
        catch (Exception) when (store is not null)
        {
            Restore(saved);
            foreach (var p in players) p.HeldPackets = null;
            foreach (var p in players) Status.WeightStatus.Resync(p); // the overweight statuses follow the old weight
            return false;
        }
        catch
        {
            Restore(saved);
            foreach (var p in players) p.HeldPackets = null;
            foreach (var p in players) Status.WeightStatus.Resync(p);
            throw;
        }
        foreach (var p in players)
        {
            var held = p.HeldPackets!;
            p.HeldPackets = null;
            foreach (var packet in held) p.Send(packet);
        }
        return ok;
    }

    private static void Restore(List<Saved> saved)
    {
        foreach (var s in saved)
        {
            var p = s.Player;
            // keep the database ids the write may have handed out to rows that are now rolled back
            p.Inventory.Clear();
            p.Inventory.AddRange(s.Inventory);
            p.Character.Zeny = s.Zeny;
            p.Status.Weight = s.Weight;
            var st = StorageState.Of(p);
            st.Items.Clear();
            st.Items.AddRange(s.Storage);
        }
    }

    /// <summary>Packets a player gets when a change was rolled back: the client's view is the old one again.</summary>
    public static void ResendZeny(Player p) => p.Send(new ZcLongparChange { VarId = World.Sp.Zeny, Amount = p.Character.Zeny });
}

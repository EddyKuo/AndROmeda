// Rental items. Ported from rathena src/map/pc.cpp (commit 1c33058), GPL-3.0: pc_inventory_rental_end 1170-1182,
// pc_inventory_rental_clear 1188-1194, pc_inventory_rentals 1200-1227, pc_inventory_rental_add 1235-1252 and the rental
// part of pc_additem 6074-6085; clif_rental_time (clif.cpp:18376-18385) and clif_rental_expired (18390-18399).
//
// The timer lives on the player's map actor; when it fires after the player moved to another map, the check is posted
// to that map. pc_scdata_received calls Check at login (RoServer.Host MapServer.OnEnter). Left out: the
// time(nullptr) > expire_time branch of pc_additem (the item is added first here, then removed by the check).
using System.Runtime.CompilerServices;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

public static class Rentals
{
    private sealed class State
    {
        public TimerHandle? Timer;
        public MapInstance? TimerMap;
    }

    private static readonly ConditionalWeakTable<Player, State> States = new();
    private const long MaxTimerMs = 3_600_000; // 1 hour each timer to keep announcing to the owner

    private static long SecondsLeft(Player sd, InventoryItem it) => (long)Math.Ceiling((it.ExpireTime!.Value - WallClock.Of(sd).GetUtcNow().UtcDateTime).TotalSeconds);

    /// <summary>pc_additem for an item with an expire time: clif_rental_time and pc_inventory_rental_add.</summary>
    public static void Added(Player sd, InventoryItem it, int nameId)
    {
        if (it.ExpireTime is null) return;
        var seconds = Math.Max(0, SecondsLeft(sd, it));
        sd.Send(new ZcCashTimeCounter { ItemId = (uint)nameId, Seconds = (uint)seconds });
        Add(sd, seconds);
    }

    /// <summary>pc_inventory_rental_add: a timer for the first rental to end (at most an hour away).</summary>
    public static void Add(Player sd, long seconds)
    {
        if ((sd.Map ?? sd.PendingMap) is not { } map || !map.Actor.IsCurrent) return;
        var st = States.GetOrCreateValue(sd);
        var tick = seconds * 1000;
        if (st.Timer is { IsCancelled: false } t)
        {
            if (t.Due - map.Now > tick)
            { // Update Timer as this one ends first than the current one
                Clear(sd);
                Start(sd, map, map.Now + tick);
            }
        }
        else Start(sd, map, map.Now + Math.Min(tick, MaxTimerMs));
    }

    /// <summary>pc_inventory_rental_clear.</summary>
    public static void Clear(Player sd)
    {
        if (!States.TryGetValue(sd, out var st) || st.Timer is null) return;
        st.Timer.Cancel();
        st.Timer = null;
        st.TimerMap = null;
    }

    private static void Start(Player sd, MapInstance map, long due)
    {
        var st = States.GetOrCreateValue(sd);
        TimerHandle? handle = null;
        handle = map.Actor.AddTimer(due, _ => End(sd, map, handle!));
        st.Timer = handle;
        st.TimerMap = map;
    }

    /// <summary>pc_inventory_rental_end: the timer's check, on the player's current map.</summary>
    private static void End(Player sd, MapInstance timerMap, TimerHandle handle)
    {
        if (!States.TryGetValue(sd, out var st) || !ReferenceEquals(st.Timer, handle)) return; // invalid timer id
        st.Timer = null;
        if ((sd.Map ?? sd.PendingMap) is not { } map) return; // gone
        if (map == timerMap) Check(sd, map);
        else map.Actor.Post(() => { if ((sd.Map ?? sd.PendingMap) == map) Check(sd, map); });
    }

    /// <summary>
    /// pc_inventory_rentals: expired rentals run their unequip script, are announced (clif_rental_expired) and deleted;
    /// the others are announced (clif_rental_time) and the next check is set.
    /// </summary>
    public static void Check(Player sd, MapInstance map)
    {
        var data = map.Data;
        if (data is null) return;
        long nextTick = long.MaxValue;
        var c = 0;
        foreach (var it in sd.Inventory.Where(i => i.NameId != 0 && i.ExpireTime is not null).OrderBy(i => i.Index).ToList())
        {
            var d = data.Items.Get(it.NameId);
            if (it.ExpireTime!.Value <= WallClock.Of(map).GetUtcNow().UtcDateTime)
            {
                if (d?.UnEquipScript is { Length: > 0 } && data.Status.Scripts is { } runner)
                    runner.Run(new ItemScriptCall(sd, d, ItemScriptKind.OnUnequip));
                sd.Send(new ZcCashItemDelete { Index = (ushort)(it.Index + 2), ItemId = (uint)it.NameId });
                InventoryOps.Delete(sd, data, it.Index, it.Amount);
            }
            else
            {
                var expire = SecondsLeft(sd, it);
                sd.Send(new ZcCashTimeCounter { ItemId = (uint)it.NameId, Seconds = (uint)expire });
                nextTick = Math.Min(expire * 1000, nextTick);
                c++;
            }
        }
        Clear(sd);
        if (c > 0) Start(sd, map, map.Now + Math.Min(nextTick, MaxTimerMs));
    }
}

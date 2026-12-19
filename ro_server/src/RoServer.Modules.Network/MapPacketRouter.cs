// Table-driven dispatch of the map server's client packets (code review §4.3 axis A item 2, Wave 2). Each route says
// when it may run and what is checked before its job, so a new packet cannot forget the p.OnMap check:
//   - Gate: rathena clif_parse (clif.cpp:25788-25795) drops every packet but clif_parse_LoadEndAck while
//     sd->prev == nullptr. RouteGate.OnMap mirrors that (here: unless the LoadEnd job is still queued, see
//     MapServer.Session.LoadEndPending); RouteGate.Always runs before the player is on a map.
//   - MapActor routes decode on the connection (a malformed packet fails there, as before) and return the job that
//     runs on the player's map queue; JobGuard is checked there first, in the order OnMap, Alive, CanActNotSitting,
//     SkillAllowed.
//   - Connection routes run on the connection itself (chat, whisper, quit, restart and the entry packets).
// Every map server client packet but CZ_ENTER2 has a route (the per-system files add theirs, MapServer.Routes.cs);
// a packet without one goes to the fallback, which logs it.
using RoServer.Bootstrap;
using RoServer.Core;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Modules.Network;

/// <summary>When a packet may run at all.</summary>
internal enum RouteGate
{
    /// <summary>Only once the player is on a map, or its LoadEnd job is queued (clif.cpp:25792).</summary>
    OnMap,
    /// <summary>Also before the player is on a map (LoadEnd, keepalives, the loading screen's answer).</summary>
    Always,
}

/// <summary>Checks made on the map queue before a MapActor route's job, in this order. None has to be written out.</summary>
[Flags]
internal enum JobGuard
{
    None = 0,
    /// <summary>The player is on the map (not between maps): <c>if (!p.OnMap) return;</c>.</summary>
    OnMap = 1,
    /// <summary>The player is alive: <c>if (p.IsDead) return;</c>.</summary>
    Alive = 2,
    /// <summary>clif_parse_UseSkillToId / ToPos: PCBLOCK_SKILL answers MSI_BUSY, a progress bar ignores the request.</summary>
    SkillAllowed = 4,
    /// <summary>
    /// clif_parse_UseSkillToPos / ToPosMoreInfo (clif.cpp:13107-13110, 13136-13139): pc_cant_act or pc_issit drops the
    /// request silently, before clif_parse_UseSkillToPosSub's PCBLOCK_SKILL check (so before SkillAllowed).
    /// </summary>
    CanActNotSitting = 8,
}

/// <summary>One client packet on the map server connection.</summary>
internal readonly record struct MapPacketContext(PacketConnection Conn, MapServer.Session Session, Player Player, ushort Id, byte[] Bytes);

/// <summary>What a route declares; the routing table test compares these with the old switch.</summary>
internal sealed record MapPacketRouteInfo(ushort Id, RouteGate Gate, bool RunOnMapActor, JobGuard Guards);

internal sealed class MapPacketRouter(Func<Player, Action<MapInstance>, bool> post, Func<Player, bool> skillAllowed,
    Func<MapPacketContext, Task> fallback)
{
    private sealed record Route(MapPacketRouteInfo Info, Func<MapPacketContext, Action<MapInstance>?>? Job,
        Func<MapPacketContext, Task>? Inline);

    private readonly Dictionary<ushort, Route> _routes = [];

    public IReadOnlyCollection<MapPacketRouteInfo> Routes => _routes.Values.Select(r => r.Info).ToList();

    /// <summary>Decodes on the connection; the returned job (null: the packet is dropped) runs on the player's map
    /// queue after <paramref name="guards"/>.</summary>
    public MapPacketRouter OnMapActor(ushort id, JobGuard guards, Func<MapPacketContext, Action<MapInstance>?> job)
    {
        Add(new Route(new MapPacketRouteInfo(id, RouteGate.OnMap, true, guards), job, null));
        return this;
    }

    /// <summary>Runs on the connection; the handler posts to the map queue itself if it needs to.</summary>
    public MapPacketRouter OnConnection(ushort id, RouteGate gate, Func<MapPacketContext, Task> handler)
    {
        Add(new Route(new MapPacketRouteInfo(id, gate, false, JobGuard.None), null, handler));
        return this;
    }

    public MapPacketRouter OnConnection(ushort id, RouteGate gate, Action<MapPacketContext> handler) =>
        OnConnection(id, gate, c => { handler(c); return Task.CompletedTask; });

    private void Add(Route r)
    {
        if (!_routes.TryAdd(r.Info.Id, r)) throw new InvalidOperationException($"0x{r.Info.Id:x4} has two routes");
    }

    public async Task DispatchAsync(MapPacketContext c)
    {
        _routes.TryGetValue(c.Id, out var r);
        // LoadEndPending is read first: once it is false the LoadEnd job has already set OnMap, so a packet is never
        // dropped in between.
        if (r?.Info.Gate != RouteGate.Always && !c.Session.LoadEndPending && !c.Player.OnMap) return;
        if (r is null) { await fallback(c); return; }
        if (r.Inline is { } inline) { await inline(c); return; }
        if (r.Job!(c) is not { } job) return;
        var p = c.Player;
        var g = r.Info.Guards;
        post(p, g == JobGuard.None ? job : map =>
        {
            if ((g & JobGuard.OnMap) != 0 && !p.OnMap) return;
            if ((g & JobGuard.Alive) != 0 && p.IsDead) return;
            if ((g & JobGuard.CanActNotSitting) != 0 && (NpcClick.CantAct(map, p) || Sitting.IsSitting(p))) return;
            if ((g & JobGuard.SkillAllowed) != 0 && !skillAllowed(p)) return;
            job(map);
        });
    }
}

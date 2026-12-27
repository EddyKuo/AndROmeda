// NPCs on one map and their trigger areas.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:951-982 npc_ontouch_event, npc_ontouch2_event
//  - src/map/npc.cpp:1793-1825 npc_event (the ontouch flags), 1827-1850 npc_touch_areanpc_sub
//  - src/map/npc.cpp:1857-1893 npc_touchnext_areanpc
//  - src/map/npc.cpp:1895-1955 npc_touch_areanpc, 1957-1994 npc_touch_area_allnpc
//  - src/map/unit.cpp:680-690 (unit_walktoxy_timer, BL_PC: touch after each step)
//  - src/map/npc.cpp:4970-5000 npc_setcells (CELL_NPC = any trigger span covers the cell)
//  - src/map/npc.cpp:1035-1116 npc_enable_target, 989-1000 npc_enable_sub, 1014-1028 npc_cloaked_sub
//  - src/map/npc.cpp:1900-1907 (npc_touch_areanpc skips disabled, cloaked and other characters' dynamic NPCs)
//
// npc_enable_target: a disabled NPC (is_invisible) leaves the block list here (vanish CLR_OUTSIGHT) instead of
// staying in it unsent, and comes back with clif_spawn; the client sees the same packets. The appear packet carries
// the NPC's option for everyone (rathena toggles OPTION_CLOAK per viewer in clif_set_unit_idle).
//
// Differences on purpose:
// - map_data.npc[] keeps the NPCs with an area first, warps before scripts, so a warp wins
//   like rathena's "warp type sorted first"; CELL_NPC is computed from the spans.
// - npc_event_sub queues an event while the player runs another script (npc_event_enqueue);
//   here the event is dropped instead.
// - The warp goes through GameWorld.WarpAsync, which runs after the current map job: the walk
//   is stopped at once so no further step happens on the old map. It vanishes with CLR_TELEPORT
//   instead of CLR_OUTSIGHT, and count_rewarp / pc_job_can_entermap are not checked.
// - Hiding (pc_ishiding, SC_CAMOUFLAGE) does not exist yet, so only death blocks a warp.
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.Primitives;

namespace RoServer.Core.World;

public sealed partial class MapInstance
{
    private readonly List<Npc> _npcs = [];
    /// <summary>map_data.npc_num_warp / npc_num_area: 0 &lt;= warps &lt; area NPCs &lt;= npc_num.</summary>
    private int _npcNumWarp, _npcNumArea;

    /// <summary>The world this map belongs to (warps, the script host); set when GameWorld loads the map.</summary>
    public GameWorld? World { get; private set; }

    /// <summary>map_data.npc[]: NPCs with a trigger area first (warps, then scripts), then the rest.</summary>
    public IReadOnlyList<Npc> Npcs { get { Actor.CheckAccess(); return _npcs; } }

    public Npc? FindNpc(int id)
    {
        Actor.CheckAccess();
        foreach (var n in _npcs) if (n.Id == id) return n;
        return null;
    }

    /// <summary>
    /// Places every NPC registered for this map (npc_parse_* map_addnpc + map_addblock at load), in the registry's
    /// map_data.npc[] order: adding an already grouped list again keeps its order, so unloads before the load keep
    /// npc_remove_map's swaps (NpcRegistry.Layout).
    /// </summary>
    internal void PlaceNpcs(GameWorld world)
    {
        World = world;
        var layout = world.Npcs.Layout(Name);
        // map_addblock runs as each NPC is parsed (npc.cpp:3869, 3949, 4227, 4463, 4640, 4730), so the blocks get them in
        // load order, newest at the head; map_data.npc[] (the layout) is grouped differently. An NPC that movenpc put into
        // another block before this map loaded went to the head of that block at the time (map_moveblock, map.cpp:518-565):
        // after the NPCs loaded before the move, before those loaded after it (a later @loadnpc of this map, order46).
        var placed = layout.ToHashSet();
        var entering = new List<Npc>();
        foreach (var npc in world.Npcs.OnMap(Name))
            if (placed.Contains(npc) && npc.Map is null && Cells.InBounds(npc.X, npc.Y)) entering.Add(npc);
        // stable: NPCs registered without a sequence (0) keep the registry's load order
        foreach (var npc in entering.OrderBy(n => n.UnloadedBlockMove != 0 ? n.UnloadedBlockMove : n.LoadedBlockSeq))
        {
            AddBlock(npc);
            npc.UnloadedBlockMove = 0;
        }
        foreach (var npc in layout) PlaceNpc(npc);
    }

    internal void PlaceNpc(Npc npc)
    {
        Actor.CheckAccess();
        if (npc.Map is not null) return; // placed already
        if (!Cells.InBounds(npc.X, npc.Y)) return; // npc_parse_*: out of bounds, not added
        npc.Mobs = Data?.Mobs;
        AddInOrder(_npcs, ref _npcNumWarp, ref _npcNumArea, npc);
        if (npc.Visible && !npc.IsInvisible) Add(npc); // map_addblock + clif_spawn
        else
        {
            AddBlock(npc); // map_addblock: in its block like any NPC, but never sent
            npc.Map = this;       // on the map but never sent (no view data / JT_INVISIBLE / disabled before the map loaded)
        }
    }

    /// <summary>
    /// npc_unload for one NPC of a live map (content reload, unloadnpc, a dynamic NPC's timeout, an instance's end):
    /// npc_remove_map vanishes it with CLR_RESPAWN (npc.cpp:3415, rathena 1c33058, GPL-3.0) and it leaves map_data.npc[]. Live
    /// batch 23: Help Me Shorty went with ZC_NOTIFY_VANISH type 2 on rathena, 0 here.
    /// </summary>
    internal void UnplaceNpc(Npc npc)
    {
        Actor.CheckAccess();
        if (!RemoveInOrder(_npcs, ref _npcNumWarp, ref _npcNumArea, npc)) return;
        if (Find(npc.Id) == npc) Remove(npc, VanishType.Retired);
        DelBlock(npc); // npc_remove_map: map_delblock (npc.cpp:3417), also for one never shown
        npc.Map = null;
    }

    /// <summary>
    /// mvptomb_create's map_addnpc + map_addblock (mob.cpp:224-226): in map_data.npc[] and its block, not shown to the
    /// players around until <see cref="MapInstance.ShowSpawned"/> (Units/MvpTomb.cs).
    /// </summary>
    internal void PlaceTomb(Npc nd)
    {
        Actor.CheckAccess();
        nd.Mobs = Data?.Mobs;
        AddInOrder(_npcs, ref _npcNumWarp, ref _npcNumArea, nd);
        AddUnshown(nd);
    }

    /// <summary>
    /// mvptomb_destroy (mob.cpp:236-257): clif_clearunit_area(CLR_OUTSIGHT), map_delblock, out of map_data.npc[].
    /// </summary>
    internal void RemoveTomb(Npc nd)
    {
        Actor.CheckAccess();
        if (!RemoveInOrder(_npcs, ref _npcNumWarp, ref _npcNumArea, nd)) return;
        if (Find(nd.Id) == nd) Remove(nd, VanishType.OutOfSight);
        nd.Map = null;
    }

    /// <summary>
    /// map_addnpc (src/map/map.cpp:2759-2814, rathena 1c33058, GPL-3.0): NPCs with a trigger area are grouped, warps
    /// first, by swapping, so the order inside each group is not the load order. @mapinfo 2 lists map_data.npc[] as it
    /// is (live batch 32: prt_fild08 showed the six warps first on rathena, the load order here).
    /// </summary>
    public static void AddInOrder(List<Npc> npcs, ref int numWarp, ref int numArea, Npc nd)
    {
        var area = nd.HasArea && nd.Subtype is NpcSubtype.Warp or NpcSubtype.Script;
        if (!area)
        {
            npcs.Add(nd);
            return;
        }
        npcs.Add(npcs.Count > numArea ? npcs[numArea] : nd); // npc[npc_num] = npc[npc_num_area]
        if (nd.Subtype == NpcSubtype.Warp)
        {
            npcs[numArea] = npcs[numWarp];
            npcs[numWarp] = nd;
            numWarp++;
            numArea++;
        }
        else
        {
            npcs[numArea] = nd;
            numArea++;
        }
    }

    /// <summary>npc_remove_map's removal from map_data.npc[] (src/map/npc.cpp:3419-3437).</summary>
    public static bool RemoveInOrder(List<Npc> npcs, ref int numWarp, ref int numArea, Npc nd)
    {
        var i = npcs.IndexOf(nd);
        if (i < 0) return false;
        var num = npcs.Count - 1; // mapdata->npc_num--
        if (i >= numArea)
            npcs[i] = npcs[num];
        else if (i >= numWarp)
        {
            numArea--;
            npcs[i] = npcs[numArea];
            npcs[numArea] = npcs[num];
        }
        else
        {
            numWarp--;
            numArea--;
            npcs[i] = npcs[numWarp];
            npcs[numWarp] = npcs[numArea];
            npcs[numArea] = npcs[num];
        }
        npcs.RemoveAt(num);
        return true;
    }


    // ---------------------------------------------------------------- npc_touch_area_allnpc

    /// <summary>map_getcell(CELL_CHKNPC): some trigger span covers the cell.</summary>
    public bool IsNpcCell(int x, int y)
    {
        foreach (var n in _npcs) if (n.InArea(x, y)) return true;
        return false;
    }

    /// <summary>unit_walktoxy_timer for BL_PC: true when a warp took the player away (the walk ends).</summary>
    internal bool NpcTouchAfterStep(Player p)
    {
        var st = NpcPlayerState.Of(p);
        if (st.OnTouchFirst.Count > 0) NpcTouchNext(p, leaveMap: false);
        if (IsNpcCell(p.X, p.Y)) return NpcTouchArea(p);
        st.AreaNpc.Clear();
        return false;
    }

    /// <summary>
    /// npc_touch_area_allnpc: runs the warps and OnTouch areas covering the player's cell.
    /// Also called when the player arrives on the map (clif_parse_LoadEndAck). True when warped.
    /// </summary>
    public bool NpcTouchArea(Player p)
    {
        Actor.CheckAccess();
        int x = p.X, y = p.Y;
        var st = NpcPlayerState.Of(p);
        // Remove NPCs that are no longer within the OnTouch area
        st.AreaNpc.RemoveWhere(id => FindNpc(id) is not { Subtype: NpcSubtype.Script } nd || !nd.InArea(x, y));

        foreach (var nd in _npcs.ToList())
        {
            if (!nd.HasArea) break; // npc_num_area: the area NPCs come first
            if (TouchNpc(p, x, y, nd) == 2) return true;
        }
        return false;
    }

    private const int ScCamouflage = 348;

    /// <summary>npc_touch_areanpc: 0 not touched, 1 touched, 2 warped.</summary>
    private int TouchNpc(Player p, int x, int y, Npc nd)
    {
        if (!nd.InArea(x, y)) return 0;
        if (nd.IsInvisible || nd.IsCloakedFor(p)) return 1; // a npc was found, but it is disabled
        if (nd.HiddenFor(p)) return 1; // npc_is_hidden_dynamicnpc (npc.cpp:1905-1907)
        switch (nd.Subtype)
        {
            case NpcSubtype.Warp:
                if (p.IsDead || (!nd.Spawn.TriggerOnHidden && (StatusChange.IsHiding(p) || p.Sc.Has(ScCamouflage))))
                    break; // hidden or dead chars cannot use warps
                if (World is null || nd.Spawn.WarpMap is null) break;
                StopWalking(p);
                _ = World.WarpAsync(p, nd.Spawn.WarpMap, nd.Spawn.WarpX, nd.Spawn.WarpY);
                return 2;
            case NpcSubtype.Script:
                // warp type sorted first, no need to check if they override any other OnTouch areas.
                if (OnTouchFirstEvent(p, nd) > 0 && OnTouchEvent(p, nd) > 0)
                {
                    // failed to run OnTouch event, so just click the npc
                    var st = NpcPlayerState.Of(p);
                    st.AreaNpc.Add(nd.Id);
                    if (World?.NpcScripts is { } scripts && !scripts.IsBusy(p.CharId)) scripts.Click(nd.Id, p.CharId);
                }
                break;
            default:
                return 0;
        }
        return 1;
    }

    /// <summary>npc_ontouch_event + npc_event(..., 1): OnTouch_ for the first player in the area.</summary>
    private int OnTouchFirstEvent(Player p, Npc nd)
    {
        if (p.IsDead) return 0; // Dead player don't trigger 'OnTouch_'
        if (nd.TouchingId != 0) return 0; // Attached a player already. Can't trigger on anyone else.
        var st = NpcPlayerState.Of(p);
        if (st.OnTouchFirst.Contains(nd.Id)) return 0;
        if (!nd.Spawn.HasOnTouchFirst) return 1; // event not found: return ontouch
        if (StatusChange.IsHiding(p)) return 0; // npc_event (npc.cpp:1807-1809): the area stays unassigned, and no click either
        RunOnTouchFirst(p, nd);
        return 0;
    }

    private void RunOnTouchFirst(Player p, Npc nd)
    {
        nd.TouchingId = p.Id;
        var st = NpcPlayerState.Of(p);
        if (!st.OnTouchFirst.Contains(nd.Id)) st.OnTouchFirst.Add(nd.Id);
        RunEvent(p, nd, "OnTouch_");
    }

    /// <summary>npc_ontouch2_event + npc_event(..., 2): OnTouch every time the player walks in.</summary>
    private int OnTouchEvent(Player p, Npc nd)
    {
        var st = NpcPlayerState.Of(p);
        if (st.AreaNpc.Contains(nd.Id)) return 0;
        if (!nd.Spawn.HasOnTouch) return 2; // event not found: return ontouch
        st.AreaNpc.Add(nd.Id);
        RunEvent(p, nd, "OnTouch");
        return 0;
    }

    /// <summary>npc_event(sd, "name::label", ontouch): the runtime runs it, or queues it while the player is in another script.</summary>
    private void RunEvent(Player p, Npc nd, string label)
    {
        if (World?.NpcScripts is not { } scripts) return;
        scripts.Event(nd.Id, p.CharId, label);
    }

    /// <summary>npc_touchnext_areanpc: the player left an OnTouch_ area; the next player inside gets it.</summary>
    private void NpcTouchNext(Player p, bool leaveMap)
    {
        var st = NpcPlayerState.Of(p);
        st.OnTouchFirst.RemoveAll(id =>
        {
            var nd = FindNpc(id);
            if (nd is null) return true;
            if (!leaveMap && p.Map == this && nd.InArea(p.X, p.Y)) return false;
            if (nd.TouchingId != 0 && nd.TouchingId == p.Id)
            {
                nd.TouchingId = 0;
                // map_forcountinarea(npc_touch_areanpc_sub, ..., 1, BL_PC, sd->id, name): the first other player inside
                foreach (var other in Players)
                {
                    if (other == p || other.IsDead || StatusChange.IsHiding(other) || !nd.InArea(other.X, other.Y)) continue;
                    RunOnTouchFirst(other, nd);
                    break;
                }
            }
            return true;
        });
    }

    /// <summary>npc_enable_target on this map's actor. target is the player of a per-player cloak, else null.</summary>
    internal void SetNpcView(Npc nd, GameApi.NpcView flag, Player? target)
    {
        Actor.CheckAccess();
        var warpLike = nd.Class == Npc.WarpClass || nd.Class == GuildFlagClass;
        if (target is not null && flag is GameApi.NpcView.CloakOff or GameApi.NpcView.CloakOn)
        {
            var option = nd.Option;
            var changed = flag == GameApi.NpcView.CloakOff ? option & ~UnitOption.OptionCloak : option | UnitOption.OptionCloak;
            var listed = nd.CloakListed(target);
            if (!listed && option != changed) nd.SetCloakListed(target, true);
            else if (listed && option == changed) nd.SetCloakListed(target, false);
            if (nd.Map != this) return;
            if (!nd.Visible || nd.IsInvisible) { } // nothing to show
            else if (!warpLike)
                target.Send(new Protocol.ZcStateChange { Aid = (uint)nd.Id, EffectState = changed }); // clif_changeoption_target
            else if ((changed & (UnitOption.OptionHide | UnitOption.OptionCloak)) != 0)
                target.Send(new Protocol.ZcNotifyVanish { Gid = (uint)nd.Id, Type = (byte)VanishType.OutOfSight });
            else target.Send(nd.AppearPacket(Now, true));
            // NPCVIEW_VISIBLE includes NPCVIEW_CLOAKOFF, so the per-player cloakoffnpc(self) touches too (npc.cpp:1097-1110);
            // npc_touch_areanpc checks the cloak per player. Since local batch 33.
            if (flag == GameApi.NpcView.CloakOff) TouchPlayersInArea(nd);
            return;
        }
        var wasInvisible = nd.IsInvisible;
        switch (flag)
        {
            case GameApi.NpcView.Enable:
                nd.IsInvisible = false;
                nd.Option &= ~UnitOption.OptionHide;
                break;
            case GameApi.NpcView.HideOff: nd.Option &= ~UnitOption.OptionHide; break;
            case GameApi.NpcView.HideOn: nd.Option |= UnitOption.OptionHide; break;
            case GameApi.NpcView.CloakOff: nd.Option &= ~UnitOption.OptionCloak; break;
            case GameApi.NpcView.CloakOn: nd.Option |= UnitOption.OptionCloak; break;
            default:
                nd.Option |= UnitOption.OptionHide;
                nd.IsInvisible = true;
                break;
        }
        // map_foreachinmap(npc_cloaked_sub, nd.m, BL_PC, nd.id) (npc.cpp:1097): the option changed, so the players on
        // the NPC's map drop it from their lists. A player on another map keeps the entry until a map change clears it.
        foreach (var pl in Players) nd.SetCloakListed(pl, false);
        if (nd.Map != this) return; // map not loaded: PlaceNpc honours the state
        var shown = _units.ContainsKey(nd.Id);
        if (!nd.Visible) { } // never shown (class -1), but its area counts: the squares and the way out of the dancers' exam
        else if (nd.IsInvisible)
        {
            if (shown) { Remove(nd, VanishType.OutOfSight, keepBlock: true); nd.Map = this; } // clif_clearunit_area(CLR_OUTSIGHT); it stays in its block
        }
        else if (!shown) Add(nd); // clif_spawn
        else if (!warpLike) SendArea(nd.X, nd.Y, new Protocol.ZcStateChange { Aid = (uint)nd.Id, EffectState = nd.Option }, nd); // clif_changeoption
        else if ((nd.Option & (UnitOption.OptionHide | UnitOption.OptionCloak)) != 0) SendArea(nd.X, nd.Y, new Protocol.ZcNotifyVanish { Gid = (uint)nd.Id, Type = (byte)VanishType.OutOfSight }, nd);
        else SendArea(nd.X, nd.Y, nd.AppearPacket(Now, true), nd);
        _ = wasInvisible;
        if (flag is GameApi.NpcView.Enable or GameApi.NpcView.HideOff or GameApi.NpcView.CloakOff) TouchPlayersInArea(nd);
    }

    /// <summary>npc_enable_target's NPCVIEW_VISIBLE step: npc_enable_sub -> npc_touch_areanpc for each player in the NPC's span.</summary>
    private void TouchPlayersInArea(Npc nd)
    {
        if (!nd.HasArea) return;
        // check if player standing on a OnTouchArea (npc_enable_sub -> npc_touch_areanpc)
        foreach (var p in Players.ToList())
            if (p.OnMap && nd.InArea(p.X, p.Y)) TouchNpc(p, p.X, p.Y, nd);
    }

    /// <summary>JT_GUILD_FLAG (src/map/npc.hpp).</summary>
    private const int GuildFlagClass = 722;

    /// <summary>
    /// unit_remove_map_ for a player (unit.cpp:3669-3678): npc_touchnext_areanpc(sd, true) hands OnTouch_ on, the shop id is
    /// cleared. sd->areanpc is kept: a player put back inside the same OnTouch area (a @warp or teleport onto a cell the
    /// area still covers) does not run OnTouch again, because clif_parse_LoadEndAck only prunes the areas the new cell
    /// left (npc_touch_area_allnpc) or clears them all off an NPC cell (clif.cpp:11148-11153, see <see cref="NpcTouchOnLoad"/>).
    /// </summary>
    // Ported from rathena src/map/unit.cpp:3669-3678 (commit 1c33058), GPL-3.0
    internal void NpcLeaveMap(Player p)
    {
        var st = NpcPlayerState.Of(p);
        if (st.OnTouchFirst.Count > 0) NpcTouchNext(p, leaveMap: true);
        st.ShopId = 0; // unit.cpp:3678: sd->npc_shopid = 0
    }

    /// <summary>clif_parse_LoadEndAck (clif.cpp:11148-11153): on an NPC cell npc_touch_area_allnpc, else sd->areanpc.clear().
    /// True when a warp took the player away.</summary>
    // Ported from rathena src/map/clif.cpp:11148-11153 (commit 1c33058), GPL-3.0
    public bool NpcTouchOnLoad(Player p)
    {
        Actor.CheckAccess();
        if (IsNpcCell(p.X, p.Y)) return NpcTouchArea(p);
        NpcPlayerState.Of(p).AreaNpc.Clear();
        return false;
    }
}

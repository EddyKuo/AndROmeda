// Dynamic NPCs: the duplicate_dynamic copies of an NPC that only one character sees and uses.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:5927-5974 npc_duplicate_npc_for_player (one copy per source NPC, MF_NODYNAMICNPC, a free cell
//    within feature.dynamicnpc_rangex / rangey of the player, feature.dynamicnpc_direction)
//  - src/map/npc.cpp:5890-5925 npc_dynamicnpc_removal_timer (feature.dynamicnpc_timeout after the last interaction;
//    kept while the owner talks to it or has its shop open)
//  - src/map/npc.cpp:3575-3586 npc_unload (the removal timer and the owner's npc_id_dynamic), 4591-4594 npc_parse_duplicate
//  - src/map/unit.cpp:3994-4010 unit_free (the owner logs out: owner_char_id = 0, then every dynamic NPC is unloaded)
//  - src/map/clif.cpp:25391-25400 clif_dynamicnpc_result (DYNAMICNPC_RESULT_DUPLICATE, clif.hpp:740-746)
//  - src/map/npc.cpp:2236-2238, 2322-2324, src/map/script.cpp:5003-5005, 10505-10507: last_interaction on a click, a
//    dialog step (npc_scriptcont), close and end (NpcInteracted)
//
// Who sees it: MapInstance.SendArea / HiddenFrom (clif.cpp:445-448, 5047-5050); who uses it: NpcClick, the OnTouch
// areas, npc_buysellsel (Npc.HiddenFor); monsters, npc_isnear and map_count_oncell skip it.
//
// Differences:
// - When the last interaction is less than the timeout ago, rathena adds the timer again at last_interaction +
//   (now - last_interaction), which is now: it fires on every timer pass until the timeout is reached. Here it is set
//   once at last_interaction + timeout. 推論: the NPC goes at the same moment either way.
// - A map change removes nothing, as in rathena: the NPC stays on the old map until its timer takes it away.
using System.Collections.Concurrent;
using RoServer.Core.Units;

namespace RoServer.Core.World;

public sealed partial class GameWorld
{
    /// <summary>DYNAMICNPC_RESULT_DUPLICATE (clif.hpp:744).</summary>
    public const int DynamicNpcResultDuplicate = 3;

    /// <summary>sd->npc_id_dynamic, by character id (it outlives the Player object only until the logout clears it).</summary>
    private readonly ConcurrentDictionary<int, List<int>> _dynamicNpcs = new();

    /// <summary>sd->npc_id_dynamic: the ids of the character's dynamic NPCs.</summary>
    public IReadOnlyList<int> DynamicNpcsOf(int charId)
    {
        if (!_dynamicNpcs.TryGetValue(charId, out var list)) return [];
        lock (list) return [.. list];
    }

    internal void AddDynamicNpc(int charId, int npcId)
    {
        var list = _dynamicNpcs.GetOrAdd(charId, _ => []);
        lock (list) list.Add(npcId);
    }

    /// <summary>npc_unload's dynamic NPC part: the removal timer stops and the owner's list forgets it.</summary>
    private void ForgetDynamicNpc(Npc nd)
    {
        nd.RemovalTimer?.Cancel();
        nd.RemovalTimer = null;
        if (nd.OwnerCharId != 0 && _dynamicNpcs.TryGetValue(nd.OwnerCharId, out var list))
            lock (list) list.Remove(nd.Id);
    }

    /// <summary>
    /// npc_duplicate_npc_for_player on the player's map actor: a copy of nd next to sd that only sd sees, or null
    /// (a copy of the same source already exists: ZC_DYNAMICNPC_CREATE_RESULT DUPLICATE; MF_NODYNAMICNPC: nothing is
    /// sent; no free cell).
    /// </summary>
    public Npc? DuplicateNpcForPlayer(Npc nd, Player sd)
    {
        if (sd.Map is not { } map) return null;
        map.Actor.CheckAccess();
        // A duplicate of a duplicate is still a duplicate of the same NPC
        var srcId = nd.Spawn.SourceExName ?? nd.ExName;
        foreach (var id in DynamicNpcsOf(sd.CharId))
        {
            // Check if the source NPC id of currently active duplicates already exists.
            if (Npcs.Get(id) is { } srcNd && srcNd.Spawn.SourceExName == srcId)
            {
                sd.Send(new Protocol.ZcDynamicnpcCreateResult { Result = DynamicNpcResultDuplicate }); // clif_dynamicnpc_result
                return null;
            }
        }
        if (MapFlags.On(map.Name, MapFlags.NoDynamicNpc)) return null; // It has been confirmed that there is no reply to the client
        var bc = map.Data?.Battle ?? Data.Battle;
        int x = sd.X, y = sd.Y;
        if (!Spawner.SearchFreeCell(map, ref x, ref y, bc.Get("feature.dynamicnpc_rangex", 2), bc.Get("feature.dynamicnpc_rangey", 2), 0, 50, bc))
        {
            Console.Error.WriteLine($"npc_duplicate_npc_for_player: Unable to find a free cell to duplicate NPC \"{nd.ExName}\" for player \"{sd.Character.Name}\"(AID: {sd.AccountId}, CID: {sd.CharId})");
            return null;
        }
        // Let the NPC look to the player, or use the original NPC's direction (the cell is never the player's own:
        // map_search_freecell skips the center)
        var dir = bc.Get("feature.dynamicnpc_direction", 0) != 0 ? Skills.SkillUnits.CalcDirXy(x, y, sd.X, sd.Y, (int)nd.Dir) : (int)nd.Dir;
        var spec = new GameApi.NpcDuplicateSpec(nd.ExName, map.Name, x, y, System.Text.Encoding.Latin1.GetString(nd.Name), nd.Class, dir,
            nd.Spawn.TouchXs, nd.Spawn.TouchYs); // nd.u.scr.xs / ys
        var dnd = ScriptUnits.DuplicateNpc(this, nd, spec, Instances.MapId(map.Name), sd);
        if (dnd is null) return null;
        dnd.LastInteraction = map.Now;
        ArmRemoval(map, dnd, dnd.LastInteraction + Timeout(bc));
        return dnd;
    }

    private static int Timeout(Data.BattleConfig bc) => bc.Get("feature.dynamicnpc_timeout", 60000);

    private void ArmRemoval(MapInstance map, Npc nd, long due) =>
        nd.RemovalTimer = map.Actor.AddTimer(due, _ => RemovalTimer(map, nd));

    /// <summary>npc_dynamicnpc_removal_timer, on the NPC's map actor.</summary>
    private void RemovalTimer(MapInstance map, Npc nd)
    {
        nd.RemovalTimer = null;
        if (Npcs.Get(nd.Id) != nd) return; // map_id2nd: gone already
        var now = map.Now;
        var timeout = Timeout(map.Data?.Battle ?? Data.Battle);
        if (OnlineByChar(nd.OwnerCharId) is { } sd)
        {
            // Still talking to the NPC: retry later
            if ((NpcScripts?.TalkingTo(sd.CharId) ?? 0) == nd.Id || NpcPlayerState.Of(sd).ShopId == nd.Id)
            {
                nd.LastInteraction = now;
                ArmRemoval(map, nd, now + timeout);
                return;
            }
            // Last interaction is not long enough in the past
            if (now - nd.LastInteraction < timeout)
            {
                ArmRemoval(map, nd, nd.LastInteraction + timeout);
                return;
            }
        }
        // Delete the NPC, update NPC event database
        UnloadNpc(nd);
        NpcScripts?.Unloaded(nd.Id);
    }

    /// <summary>
    /// nd-&gt;dynamicnpc.last_interaction = gettick() for a dynamic NPC: npc_scriptcont, close and end call it through the
    /// script runtime (Host/NpcSetup.cs).
    /// </summary>
    public void NpcInteracted(int npcId)
    {
        if (Npcs.Get(npcId) is { OwnerCharId: not 0 } nd) nd.LastInteraction = Clock.NowMs;
    }

    /// <summary>
    /// unit_free for a character that logs out: each of its dynamic NPCs loses the owner first (so npc_unload does not
    /// loop back to the list) and is unloaded; the list is cleared.
    /// </summary>
    public void DynamicNpcsLogout(Player sd)
    {
        if (!_dynamicNpcs.TryRemove(sd.CharId, out var list)) return;
        int[] ids;
        lock (list) ids = [.. list];
        foreach (var id in ids)
        {
            if (Npcs.Get(id) is not { } nd) continue;
            nd.OwnerCharId = 0; // Erase the owner first to prevent loops from npc_unload
            UnloadNpc(nd); // Delete the NPC
            NpcScripts?.Unloaded(id);
        }
    }
}

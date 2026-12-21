// Dynamic mobs: the monsters of a map's spawn lines exist only while players are on it. Ported from rathena
// (commit 1c33058), GPL-3.0:
//  - map_addmobtolist, map_spawnmobs, map_removemobs_sub, map_removemobs_timer, map_removemobs (src/map/map.cpp:2990-3096)
//  - the users count: clif_parse_LoadEndAck (src/map/clif.cpp:10804-10805), unit_remove_map (src/map/unit.cpp:3716-3717)
//  - npc_unloadfile's dynamic mobs cleaning (src/map/npc.cpp:6221-6240)
//  - defaults: dynamic_mobs yes, mob_remove_damaged yes, mob_remove_delay 300000 ms (conf/battle/monster.conf:252-260;
//    battle_data dynamic_mobs 1, mob_remove_damaged 1, mob_remove_delay 60000 when the conf leaves them out, battle.cpp:8582-8583, 8621)
// The lines are put on the list by Spawner.AddLines (npc_parse_mob, npc.cpp:5390-5406). The users count is ro_server's
// map.Add / map.Remove of a player: rathena counts at clif_parse_LoadEndAck, just before map_addblock(sd), and at
// unit_remove_map; ro_server adds a player only from its LoadEnd job (and the autotrade login), so they are the same points.
using RoServer.Core.Data;
using RoServer.Core.Units;

namespace RoServer.Core.World;

public sealed partial class MapInstance
{
    /// <summary>MAX_MOB_LIST_PER_MAP (map.hpp:72).</summary>
    public const int MaxMobListPerMap = 128;

    /// <summary>mapdata->users: the players on this map (map actor only).</summary>
    public int Users { get; private set; }

    /// <summary>mapdata->moblist: the dynamic spawn lines of this map, in npc_parse_mob's order.</summary>
    internal List<SpawnData> MobList { get; } = [];

    /// <summary>mapdata->mob_delete_timer: map_removemobs_timer while it is pending.</summary>
    internal TimerHandle? MobDeleteTimer { get; private set; }

    /// <summary>The unit id source of this map's spawn lines (set by Spawner.StartMap).</summary>
    internal Func<int>? MobNewId { get; set; }

    /// <summary>battle_config.dynamic_mobs.</summary>
    internal static bool DynamicMobsOn(GameData? data) => data is not null && data.Battle.Get("dynamic_mobs", 1) != 0;

    /// <summary>map_addmobtolist: false when the list is full (the line is then spawned at once and stays).</summary>
    internal bool AddMobToList(SpawnData spawn)
    {
        if (MobList.Count >= MaxMobListPerMap) return false;
        MobList.Add(spawn);
        return true;
    }

    /// <summary>clif_parse_LoadEndAck: mapdata->users++, and the first player spawns the monsters (clif.cpp:10804-10805).</summary>
    private void PlayerEntered()
    {
        if (Users++ == 0 && DynamicMobsOn(Data)) SpawnMobs();
    }

    /// <summary>unit_remove_map: --mapdata->users, and the last player schedules the removal (unit.cpp:3716-3717).</summary>
    private void PlayerLeft()
    {
        if (--Users == 0 && DynamicMobsOn(Data)) RemoveMobs();
    }

    /// <summary>
    /// map_spawnmobs (map.cpp:3004-3026): a pending removal is only called off (the monsters are still here); otherwise
    /// npc_parse_mob2 for every line of the moblist, which makes the monsters the line is missing.
    /// </summary>
    internal void SpawnMobs()
    {
        Actor.CheckAccess();
        if (MobDeleteTimer is { } pending)
        {
            pending.Cancel(); // mobs have not been removed yet
            MobDeleteTimer = null;
            return;
        }
        var newId = MobNewId ?? (World is { } w ? w.NewUnitId : null);
        if (Data is not { } data || newId is null) return;
        foreach (var spawn in MobList.ToList())
        {
            if (data.Mobs.Get(spawn.MobId) is not { } mob) continue;
            var active = 0;
            foreach (var md in LineMobList) if (ReferenceEquals(md.Spawn, spawn)) active++;
            Spawner.SpawnLine(this, data, spawn, mob, active, newId, dynamicLine: true);
        }
    }

    /// <summary>map_removemobs (map.cpp:3084-3096): map_removemobs_timer after mob_remove_delay; not on instance maps.</summary>
    internal void RemoveMobs()
    {
        Actor.CheckAccess();
        if (MobDeleteTimer is not null) return; // mobs are already scheduled for removal
        if (InstanceId > 0) return; // don't remove mobs on instance maps
        var delay = Data?.Battle.Get("mob_remove_delay", 60000) ?? 60000;
        TimerHandle? handle = null;
        handle = Actor.AddTimer(Now + delay, _ => RemoveMobsTimer(handle!));
        MobDeleteTimer = handle;
    }

    /// <summary>map_removemobs_timer (map.cpp:3055-3082): if the map is still empty, map_removemobs_sub on every monster.</summary>
    private void RemoveMobsTimer(TimerHandle tid)
    {
        if (MobDeleteTimer != tid) return; // incorrect timer call
        MobDeleteTimer = null;
        if (Users > 0) return; // map not empty
        foreach (var u in CollectMap(others: false, mobs: true)) // map_foreachinmap(..., BL_MOB)
            if (u is Mob md && u.Map == this) RemoveMobSub(md);
    }

    /// <summary>map_removemobs_sub (map.cpp:3028-3053): unit_free(md, CLR_OUTSIGHT) unless the monster has to stay.</summary>
    private bool RemoveMobSub(Mob md)
    {
        if (md.Spawn is null && md.MasterId == 0) return false; // doesn't respawn and is not a slave
        if (md.Spawn is not null && !md.DynamicLine) return false; // respawn data is not in cache
        if (md.SpawnPending) return false; // hasn't spawned yet
        if (Data?.Battle.Get("mob_remove_damaged", 1) == 0 && md.Hp < md.MaxHp) return false; // damaged
        if ((md.Mode & MobMode.Mvp) != 0) return false; // BOSSTYPE_MVP
        FreeMob(md);
        return true;
    }

    /// <summary>
    /// unit_free(md, CLR_OUTSIGHT) for a monster removed from an empty map (unit.cpp:4069-4136): its line forgets it
    /// (spawn->active--), so map_spawnmobs makes a new one; its timers, skill units and statuses go.
    /// </summary>
    private void FreeMob(Mob md)
    {
        Battle.Combat.StopAttack(this, md);
        md.DeleteTimer?.Cancel(); // md->deletetimer
        md.DeleteTimer = null;
        Skills.SkillUnits.ClearOwner(this, md.Id); // skill_clear_unitgroup
        Status.StatusChange.ClearOnQuit(this, md); // status_change_clear(bl, 1)
        Remove(md, VanishType.OutOfSight);
        MvpTomb.Destroy(md); // unit_free (unit.cpp:4130-4131)
        if (md.Spawn is null) return;
        md.LineFreed = true;
        if (md.SpawnMap is not { } home || home == this) LineMobList.Remove(md);
        else home.Actor.Post(() => home.LineMobList.Remove(md)); // a monster of another map's line that warped here (Units/MobWarp.cs)
    }

    /// <summary>
    /// npc_unloadfile's dynamic mobs cleaning (npc.cpp:6221-6240): the file's lines leave the moblist, and a pending
    /// removal is dropped with them.
    /// </summary>
    internal void RemoveFileFromMobList(string file)
    {
        Actor.CheckAccess();
        if (!DynamicMobsOn(Data)) return;
        if (MobList.RemoveAll(s => string.Equals(s.File, file, StringComparison.Ordinal)) == 0) return;
        MobDeleteTimer?.Cancel();
        MobDeleteTimer = null;
    }
}

// Monster spawning. Ported from rathena (commit 1c33058), GPL-3.0:
//  - mob_parse_dataset (src/map/mob.cpp:439-462) and mob_spawn_dataset (mob.cpp:465-498)
//  - mob_setdelayspawn and mob_delayspawn (mob.cpp:1043-1098)
//  - mob_spawn (mob.cpp:1117-1210)
//  - map_search_freecell (src/map/map.cpp:1798-1868)
// Maps are created on first use (GameWorld.Map). With dynamic_mobs (the default) a map's spawn lines go into its
// moblist and their monsters exist only while players are on it (World/MapInstance.DynamicMobs.cs); the lines that do
// not fit the list, or every line with dynamic_mobs off, are spawned when the map starts and stay.
// @reloadnpcfile frees a file's line monsters and spawns its new lines (ReloadFile, npc.cpp npc_remove_mob_spawns).
// Left out: mob_count_rate is applied by NpcFiles; spawn events (npc_event names), boss "fixed cell"
// skipping keeps rathena's condition; no_spawn_on_player above 99, guardians, clones,
// and the mob-option (cart/falcon) view data. MSC_SPAWN skills: Units/MobSkills.cs; MvP tombs: Units/MvpTomb.cs.
using RoServer.Core.Data;
using RoServer.Core.Units;

namespace RoServer.Core.World;

public static class Spawner
{
    /// <summary>
    /// npc_parse_mob for every spawn line of this map, then its AI timers. Runs on the map's actor. With dynamic_mobs a
    /// line goes into the map's moblist and is spawned only when players are on the map (npc.cpp:5390-5406).
    /// </summary>
    public static void StartMap(MapInstance map, GameData data, Func<int> newId)
    {
        map.MobNewId = newId;
        AddLines(map, data, data.Spawns, newId);
        MobAi.Start(map);
    }

    // Ported from rathena src/map/npc.cpp:5390-5406 (commit 1c33058), GPL-3.0
    /// <summary>
    /// The end of npc_parse_mob for the lines of this map: with dynamic_mobs a line that fits the moblist is kept there
    /// (state.dynamic) and spawned now only when the map has players; any other line is spawned now and stays.
    /// </summary>
    internal static void AddLines(MapInstance map, GameData data, IEnumerable<SpawnData> spawns, Func<int> newId)
    {
        map.Actor.CheckAccess();
        var dynamic = MapInstance.DynamicMobsOn(data);
        foreach (var spawn in spawns)
        {
            if (!spawn.Map.Equals(map.Name, StringComparison.OrdinalIgnoreCase)) continue;
            if (data.Mobs.Get(spawn.MobId) is not { } mob) continue;
            if (map.MobList.Contains(spawn) || map.LineMobs.Any(m => ReferenceEquals(m.Spawn, spawn))) continue;
            if (dynamic && map.AddMobToList(spawn))
            {
                if (map.Users > 0) SpawnLine(map, data, spawn, mob, 0, newId, dynamicLine: true);
            }
            else SpawnLine(map, data, spawn, mob, 0, newId, dynamicLine: false);
        }
    }

    /// <summary>npc_parse_mob + mob_spawn for every spawn line of this map.</summary>
    public static void SpawnAll(MapInstance map, GameData data, Func<int> newId) => SpawnLines(map, data, data.Spawns, newId);

    /// <summary>
    /// npc_parse_mob2 (npc.cpp:5190-5214) for the lines of this map: Amount monsters each, kept in map.LineMobs so
    /// @reloadnpcfile can find them again, alive or waiting to respawn. A line that already has its monsters here is
    /// skipped (a map that started while @reloadnpcfile was swapping the list).
    /// </summary>
    private static void SpawnLines(MapInstance map, GameData data, IEnumerable<SpawnData> spawns, Func<int> newId)
    {
        map.Actor.CheckAccess();
        var hpBars = data.Battle.Get("monster_hp_bars_info", 1) != 0;
        foreach (var spawn in spawns)
        {
            if (!spawn.Map.Equals(map.Name, StringComparison.OrdinalIgnoreCase)) continue;
            if (data.Mobs.Get(spawn.MobId) is not { } mob) continue;
            if (map.LineMobs.Any(m => ReferenceEquals(m.Spawn, spawn))) continue;
            SpawnLine(map, data, spawn, mob, 0, newId, dynamicLine: false, hpBars);
        }
    }

    // Ported from rathena src/map/npc.cpp:5197-5215 (commit 1c33058), GPL-3.0
    /// <summary>
    /// npc_parse_mob2: the monsters of one line from <paramref name="active"/> (spawn->active, the ones that still exist,
    /// alive or waiting to respawn) up to its amount. Returns how many were made.
    /// </summary>
    internal static int SpawnLine(MapInstance map, GameData data, SpawnData spawn, MobData mob, int active, Func<int> newId,
        bool dynamicLine, bool? hpBars = null)
    {
        var bars = hpBars ?? data.Battle.Get("monster_hp_bars_info", 1) != 0;
        var name = ParseName(spawn.Name, mob);
        var made = 0;
        for (var i = active; i < spawn.Amount; i++)
        {
            var md = new Mob(newId(), mob, spawn, name, spawn.Level)
            {
                HpBars = bars, SpawnMap = map, DynamicLine = dynamicLine,
                NpcEvent = spawn.Event.Length >= 4 ? spawn.Event : "", // mob_spawn_dataset (mob.cpp:484-485)
            };
            map.LineMobList.Add(md);
            Spawn(map, md);
            made++;
        }
        return made;
    }

    // Ported from rathena src/map/npc.cpp:6170-6172 and 6181-6216 (npc_unloadfile's npc_remove_mob_spawns) and
    // 5379-5405 (npc_parse_mob storing the file path and spawning the line) (commit 1c33058), GPL-3.0
    /// <summary>
    /// The monster part of @reloadnpcfile: every monster of a spawn line from <paramref name="file"/> is freed
    /// (unit_free(bl, CLR_OUTSIGHT), also the ones waiting to respawn; spawn_data.filepath is compared with strcmp), then the
    /// file's new lines replace the old ones in GameData.Spawns and go to the maps already in use: with dynamic_mobs they are
    /// spawned at once only where players are (npc.cpp:5391-5400), and the other maps get them when they start. Returns the old lines of the
    /// file, the monsters freed and the monsters spawned; rAthena reports "File unloaded." when the first two are not both 0
    /// (npc.cpp:6250-6253; with dynamic_mobs every line counts).
    /// Call from outside the map actors or from the NPC event actor: it waits for each loaded map.
    /// </summary>
    public static (int OldLines, int Removed, int Spawned) ReloadFile(GameWorld world, string file, IReadOnlyList<SpawnData> lines)
    {
        var data = world.Data;
        var all = data.Spawns;
        var keep = all.Where(s => !string.Equals(s.File, file, StringComparison.Ordinal)).ToList();
        var oldLines = all.Count - keep.Count;
        data.ReplaceSpawns([.. keep, .. lines]);
        int removed = 0, spawned = 0;
        foreach (var map in world.LoadedMaps.ToList())
        {
            var (r, n) = map.Actor.Ask(() =>
            {
                var gone = map.LineMobs.Where(m => m.Spawn is { } sp && string.Equals(sp.File, file, StringComparison.Ordinal)).ToList();
                foreach (var md in gone)
                {
                    map.LineMobList.Remove(md);
                    md.SpawnTimer?.Cancel();
                    md.SpawnTimer = null;
                    md.LineFreed = true; // a warp in progress drops it on arrival; a death elsewhere does not respawn it
                    MvpTomb.Destroy(md); // unit_free (unit.cpp:4130-4131)
                    if (md.Map == map)
                    {
                        Battle.Combat.StopAttack(map, md);
                        map.Remove(md, VanishType.OutOfSight);
                    }
                    else if (md.Map is { } away)
                    {
                        // warped to another map (Units/MobWarp.cs): unit_free there, on that map's actor
                        away.Actor.Post(() =>
                        {
                            if (md.Map != away) return;
                            Battle.Combat.StopAttack(away, md);
                            away.Remove(md, VanishType.OutOfSight);
                        });
                    }
                }
                map.RemoveFileFromMobList(file); // dynamic mobs cleaning (npc.cpp:6221-6240)
                var before = map.LineMobs.Count;
                if (world.SpawnMobs) AddLines(map, data, lines, world.NewUnitId);
                return (gone.Count, map.LineMobs.Count - before);
            }).Result;
            removed += r;
            spawned += n;
        }
        return (oldLines, removed, spawned);
    }

    // Ported from rathena src/map/mob.cpp:439-462 (commit 1c33058), GPL-3.0
    /// <summary>mob_parse_dataset: "--en--" and "--ja--" take the database names.</summary>
    public static string ParseName(string name, MobData mob) => name switch
    {
        "--en--" => mob.Name,
        "--ja--" => mob.JapaneseName,
        _ => name,
    };

    // Ported from rathena src/map/mob.cpp:1064-1098 (commit 1c33058), GPL-3.0
    /// <summary>mob_setdelayspawn: respawn after delay1 + rnd()%delay2, scaled by the spawn delay rates, at least 1 s.</summary>
    public static void SetDelaySpawn(MapInstance map, Mob md)
    {
        if (md.SpawnMap is { } home && home != map)
        {
            // mob_spawn puts the monster back on md->spawn->m (mob.cpp:1127): a monster that died after a warp to another
            // map respawns on its own map. The timer belongs to that map's actor; the post goes through this map's queue
            // first so the job that killed it is done with it (Units/MobWarp.cs).
            map.Actor.Post(() => home.Actor.Post(() =>
            {
                if (!md.LineFreed && md.Map is null && md.SpawnTimer is null) SetDelaySpawn(home, md);
            }));
            return;
        }
        var spawnTime = DelaySpawnTime(map, md);
        md.SpawnTimer?.Cancel();
        md.SpawnTimer = map.Actor.AddTimer(map.Now + spawnTime, _ =>
        {
            md.SpawnTimer = null;
            Spawn(map, md);
        });
    }

    /// <summary>The delay mob_setdelayspawn would use (rolls the variance).</summary>
    public static long DelaySpawnTime(MapInstance map, Mob md)
    {
        var spawn = md.Spawn ?? throw new InvalidOperationException("one-time monsters do not respawn");
        var bc = Battle.Combat.Conf(map);
        uint spawnTime = (uint)spawn.Delay1;
        if (spawn.Delay2 > 0) spawnTime += (uint)map.Random.Next(spawn.Delay2);
        var mode = md.Data.Mode;
        int rate;
        if ((mode & MobMode.StatusImmune) != 0) rate = bc.Get("boss_spawn_delay", 100);
        else if ((mode & (MobMode.IgnoreMelee | MobMode.IgnoreMagic | MobMode.IgnoreRanged | MobMode.IgnoreMisc)) != 0) rate = bc.Get("plant_spawn_delay", 100);
        else rate = bc.Get("mob_spawn_delay", 100);
        if (rate != 100) spawnTime = spawnTime / 100 * (uint)rate; // divide first to prevent overflows
        return Math.Max(1000u, spawnTime);
    }

    // Ported from rathena src/map/mob.cpp:1117-1210 (commit 1c33058), GPL-3.0
    /// <summary>mob_spawn: 0 spawned, 1 delayed (no free cell yet), 2 error.</summary>
    public static int Spawn(MapInstance map, Mob md)
    {
        map.Actor.CheckAccess();
        var tick = map.Now;
        md.NextThinkTime = tick;
        if (md.Map is not null) map.Remove(md, VanishType.Retired); // unit_remove_map(md, CLR_RESPAWN)
        var bc = Battle.Combat.Conf(map);
        var noSpawnOnPlayer = bc.Get("no_spawn_on_player", 0);
        if (md.Spawn is { } spawn)
        {
            int x = md.CenterX, y = md.CenterY;
            // Search can be skipped for boss monster spawns if the spawn location is fixed; the center
            // cell has a 1/(xs*ys) chance to be picked if free.
            if ((!spawn.Boss || (x == 0 && y == 0) || spawn.Xs != 1 || spawn.Ys != 1)
                && (spawn.Xs + spawn.Ys < 1 || !RndChance(map.Random, 1, spawn.Xs * spawn.Ys) || !map.Cells.Walkable(x, y)))
            {
                // Try 8 times in the spawn area, then anywhere on the map (50 tries)
                if (!SearchFreeCell(map, ref x, ref y, spawn.Xs - 1, spawn.Ys - 1, noSpawnOnPlayer != 0 ? 4 : 0, 8, bc))
                {
                    if (!map.Cells.Walkable(x, y) && !SearchFreeCell(map, ref x, ref y, -1, -1, noSpawnOnPlayer != 0 ? 4 : 0, 50, bc))
                    {
                        RetryLater(map, md, tick + bc.Get("mob_respawn_time", 1000));
                        return 1;
                    }
                }
            }
            if (noSpawnOnPlayer > 99 && map.Players.Any(p => MapInstance.InArea(p.X, p.Y, x, y)))
            {
                RetryLater(map, md, tick + bc.Get("mob_respawn_time", 1000));
                return 1;
            }
            md.X = x;
            md.Y = y;
        }
        if (!map.Cells.InBounds(md.X, md.Y)) return 2;
        // mob.cpp:1126-1132: a monster that changed class (mob_class_change) comes back as its spawn line's monster
        if (md.Spawn is { } back && md.Data.Id != back.MobId && map.Data?.Mobs.Get(back.MobId) is { } orig)
        {
            md.Data = orig;
            md.FreeOwnView(); // status_set_viewdata(md, md->mob_id)
            md.Name = ParseName(back.Name, orig);
        }

        md.CalcFirst(bc); // status_calc_mob(md, SCO_FIRST)
        md.IsDead = false;
        md.AttackedId = md.NormAttackedId = md.TargetId = 0;
        md.MoveFailCount = 0;
        md.AttackContinue = false;
        md.TargetTo = 0;
        md.Dir = 0;
        md.SpawnTimer?.Cancel();
        md.SpawnTimer = null;
        md.SetState(MobSkillState.Idle);
        md.NextWalkTime = tick + map.Random.Next(1000) + MobAi.MinRandomWalkTime;
        md.LastLinkTime = 0;
        md.LastPcNearTime = 0;
        md.LastCanMove = tick;
        md.LastSkillCheck = tick; // mob.cpp:1194 (review M3)
        md.Spotted.Clear();
        md.DamageLog.Clear();
        md.AttackedCount = 0;
        MobSkills.ResetOnSpawn(md); // trickcasting, skilldelay, lootitems (mob.cpp:1194-1205)
        if (md.Data.Option != 0) md.Sc.Option = md.Data.Option; // carts, falcons and pecos of clones and mob_avail (mob.cpp:1209-1211)
        MvpTomb.Destroy(md); // MvP tomb [GreenBox] (mob.cpp:1213-1215)
        map.Add(md, spawned: true); // map_addblock + clif_spawn
        MobSkills.Use(map, md, tick, (int)MobSkillCond.Spawn); // mob.cpp:1222
        return 0;
    }

    private static void RetryLater(MapInstance map, Mob md, long due)
    {
        md.SpawnTimer?.Cancel();
        md.SpawnTimer = map.Actor.AddTimer(due, _ =>
        {
            md.SpawnTimer = null;
            Spawn(map, md);
        });
    }

    /// <summary>rnd_chance(a, b): a in b.</summary>
    private static bool RndChance(IRandom rnd, int a, int b) => b > 0 && rnd.Next(b) < a;

    /// <summary>rnd_value(min, max) = min + rnd() % (max - min + 1).</summary>
    private static int RndValue(IRandom rnd, int min, int max) => max < min ? min : min + rnd.Next(max - min + 1);

    // Ported from rathena src/map/map.cpp:1798-1868 (commit 1c33058), GPL-3.0
    /// <summary>
    /// map_search_freecell around (x,y) (flag&amp;1 style: the given cell is the center). rx/ry &lt; 0 search the
    /// whole map minus map_edge_size. flag&amp;4 avoids cells with players around (no_spawn_on_player).
    /// On failure x,y stay the center.
    /// </summary>
    public static bool SearchFreeCell(MapInstance map, ref int x, ref int y, int rx, int ry, int flag, int tries, BattleConfig bc) =>
        SearchFreeCell(map, map.Random, ref x, ref y, rx, ry, flag, tries, bc);

    /// <summary>
    /// map_search_freecell on <paramref name="map"/> with the caller's random source: a monster on another actor searching
    /// around its master's cell (mob.cpp:1569) reads only the cells of the master's map (flag 4 is not allowed there).
    /// </summary>
    public static bool SearchFreeCell(MapInstance map, IRandom random, ref int x, ref int y, int rx, int ry, int flag, int tries, BattleConfig bc)
    {
        int bx = x, by = y;
        if (rx == 0 && ry == 0) return map.Cells.Walkable(x, y);
        var cells = map.Cells;
        var edge = bc.Get("map_edge_size", 15);
        var edgeValid = Math.Min(edge, 5);
        var spawnTries = 0;
        while (tries-- > 0)
        {
            x = rx >= 0 ? RndValue(random, bx - rx, bx + rx) : RndValue(random, edge, cells.Width - edge - 1);
            y = ry >= 0 ? RndValue(random, by - ry, by + ry) : RndValue(random, edge, cells.Height - edge - 1);
            if (x == bx && y == by) continue; // avoid picking the same target tile
            // Cells within 4-5 cells of the map edge are invalid officially (NE 4, SW 5)
            if (x < edgeValid || x > cells.Width - edgeValid || y < edgeValid || y > cells.Height - edgeValid) continue;
            if (!cells.Walkable(x, y)) continue; // CELL_CHKREACH
            if ((flag & 4) != 0)
            {
                if (spawnTries >= 100) { x = bx; y = by; return false; }
                int cx = x, cy = y;
                if (spawnTries++ < bc.Get("no_spawn_on_player", 0) && map.Players.Any(p => MapInstance.InArea(p.X, p.Y, cx, cy)))
                {
                    tries++; // this failure does not count as an official try
                    continue;
                }
            }
            return true;
        }
        x = bx;
        y = by;
        return false;
    }
}

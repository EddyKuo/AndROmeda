// One mapflag line of an NPC file (npc_parse_mapflag, src/map/npc.cpp:5240-5330): what the line sets, once NpcSetup
// (RoServer.Bootstrap) found its MF_ constant. Moved out of NpcSetup.ApplyMapflags unchanged (code review §5 Wave 4).
// Ported from rathena (commit 1c33058), GPL-3.0.
using RoServer.Core.Battle;
using RoServer.GameApi;

namespace RoServer.Core.World;

public static class NpcMapflag
{
    /// <summary>
    /// "map&lt;TAB&gt;mapflag&lt;TAB&gt;name{&lt;TAB&gt;value}": the value is stored (World.SetMapFlag); "off" removes it.
    /// nosave's map and skill_damage's rates have their own formats; the other value formats are left out. w4: the value
    /// column, trimmed; file and line only go into the warnings.
    /// </summary>
    public static void Apply(GameWorld world, IGameApi api, string map, long mf, string w4, string file, int line, Action<string> log)
    {
        var ctx = new CallContext(Caller.System);
        var on = !w4.Equals("off", StringComparison.OrdinalIgnoreCase);
        if (mf == Pvp.MfPvpNightmareDrop) // npc.cpp:5466-5491: "<item id|random>,<inventory|equip|all>,<per>" adds to the drop list
        {
            if (Pvp.AddNightmareDrop(world.MapFlags, world.Data.Items, map, w4, on) is { } warn) log($"{warn} (file '{file}', line '{line}')");
            return;
        }
        if (mf == MapFlags.SkillDamage) // npc.cpp:5550-5592: "<skill|all>,<caster>,<rates>" (Battle/SkillDamageAdjust.cs)
        {
            if (SkillDamageAdjust.ParseMapflag(world.MapFlags, world.Data.Skills, map, w4, on) is { } err)
            {
                log($"{err} (file '{file}', line '{line}').");
                return;
            }
            if (!on || w4.Split(',').Length >= 3) api.World.SetMapFlag(ctx, map, (int)mf, on ? 1 : 0);
            return;
        }
        if (mf == MapFlags.NoSave) // npc.cpp:5446-5464: "SavePoint", or "map,x,y" for mapdata->save
        {
            var key = GameWorld.MapName(map).ToLowerInvariant();
            world.MapFlags.NoSavePoints.TryRemove(key, out _);
            var parts = w4.Split(',');
            if (on && !w4.Equals("SavePoint", StringComparison.OrdinalIgnoreCase) && parts.Length == 3
                && short.TryParse(parts[1].Trim(), out var sx) && short.TryParse(parts[2].Trim(), out var sy))
            {
                if (!world.Data.Maps.ContainsKey(GameWorld.MapName(parts[0].Trim())))
                    log($"npc_parse_mapflag: Specified save point map '{parts[0].Trim()}' for mapflag 'nosave' not found (file '{file}', line '{line}'), using 'SavePoint'.");
                else world.MapFlags.NoSavePoints[key] = (parts[0].Trim(), sx, sy);
            }
        }
        var value = on ? (int.TryParse(w4, out var v) && v != 0 ? v : 1) : 0;
        // npc.cpp:5505-5515 + map.cpp:4891-4897: nocommand without a level (or with one of 0 or less) blocks everyone
        if (mf == MapFlags.NoCommand && on) value = int.TryParse(w4, out v) && v > 0 ? v : MapFlags.NoCommandAll;
        // npc.cpp:5540-5548 + map.cpp:4916-4922: specialpopup keeps the number as written, 0 when there is none
        if (mf == MapFlags.SpecialPopup && on) value = int.TryParse(w4, out v) ? v : 0;
        api.World.SetMapFlag(ctx, map, (int)mf, value);
    }
}

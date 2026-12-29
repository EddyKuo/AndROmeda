// Ported from rathena src/map/script.cpp:11238-11323 (BUILDIN_FUNC(monster)) (commit 1c33058), GPL-3.0.
// mob_once_spawn is Game API Monster.Spawn; the event label is stored on the monster (md->npc_event) and runs
// when it dies (Combat.MobDead -> Monster.Died -> NpcRuntime). The size becomes md->special_state.size (Units/Mob.cs
// SpecialSize). A negative class is a random monster of a group (MOBG_*). Left out: ai is passed but the monster ignores
// it yet (AI_*); md->next_walktime.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>monster "&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;,"&lt;name to show&gt;",&lt;mob id&gt;,&lt;amount&gt;{,"&lt;event label&gt;",&lt;size&gt;,&lt;ai&gt;};</summary>
public sealed class Monster : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["monster"];

    /// <summary>SZ_BIG, AI_MAX (src/map/mob.hpp).</summary>
    internal const int SzBig = 2, AiMax = 11;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapn = st.GetLatin1(2);
        var x = st.GetNum(3);
        var y = st.GetNum(4);
        var str = st.GetStr(5);
        if (MobArg(st, h, 6, "monster", out var cls) is not { } mob) return false;
        var amount = st.GetNum(7);
        var ev = "";
        var size = 0;
        var ai = 0;
        if (st.HasData(8))
        {
            ev = st.GetLatin1(8);
            Donpcevent.CheckEvent(st, ev);
        }
        if (st.HasData(9))
        {
            size = st.GetNum(9);
            if ((uint)size > SzBig)
            {
                h.Log($"buildin_monster: Attempted to spawn non-existing size {size} for monster class {cls}");
                return false;
            }
        }
        if (st.HasData(10))
        {
            ai = st.GetNum(10);
            if (ai >= AiMax)
            {
                h.Log($"buildin_monster: Attempted to spawn non-existing ai {ai} for monster class {cls}");
                return false;
            }
        }
        if (amount <= 0) return true;
        return SpawnAndRecord(st, h, mapn, new MonsterSpawn(mapn, x, y, mob, amount, ShownName(str), 0, ev, size, ai));
    }

    /// <summary>The monster argument: an AegisName (mobdb_search_aegisname) or a class number. Null on failure (warned).</summary>
    internal static string? MobArg(ScriptState st, INpcScriptHost h, int loc, string func, out int cls)
    {
        cls = 0;
        if (st.IsString(loc))
        {
            var name = CType.Latin1(st.GetStr(loc));
            if (h.Api!.Monster.Find(NpcCommand.Ctx(st), name) is not { Ok: true, Value: var m })
            {
                h.Log($"buildin_{func}: Attempted to spawn non-existing monster \"{name}\"");
                return null;
            }
            cls = m;
            return m.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        cls = st.GetNum(loc);
        if (cls >= 0 && h.Api!.Monster.Find(NpcCommand.Ctx(st), cls.ToString(System.Globalization.CultureInfo.InvariantCulture)) is not { Ok: true })
        {
            h.Log($"buildin_{func}: Attempted to spawn non-existing monster class {cls}");
            return null;
        }
        return cls.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Spawns and fills $@mobid[] with the new unit ids (mapreg_setreg(reference_uid(add_str("$@mobid"), i))).</summary>
    internal static bool SpawnAndRecord(ScriptState st, INpcScriptHost h, string mapn, MonsterSpawn spawn)
    {
        // sd && strcmp(mapn, "this") == 0: the attached player's map
        var map = mapn;
        if (mapn == "this" && st.Rid != 0 && h.Api!.Player.Get(NpcCommand.Ctx(st), st.Rid) is { Ok: true, Value: { } p }) map = p.Position.Map;
        var r = h.Api!.Monster.Spawn(NpcCommand.Ctx(st), spawn with { Map = map });
        if (!r.Ok) return true; // mob_once_spawn failed: nothing spawned, the script goes on
        var ids = r.Value!;
        var id = st.Vm.Env.Str.Add("$@mobid");
        var db = h.Variables.Get(VarScope.GlobalTemp, 0, 0)!;
        for (var i = 0; i < ids.Count; i++) db.SetNum(RegDb.Uid(id, (uint)i), ids[i]);
        return true;
    }

    /// <summary>The name argument: "--ja--" / "--en--" keep the database name.</summary>
    internal static string? ShownName(byte[] str)
    {
        var s = CType.Latin1(str);
        return s.Length == 0 || s == "--ja--" || s == "--en--" ? null : s;
    }
}

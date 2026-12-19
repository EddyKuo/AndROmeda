// The death counter (sd->die_counter). rathena keeps it in the character variable PC_DIE_COUNTER, not in a char
// table column (pc.hpp:58 PCDIECOUNTER_VAR; sql-files/main.sql has no die_counter), so ro_server keeps it in
// char_var the same way. Ported from rathena (commit 1c33058), GPL-3.0:
//   pc.cpp:2242 (-1 until the variables are loaded), 2363 (read on load), 9882 (pc_dead: +1),
//   10634-10643 (pc_setparam SP_PCDIECOUNTER: a Super Novice who now has died once loses the bonus, status_calc_pc),
//   status.cpp:4268-4276 (a Super Novice at job 70+ or third job who never died: +10 to every stat),
//   skills/taekwon/spiritofthesupernovice.cpp:22-24 (SL_SUPERNOVICE resets it 1% of the time).
// rathena has no Taekwon death-count rule: die_counter is only read by these Super Novice parts.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Status;

public static class DieCounter
{
    public const string Var = "PC_DIE_COUNTER"; // pc.hpp:58

    /// <summary>sd->die_counter: -1 while the character's variables are not loaded.</summary>
    public static int Get(Player p) =>
        p.Map?.World?.CharVariables is { } v && v.IsLoaded(p.CharId) ? (int)v.GetNum(p.CharId, Var) : -1;

    /// <summary>pc_setparam(sd, SP_PCDIECOUNTER, val) (pc.cpp:10634-10643). False for a negative value.</summary>
    public static bool Set(MapInstance map, Player p, int value)
    {
        if (value < 0) return false;
        var now = Get(p);
        if (now == value) return true;
        if (map.World?.CharVariables is not { } vars || !vars.SetNum(p.CharId, Var, value)) return false;
        if (value == 1 && map.Data is { } data && IsSuperNovice(data.Jobs, p)) StatusNotify.Recalc(p, data); // lost the bonus
        return true;
    }

    /// <summary>pc_dead: pc_setparam(sd, SP_PCDIECOUNTER, sd->die_counter + 1) (pc.cpp:9882).</summary>
    public static void Died(MapInstance map, Player p)
    {
        var now = Get(p);
        if (now >= 0) Set(map, p, now + 1);
    }

    /// <summary>(class_ &amp; MAPID_SECONDMASK) == MAPID_SUPER_NOVICE.</summary>
    public static bool IsSuperNovice(JobDb jobs, Player p) =>
        jobs.Get(p.Character.Class) is { } j && (j.MapId & JobDb.SecondMask) == JobDb.MapIdSuperNovice;

    /// <summary>status.cpp:4268-4276: +10 to every stat for a Super Novice at job 70+ (or a third job) who never died.</summary>
    public static int SuperNoviceBonus(JobDb jobs, Player p)
    {
        if (jobs.Get(p.Character.Class) is not { } j || (j.MapId & JobDb.SecondMask) != JobDb.MapIdSuperNovice) return 0;
        if (p.Character.JobLevel < 70 && (j.MapId & JoblThird) == 0) return 0;
        return Get(p) == 0 ? 10 : 0;
    }
}

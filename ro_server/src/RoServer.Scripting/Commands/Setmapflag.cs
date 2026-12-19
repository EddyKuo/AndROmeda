// Ported from rathena src/map/script.cpp:13617-13681 (BUILDIN_FUNC(setmapflag)) (commit 1c33058), GPL-3.0.
// The flag's value is stored (Game API World.SetMapFlag); its effects belong to the systems that read it.
// MF_SKILL_DAMAGE (script.cpp:13641-13648 with map.cpp:4962-4980): without both the value and the type the command fails;
// with them, rathena puts the value in args.skill_damage.rate[type] but leaves skill_damage.caster 0, so
// map_setmapflag_sub refuses ("Skill damage adjustment without casting type") and the flag stays as it was.
// Left out: the extra data of MF_SKILL_DURATION, MF_NOSAVE and MF_PVP_NIGHTMAREDROP.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>setmapflag "&lt;map name&gt;",&lt;flag&gt;{,&lt;zone&gt;{,&lt;type&gt;}};</summary>
public sealed class Setmapflag : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setmapflag"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var str = st.GetLatin1(2);
        if (!NpcCommand.MapExists(st, h, str))
        {
            h.Log($"buildin_setmapflag: Invalid map name {str}.");
            return false;
        }
        var mf = st.GetNum(3);
        if (mf < MapFlagIds.Min || mf > MapFlagIds.Max)
        {
            h.Log($"buildin_setmapflag: Unsupported mapflag '{mf}'.");
            return false;
        }
        if (mf == MapFlagIds.SkillDamage)
        {
            if (!st.HasData(4) || !st.HasData(5))
            {
                h.Log("buildin_setmapflag: Unable to set skill_damage mapflag as flag data is missing.");
                return false;
            }
            // args.flag_val (the union's skill_damage.map) is 0 and skill_damage.caster is 0 (map.cpp:4969-4973)
            h.Log($"map_setmapflag: Skill damage adjustment without casting type for map {str}.");
            return true;
        }
        // map_setmapflag_sub(m, mf, true, args): a flag with a value keeps it, a plain flag is on (1)
        var value = st.HasData(4) && st.GetNum(4) != 0 ? st.GetNum(4) : 1;
        // MF_NOCOMMAND: map_setmapflag_sub keeps args.flag_val, or 100 (everyone blocked) when it is 0 or less (map.cpp:4891-4897)
        if (mf == MapFlagIds.NoCommand) value = st.HasData(4) && st.GetNum(4) > 0 ? st.GetNum(4) : 100;
        h.Api!.World.SetMapFlag(NpcCommand.Ctx(st), str, mf, value);
        return true;
    }
}

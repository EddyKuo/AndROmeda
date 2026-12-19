// Ported from rathena src/map/script.cpp:13584-13615 (BUILDIN_FUNC(getmapflag)) (commit 1c33058), GPL-3.0.
// MF_SKILL_DAMAGE reads its type argument (SKILLDMG_MAX when left out) through World.GetSkillDamageMapFlag.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getmapflag("&lt;map name&gt;",&lt;flag&gt;{,&lt;zone&gt;})</summary>
public sealed class Getmapflag : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getmapflag"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var str = st.GetLatin1(2);
        if (!NpcCommand.MapExists(st, h, str))
        {
            h.Log($"buildin_getmapflag: Invalid map name {str}.");
            return false;
        }
        var mf = st.GetNum(3);
        if (mf < MapFlagIds.Min || mf > MapFlagIds.Max)
        {
            h.Log($"buildin_getmapflag: Unsupported mapflag '{mf}'.");
            return false;
        }
        // if (mf == MF_SKILL_DAMAGE && !script_hasdata(st, 4)) args.flag_val = SKILLDMG_MAX; else FETCH(4, args.flag_val)
        var r = mf == MapFlagIds.SkillDamage
            ? h.Api!.World.GetSkillDamageMapFlag(NpcCommand.Ctx(st), str, st.GetOptNum(4, MapFlagIds.SkillDamageTypeMax))
            : h.Api!.World.GetMapFlag(NpcCommand.Ctx(st), str, mf);
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}

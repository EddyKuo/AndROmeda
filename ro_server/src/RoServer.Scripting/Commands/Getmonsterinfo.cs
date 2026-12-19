// Ported from rathena src/map/script.cpp:18705-18768 (BUILDIN_FUNC(getmonsterinfo)) and src/map/script.hpp:360-390
// (e_monsterinfo_types) (commit 1c33058), GPL-3.0. The mob_db entry: Game API Monster.Template.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getmonsterinfo(&lt;monster id&gt;|"&lt;aegis name&gt;", &lt;MOB_* type&gt;).</summary>
public sealed class Getmonsterinfo : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getmonsterinfo"];

    private const int MobName = 1, MobId = 29;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var ctx = NpcCommand.Ctx(st);
        ApiResult<MonsterTemplate>? r = null;
        if (st.IsString(2)) r = h.Api!.Monster.Template(ctx, 0, st.GetLatin1(2)); // mobdb_search_aegisname
        else
        {
            var mobId = (ushort)st.GetNum(2); // uint16 mob_id
            r = h.Api!.Monster.Template(ctx, mobId); // mob_is_clone is false: clones are never in mob_db here
        }
        var type = st.GetNum(3);
        if (r is not { Ok: true, Value: { } m })
        {
            if (type == MobName) st.PushStr(Encoding.Latin1.GetBytes("null")); // requested the name
            else st.PushInt(-1);
            return true;
        }
        long? v = type switch
        {
            2 => m.Level, 3 => m.MaxHp, 4 => m.MaxSp, 5 => m.BaseExp, 6 => m.JobExp, 7 => m.AtkMin, 8 => m.AtkMax,
            9 => m.Def, 10 => m.Mdef, 11 => m.Res, 12 => m.Mres, 13 => m.Str, 14 => m.Agi, 15 => m.Vit, 16 => m.Int,
            17 => m.Dex, 18 => m.Luk, 19 => m.Speed, 20 => m.AttackRange, 21 => m.SkillRange, 22 => m.ChaseRange,
            23 => m.Size, 24 => m.Race, 25 => m.Element, 26 => m.ElementLevel, 27 => m.Mode, 28 => m.MvpExp, MobId => m.Id,
            _ => null,
        };
        if (type == MobName)
        {
            st.PushStr(Encoding.Latin1.GetBytes(m.Name));
            return true;
        }
        if (v is null)
        {
            h.Log($"buildin_getmonsterinfo: Invalid getmonsterinfo type '{type}'.");
            st.State = ScriptRunState.End;
            return false;
        }
        st.PushInt((int)v.Value); // script_pushint: int64 values are cut like rathena's int32 return
        return true;
    }
}

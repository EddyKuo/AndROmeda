// Ported from rathena src/map/script.cpp:10128-10250 (BUILDIN_FUNC(autobonus), autobonus2, autobonus3) (commit 1c33058), GPL-3.0.
// pc_addautobonus, the triggers and the timed bonus are Core's (Core/Status/AutoBonus.cs), through Game API Status.AddAutoBonus;
// the position (current_equip_item_index's equip) is taken there from the status calculation that runs the item script.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>
/// autobonus / autobonus2 "&lt;bonus script&gt;",&lt;rate&gt;,&lt;duration&gt;{,&lt;flag&gt;{,"&lt;other script&gt;"}};
/// autobonus3 "&lt;bonus script&gt;",&lt;rate&gt;,&lt;duration&gt;,&lt;skill id or name&gt;{,"&lt;other script&gt;"};
/// </summary>
public sealed class Autobonus : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["autobonus", "autobonus2", "autobonus3"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, $"buildin_{st.FuncName}")) return true; // no player attached
        if (CommandApi.Api(st) is not { } api) return true;
        var ctx = st.Vm.Host.Context(st);
        var kind = st.FuncName switch { "autobonus2" => 2, "autobonus3" => 3, _ => 1 };
        var rate = st.GetNum(3);
        var dur = st.GetNum(4);
        int flag = 0;
        if (kind == 3)
        {
            if (st.IsString(5))
            {
                var name = st.GetLatin1(5);
                if (api.Unit.SkillId(ctx, name) is not { Ok: true, Value: not 0 } sid)
                {
                    st.Vm.Host.Log($"buildin_autobonus3: Invalid skill name {name} passed to item bonus. Skipping.");
                    return false; // SCRIPT_CMD_FAILURE
                }
                flag = sid.Value;
            }
            else flag = st.GetNum(5);
        }
        var bonusScript = st.GetLatin1(2);
        if (kind != 3 && st.HasData(5)) flag = (ushort)st.GetNum(5);
        string? other = st.GetOptLatin1(6);
        var r = api.Status.AddAutoBonus(ctx, kind, bonusScript, rate, dur, flag, other);
        if (r.Code == ResultCode.NotFound)
        {
            st.Vm.Host.Log($"buildin_autobonus3: Invalid skill ID {flag} passed to item bonus. Skipping.");
            return false;
        }
        if (r.Code != ResultCode.Ok) st.Vm.Host.Log($"{st.FuncName}: {r.Code}");
        return true;
    }
}

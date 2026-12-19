// Ported from rathena src/map/script.cpp:10029-10125 (BUILDIN_FUNC(bonus)) (commit 1c33058), GPL-3.0.
// pc_bonus..pc_bonus5 are in Core (Status/BonusPort.cs); this adapter reads the arguments and calls
// Status.AddModifier (§6.4 S4).
// Skill names go through Unit.SkillId (skill_name2id). Left out: skill_get_index on a numeric skill id of bonus2..5.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>bonus &lt;type&gt;,&lt;val&gt; .. bonus5 &lt;type&gt;,&lt;v1&gt;,...,&lt;v5&gt;</summary>
public sealed class Bonus : IScriptCommand
{
    // map.hpp enum _sp: the bonuses whose first value may be a skill name (script.cpp:10044-10061)
    private static readonly HashSet<int> SkillBonuses =
    [
        1060, 2017, 2020, 2018, 1024, 1088, 2041, 1003, 1089, 2049, 2050, 2051, 2052, 2054, 2053, 2091, 2055, 2077,
    ];
    private const int SpAutospellOnskill = 2020;

    public IReadOnlyList<string> Names { get; } = ["bonus", "bonus2", "bonus3", "bonus4", "bonus5"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_bonus")) return true; // no player attached
        if (st.Vm.Host.Api is not { } api)
        {
            st.Vm.Host.Log($"{st.FuncName}: no Game API in this host");
            return true;
        }
        var ctx = st.Vm.Host.Context(st);
        int Name2Id(string name) => api.Unit.SkillId(ctx, name) is { Ok: true } sid ? sid.Value : 0; // skill_name2id
        var type = st.GetNum(2);
        var values = new List<int>();
        if (SkillBonuses.Contains(type) && st.HasData(3) && st.IsString(3))
        {
            var name = st.GetLatin1(3);
            var id = Name2Id(name);
            if (id == 0)
            {
                st.Vm.Host.Log($"buildin_bonus: Invalid skill name {name} passed to item bonus. Skipping.");
                return false; // SCRIPT_CMD_FAILURE
            }
            values.Add(id);
        }
        else values.Add(st.GetOptNum(3));

        var count = st.LastData - 2;
        if (count is < 0 or > 5)
        {
            st.Vm.Host.Log($"buildin_bonus: unexpected number of arguments ({st.LastData - 1})");
            return true;
        }
        for (var i = 4; i <= st.LastData; i++)
        {
            if (i == 4 && type == SpAutospellOnskill && count >= 4 && st.IsString(4))
                values.Add(Name2Id(st.GetLatin1(4))); // 2nd value can be a skill name
            else values.Add(st.GetNum(i));
        }

        var r = api.Status.AddModifier(ctx, new StatusModifier(type, values));
        if (r.Code == ResultCode.NotFound) st.Vm.Host.Log($"{st.FuncName}: bonus type {type} is not ported yet");
        else if (r.Code != ResultCode.Ok) st.Vm.Host.Log($"{st.FuncName}: {r.Code}");
        return true;
    }
}

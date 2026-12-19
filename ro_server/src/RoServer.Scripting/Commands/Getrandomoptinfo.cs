// Ported from rathena src/map/script.cpp:24828-24859 (BUILDIN_FUNC(getrandomoptinfo)) (commit 1c33058), GPL-3.0.
// current_equip_item_index / current_equip_opt_index come from the item script host (ItemScriptContext.Option*),
// set by status_calc_pc while it runs a random option script (Core Status/StatusCalcPort.cs RunOptionScripts).
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getrandomoptinfo(&lt;type&gt;): ROA_ID, ROA_VALUE or ROA_PARAM of the random option whose script runs.</summary>
public sealed class Getrandomoptinfo : IScriptCommand
{
    // enum e_random_option_attribute (src/map/script.hpp): ROA_ID = 0, ROA_VALUE, ROA_PARAM
    public const int RoaId = 0, RoaValue = 1, RoaParam = 2;

    public IReadOnlyList<string> Names { get; } = ["getrandomoptinfo"];

    public bool Run(ScriptState st)
    {
        if (st.Vm.Rid2Sd(st, "buildin_getrandomoptinfo")
            && st.Vm.Host is IItemScriptHost { Item: { HasEquip: true, OptionIndex: >= 0, OptionId: not 0 } item })
        {
            var param = st.GetNum(2);
            int val;
            switch (param)
            {
                case RoaId: val = item.OptionId; break;
                case RoaValue: val = item.OptionValue; break;
                case RoaParam: val = item.OptionParam; break;
                default:
                    st.Vm.Host.Log($"buildin_getrandomoptinfo: Invalid attribute type {param} (Max 5).");
                    val = 0;
                    break;
            }
            st.PushInt(val);
        }
        else st.PushInt(0);
        return true;
    }
}

// Ported from rathena src/map/script.cpp:26788-26818 (BUILDIN_FUNC(getenchantgrade)) (commit 1c33058), GPL-3.0.
// Only the current item (EQI_COMPOUND_ON) is known to an item script host; other slots return -1
// until the Game API can read worn items.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getenchantgrade({&lt;equipment slot&gt;{,&lt;char_id&gt;}})</summary>
public sealed class Getenchantgrade : IScriptCommand
{
    private const int EqiCompoundOn = -1;

    public IReadOnlyList<string> Names { get; } = ["getenchantgrade"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_getenchantgrade", out _))
        {
            st.PushInt(-1);
            return false;
        }
        var position = st.GetOptNum(2, EqiCompoundOn);
        if (position == EqiCompoundOn && st.Vm.Host is IItemScriptHost { Item.HasEquip: true } h)
        {
            st.PushInt(h.Item.EnchantGrade);
            return true;
        }
        if (position != EqiCompoundOn && (position < 0 || position >= Getequipid.EqiMax))
        {
            st.Vm.Host.Log($"buildin_getenchantgrade: Unknown equip index '{position}'");
            st.PushInt(-1);
            return false;
        }
        st.PushInt(-1);
        return true;
    }
}

// Ported from rathena src/map/script.cpp:9383-9416 (BUILDIN_FUNC(getequipname)) (commit 1c33058), GPL-3.0.
// Pushes item_data::ename (the item_db Name), "" when nothing is worn at the slot.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>getequipname(&lt;equipment slot&gt;{,&lt;char_id&gt;})</summary>
public sealed class Getequipname : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getequipname"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_getequipname", out var rid))
        {
            st.PushConstStr([]);
            return false;
        }
        var num = st.GetNum(2);
        if (CommandApi.Api(st) is not { } api) { st.PushConstStr([]); return false; }
        if (api.Market.GetEquip(CommandApi.Context(st, rid), num) is { Ok: true, Value: { } e }) st.PushStr(System.Text.Encoding.Latin1.GetBytes(e.Name));
        else st.PushConstStr([]);
        return true;
    }
}

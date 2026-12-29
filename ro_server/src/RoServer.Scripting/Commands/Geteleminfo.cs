// Ported from rathena src/map/script.cpp:24432-24467 (BUILDIN_FUNC(geteleminfo)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>geteleminfo(&lt;type&gt;{,&lt;char_id&gt;}): the id, unit id or class of a Sorcerer's elemental, 0 without one.</summary>
public sealed class Geteleminfo : IScriptCommand
{
    private const int Id = 0, GameId = 1, Class = 2; // script.hpp e_eleminfo

    public IReadOnlyList<string> Names { get; } = ["geteleminfo"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_geteleminfo", out var cid))
        {
            st.PushInt(0);
            return false;
        }
        if (CommandApi.Api(st) is not { } api || api.Unit.GetElemental(st.Vm.Host.Context(st), cid) is not { Ok: true, Value: { } ed })
        {
            st.PushInt(0);
            return true;
        }
        var type = st.GetNum(2);
        if (type is < Id or > Class) st.Vm.Host.Log($"buildin_geteleminfo: Invalid type '{type}'.");
        st.PushInt(type switch { Id => ed.ElementalId, GameId => ed.UnitId, Class => ed.Class, _ => 0 });
        return type is >= Id and <= Class;
    }
}

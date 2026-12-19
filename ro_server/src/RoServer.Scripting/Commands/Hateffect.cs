// Ported from rathena src/map/script.cpp:24749-24826 (BUILDIN_FUNC(hateffect), BUILDIN_FUNC(has_hateffect)) (commit
// 1c33058), GPL-3.0. ud->hatEffects and ZC_EQUIPMENT_EFFECT are Core's (Units/HatEffects.cs), through Game API
// Unit.HatEffect / HasHatEffect.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>hateffect &lt;Hat Effect ID&gt;,&lt;State&gt;{,&lt;GID&gt;}; and has_hateffect(&lt;Hat Effect ID&gt;{,&lt;GID&gt;})</summary>
public sealed class Hateffect : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["hateffect", "has_hateffect"];

    public bool Run(ScriptState st)
    {
        var has = st.FuncName == "has_hateffect";
        var name = "buildin_" + st.FuncName;
        var loc = has ? 3 : 4;
        // script_rid2bl: the GID given, the monster attached by OnTouchNPC, or the attached player (unit 0: the subject)
        var unitId = st.HasData(loc) ? st.GetNum(loc) : st.RidIsUnit ? st.Rid : 0;
        var attached = unitId != 0 || (st.Rid != 0 && st.Vm.Host.IsAttached(st.Rid));
        if (!attached || CommandApi.Api(st) is not { } api)
        {
            if (has) st.PushInt(0);
            return false;
        }
        var effect = st.GetNum(2);
        var ctx = unitId == 0 ? CommandApi.Context(st, st.Rid) : st.Vm.Host.Context(st);
        if (has)
        {
            var r = api.Unit.HasHatEffect(ctx, unitId, effect);
            if (r.Code == ResultCode.InvalidArgument) st.Vm.Host.Log($"{name}: unsupported hat effect id {effect}");
            st.PushInt(r.Ok && r.Value ? 1 : 0);
            return r.Ok;
        }
        var res = api.Unit.HatEffect(ctx, unitId, effect, st.GetNum(3) != 0);
        if (res.Code == ResultCode.InvalidArgument) st.Vm.Host.Log($"{name}: unsupported hat effect id {effect}");
        return res.Ok;
    }
}

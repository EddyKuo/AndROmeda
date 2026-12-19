// Ported from rathena src/map/script.cpp:12873-12886 (BUILDIN_FUNC(birthpet)) (commit 1c33058), GPL-3.0.
// clif_sendegg is in Core (Units/PetPort.cs) behind Pet.OpenEggList.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>birthpet; (also "bpet")</summary>
public sealed class Birthpet : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["birthpet", "bpet"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, $"buildin_{st.FuncName}")) return true;
        if (CommandApi.Api(st) is not { } api) return true;
        var r = api.Pet.OpenEggList(CommandApi.Context(st, st.Rid));
        // Unavailable: a pet is out already, so no egg list (rathena returns quietly)
        if (!r.Ok && r.Code != ResultCode.Unavailable) st.Vm.Host.Log($"buildin_{st.FuncName}: {r.Code}");
        return true;
    }
}

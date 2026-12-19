// Ported from rathena src/map/script.cpp:11115-11133 (BUILDIN_FUNC(makepet)) (commit 1c33058), GPL-3.0.
// intif_create_pet is in Core (Units/PetPort.cs) behind Pet.Make.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>makepet &lt;mob id&gt;;</summary>
public sealed class Makepet : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["makepet"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_makepet")) return false;
        var mobId = (ushort)st.GetNum(2); // uint16 mob_id
        if (CommandApi.Api(st) is not { } api) return false;
        var r = api.Pet.Make(CommandApi.Context(st, st.Rid), mobId);
        if (r.Code == ResultCode.NotFound)
        {
            st.Vm.Host.Log($"buildin_makepet: failed to create a pet with mob id {mobId}");
            return false;
        }
        if (!r.Ok) st.Vm.Host.Log($"buildin_makepet: {r.Code}");
        return true;
    }
}

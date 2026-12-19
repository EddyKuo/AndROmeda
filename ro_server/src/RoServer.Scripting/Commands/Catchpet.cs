// Ported from rathena src/map/script.cpp:12654-12697 (BUILDIN_FUNC(catchpet)) (commit 1c33058), GPL-3.0.
// pet_catch_process_start is in Core (Units/PetPort.cs) behind Pet.StartCapture; sd->itemid comes from the item
// script host. Left out: nothing (an out-of-range flag is logged and passed on, as rathena does).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>catchpet {&lt;lure item id&gt;{,&lt;flag&gt;}}; (also "pet")</summary>
public sealed class Catchpet : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["catchpet", "pet"];

    public bool Run(ScriptState st)
    {
        var command = st.FuncName;
        if (!st.Vm.Rid2Sd(st, $"buildin_{command}")) return false;
        int lureId;
        if (st.HasData(2)) lureId = st.GetNum(2);
        else
        {
            lureId = (st.Vm.Host as IItemScriptHost)?.Item.ItemId ?? 0;
            if (lureId == 0)
            {
                st.Vm.Host.Log($"buildin_{command}: Called outside of an item script without item id.");
                return false;
            }
        }
        var flag = PetCatchMode.Normal;
        if (st.HasData(3))
        {
            var val = st.GetNum(3);
            if (val is < (int)PetCatchMode.Normal or > (int)PetCatchMode.UniversalAll)
                st.Vm.Host.Log($"buildin_{command}: Invalid value '{val}' for flag.");
            flag = (PetCatchMode)val;
        }
        if (CommandApi.Api(st) is not { } api) return false;
        var r = api.Pet.StartCapture(CommandApi.Context(st, st.Rid), lureId, flag);
        if (r.Code == ResultCode.NotFound)
        {
            st.Vm.Host.Log($"buildin_{command}: Invalid lure item ID {lureId}.");
            return false;
        }
        if (!r.Ok) st.Vm.Host.Log($"buildin_{command}: {r.Code}");
        return true;
    }
}

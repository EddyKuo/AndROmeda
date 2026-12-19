// Ported from rathena src/map/script.cpp BUILDIN_FUNC(buyingstore) (commit 1c33058), GPL-3.0.
// npc_isnear and buyingstore_setup are Game API Market.SetupBuyingStore (Core/Items/BuyingStore.cs). Found in the
// ro_client acceptance run: Buy_Market_Permit2 (item 12548) was used up and no buying store window opened.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>buyingstore &lt;slots&gt;;</summary>
public sealed class Buyingstore : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["buyingstore"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_buyingstore")) return true; // no player attached: SCRIPT_CMD_SUCCESS
        if (CommandApi.Api(st) is not { } api) return false;
        api.Market.SetupBuyingStore(CommandApi.Context(st, st.Rid), st.GetNum(2));
        return true;
    }
}

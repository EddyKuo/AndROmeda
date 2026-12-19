// Ported from rathena src/map/script.cpp:27195-27210 (BUILDIN_FUNC(enchantgradeui)) (commit 1c33058), GPL-3.0.
// clif_ui_open(OUT_UI_ENCHANTGRADE) goes through Game API ItemUi.OpenEnchantGrade.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>enchantgradeui {&lt;char id&gt;};</summary>
public sealed class Enchantgradeui : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["enchantgradeui"];

    public bool Run(ScriptState st)
    {
        const string func = "buildin_enchantgradeui";
        if (!st.Vm.CharId2Sd(st, 2, func, out var cid)) return false;
        if (CommandApi.Api(st) is not { } api) return false;
        var r = api.ItemUi.OpenEnchantGrade(CommandApi.Context(st, cid));
        if (!r.Ok) st.Vm.Host.Log($"{func}: {r.Code}");
        return r.Ok;
    }
}

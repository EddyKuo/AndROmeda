// Ported from rathena src/map/script.cpp:23863-23900 (BUILDIN_FUNC(bonus_script)) and 23901-23921
// (BUILDIN_FUNC(bonus_script_clear)) (commit 1c33058), GPL-3.0.
// pc_bonus_script_add and the status calculation are Core's (Core/Status/BonusScripts.cs), through Game API
// Unit.AddBonusScript.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>bonus_script "&lt;script code&gt;",&lt;duration&gt;{,&lt;flag&gt;{,&lt;type&gt;{,&lt;status_icon&gt;{,&lt;char_id&gt;}}}}</summary>
public sealed class BonusScript : IScriptCommand
{
    private const int EfstBlank = -1, MaxBonusScriptLength = 512;

    public IReadOnlyList<string> Names { get; } = ["bonus_script"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 7, "buildin_bonus_script", out var cid) || CommandApi.Api(st) is not { } api) return false;
        var script = st.GetStr(2);
        var dur = unchecked((uint)(1000 * Math.Abs(st.GetNum(3)))); // 1000 * abs(script_getnum(st,3)) as an int, into uint32
        var flag = st.HasData(4) ? (ushort)st.GetNum(4) : 0; // FETCH(4, flag)
        var type = st.HasData(5) ? (byte)st.GetNum(5) : 0;
        int icon = st.HasData(6) ? (short)st.GetNum(6) : EfstBlank;
        // No Script string, No Duration!
        if (script.Length == 0 || dur == 0)
        {
            st.Vm.Host.Log($"buildin_bonus_script: Invalid! Script: \"{CType.Latin1(script)}\". Duration: {(int)dur}");
            return false;
        }
        if (script.Length >= MaxBonusScriptLength)
        {
            st.Vm.Host.Log($"buildin_bonus_script: Script string to long: \"{CType.Latin1(script)}\".");
            return false;
        }
        if (icon <= EfstBlank) icon = EfstBlank; // icon >= EFST_MAX: the client ignores an unknown icon
        api.Unit.AddBonusScript(CommandApi.Context(st, cid), CType.Latin1(script), dur, flag, type, icon);
        return true;
    }
}

/// <summary>bonus_script_clear {&lt;flag&gt;,{&lt;char_id&gt;}}: flag 1 removes the permanent entries too.</summary>
public sealed class BonusScriptClear : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["bonus_script_clear"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_bonus_script_clear", out var cid) || CommandApi.Api(st) is not { } api) return false;
        var flag = st.HasData(2) && st.GetNum(2) != 0;
        api.Unit.ClearBonusScripts(CommandApi.Context(st, cid), flag);
        return true;
    }
}

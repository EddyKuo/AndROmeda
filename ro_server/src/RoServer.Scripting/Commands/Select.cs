// Ported from rathena src/map/script.cpp:5218-5296 (BUILDIN_FUNC(select)) (commit 1c33058), GPL-3.0.
// The menu goes through Game API Dialog.Choose; the script reruns this line with the answer.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>select(&lt;option_text&gt;{,&lt;option_text&gt;,...}) -&gt; &lt;selected_option&gt;</summary>
public sealed class Select : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["select"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h || NpcCommand.Dialog(st, h) is not { } d) return true;
        if (!d.MenuOrInput)
        {
            var options = new List<byte[]>();
            for (var i = 2; i <= st.LastData; ++i) options.Add(st.GetStr(i));
            var menu = MenuOptions.Text(options, h, st, out var count);
            d.NpcMenu = count;
            MenuOptions.Show(st, h, d, menu);
        }
        else if (d.NpcMenu == 0xff)
        {
            // Cancel was pressed
            d.MenuOrInput = false;
            st.State = ScriptRunState.End;
        }
        else
        {
            // return selected option
            d.MenuOrInput = false;
            var menu = MenuOptions.Pick(st, d, 2, st.LastData, 1, out _);
            MenuOptions.SetMenuVar(st, menu);
            st.PushInt(menu);
            st.State = ScriptRunState.Run;
        }
        return true;
    }
}

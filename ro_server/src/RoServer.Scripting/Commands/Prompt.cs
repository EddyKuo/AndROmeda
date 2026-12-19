// Ported from rathena src/map/script.cpp:5298-5370 (BUILDIN_FUNC(prompt)) (commit 1c33058), GPL-3.0.
// Like select, but cancel returns 255 and the script goes on. The client closed the window, so
// the runtime opens a new dialog session for what follows (rathena keeps sd->npc_id).
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>prompt(&lt;option_text&gt;{,&lt;option_text&gt;,...}) -&gt; &lt;selected_option&gt;</summary>
public sealed class Prompt : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["prompt"];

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
            d.MesActive = false;
            if (!h.Reopen(st))
            {
                st.State = ScriptRunState.End;
                return true;
            }
            MenuOptions.SetMenuVar(st, 0xff);
            st.PushInt(0xff);
            st.State = ScriptRunState.Run;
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

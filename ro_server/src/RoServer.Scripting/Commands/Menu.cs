// Ported from rathena src/map/script.cpp:5084-5216 (BUILDIN_FUNC(menu)) (commit 1c33058), GPL-3.0.
// The menu goes through Game API Dialog.Choose; the script reruns this line with the answer and
// jumps to the label of the picked option.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>menu "&lt;option_text&gt;",&lt;target_label&gt;{,"&lt;option_text&gt;",&lt;target_label&gt;,...};</summary>
public sealed class Menu : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["menu"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h || NpcCommand.Dialog(st, h) is not { } d) return true;
        if (!d.MenuOrInput)
        {
            if (st.LastData % 2 == 0)
            {
                // argument count is not even (1st argument is at index 2)
                st.Vm.Fail(st, $"buildin_menu: Illegal number of arguments ({st.LastData - 1}).");
                return false;
            }
            var options = new List<byte[]>();
            for (var i = 2; i < st.LastData; i += 2)
            {
                // menu options
                var text = st.GetStr(i);
                // target label
                if (!st.GetData(i + 1).IsLabel)
                {
                    st.Vm.Fail(st, $"buildin_menu: Argument #{i} (from 1) is not a label or label not found.");
                    return false;
                }
                // append option(s)
                if (text.Length == 0) continue; // empty string, ignore
                options.Add(text);
            }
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
            // goto target label
            d.MenuOrInput = false;
            if (d.NpcMenu <= 0)
            {
                st.Vm.Fail(st, $"buildin_menu: Unexpected selection ({d.NpcMenu})");
                return false;
            }
            var menu = MenuOptions.Pick(st, d, 2, st.LastData - 1, 2, out var i);
            if (d.NpcMenu > 0)
            {
                // Invalid selection
                st.Vm.Fail(st, $"buildin_menu: Selection is out of range ({d.NpcMenu} pairs are missing?) - please report this");
                return false;
            }
            if (!st.GetData(i + 1).IsLabel)
            {
                st.Vm.Fail(st, "buildin_menu: Unexpected data in label argument");
                return false;
            }
            MenuOptions.SetMenuVar(st, menu);
            st.Pos = st.GetNum(i + 1);
            st.State = ScriptRunState.Goto;
        }
        return true;
    }
}

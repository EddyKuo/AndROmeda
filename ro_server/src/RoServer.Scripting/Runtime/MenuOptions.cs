// What menu, select and prompt share.
// Ported from rathena src/map/script.cpp:5048-5082 menu_countoptions and the menu building and
// answer parts of BUILDIN_FUNC(menu/select/prompt) 5100-5370 (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Runtime;

public static class MenuOptions
{
    /// <summary>
    /// menu_countoptions: number of valid options in str; counting stops at the maxCount-th valid option
    /// when maxCount &gt; 0. total counts every option including the empty ones.
    /// </summary>
    public static int Count(ReadOnlySpan<byte> str, int maxCount, ref int total)
    {
        var count = 0;
        var i = 0;
        ++total;
        // initial empty options
        while (i < str.Length && str[i] == ':') { ++i; ++total; }
        // count menu options
        while (i < str.Length)
        {
            ++count;
            --maxCount;
            if (maxCount == 0) break;
            while (i < str.Length && str[i] != ':') ++i;
            while (i < str.Length && str[i] == ':') { ++i; ++total; }
        }
        return count;
    }

    public static int Count(ReadOnlySpan<byte> str)
    {
        var total = 0;
        return Count(str, 0, ref total);
    }

    /// <summary>The menu text (options joined by ':', cut at 2047 bytes like rathena: longer menus crash the client).</summary>
    public static byte[] Text(List<byte[]> options, INpcScriptHost h, ScriptState st, out int npcMenu)
    {
        var buf = new List<byte>();
        npcMenu = 0;
        foreach (var text in options)
        {
            if (npcMenu > 0) buf.Add((byte)':');
            buf.AddRange(text);
            npcMenu += Count(text);
        }
        if (buf.Count >= 2047)
        {
            h.Log($"buildin_{st.FuncName}: NPC Menu too long! (length:{buf.Count})");
            buf.RemoveRange(2046, buf.Count - 2046);
        }
        if (npcMenu >= 0xff)
            h.Log($"buildin_{st.FuncName}: Too many options specified (current={npcMenu}, max=254).");
        return [.. buf];
    }

    /// <summary>
    /// Shows the menu and waits (sd->state.menu_or_input = 1, RERUNLINE). The answer is put in d.NpcMenu
    /// (0xff for cancel, like clif_parse_NpcSelectMenu); an invalid answer or a lost dialog ends the script.
    /// </summary>
    public static void Show(ScriptState st, INpcScriptHost h, NpcDialog d, byte[] menu)
    {
        st.State = ScriptRunState.RerunLine;
        d.MenuOrInput = true;
        var options = d.NpcMenu;
        h.Await(st, h.Api!.Dialog.Choose(d.Context, new TextBytes(menu)), r =>
        {
            if (r.Code == ResultCode.Cancelled) d.NpcMenu = 0xff;
            else if (r.Ok && r.Value >= 1 && (r.Value <= options || r.Value == 0xff)) d.NpcMenu = r.Value;
            else
            {
                // clif_parse_NpcSelectMenu kicks the player for an invalid selection
                if (r.Ok) h.Log($"Invalid menu selection on npc {d.NpcId} - got {r.Value}, valid range is [1..{options}]");
                d.MenuOrInput = false;
                st.State = ScriptRunState.End;
            }
        });
    }

    /// <summary>The 1-based index of the picked option over all options (empty ones included), like select's loop.</summary>
    public static int Pick(ScriptState st, NpcDialog d, int first, int last, int step, out int argIndex)
    {
        var menu = 0;
        var npcMenu = d.NpcMenu;
        argIndex = first;
        for (var i = first; i <= last; i += step)
        {
            argIndex = i;
            npcMenu -= Count(st.GetStr(i), npcMenu, ref menu);
            if (npcMenu <= 0) break; // entry found
        }
        d.NpcMenu = npcMenu;
        return menu;
    }

    /// <summary>pc_setreg(sd, add_str("@menu"), value).</summary>
    public static void SetMenuVar(ScriptState st, int value) =>
        st.Vm.SetRegNum(st, st.Rid, st.Vm.Env.Str.Search("@menu"), "@menu"u8, value, null);
}

// @shownpc / @hidenpc: enable or disable an NPC by its unique name through Game API Npc.SetView (the operation of the
// script commands enablenpc / disablenpc). Ported from rathena src/map/atcommand.cpp:5302-5352 ACMD_FUNC(shownpc) /
// ACMD_FUNC(hidenpc) and conf/msg_conf/map_msg.conf 110-112, 1130-1131 (commit 1c33058), GPL-3.0. The NPC coverage
// crawler shows an NPC a script disabled at start (Etinifni#iz, enabled only in the middle of Mom#iz's talk,
// npc/re/jobs/novice/academy.txt:5646-5671) for its click part.
// @npcmove: moves an NPC (by its unique name) to a cell of its map through the Game API's Unit.MoveNpc, the same
// operation as the script command movenpc. Arguments and messages as rathena src/map/atcommand.cpp:6115-6143
// ACMD_FUNC(npcmove) and conf/msg_conf/map_msg.conf 111, 1153-1155 (commit 1c33058), GPL-3.0.
// The NPC coverage tools (tools/gate/npc_walks/, tools/RoServer.Diff/Crawl.cs) use it to bring an NPC placed at 1,1
// out of reach (Shorty#fgtg01, which an item calls with duplicate_dynamic) next to the character.
// Left out: msg 1154 "NPC is not on this map." (npc_movenpc fails for an NPC without a map): Unit.MoveNpc moves such
// an NPC's coordinates and answers Ok, so the command answers "NPC moved." there too.
using System.Globalization;
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>ACMD_FUNC(npcmove): "@npcmove &lt;x&gt; &lt;y&gt; &lt;npc name&gt;".</summary>
    private Result NpcMove(CallContext ctx, string message)
    {
        // sscanf(message, "%6hd %6hd %49[^\n]", &x, &y, npc_name) < 3
        var parts = message.TrimStart().Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3 || !TryShort(parts[0], out var x) || !TryShort(parts[1], out var y))
            return new(false, M(1153)); // Usage: @npcmove <X> <Y> <npc_name>
        var name = parts[2].TrimStart();
        var nl = name.IndexOf('\n');
        if (nl >= 0) name = name[..nl];
        if (name.Length > 49) name = name[..49];
        if (name.Length == 0) return new(false, M(1153));
        var r = api.Unit.MoveNpc(ctx, name, x, y, -1);
        return r.Code switch
        {
            ResultCode.Ok => new(true, M(1155)), // NPC moved.
            ResultCode.NotFound => new(false, M(111)), // This NPC doesn't exist.
            _ => Failed(r),
        };
    }

    /// <summary>ACMD_FUNC(shownpc) / ACMD_FUNC(hidenpc): "@shownpc &lt;NPC name&gt;".</summary>
    private Result ShowNpc(CallContext ctx, string message, bool show)
    {
        // sscanf(message, "%49[^\n]", NPCname) < 1
        var name = message;
        var nl = name.IndexOf('\n');
        if (nl >= 0) name = name[..nl];
        if (name.Length > 49) name = name[..49];
        if (name.Length == 0) return new(false, M(show ? 1130 : 1131)); // Please enter a NPC name (usage: @enablenpc / @hidenpc <NPC_name>).
        var id = api.Npc.Find(ctx, name);
        if (!id.Ok) return new(false, M(111)); // This NPC doesn't exist.
        var r = api.Npc.SetView(ctx, id.Value, show ? NpcView.Enable : NpcView.Disable, 0);
        if (!r.Ok) return Failed(r);
        return new(true, M(show ? 110 : 112)); // NPC Enabled. / NPC Disabled.
    }

    /// <summary>%6hd: up to 6 characters read as a 16-bit number (wrapping as the C conversion does).</summary>
    private static bool TryShort(string s, out short value)
    {
        if (s.Length > 6) s = s[..6];
        var ok = long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var v);
        value = unchecked((short)v);
        return ok;
    }
}

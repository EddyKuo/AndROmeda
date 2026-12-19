// Shared pieces of the unit script commands (script.cpp script_rid2bl_, script_mapid2sd), ported from rathena
// src/map/script.cpp:282-330 (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

public static class UnitCommand
{
    /// <summary>
    /// script_rid2bl_: the game id given at loc, or the attached player's (an account id); 0 when there is neither.
    /// </summary>
    public static int Rid2Bl(ScriptState st, int loc)
    {
        if (st.HasData(loc)) return st.GetNum(loc);
        if (st.RidIsUnit) return st.Rid; // map_id2bl(st->rid): a monster attached by OnTouchNPC
        if (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid)) return 0;
        return st.Vm.Host is NpcRuntime rt ? rt.AccountOf(st.Rid) : st.Rid;
    }

    /// <summary>A call for the player with this char id (the subject).</summary>
    public static CallContext For(ScriptState st, int charId) => new(Caller.Npc(st.Oid), charId);

    /// <summary>strtol(s, nullptr, 0): decimal, 0x hex or 0 octal, as far as it reads.</summary>
    public static int StrToL(string s)
    {
        s = s.TrimStart();
        var neg = false;
        if (s.StartsWith('-') || s.StartsWith('+')) { neg = s[0] == '-'; s = s[1..]; }
        int radix = 10, i = 0;
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) { radix = 16; i = 2; }
        else if (s.StartsWith('0') && s.Length > 1) { radix = 8; i = 1; }
        long v = 0;
        for (; i < s.Length; i++)
        {
            var d = char.IsDigit(s[i]) ? s[i] - '0' : char.IsAsciiLetter(s[i]) ? char.ToLowerInvariant(s[i]) - 'a' + 10 : 99;
            if (d >= radix) break;
            v = Math.Min(v * radix + d, uint.MaxValue);
        }
        return unchecked((int)(neg ? -v : v));
    }

    /// <summary>An item named by a string (item_db.searchname) or given by id: its id, 0 when unknown.</summary>
    public static int ItemArg(ScriptState st, INpcScriptHost h, int loc, out string text)
    {
        text = st.IsString(loc) ? CType.Latin1(st.GetStr(loc)) : st.GetNum(loc).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return h.Api!.Inventory.FindItem(NpcCommand.Ctx(st), text) is { Ok: true } r ? r.Value : 0;
    }
}

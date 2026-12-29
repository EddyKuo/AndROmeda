// Ported from rathena src/map/script.cpp:16451-16596 (BUILDIN_FUNC(getmapxy)) (commit 1c33058), GPL-3.0.
// Left out: BL_PET, BL_HOM, BL_MER, BL_ELEM (not read here: -1; no NPC file asks for them).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getmapxy("&lt;variable for map name&gt;",&lt;variable for x&gt;,&lt;variable for y&gt;{,&lt;type&gt;{,"&lt;search value&gt;"}})</summary>
public sealed class Getmapxy : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getmapxy"];

    /// <summary>BL_PC, BL_NPC, BL_PET, BL_HOM, BL_MER, BL_ELEM (src/map/map.hpp).</summary>
    private const int BlPc = 0x001, BlPet = 0x004, BlHom = 0x008, BlMer = 0x010, BlNpc = 0x080, BlElem = 0x200; // enum bl_type (map.hpp:292-305)

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        string[] what = ["mapname", "mapx", "mapy"];
        for (var i = 0; i < 3; i++)
            if (!st.GetData(2 + i).IsReference)
            {
                h.Log($"script: buildin_getmapxy: {what[i]} value is not a variable.");
                st.PushInt(-1);
                return false;
            }
        var names = new byte[3][];
        for (var i = 0; i < 3; i++) names[i] = st.Vm.Env.Str.GetStr(st.GetData(2 + i).RefId);
        if (!IsStringVar(names[0]))
        {
            h.Log($"script: buildin_getmapxy: {CType.Latin1(names[0])} is not a string variable.");
            st.PushInt(-1);
            return false;
        }
        for (var i = 1; i < 3; i++)
            if (IsStringVar(names[i]))
            {
                h.Log($"script: buildin_getmapxy: {CType.Latin1(names[i])} is a string variable, should be an INT.");
                st.PushInt(-1);
                return false;
            }
        var type = st.GetOptNum(5, BlPc);
        var ctx = NpcCommand.Ctx(st);
        // the references are read before setting (a set can move the stack) and before an NPC lookup that may wait
        long n2 = st.GetData(2).Num, n3 = st.GetData(3).Num, n4 = st.GetData(4).Num;
        RegDb? r2 = st.GetRef(2), r3 = st.GetRef(3), r4 = st.GetRef(4);
        string? map = null;
        int x = 0, y = 0;
        var found = false;
        switch (type)
        {
            case BlPc:
                {
                    // (script_isstring(st, 6) && script_nick2sd(6, sd)) || script_mapid2sd(6, sd)
                    int cid;
                    if (st.HasData(6) && st.IsString(6)) cid = NpcCommand.Nick2Sd(st, h, 6);
                    else cid = NpcCommand.AccountArg(st, h, 6);
                    if (cid != 0 && h.Api!.Player.Get(ctx, cid) is { Ok: true, Value: { } p })
                        (map, x, y, found) = (p.Position.Map, p.Position.X, p.Position.Y, true);
                    break;
                }
            case BlNpc:
                {
                    var npcId = st.Oid;
                    if (st.HasData(6)) npcId = st.IsString(6) ? NpcCommand.NpcByName(st, h, st.GetLatin1(6)) : st.GetNum(6);
                    if (npcId == 0) break;
                    // read on the NPC's map queue; the script waits for it instead of blocking this actor (PRD §5.12)
                    return NpcCommand.Wait(st, h, h.Api!.Npc.GetAsync(ctx, npcId), r => r is { Ok: true, Value: { } nd }
                        ? Store(st, h, names, nd.Map ?? "", nd.X, nd.Y, n2, n3, n4, r2, r3, r4)
                        : NotFound(st));
                }
            case BlPet or BlHom or BlMer or BlElem:
                break;
            default:
                h.Log($"script: buildin_getmapxy: Invalid type {type}.");
                st.PushInt(-1);
                return false;
        }
        return found ? Store(st, h, names, map!, x, y, n2, n3, n4, r2, r3, r4) : NotFound(st);
    }

    private static bool NotFound(ScriptState st)
    {
        st.PushInt(-1); // No object found.
        return true;
    }

    private static bool Store(ScriptState st, INpcScriptHost h, byte[][] names, string map, int x, int y, long n2, long n3, long n4,
        RegDb? r2, RegDb? r3, RegDb? r4)
    {
        var mapBytes = CType.Bytes(map);
        if (mapBytes.Length > 15) mapBytes = mapBytes[..15]; // MAP_NAME_LENGTH
        if (Rid(st, h, names[0], "mapname") is not { } rid0) return false;
        st.Vm.SetRegStr(st, rid0, n2, names[0], mapBytes, r2);
        if (Rid(st, h, names[1], "mapX") is not { } rid1) return false;
        st.Vm.SetRegNum(st, rid1, n3, names[1], x, r3);
        if (Rid(st, h, names[2], "mapY") is not { } rid2) return false;
        st.Vm.SetRegNum(st, rid2, n4, names[2], y, r4);
        st.PushInt(0); // Return Success value
        return true;
    }

    private static bool IsStringVar(byte[] name) => name.Length > 0 && name[^1] == '$';

    /// <summary>not_server_variable(prefix): a player is needed; null (and an error) without one.</summary>
    private static int? Rid(ScriptState st, INpcScriptHost h, byte[] name, string what)
    {
        var prefix = name.Length > 0 ? name[0] : (byte)0;
        if (prefix is (byte)'$' or (byte)'.' or (byte)'\'') return 0;
        if (!st.Vm.Rid2Sd(st, "buildin_getmapxy"))
        {
            h.Log($"buildin_getmapxy: variable '{CType.Latin1(name)}' for {what} is not a server variable, but no player is attached!");
            return null;
        }
        return st.Rid;
    }
}

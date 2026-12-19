// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(npcshopupdate), BUILDIN_FUNC(npcshopdelitem),
// BUILDIN_FUNC(movenpc), BUILDIN_FUNC(callshop),
// BUILDIN_FUNC(unloadnpc) (with npc_read_event_script: the unloaded NPCs no longer run), BUILDIN_FUNC(savepoint),
// BUILDIN_FUNC(unitskilluseid) and BUILDIN_FUNC(unitskillusepos).
// npcshopupdate (script.cpp:24210-24266) works on every shop type and stores the marketshop stock (npc_market_tosql).
// Left out: the "Invalid price in shop" message of a cash/point/item shop is logged as the item message (both InvalidArgument);
// the msg / ignore_range arguments of unitskilluse* are read, msg only fails for a unit that is not a monster.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>npcshopupdate "&lt;name&gt;",&lt;item id&gt;,&lt;price&gt;{,&lt;stock&gt;}</summary>
public sealed class Npcshopupdate : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["npcshopupdate"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var name = st.GetLatin1(2);
        var nameid = st.GetNum(3);
        var price = st.GetNum(4);
        var stock = st.GetOptNum(5, -1);
        if (stock < -1)
        {
            h.Log($"buildin_npcshopupdate: Invalid stock amount in marketshop '{name}'.");
            st.PushInt(0);
            return false;
        }
        var r = h.Api!.Unit.ShopUpdate(NpcCommand.Ctx(st), name, nameid, price, stock);
        switch (r.Code)
        {
            case ResultCode.Ok:
                st.PushInt(1);
                return true;
            case ResultCode.Unavailable:
                h.Log($"buildin_npcshopupdate: Attempt to update empty shop from '{name}'.");
                break;
            case ResultCode.InvalidArgument:
                h.Log($"buildin_npcshopupdate: Item ID {nameid} does not exist.");
                break;
        }
        st.PushInt(0); // Not found.
        return false;
    }
}

/// <summary>callshop "&lt;name&gt;"{,&lt;option&gt;}</summary>
public sealed class Callshop : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["callshop"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid))
        {
            st.PushInt(0);
            return true;
        }
        var name = st.GetLatin1(2);
        var flag = st.GetOptNum(3);
        var r = h.Api!.Unit.CallShop(NpcCommand.Ctx(st), name, flag);
        if (r.Code == ResultCode.NotFound)
        {
            h.Log($"buildin_callshop: Shop [{name}] not found (or NPC is not shop type)");
            st.PushInt(0);
            return false;
        }
        if (r.Code == ResultCode.Unavailable) return false; // a marketshop with nothing in stock (msg 534 sent)
        // sd->state.callshop = 1 for shop and barter NPCs (script.cpp:18192-18194, 18222-18224); a marketshop or cashshop
        // leaves it unset, so the script's end still closes the dialog (script.cpp:10512-10517)
        if (r is { Ok: true, Value: true } && h.Dialog(st) is { } d) d.CallShop = true;
        st.PushInt(1);
        return true;
    }
}

/// <summary>unloadnpc "&lt;npc name&gt;"</summary>
public sealed class Unloadnpc : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["unloadnpc"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var name = st.GetLatin1(2);
        var r = h.Api!.Unit.UnloadNpc(NpcCommand.Ctx(st), name);
        switch (r.Code)
        {
            case ResultCode.Ok:
                if (h is NpcRuntime rt) foreach (var id in r.Value!) rt.Unregister(id); // npc_unload + npc_read_event_script
                return true;
            case ResultCode.InvalidArgument:
                h.Log($"buildin_unloadnpc: You cannot self-unload NPC '{name}'.");
                return false;
            default:
                h.Log($"buildin_unloadnpc: npc '{name}' was not found.");
                return false;
        }
    }
}

/// <summary>savepoint "&lt;map&gt;",&lt;x&gt;,&lt;y&gt;{,{&lt;range x&gt;,&lt;range y&gt;,}&lt;char id&gt;}</summary>
public sealed class Savepoint : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["savepoint"];

    public bool Run(ScriptState st)
    {
        var cidPos = st.LastData > 5 ? 7 : 5;
        if (!st.Vm.CharId2Sd(st, cidPos, "savepoint", out var cid)) return false; // no player attached, report source
        if (CommandApi.Api(st) is not { } api) return true;
        var str = st.GetLatin1(2);
        var x = st.GetNum(3);
        var y = st.GetNum(4);
        int dx = -1, dy = -1;
        if (cidPos == 7) { dx = st.GetNum(5); dy = st.GetNum(6); }
        var r = api.Unit.SavePoint(CommandApi.Context(st, cid), str, x, y, dx, dy);
        if (r.Code == ResultCode.InvalidArgument) st.Vm.Host.Log($"buildin_savepoint: Invalid coordinates {x},{y} at map {str}.");
        return r.Ok;
    }
}

/// <summary>
/// unitskilluseid &lt;unit id&gt;,&lt;skill&gt;,&lt;level&gt;{,&lt;target id&gt;,&lt;casttime&gt;,&lt;cancel&gt;,&lt;Line_ID&gt;,&lt;ignore range&gt;}
/// and unitskillusepos &lt;unit id&gt;,&lt;skill&gt;,&lt;level&gt;,&lt;x&gt;,&lt;y&gt;{,&lt;casttime&gt;,&lt;cancel&gt;,&lt;Line_ID&gt;,&lt;ignore range&gt;}
/// </summary>
public sealed class Unitskilluseid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["unitskilluseid", "unitskillusepos"];

    public bool Run(ScriptState st)
    {
        var pos = st.FuncName == "unitskillusepos";
        var func = $"buildin_{st.FuncName}";
        if (CommandApi.Api(st) is not { } api) return true;
        var ctx = st.Vm.Host.Context(st);
        var isName = st.IsString(3);
        var skill = isName ? st.GetLatin1(3) : st.GetNum(3).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!isName && st.GetNum(3) <= 0) // skill_get_index; unknown skills come back as InvalidArgument
        {
            st.Vm.Host.Log(isName ? $"{func}: Invalid skill name {skill}." : $"{func}: Invalid skill ID {skill}.");
            return false;
        }
        var lv = st.GetNum(4);
        var a = pos ? 7 : 6; // the casttime argument
        int target = 0, x = 0, y = 0;
        if (pos) { x = st.GetNum(5); y = st.GetNum(6); }
        var casttime = st.HasData(a) ? st.GetNum(a) : 0;
        var cancel = st.HasData(a + 1) ? (st.GetNum(a + 1) > 0 ? 1 : 0) : -1; // skill_get_castcancel
        var msgId = st.HasData(a + 2) ? st.GetNum(a + 2) : 0;
        var unitId = UnitCommand.Rid2Bl(st, 2);
        if (!pos) target = st.HasData(5) ? st.GetNum(5) : unitId;
        if (unitId == 0) return true; // script_rid2bl: no unit
        if (msgId > 0 && api.Unit.GetData(ctx, unitId) is not { Ok: true, Value.Kind: UnitKind.Monster })
        {
            st.Vm.Host.Log($"buildin_unitskilluseid: Msg can only be used for monster.");
            return false;
        }
        var r = pos ? api.Unit.SkillUsePos(ctx, unitId, skill, lv, x, y, casttime, cancel)
                    : api.Unit.SkillUseId(ctx, unitId, skill, lv, target, casttime, cancel);
        if (r.Code == ResultCode.InvalidArgument)
        {
            st.Vm.Host.Log(isName ? $"{func}: Invalid skill name {skill}." : $"{func}: Invalid skill ID {skill}.");
            return false;
        }
        return true;
    }
}

/// <summary>npcshopdelitem "&lt;name&gt;",&lt;item id&gt;{,&lt;item id&gt;{,...}}</summary>
public sealed class Npcshopdelitem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["npcshopdelitem"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var name = st.GetLatin1(2);
        var ids = new List<int>();
        for (var i = 3; i <= st.LastData; i++) ids.Add(st.GetNum(i)); // amount = script_lastdata(st)-2
        var r = h.Api!.Unit.ShopDelete(NpcCommand.Ctx(st), name, ids);
        st.PushInt(r.Ok ? 1 : 0); // Not found: 0
        return true;
    }
}

/// <summary>movenpc "&lt;NPC name&gt;",&lt;x&gt;,&lt;y&gt;{,&lt;dir&gt;}</summary>
public sealed class Movenpc : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["movenpc"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var name = st.GetLatin1(2);
        var x = st.GetNum(3);
        var y = st.GetNum(4);
        var dir = st.GetOptNum(5, -1);
        if (h.Api!.Unit.MoveNpc(NpcCommand.Ctx(st), name, x, y, dir).Code == ResultCode.NotFound)
        {
            h.Log($"script: movenpc: NPC with ID '{name}' was not found!");
            return false; // return -1 (not SCRIPT_CMD_SUCCESS)
        }
        return true;
    }
}

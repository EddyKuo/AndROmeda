// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(rid2name) 18893-18916,
// BUILDIN_FUNC(getunittype) 19032-19060, BUILDIN_FUNC(message) 16170-16183, BUILDIN_FUNC(getsavepoint) 16412-16433,
// BUILDIN_FUNC(getitemslots) 14743-14753, BUILDIN_FUNC(mesitemicon) 27797-27835 with
// ItemDatabase::create_item_icon_for_mes (src/map/itemdb.cpp:1450-1476), BUILDIN_FUNC(getbrokenid) 9422-9446,
// BUILDIN_FUNC(repair) 9452-9476, BUILDIN_FUNC(repairall) 9481-9505 and BUILDIN_FUNC(setbattleflag) 17011-17047.
// setbattleflag's mob_reload: the monster exp is computed again (MobDb.ReloadRates); drop rates are read at each drop.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>rid2name(&lt;rid&gt;)</summary>
public sealed class Rid2name : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["rid2name"];

    public bool Run(ScriptState st)
    {
        var rid = st.GetNum(2);
        if (CommandApi.Api(st) is not { } api) { st.PushConstStr([]); return true; }
        if (api.Unit.Identify(st.Vm.Host.Context(st), rid) is { Ok: true, Value: { } u })
            st.PushStr(Encoding.Latin1.GetBytes(u.Name));
        else
        {
            st.Vm.Host.Log("buildin_rid2name: invalid RID");
            st.PushConstStr("(null)"u8.ToArray());
        }
        return true;
    }
}

/// <summary>getunittype &lt;unit id&gt;</summary>
public sealed class Getunittype : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getunittype"];

    public bool Run(ScriptState st)
    {
        var unitId = UnitCommand.Rid2Bl(st, 2);
        if (unitId == 0 || CommandApi.Api(st) is not { } api || api.Unit.Identify(st.Vm.Host.Context(st), unitId) is not { Ok: true, Value: { } u })
        {
            st.PushInt(-1);
            return false;
        }
        st.PushInt(u.Type); // BL_PC, BL_NPC, BL_PET, BL_MOB, BL_HOM, BL_MER or BL_ELEM
        return true;
    }
}

/// <summary>message "&lt;character name&gt;","&lt;message&gt;"</summary>
public sealed class Message : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["message"];

    public bool Run(ScriptState st)
    {
        var player = st.GetLatin1(2);
        var msg = st.GetLatin1(3);
        if (CommandApi.Api(st) is { } api) api.Unit.DisplayMessage(st.Vm.Host.Context(st), player, msg); // nobody of that name: nothing
        return true;
    }
}

/// <summary>getsavepoint(&lt;information type&gt;{,&lt;char_id&gt;})</summary>
public sealed class Getsavepoint : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getsavepoint"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_getsavepoint", out var cid) || CommandApi.Api(st) is not { } api
            || api.Player.Get(CommandApi.Context(st, cid), cid) is not { Ok: true, Value: { } p })
        {
            st.PushInt(0);
            return true;
        }
        switch (st.GetNum(2))
        {
            case 0: st.PushStr(Encoding.Latin1.GetBytes(p.SavePoint.Map)); break;
            case 1: st.PushInt(p.SavePoint.X); break;
            case 2: st.PushInt(p.SavePoint.Y); break;
            default: st.PushInt(0); break;
        }
        return true;
    }
}

/// <summary>getitemslots(&lt;item ID&gt;)</summary>
public sealed class Getitemslots : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getitemslots"];

    public bool Run(ScriptState st)
    {
        var itemId = st.GetNum(2);
        st.PushInt(CommandApi.Api(st) is { } api && api.Unit.ItemDetail(st.Vm.Host.Context(st), itemId) is { Ok: true, Value: { } d } ? d.Slots : -1);
        return true;
    }
}

/// <summary>mesitemicon(&lt;item id&gt;|"&lt;item name&gt;"{,"&lt;display name&gt;"})</summary>
public sealed class Mesitemicon : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["mesitemicon"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) { st.PushConstStr([]); return true; }
        var id = ItemLookup.IdArg(st, api, 2, out var text);
        var ctx = st.Vm.Host.Context(st);
        if (id <= 0 || api.Unit.ItemDetail(ctx, id) is not { Ok: true, Value: { } d })
        {
            st.Vm.Host.Log(st.IsString(2) ? $"buildin_mesitemicon: Item \"{text}\" does not exist." : $"buildin_mesitemicon: Item ID {text} does not exist.");
            st.PushConstStr([]);
            return false;
        }
        byte[]? name = st.HasData(3) ? st.GetStr(3) : null;
        int Flag(string n, int def) => api.World.BattleFlag(ctx, n) is { Ok: true } r ? r.Value : def;
        // feature.mesitemicon (battle.cpp default 1; PACKETVER 20260219 >= 20230302 keeps it)
        if (Flag("feature.mesitemicon", 1) == 0)
        {
            st.PushStr(name is not null && Flag("feature.mesitemicon_dbname", 0) == 0 ? name : Encoding.Latin1.GetBytes(d.Name));
            return true;
        }
        st.PushStr(Encoding.Latin1.GetBytes($"^i[{d.Id}]"));
        return true;
    }
}

/// <summary>getbrokenid(&lt;number&gt;{,&lt;char_id&gt;})</summary>
public sealed class Getbrokenid : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getbrokenid"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_getbrokenid", out var cid) || CommandApi.Api(st) is not { } api)
        {
            st.PushInt(0);
            return false;
        }
        var r = api.Unit.BrokenItem(CommandApi.Context(st, cid), st.GetNum(2));
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}

/// <summary>repair &lt;broken item number&gt;{,&lt;char_id&gt;}</summary>
public sealed class Repair : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["repair"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_repair", out var cid) || CommandApi.Api(st) is not { } api) return false;
        api.Unit.Repair(CommandApi.Context(st, cid), st.GetNum(2)); // no such broken item: nothing
        return true;
    }
}

/// <summary>repairall {&lt;char_id&gt;}</summary>
public sealed class Repairall : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["repairall"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_repairall", out var cid) || CommandApi.Api(st) is not { } api) return false;
        api.Unit.RepairAll(CommandApi.Context(st, cid));
        return true;
    }
}

/// <summary>setbattleflag "&lt;battle flag&gt;",&lt;value&gt;{,&lt;reload&gt;}</summary>
public sealed class Setbattleflag : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setbattleflag"];

    public bool Run(ScriptState st)
    {
        var flag = st.GetLatin1(2);
        var value = st.GetLatin1(3); // HACK: Retrieve number as string (auto-converted) for battle_set_value
        if (CommandApi.Api(st) is not { } api) return true;
        if (api.Unit.SetBattleFlag(st.Vm.Host.Context(st), flag, value, st.HasData(4) && st.GetNum(4) != 0).Code == ResultCode.NotFound)
            st.Vm.Host.Log($"buildin_setbattleflag: unknown battle_config flag '{flag}'");
        else
            st.Vm.Host.Log($"buildin_setbattleflag: battle_config flag '{flag}' is now set to '{value}'.");
        return true;
    }
}

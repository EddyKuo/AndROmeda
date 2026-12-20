// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(consumeitem) 23351-23411,
// checkoption 10526-10539, checkcart 10623-10635, checkfalcon 10668-10680, checkriding 10708-10720, checkwug 10746-10758,
// checkmadogear 10765-10777, checkdragon 22803-22813, ismounting 22857-22867, setmounting 22869-22896 (the pc_is* macros of pc.hpp:1181-1212 and
// e_option of status.hpp:3023-3063), setunittitle 19944-19964 and unitwarp 20075-20101.
// These run in item scripts too (the subject is the item's player), so they use the host's Game API, not an NPC host.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>consumeitem &lt;item id&gt;{,&lt;char id&gt;}; consumeitem "&lt;item name&gt;"{,&lt;char id&gt;}</summary>
public sealed class Consumeitem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["consumeitem"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 3, "buildin_consumeitem", out var cid) || CommandApi.Api(st) is not { } api) return false;
        var id = ItemLookup.IdArg(st, api, 2, out var text);
        if (id <= 0)
        {
            st.Vm.Host.Log($"buildin_consumeitem: Nonexistant item {text} requested.");
            return false;
        }
        var r = api.Unit.ConsumeItem(CommandApi.Context(st, cid), id);
        if (r.Code == ResultCode.NotFound)
        {
            st.Vm.Host.Log($"buildin_consumeitem: Nonexistant item {text} requested.");
            return false;
        }
        return true;
    }
}

/// <summary>
/// checkoption(&lt;option&gt;{,&lt;char id&gt;}), checkcart / checkfalcon / checkriding / checkwug / checkmadogear /
/// checkdragon / ismounting({&lt;char id&gt;}): 1 or 0.
/// </summary>
public sealed class Checkoption : IScriptCommand
{
    // e_option (status.hpp:3023-3063)
    private const int OptionFalcon = 0x10, OptionRiding = 0x20, OptionWug = 0x00100000, OptionWugRider = 0x00200000,
        OptionMadogear = 0x00400000, OptionDragon = 0x00080000 | 0x00800000 | 0x01000000 | 0x02000000 | 0x04000000;

    public IReadOnlyList<string> Names { get; } =
        ["checkoption", "checkcart", "checkfalcon", "checkriding", "checkwug", "checkmadogear", "checkdragon", "ismounting"];

    public bool Run(ScriptState st)
    {
        var name = st.FuncName;
        var loc = name == "checkoption" ? 3 : 2;
        if (!st.Vm.CharId2Sd(st, loc, $"buildin_{name}", out var cid) || CommandApi.Api(st) is not { } api) return false;
        if (api.Unit.Options(CommandApi.Context(st, cid)) is not { Ok: true, Value: { } o }) return false;
        var on = name switch
        {
            "checkoption" => (o.Option & st.GetNum(2)) != 0,
            "checkcart" => o.Cart, // pc_iscarton (NEW_CARTS: SC_PUSH_CART)
            "checkfalcon" => (o.Option & OptionFalcon) != 0,
            "checkriding" => (o.Option & OptionRiding) != 0,
            "checkwug" => (o.Option & (OptionWug | OptionWugRider)) != 0, // pc_iswug || pc_isridingwug
            "checkmadogear" => (o.Option & OptionMadogear) != 0,
            "checkdragon" => (o.Option & OptionDragon) != 0,
            _ => o.Mounting, // ismounting: SC_ALL_RIDING
        };
        st.PushInt(on ? 1 : 0);
        return true;
    }
}

/// <summary>setmounting({&lt;char id&gt;}): the all-jobs mount on or off; 1, or 0 when the player cannot mount.</summary>
public sealed class Setmounting : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setmounting"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_setmounting", out var cid) || CommandApi.Api(st) is not { } api) return false;
        st.PushInt(api.Skill.SetMounting(CommandApi.Context(st, cid)) is { Ok: true, Value: true } ? 1 : 0);
        return true;
    }
}

/// <summary>setunittitle &lt;GID&gt;,&lt;title&gt;</summary>
public sealed class Setunittitle : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setunittitle"];

    public bool Run(ScriptState st)
    {
        var gid = st.GetNum(2);
        var title = st.GetLatin1(3);
        if (CommandApi.Api(st) is not { } api) return false;
        if (gid == 0 || api.Unit.SetTitle(st.Vm.Host.Context(st), gid, title).Code == ResultCode.NotFound)
        {
            st.Vm.Host.Log($"buildin_setunittitle: Unable to find object with given game ID {gid}!");
            return false;
        }
        return true;
    }
}

/// <summary>unitwarp &lt;unit id&gt;,"&lt;map name&gt;",&lt;x&gt;,&lt;y&gt; (map "this": the unit's own map)</summary>
public sealed class Unitwarp : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["unitwarp"];

    public bool Run(ScriptState st)
    {
        var mapName = st.GetLatin1(3);
        var x = (short)st.GetNum(4);
        var y = (short)st.GetNum(5);
        var unitId = UnitCommand.Rid2Bl(st, 2); // 0: the attached player (script_rid2bl)
        if (CommandApi.Api(st) is not { } api || unitId == 0 && (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid)))
        {
            st.PushInt(0);
            return true;
        }
        var r = api.Unit.Warp(st.Vm.Host.Context(st), unitId, mapName == "this" ? null : mapName, x, y);
        // map_idx < 0 or no unit: 0, as rathena pushes; a monster or NPC sent to another map is not done here (1)
        st.PushInt(r.Ok ? r.Value : r.Code == ResultCode.Unavailable ? 1 : 0);
        return true;
    }
}

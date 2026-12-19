// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(getgroupitem) 23225-23244 (item groups:
// Core Data/ItemGroupDb.cs GiveGroup), getequipweaponlv 9598-9633, getequiparmorlv 9635-9672 and getnameditem
// 8085-8141. The worn item comes from Market.GetEquip, its levels from Unit.ItemDetail; in an item script with no slot
// (EQI_COMPOUND_ON) the item being run is current_equip_item_index.
// Left out: getnameditem goes through Unit.GiveItem (getitem2's loop), which also tells the client when the item does
// not fit (clif_additem); rathena's getnameditem only pushes 0 then.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getgroupitem(&lt;group id&gt;{,&lt;identify&gt;{,&lt;char_id&gt;}})</summary>
public sealed class Getgroupitem : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getgroupitem"];

    public bool Run(ScriptState st)
    {
        var groupId = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 4, "buildin_getgroupitem", out var cid) || CommandApi.Api(st) is not { } api) return false;
        var identify = st.HasData(3) && st.GetNum(3) != 0;
        if (api.Unit.GiveItemGroup(CommandApi.Context(st, cid), groupId, identify).Code == ResultCode.NotFound)
        {
            st.Vm.Host.Log($"buildin_getgroupitem: Invalid group id '{groupId}' specified.");
            return false;
        }
        return true;
    }
}

/// <summary>getequipweaponlv({&lt;equipment slot&gt;{,&lt;char_id&gt;}}); getequiparmorlv(...)</summary>
public sealed class Getequipweaponlv : IScriptCommand
{
    private const int EqiCompoundOn = -1, ItWeapon = 5, ItArmor = 4;

    public IReadOnlyList<string> Names { get; } = ["getequipweaponlv", "getequiparmorlv"];

    public bool Run(ScriptState st)
    {
        var name = st.FuncName;
        var num = st.GetOptNum(2, EqiCompoundOn);
        if (!st.Vm.CharId2Sd(st, 3, $"buildin_{name}", out var cid) || CommandApi.Api(st) is not { } api)
        {
            st.PushInt(0);
            return false;
        }
        int itemId;
        if (num == EqiCompoundOn)
        {
            if (st.Vm.Host is not IItemScriptHost { Item.HasEquip: true } h)
            {
                st.PushInt(0); // current_equip_item_index == -1
                return false;
            }
            itemId = h.Item.EquipItemId;
        }
        else if (num >= 0 && num < Getequipid.EqiMax)
            itemId = api.Market.GetEquip(CommandApi.Context(st, cid), num) is { Ok: true, Value: { } e } ? e.ItemId : 0;
        else if (name == "getequiparmorlv")
        {
            st.Vm.Host.Log($"buildin_getequiparmorlv: unsupported equip index {num}.");
            st.PushInt(0);
            return false;
        }
        else itemId = 0;
        var weapon = name == "getequipweaponlv";
        var level = 0;
        if (itemId != 0 && api.Unit.ItemDetail(st.Vm.Host.Context(st), itemId) is { Ok: true, Value: { } d })
            level = weapon ? (d.Type == ItWeapon ? d.WeaponLevel : 0) : (d.Type == ItArmor ? d.ArmorLevel : 0);
        st.PushInt(level);
        return true;
    }
}

/// <summary>getnameditem(&lt;item id&gt;,"&lt;name to inscribe&gt;"|&lt;char id&gt;): 1 when given.</summary>
public sealed class Getnameditem : IScriptCommand
{
    private const int Card0Create = 0x00FE; // itemdb.hpp:34

    public IReadOnlyList<string> Names { get; } = ["getnameditem"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_getnameditem") || CommandApi.Api(st) is not { } api)
        {
            st.PushInt(0); // Player not attached!
            return true;
        }
        var ctx = st.Vm.Host.Context(st);
        var nameId = ItemLookup.IdArg(st, api, 2, out _);
        if (nameId <= 0 || api.Unit.ItemDetail(ctx, nameId) is not { Ok: true })
        {
            st.PushInt(0);
            return true;
        }
        PlayerInfo? tsd = st.IsString(3)
            ? (api.Player.GetByName(ctx, st.GetLatin1(3)) is { Ok: true, Value: { } n } ? n : null)
            : (api.Player.Get(ctx, st.GetNum(3)) is { Ok: true, Value: { } c } ? c : null);
        if (tsd is null)
        {
            st.PushInt(0); // Failed
            return true;
        }
        // card[0] = CARD0_CREATE, card[2..3] = the char id's two words (GetWord)
        var details = new ItemDetails(1, 0, 0, Card0Create, 0, tsd.CharId & 0xFFFF, (tsd.CharId >> 16) & 0xFFFF);
        st.PushInt(api.Unit.GiveItem(CommandApi.Context(st, st.Rid), new ItemGrant(nameId, 1, details)).Ok ? 1 : 0);
        return true;
    }
}

// The stylist window (openstylist, @stylist): hair style and colours, clothes colour and headgear bought with zeny and
// items from db/stylist.yml (Data/StylistDb.cs).
// Ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0: clif_ui_open OUT_UI_STYLIST 21961-21998,
// clif_stylist_response 22845-22858, clif_parse_stylist_buy_sub 22860-22955, clif_parse_stylist_buy 22957-23009 (the
// PACKETVER >= 20231220 branch: a body style is refused), clif_parse_stylist_close 23011-23015; BUILDIN_FUNC(openstylist)
// script.cpp:26879-26900 (feature.stylist, battle.cpp:8887).
// Differences on purpose: a buy without the window open is refused (rathena does not check state.stylist_open; the
// client only sends it while the window is open). Each look is paid and changed in one transaction (EconomyWrite, PRD
// §3.2 #8); as in rathena the looks before a failed one stay bought. The headgear mail is written in the same
// transaction as the payment (rathena: intif_Mail_send after it).
// Left out: log_pick_pc / log_zeny (LOG_TYPE_OTHER).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>What one CZ_REQ_STYLE_CHANGE(2) asks for: client indexes per look, 0 = unchanged.</summary>
public readonly record struct StyleRequest(int HeadPalette, int HeadStyle, int BodyPalette, int TopAccessory, int MidAccessory,
    int BottomAccessory, int BodyStyle = 0);

public static class Stylist
{
    /// <summary>out_ui_type OUT_UI_STYLIST (clif.hpp:1417).</summary>
    public const sbyte OutUiStylist = 1;

    private sealed class State
    {
        public bool Open;
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, State> States = new();

    /// <summary>sd->state.stylist_open.</summary>
    public static bool IsOpen(Player p) => States.TryGetValue(p, out var s) && s.Open;

    /// <summary>battle_config.feature_stylist (default 1).</summary>
    public static bool Enabled(GameData data) => data.Battle.Get("feature.stylist", 1) != 0;

    /// <summary>clif_ui_open(sd, OUT_UI_STYLIST, 0): sets state.stylist_open.</summary>
    public static void Open(Player p)
    {
        States.GetOrCreateValue(p).Open = true;
        p.Send(new ZcUiOpen { UiType = OutUiStylist, Data = 0 });
    }

    /// <summary>clif_parse_stylist_close.</summary>
    public static void Close(Player p)
    {
        if (States.TryGetValue(p, out var s)) s.Open = false;
    }

    /// <summary>clif_stylist_response: success closes the window.</summary>
    private static bool Response(Player p, bool failed)
    {
        p.Send(new ZcStyleChangeRes { Flag = (sbyte)(failed ? 1 : 0) });
        if (!failed) Close(p);
        return !failed;
    }

    /// <summary>clif_parse_stylist_buy: the looks in rathena's order; stops at the first that fails. True on success.</summary>
    public static bool Buy(GameWorld world, Player p, StyleRequest r, long nowSeconds)
    {
        if (!IsOpen(p)) return false;
        if (r.HeadPalette != 0 && !BuySub(world, p, PlayerLook.LookHairColor, r.HeadPalette, nowSeconds)) return Response(p, true);
        if (r.HeadStyle != 0 && !BuySub(world, p, PlayerLook.LookHair, r.HeadStyle, nowSeconds)) return Response(p, true);
        if (r.BodyPalette != 0 && !BuySub(world, p, PlayerLook.LookClothesColor, r.BodyPalette, nowSeconds)) return Response(p, true);
        if (r.TopAccessory != 0 && !BuySub(world, p, PlayerLook.LookHeadTop, r.TopAccessory, nowSeconds)) return Response(p, true);
        if (r.MidAccessory != 0 && !BuySub(world, p, PlayerLook.LookHeadMid, r.MidAccessory, nowSeconds)) return Response(p, true);
        if (r.BottomAccessory != 0 && !BuySub(world, p, PlayerLook.LookHeadBottom, r.BottomAccessory, nowSeconds)) return Response(p, true);
        if (r.BodyStyle != 0) return Response(p, true); // PACKETVER >= 20231220: unsupported for now, job specific
        return Response(p, false);
    }

    /// <summary>clif_parse_stylist_buy_sub: checks the costs, then pays and changes the look (or mails the headgear).</summary>
    private static bool BuySub(GameWorld world, Player p, int look, int index, long nowSeconds)
    {
        var data = world.Data;
        if (data.Stylist.Find(look, (short)index) is not { } entry) return false;
        var doram = data.Jobs.Get(p.Character.Class) is { } job && (job.MapId & JobDb.FirstMask) == JobDb.MapIdSummoner;
        if ((doram ? entry.Doram : entry.Human) is not { } costs) return false;
        if (p.Character.Zeny < costs.Price) return false;

        InventoryItem? pay = null;
        if (costs.RequiredItem != 0)
        {
            // No other option than the item, or the box that contains it
            pay = ItemEnchant.Search(p, costs.RequiredItem);
            if (pay is null && (costs.RequiredItemBox == 0 || (pay = ItemEnchant.Search(p, costs.RequiredItemBox)) is null)) return false;
        }
        else if (costs.RequiredItemBox != 0)
            return false; // rathena searches item 0 here: an empty slot, which pc_delitem refuses

        MarketWrites? mails = null;
        if (look is PlayerLook.LookHeadBottom or PlayerLook.LookHeadMid or PlayerLook.LookHeadTop)
        {
            mails = new MarketWrites();
            mails.NewMails.Add(new MailMessage
            {
                SendName = "Styling Shop", SendId = 0, DestName = p.Character.Name, DestId = p.CharId,
                Title = "<MSG>2949</MSG>"u8.ToArray(), Body = "<MSG>2950</MSG>"u8.ToArray(),
                Time = nowSeconds, Status = MailStatus.New, Zeny = 0, Type = Mail.InboxNormal,
                Items = [new InventoryItem { NameId = entry.Value, Amount = 1, Identify = true }],
            });
        }
        var ok = Economy.EconomyWrite.Run(world, p, () =>
        {
            if (pay is not null && !InventoryOps.Delete(p, data, pay.Index, 1)) return false;
            if (costs.Price > 0) Status.Experience.PayZeny(p, (int)costs.Price);
            if (mails is null) PlayerLook.Change(p, data, look, entry.Value);
            return true;
        }, mails);
        if (!ok) return false;
        if (mails is not null) Mail.NewMail(world, p); // intif_parse_Mail_new: the receiver is online
        return true;
    }
}

// NPCs from the Renewal files: placement (M3-2), clicking and talking (M3-1), warps and shops.
using System.Text;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;
using RoServer.Scripting.Rathena;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection3.Name)]
public sealed class NpcTests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BitConverter.ToUInt16(p, 0);

    private Npc FindNpc(string map, string exName) =>
        f.Server.World.Npcs.OnMap(map).Single(n => n.ExName == exName);

    /// <summary>
    /// map_data.npc[] of prontera as rathena 1c33058 lists it with "@mapinfo 2 prontera" (live batches 36 and 38, 166 NPCs,
    /// by cell): map_addnpc at start, then OnInit's unloadnpc of the three mailboxes and the two Rebellion shops through
    /// npc_remove_map's swap (npc.cpp:3419-3437). ro_server also has its greeter (content, after OnInit: at the end).
    /// </summary>
    // With ro_server's own fourth-job NPC (160,38; data/import/npc/fourth_job_tw.*) in it. An unload fills the hole with the
    // list's last NPC, as in rAthena, so one more NPC moves some others. With its two files taken away the list was the one
    // captured from rAthena, 166 NPCs in the same order (checked 2026-12-26; the captured list is in this file's history).
    private const string PronteraRathenaOrder =
        "107,215 120,267 133,183 134,221 156,22 177,221 179,184 192,267 204,192 208,154 22,203 237,317 "
        + "289,203 42,67 45,346 73,100 74,90 84,89 263,279 50,293 156,358 50,228 272,108 174,328 "
        + "90,115 69,351 82,108 121,77 121,72 150,331 271,68 155,40 155,42 155,44 155,46 155,48 "
        + "45,67 164,304 248,212 73,134 104,49 64,125 58,182 113,42 105,87 248,153 48,58 218,218 "
        + "220,218 218,120 216,120 148,49 246,62 232,318 55,350 41,337 30,337 299,379 126,335 167,281 "
        + "144,301 66,111 93,330 247,129 165,232 260,354 262,353 124,297 113,294 197,188 269,326 223,82 "
        + "160,38 157,187 163,53 275,86 150,186 228,279 150,326 148,326 140,304 163,204 140,181 202,122 "
        + "109,161 147,305 155,190 146,194 143,203 167,203 165,194 143,181 183,333 146,181 72,352 78,354 "
        + "73,357 78,357 66,358 149,181 152,181 155,181 158,181 140,184 143,184 146,184 149,184 152,184 "
        + "155,184 158,184 123,83 223,99 229,104 47,339 101,288 54,240 106,116 160,133 114,77 52,344 "
        + "154,187 282,208 29,200 160,29 159,326 143,87 145,87 168,228 137,125 80,106 165,89 149,202 "
        + "88,113 216,70 150,191 78,150 210,209 218,211 130,213 125,208 163,178 178,244 123,102 73,140 "
        + "156,212 138,183 124,76 170,125 168,125 164,125 147,125 152,326 161,331 271,70 151,29 269,69 "
        + "269,73 68,68 137,223 141,97 140,331 146,218 155,49 29,207 282,200 146,89 165,60";

    [Fact]
    public void PronteraNpcsAreInRathenasOrderAfterTheOnInitUnloads()
    {
        var expected = PronteraRathenaOrder.Split(' ').Select(c => c.Split(',')).Select(c => (int.Parse(c[0]), int.Parse(c[1]))).ToList();
        var set = expected.ToHashSet();
        Assert.Equal(167, set.Count);
        // the registry's list when the server started listening (what @mapinfo 2 shows before the map is loaded and what
        // the load places, MapInstance.PlaceNpcs); other tests load and unload NPCs on prontera afterwards. The C#
        // greeter comes after OnInit, at the end.
        var start = f.PronteraNpcsAtStart;
        Assert.Equal(expected, start.Take(167).ToList());
        Assert.Equal((153, 188), start[167]);
        Assert.Equal(168, start.Count);
    }

    [Theory]
    [InlineData("prontera")]
    [InlineData("prt_fild08")]
    public async Task PlacedNpcsMatchTheScriptCheckCounts(string mapName)
    {
        var npcs = f.Server.Npcs!;
        // OnInit scripts unload some NPCs at start (buildin_unloadnpc, script.cpp:25658-25678, also takes the
        // duplicates): RodexMailBoxInit unloads MailBox when PACKETVER >= 20150513 (npc/other/mail.txt:142-150; the
        // Mailbox#prt duplicates at mail.txt:56-58) and Barter_Init the Rebellion sellers when feature.barter is on
        // (npc/re/merchants/Dealer_Update.txt:13-36; prontera shops at npc/re/merchants/shops.txt:171-172).
        string[] unloadedAtStart = ["Mailbox#prt", "Mailbox#2prt", "Mailbox#3prt", "Rebellion Accessories", "Rebellion Weapons"];
        var defs = npcs.Definitions.Where(d => d.Counted && d.Map == mapName && d.Kind != NpcKind.Monster
            && !unloadedAtStart.Contains(d.ExName)).ToList();
        int warps = defs.Count(d => d.Effective == NpcKind.Warp),
            scripts = defs.Count(d => d.Effective == NpcKind.Script),
            shops = defs.Count(d => d.Effective == NpcKind.Shop && (d.Source ?? d).Type == "shop");
        var disabled = npcs.Report.Disabled.Select(d => (d.File, d.Line)).ToHashSet();
        var enabled = defs.Count(d => d.Effective == NpcKind.Script && !disabled.Contains((d.File, d.Line)));

        var map = f.Server.World.Map(mapName);
        // C# content NPCs (Source "content:...", ContentTests) are not in the NPC files
        var placed = await map!.Actor.Ask(() => map.Npcs.Where(n => !n.Spawn.Source.StartsWith("content:", StringComparison.Ordinal))
            .GroupBy(n => n.Subtype).ToDictionary(g => g.Key, g => g.Count()));
        Assert.Equal(warps, placed.GetValueOrDefault(NpcSubtype.Warp));
        Assert.Equal(scripts, placed.GetValueOrDefault(NpcSubtype.Script));
        Assert.Equal(shops, placed.GetValueOrDefault(NpcSubtype.Shop));
        Assert.Equal(enabled, await map.Actor.Ask(() => map.Npcs.Count(n => n.Subtype == NpcSubtype.Script && npcs.Runtime.Npc(n.Id) is not null)));
        Assert.True(warps > 0);
    }

    [Fact]
    public async Task TalkToSmileAssistanceThenYuNa()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var smile = FindNpc("prontera", "Smile Assistance#prt");
        var yuna = FindNpc("prontera", "YuNa#pront");

        // the NPCs around are sent on entering
        await c.Map!.DrainAsync(0.5);
        var seen = c.Map.Received.Where(p => Id(p) == ZcNotifyStandentry.PacketId).Select(p => ZcNotifyStandentry.Decode(p)).ToList();
        var shown = seen.Single(e => e.Aid == (uint)smile.Id);
        Assert.Equal(92, shown.Job);
        Assert.Equal(0x6, shown.Objecttype);
        Assert.Equal("Smile Assistance#prt", Encoding.Latin1.GetString(shown.UnitName).TrimEnd('\0')); // nd->name; the client hides the # part

        // Smile Assistance: mes, next, select -> cancel
        await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)smile.Id, Type = 1 });
        var say = ZcSayDialog.Decode(await c.Map.ExpectAsync(ZcSayDialog.PacketId));
        Assert.Equal((uint)smile.Id, say.NpcId);
        Assert.Equal("[Smile Girl]", Encoding.Latin1.GetString(say.Message).TrimEnd('\0'));
        await c.Map.ExpectAsync(ZcWaitDialog.PacketId);
        await c.Map.SendAsync(new CzReqNextScript { NpcId = (uint)smile.Id });
        var menu = ZcMenuList.Decode(await c.Map.ExpectAsync(ZcMenuList.PacketId));
        Assert.EndsWith(":Quit", Encoding.Latin1.GetString(menu.Menu).TrimEnd('\0'));
        await c.Map.SendAsync(new CzChooseMenu { NpcId = (uint)smile.Id, Choice = 255 });

        // YuNa answers: five pages, then close
        await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)yuna.Id, Type = 1 });
        var first = ZcSayDialog.Decode(await c.Map.ExpectAsync(ZcSayDialog.PacketId));
        Assert.Equal((uint)yuna.Id, first.NpcId);
        Assert.Equal("[YuNa]", Encoding.Latin1.GetString(first.Message).TrimEnd('\0'));
        var pages = 0;
        while (true)
        {
            var p = await c.Map.NextAsync(TimeSpan.FromSeconds(5)) ?? throw new TimeoutException("no dialog step");
            if (Id(p) == ZcWaitDialog.PacketId)
            {
                pages++;
                await c.Map.SendAsync(new CzReqNextScript { NpcId = (uint)yuna.Id });
            }
            else if (Id(p) == ZcCloseDialog.PacketId) break;
        }
        Assert.Equal(5, pages);
        await c.Map.SendAsync(new CzCloseDialog { NpcId = (uint)yuna.Id });
        await WaitUntil(() => !f.Server.Npcs!.Runtime.IsBusy((int)c.CharList!.Characters[0].Gid));
    }

    [Fact]
    public async Task ClickingWhileTalkingIsBusyAndFarNpcsDoNotAnswer()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var yuna = FindNpc("prontera", "YuNa#pront");
        var guard = FindNpc("prontera", "Guard#2pront"); // 223,99: out of reach

        await c.Map!.SendAsync(new CzContactnpc { NpcId = (uint)guard.Id, Type = 1 });
        await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)yuna.Id, Type = 1 });
        var say = ZcSayDialog.Decode(await c.Map.ExpectAsync(ZcSayDialog.PacketId));
        Assert.Equal((uint)yuna.Id, say.NpcId); // the guard said nothing
        await c.Map.ExpectAsync(ZcWaitDialog.PacketId);

        await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)yuna.Id, Type = 1 });
        var msg = ZcMsg.Decode(await c.Map.ExpectAsync(ZcMsg.PacketId));
        Assert.Equal(NpcClick.MsiBusy, msg.MsgId);

        // finish the dialog with the script's own buttons
        while (true)
        {
            var p = await c.Map.NextAsync(TimeSpan.FromSeconds(5));
            if (p is null) { await c.Map.SendAsync(new CzReqNextScript { NpcId = (uint)yuna.Id }); continue; }
            if (Id(p) == ZcWaitDialog.PacketId) await c.Map.SendAsync(new CzReqNextScript { NpcId = (uint)yuna.Id });
            else if (Id(p) == ZcCloseDialog.PacketId) break;
        }
        await c.Map.SendAsync(new CzCloseDialog { NpcId = (uint)yuna.Id });
    }

    [Fact]
    public async Task StandingOnAWarpMovesThePlayer()
    {
        // prontera,156,22,0 warp prt_fild08,170,375 (npc/re/warps/cities/prontera.txt)
        var warp = f.Server.World.Npcs.OnMap("prontera").First(n => n.Subtype == NpcSubtype.Warp && n.Spawn.WarpMap == "prt_fild08" && n.Y < 40);
        var user = await f.NewAccountWithCharAsync("prontera", warp.X, warp.Y);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var mv = ZcNpcackMapmove.Decode(await c.Map!.ExpectAsync(ZcNpcackMapmove.PacketId));
        Assert.Equal("prt_fild08.gat", Encoding.Latin1.GetString(mv.MapName).TrimEnd('\0'));
        Assert.Equal((warp.Spawn.WarpX, warp.Spawn.WarpY), ((int)mv.X, (int)mv.Y));
    }

    [Fact]
    public async Task BuyAndSellAtTheMilkVendor()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 73, 138);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var charId = (int)c.CharList!.Characters[0].Gid;
        var vendor = FindNpc("prontera", "Vendor from Milk Ranch#p");
        var milk = f.Server.World.Data.Items.Get(519)!;
        Assert.True(f.Server.Api.Player.AddZeny(new CallContext(Caller.Npc(vendor.Id), charId), 1000).Ok);

        await c.Map!.SendAsync(new CzContactnpc { NpcId = (uint)vendor.Id, Type = 1 });
        Assert.Equal((uint)vendor.Id, ZcSelectDealtype.Decode(await c.Map.ExpectAsync(ZcSelectDealtype.PacketId)).NpcId);
        await c.Map.SendAsync(new CzAckSelectDealtype { NpcId = (uint)vendor.Id, Type = 0 });
        var list = ZcPcPurchaseItemlist.Decode(await c.Map.ExpectAsync(ZcPcPurchaseItemlist.PacketId));
        var item = Assert.Single(list.Items);
        Assert.Equal((519u, (uint)milk.Buy), (item.ItemId, item.Price));

        await c.Map.SendAsync(new CzPcPurchaseItemlist { Items = [new CzPcPurchaseItemlistSub { ItemId = 519, Amount = 3 }] });
        Assert.Equal(0, ZcPcPurchaseResult.Decode(await c.Map.ExpectAsync(ZcPcPurchaseResult.PacketId)).Result);
        var info = f.Server.Api.Player.Get(new CallContext(Caller.System), charId).Value!;
        Assert.Equal(1000 - 3 * milk.Buy, info.Zeny);
        Assert.Equal(3, f.Server.Api.Inventory.Count(new CallContext(Caller.Npc(vendor.Id), charId), 519).Value);

        // too expensive: nothing changes
        await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)vendor.Id, Type = 1 });
        await c.Map.ExpectAsync(ZcSelectDealtype.PacketId);
        await c.Map.SendAsync(new CzAckSelectDealtype { NpcId = (uint)vendor.Id, Type = 0 });
        await c.Map.ExpectAsync(ZcPcPurchaseItemlist.PacketId);
        await c.Map.SendAsync(new CzPcPurchaseItemlist { Items = [new CzPcPurchaseItemlistSub { ItemId = 519, Amount = 1000 }] });
        Assert.Equal(1, ZcPcPurchaseResult.Decode(await c.Map.ExpectAsync(ZcPcPurchaseResult.PacketId)).Result);
        Assert.Equal(3, f.Server.Api.Inventory.Count(new CallContext(Caller.Npc(vendor.Id), charId), 519).Value);

        // sell two back
        await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)vendor.Id, Type = 1 });
        await c.Map.ExpectAsync(ZcSelectDealtype.PacketId);
        await c.Map.SendAsync(new CzAckSelectDealtype { NpcId = (uint)vendor.Id, Type = 1 });
        var sell = ZcPcSellItemlist.Decode(await c.Map.ExpectAsync(ZcPcSellItemlist.PacketId));
        var milkRow = f.Server.Api.Player.GetDetail(new CallContext(Caller.System), charId).Value!.Items.First(i => i.ItemId == 519);
        var entry = sell.Items.Single(i => i.Index == milkRow.Index + 2);
        Assert.Equal((uint)milk.Sell, entry.Price);
        await c.Map.SendAsync(new CzPcSellItemlist { Items = [new CzPcSellItemlistSub { Index = entry.Index, Amount = 2 }] });
        Assert.Equal(0, ZcPcSellResult.Decode(await c.Map.ExpectAsync(ZcPcSellResult.PacketId)).Result);
        Assert.Equal(1, f.Server.Api.Inventory.Count(new CallContext(Caller.Npc(vendor.Id), charId), 519).Value);
        Assert.Equal(1000 - 3 * milk.Buy + 2 * milk.Sell, f.Server.Api.Player.Get(new CallContext(Caller.System), charId).Value!.Zeny);
    }

    /// <summary>
    /// An open shop window refuses NPC clicks: clif_parse_NpcClicked answers MSI_BUSY when pc_cant_act2 holds
    /// (clif.cpp:12211-12216), and pc_cant_act2 includes sd->npc_shopid (pc.hpp:1156-1164). npc_buysellsel sets it
    /// (npc.cpp:2408); CZ_NPC_TRADE_QUIT (clif_parse_NPCShopClosed, clif.cpp:2317-2322) and leaving the map
    /// (unit_remove_map_, unit.cpp:3678) clear it. Found by the rathena crawl comparison (payon Hakhim).
    /// </summary>
    [Fact]
    public async Task AnOpenItemWindowRefusesNpcClicks()
    {
        // pc_cant_act2 (pc.hpp:1156-1164) covers the item windows too: live batch 43 clicked the enchant NPC again with
        // the enchant window open and rathena answered MSI_BUSY (clif.cpp:12211-12215)
        var user = await f.NewAccountWithCharAsync("prontera", 73, 138, group: 99);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var vendor = FindNpc("prontera", "Vendor from Milk Ranch#p");
        var p = f.Server.World.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
        await WaitUntil(() => p.OnMap && p.Map is not null);

        RoServer.Core.Items.ItemUiState.Of(p).ItemEnchantIndex = 1; // item_enchant_index: the window is open
        await c.Map!.SendAsync(new CzContactnpc { NpcId = (uint)vendor.Id, Type = 1 });
        Assert.Equal(NpcClick.MsiBusy, ZcMsg.Decode(await c.Map.ExpectAsync(ZcMsg.PacketId)).MsgId);
        Assert.DoesNotContain(await c.Map.DrainAsync(0.3), r => Id(r) == ZcSelectDealtype.PacketId);

        RoServer.Core.Items.ItemUiState.Of(p).ItemEnchantIndex = 0; // closed
        await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)vendor.Id, Type = 1 });
        await c.Map.ExpectAsync(ZcSelectDealtype.PacketId);
    }

    [Fact]
    public async Task AnOpenShopWindowRefusesNpcClicksUntilClosedOrTheMapIsLeft()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 73, 138, group: 99);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var vendor = FindNpc("prontera", "Vendor from Milk Ranch#p");
        var p = f.Server.World.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
        await WaitUntil(() => p.OnMap && p.Map is not null);

        async Task OpenBuyList()
        {
            await c.Map!.SendAsync(new CzContactnpc { NpcId = (uint)vendor.Id, Type = 1 });
            await c.Map.ExpectAsync(ZcSelectDealtype.PacketId);
            await c.Map.SendAsync(new CzAckSelectDealtype { NpcId = (uint)vendor.Id, Type = 0 });
            await c.Map.ExpectAsync(ZcPcPurchaseItemlist.PacketId);
        }

        await OpenBuyList();
        await c.Map!.SendAsync(new CzContactnpc { NpcId = (uint)vendor.Id, Type = 1 });
        Assert.Equal(NpcClick.MsiBusy, ZcMsg.Decode(await c.Map.ExpectAsync(ZcMsg.PacketId)).MsgId);
        Assert.DoesNotContain(await c.Map.DrainAsync(0.3), r => Id(r) == ZcSelectDealtype.PacketId);

        // the client closes the window: clicks work again
        await c.Map.SendAsync(new CzNpcTradeQuit());
        await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)vendor.Id, Type = 1 });
        await c.Map.ExpectAsync(ZcSelectDealtype.PacketId);
        await c.Map.SendAsync(new CzAckSelectDealtype { NpcId = (uint)vendor.Id, Type = 0 });
        await c.Map.ExpectAsync(ZcPcPurchaseItemlist.PacketId);
        Assert.NotEqual(0, NpcPlayerState.Of(p).ShopId);

        // warping with the window open clears npc_shopid (unit_remove_map_)
        await c.SayAsync("@warp prontera 74 138");
        await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId);
        await c.Map.SendAsync(new CzNotifyActorinit());
        await c.Map.ExpectAsync(ZcMappropertyR2.PacketId);
        Assert.Equal(0, NpcPlayerState.Of(p).ShopId);
        await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)vendor.Id, Type = 1 });
        await c.Map.ExpectAsync(ZcSelectDealtype.PacketId);
    }

    /// <summary>
    /// The V4 crawler lost its session after Optamara Crew (alberta 196,202, npc/re/cities/malaya.txt:22-62) "Go to Port
    /// Malaya.": close2; warp "malaya",271,55. close2 stops the script until the client closes the dialog (buildin_close2:
    /// st->state = STOP), so ZC_NPCACK_MAPMOVE comes only after CZ_CLOSE_DIALOG. Until the client then sends
    /// CZ_NOTIFY_ACTORINIT the player is off the map and every other packet is dropped, as in rathena (clif.cpp:25791-25792:
    /// sd->prev == nullptr). The crawler read the answer to its close as noise and never loaded the new map, so its next
    /// @warp got no answer. Not a server fault: after the load everything answers again.
    /// </summary>
    [Fact]
    public async Task AScriptWarpAfterClose2DropsPacketsOnlyUntilTheLoadEnds()
    {
        var user = await f.NewAccountWithCharAsync("alberta", 196, 200);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var crew = FindNpc("alberta", "Optamara Crew#alberta");
        var p = f.Server.World.OnlineByChar((int)c.CharList!.Characters[0].Gid)!;
        await WaitUntil(() => p.OnMap && p.Map is not null);
        await p.Map!.Actor.Ask(() => { p.Character.Zeny = 20000; return 0; });
        await c.Map!.DrainAsync(0.5);

        await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)crew.Id, Type = 1 });
        await c.Map.ExpectAsync(ZcWaitDialog.PacketId);
        await c.Map.SendAsync(new CzReqNextScript { NpcId = (uint)crew.Id });
        await c.Map.ExpectAsync(ZcMenuList.PacketId);
        await c.Map.SendAsync(new CzChooseMenu { NpcId = (uint)crew.Id, Choice = 2 });
        await c.Map.ExpectAsync(ZcCloseDialog.PacketId);
        var held = await c.Map.DrainAsync(0.5);
        Assert.DoesNotContain(held, r => Id(r) == ZcNpcackMapmove.PacketId); // the script waits for the close
        await c.Map.SendAsync(new CzCloseDialog { NpcId = (uint)crew.Id });
        var move = ZcNpcackMapmove.Decode(await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId));
        Assert.Equal("malaya.gat", Encoding.Latin1.GetString(move.MapName).TrimEnd('\0'));
        Assert.Equal(10000, p.Character.Zeny);

        // off the map: a chat line is dropped (clif.cpp:25791-25792)
        await c.SayAsync("before load");
        Assert.DoesNotContain(await c.Map.DrainAsync(0.8), r => Id(r) == ZcNotifyPlayerchat.PacketId);

        // after CZ_NOTIFY_ACTORINIT the player is on malaya and answers again
        await c.Map.SendAsync(new CzNotifyActorinit());
        await c.Map.ExpectAsync(ZcMappropertyR2.PacketId);
        await c.SayAsync("after load");
        await c.Map.ExpectAsync(ZcNotifyPlayerchat.PacketId);
        Assert.Equal(("malaya", 271, 55), (p.Map!.Name, p.X, p.Y));
        Assert.False(f.Server.Npcs!.Runtime.IsBusy(p.CharId));
    }

    private static async Task WaitUntil(Func<bool> ok)
    {
        await TestWait.Until(ok);
        Assert.True(ok());
    }
}

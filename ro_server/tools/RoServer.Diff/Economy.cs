// The economy load of tools/gate/crash_test.py (PRD M4-2): two GM characters standing next to each other trade an
// item back and forth (CZ_REQ_EXCHANGE_ITEM ... CZ_EXEC_EXCHANGE_ITEM), move part of it into storage and back
// (@storage, CZ_MOVE_ITEM_FROM_BODY_TO_STORE2 / CZ_MOVE_ITEM_FROM_STORE_TO_BODY2), sell part of it from a vending
// shop (cart, MC_VENDING, CZ_REQ_OPENSTORE2, CZ_PC_PURCHASE_ITEMLIST_FROMMC2, close, the rest back from the cart),
// mail part of it as an attachment (CZ_REQ_WRITE_MAIL2; the receiver takes every attachment in the box and deletes
// the mail) and walk a few cells, until the time is up or the server goes away (crash_test.py kills it). One JSON
// line per finished step on stdout, so the caller knows what had been done when the process died.
// --steps picks the steps (trade,storage,vend,mail,walk; all by default); --kill-in arms MCP fault_inject db_kill before one
// write (KillPlan).
using System.Text.Json;
using RoServer.Protocol;
using RoServer.Tooling;

namespace RoServer.Diff;

public static class Economy
{
    /// <summary>
    /// --kill-in STEP --kill-round N: in round N the driver arms MCP fault_inject db_kill right before the packet whose
    /// economy write is the next one (trade: the second CZ_EXEC_EXCHANGE_ITEM; storage: the first move into storage;
    /// vend: the purchase; mail-send: CZ_REQ_WRITE_MAIL2; mail-take: CZ_REQ_ITEM_FROM_MAIL), so ro_server dies with that
    /// transaction written but not committed (PRD §10 layer 7, M4-2).
    /// </summary>
    public sealed record KillPlan(string Step, int Round, McpJsonRpcClient Mcp);

    private static KillPlan? _kill;
    private static int _round;

    private static async Task ArmAsync(string point, CancellationToken ct)
    {
        if (_kill is not { } k || k.Step != point || k.Round != _round) return;
        var r = await k.Mcp.CallAsync("fault_inject", "admin", new { fault = "db_kill", count = 1 }, ct);
        if (!McpJsonRpcClient.IsOk(r)) throw new ScenarioException($"fault_inject db_kill: {r.ToJsonString()}");
        Console.WriteLine(JsonSerializer.Serialize(new { step = "armed", kill = point, round = _round, at = DateTime.UtcNow.ToString("O") }));
        _kill = null;
    }

    private static ushort Id(byte[] p) => Player.IdOf(p);

    private static void Report(string step, Player who, object? extra = null) =>
        Console.WriteLine(JsonSerializer.Serialize(new { step, who = who.CharName, at = DateTime.UtcNow.ToString("O"), extra }));

    private static int IndexOf(Player p, uint nameid, Dictionary<int, (uint Nameid, int Count)> list) =>
        list.Where(kv => kv.Value.Nameid == nameid && kv.Value.Count > 0).Select(kv => kv.Key).DefaultIfEmpty(-1).First();

    /// <summary>A trade of up to <paramref name="most"/> of the item from <paramref name="from"/> to <paramref name="to"/>.</summary>
    private static async Task<int> TradeAsync(Player from, Player to, uint nameid, int most, Random rng, CancellationToken ct)
    {
        var index = IndexOf(from, nameid, from.Inventory);
        if (index < 0) return 0;
        var amount = Math.Min(from.Inventory[index].Count, rng.Next(1, most + 1));
        await from.SendAsync("trade request", new CzReqExchangeItem { Aid = to.Aid }, null, quietMs: 100, ct: ct);
        await to.SettleAsync("trade asked", p => Id(p) == ZcReqExchangeItem2.PacketId, quietMs: 100, ct: ct);
        await to.SendAsync("trade accept", new CzAckExchangeItem { Result = 3 }, null, quietMs: 100, ct: ct);
        await from.SettleAsync("trade open", p => Id(p) == ZcAckExchangeItem2.PacketId, quietMs: 100, ct: ct);
        await from.SendAsync("trade add", new CzAddExchangeItem { Index = (ushort)index, Amount = amount },
            p => Id(p) == ZcAckAddExchangeItem.PacketId, quietMs: 100, ct: ct);
        await from.SendAsync("trade ok", new CzConcludeExchangeItem(), null, quietMs: 100, ct: ct);
        await to.SendAsync("trade ok", new CzConcludeExchangeItem(), null, quietMs: 100, ct: ct);
        await from.SendAsync("trade exec", new CzExecExchangeItem(), null, quietMs: 100, ct: ct);
        await ArmAsync("trade", ct);
        var done = await to.SendAsync("trade exec", new CzExecExchangeItem(), p => Id(p) == ZcExecExchangeItem.PacketId, quietMs: 300, ct: ct);
        await from.SettleAsync("trade done", null, quietMs: 300, ct: ct);
        if (done.Where(p => Id(p) == ZcExecExchangeItem.PacketId).Select(p => ZcExecExchangeItem.Decode(p).Result).LastOrDefault() != 0)
            throw new ScenarioException("trade: ZC_EXEC_EXCHANGE_ITEM failed");
        Player.Take(from.Inventory, index, amount); // the client removes the traded items itself (trade_tradecommit: pc_delitem flag 1)
        return amount;
    }

    /// <summary>@storage, part of the item into storage, part of what is stored back, close.</summary>
    private static async Task<(int In, int Out)> StorageAsync(Player who, uint nameid, Random rng, CancellationToken ct)
    {
        await who.SayAsync("@storage", "@storage", p => Id(p) == ZcNotifyStoreitemCountinfo.PacketId, ct);
        await who.SettleAsync("storage list", null, quietMs: 200, ct: ct);
        int put = 0, took = 0;
        var index = IndexOf(who, nameid, who.Inventory);
        if (index >= 0)
        {
            put = Math.Min(who.Inventory[index].Count, rng.Next(1, 6));
            await ArmAsync("storage", ct);
            await who.SendAsync("to storage", new CzMoveItemFromBodyToStore2 { Index = (ushort)index, Amount = (uint)put },
                p => Id(p) == ZcAddItemToStore.PacketId, quietMs: 100, ct: ct);
        }
        var stored = IndexOf(who, nameid, who.Storage);
        if (stored >= 0)
        {
            took = Math.Min(who.Storage[stored].Count, rng.Next(1, 6));
            await who.SendAsync("from storage", new CzMoveItemFromStoreToBody2 { Index = (ushort)stored, Amount = (uint)took },
                p => Id(p) == ZcItemPickupAck.PacketId, quietMs: 100, ct: ct);
        }
        await who.SendAsync("close storage", new CzCloseStore(), p => Id(p) == ZcCloseStore.PacketId, quietMs: 100, ct: ct);
        return (put, took);
    }

    /// <summary>
    /// Both characters become level 99 merchants with every skill, a cart and zeny for the shop and the mail fees. Run
    /// after every login: the commands that change nothing again only answer with a message.
    /// </summary>
    private static async Task SetupAsync(Player who, CancellationToken ct)
    {
        foreach (var command in new[] { "@job 5", "@blvl 98", "@allskill", "@cart 1", "@zeny 1000000", "@heal" })
            await who.SayAsync(command, command, null, ct, quietMs: 300);
        // the cart list after a restart, or anything left in the cart by a kill: back to the inventory first
        foreach (var (index, item) in who.Cart.ToList())
            await who.SendAsync("from cart", new CzMoveItemFromCartToBody { Index = (ushort)index, Amount = item.Count },
                p => Id(p) == ZcDeleteItemFromCart.PacketId, quietMs: 100, ct: ct);
    }

    /// <summary>The seller puts some of the item into the cart, opens a shop at 1 zeny, the buyer buys part, the shop closes and the rest goes back.</summary>
    private static async Task<(int Shown, int Bought)> VendAsync(Player seller, Player buyer, uint nameid, Random rng, CancellationToken ct)
    {
        var index = IndexOf(seller, nameid, seller.Inventory);
        if (index < 0) return (0, 0);
        var put = Math.Min(seller.Inventory[index].Count, rng.Next(2, 9));
        await seller.SendAsync("to cart", new CzMoveItemFromBodyToCart { Index = (short)index, Count = put },
            p => Id(p) == ZcAddItemToCart.PacketId, quietMs: 100, ct: ct);
        var cart = IndexOf(seller, nameid, seller.Cart);
        if (cart < 0) throw new ScenarioException("vend: the item is not in the cart");
        var shown = seller.Cart[cart].Count;
        var cast = await seller.SendAsync("vending skill", new CzUseSkill2 { SkillLv = 10, SkillId = 41, TargetId = seller.Aid }, // MC_VENDING
            p => Id(p) is var id && (id == ZcOpenstore.PacketId || id == ZcAckTouseskill.PacketId), quietMs: 100, ct: ct);
        if (cast.LastOrDefault(p => Id(p) == ZcAckTouseskill.PacketId) is { } fail)
            throw new ScenarioException($"vend: MC_VENDING failed (cause {ZcAckTouseskill.Decode(fail).Cause})");
        var opened = await seller.SendAsync("open shop", new CzReqOpenstore2
        {
            StoreName = Player.Latin1("crash test"), Result = 1,
            Items = [new CzReqOpenstore2Sub { Index = (ushort)cart, Amount = (ushort)shown, Price = 1 }],
        }, p => Id(p) == ZcAckOpenstore2.PacketId, quietMs: 100, ct: ct);
        if (ZcAckOpenstore2.Decode(opened.Last(p => Id(p) == ZcAckOpenstore2.PacketId)).Result != 0)
            throw new ScenarioException("vend: the shop did not open");
        var listed = await buyer.SendAsync("shop list", new CzReqBuyFrommc { Aid = seller.Aid },
            p => Id(p) == ZcPcPurchaseItemlistFrommc.PacketId, quietMs: 100, ct: ct);
        var list = ZcPcPurchaseItemlistFrommc.Decode(listed.Last(p => Id(p) == ZcPcPurchaseItemlistFrommc.PacketId));
        var entry = list.Items.First(i => i.ItemId == nameid);
        var bought = rng.Next(1, entry.Amount + 1);
        await ArmAsync("vend", ct);
        var got = await buyer.SendAsync("buy", new CzPcPurchaseItemlistFrommc2
        {
            Aid = seller.Aid, UniqueId = list.VenderId, Items = [new CzPurchaseItemFrommc { Count = (short)bought, Index = entry.Index }],
        }, p => Id(p) is var id && (id == ZcItemPickupAck.PacketId || id == ZcPcPurchaseResultFrommc.PacketId), quietMs: 200, ct: ct);
        if (got.Any(p => Id(p) == ZcPcPurchaseResultFrommc.PacketId)) throw new ScenarioException("vend: the purchase failed");
        await seller.SettleAsync("sold", p => Id(p) == ZcDeleteitemFromMcstore2.PacketId, quietMs: 200, ct: ct);
        await seller.SendAsync("close shop", new CzReqClosestore(), null, quietMs: 300, ct: ct);
        cart = IndexOf(seller, nameid, seller.Cart);
        if (cart >= 0)
            await seller.SendAsync("from cart", new CzMoveItemFromCartToBody { Index = (ushort)cart, Amount = seller.Cart[cart].Count },
                p => Id(p) == ZcDeleteItemFromCart.PacketId, quietMs: 100, ct: ct);
        return (shown, bought);
    }

    /// <summary>A mail with part of the item attached; the receiver opens the box, takes every attachment and deletes the mails.</summary>
    private static async Task<(int Sent, int Taken)> MailAsync(Player from, Player to, uint nameid, Random rng, CancellationToken ct)
    {
        var sent = 0;
        var index = IndexOf(from, nameid, from.Inventory);
        if (index >= 0)
        {
            var amount = Math.Min(from.Inventory[index].Count, rng.Next(1, 6));
            var open = await from.SendAsync("mail write", new CzReqOpenWriteMail { ReceiveName = Player.Latin1(to.CharName) },
                p => Id(p) == ZcAckOpenWriteMail.PacketId, quietMs: 100, ct: ct);
            var add = await from.SendAsync("mail attach", new CzReqAddItemToMail { Index = (ushort)index, Count = (ushort)amount },
                p => Id(p) == ZcAckAddItemRodex.PacketId, quietMs: 100, ct: ct);
            if (ZcAckAddItemRodex.Decode(add.Last(p => Id(p) == ZcAckAddItemRodex.PacketId)).Result != 0)
                throw new ScenarioException("mail: the attachment was refused");
            await ArmAsync("mail-send", ct);
            var result = await from.SendAsync("mail send", new CzReqWriteMail2
            {
                ReceiveName = Player.Latin1(to.CharName), SenderName = Player.Latin1(from.CharName),
                Title = Player.Latin1("crash test"), Text = Player.Latin1("potions"),
            }, p => Id(p) == ZcWriteMailResult.PacketId, quietMs: 100, ct: ct);
            if (ZcWriteMailResult.Decode(result.Last(p => Id(p) == ZcWriteMailResult.PacketId)).Result != 0)
                throw new ScenarioException("mail: the mail was not sent");
            Player.Take(from.Inventory, index, amount); // RODEX: the client takes the attachment off itself
            sent = amount;
        }
        var taken = 0;
        var box = await to.SendAsync("mailbox", new CzOpenMailbox2(), p => Id(p) == ZcAckMailList3.PacketId, quietMs: 200, ct: ct);
        foreach (var mail in ZcAckMailList3.Decode(box.Last(p => Id(p) == ZcAckMailList3.PacketId)).Entries)
        {
            var read = await to.SendAsync("mail read", new CzReqReadMail { OpenType = mail.OpenType, MailId = mail.MailId },
                p => Id(p) == ZcAckReadRodex.PacketId, quietMs: 100, ct: ct);
            var items = ZcAckReadRodex.Decode(read.Last(p => Id(p) == ZcAckReadRodex.PacketId)).Items;
            if (items.Count > 0)
            {
                await ArmAsync("mail-take", ct);
                var took = await to.SendAsync("mail take", new CzReqItemFromMail { MailId = mail.MailId, OpenType = mail.OpenType },
                    p => Id(p) == ZcAckItemFromMail.PacketId, quietMs: 200, ct: ct);
                if (ZcAckItemFromMail.Decode(took.Last(p => Id(p) == ZcAckItemFromMail.PacketId)).Result != 0)
                    throw new ScenarioException("mail: the attachment could not be taken");
                taken += items.Sum(i => (int)i.Count);
            }
            await to.SendAsync("mail delete", new CzReqDeleteMail { OpenType = mail.OpenType, MailId = mail.MailId },
                p => Id(p) == ZcAckDeleteMail.PacketId, quietMs: 100, ct: ct);
        }
        return (sent, taken);
    }

    private static async Task WalkAsync(Player who, int dx, CancellationToken ct)
    {
        await who.SendAsync("walk", new CzRequestMove2 { Dest = new Pos((ushort)(who.X + dx), (ushort)who.Y, 0) },
            p => Id(p) == ZcNotifyPlayermove.PacketId, quietMs: 100, ct: ct);
        await who.SettleAsync("arrive", null, quietMs: Math.Abs(dx) * 150 + 300, ct: ct);
    }

    /// <summary>Runs until <paramref name="seconds"/> pass; returns the counts. Connection errors end the run normally.</summary>
    public static readonly string[] AllSteps = ["trade", "storage", "vend", "mail", "walk"];

    public static async Task<int> RunAsync(Player a, Player b, uint nameid, int seconds, int seed, CancellationToken ct, IReadOnlyCollection<string>? steps = null,
        KillPlan? kill = null)
    {
        steps ??= AllSteps;
        _kill = kill;
        _round = 0;
        var rng = new Random(seed);
        var end = DateTime.UtcNow.AddSeconds(seconds);
        int rounds = 0, trades = 0, stores = 0, vends = 0, mails = 0, walks = 0;
        string? stop = null;
        try
        {
            await a.SettleAsync("settle", null, quietMs: 500, ct: ct);
            await b.SettleAsync("settle", null, quietMs: 500, ct: ct);
            if (steps.Contains("vend") || steps.Contains("mail"))
            {
                await SetupAsync(a, ct);
                await SetupAsync(b, ct);
            }
            while (DateTime.UtcNow < end)
            {
                var (from, to) = rounds % 2 == 0 ? (a, b) : (b, a);
                if (steps.Contains("trade"))
                {
                    var moved = await TradeAsync(from, to, nameid, 10, rng, ct);
                    trades++;
                    Report("trade", from, new { to = to.CharName, amount = moved });
                }
                if (steps.Contains("storage"))
                {
                    var (put, took) = await StorageAsync(to, nameid, rng, ct);
                    stores++;
                    Report("storage", to, new { put, took });
                }
                if (steps.Contains("vend"))
                {
                    var (shown, bought) = await VendAsync(from, to, nameid, rng, ct);
                    vends++;
                    Report("vend", from, new { buyer = to.CharName, shown, bought });
                }
                if (steps.Contains("mail"))
                {
                    var (sent, taken) = await MailAsync(from, to, nameid, rng, ct);
                    mails++;
                    Report("mail", from, new { to = to.CharName, sent, taken });
                }
                if (steps.Contains("walk"))
                {
                    // walk away and back, so the position changes between autosaves
                    await WalkAsync(from, 3, ct);
                    await WalkAsync(from, -3, ct);
                    walks++;
                    Report("walk", from, new { x = from.X, y = from.Y });
                }
                rounds++;
                _round = rounds;
            }
            await a.QuitAsync(ct);
            await b.QuitAsync(ct);
        }
        catch (Exception e) when (e is EndOfStreamException or IOException or System.Net.Sockets.SocketException or ScenarioException or OperationCanceledException)
        {
            stop = $"{e.GetType().Name}: {e.Message}";
        }
        Console.WriteLine(JsonSerializer.Serialize(new { step = "end", rounds, trades, stores, vends, mails, walks, stop,
            inventory = new[] { a, b }.Select(p => new { p.CharName, items = p.Inventory.Values.Where(v => v.Nameid == nameid).Sum(v => v.Count) }),
            storage = new[] { a, b }.Select(p => new { p.CharName, items = p.Storage.Values.Where(v => v.Nameid == nameid).Sum(v => v.Count) }),
            cart = new[] { a, b }.Select(p => new { p.CharName, items = p.Cart.Values.Where(v => v.Nameid == nameid).Sum(v => v.Count) }) }));
        return 0;
    }
}

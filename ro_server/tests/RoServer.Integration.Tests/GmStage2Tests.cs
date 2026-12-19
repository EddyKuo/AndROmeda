// M2-6: the twelve Stage 2 GM commands on a logged-in character. Each test checks
// the character through the Game API (what get_player shows), not the reply text.
using System.Buffers.Binary;
using RoServer.Core.Status;
using RoServer.GameApi;
using RoServer.Modules.Gm;
using RoServer.Bootstrap;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection5.Name)]
public sealed class GmStage2Tests(ServerFixture f)
{
    private sealed record Online(TestClient Client, int CharId) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => Client.DisposeAsync();
    }

    private async Task<Online> EnterAsync(string map = "prontera", int x = 156, int y = 191)
    {
        var user = await f.NewAccountWithCharAsync(map, x, y);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        return new Online(c, (int)c.CharList!.Characters[0].Gid);
    }

    /// <summary>A level 99 GM runs the command on the character (like gm_command or #command).</summary>
    /// <summary>A walkable cell with walkable cells around it, near the middle of the map.</summary>
    private (int X, int Y) FreeCell(string map)
    {
        var cells = f.Server.World.Data.Maps[map];
        for (var r = 0; r < 100; r++)
            for (var dx = -r; dx <= r; dx++)
                for (var dy = -r; dy <= r; dy++)
                {
                    int cx = cells.Width / 2 + dx, cy = cells.Height / 2 + dy;
                    if (Enumerable.Range(-3, 7).All(i => Enumerable.Range(-3, 7).All(j => cells.Walkable(cx + i, cy + j)))) return (cx, cy);
                }
        throw new InvalidOperationException("no open area");
    }

    private Task<GmCommandResult> Gm(Online who, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), who.CharId, command);

    private PlayerDetail Get(Online who) => f.Server.Api.Player.GetDetail(new CallContext(Caller.System), who.CharId).Value!;

    [Fact]
    public async Task Heal()
    {
        await using var p = await EnterAsync();
        var (hp, sp) = (Get(p).Info.Hp, Get(p).Info.Sp);
        await Gm(p, "@heal -10 -2");
        Assert.Equal((hp - 10, sp - 2), (Get(p).Info.Hp, Get(p).Info.Sp));
        await Gm(p, "@heal 3");
        Assert.Equal(hp - 7, Get(p).Info.Hp);
        await Gm(p, "@heal");
        Assert.Equal((Get(p).Info.MaxHp, Get(p).Info.MaxSp), (Get(p).Info.Hp, Get(p).Info.Sp));
    }

    [Fact]
    public async Task NegativeHealShowsTheDamageOnTheCharacter()
    {
        // ACMD_FUNC(heal) (atcommand.cpp:1397-1412): status_damage then clif_damage(*sd, *sd, tick, 0, 0, -hp, 0,
        // DMG_ENDURE, 0, false); a positive @heal sends no ZC_NOTIFY_ACT
        await using var p = await EnterAsync();
        await p.Client.Map!.DrainAsync(0.5);
        await Gm(p, "@heal -10");
        var acts = (await p.Client.Map!.DrainAsync(1)).Where(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcNotifyAct.PacketId)
            .Select(b => ZcNotifyAct.Decode(b)).ToList();
        var a = Assert.Single(acts);
        Assert.Equal(((int)p.Client.Aid, (int)p.Client.Aid, 10, 4), (a.SrcId, a.TargetId, a.Damage, (int)a.Type)); // DMG_ENDURE
        await Gm(p, "@heal 5");
        Assert.DoesNotContain(await p.Client.Map!.DrainAsync(1), b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcNotifyAct.PacketId);
    }

    [Fact]
    public async Task MonsterSmallAndBigSpawnSizedMonsters()
    {
        // ACMD_DEF2("monstersmall" / "monsterbig", monster) (atcommand.cpp:2380-2387, 11549-11550): SZ_MEDIUM and SZ_BIG,
        // which clif_spawn shows with EF_BABYBODY2 (421) / EF_GIANTBODY2 (423)
        await using var p = await EnterAsync();
        await p.Client.Map!.DrainAsync(0.5);
        // a walking sized monster sends its effect again (clif_move), so count monsters, not packets
        async Task<List<(uint Aid, uint Effect)>> SeenAsync() =>
            [.. (await p.Client.Map!.DrainAsync(1)).Where(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcNotifyEffect2.PacketId)
                .Select(b => ZcNotifyEffect2.Decode(b)).Select(e => (e.Aid, e.EffectId)).Distinct()];
        async Task<List<uint>> EffectsAsync() => [.. (await SeenAsync()).Select(e => e.Effect)];
        Assert.True((await Gm(p, "@monsterbig poring 2")).Ok);
        Assert.Equal(2, (await EffectsAsync()).Count(e => e == 423));
        Assert.True((await Gm(p, "@monstersmall poring")).Ok);
        Assert.Contains(421u, await EffectsAsync());
        await Gm(p, "@killmonster2");
        await p.Client.Map!.DrainAsync(0.5);
        Assert.True((await Gm(p, "@monster poring")).Ok);
        Assert.DoesNotContain(await EffectsAsync(), e => e is 421 or 423);
        await Gm(p, "@killmonster2");
    }

    [Fact]
    public async Task DieAndAlive()
    {
        await using var p = await EnterAsync();
        await Gm(p, "@die");
        Assert.True(Get(p).Dead);
        Assert.Equal(0, Get(p).Info.Hp);
        await Gm(p, "@alive");
        Assert.False(Get(p).Dead);
        Assert.Equal(Get(p).Info.MaxHp, Get(p).Info.Hp);
        await Gm(p, "@kill"); // the alias
        Assert.True(Get(p).Dead);
    }

    // ACMD_FUNC(raise) / ACMD_FUNC(raisemap) (atcommand.cpp:3696-3744): every dead player (raisemap: on the GM's map) is
    // revived at 100 % with ALL_RESURRECTION 4 and "Mercy has been shown." (msg 63), then the GM gets "Mercy has been
    // granted." (msg 64). Live batch 49 dz: "@raise" was an unknown command on ro_server.
    [Fact]
    public async Task DieAndRaise()
    {
        await using var p = await EnterAsync();
        await Gm(p, "@die");
        Assert.True(Get(p).Dead);
        var r = await Gm(p, "@raise");
        Assert.True(r.Ok, r.Message);
        Assert.Equal("Mercy has been shown.\nMercy has been granted.", r.Message);
        Assert.False(Get(p).Dead);
        Assert.Equal(Get(p).Info.MaxHp, Get(p).Info.Hp);
        Assert.Equal("Mercy has been granted.", (await Gm(p, "@raise")).Message); // nobody dead
        await Gm(p, "@die");
        Assert.Equal("Mercy has been shown.\nMercy has been granted.", (await Gm(p, "@raisemap")).Message);
        Assert.False(Get(p).Dead);
    }

    // A script's atcommand without an attached player runs on dummy_sd (script.cpp:15745-15771), whose status is all
    // zero: ACMD_FUNC(heal) heals nothing, says msg 157 to fd 0 and returns 0 (atcommand.cpp:1382-1396), so the command
    // succeeds and log_atcommand writes the NPC's row (atcommand.cpp:12105-12106). Live batch 49 lg: an OnInit
    // 'atcommand "@heal";' had a row in rAthena's atcommandlog and none in ours.
    [Fact]
    public async Task AScriptHealWithoutAPlayerSucceeds()
    {
        var npc = new CallContext(Caller.Npc(1));
        var r = await f.Server.Gm.RunAsync(npc.Caller, 0, "@heal");
        Assert.True(r.Ok, r.Message);
        Assert.Equal("HP and SP have already been recovered.", r.Message);
        Assert.True((await f.Server.Gm.RunAsync(npc.Caller, 0, "@heal 10 10")).Ok);
        Assert.Equal("HP or/and SP modified.", (await f.Server.Gm.RunAsync(npc.Caller, 0, "@heal -10 0")).Message);
    }

    [Fact]
    public async Task MonsterAndKillMonster()
    {
        var (x, y) = FreeCell("izlude");
        await using var p = await EnterAsync("izlude", x, y);
        var ctx = new CallContext(Caller.System);
        int Mine() => f.Server.Api.Monster.List(ctx, "izlude").Value!.Count(m => m.OneTime);
        var before = Mine();
        await Gm(p, "@monster poring 3");
        await Gm(p, "@monster \"Bouncy\" PORING");
        await Gm(p, "@spawn 1002 1 Bob");
        var list = f.Server.Api.Monster.List(ctx, "izlude").Value!.Where(m => m.OneTime).ToList();
        Assert.Equal(before + 5, list.Count);
        Assert.Contains(list, m => m.Name == "Bouncy" && m.MobId == 1002);
        Assert.Contains(list, m => m.Name == "Bob");
        // @monster scatters within sqrt(n)+2 cells of the GM's character
        Assert.All(list.Where(m => m.MobId == 1002), m => Assert.True(Math.Abs(m.X - x) <= 3 && Math.Abs(m.Y - y) <= 3, $"{m.X},{m.Y}"));
        Assert.False((await Gm(p, "@monster EMPERIUM")).Ok);
        Assert.Equal(before + 5, Mine());

        await Gm(p, "@killmonster2"); // the caller's map, no drops
        Assert.Equal(0, Mine());
        await Gm(p, "@monster PORING 2");
        await Gm(p, "@killmonster izlude");
        Assert.Equal(0, Mine());
    }

    [Fact]
    public async Task ItemDelItemAndItemReset()
    {
        await using var p = await EnterAsync(); // starts with a knife (worn), a cotton shirt (worn) and 5 red potions
        await Gm(p, "@item Red_Potion 10");
        await Gm(p, "@item 909:512 2"); // two items in one command
        await Gm(p, "@item 1201"); // quantity defaults to 1
        int Count(int id) => Get(p).Items.Where(i => i.ItemId == id).Sum(i => i.Amount);
        Assert.Equal((15, 2, 2, 2), (Count(501), Count(909), Count(512), Count(1201)));
        await Gm(p, "@delitem 501 4");
        Assert.Equal(11, Count(501));
        await Gm(p, "@delitem Jellopy 99"); // more than held: removes what there is
        Assert.Equal(0, Count(909));
        await Gm(p, "@itemreset");
        Assert.All(Get(p).Items, i => Assert.NotEqual(0, i.Equip)); // only worn items stay
        Assert.Equal(2, Get(p).Items.Count);
    }

    // ACMD_FUNC(item) as @itembound (atcommand.cpp:1467-1486): <item> <quantity> <bound type 1-4>, else msg 295 + 298
    // or 298; the items come with item.bound set
    [Fact]
    public async Task ItemBoundMakesBoundItems()
    {
        await using var p = await EnterAsync();
        var r = await Gm(p, "@itembound Red_Potion 3 4");
        Assert.True(r.Ok, r.Message);
        var pl = f.Server.World.OnlineByChar(p.CharId)!;
        var bound = await pl.Map!.Actor.Ask(() => pl.Inventory.Where(i => i.NameId == 501 && i.Bound == 4).Sum(i => i.Amount));
        Assert.Equal(3, bound);
        Assert.False((await Gm(p, "@itembound Red_Potion 3")).Ok); // no bound type: usage
        var bad = await Gm(p, "@itembound Red_Potion 3 5");
        Assert.False(bad.Ok);
        Assert.StartsWith("Invalid bound type.", bad.Message); // msg 298 only
    }

    // atcommand_delitem_sub (atcommand.cpp:9977): "%d item(s) removed by a GM." goes to the character; a miss is msg 116 and no "failed"
    [Fact]
    public async Task DelItemTellsTheCharacterAndAMissIsNotAFailure()
    {
        await using var p = await EnterAsync();
        await p.Client.Map!.DrainAsync(0.5);
        var r = await Gm(p, "@delitem 501 2");
        Assert.True(r.Ok);
        var chats = (await p.Client.Map!.DrainAsync(1)).Where(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcNotifyPlayerchat.PacketId)
            .Select(b => System.Text.Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0')).ToList();
        Assert.Contains("2 item(s) removed by a GM.", chats);
        var miss = await Gm(p, "@delitem Jellopy 1");
        Assert.True(miss.Ok);
        Assert.Contains("Character does not have the specified item.", miss.Message);
    }

    // pc_additem (pc.cpp:6006-6009): Ancilla has Stack: Amount 3 Inventory true, so @item 4 is ADDITEM_STACKLIMIT (7)
    [Fact]
    public async Task ItemOverTheStackLimitSendsCodeSeven()
    {
        await using var p = await EnterAsync();
        await p.Client.Map!.DrainAsync(0.5);
        await Gm(p, "@item 12333 4");
        var acks = await PickupAcksAsync(p);
        Assert.Contains(acks, a => a.Result == 7);
        Assert.DoesNotContain(Get(p).Items, i => i.ItemId == 12333);
        await Gm(p, "@item 12333 3");
        Assert.Equal(3, Get(p).Items.Where(i => i.ItemId == 12333).Sum(i => i.Amount));
    }

    /// <summary>The ZC_ITEM_PICKUP_ACK packets that arrived in the next second.</summary>
    private static async Task<List<ZcItemPickupAck>> PickupAcksAsync(Online who) =>
        [.. (await who.Client.Map!.DrainAsync(1)).Where(b => BinaryPrimitives.ReadUInt16LittleEndian(b) == ZcItemPickupAck.PacketId)
            .Select(b => ZcItemPickupAck.Decode(b))];

    [Fact]
    public async Task ItemTooHeavyIsToldByTheItemPacketOnlyAndTheNextItemsAreStillMade()
    {
        // ACMD_FUNC(item) (atcommand.cpp:1519-1545): a pc_additem failure goes to clif_additem(sd, 0, 0, flag), the
        // loop goes on with the next item, and "Item created." follows only when the last pc_additem worked
        await using var p = await EnterAsync();
        int Count(int id) => Get(p).Items.Where(i => i.ItemId == id).Sum(i => i.Amount);
        await p.Client.Map!.DrainAsync(0.5);
        var r = await Gm(p, "@item 909:715 3000"); // 3,000 Jellopies (weight 10 each) do not fit, 3,000 Yellow Gemstones (1) do
        Assert.True(r.Ok);
        Assert.NotEqual("", r.Message); // Item created.: the last pc_additem (the gemstones) worked
        Assert.Equal((0, 3000), (Count(909), Count(715)));
        var acks = await PickupAcksAsync(p);
        Assert.Equal(2, acks.Count);
        // ADDITEM_OVERWEIGHT (pc.hpp:116): index client_index(0), count 0, no item
        Assert.Equal((2, 0, 0u, 2), (acks[0].Index, acks[0].Count, acks[0].Nameid, acks[0].Result));
        Assert.Equal((715u, 3000, 0), (acks[1].Nameid, acks[1].Count, acks[1].Result));

        r = await Gm(p, "@item 715:909 3000"); // the other way round the last pc_additem fails: no message
        Assert.True(r.Ok);
        Assert.Equal("", r.Message);
        Assert.Equal((0, 6000), (Count(909), Count(715)));
        acks = await PickupAcksAsync(p);
        Assert.Equal([0, 2], acks.Select(a => (int)a.Result));

        r = await Gm(p, "@item 909 1");
        Assert.True(r.Ok);
        Assert.NotEqual("", r.Message); // Item created.
        Assert.Equal(1, Count(909));
    }

    [Fact]
    public async Task ItemOverMaxAmountSendsTheOverAmountCode()
    {
        // pc.cpp:6001-6002: amount > MAX_AMOUNT is ADDITEM_OVERAMOUNT (5), checked before the weight
        await using var p = await EnterAsync();
        await p.Client.Map!.DrainAsync(0.5);
        var r = await Gm(p, "@item 715 30001");
        Assert.Equal((true, ""), (r.Ok, r.Message));
        var acks = await PickupAcksAsync(p);
        Assert.Equal((2, 0, 5), (acks.Single().Index, acks.Single().Count, acks.Single().Result));
        Assert.DoesNotContain(Get(p).Items, i => i.ItemId == 715);
    }

    [Fact]
    public async Task ItemNonStackableIsMadeOneByOneAndKeepsThoseThatFit()
    {
        // atcommand.cpp:1525-1539: a non-stackable item is made by pc_additem(.., 1, ..) number times; the ones that
        // fit stay, each one that does not sends clif_additem with the fail code
        await using var p = await EnterAsync();
        const int Knife = 1201;
        int Count(int id) => Get(p).Items.Where(i => i.ItemId == id).Sum(i => i.Amount);
        var w = f.Server.Api.Inventory.ItemInfo(new CallContext(Caller.System), Knife).Value!.Weight;
        Assert.True(w > 0);
        await p.Client.Map!.DrainAsync(0.5); // the weight and the limit settle after entering the map
        var fit = (Get(p).MaxWeight - Get(p).Weight) / w;
        Assert.InRange(fit, 1, 90); // fewer than the 100 slots
        var had = Count(Knife); // a new character may start with one
        var r = await Gm(p, $"@item {Knife} {fit + 3}");
        Assert.Equal((true, ""), (r.Ok, r.Message)); // the last pc_additem failed: no "Item created."
        Assert.Equal(had + fit, Count(Knife));
        Assert.Equal(had + fit, Get(p).Items.Count(i => i.ItemId == Knife)); // one slot each
        var acks = await PickupAcksAsync(p);
        Assert.Equal(fit, acks.Count(a => a.Result == 0 && a.Nameid == Knife && a.Count == 1));
        Assert.Equal(3, acks.Count(a => a.Result == 2 && a.Nameid == 0)); // ADDITEM_OVERWEIGHT, once for each knife left

        // rathena sends one failure per pass with no limit; ro_server stops after 200 for one item (see GmCommands.Item)
        r = await Gm(p, $"@item {Knife} 2000000000");
        Assert.Equal((true, ""), (r.Ok, r.Message));
        Assert.Equal(200, (await PickupAcksAsync(p)).Count(a => a.Result == 2));
    }

    [Fact]
    public async Task ItemAfterANonStackableItemIsMadeOneByOneToo()
    {
        // atcommand.cpp:1519-1527: get_count drops to 1 at the first non-stackable item and is never raised again,
        // so the Yellow Gemstones after the knives come in 3 pc_additem calls of 1
        await using var p = await EnterAsync();
        await p.Client.Map!.DrainAsync(0.5);
        var r = await Gm(p, "@item 1201:715 3");
        Assert.NotEqual("", r.Message); // Item created.
        var acks = await PickupAcksAsync(p);
        Assert.Equal(3, acks.Count(a => a.Nameid == 1201 && a.Count == 1 && a.Result == 0));
        Assert.Equal([1, 1, 1], acks.Where(a => a.Nameid == 715).Select(a => (int)a.Count));
        Assert.Equal(3, Get(p).Items.Where(i => i.ItemId == 715).Sum(i => i.Amount));
    }

    [Fact]
    public async Task ItemWithoutAFreeSlotSendsTheOverItemCode()
    {
        // pc.cpp:6040-6046: no free index below inventory_slots is ADDITEM_OVERITEM (4); a non-stackable item keeps
        // the one that fits (atcommand.cpp:1525-1539)
        await using var p = await EnterAsync();
        const int Knife = 1201;
        int Count(int id) => Get(p).Items.Where(i => i.ItemId == id).Sum(i => i.Amount);
        await p.Client.Map!.DrainAsync(0.5);
        var had = Count(Knife);
        // the inventory is cut to the first size with exactly one free index (pc_search_inventory(sd, 0))
        var pl = f.Server.World.OnlineByChar(p.CharId)!;
        await pl.Map!.Actor.Ask(() =>
        {
            var used = pl.Inventory.Select(i => i.Index).ToHashSet();
            var slots = 1;
            while (Enumerable.Range(0, slots).Count(i => !used.Contains(i)) < 1) slots++;
            pl.Character.InventorySlots = (short)slots;
            return 0;
        });
        var r = await Gm(p, $"@item {Knife} 3");
        Assert.Equal((true, ""), (r.Ok, r.Message));
        Assert.Equal(had + 1, Count(Knife));
        var acks = await PickupAcksAsync(p);
        Assert.Equal([0, 4, 4], acks.Select(a => (int)a.Result));
    }

    [Fact]
    public async Task Zeny()
    {
        await using var p = await EnterAsync();
        await Gm(p, "@zeny 1000");
        Assert.Equal(1000, Get(p).Info.Zeny);
        await Gm(p, "@zeny -300");
        Assert.Equal(700, Get(p).Info.Zeny);
        await Gm(p, "@zeny -5000"); // more than held takes everything
        Assert.Equal(0, Get(p).Info.Zeny);
        Assert.False((await Gm(p, "@zeny abc")).Ok);
    }

    [Fact]
    public async Task BaseAndJobLevel()
    {
        await using var p = await EnterAsync();
        var points = Get(p).StatusPoint;
        await Gm(p, "@blvl 9");
        Assert.Equal(10, Get(p).Info.BaseLevel);
        var sp = f.Server.World.Data.StatPoints;
        Assert.Equal(points + (int)(sp.TablePoint(10) - sp.TablePoint(1)), Get(p).StatusPoint);
        await Gm(p, "@lvup -4");
        Assert.Equal(6, Get(p).Info.BaseLevel);
        await Gm(p, "@jlvl 5");
        Assert.Equal((6, 5), (Get(p).Info.JobLevel, Get(p).SkillPoint));
        await Gm(p, "@joblvup 100"); // clamps to the job maximum
        var maxJob = Experience.MaxJobLevel(f.Server.World.OnlineByChar(p.CharId)!, f.Server.World.Data);
        Assert.Equal(maxJob, Get(p).Info.JobLevel);
        Assert.False((await Gm(p, "@jlvl 1")).Ok); // already at the maximum
    }

    [Fact]
    public async Task AllStats()
    {
        await using var p = await EnterAsync(); // stats 5
        await Gm(p, "@allstats 10");
        Assert.Equal((15, 15, 15, 15, 15, 15), (Get(p).Str, Get(p).Agi, Get(p).Vit, Get(p).Int, Get(p).Dex, Get(p).Luk));
        await Gm(p, "@allstat -20");
        Assert.Equal((1, 1), (Get(p).Str, Get(p).Luk));
        await Gm(p, "@allstats");
        var max = StatPoints.MaxParameter(f.Server.World.OnlineByChar(p.CharId)!, f.Server.World.Data, RoServer.Core.World.Sp.Vit);
        Assert.Equal(max, Get(p).Vit); // the job maximum
    }

    [Fact]
    public async Task ObserveLevelMcpCannotRunWriteCommands()
    {
        await using var p = await EnterAsync();
        var before = Get(p).Info.Zeny;
        var r = await f.Server.Gm.RunAsync(Caller.McpTool(McpLevel.Observe), p.CharId, "@zeny 100");
        Assert.False(r.Ok);
        Assert.Equal(before, Get(p).Info.Zeny);
        Assert.True((await f.Server.Gm.RunAsync(Caller.McpTool(McpLevel.Control), p.CharId, "@zeny 100")).Ok);
        Assert.Equal(before + 100, Get(p).Info.Zeny);
    }

    [Fact]
    public async Task AgitStartAndEndTellWhetherWoeWasRunning()
    {
        // ACMD_FUNC(agitstart3) / ACMD_FUNC(agitend3) (atcommand.cpp:4065-4124): missing until the batch 11 WoE run
        await using var p = await EnterAsync();
        var start = await Gm(p, "@agitstart3");
        Assert.True(start.Ok, start.Message);
        Assert.True(f.Server.World.Guilds.AgitActive(Core.Data.WoeType.ThirdEdition));
        Assert.False((await Gm(p, "@agitstart3")).Ok); // msg 750: already in progress
        Assert.True((await Gm(p, "@agitend3")).Ok);
        Assert.False(f.Server.World.Guilds.AgitActive(Core.Data.WoeType.ThirdEdition));
        Assert.False((await Gm(p, "@agitend3")).Ok); // msg 752: not in progress
    }
}

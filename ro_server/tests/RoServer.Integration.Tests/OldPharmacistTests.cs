// The old pharmacist in Alberta (rathena npc/merchants/old_pharmacist.txt): two herbs and an Empty Bottle become a potion
// for everybody, without the skill and without a failure. 12k-crafting-npcs.md §6.3 tells players to go there.
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection6.Name)]
public sealed class OldPharmacistTests(ServerFixture f)
{
    private const int BlueHerb = 510, EmptyBottle = 713, BluePotion = 505;

    /// <summary>Clicks through to the end of the dialog with these menu answers, one after the other.</summary>
    private async Task TalkAsync(TestClient c, Player p, int amount, params byte[] choices)
    {
        var npc = (uint)Assert.Single(f.Server.World.Npcs.All, n => n.Map?.Name == "alberta_in" && (n.X, n.Y) == (16, 28)).Id;
        var next = 0;
        await c.Map!.DrainAsync(0.2);
        await c.Map.SendAsync(new CzContactnpc { NpcId = npc, Type = 1 });
        while (true)
        {
            var packet = await c.Map.NextAsync(TimeSpan.FromSeconds(10)) ?? throw new TimeoutException($"the dialog stopped after {next} answers");
            switch (BitConverter.ToUInt16(packet, 0))
            {
                case ZcWaitDialog.PacketId: await c.Map.SendAsync(new CzReqNextScript { NpcId = npc }); break;
                case ZcMenuList.PacketId: await c.Map.SendAsync(new CzChooseMenu { NpcId = npc, Choice = choices[next++] }); break;
                case ZcOpenEditdlg.PacketId: await c.Map.SendAsync(new CzInputEditdlg { NpcId = npc, Value = amount }); break;
                case ZcCloseDialog.PacketId:
                    await c.Map.SendAsync(new CzCloseDialog { NpcId = npc });
                    await TestWait.Until(() => !f.Server.Npcs!.Runtime.IsBusy(p.CharId));
                    return;
            }
        }
    }

    private static int Has(Player p, int item) => p.Inventory.Where(i => i.NameId == item).Sum(i => i.Amount);

    [Fact]
    public async Task ANoviceTurnsTwoBlueHerbsIntoABluePotion()
    {
        var c = new TestClient(f);
        await using var _ = c;
        await c.EnterMapAsync(await f.NewAccountWithCharAsync("alberta_in", 18, 28));
        var cid = (int)c.CharList!.Characters[0].Gid;
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is { OnMap: true });
        var p = f.Server.World.OnlineByChar(cid)!;
        await p.Map!.Actor.Ask(() =>
        {
            p.Character.Zeny = 1_000;
            InventoryOps.Add(p, f.Server.World.Data, new InventoryItem { NameId = BlueHerb, Identify = true }, 20);
            return InventoryOps.Add(p, f.Server.World.Data, new InventoryItem { NameId = EmptyBottle, Identify = true }, 9);
        });

        await TalkAsync(c, p, 0, 1, 5, 1); // make a potion, a blue one, as many as I can
        Assert.Equal((2, 0, 9), (Has(p, BlueHerb), Has(p, EmptyBottle), Has(p, BluePotion)));
        Assert.Equal(1_000 - 9 * 30, p.Character.Zeny);
        Assert.All(p.Inventory.Where(i => i.NameId == BluePotion), i => Assert.Equal(0, i.Cards[0])); // no maker's name

        // Whoever names a number pays for all that could be made (the script takes .@max, not .@amount): 8 here, for 1.
        await p.Map.Actor.Ask(() =>
        {
            InventoryOps.Add(p, f.Server.World.Data, new InventoryItem { NameId = BlueHerb, Identify = true }, 14);
            return InventoryOps.Add(p, f.Server.World.Data, new InventoryItem { NameId = EmptyBottle, Identify = true }, 8);
        });
        await TalkAsync(c, p, 1, 1, 5, 2);
        Assert.Equal((14, 7, 10), (Has(p, BlueHerb), Has(p, EmptyBottle), Has(p, BluePotion)));
        Assert.Equal(730 - 8 * 30, p.Character.Zeny);
    }
}

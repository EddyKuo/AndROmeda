// The enchant window and the enchant grade window over a real socket: the server opens the window (as the script
// commands do through the Game API), the client sends the window's packets, and the answers and item changes are
// those of rathena's clif_parse_enchantwindow_general / clif_parse_enchantgrade_add / clif_parse_enchantgrade_start.
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection7.Name)]
public sealed class EnchantTests(ServerFixture f)
{
    private const int GrayWSuits = 450177, Amethyst = 1000405, WitchsWhiteShirt = 15282, EtelSkyblue = 1000325;

    private async Task<(TestClient Client, int CharId, Player Live)> EnterAsync()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191, 0);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        return (c, cid, f.Server.World.OnlineByChar(cid)!);
    }

    private static async Task OnMap(Player p, Action a) => await p.Map!.Actor.Ask(() => { a(); return 0; });

    private async Task<int> Give(Player p, int cid, int id, int amount, int refine)
    {
        Assert.True(f.Server.Api.Inventory.Give(new CallContext(Caller.System, cid), new ItemAmount(id, amount)).Ok);
        var index = 0;
        await OnMap(p, () => { var it = p.Inventory.First(i => i.NameId == id); it.Refine = (byte)refine; index = it.Index; });
        return index;
    }

    [Fact]
    public async Task EnchantWindowEnchantsTheItem()
    {
        var (c, cid, live) = await EnterAsync();
        await using var _ = c;
        var suit = await Give(live, cid, GrayWSuits, 1, 7);
        await Give(live, cid, Amethyst, 40, 0);
        await OnMap(live, () => live.Character.Zeny = 1_000_000);
        Assert.True(f.Server.Api.ItemUi.OpenEnchant(new CallContext(Caller.System, cid), 1).Ok);
        var open = ZcUiOpenV3.Decode(await c.Map!.ExpectAsync(ZcUiOpenV3.PacketId));
        Assert.Equal((10, 1UL), (open.UiType, open.Data));

        await c.Map.SendAsync(new CzRequestRandomEnchant { EnchantGroup = 1, Index = (short)(suit + 2) });
        var r = ZcResponseEnchant.Decode(await c.Map.ExpectAsync(ZcResponseEnchant.PacketId));
        Assert.Equal(3857, r.MsgId); // MSI_ENCHANT_SUCCESS: slot 3 always succeeds
        Assert.NotEqual(0u, r.Itid);
        Assert.Equal((int)r.Itid, live.Inventory.First(i => i.NameId == GrayWSuits).Cards[3]);
        Assert.Equal(900_000, live.Character.Zeny);
        Assert.Equal(25, live.Inventory.First(i => i.NameId == Amethyst).Amount);
    }

    [Fact]
    public async Task EnchantGradeWindowListsAndGrades()
    {
        var (c, cid, live) = await EnterAsync();
        await using var _ = c;
        var shirt = await Give(live, cid, WitchsWhiteShirt, 1, 11);
        await Give(live, cid, EtelSkyblue, 5, 0);
        await OnMap(live, () => live.Character.Zeny = 1_000_000);
        Assert.True(f.Server.Api.ItemUi.OpenEnchantGrade(new CallContext(Caller.System, cid)).Ok);
        Assert.Equal(8, ZcUiOpen.Decode(await c.Map!.ExpectAsync(ZcUiOpen.PacketId)).UiType);

        await c.Map.SendAsync(new CzGradeEnchantSelectEquipment { Index = (short)(shirt + 2) });
        var list = ZcGradeEnchantMaterialList.Decode(await c.Map.ExpectAsync(ZcGradeEnchantMaterialList.PacketId));
        Assert.Equal((short)(shirt + 2), list.Index);
        Assert.Equal(70, list.SuccessChance);
        Assert.Equal(EtelSkyblue, list.MaterialInfo[1].Nameid);
        Assert.Equal(5, list.MaterialInfo[1].Amount);

        // option 1: 5 jewels and 875000 zeny, never breaks
        await c.Map.SendAsync(new CzGradeEnchantRequest { Index = (short)(shirt + 2), MaterialIndex = 1 });
        var ack = ZcGradeEnchantAck.Decode(await c.Map.ExpectAsync(ZcGradeEnchantAck.PacketId));
        Assert.Contains(ack.Result, new[] { 0, 1 });
        var it = live.Inventory.First(i => i.NameId == WitchsWhiteShirt);
        Assert.Equal(ack.Grade, it.EnchantGrade);
        Assert.Equal(1_000_000 - 875_000, live.Character.Zeny);
        Assert.DoesNotContain(live.Inventory, i => i.NameId == EtelSkyblue);
        if (ack.Result == 0)
            Assert.Equal((uint)WitchsWhiteShirt, ZcGradeEnchantBroadcastResult.Decode(await c.Map.ExpectAsync(ZcGradeEnchantBroadcastResult.PacketId)).ItemId);
    }
}

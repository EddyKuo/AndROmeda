// The item reform window and the Laphine synthesis / upgrade windows over a real socket: using the DelayConsume item
// runs its script (item_reform(); laphine_synthesis(); laphine_upgrade();), which opens the window, then the client
// sends the window's packets (clif_parse_item_reform_start, clif_parse_laphine_synthesis, clif_parse_laphine_upgrade).
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection3.Name)]
public sealed class ReformLaphineTests(ServerFixture f)
{
    private int Id(string aegis) => f.Server.World.Data.Items.Get(aegis)!.Id;

    private async Task<(TestClient Client, int CharId, Player Live)> EnterAsync()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191, 0);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var live = f.Server.World.OnlineByChar(cid)!;
        // EnterMapAsync returns at ZC_MAPPROPERTY_R2, which the LoadEnd job sends before map.Add; wait for it to finish.
        await TestWait.Until(() => live.OnMap);
        Assert.True(live.OnMap);
        return (c, cid, live);
    }

    private async Task OnMap(Player p, Action a) => await p.Map!.Actor.Ask(() => { a(); return 0; });

    private async Task<int> Give(Player p, int cid, string aegis, int amount, int refine = 0)
    {
        var id = Id(aegis);
        Assert.True(f.Server.Api.Inventory.Give(new CallContext(Caller.System, cid), new ItemAmount(id, amount)).Ok);
        var index = 0;
        await OnMap(p, () => { var it = p.Inventory.Last(i => i.NameId == id); it.Refine = (byte)refine; index = it.Index; });
        return index;
    }

    [Fact]
    public async Task ReformWindowFromTheReformItem()
    {
        var (c, cid, live) = await EnterAsync();
        await using var _ = c;
        // item_reform.yml Thanos_W_Reform_1 (script item_reform();): Thanos_Sword +9 or more, 100 Weapon_Stone_1 and
        // 100 Gray_Shard -> Thanos_Sword_AD, refine -5
        var sword = await Give(live, cid, "Thanos_Sword", 1, 10);
        await Give(live, cid, "Weapon_Stone_1", 100);
        await Give(live, cid, "Gray_Shard", 120);
        var cube = await Give(live, cid, "Thanos_W_Reform_1", 2);

        await c.Map!.SendAsync(new CzUseItem2 { Index = (ushort)(cube + 2), Aid = c.Aid });
        Assert.Equal(Id("Thanos_W_Reform_1"), ZcOpenReformUi.Decode(await c.Map.ExpectAsync(ZcOpenReformUi.PacketId)).Itid);
        Assert.Equal(2, live.Inventory.Single(i => i.NameId == Id("Thanos_W_Reform_1")).Amount); // DelayConsume: not used up yet

        await c.Map.SendAsync(new CzItemReform { Itid = Id("Thanos_W_Reform_1"), Index = (short)(sword + 2) });
        var ack = ZcItemReformAck.Decode(await c.Map.ExpectAsync(ZcItemReformAck.PacketId));
        Assert.Equal(((short)(sword + 2), (sbyte)0), (ack.Index, ack.Result));
        await OnMap(live, () =>
        {
            var it = live.Inventory.Single(i => i.Index == sword);
            Assert.Equal((Id("Thanos_Sword_AD"), (byte)5), (it.NameId, it.Refine));
            Assert.DoesNotContain(live.Inventory, i => i.NameId == Id("Weapon_Stone_1"));
            Assert.Equal(20, live.Inventory.Single(i => i.NameId == Id("Gray_Shard")).Amount);
            Assert.Equal(1, live.Inventory.Single(i => i.NameId == Id("Thanos_W_Reform_1")).Amount); // one cube taken
        });
    }

    [Fact]
    public async Task LaphineSynthesisFromTheRecipe()
    {
        var (c, cid, live) = await EnterAsync();
        await using var _ = c;
        var materials = new List<RandomCombineItemSub>();
        foreach (var a in new[] { "S_Physical_Earring", "S_Physical_Weapon", "S_Physical_Pendant" })
            materials.Add(new RandomCombineItemSub { Index = (short)(await Give(live, cid, a, 1) + 2), Count = 1 });
        var recipe = await Give(live, cid, "Shadow_Mix_Recipe", 1);

        await c.Map!.SendAsync(new CzUseItem2 { Index = (ushort)(recipe + 2), Aid = c.Aid });
        Assert.Equal((uint)Id("Shadow_Mix_Recipe"), ZcRandomCombineItemUiOpen.Decode(await c.Map.ExpectAsync(ZcRandomCombineItemUiOpen.PacketId)).ItemId);

        await c.Map.SendAsync(new CzReqRandomCombineItem { ItemId = (uint)Id("Shadow_Mix_Recipe"), Items = materials });
        Assert.Equal(0, ZcAckRandomCombineItem.Decode(await c.Map.ExpectAsync(ZcAckRandomCombineItem.PacketId)).Result);
        Assert.DoesNotContain(live.Inventory, i => i.NameId == Id("Shadow_Mix_Recipe"));
        Assert.NotEmpty(live.Inventory); // the reward

        await c.Map.SendAsync(new CzRandomCombineItemUiClose());
        await TestWait.Until(async () => await live.Map!.Actor.Ask(() => Core.Items.ItemUiState.Of(live).LaphineSynthesis == 0));
    }

    [Fact]
    public async Task LaphineUpgradeFromTheTicket()
    {
        var (c, cid, live) = await EnterAsync();
        await using var _ = c;
        var sword = await Give(live, cid, "Ein_BHSWORD", 1);
        var box = await Give(live, cid, "Ein_Ddbox", 1);

        await c.Map!.SendAsync(new CzUseItem2 { Index = (ushort)(box + 2), Aid = c.Aid });
        Assert.Equal((uint)Id("Ein_Ddbox"), ZcRandomUpgradeItemUiOpen.Decode(await c.Map.ExpectAsync(ZcRandomUpgradeItemUiOpen.PacketId)).ItemId);

        await c.Map.SendAsync(new CzReqRandomUpgradeItem { ItemId = (uint)Id("Ein_Ddbox"), Index = (ushort)(sword + 2) });
        var preview = ZcChangeItemOption.Decode(await c.Map.ExpectAsync(ZcChangeItemOption.PacketId));
        Assert.Equal((short)(sword + 2), preview.Index);
        Assert.NotEqual(0, preview.OptionData[0].Index); // EIN_DDBOX always fills slot 1
        Assert.Equal(0, ZcAckRandomUpgradeItem.Decode(await c.Map.ExpectAsync(ZcAckRandomUpgradeItem.PacketId)).Result);
        var it = live.Inventory.Single(i => i.Index == sword);
        Assert.Equal(preview.OptionData[0].Index, it.Options[0].Id);
        Assert.DoesNotContain(live.Inventory, i => i.NameId == Id("Ein_Ddbox"));
    }
}

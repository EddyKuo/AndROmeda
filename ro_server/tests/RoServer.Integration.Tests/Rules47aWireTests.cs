// rules47a over real sockets: the pc_cant_act / pc_cant_act2 checks of the cart and ground skill packets and the "take off
// all" packet. Expected behaviour follows rathena (commit 1c33058), GPL-3.0:
// clif.cpp:12589-12612 (clif_parse_PutItemToCart / GetItemFromCart), 13099-13148 (clif_parse_UseSkillToPos / MoreInfo:
// pc_cant_act and pc_issit before the PCBLOCK_SKILL check of clif_parse_UseSkillToPosSub, 13008-13011),
// 22807-22843 (clif_parse_unequipall).
using System.Buffers.Binary;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection6.Name)]
public sealed class Rules47aWireTests(ServerFixture f)
{
    private const int RedPotion = 501;

    private static ushort Id(byte[] b) => BinaryPrimitives.ReadUInt16LittleEndian(b);

    private async Task<(TestClient Client, int CharId, Player Live)> EnterAsync(int x, int y, int group = 0)
    {
        var user = await f.NewAccountWithCharAsync("prontera", x, y, group);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        return (c, cid, f.Server.World.OnlineByChar(cid)!);
    }

    private static Task OnMap(Player p, Action a) => p.Map!.Actor.Ask(() => { a(); return 0; });

    private int PotionIndex(int cid) =>
        f.Server.Api.Player.GetDetail(new CallContext(Caller.System), cid).Value!.Items.First(i => i.ItemId == RedPotion).Index;

    [Fact]
    public async Task CartMovesAreDroppedWhileAWindowIsOpen()
    {
        var (c, cid, live) = await EnterAsync(142, 140);
        await using var _c = c;
        Assert.True(f.Server.Api.Market.SetCart(new CallContext(Caller.System, cid), 1, requireSkill: false).Ok);
        await c.Map!.ExpectAsync(ZcInventoryStart.PacketId);
        await c.Map.DrainAsync(0.5);

        await OnMap(live, () => RefineState.Of(live).UiOpen = true); // pc_cant_act2
        await c.Map.SendAsync(new CzMoveItemFromBodyToCart { Index = (short)(PotionIndex(cid) + 2), Count = 1 });
        Assert.DoesNotContain(await c.Map.DrainAsync(1), b => Id(b) == ZcAddItemToCart.PacketId);
        Assert.Empty(CartState.Of(live).Items);

        await OnMap(live, () => RefineState.Of(live).UiOpen = false);
        await c.Map.SendAsync(new CzMoveItemFromBodyToCart { Index = (short)(PotionIndex(cid) + 2), Count = 1 });
        await c.Map.ExpectAsync(ZcAddItemToCart.PacketId);
        var cartIndex = CartState.Of(live).Items.Single().Index;

        await OnMap(live, () => RefineState.Of(live).UiOpen = true);
        await c.Map.SendAsync(new CzMoveItemFromCartToBody { Index = (ushort)(cartIndex + 2), Amount = 1 });
        Assert.DoesNotContain(await c.Map.DrainAsync(1), b => Id(b) == ZcDeleteItemFromCart.PacketId);
        Assert.Single(CartState.Of(live).Items);
        await OnMap(live, () => RefineState.Of(live).UiOpen = false);
    }

    [Fact]
    public async Task AGroundSkillIsDroppedSilentlyBeforeTheSkillBlockAnswers()
    {
        var (c, _, live) = await EnterAsync(144, 140);
        await using var _c = c;
        await c.Map!.DrainAsync(0.5);
        await OnMap(live, () =>
        {
            ScriptUnits.SetBlock(live, ScriptUnits.PcBlockSkill, true);
            RefineState.Of(live).UiOpen = true;
        });
        var safetyWall = new CzUseSkillToground2 { SkillLv = 1, SkillId = 12, X = 144, Y = 141 }; // MG_SAFETYWALL
        await c.Map.SendAsync(safetyWall);
        Assert.DoesNotContain(await c.Map.DrainAsync(1), b => Id(b) == ZcMsg.PacketId); // pc_cant_act first: no MSI_BUSY

        await OnMap(live, () => RefineState.Of(live).UiOpen = false);
        await c.Map.SendAsync(safetyWall);
        Assert.Contains(await c.Map.DrainAsync(1), b => Id(b) == ZcMsg.PacketId && ZcMsg.Decode(b).MsgId == NpcClick.MsiBusy); // PCBLOCK_SKILL
        await OnMap(live, () => ScriptUnits.SetBlock(live, ScriptUnits.PcBlockSkill, false));
    }

    [Fact]
    public async Task TakeOffAllIsAnswered()
    {
        var (c, _, live) = await EnterAsync(146, 140);
        await using var _c = c;
        await c.Map!.DrainAsync(0.5);
        await c.Map.SendAsync(new CzReqTakeoffEquipAll { Location = 0xFFFFFFFF });
        Assert.Equal(0, ZcAckTakeoffEquipAll.Decode(await c.Map.ExpectAsync(ZcAckTakeoffEquipAll.PacketId)).Result);

        await OnMap(live, () => RefineState.Of(live).UiOpen = true); // pc_cant_act
        await c.Map.SendAsync(new CzReqTakeoffEquipAll { Location = 0xFFFFFFFF });
        Assert.Equal(1, ZcAckTakeoffEquipAll.Decode(await c.Map.ExpectAsync(ZcAckTakeoffEquipAll.PacketId)).Result);
        await OnMap(live, () => RefineState.Of(live).UiOpen = false);
    }
}

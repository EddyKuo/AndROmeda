// What the area sees when a player uses an item (2026-12-14, the "no potion effect" report): the packets ro_server sends
// must be the ones rathena sends, because the client picks the drinking effect itself from ZC_USE_ITEM_ACK's item id.
//   rathena src/map/clif.cpp clif_useitemack (ZC_USE_ITEM_ACK2 to AREA when it worked);
//   pc.cpp pc_itemheal -> status_heal(sd, hp, sp, 1) -> pc_heal type 1: clif_updatestatus(SP_HP) only, no ZC_RECOVERY
//   (that one is pc_heal type & 2), so a potion shows no green number from the server;
//   script.cpp BUILDIN_FUNC(specialeffect2): clif_specialeffect(sd, type, AREA) = ZC_NOTIFY_EFFECT2 on the player.
using System.Buffers.Binary;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection4.Name)]
public sealed class ItemUseEffectTests(ServerFixture f)
{
    private const int EfHeal3 = 320; // script.hpp e_effect: EF_HEAL3

    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private async Task<(TestClient Client, int CharId)> EnterAsync(int x)
    {
        var user = await f.NewAccountWithCharAsync("prontera", x, 191);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        return (c, (int)c.CharList!.Characters[0].Gid);
    }

    private Task Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private PlayerDetail Get(int charId) => f.Server.Api.Player.GetDetail(new CallContext(Caller.System), charId).Value!;

    /// <summary>Uses the item and returns what the user and the watcher got in the next second.</summary>
    private async Task<(List<byte[]> User, List<byte[]> Watcher)> UseAsync(TestClient user, int charId, TestClient watcher, int itemId)
    {
        var index = Get(charId).Items.First(i => i.ItemId == itemId).Index;
        await user.Map!.DrainAsync(0.3);
        await watcher.Map!.DrainAsync(0.3);
        await user.Map.SendAsync(new CzUseItem2 { Index = (ushort)(index + 2), Aid = user.Aid });
        var mine = user.Map.DrainAsync(1.0);
        var seen = watcher.Map.DrainAsync(1.0);
        return (await mine, await seen);
    }

    private static List<T> All<T>(List<byte[]> got, ushort id, Func<byte[], T> decode) => got.Where(p => Id(p) == id).Select(decode).ToList();

    [Fact]
    public async Task RedPotionAckGoesToTheAreaWithHpButNoRecoveryOrEffect()
    {
        var (a, aid) = await EnterAsync(156);
        await using var _a = a;
        var (b, _) = await EnterAsync(158);
        await using var _b = b;
        await Gm(aid, $"@heal -{Get(aid).Info.Hp - 1}"); // HP 1, so the potion heals in full

        var (mine, seen) = await UseAsync(a, aid, b, 501);

        // clif_useitemack: the user and everyone around get ZC_USE_ITEM_ACK with the user's id and the item id
        var ack = Assert.Single(All(mine, ZcUseItemAck.PacketId, b => ZcUseItemAck.Decode(b)));
        Assert.Equal((501u, (uint)a.Aid, (byte)1), (ack.ItemId, ack.Aid, ack.Result));
        var other = Assert.Single(All(seen, ZcUseItemAck.PacketId, b => ZcUseItemAck.Decode(b)));
        Assert.Equal((501u, (uint)a.Aid, (byte)1), (other.ItemId, other.Aid, other.Result));
        // pc_heal type 1: SP_HP through ZC_PAR_CHANGE, the value is the new HP (not max HP)
        var hp = Assert.Single(All(mine, ZcParChange.PacketId, b => ZcParChange.Decode(b)), p => p.VarId == 5);
        Assert.Equal(Get(aid).Info.Hp, hp.Count);
        Assert.True(hp.Count > 1 && hp.Count <= Get(aid).Info.MaxHp);
        // neither a green number (ZC_RECOVERY) nor a server effect: the client plays EF_POTION1 from the item id
        Assert.DoesNotContain(mine, p => Id(p) == ZcRecovery.PacketId);
        Assert.DoesNotContain(mine, p => Id(p) == ZcNotifyEffect2.PacketId);
        Assert.DoesNotContain(seen, p => Id(p) == ZcNotifyEffect2.PacketId);
    }

    [Fact]
    public async Task ItemScriptSpecialEffect2ShowsOnTheUserToTheArea()
    {
        var (a, aid) = await EnterAsync(156);
        await using var _a = a;
        var (b, _) = await EnterAsync(158);
        await using var _b = b;
        await Gm(aid, "@item 9610 1"); // E_Mysterious_Water: "specialeffect2 EF_HEAL3; sc_start2 SC_M_LIFEPOTION,..."

        var (mine, seen) = await UseAsync(a, aid, b, 9610);

        Assert.Single(All(mine, ZcUseItemAck.PacketId, b => ZcUseItemAck.Decode(b)));
        var fx = Assert.Single(All(mine, ZcNotifyEffect2.PacketId, b => ZcNotifyEffect2.Decode(b)));
        Assert.Equal(((uint)a.Aid, (uint)EfHeal3), (fx.Aid, fx.EffectId));
        var fx2 = Assert.Single(All(seen, ZcNotifyEffect2.PacketId, b => ZcNotifyEffect2.Decode(b)));
        Assert.Equal(((uint)a.Aid, (uint)EfHeal3), (fx2.Aid, fx2.EffectId));
    }
}

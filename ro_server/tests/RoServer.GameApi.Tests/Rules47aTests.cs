// rules47a: trade requests and "take off all" under pc_cant_act. Expected behaviour follows rathena (commit 1c33058),
// GPL-3.0: clif.cpp:12498-12499 (clif_parse_TradeRequest), 22807-22843 (clif_parse_unequipall), pc.hpp:1156-1168.
using RoServer.Core.Items;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class Rules47aTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private static Task<T> Run<T>(Core.Units.Player p, Func<MapInstance, T> job)
    {
        var map = p.Map!;
        return map.Actor.Ask(() => job(map));
    }

    private static Task Run(Core.Units.Player p, Action<MapInstance> job) => Run(p, map => { job(map); return 0; });

    private static List<IPacket> Sent(Core.Units.Player p)
    {
        var sent = ((FakeClient)p.Client).Sent;
        lock (sent) return [.. sent];
    }

    private static void ClearSent(Core.Units.Player p)
    {
        var sent = ((FakeClient)p.Client).Sent;
        lock (sent) sent.Clear();
    }

    private void Give(Core.Units.Player p, int nameId, int amount = 1) =>
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(p), new ItemAmount(nameId, amount)).Ok);

    [Fact]
    public async Task ATradeRequestIsDroppedWhileAWindowIsOpen()
    {
        var a = _w.AddPlayer("Trader47a");
        var b = _w.AddPlayer("Partner47a", x: 157);
        RefineState.Of(a).UiOpen = true; // pc_cant_act2 -> pc_cant_act
        ClearSent(a);
        await Run(a, map => Trade.Request(map, a, b.AccountId));
        Assert.Empty(Sent(a)); // not even basic_skill_check's failure
        RefineState.Of(a).UiOpen = false;
        await Run(a, map => Trade.Request(map, a, b.AccountId));
        Assert.Contains(Sent(a), x => x is ZcAckTouseskill); // NV_BASIC 0: basic_skill_check answers
    }

    [Fact]
    public async Task TakeOffAllRemovesTheMaskedSlotsOrAnswersFailedWhileAWindowIsOpen()
    {
        var p = _w.AddPlayer("Naked47a");
        Give(p, 2301); // Cotton Shirt (armor)
        Give(p, 2501); // Hood (garment)
        var shirt = p.Inventory.First(i => i.NameId == 2301);
        var hood = p.Inventory.First(i => i.NameId == 2501);
        await Run(p, map => EquipRequest.Wear(map, p, _w.World.Data, shirt.Index, 0x10));
        await Run(p, map => EquipRequest.Wear(map, p, _w.World.Data, hood.Index, 0x4));
        Assert.Equal(0x10u, shirt.Equip);
        Assert.Equal(0x4u, hood.Equip);

        RefineState.Of(p).UiOpen = true;
        ClearSent(p);
        await Run(p, map => EquipRequest.TakeOffAll(map, p, _w.World.Data, 0xFFFFFFFF));
        Assert.Equal(0x10u, shirt.Equip);
        Assert.Contains(Sent(p), x => x is ZcAckTakeoffEquipAll { Result: 1 });
        RefineState.Of(p).UiOpen = false;

        ClearSent(p);
        await Run(p, map => EquipRequest.TakeOffAll(map, p, _w.World.Data, 0x10)); // EQP_ARMOR only
        Assert.Equal(0u, shirt.Equip);
        Assert.Equal(0x4u, hood.Equip);
        var sent = Sent(p);
        Assert.IsType<ZcAckTakeoffEquipAll>(sent[^1]); // after the unequip acks
        Assert.Equal(0, ((ZcAckTakeoffEquipAll)sent[^1]).Result);
        Assert.Contains(sent, x => x is ZcReqTakeoffEquipAck { Flag: 0 });
    }
}

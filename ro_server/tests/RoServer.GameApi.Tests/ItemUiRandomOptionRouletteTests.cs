// ItemUi random option and roulette operations (GameApi/ItemUi.RandomOption.cs, ItemUi.Roulette.cs): permissions,
// and each operation on a world with the real rAthena tables.
using RoServer.Core.Items;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class ItemUiRandomOptionRouletteTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();
    private const int CottonShirt = 2302;

    // One letter per caller of PermissionTests.Callers (Y allowed, . denied).
    [Theory]
    [InlineData("ItemUi.GetEquipOptions",   "YYYYYYYYY")]
    [InlineData("ItemUi.SetEquipOption",    "YYY.YY.YY")]
    [InlineData("ItemUi.RollGroup",         "YYYYYYYYY")]
    [InlineData("ItemUi.ApplyGroup",        "YYY.YY.YY")]
    [InlineData("ItemUi.OpenRoulette",      "YYY.YY.YY")]
    [InlineData("ItemUi.SpinRoulette",      "YYY.YY.YY")]
    [InlineData("ItemUi.ClaimRoulette",     "YYY.YY.YY")]
    [InlineData("ItemUi.GetRoulettePoints", "YYYYYYYYY")]
    [InlineData("ItemUi.AddRoulettePoints", "YYY.YY.YY")]
    public void Permissions_(string op, string expected)
    {
        var actual = new string(PermissionTests.Callers.Select(c => Permissions.Allowed(c, op) ? 'Y' : '.').ToArray());
        Assert.Equal(expected, actual);
    }

    private Core.Items.InventoryItem WearShirt(Core.Units.Player p)
    {
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.Ok, _w.Api.Inventory.Give(ctx, new ItemAmount(CottonShirt, 1)).Code);
        var m = _w.World.Map("prontera")!;
        var it = p.Inventory.Single(i => i.NameId == CottonShirt);
        Assert.True(m.Actor.Ask(() => InventoryOps.Equip(p, _w.World.Data, it.Index, (uint)Core.Data.EquipPos.Armor)).Result);
        return it;
    }

    [Fact]
    public void SetAndGetEquipOptions()
    {
        var p = _w.AddPlayer("RdmOpt1");
        var ctx = TestWorld.Npc(p);
        var ui = _w.Api.ItemUi;
        Assert.Equal(ResultCode.NotFound, ui.GetEquipOptions(ctx, EquipSlots.Armor).Code);
        Assert.Equal(ResultCode.InvalidArgument, ui.GetEquipOptions(ctx, 99).Code);
        WearShirt(p);
        var str = _w.World.Data.ItemUi.RandomOptions.OptionId("VAR_STRAMOUNT")!.Value;
        Assert.Equal(ResultCode.Ok, ui.SetEquipOption(ctx, EquipSlots.Armor, 0, new RandomOptionValue(str, 4, 0)).Code);
        var got = ui.GetEquipOptions(ctx, EquipSlots.Armor);
        Assert.True(got.Ok);
        Assert.Equal(5, got.Value!.Count);
        Assert.Equal(new RandomOptionValue(str, 4, 0), got.Value[0]);
        Assert.Equal(new RandomOptionValue(0, 0, 0), got.Value[1]);

        Assert.Equal(ResultCode.NotFound, ui.SetEquipOption(ctx, EquipSlots.Armor, 0, new RandomOptionValue(65000, 1, 0)).Code);
        Assert.Equal(ResultCode.InvalidArgument, ui.SetEquipOption(ctx, EquipSlots.Armor, 5, new RandomOptionValue(str, 1, 0)).Code);
        Assert.Equal(ResultCode.NotFound, ui.SetEquipOption(ctx, EquipSlots.HeadTop, 0, new RandomOptionValue(str, 1, 0)).Code);
        Assert.Equal(ResultCode.NotPermitted, ui.SetEquipOption(new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId), EquipSlots.Armor, 0,
            new RandomOptionValue(str, 1, 0)).Code);
    }

    [Fact]
    public void RollAndApplyGroup()
    {
        var p = _w.AddPlayer("RdmOpt2");
        var ctx = TestWorld.Npc(p);
        var ui = _w.Api.ItemUi;
        Assert.Equal(ResultCode.NotFound, ui.RollGroup(ctx, 65000).Code);
        var roll = ui.RollGroup(new CallContext(Caller.System), 1); // Group_1: one must slot
        Assert.True(roll.Ok);
        Assert.Equal(5, roll.Value!.Count);
        Assert.NotEqual(0, roll.Value[0].Id);
        Assert.Equal(0, roll.Value[1].Id);

        var it = WearShirt(p);
        var applied = ui.ApplyGroup(ctx, it.Index, 1);
        Assert.True(applied.Ok, applied.Code.ToString());
        Assert.Equal(it.Options[0].Id, applied.Value![0].Id);
        Assert.NotEqual(0u, it.Equip); // still worn
        Assert.Equal(ResultCode.NotFound, ui.ApplyGroup(ctx, 999, 1).Code);
    }

    [Fact]
    public void RoulettePointsSpinAndClaim()
    {
        var p = _w.AddPlayer("Roulette1");
        var ctx = TestWorld.Npc(p);
        var ui = _w.Api.ItemUi;
        Assert.Equal(new RoulettePoints(0, 0, 0), ui.GetRoulettePoints(ctx).Value);
        Assert.Equal(ResultCode.InvalidArgument, ui.AddRoulettePoints(ctx, 0, 0, -1).Code);
        Assert.Equal(new RoulettePoints(0, 10, 1), ui.AddRoulettePoints(ctx, 0, 10, 1).Value);

        Assert.Equal(ResultCode.Ok, ui.OpenRoulette(ctx).Code);
        Assert.Single(((FakeClient)p.Client).Sent.OfType<ZcAckOpenRoulette>());

        var spin = ui.SpinRoulette(ctx);
        Assert.True(spin.Ok, spin.Code.ToString());
        Assert.Equal(new RoulettePoints(0, 10, 0), spin.Value!.Points); // bronze is spent first
        Assert.Equal(0, spin.Value.Stage);
        Assert.NotEqual(0, spin.Value.ItemId);
        Assert.Equal(ResultCode.Unavailable, ui.SpinRoulette(ctx).Code); // the wheel still turns

        Assert.Equal(ResultCode.Unavailable, ui.ClaimRoulette(ctx).Code);
        ItemUiState.Of(p).RouletteTick = 0; // as if the wheel stopped
        var claim = ui.ClaimRoulette(ctx);
        Assert.True(claim.Ok, claim.Code.ToString());
        Assert.Equal((int)RouletteRecv.Success, claim.Value!.Result);
        Assert.Equal(spin.Value.ItemId, claim.Value.ItemId);
        Assert.Contains(p.Inventory, i => i.NameId == spin.Value.ItemId);
        Assert.Equal(ResultCode.NoSubject, ui.SpinRoulette(new CallContext(Caller.System)).Code);
    }
}

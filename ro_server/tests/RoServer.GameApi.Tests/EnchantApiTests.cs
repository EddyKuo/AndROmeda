// ItemUi enchant window and enchant grade window operations (GameApi/ItemUi.Enchant.cs): permissions, every result
// code, and that a rejected request changes nothing. Real Renewal item_enchant.yml / enchantgrade.yml.
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class EnchantApiTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private const int GrayWSuits = 450177, Amethyst = 1000405, WitchsWhiteShirt = 15282, EtelSkyblue = 1000325, RedPotion = 501;

    [Theory]
    [InlineData("ItemUi.OpenEnchant",       "YYY.YY.YY")]
    [InlineData("ItemUi.OpenEnchantGroup",  "YYYYYYYYY")]
    [InlineData("ItemUi.Enchant",           "YYY.YY.YY")]
    [InlineData("ItemUi.PerfectEnchant",    "YYY.YY.YY")]
    [InlineData("ItemUi.UpgradeEnchant",    "YYY.YY.YY")]
    [InlineData("ItemUi.ResetEnchant",      "YYY.YY.YY")]
    [InlineData("ItemUi.CloseEnchant",      "YYY.YY.YY")]
    [InlineData("ItemUi.OpenEnchantGrade",  "YYY.YY.YY")]
    [InlineData("ItemUi.GradeEnchant",      "YYY.YY.YY")]
    [InlineData("ItemUi.CloseEnchantGrade", "YYY.YY.YY")]
    public void Permissions_(string op, string expected)
    {
        var actual = new string(PermissionTests.Callers.Select(c => Permissions.Allowed(c, op) ? 'Y' : '.').ToArray());
        Assert.Equal(expected, actual);
    }

    private void OnMap(Player p, Action a)
    {
        var m = p.Map!;
        m.Actor.Ask(() => { a(); return 0; }).Wait();
    }

    private Player Setup(string name, int zeny, params (int Id, int Amount, int Refine)[] items)
    {
        var p = _w.AddPlayer(name);
        var ctx = TestWorld.Npc(p);
        foreach (var (id, amount, _) in items) Assert.Equal(ResultCode.Ok, _w.Api.Inventory.Give(ctx, new ItemAmount(id, amount)).Code);
        OnMap(p, () =>
        {
            p.Character.Zeny = zeny;
            foreach (var (id, _, refine) in items)
                if (refine > 0) p.Inventory.First(i => i.NameId == id).Refine = (byte)refine;
        });
        return p;
    }

    private static int Index(Player p, int id) => p.Inventory.First(i => i.NameId == id).Index;

    private static string State(Player p) => $"z{p.Character.Zeny} " + string.Join(",", p.Inventory.OrderBy(i => i.Index)
        .Select(i => $"{i.Index}:{i.NameId}x{i.Amount}r{i.Refine}g{i.EnchantGrade}[{string.Join("/", i.Cards)}]"));

    [Fact]
    public void EnchantWindowRoundTrip()
    {
        var p = Setup("Enc1", 1_000_000, (GrayWSuits, 1, 7), (Amethyst, 40, 0));
        var ctx = TestWorld.Npc(p);
        var ui = _w.Api.ItemUi;
        var suit = Index(p, GrayWSuits);
        Assert.Equal(ResultCode.Unavailable, ui.Enchant(ctx, 1, suit).Code); // not open
        Assert.Equal(ResultCode.NotFound, ui.OpenEnchant(ctx, 999_999).Code);
        Assert.Equal(ResultCode.Ok, ui.OpenEnchant(ctx, 1).Code);
        Assert.Equal(1, ui.OpenEnchantGroup(ctx).Value);
        Assert.Equal(ResultCode.NotFound, ui.Enchant(ctx, 1, 90).Code);
        Assert.Equal(ResultCode.Unavailable, ui.PerfectEnchant(ctx, 1, suit, RedPotion).Code); // not a perfect enchant
        Assert.Equal(ResultCode.Unavailable, ui.UpgradeEnchant(ctx, 1, suit, 3).Code); // nothing to upgrade
        Assert.Equal(ResultCode.Unavailable, ui.ResetEnchant(ctx, 1, suit).Code); // nothing to reset
        var r = ui.Enchant(ctx, 1, suit);
        Assert.Equal(ResultCode.Ok, r.Code);
        Assert.True(r.Value!.Success); // slot 3 has no failure chance
        Assert.Equal(r.Value.EnchantItemId, p.Inventory.First(i => i.NameId == GrayWSuits).Cards[3]);
        Assert.Equal(900_000, p.Character.Zeny);
        Assert.Equal(0, ui.OpenEnchantGroup(ctx).Value); // the result closes the window
        var client = (FakeClient)p.Client;
        lock (client.Sent) Assert.Single(client.Sent.OfType<ZcResponseEnchant>());

        Assert.Equal(ResultCode.Ok, ui.OpenEnchant(ctx, 1).Code);
        Assert.Equal(ResultCode.Ok, ui.CloseEnchant(ctx).Code);
        Assert.Equal(0, ui.OpenEnchantGroup(ctx).Value);
    }

    [Fact]
    public void EnchantShortagesChangeNothing()
    {
        var p = Setup("Enc2", 50_000, (GrayWSuits, 1, 7), (Amethyst, 40, 0));
        var ctx = TestWorld.Npc(p);
        var ui = _w.Api.ItemUi;
        var suit = Index(p, GrayWSuits);
        var before = State(p);
        ui.OpenEnchant(ctx, 1);
        Assert.Equal(ResultCode.NotEnoughZeny, ui.Enchant(ctx, 1, suit).Code);
        OnMap(p, () => { p.Character.Zeny = 1_000_000; p.Inventory.First(i => i.NameId == Amethyst).Amount = 10; });
        before = State(p);
        Assert.Equal(ResultCode.NotEnoughItems, ui.Enchant(ctx, 1, suit).Code);
        Assert.Equal(before, State(p));
    }

    [Fact]
    public void OverweightKeepsTheWindowClosed()
    {
        var p = Setup("Enc3", 0);
        OnMap(p, () => p.Status.Weight = p.Status.MaxWeight);
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.Overweight, _w.Api.ItemUi.OpenEnchant(ctx, 1).Code);
        Assert.Equal(0, _w.Api.ItemUi.OpenEnchantGroup(ctx).Value);
    }

    [Fact]
    public void EnchantGradeResultsAndRejections()
    {
        var p = Setup("Grade1", 100, (WitchsWhiteShirt, 1, 11), (EtelSkyblue, 20, 0), (RedPotion, 1, 0));
        var ctx = TestWorld.Npc(p);
        var ui = _w.Api.ItemUi;
        var shirt = Index(p, WitchsWhiteShirt);
        Assert.Equal(ResultCode.Unavailable, ui.GradeEnchant(ctx, shirt, 1, 0).Code); // not open
        Assert.Equal(ResultCode.Ok, ui.OpenEnchantGrade(ctx).Code);
        Assert.Equal(ResultCode.NotFound, ui.GradeEnchant(ctx, 90, 1, 0).Code);
        Assert.Equal(ResultCode.Unavailable, ui.GradeEnchant(ctx, Index(p, RedPotion), 1, 0).Code);
        Assert.Equal(ResultCode.Unavailable, ui.GradeEnchant(ctx, shirt, 9, 0).Code); // no option 9
        var before = State(p);
        Assert.Equal(ResultCode.NotEnoughZeny, ui.GradeEnchant(ctx, shirt, 1, 0).Code);
        OnMap(p, () => p.Character.Zeny = 100_000_000);
        Assert.Equal(ResultCode.NotEnoughItems, ui.GradeEnchant(ctx, shirt, 1, 5).Code); // no blessing dust
        Assert.Equal(before.Split(' ')[1], State(p).Split(' ')[1]);
        // option 1 cannot break or downgrade: every attempt either raises the grade or fails
        var r = ui.GradeEnchant(ctx, shirt, 1, 0);
        Assert.Equal(ResultCode.Ok, r.Code);
        Assert.Contains(r.Value!.Status, new[] { GradeEnchantStatus.Success, GradeEnchantStatus.Failed });
        var it = p.Inventory.First(i => i.NameId == WitchsWhiteShirt);
        Assert.Equal(r.Value.Grade, it.EnchantGrade);
        Assert.Equal(r.Value.Status == GradeEnchantStatus.Success ? 0 : 11, it.Refine);
        Assert.Equal(15, p.Inventory.First(i => i.NameId == EtelSkyblue).Amount);
        var client = (FakeClient)p.Client;
        lock (client.Sent) Assert.Single(client.Sent.OfType<ZcGradeEnchantAck>());
        Assert.Equal(ResultCode.Ok, ui.CloseEnchantGrade(ctx).Code);
        Assert.Equal(ResultCode.Unavailable, ui.GradeEnchant(ctx, shirt, 1, 0).Code);
    }

    [Fact]
    public void NoSubjectAndDenied()
    {
        var ui = _w.Api.ItemUi;
        Assert.Equal(ResultCode.NoSubject, ui.OpenEnchantGrade(new CallContext(Caller.System)).Code);
        Assert.Equal(ResultCode.NotPermitted, ui.Enchant(new CallContext(Caller.McpTool(McpLevel.Observe), 1), 1, 0).Code);
    }
}

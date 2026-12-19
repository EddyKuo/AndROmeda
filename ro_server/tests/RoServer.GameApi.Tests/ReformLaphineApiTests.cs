// ItemUi reform and Laphine operations (GameApi/ItemUi.Reform.cs, ItemUi.Laphine.cs): permissions, every result code,
// and that a rejected request changes nothing. Real Renewal item_reform.yml / laphine_synthesis.yml / laphine_upgrade.yml.
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class ReformLaphineApiTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    [Theory]
    [InlineData("ItemUi.OpenReform",            "YYY.YY.YY")]
    [InlineData("ItemUi.CloseReform",           "YYY.YY.YY")]
    [InlineData("ItemUi.Reform",                "YYY.YY.YY")]
    [InlineData("ItemUi.OpenLaphineSynthesis",  "YYY.YY.YY")]
    [InlineData("ItemUi.CloseLaphineSynthesis", "YYY.YY.YY")]
    [InlineData("ItemUi.LaphineSynthesize",     "YYY.YY.YY")]
    [InlineData("ItemUi.OpenLaphineUpgrade",    "YYY.YY.YY")]
    [InlineData("ItemUi.CloseLaphineUpgrade",   "YYY.YY.YY")]
    [InlineData("ItemUi.LaphineUpgrade",        "YYY.YY.YY")]
    public void Permissions_(string op, string expected)
    {
        var actual = new string(PermissionTests.Callers.Select(c => Permissions.Allowed(c, op) ? 'Y' : '.').ToArray());
        Assert.Equal(expected, actual);
    }

    private int Id(string aegis) => _w.World.Data.Items.Get(aegis)!.Id;

    private void OnMap(Player p, Action a)
    {
        p.Map!.Actor.Ask(() => { a(); return 0; }).Wait();
    }

    private Player Setup(string name, params (string Aegis, int Amount, int Refine)[] items)
    {
        var p = _w.AddPlayer(name);
        var ctx = TestWorld.Npc(p);
        foreach (var (aegis, amount, _) in items) Assert.Equal(ResultCode.Ok, _w.Api.Inventory.Give(ctx, new ItemAmount(Id(aegis), amount)).Code);
        OnMap(p, () =>
        {
            foreach (var (aegis, _, refine) in items)
                if (refine > 0) p.Inventory.First(i => i.NameId == Id(aegis)).Refine = (byte)refine;
        });
        return p;
    }

    private int Index(Player p, string aegis) => p.Inventory.First(i => i.NameId == Id(aegis)).Index;

    private static string State(Player p) => string.Join(",", p.Inventory.OrderBy(i => i.Index)
        .Select(i => $"{i.Index}:{i.NameId}x{i.Amount}r{i.Refine}o{i.Options.Length}"));

    private static List<T> Sent<T>(Player p)
    {
        var client = (FakeClient)p.Client;
        lock (client.Sent) return client.Sent.OfType<T>().ToList();
    }

    [Fact]
    public void ReformResults()
    {
        var p = Setup("Ref1", ("Avd_Knife", 1, 3), ("Jellopy", 9, 0), ("Red_Potion", 1, 0));
        var ctx = TestWorld.Npc(p);
        var ui = _w.Api.ItemUi;
        var reform = Id("IDTest_Special");
        var knife = Index(p, "Avd_Knife");
        Assert.Equal(ResultCode.Unavailable, ui.Reform(ctx, reform, knife).Code);   // not open
        Assert.Equal(ResultCode.InvalidArgument, ui.OpenReform(ctx, 0).Code);       // no used item
        Assert.Equal(ResultCode.NotFound, ui.OpenReform(ctx, 999_999_999).Code);
        Assert.Equal(ResultCode.NotFound, ui.OpenReform(ctx, Id("Red_Potion")).Code); // not a reform item
        Assert.Equal(ResultCode.Ok, ui.OpenReform(ctx, reform).Code);
        Assert.Equal(reform, Assert.Single(Sent<ZcOpenReformUi>(p)).Itid);
        Assert.Equal(ResultCode.Unavailable, ui.Reform(ctx, Id("Ein_Ddbox"), knife).Code); // another window
        Assert.Equal(ResultCode.InvalidArgument, ui.Reform(ctx, reform, 150).Code);       // empty index
        Assert.Equal(ResultCode.InvalidArgument, ui.Reform(ctx, reform, Index(p, "Red_Potion")).Code); // not a base item
        var before = State(p);
        Assert.Equal(ResultCode.NotEnoughItems, ui.Reform(ctx, reform, knife).Code);
        Assert.Equal(before, State(p));
        _w.Api.Inventory.Give(ctx, new ItemAmount(Id("Jellopy"), 1));
        Assert.Equal(ResultCode.Ok, ui.Reform(ctx, reform, knife).Code);
        var it = p.Inventory.Single(i => i.Index == knife);
        Assert.Equal((Id("Tsurugi_"), (byte)6), (it.NameId, it.Refine));
        Assert.Equal(0, p.Inventory.Count(i => i.NameId == Id("Jellopy")));
        Assert.Single(Sent<ZcItemReformAck>(p));
        Assert.Equal(ResultCode.Unavailable, ui.Reform(ctx, reform, knife).Code); // success closed the window

        Assert.Equal(ResultCode.Ok, ui.OpenReform(ctx, reform).Code);
        Assert.Equal(ResultCode.Ok, ui.CloseReform(ctx).Code);
        Assert.Equal(ResultCode.Unavailable, ui.Reform(ctx, reform, knife).Code);
    }

    [Fact]
    public void LaphineSynthesisResults()
    {
        var p = Setup("Lap1", ("S_Physical_Earring", 1, 0), ("S_Physical_Weapon", 1, 0), ("S_Physical_Pendant", 1, 0), ("Red_Potion", 2, 0));
        var ctx = TestWorld.Npc(p);
        var ui = _w.Api.ItemUi;
        var recipe = Id("Shadow_Mix_Recipe");
        var m = new[] { "S_Physical_Earring", "S_Physical_Weapon", "S_Physical_Pendant" }.Select(a => new LaphineMaterial(Index(p, a), 1)).ToList();
        Assert.Equal(ResultCode.Unavailable, ui.LaphineSynthesize(ctx, recipe, m).Code); // not open
        Assert.Equal(ResultCode.InvalidArgument, ui.OpenLaphineSynthesis(ctx, 0).Code);
        Assert.Equal(ResultCode.NotFound, ui.OpenLaphineSynthesis(ctx, Id("Red_Potion")).Code);
        Assert.Equal(ResultCode.Ok, ui.OpenLaphineSynthesis(ctx, recipe).Code);
        Assert.Equal(ResultCode.Unavailable, ui.OpenLaphineSynthesis(ctx, recipe).Code); // already open
        Assert.Equal((uint)recipe, Assert.Single(Sent<ZcRandomCombineItemUiOpen>(p)).ItemId);
        Assert.Equal(ResultCode.InvalidArgument, ui.LaphineSynthesize(ctx, recipe, null!).Code);
        Assert.Equal(ResultCode.InvalidArgument, ui.LaphineSynthesize(ctx, recipe, m.Take(2).ToList()).Code);
        Assert.Equal(ResultCode.InvalidArgument, ui.LaphineSynthesize(ctx, recipe, [m[0], m[1], new LaphineMaterial(Index(p, "Red_Potion"), 1)]).Code);
        var before = State(p);
        Assert.Equal(ResultCode.NotEnoughItems, ui.LaphineSynthesize(ctx, recipe, [m[0], m[1], m[2] with { Count = 2 }]).Code);
        Assert.Equal(before, State(p));
        Assert.Equal(ResultCode.Ok, ui.LaphineSynthesize(ctx, recipe, m).Code);
        Assert.All(m, x => Assert.DoesNotContain(p.Inventory, i => i.Index == x.Index && i.NameId == Id("S_Physical_Earring")));
        Assert.Equal(2, p.Inventory.First(i => i.NameId == Id("Red_Potion")).Amount);
        Assert.Contains(Sent<ZcAckRandomCombineItem>(p), a => a.Result == 0);
        Assert.Equal(ResultCode.Ok, ui.CloseLaphineSynthesis(ctx).Code);
        Assert.Equal(ResultCode.Unavailable, ui.LaphineSynthesize(ctx, recipe, m).Code);
    }

    [Fact]
    public void LaphineUpgradeResults()
    {
        var p = Setup("Lap2", ("Metal_Katar", 1, 2), ("Metal_Rifine_Ticket", 1, 0), ("Red_Potion", 1, 0));
        var ctx = TestWorld.Npc(p);
        var ui = _w.Api.ItemUi;
        var ticket = Id("Metal_Rifine_Ticket");
        var katar = Index(p, "Metal_Katar");
        Assert.Equal(ResultCode.Unavailable, ui.LaphineUpgrade(ctx, ticket, katar).Code); // not open
        Assert.Equal(ResultCode.InvalidArgument, ui.OpenLaphineUpgrade(ctx).Code);        // no used item
        // open as the item script would have (laphine_upgrade needs sd->itemid)
        OnMap(p, () => Laphine.OpenUpgrade(p, _w.World.Data.ItemUi.Laphine.FindUpgrade(ticket)!, fromItem: true));
        Assert.Equal(ResultCode.Unavailable, ui.LaphineUpgrade(ctx, Id("Ein_Ddbox"), katar).Code);
        Assert.Equal(ResultCode.InvalidArgument, ui.LaphineUpgrade(ctx, ticket, Index(p, "Red_Potion")).Code); // not a target
        Assert.Equal(ResultCode.InvalidArgument, ui.LaphineUpgrade(ctx, ticket, 150).Code);
        Assert.Equal(ResultCode.Ok, ui.LaphineUpgrade(ctx, ticket, katar).Code);
        Assert.Equal(7, p.Inventory.Single(i => i.Index == katar).Refine);
        Assert.DoesNotContain(p.Inventory, i => i.NameId == ticket);
        Assert.Single(Sent<ZcChangeItemOption>(p));
        Assert.Equal(ResultCode.NotEnoughItems, ui.LaphineUpgrade(ctx, ticket, katar).Code); // the ticket is gone
        Assert.Equal(ResultCode.Ok, ui.CloseLaphineUpgrade(ctx).Code);
        Assert.Equal(ResultCode.Unavailable, ui.LaphineUpgrade(ctx, ticket, katar).Code);
    }
}

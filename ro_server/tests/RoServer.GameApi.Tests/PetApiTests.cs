// The Pet group (PRD §5.4): permissions and result codes, and a makepet / hatch / command round on the Renewal pet_db.
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class PetApiTests
{
    private const int PoringId = 1002, PoringEgg = 9001, UnripeApple = 619;

    // One letter per caller of PermissionTests.Callers (Y allowed, . denied).
    [Theory]
    [InlineData("Pet.StartCapture", "YYY.YY.YY")]
    [InlineData("Pet.OpenEggList",  "YYY.YY.YY")]
    [InlineData("Pet.Make",         "YYY.YY.YY")]
    [InlineData("Pet.CreateEgg",    "YYY.YY.YY")]
    [InlineData("Pet.Command",      "YYY.YY.YY")]
    [InlineData("Pet.SetIntimacy",  "YYY.YY.YY")]
    [InlineData("Pet.SetHunger",    "YYY.YY.YY")]
    [InlineData("Pet.GetInfo",      "YYYYYYYYY")]
    public void Permissions_(string op, string expected)
    {
        var actual = new string(PermissionTests.Callers.Select(c => Permissions.Allowed(c, op) ? 'Y' : '.').ToArray());
        Assert.Equal(expected, actual);
    }

    private static void WaitFor(Func<bool> done)
    {
        TestWait.UntilSync(done);
        Assert.True(done());
    }

    [Fact]
    public void ResultCodes()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("PetCodes");
        var ctx = TestWorld.Npc(p);
        var observer = new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId);
        Assert.Equal(ResultCode.NotPermitted, w.Api.Pet.Make(observer, PoringId).Code);
        Assert.Equal(ResultCode.NoSubject, w.Api.Pet.Make(new CallContext(Caller.Npc(1)), PoringId).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Pet.Make(ctx, 1001).Code);            // Scorpion is no pet
        Assert.Equal(ResultCode.NotFound, w.Api.Pet.StartCapture(ctx, 99_999_999, PetCatchMode.Normal).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Pet.StartCapture(ctx, UnripeApple, (PetCatchMode)7).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Pet.GetInfo(observer, p.CharId).Code);   // no pet out
        Assert.Equal(ResultCode.NotFound, w.Api.Pet.SetIntimacy(ctx, 500).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Pet.SetIntimacy(ctx, 1001).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Pet.SetHunger(ctx, -1).Code);
        Assert.Equal(ResultCode.Unavailable, w.Api.Pet.Command(ctx, PetCommand.Feed).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Pet.Command(ctx, (PetCommand)9).Code);
        Assert.True(w.Api.Pet.StartCapture(ctx, UnripeApple, PetCatchMode.Normal).Ok);
        WaitFor(() => ((FakeClient)p.Client).Sent.OfType<ZcStartCapture>().Any());
    }

    [Fact]
    public async Task MakeHatchReadAndReturnAPet()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("PetOwner");
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Pet.Make(ctx, PoringId).Ok);
        await TestWait.Until(async () => await p.Map!.Actor.Ask(() => p.Inventory.Any(it => it.NameId == PoringEgg)));
        Assert.True(w.Api.Pet.OpenEggList(ctx).Ok);
        var egg = await p.Map!.Actor.Ask(() => p.Inventory.Single(i => i.NameId == PoringEgg));
        await p.Map.Actor.Ask(() => { PetPort.SelectEgg(p, egg.Index, w.World.Data, w.World.NewUnitId); return 0; });
        var info = w.Api.Pet.GetInfo(new CallContext(Caller.McpTool(McpLevel.Observe)), p.CharId);
        Assert.True(info.Ok, info.Code.ToString());
        Assert.Equal((PoringId, "Poring", 250, 100, PoringEgg, 531), (info.Value!.Class, info.Value.Name, info.Value.Intimacy, info.Value.Hunger, info.Value.EggId, info.Value.FoodId));
        Assert.Equal("prontera", info.Value.Position.Map);
        Assert.Equal(ResultCode.Unavailable, w.Api.Pet.OpenEggList(ctx).Code); // a pet is out already
        Assert.True(w.Api.Pet.SetIntimacy(ctx, 920).Ok);
        Assert.True(w.Api.Pet.SetHunger(ctx, 40).Ok);
        Assert.Equal((920, 40), (w.Api.Pet.GetInfo(ctx, p.CharId).Value!.Intimacy, w.Api.Pet.GetInfo(ctx, p.CharId).Value!.Hunger));
        Assert.True(w.Api.Pet.Command(ctx, PetCommand.ReturnToEgg).Ok);
        Assert.Equal(ResultCode.NotFound, w.Api.Pet.GetInfo(ctx, p.CharId).Code);
    }
}

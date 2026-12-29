// The Homunculus and Mercenary groups (PRD §5.4): permissions, result codes, and a create / level / evolve / dismiss
// round on the Renewal homunculus_db and mercenary_db.
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class CompanionApiTests
{
    private const int Lif = 6001, LifH = 6009, ArcherMerc01 = 6017;

    // One letter per caller of PermissionTests.Callers (Y allowed, . denied).
    [Theory]
    [InlineData("Homunculus.Get",         "YYYYYYYYY")]
    [InlineData("Homunculus.Create",      "YYY.YY.YY")]
    [InlineData("Homunculus.Call",        "YYY.YY.YY")]
    [InlineData("Homunculus.Vaporize",    "YYY.YY.YY")]
    [InlineData("Homunculus.Resurrect",   "YYY.YY.YY")]
    [InlineData("Homunculus.LevelUp",     "YYY.YY.YY")]
    [InlineData("Homunculus.Evolve",      "YYY.YY.YY")]
    [InlineData("Homunculus.GainExp",     "YYY.YY.YY")]
    [InlineData("Homunculus.SetIntimacy", "YYY.YY.YY")]
    [InlineData("Homunculus.SetHunger",   "YYY.YY.YY")]
    [InlineData("Homunculus.AddIntimacy", "YYY.YY.YY")]
    [InlineData("Mercenary.Get",          "YYYYYYYYY")]
    [InlineData("Mercenary.Create",       "YYY.YY.YY")]
    [InlineData("Mercenary.Dismiss",      "YYY.YY.YY")]
    [InlineData("Mercenary.Heal",         "YYY.YY.YY")]
    [InlineData("Unit.GetElemental",      "YYYYYYYYY")]
    [InlineData("Unit.OpenCookingList",   "YYY.YY.YY")]
    [InlineData("Guild.GiveExp",          "YYY.YY.YY")]
    public void Permissions_(string op, string expected)
    {
        var actual = new string(PermissionTests.Callers.Select(c => Permissions.Allowed(c, op) ? 'Y' : '.').ToArray());
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ResultCodes()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("HomCodes");
        var ctx = TestWorld.Npc(p);
        var observer = new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId);
        Assert.Equal(ResultCode.NotPermitted, w.Api.Homunculus.Create(observer, Lif).Code);
        Assert.Equal(ResultCode.NoSubject, w.Api.Homunculus.Create(new CallContext(Caller.Npc(1)), Lif).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Homunculus.Create(ctx, 6000).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Homunculus.Create(ctx, 6053).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Homunculus.Get(observer, p.CharId).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Homunculus.LevelUp(ctx, 1).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Homunculus.LevelUp(ctx, 0).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Homunculus.Evolve(ctx, false).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Homunculus.Resurrect(ctx, 0).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Mercenary.Get(observer, p.CharId).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Mercenary.Create(ctx, 1002, 60_000).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Mercenary.Create(ctx, ArcherMerc01, 0).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Mercenary.Dismiss(ctx, 2).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Mercenary.Dismiss(ctx, 4).Code);
    }

    /// <summary>The operations behind the items' commands addhomintimacy, mercenary_heal, geteleminfo and guildgetexp.</summary>
    [Fact]
    public void WhatTheCompanionsItemsDo()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("HomItems");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.NotFound, w.Api.Homunculus.AddIntimacy(ctx, 100).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Mercenary.Heal(ctx, 1000, 0).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.GetElemental(ctx, p.CharId).Code);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Guild.GiveExp(ctx, 0).Code);
        Assert.Equal(ResultCode.NotFound, w.Api.Guild.GiveExp(ctx, 1_000_000).Code);
        Assert.True(w.Api.Homunculus.Create(ctx, Lif).Ok);
        Assert.True(w.Api.Homunculus.SetIntimacy(ctx, 500).Ok);
        Assert.True(w.Api.Homunculus.AddIntimacy(ctx, 100).Ok);
        Assert.Equal(50_100, p.Homun!.Intimacy);
        Assert.True(w.Api.Homunculus.AddIntimacy(ctx, -60_000).Ok);
        Assert.Equal(0, p.Homun!.Intimacy);
        Assert.True(w.Api.Mercenary.Create(ctx, ArcherMerc01, 60_000).Ok);
        p.Merc!.SetVitals(10, 5);
        Assert.True(w.Api.Mercenary.Heal(ctx, 50, 5).Ok);
        Assert.Equal((60, 10), (p.Merc.Hp, p.Merc.Sp));
    }

    [Fact]
    public void CreateLevelEvolveAndRest()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("HomOwner");
        var ctx = TestWorld.Npc(p);
        var created = w.Api.Homunculus.Create(ctx, Lif);
        Assert.True(created.Ok);
        Assert.Equal(1, created.Value!.Level);
        Assert.Equal("prontera", created.Value.Position?.Map);
        Assert.Equal(ResultCode.Unavailable, w.Api.Homunculus.Create(ctx, Lif).Code);

        var up = w.Api.Homunculus.LevelUp(ctx, 4);
        Assert.True(up.Ok);
        Assert.Equal(4, up.Value);
        var info = w.Api.Homunculus.Get(ctx, p.CharId).Value!;
        Assert.Equal(5, info.Level);
        Assert.Equal(info.MaxHp, info.Hp);

        Assert.True(w.Api.Homunculus.Vaporize(ctx).Ok);
        info = w.Api.Homunculus.Get(ctx, p.CharId).Value!;
        Assert.Equal(HomunculusState.Rest, info.State);
        Assert.Null(info.Position);
        Assert.True(w.Api.Homunculus.Call(ctx).Ok);
        Assert.Equal(HomunculusState.Active, w.Api.Homunculus.Get(ctx, p.CharId).Value!.State);

        // homevolution checks homunculus_evo_intimacy_need (91100); @homevolution does not
        Assert.Equal(ResultCode.Unavailable, w.Api.Homunculus.Evolve(ctx, checkIntimacy: true).Code);
        Assert.True(w.Api.Homunculus.SetIntimacy(ctx, 1000).Ok);
        Assert.True(w.Api.Homunculus.Evolve(ctx, checkIntimacy: true).Ok);
        info = w.Api.Homunculus.Get(ctx, p.CharId).Value!;
        Assert.Equal(LifH, info.Class);
        Assert.Equal(1000, info.Intimacy);
    }

    [Fact]
    public void MercenaryContractAndDismiss()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("MercOwner");
        var ctx = TestWorld.Npc(p);
        var made = w.Api.Mercenary.Create(ctx, ArcherMerc01, 1_800_000);
        Assert.True(made.Ok);
        Assert.Equal(ArcherMerc01, made.Value!.Class);
        Assert.Equal(1, made.Value.Calls);
        Assert.True(made.Value.LifetimeMs is > 1_790_000 and <= 1_800_000, $"lifetime {made.Value.LifetimeMs}");
        Assert.Equal(ResultCode.Unavailable, w.Api.Mercenary.Create(ctx, ArcherMerc01, 60_000).Code);
        Assert.True(w.Api.Mercenary.Dismiss(ctx, 2).Ok);
        Assert.Equal(ResultCode.NotFound, w.Api.Mercenary.Get(ctx, p.CharId).Code);
        Assert.Equal(0, w.Api.Mercenary.Create(ctx, ArcherMerc01, 60_000).Value!.Faith); // dismissing keeps the faith
        Assert.Contains(((FakeClient)p.Client).Sent.OfType<ZcMerInit>(), m => m.Calls == 2);
    }
}

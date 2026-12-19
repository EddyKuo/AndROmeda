// look59 Game API 0.57: Unit.HatEffect / Unit.HasHatEffect (script hateffect / has_hateffect, script.cpp:24753-24826,
// rathena commit 1c33058).
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class HatEffectApiTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    [Fact]
    public void TheIdRangeAndTheUnitAreChecked()
    {
        var p = _w.AddPlayer("HatEffect57");
        var ctx = TestWorld.Npc(p);
        // HAT_EF_MIN < effect < HAT_EF_MAX (script.cpp:24767-24770)
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Unit.HatEffect(ctx, 0, 0, true).Code);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Unit.HatEffect(ctx, 0, 267, true).Code);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Unit.HasHatEffect(ctx, 0, 267).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Unit.HatEffect(ctx, 987654321, 79, true).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Unit.HasHatEffect(ctx, 987654321, 79).Code);
    }

    [Fact]
    public void TurningAnEffectOnTwiceSendsItOnce()
    {
        var p = _w.AddPlayer("HatEffect57b");
        p.ConnectNew = false;
        var ctx = TestWorld.Npc(p);
        Assert.True(_w.Api.Unit.HatEffect(ctx, 0, 79, true).Ok);
        Assert.True(_w.Api.Unit.HatEffect(ctx, p.AccountId, 79, true).Ok); // by GID: already on, nothing sent
        Assert.True(_w.Api.Unit.HasHatEffect(ctx, 0, 79).Value);
        Assert.True(_w.Api.Unit.HatEffect(ctx, 0, 79, false).Ok);
        Assert.False(_w.Api.Unit.HasHatEffect(ctx, p.AccountId, 79).Value);
        List<IPacket> sent;
        lock (((FakeClient)p.Client).Sent) sent = ((FakeClient)p.Client).Sent.ToList();
        Assert.Equal([(1, 79), (0, 79)], sent.OfType<ZcEquipmentEffect>().Select(e => ((int)e.Status, (int)e.Effects.Single().Effect)).ToList());
    }
}

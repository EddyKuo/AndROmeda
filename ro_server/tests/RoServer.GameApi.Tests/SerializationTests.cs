// A5: every message survives JSON, and the operations give the same results
// through the serialising transport.
using System.Text.Json;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class SerializationTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private static T RoundTrip<T>(T value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, JsonRoundTripTransport.Options), JsonRoundTripTransport.Options)!;

    [Fact]
    public void ValuesRoundTrip()
    {
        var ctx = new CallContext(Caller.Gm(5, 99), 150001, 7);
        Assert.Equal(ctx, RoundTrip(ctx));
        Assert.Equal(new MapPosition("prontera", 1, 2), RoundTrip(new MapPosition("prontera", 1, 2)));
        var t = new TextBytes([0x5E, 0xB4, 0x00, 0xFF]);
        Assert.Equal(t, RoundTrip(t));
        var info = new PlayerInfo(1, 2, "n", 0, 1, 1, 3, 4, 5, 6, 7, 8, 9, new("a", 1, 2), new("b", 3, 4), 0);
        Assert.Equal(info, RoundTrip(info));
        Assert.Equal(new ApiResult<int>(ResultCode.Overweight, 0), RoundTrip(new ApiResult<int>(ResultCode.Overweight, 0)));
        Assert.Equal(new ItemAmount(501, 3), RoundTrip(new ItemAmount(501, 3)));
    }

    [Fact]
    public void EventsRoundTripWithTheirType()
    {
        GameEvent[] all = [new PlayerLogin(1, 2, "a") { Seq = 9 }, new PlayerLogout(1, 2, "a"), new PlayerMapLoaded(1, "izlude", 3, 4)];
        foreach (var e in all) Assert.Equal(e, RoundTrip<GameEvent>(e));
    }

    [Fact]
    public async Task OperationsGiveTheSameResultThroughJson()
    {
        var p = _w.AddPlayer("Json");
        var ctx = TestWorld.Npc(p);
        IApiTransport mem = new InMemoryTransport(), json = new JsonRoundTripTransport();
        foreach (var transport in new[] { mem, json })
        {
            var get = await transport.Call(ctx, c => ValueTask.FromResult(_w.Api.Player.Get(c, p.CharId)));
            Assert.Equal("Json", get.Value!.Name);
            var missing = await transport.Call(ctx, c => ValueTask.FromResult(_w.Api.Player.Get(c, 1)));
            Assert.Equal(ResultCode.NotFound, missing.Code);
            var warp = await transport.Call(new WarpRequest(ctx, new MapPosition("izlude", 128, 114)), r => _w.Api.Movement.Warp(r.Ctx, r.To));
            Assert.Equal(ResultCode.Ok, warp.Code);
        }
    }
}

public sealed record WarpRequest(CallContext Ctx, MapPosition To);

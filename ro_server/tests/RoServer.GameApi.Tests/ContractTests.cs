// A1 contract tests (PRD §9.3): every result code an operation can return.
using RoServer.Core.Api;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class ContractTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    [Fact]
    public void PlayerGetReturnsACopyAndNotFoundWhenOffline()
    {
        var p = _w.AddPlayer("Alice", x: 150, y: 180);
        var r = _w.Api.Player.Get(TestWorld.Npc(p), p.CharId);
        Assert.Equal(ResultCode.Ok, r.Code);
        Assert.Equal(new MapPosition("prontera", 150, 180), r.Value!.Position);
        Assert.Equal("Alice", r.Value.Name);
        Assert.Equal(ResultCode.NotFound, _w.Api.Player.Get(TestWorld.Npc(p), 999).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Player.GetByName(TestWorld.Npc(p), "Nobody").Code);
        Assert.Equal(p.CharId, _w.Api.Player.GetByName(TestWorld.Npc(p), "alice").Value!.CharId); // names ignore case
        Assert.Equal([p.CharId], _w.Api.Player.Online(TestWorld.Npc(p)).Value);
    }

    [Fact]
    public async Task WarpMovesTheSubjectAndReportsEveryFailure()
    {
        var p = _w.AddPlayer("Bob");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.NoSubject, (await _w.Api.Movement.Warp(ctx with { Subject = 0 }, new("izlude", 128, 114))).Code);
        Assert.Equal(ResultCode.NotFound, (await _w.Api.Movement.Warp(ctx, new("no_such_map", 1, 1))).Code);
        Assert.Equal(ResultCode.InvalidArgument, (await _w.Api.Movement.Warp(ctx, new("izlude", -1, 5))).Code);
        Assert.Equal(ResultCode.InvalidArgument, (await _w.Api.Movement.Warp(ctx, new("izlude", 5, 0))).Code);
        var asGm = new CallContext(Caller.Gm(p.AccountId, 99), p.CharId);
        Assert.Equal(ResultCode.Unavailable, (await _w.Api.Movement.Warp(asGm, new("prontera", 158, 195))).Code); // wall
        Assert.Equal(ResultCode.Ok, (await _w.Api.Movement.Warp(ctx, new("prontera", 158, 195))).Code); // a script's cell is used as it is (pc_setpos)
        Assert.Equal(new MapPosition("prontera", 158, 195), _w.Api.Player.Get(ctx, p.CharId).Value!.Position);
        Assert.Equal(ResultCode.Ok, (await _w.Api.Movement.Warp(ctx, new("izlude", 128, 114))).Code);
        Assert.Equal(new MapPosition("izlude", 128, 114), _w.Api.Player.Get(ctx, p.CharId).Value!.Position);
        Assert.Equal(ResultCode.Ok, (await _w.Api.Movement.Warp(ctx, new("prontera", 0, 0))).Code); // random free cell
        var pos = _w.Api.Player.Get(ctx, p.CharId).Value!.Position;
        Assert.True(_w.World.Map("prontera")!.Cells.Walkable(pos.X, pos.Y));
    }

    [Fact]
    public void SetSavePoint()
    {
        var p = _w.AddPlayer("Carol");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.NotFound, _w.Api.Movement.SetSavePoint(ctx, new("nowhere", 1, 1)).Code);
        Assert.Equal(ResultCode.NoSubject, _w.Api.Movement.SetSavePoint(ctx with { Subject = 0 }, new("izlude", 1, 1)).Code);
        Assert.Equal(ResultCode.Ok, _w.Api.Movement.SetSavePoint(ctx, new("izlude.gat", 94, 103)).Code);
        Assert.Equal(new MapPosition("izlude", 94, 103), _w.Api.Player.Get(ctx, p.CharId).Value!.SavePoint);
    }

    [Fact]
    public void KickAndWho()
    {
        var gm = _w.AddPlayer("Gm", group: 99);
        var p = _w.AddPlayer("Dave");
        var asGm = new CallContext(Caller.Gm(gm.AccountId, 99));
        Assert.Equal(ResultCode.NotFound, _w.Api.Admin.Kick(asGm, 12345).Code);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Admin.Kick(new CallContext(Caller.Gm(p.AccountId, 10)), gm.CharId).Code); // lower level cannot kick higher
        Assert.Equal(ResultCode.Ok, _w.Api.Admin.Kick(asGm, p.CharId).Code);
        Assert.True(((FakeClient)p.Client).Disconnected);
        Assert.Equal(["Dave", "Gm"], _w.Api.Admin.Who(asGm).Value!.Select(i => i.Name));
    }

    [Fact]
    public async Task DialogOperationsOutsideASessionReturnSessionClosed()
    {
        var p = _w.AddPlayer("Eve");
        var ctx = TestWorld.Npc(p, session: 42);
        Assert.Equal(ResultCode.SessionClosed, _w.Api.Dialog.Say(ctx, TextBytes.From("x")).Code);
        Assert.Equal(ResultCode.SessionClosed, (await _w.Api.Dialog.Next(ctx)).Code);
        Assert.Equal(ResultCode.SessionClosed, (await _w.Api.Dialog.Choose(ctx, TextBytes.From("a:b"))).Code);
        Assert.Equal(ResultCode.SessionClosed, (await _w.Api.Dialog.InputNumber(ctx)).Code);
        Assert.Equal(ResultCode.SessionClosed, (await _w.Api.Dialog.InputText(ctx)).Code);
        Assert.Equal(ResultCode.SessionClosed, (await _w.Api.Dialog.Close(ctx)).Code);
        Assert.Equal(ResultCode.SessionClosed, _w.Api.Dialog.End(ctx).Code);
        Assert.Equal(ResultCode.SessionClosed, _w.Api.Dialog.Cutin(ctx, TextBytes.From("a.bmp"), 2).Code);
        Assert.Equal(ResultCode.NoSubject, _w.Api.Dialog.Open(ctx with { Subject = 0 }, 1).Code);
        Assert.Empty(_w.DialogOut.Log);
    }
}

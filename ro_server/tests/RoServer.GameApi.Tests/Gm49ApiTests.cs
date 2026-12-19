// gm49 Game API 0.50: Unit.SetDisguise (script disguise, @disguiseall / @disguiseguild), Admin.CommandList (@commands) and
// Admin.Hide's notices, rathena commit 1c33058.
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class Gm49ApiTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    [Fact]
    public void SetDisguiseHasNoChecksButTheClass()
    {
        var p = _w.AddPlayer("SetDisguise49");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Unit.SetDisguise(ctx, 200).Code); // !mobdb_checkid && !npcdb_checkid
        Assert.False(_w.Api.Unit.SetDisguise(ctx, 0).Value); // not disguised: nothing to do
        p.Character.Option |= 0x20; // OPTION_RIDING
        Assert.False(_w.Api.Unit.SetDisguise(ctx, 1002, skipMounted: true).Value); // @disguiseguild: !pc_isriding
        Assert.True(_w.Api.Unit.SetDisguise(ctx, 1002).Value); // script disguise, @disguiseall: pc_disguise as is
        Assert.Equal(1002, p.Disguise);
        Assert.True(_w.Api.Unit.SetDisguise(ctx, 0).Value);
        Assert.Equal(0, p.Disguise);
    }

    [Fact]
    public void HideSendsTheGmsNoticeBeforeTheStateChange()
    {
        var p = _w.AddPlayer("Hide49");
        var ctx = new CallContext(Caller.Gm(p.AccountId, 99), p.CharId);
        Assert.True(_w.Api.Admin.Hide(ctx, "on", "off").Value);
        List<IPacket> sent;
        lock (((FakeClient)p.Client).Sent) sent = ((FakeClient)p.Client).Sent.ToList();
        var chat = sent.FindIndex(x => x is ZcNotifyPlayerchat);
        Assert.True(chat >= 0 && chat < sent.FindIndex(x => x is ZcStateChange)); // atcommand.cpp:1151 before clif_changeoption
    }

    [Fact]
    public void CommandListGivesTheChatLines()
    {
        var p = _w.AddPlayer("Commands49");
        var lines = _w.Api.Admin.CommandList(new CallContext(Caller.Gm(p.AccountId, 99), p.CharId), false).Value!;
        Assert.Equal("Commands available:", lines[0]);
        Assert.EndsWith("commands found.", lines[^1]);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Admin.CommandList(TestWorld.Npc(p), false).Code);
    }
}

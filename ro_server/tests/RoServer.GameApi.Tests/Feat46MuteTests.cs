// feat46: Game API Admin.Mute / Unmute / MuteArea (0.47). Expected values follow rathena (commit 1c33058), GPL-3.0:
// atcommand.cpp:7809-7837 (unmute), 7907-7942 (mute: clif_manner_message 0 to the GM and 5 to the player, the
// "manner < time" rule, clif_GM_silence), 8815-8853 (mutearea: group level 0 players around the GM but the GM).
using System.Text;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed partial class Feat46Tests
{
    private static CallContext Gm(Player gm) => new(Caller.Gm(gm.AccountId, 99), gm.CharId);

    [Fact]
    public async Task MuteLowersTheMannerStartsSc_NochatAndTellsBothSides()
    {
        var gm = _w.AddPlayer("MuteGm46", group: 99);
        var pl = _w.AddPlayer("Muted46", x: 157);
        ClearSent(gm);
        ClearSent(pl);
        Assert.True(_w.Api.Admin.Mute(Gm(gm), pl.CharId, 10).Ok);
        Assert.Equal(-10, pl.Character.Manner);
        Assert.True(await Run(pl, _ => pl.Sc.Has(Sc.NoChat)));
        Assert.Contains(Sent(gm), x => x is ZcAckGiveMannerPoint { Result: 0 });
        var sent = Sent(pl);
        var first = sent.FindIndex(x => x is ZcAckGiveMannerPoint { Result: 5 });
        var manner = sent.FindIndex(x => x is ZcParChange { VarId: 4, Count: -10 }); // clif_changemanner from sc_start
        var silence = sent.FindIndex(x => x is ZcNotifyMannerPointGiven { Type: 1 });
        Assert.True(first >= 0 && first < manner && manner < silence, string.Join(",", sent.Select(x => x.GetType().Name)));
        Assert.Equal("MuteGm46", Encoding.Latin1.GetString(((ZcNotifyMannerPointGiven)sent[silence]).Name).TrimEnd('\0'));

        // manner -10 < 5: lowered again
        Assert.True(_w.Api.Admin.Mute(Gm(gm), pl.CharId, 5).Ok);
        Assert.Equal(-15, pl.Character.Manner);

        // @mute 0 (or a time not above the manner): manner 0, SC_NOCHAT ends, type 0 (unmute)
        ClearSent(pl);
        Assert.True(_w.Api.Admin.Mute(Gm(gm), pl.CharId, -20).Ok);
        Assert.Equal(0, pl.Character.Manner);
        Assert.False(await Run(pl, _ => pl.Sc.Has(Sc.NoChat)));
        Assert.Contains(Sent(pl), x => x is ZcNotifyMannerPointGiven { Type: 0 });
    }

    [Fact]
    public async Task UnmuteEndsSc_NochatOrSaysThePlayerIsNotMuted()
    {
        var gm = _w.AddPlayer("UnmuteGm46", group: 99);
        var pl = _w.AddPlayer("Unmuted46", x: 157);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Admin.Unmute(Gm(gm), pl.CharId).Code); // msg 1235
        Assert.True(_w.Api.Admin.Mute(Gm(gm), pl.CharId, 3).Ok);
        Assert.True(_w.Api.Admin.Unmute(Gm(gm), pl.CharId).Ok);
        Assert.Equal(0, pl.Character.Manner);
        Assert.False(await Run(pl, _ => pl.Sc.Has(Sc.NoChat)));
        Assert.Equal(ResultCode.NotFound, _w.Api.Admin.Unmute(Gm(gm), 987654).Code);
    }

    [Fact]
    public void AGmCannotMuteAHigherGroupAndPlayersCannotMuteAtAll()
    {
        var gm = _w.AddPlayer("LowGm46", group: 10);
        var admin = _w.AddPlayer("Admin46", group: 99, x: 157);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Admin.Mute(new(Caller.Gm(gm.AccountId, 10), gm.CharId), admin.CharId, 5).Code);
        Assert.Equal(0, admin.Character.Manner);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Admin.Mute(TestWorld.Npc(gm), admin.CharId, 5).Code);
    }

    [Fact]
    public async Task MuteAreaMutesGroupZeroPlayersAroundTheGmOnly()
    {
        var gm = _w.AddPlayer("AreaGm46", "izlude", 128, 114, group: 99);
        var near = _w.AddPlayer("AreaNear46", "izlude", 130, 114);
        var gm2 = _w.AddPlayer("AreaGm2", "izlude", 129, 114, group: 99);
        var far = _w.AddPlayer("AreaFar46", "izlude", 128 + 20, 114);
        var r = _w.Api.Admin.MuteArea(Gm(gm), 5);
        Assert.Equal(1, r.Value);
        Assert.Equal(-5, near.Character.Manner);
        Assert.True(await Run(near, _ => near.Sc.Has(Sc.NoChat)));
        Assert.Equal(0, gm.Character.Manner);
        Assert.Equal(0, gm2.Character.Manner);
        Assert.Equal(0, far.Character.Manner);

        // a negative time raises the manner back: at 0 or above SC_NOCHAT ends
        Assert.Equal(1, _w.Api.Admin.MuteArea(Gm(gm), -5).Value);
        Assert.Equal(0, near.Character.Manner);
        Assert.False(await Run(near, _ => near.Sc.Has(Sc.NoChat)));
    }
}

public sealed partial class Feat46Tests
{
    [Fact]
    public void SpecialPopupSendsZcSpecialpopupToTheSubject()
    {
        var p = _w.AddPlayer("Popup46");
        ClearSent(p);
        Assert.True(_w.Api.Unit.SpecialPopup(TestWorld.Npc(p), 4).Ok); // clif_specialpopup (clif.cpp:25597-25606)
        Assert.Contains(Sent(p), x => x is ZcSpecialpopup { PpId: 4 });
        Assert.Equal(ResultCode.NoSubject, _w.Api.Unit.SpecialPopup(new CallContext(Caller.Npc(1)), 4).Code);
    }
}

// Fixes from the 2026-12-16 live comparison against rathena (acceptance batch 27) that need a map: leaving the map
// refuses open invitations. Expected behaviour from rathena src/map/unit.cpp:3656-3663 and party.cpp:571-617
// (commit 1c33058), GPL-3.0.
using RoServer.Core.Social;
using RoServer.Core.Tests.Parties;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class LiveCompare27Tests
{
    // unit_remove_map_ calls party_reply_invite(sd, sd->party_invite, 0) for a pending invite, so the inviter hears
    // PARTY_REPLY_REJECTED. Live batch 27 (party): B logged out with A's invite open; rathena sent A
    // ZC_PARTY_JOIN_REQ_ACK 1 before B's ZC_NOTIFY_VANISH, ro_server nothing.
    [Fact]
    public async Task LeavingTheMapRefusesAnOpenPartyInvite()
    {
        var s = new SocialEnv();
        var a = s.Add(30, 30, out var ca);
        var b = s.Add(31, 30, out _);
        Assert.True(await s.Parties.CreateAsync(a, "Team27", 0, 0) > 0);
        Assert.True(s.Parties.Invite(a, b.Character.Name));
        s.Env.Map.Actor.Pump();
        Assert.Empty(ca.Of<ZcPartyJoinReqAck>());
        OnMapActor(s.Env.Map, () => s.Env.Map.Remove(b, VanishType.Retired));
        var ack = Assert.Single(ca.Of<ZcPartyJoinReqAck>());
        Assert.Equal((int)PartyReply.Rejected, ack.Result);
    }

    private static void OnMapActor(MapInstance map, Action job)
    {
        map.Actor.Post(job);
        map.Actor.Pump();
    }
}

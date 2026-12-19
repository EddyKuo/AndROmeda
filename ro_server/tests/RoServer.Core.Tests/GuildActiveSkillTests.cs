// GD_EMERGENCYCALL (Skills/GuildActiveSkills.cs): batch 11 found guild skills could not be cast at all, since pc_checkskill
// never asked the guild (pc.cpp:7341-7345) and no castend existed (skill.cpp:4488-4529).
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class GuildActiveSkillTests
{
    private sealed record Setup(MarketEnv Env, Player Master, Player Member, FakeClient MemberClient, int GuildId);

    private static async Task<Setup> New(int callLv)
    {
        var env = new MarketEnv();
        var p = env.AddPlayer(10, 10, out _);
        var q = env.AddPlayer(30, 30, out var qc);
        var names = new Dictionary<int, Player> { [p.CharId] = p, [q.CharId] = q };
        var store = new MemoryGuildStore
        {
            CharLookup = cid => names.TryGetValue(cid, out var x) ? new GuildLoad.MemberChar(cid, x.Character.Name, 0, 0, 0, 5, 50, 0) : null,
        };
        env.World.Guilds.Store = store;
        var g = new Guild { Name = "Callers", Master = p.Character.Name };
        g.Members[0].AccountId = p.AccountId; g.Members[0].CharId = p.CharId; g.Members[0].Position = 0;
        g.Members[1].AccountId = q.AccountId; g.Members[1].CharId = q.CharId; g.Members[1].Position = 1;
        g.Positions[0].Name = "Master";
        g.Positions[1].Name = "Member";
        g.SkillLv[GuildActiveSkills.GD_EMERGENCYCALL - Data.GuildDb.SkillBase] = callLv;
        var id = await store.CreateAsync(GuildSnapshot.Of(g));
        p.Character.GuildId = id;
        q.Character.GuildId = id;
        await env.World.Guilds.MemberJoinedAsync(p);
        await env.World.Guilds.MemberJoinedAsync(q);
        env.Map.Actor.Pump();
        qc.Clear();
        return new Setup(env, p, q, qc, id);
    }

    [Fact]
    public async Task GuildSkillLevelsComeFromTheGuild()
    {
        var s = await New(1);
        Assert.Equal(1, s.Env.Run(() => SkillTree.Check(s.Master, GuildActiveSkills.GD_EMERGENCYCALL)));
        Assert.Equal(1, s.Env.Run(() => SkillTree.Check(s.Member, GuildActiveSkills.GD_EMERGENCYCALL))); // the guild's level, for every member
        s.Env.Run(() => s.Member.Character.GuildId = null);
        Assert.Equal(0, s.Env.Run(() => SkillTree.Check(s.Member, GuildActiveSkills.GD_EMERGENCYCALL)));
    }

    [Fact]
    public async Task OnlyTheMasterCallsAndOnlyOnSiegeMaps()
    {
        var s = await New(1);
        var call = new GuildActiveSkills.EmergencyCall(GuildActiveSkills.GD_EMERGENCYCALL);
        // emergency_call 11: not on a map without GvG
        Assert.False(s.Env.Run(() => call.CheckCastBegin(s.Env.Map, s.Master, 1)));
        s.Env.World.MapFlags.Values[("test", MapFlags.GvgCastle)] = 1;
        Assert.True(s.Env.Run(() => call.CheckCastBegin(s.Env.Map, s.Master, 1)));
        Assert.False(s.Env.Run(() => call.CheckCastBegin(s.Env.Map, s.Member, 1))); // not the guild master
    }

    [Fact]
    public async Task MembersAreWarpedNextToTheMaster()
    {
        var s = await New(1);
        s.Env.World.MapFlags.Values[("test", MapFlags.GvgCastle)] = 1;
        s.Member.Character.Class = 0; // a Novice, like the live member
        var call = new GuildActiveSkills.EmergencyCall(GuildActiveSkills.GD_EMERGENCYCALL);
        s.Env.Run(() => call.CastEndNoDamageId(s.Env.Map, s.Master, s.Master, 1, s.Env.Map.Now, 0));
        s.Env.Map.Actor.Pump();
        Assert.True(Math.Abs(s.Member.X - 10) <= 1 && Math.Abs(s.Member.Y - 10) <= 1, $"{s.Member.X},{s.Member.Y}");
        Assert.Contains(s.MemberClient.Sent, x => x is ZcNpcackMapmove);
    }

    [Fact]
    public async Task DeadMembersStay()
    {
        var s = await New(1);
        s.Env.World.MapFlags.Values[("test", MapFlags.GvgCastle)] = 1;
        s.Member.Character.Hp = 10;
        s.Env.Run(() => Combat.StatusDamage(s.Env.Map, s.Member, s.Member, 10, 0));
        Assert.True(s.Member.IsDead);
        var call = new GuildActiveSkills.EmergencyCall(GuildActiveSkills.GD_EMERGENCYCALL);
        s.Env.Run(() => call.CastEndNoDamageId(s.Env.Map, s.Master, s.Master, 1, s.Env.Map.Now, 0));
        s.Env.Map.Actor.Pump();
        Assert.Equal((30, 30), (s.Member.X, s.Member.Y));
    }
}

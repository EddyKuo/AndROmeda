// The stepaction of a skill request (rathena src/map/unit.cpp:2341-2351, 2677-2690, unit_step_timer 474-492,
// commit 1c33058): the client starts walking toward an out-of-range target and sends the skill at once; the
// player remembers it and casts it on the step that brings the target into range.
using RoServer.Core.Skills;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class SkillStepActionTests
{
    [Fact]
    public void ASkillAskedForWhileWalkingIsCastOnceInRange()
    {
        var env = new SkillEnv();
        var p = KnightSkillTests.Knight(env, 10, 10, out var client);
        var golem = env.AddMob("GOLEM", 20, 10);
        var sp = p.Character.Sp;
        Assert.True(env.Run(() => env.Map.WalkTo(p, 19, 10)));
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, golem.Id, SkillIds.SM_BASH, 5))); // remembered, not cast
        Assert.DoesNotContain(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.SM_BASH);

        env.Advance(3000);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.SM_BASH && n.TargetId == (uint)golem.Id);
        Assert.True(p.Character.Sp < sp);
        Assert.True(Math.Abs(p.X - golem.X) <= 1); // the walk stopped in range (unit_stop_walking on cast)
    }

    [Fact]
    public void AnAttackRequestReplacesARememberedSkill()
    {
        var env = new SkillEnv();
        var p = KnightSkillTests.Knight(env, 10, 10, out var client);
        var golem = env.AddMob("GOLEM", 20, 10);
        Assert.True(env.Run(() => env.Map.WalkTo(p, 19, 10)));
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, golem.Id, SkillIds.SM_BASH, 5)));
        env.Run(() => RoServer.Core.Battle.Combat.UnitAttack(env.Map, p, golem.Id, 0)); // the latest request counts
        env.Advance(3000);
        Assert.DoesNotContain(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.SM_BASH);
    }

    [Fact]
    public void ABoltIsCastWhenTheTargetComesWithinRange()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 2 /* JOB_MAGE */, baseLv: 60, intStat: 50, dex: 50);
        env.Learn(p, SkillIds.MG_COLDBOLT, 5);
        var golem = env.AddMob("GOLEM", 23, 10); // 13 cells: in sight (AREA_SIZE 14), out of range 9
        Assert.True(env.Run(() => env.Map.WalkTo(p, 22, 10)));
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, golem.Id, SkillIds.MG_COLDBOLT, 5)));
        for (var i = 0; i < 40 && !client.Of<ZcUseskillAck>().Any(); i++) env.Advance(200);
        Assert.Contains(client.Of<ZcUseskillAck>(), a => a.SkillId == SkillIds.MG_COLDBOLT); // casting began
        Assert.InRange(golem.X - p.X, 8, 9); // stopped there, not at the end of the walk (cast while walking)
    }

    /// <summary>
    /// An attack asked for on the way (unit.cpp:2937-2946, 474-492): it was tried between two steps, where the player
    /// counts as standing. It struck from two cells away, sent clif_fixpos and walked on without a word, so the client
    /// had the player one cell behind from then on (seen live with the ro_agent, 2026-12-24).
    /// </summary>
    [Theory]
    [InlineData(19, 10)] // beside it
    [InlineData(18, 10)] // two cells away: in reach of an attack asked for on the way
    public void AnAttackAskedForOnTheWayLeavesTheClientOnTheServersCell(int toX, int toY)
    {
        var env = new SkillEnv();
        var p = KnightSkillTests.Knight(env, 10, 10, out var client);
        var golem = env.AddMob("GOLEM", 20, 10);
        Assert.True(env.Run(() => env.Map.RequestWalk(p, toX, toY)));
        env.Run(() => RoServer.Core.Battle.Combat.UnitAttack(env.Map, p, golem.Id, 1));
        for (var i = 0; i < 40 && client.Of<ZcNotifyAct>().All(a => a.SrcId != p.Id); i++) env.Advance(100);
        Assert.Contains(client.Of<ZcNotifyAct>(), a => a.SrcId == p.Id); // it struck
        Assert.False(p.IsWalking);
        Assert.Equal((toX, toY), (p.X, p.Y)); // melee: remembered until the walk is over
        var stop = client.Of<ZcStopmove>().Last(m => m.Aid == (uint)p.Id);
        Assert.Equal((p.X, p.Y), ((int)stop.X, (int)stop.Y));
    }

    /// <summary>
    /// A walk that ends on somebody's cell goes on to a free one (official_cell_stack_limit) and the request goes with it:
    /// "Execute step timer on next step instead" (unit.cpp:770-776). It was dropped, without an answer (thief, 2026-12-29:
    /// 28 of 145 casts of Steal).
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARequestIsKeptWhenTheWalkGoesOnToAFreeCell(bool skill)
    {
        var env = new SkillEnv();
        env.Map.Random = new Lowest(); // DIR_NORTHEAST first
        var p = KnightSkillTests.Knight(env, 10, 6, out var client);
        var golem = env.AddMob("GOLEM", 14, 10);
        Assert.True(env.Run(() => env.Map.RequestWalk(p, 14, 10)));
        env.Advance(3 * p.Speed * 14 / 10 + 10); // on the last step, at the corner of it: not within range - 1
        Assert.Equal((13, 9), (p.X, p.Y));
        env.Run(() => { if (skill) UnitSkill.UseId(env.Map, p, golem.Id, SkillIds.SM_BASH, 5); else RoServer.Core.Battle.Combat.UnitAttack(env.Map, p, golem.Id, 1); });
        Assert.DoesNotContain(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.SM_BASH);
        env.Advance(1000);
        Assert.Equal((15, 11), (p.X, p.Y));
        if (skill) Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.SM_BASH && n.TargetId == (uint)golem.Id);
        else Assert.Contains(client.Of<ZcNotifyAct>(), a => a.SrcId == p.Id && a.TargetId == golem.Id);
    }

    /// <summary>unit.cpp:723-744: the step timer is set before the new target of the walk is looked at, also one that is the cell itself.</summary>
    [Fact]
    public void ARequestIsKeptWhenTheWalkIsEndedByAnotherOne()
    {
        var env = new SkillEnv();
        var p = KnightSkillTests.Knight(env, 10, 10, out var client);
        var golem = env.AddMob("GOLEM", 13, 11);
        Assert.True(env.Run(() => env.Map.RequestWalk(p, 18, 10)));
        env.Advance(p.Speed + 10); // on the way from (11, 10) to (12, 10)
        Assert.True(env.Run(() => env.Map.RequestWalk(p, 12, 10))); // the cell it is just stepping on
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, golem.Id, SkillIds.SM_BASH, 5))); // remembered
        env.Advance(1000);
        Assert.Equal((12, 10), (p.X, p.Y));
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.SM_BASH);
    }

    /// <summary>
    /// A blow stops the walk (unit_set_walkdelay, USW_MOVE_FULL_CELL). A step that is half done is finished by
    /// unit_walktoxy_timer, which sets the step timer (unit.cpp:1724-1729, 723-736); a request that was there when the step
    /// began has its timer running; one made in the first half of this step is not run (rathena too).
    /// </summary>
    [Theory]
    [InlineData(100, 110, 13, true)]  // asked and struck in the second half: the cell is reached, then the skill
    [InlineData(-50, 40, 12, true)]   // asked on the step before, struck in the first half: from where he stands
    [InlineData(20, 40, 12, false)]   // asked and struck in the first half
    public void ARequestOutlivesTheBlowThatStopsTheWalk(int askedAt, int struckAt, int x, bool casts)
    {
        var env = new SkillEnv();
        var p = KnightSkillTests.Knight(env, 10, 10, out var client);
        Assert.Equal(150, p.Speed);
        var golem = env.AddMob("GOLEM", x + 1, 11); // at the corner of the last cell: within range, not within range - 1
        Assert.True(env.Run(() => env.Map.RequestWalk(p, 18, 10)));
        env.Advance(2 * p.Speed + askedAt); // the third step, 12 to 13, begins at 2 * 150
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, golem.Id, SkillIds.SM_BASH, 5)));
        env.Advance(struckAt - askedAt);
        env.Run(() => RoServer.Core.Battle.Combat.SetWalkDelay(env.Map, p, env.Map.Now, 1, 0));
        Assert.False(p.IsWalking);
        env.Advance(500);
        Assert.Equal((x, 10), (p.X, p.Y));
        Assert.Equal(casts, client.Of<ZcNotifySkill>().Any(n => n.SkillId == SkillIds.SM_BASH));
    }

    /// <summary>unit_blown forgets the request of a player (unit.cpp:1318-1319).</summary>
    [Fact]
    public void ARequestIsForgottenWhenThePlayerIsPushed()
    {
        var env = new SkillEnv();
        var p = KnightSkillTests.Knight(env, 10, 10, out var client);
        var golem = env.AddMob("GOLEM", 14, 10);
        Assert.True(env.Run(() => env.Map.RequestWalk(p, 18, 10)));
        env.Advance(p.Speed - 10);
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, golem.Id, SkillIds.SM_BASH, 5)));
        env.Advance(30); // on the second step: tried once, still remembered
        env.Run(() => Knockback.UnitBlown(env.Map, p, 1, 0, 2, BlownFlag.None));
        Assert.Equal((13, 10), (p.X, p.Y));
        env.Advance(1500);
        Assert.DoesNotContain(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.SM_BASH);
    }

    private sealed class Lowest : IRandom
    {
        public int Next(int maxExclusive) => 0;
        public int Between(int min, int max) => min;
    }

    /// <summary>
    /// do_timer hands a function the tick its timer was due at (timer.cpp:374-380) and unit_walktoxy_nextcell adds the
    /// step to that, so a step that runs late does not make the whole walk late.
    /// </summary>
    [Fact]
    public void AStepThatRunsLateDoesNotMakeTheWalkLate()
    {
        var env = new SkillEnv();
        var p = KnightSkillTests.Knight(env, 10, 10, out _);
        var start = env.Clock.NowMs;
        Assert.True(env.Run(() => env.Map.RequestWalk(p, 22, 10)));
        // The map is looked at every 40 ms only: each step of 150 ms runs 10 to 30 ms late.
        while (p.IsWalking && env.Clock.NowMs < start + 10_000)
        {
            env.Clock.Advance(40);
            env.Map.Actor.Pump();
        }
        Assert.Equal((22, 10), (p.X, p.Y));
        Assert.InRange(env.Clock.NowMs - start, 12 * p.Speed, 12 * p.Speed + 40);
    }

    private const int LgPiety = 2322; // LG_PIETY: Support, no Range in skill_db (range 0), only an SP cost
    private const int JobRoyalGuard = 4066;

    /// <summary>
    /// skill_get_range2 is 0 for a skill without Range (LG_PIETY, WM_LULLABY_DEEPSLEEP) and battle_check_range checks a
    /// player with the client's circular distance (battle.cpp:8225-8227, path.cpp:510-521: sqrt(dx*dx+dy*dy)-0.1):
    /// a side neighbour is 0 away, a corner neighbour 1. So the corner one is out of range and the request is dropped
    /// without an answer (unit.cpp:2353-2364) - on rathena as on ro_server.
    /// </summary>
    [Fact]
    public void ARangeZeroSkillReachesASideNeighbourButNotACornerOne()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: JobRoyalGuard, baseLv: 99, intStat: 50);
        env.Learn(p, LgPiety, 5);
        Assert.Equal(0, SkillTree.Range2(p, env.Data.Skills.Get(LgPiety)!, 5, env.Data));
        var corner = env.AddPlayer(11, 11, out _);
        var side = env.AddPlayer(11, 10, out _);
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, corner.Id, LgPiety, 5)));
        Assert.Empty(client.Of<ZcUseskillAck>());
        Assert.Empty(client.Of<ZcAckTouseskill>()); // no answer at all
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, side.Id, LgPiety, 5)));
        Assert.Contains(client.Of<ZcUseskillAck>(), a => a.SkillId == LgPiety && a.DstId == (uint)side.Id);
    }

    /// <summary>
    /// The sweep's WM_LULLABY_DEEPSLEEP on a versus map: CZ_REQUEST_MOVE2 then CZ_USE_SKILL2 at once. The request is
    /// remembered while walking (unit.cpp:2341-2351) and tried on each step; a walk that ends beside the target casts,
    /// one that ends on a corner of it is dropped by the last range check, as rathena does.
    /// </summary>
    [Theory]
    [InlineData(14, 10, true)]  // ends beside the target (15,10)
    [InlineData(14, 11, false)] // ends on its corner
    public void ARangeZeroSkillSentWithAWalkCastsOnlyFromASideNeighbour(int toX, int toY, bool casts)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: JobRoyalGuard, baseLv: 99, intStat: 50);
        env.Learn(p, LgPiety, 5);
        var mate = env.AddPlayer(15, 10, out _);
        Assert.True(env.Run(() => env.Map.RequestWalk(p, toX, toY)));
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, mate.Id, LgPiety, 5))); // remembered
        env.Advance(3000);
        Assert.Equal(casts, client.Of<ZcUseskillAck>().Any(a => a.SkillId == LgPiety));
        Assert.Equal((toX, toY), (p.X, p.Y));
    }

    /// <summary>unit.cpp:2677-2690 and 474-479: a ground skill asked for while walking is cast at the remembered cell once in range.</summary>
    [Fact]
    public void AGroundSkillAskedForWhileWalkingIsCastOnceInRange()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 10, out var client, job: 2 /* JOB_MAGE */, baseLv: 60, intStat: 50, dex: 50);
        env.Learn(p, SkillIds.MG_THUNDERSTORM, 5);
        Assert.True(env.Run(() => env.Map.RequestWalk(p, 20, 10)));
        Assert.False(env.Run(() => UnitSkill.UsePos(env.Map, p, 25, 10, SkillIds.MG_THUNDERSTORM, 5))); // 20 cells: remembered
        for (var i = 0; i < 40 && !client.Of<ZcUseskillAck>().Any(); i++) env.Advance(200);
        Assert.Contains(client.Of<ZcUseskillAck>(), a => a.SkillId == SkillIds.MG_THUNDERSTORM && a.X == 25 && a.Y == 10);
        Assert.InRange(25 - p.X, 8, 9); // range 9: cast on the way, the walk stopped there
    }

    /// <summary>
    /// unit.cpp:2691-2697 with battle.cpp:8224-8227 and path.cpp:485-521: a player's ground skill is in range by the
    /// client's circular distance, not by the square one. Thunderstorm (range 9) reaches 10 cells straight
    /// (10 - 0.1 rounds down to 9) but not 8 across and 7 up (10.6). Found by the M6-3 Ranger trap comparison:
    /// rAthena drops Magenta Trap (range 3) at 3,3 cells away without an answer.
    /// </summary>
    [Fact]
    public void AGroundSkillIsInRangeByTheCircularClientDistance()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 2 /* JOB_MAGE */, baseLv: 60, intStat: 50, dex: 50);
        env.Learn(p, SkillIds.MG_THUNDERSTORM, 5);
        Assert.False(env.Run(() => UnitSkill.UsePos(env.Map, p, 18, 17, SkillIds.MG_THUNDERSTORM, 5)));
        Assert.Empty(client.Of<ZcUseskillAck>()); // no answer, as unit_skilluse_pos2's "return 0"
        Assert.True(env.Run(() => UnitSkill.UsePos(env.Map, p, 20, 10, SkillIds.MG_THUNDERSTORM, 5)));
        Assert.Contains(client.Of<ZcUseskillAck>(), a => a.SkillId == SkillIds.MG_THUNDERSTORM && a.X == 20);
    }

    /// <summary>
    /// clif_parse_WalkToXY -> unit_walktoxy flag 4 (unit.cpp:871-878, 882): a walk asked for inside a walk delay under
    /// 2 s starts when the delay ends (unit_delay_walktoxy_timer); a longer delay drops it.
    /// </summary>
    [Fact]
    public void AWalkRequestInsideTheWalkDelayWaitsForIt()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        env.Run(() => RoServer.Core.Battle.Combat.SetWalkDelay(env.Map, p, env.Map.Now, 500, 1));
        Assert.True(env.Run(() => env.Map.RequestWalk(p, 15, 10)));
        Assert.False(p.IsWalking); // delayed
        env.Advance(400);
        Assert.Equal(10, p.X);
        env.Advance(2000);
        Assert.Equal(15, p.X);

        env.Run(() => RoServer.Core.Battle.Combat.SetWalkDelay(env.Map, p, env.Map.Now, 3000, 1));
        Assert.False(env.Run(() => env.Map.RequestWalk(p, 20, 10))); // 3 s: unit_can_move fails
        env.Advance(5000);
        Assert.Equal(15, p.X);
    }
}

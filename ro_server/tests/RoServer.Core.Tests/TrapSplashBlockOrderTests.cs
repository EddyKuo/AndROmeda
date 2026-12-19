// Trap splash and RA_DETONATOR in rathena's block order (live batch 45, items 203-205). Expected orders worked out by
// hand from upstream/rathena (commit 1c33058):
//   skill.cpp:7088-7111 skill_unit_onplace_timer: Claymore, Firing and Icebound traps search bl_flag|BL_SKILL|~BCT_SELF;
//   skill.cpp:11157-11160 skill_detonator: the same for a detonated Claymore / Firing / Icebound trap;
//   skill.cpp:11432-11456 skill_trap_splash: a Claymore turns the traps it reaches into used traps (clif_changetraplook);
//   archer/detonator.cpp:14 RA_DETONATOR: map_foreachinallarea(skill_detonator, ..., BL_SKILL): the traps in block order;
//   map.cpp:868-894: a BL_SKILL unit is in the normal blocks, searched before every monster block.
// SkillEnv's map is 40x40: the block of (x, y) is x/8 + (y/8)*5.
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class TrapSplashBlockOrderTests
{
    private static Player Ranger(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: 4056 /* JOB_RANGER */, baseLv: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['H', 'T', '_', ..] or ['R', 'A', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    private static void Cast(SkillEnv env, Unit src, int skillId, int lv, int x, int y) =>
        env.Run(() => SkillImpls.Get(skillId)!.CastEndPos2(env.Map, src, x, y, lv, env.Clock.NowMs, 0));

    private static SkillUnitGroup Place(SkillEnv env, Unit src, int skillId, int lv, int x, int y)
    {
        Cast(env, src, skillId, lv, x, y);
        return SkillUnits.Groups(env.Map).Last(g => g.SkillId == skillId);
    }

    /// <summary>What the Ranger saw: "used:ID" for a trap turned into a used trap, "hit:ID" for a Claymore hit.</summary>
    private static List<string> Seen(FakeClient c) => [.. c.Sent.Select(p => p switch
    {
        ZcSpriteChange2 { Val: SkillUnits.UntUsedTraps } s => "used:" + s.Aid,
        ZcNotifySkill { SkillId: SkillIds.HT_CLAYMORETRAP } n => "hit:" + n.TargetId,
        _ => null,
    }).OfType<string>()];

    [Fact]
    public void AClaymoreAMonsterStepsOnUsesUpTheTrapsInItsSplashBeforeHittingTheMonsters()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out var client);
        var mine = Place(env, p, SkillIds.HT_LANDMINE, 1, 22, 11); // block 2, 2 cells from the Claymore
        var golem = env.AddMob("GOLEM", 20, 10); // on the Claymore's cell
        var other = env.AddMob("GOLEM", 19, 12); // in the splash (2), not next to the Land Mine
        client.Clear();
        var clay = Place(env, p, SkillIds.HT_CLAYMORETRAP, 1, 20, 10);
        env.Advance(300);
        Assert.Equal(SkillUnits.UntUsedTraps, clay.UnitId);
        // the Land Mine is a normal-block unit: used up and hit before the monster pass (block_mob 2: other, then golem)
        Assert.Equal(SkillUnits.UntUsedTraps, mine.UnitId);
        var m = mine.Units[0].Id;
        var seen = Seen(client).Where(s => s != "used:" + clay.Units[0].Id).ToList();
        Assert.Equal(["used:" + m, "hit:" + m, "hit:" + other.Id, "hit:" + golem.Id], seen);
    }

    [Fact]
    public void ADetonatedClaymoreHitsTheTrapsInItsSplashBeforeTheMonsters()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out var client);
        var clay = Place(env, p, SkillIds.HT_CLAYMORETRAP, 1, 20, 10);
        var mob = env.AddMob("GOLEM", 19, 12); // in the splash, two cells off the trap
        var mine = Place(env, p, SkillIds.HT_LANDMINE, 1, 22, 9);
        env.Advance(300);
        Assert.NotEqual(SkillUnits.UntUsedTraps, clay.UnitId);
        client.Clear();
        Cast(env, p, RangerSkills.RA_DETONATOR, 1, 20, 10);
        var m = mine.Units[0].Id;
        Assert.Equal(["used:" + m, "hit:" + m, "hit:" + mob.Id, "used:" + clay.Units[0].Id], Seen(client));
    }

    [Fact]
    public void DetonatorSetsTheTrapsOffInBlockOrderNotInTheOrderTheyWereSet()
    {
        var env = new SkillEnv();
        var p = Ranger(env, 10, 10, out var client);
        var later = Place(env, p, SkillIds.HT_CLAYMORETRAP, 1, 24, 10); // set first, block 3
        var earlier = Place(env, p, SkillIds.HT_CLAYMORETRAP, 1, 20, 10); // set second, block 2
        var mb = env.AddMob("GOLEM", 24, 12); // only in the splash of the one at 24,10
        var ma = env.AddMob("GOLEM", 20, 12); // only in the splash of the one at 20,10
        env.Advance(300);
        client.Clear();
        Cast(env, p, RangerSkills.RA_DETONATOR, 1, 22, 10); // splash 3: x 19..25
        Assert.Equal(["hit:" + ma.Id, "used:" + earlier.Units[0].Id, "hit:" + mb.Id, "used:" + later.Units[0].Id], Seen(client));
    }
    /// <summary>
    /// skill_trap_splash's default case (skill.cpp:11457-11463): Claymore is NK_SPLASHSPLIT, so each hit is divided by the
    /// enemy characters in the splash of the trap cell. Live batch 45 "tr" (item 207): rathena 254 / 257 for two eggs,
    /// ro_server about 500 each.
    /// </summary>
    [Fact]
    public void AClaymoreSplitsItsDamageAmongTheEnemiesInItsSplash()
    {
        static List<int> Hits(int mobs)
        {
            var env = new SkillEnv();
            var p = Ranger(env, 10, 10, out var client);
            env.AddMob("GOLEM", 20, 10); // on the Claymore's cell
            if (mobs > 1) env.AddMob("GOLEM", 19, 12); // in the splash (2)
            client.Clear();
            Place(env, p, SkillIds.HT_CLAYMORETRAP, 1, 20, 10);
            env.Advance(300);
            return [.. client.Of<ZcNotifySkill>().Where(n => n.SkillId == SkillIds.HT_CLAYMORETRAP).Select(n => n.Damage)];
        }
        var alone = Assert.Single(Hits(1));
        var split = Hits(2);
        Assert.Equal(2, split.Count);
        Assert.All(split, d => Assert.InRange(d, alone * 2 / 5, alone * 3 / 5)); // the roll varies a little (rathena: 499 alone, 254 / 257 split)
    }
}

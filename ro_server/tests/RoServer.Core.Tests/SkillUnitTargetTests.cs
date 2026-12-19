using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>Ice Wall and traps as targets of normal attacks, skills and splash (Skills/SkillUnitBlocks.cs).</summary>
public sealed class SkillUnitTargetTests
{
    private static SkillUnitGroup GroupOf(SkillEnv env, int skillId) => SkillUnits.Groups(env.Map).Single(g => g.SkillId == skillId);

    private static void Place(SkillEnv env, Unit src, int skillId, int lv, int x, int y) =>
        env.Run(() => SkillImpls.Get(skillId)!.CastEndPos2(env.Map, src, x, y, lv, env.Clock.NowMs, 0));

    [Fact]
    public void NormalAttacksWearDownIceWall()
    {
        var env = new SkillEnv();
        var wiz = WizardSkillTests.Wizard(env, 10, 10, out _);
        Place(env, wiz, SkillIds.WZ_ICEWALL, 1, 12, 10);
        var cell = GroupOf(env, SkillIds.WZ_ICEWALL).Units.Single(u => u.X == 12 && u.Y == 10);
        Assert.Equal(400, cell.Val1);
        var p = env.AddPlayer(11, 10, out _, job: 1, baseLv: 50);
        p.Status = env.Data.Status.Calc(p);
        env.Run(() => Combat.UnitAttack(env.Map, p, cell.Id, 1));
        env.Advance(3000);
        Assert.True(cell.Val1 < 400, $"Ice Wall HP {cell.Val1}");
    }

    [Fact]
    public void FireBallSplashReachesIceWallButMonstersDoNotDamageIt()
    {
        var env = new SkillEnv();
        var wiz = WizardSkillTests.Wizard(env, 10, 10, out _);
        Place(env, wiz, SkillIds.WZ_ICEWALL, 1, 15, 10);
        var cell = GroupOf(env, SkillIds.WZ_ICEWALL).Units.Single(u => u.X == 15 && u.Y == 10);
        var mob = env.AddMob("GOLEM", 16, 10);
        var bl = env.Run(() => SkillUnitBlocks.Find(env.Map, cell.Id))!;
        // Fire Ball on the golem: the 5x5 splash covers the wall cell (BL_CHAR|BL_SKILL)
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, wiz, mob, SkillIds.MG_FIREBALL, 10, env.Clock.NowMs, 0));
        env.Advance(2000);
        Assert.True(cell.Val1 < 400, $"Ice Wall HP {cell.Val1}");
        // can_damage_skill 1: a monster's hit does nothing to the unit
        var before = cell.Val1;
        Assert.Equal(0, env.Run(() => Combat.StatusDamage(env.Map, mob, bl, 100, 0)));
        Assert.Equal(before, cell.Val1);
    }

    [Fact]
    public void TrapsTakeNormalAttacksAndTargetTrapSkillsOnly()
    {
        var env = new SkillEnv();
        var hunter = HunterSkillTests.Hunter(env, 10, 10, out _);
        Place(env, hunter, SkillIds.HT_LANDMINE, 5, 14, 10);
        var cell = GroupOf(env, SkillIds.HT_LANDMINE).Units[0];
        var bl = env.Run(() => SkillUnitBlocks.Find(env.Map, cell.Id))!;
        var p = env.AddPlayer(13, 10, out _, job: 1, baseLv: 50);
        Assert.True(env.Run(() => Combat.IsEnemy(p, bl))); // skill 0: a normal attack may hit the trap
        Assert.True(env.Run(() => SkillAttack.CheckTarget(p, bl, SkillFlag.BctEnemy)));
        // ud->skill_id: Bash has no INF2_TARGETTRAP, Arrow Shower has
        Assert.False(env.Run(() => SkillUnitBlocks.CheckTarget(p, bl, SkillFlag.BctEnemy, SkillIds.SM_BASH)));
        Assert.True(env.Run(() => SkillUnitBlocks.CheckTarget(p, bl, SkillFlag.BctEnemy, SkillIds.AC_SHOWER)));
        // a Fire Ball cannot be aimed at a trap (skill.cpp:4708-4722)
        Assert.True(SkillUnitBlocks.CannotAimAtTrap(env.Map, SkillIds.MG_FIREBALL, bl));
        var hp = cell.Val1;
        env.Run(() => Combat.UnitAttack(env.Map, p, cell.Id, 0));
        env.Advance(3000);
        Assert.True(cell.Val1 < hp || !cell.Alive || GroupOf(env, SkillIds.HT_LANDMINE).UnitId == SkillUnits.UntUsedTraps);
    }

    [Fact]
    public void OtherUnitsAreNotTargets()
    {
        var env = new SkillEnv();
        var wiz = WizardSkillTests.Wizard(env, 10, 10, out _);
        Place(env, wiz, SkillIds.MG_SAFETYWALL, 1, 12, 10);
        var cell = GroupOf(env, SkillIds.MG_SAFETYWALL).Units[0];
        var bl = env.Run(() => SkillUnitBlocks.Find(env.Map, cell.Id))!;
        Assert.False(env.Run(() => Combat.IsEnemy(wiz, bl)));
        Assert.Equal(0, env.Run(() => SkillAttack.ForEachInArea(env.Map, 0, 0, 39, 39, wiz, SkillFlag.BctEnemy, null, skillUnits: true)));
    }
}

/// <summary>RG_GRAFFITI and RG_CLEANER (Skills/RogueSkills.cs).</summary>
public sealed class GraffitiTests
{
    private static Player Rogue(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: 17 /* JOB_ROGUE */, baseLv: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("RG_", StringComparison.Ordinal) || s.Name.StartsWith("TF_", StringComparison.Ordinal)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    [Fact]
    public void GraffitiShowsItsTextOncePerMapAndCleanerRemovesIt()
    {
        var env = new SkillEnv();
        var p = Rogue(env, 10, 10, out var client);
        p.SkillState.Message = "hello"u8.ToArray();
        var scribble = SkillImpls.Get(SkillIds.RG_GRAFFITI)!;
        Assert.True(env.Run(() => scribble.CheckCastBegin(env.Map, p, 1)));
        env.Run(() => scribble.CastEndPos2(env.Map, p, 11, 10, 1, env.Clock.NowMs, 0));
        var g = Assert.Single(SkillUnits.Groups(env.Map), g => g.UnitId == SkillUnits.UntGraffiti);
        var entry = Assert.Single(client.Of<RoServer.Protocol.ZcGraffitiEntry>());
        Assert.Equal("hello"u8.ToArray(), entry.Msg.TakeWhile(b => b != 0).ToArray());
        Assert.Equal(RoServer.Protocol.ZcGraffitiEntry.PacketLength, entry.Encode().Length); // msg.80B, padded by the encoder
        // skill.cpp:8362-8366: a second Graffiti fails while one exists
        Assert.False(env.Run(() => scribble.CheckCastBegin(env.Map, p, 1)));
        // the Cleaner's 11x11 area (SplashArea 5) around 14,12 covers 11,10
        env.Run(() => SkillImpls.Get(SkillIds.RG_CLEANER)!.CastEndPos2(env.Map, p, 14, 12, 1, env.Clock.NowMs, 0));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), x => x.UnitId == SkillUnits.UntGraffiti);
        Assert.True(env.Run(() => scribble.CheckCastBegin(env.Map, p, 1)));
    }
}

using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Hunter skills (Skills/HunterSkills.cs) and the trap units (Skills/SkillUnits.cs).</summary>
public sealed class HunterSkillTests
{
    internal static Player Hunter(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: 11 /* JOB_HUNTER */, baseLv: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("AC_", StringComparison.Ordinal) || s.Name.StartsWith("HT_", StringComparison.Ordinal)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        Assert.Equal(5, SkillTree.Check(p, SkillIds.HT_LANDMINE));
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    private static void Place(SkillEnv env, Unit src, int skillId, int lv, int x, int y) =>
        env.Run(() => SkillImpls.Get(skillId)!.CastEndPos2(env.Map, src, x, y, lv, env.Clock.NowMs, 0));

    private static SkillUnitGroup GroupOf(SkillEnv env, int skillId) => SkillUnits.Groups(env.Map).Single(g => g.SkillId == skillId);

    [Fact]
    public void LandMineGoesOffUnderAnEnemyThenGoes()
    {
        var env = new SkillEnv();
        var p = Hunter(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 14, 10);
        Place(env, p, SkillIds.HT_LANDMINE, 5, 14, 10);
        Assert.Equal(SkillUnits.UntLandMine, GroupOf(env, SkillIds.HT_LANDMINE).UnitId);
        Assert.Equal(3500, GroupOf(env, SkillIds.HT_LANDMINE).Units[0].Val1); // the trap's HP
        Assert.Equal(1065, GroupOf(env, SkillIds.HT_LANDMINE).ItemId);
        env.Advance(200);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.TargetId == (uint)mob.Id && n.SkillId == SkillIds.HT_LANDMINE);
        Assert.Equal(SkillUnits.UntUsedTraps, GroupOf(env, SkillIds.HT_LANDMINE).UnitId);
        Assert.Contains(client.Of<ZcSpriteChange2>(), c => c.Val == SkillUnits.UntUsedTraps);
        env.Advance(1600);
        Assert.Empty(SkillUnits.Groups(env.Map));
    }

    [Fact]
    public void AnUnusedTrapTurnsBackIntoItsItem()
    {
        var env = new SkillEnv();
        var p = Hunter(env, 10, 10, out _);
        Place(env, p, SkillIds.HT_SANDMAN, 1, 14, 10);
        env.Advance(GroupOf(env, SkillIds.HT_SANDMAN).Limit + 200);
        Assert.Empty(SkillUnits.Groups(env.Map));
        var item = Assert.Single(env.Run(() => env.Map.Units.OfType<FloorItem>().ToList()));
        Assert.Equal(1065, item.Item.NameId);
    }

    [Fact]
    public void TalkieBoxSaysItsTextWhenSteppedOn()
    {
        var env = new SkillEnv();
        var p = Hunter(env, 10, 10, out var client);
        env.Run(() => HunterSkills.RequestWithText(env.Map, p, SkillIds.HT_TALKIEBOX, 1, 14, 10, "hello\0junk"u8.ToArray()));
        Assert.Equal("hello"u8.ToArray(), p.SkillState.Message);
        Place(env, p, SkillIds.HT_TALKIEBOX, 1, 14, 10); // the cast itself waits for the cast time
        var g = GroupOf(env, SkillIds.HT_TALKIEBOX);
        Assert.Equal("hello"u8.ToArray(), g.ValStr);
        env.AddMob("PORING", 14, 10);
        env.Advance(200);
        Assert.Equal("hello"u8.ToArray(), client.Of<ZcTalkboxChatcontents>().Single().Message.TakeWhile(b => b != 0).ToArray());
        Assert.Equal(SkillUnits.UntUsedTraps, g.UnitId);
    }

    [Fact]
    public void AnkleSnareHoldsTheTargetOnItsCell()
    {
        var env = new SkillEnv();
        var p = Hunter(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 14, 10);
        Place(env, p, SkillIds.HT_ANKLESNARE, 5, 14, 10);
        env.Advance(200);
        var g = GroupOf(env, SkillIds.HT_ANKLESNARE);
        Assert.Equal(mob.Id, g.Val2);
        var ankle = mob.Sc.Get(Sc.Ankle)!;
        Assert.Equal(g.GroupId, ankle.Val2);
        Assert.Equal(-1, g.Interval);
        Assert.Single(client.Of<ZcSkillUpdate>()); // clif_skillunit_update
        Assert.False(Combat.CanMove(mob, env.Clock.NowMs));
        // the trap goes with the snare; removing it lets the target go
        env.Run(() => SkillUnits.DelGroup(env.Map, g));
        Assert.False(mob.Sc.Has(Sc.Ankle));
    }

    [Fact]
    public void SkidTrapPushesAwayFromWhereTheHunterStood()
    {
        var env = new SkillEnv();
        var p = Hunter(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 14, 10);
        Place(env, p, SkillIds.HT_SKIDTRAP, 5, 14, 10);
        env.Advance(200);
        var blew = env.Data.Skills.Get(SkillIds.HT_SKIDTRAP)!.GetBlewCount(5);
        Assert.Equal((14 + blew, 10), (mob.X, mob.Y));
        Assert.True(mob.Sc.Has(Sc.Stop)); // RENEWAL: stopped for a while
        Assert.Equal(SkillUnits.UntUsedTraps, GroupOf(env, SkillIds.HT_SKIDTRAP).UnitId);
    }

    [Fact]
    public void SandmanPutsTheAreaToSleepWithoutDamage()
    {
        var env = new SkillEnv();
        var p = Hunter(env, 10, 10, out var client);
        var mobs = new[] { env.AddMob("GOLEM", 14, 10), env.AddMob("GOLEM", 15, 11), env.AddMob("GOLEM", 13, 9) };
        Place(env, p, SkillIds.HT_SANDMAN, 5, 14, 10);
        env.Advance(200);
        Assert.Contains(mobs, m => m.Sc.Has(Sc.Sleep));
        Assert.DoesNotContain(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.HT_SANDMAN);
    }

    [Fact]
    public void RemoveTrapGivesTheTrapBack()
    {
        var env = new SkillEnv();
        var p = Hunter(env, 10, 10, out _);
        Place(env, p, SkillIds.HT_LANDMINE, 1, 11, 10);
        var g = GroupOf(env, SkillIds.HT_LANDMINE);
        env.Run(() => ((TrapTargetSkill)SkillImpls.Get(SkillIds.HT_REMOVETRAP)!).CastEndTrap(env.Map, p, g.Units[0], g, 1, env.Clock.NowMs));
        Assert.Empty(SkillUnits.Groups(env.Map));
        Assert.Contains(p.Inventory, i => i.NameId == 1065 && i.Amount == 1);
    }

    [Fact]
    public void RemoveTrapIsAimedAtTheTrapUnit()
    {
        var env = new SkillEnv();
        var p = Hunter(env, 10, 10, out var client);
        Place(env, p, SkillIds.HT_LANDMINE, 1, 11, 10);
        var g = GroupOf(env, SkillIds.HT_LANDMINE);
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.HT_REMOVETRAP, 1, g.Units[0].Id)));
        Assert.Empty(SkillUnits.Groups(env.Map));
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == SkillIds.HT_REMOVETRAP && u.TargetAid == (uint)g.Units[0].Id);
    }

    [Fact]
    public void SpringTrapUsesUpTheTrap()
    {
        var env = new SkillEnv();
        var p = Hunter(env, 10, 10, out _);
        Place(env, p, SkillIds.HT_CLAYMORETRAP, 1, 12, 10);
        var g = GroupOf(env, SkillIds.HT_CLAYMORETRAP);
        env.Run(() => ((TrapTargetSkill)SkillImpls.Get(SkillIds.HT_SPRINGTRAP)!).CastEndTrap(env.Map, p, g.Units[0], g, 5, env.Clock.NowMs));
        Assert.Equal(SkillUnits.UntUsedTraps, g.UnitId);
        env.Advance(1700);
        Assert.Empty(SkillUnits.Groups(env.Map));
        Assert.Empty(env.Run(() => env.Map.Units.OfType<FloorItem>().ToList())); // a used trap does not come back
    }

    [Fact]
    public void DetectRevealsHiddenUnits()
    {
        var env = new SkillEnv();
        var p = Hunter(env, 10, 10, out _);
        var thief = env.AddPlayer(14, 10, out _, job: 6);
        env.Run(() => StatusChange.Start(env.Map, thief, thief, Sc.Hiding, 10000, 10, 0, 0, 0, 60_000, ScStart.NoAvoid));
        Assert.True(thief.Sc.Has(Sc.Hiding));
        Place(env, p, SkillIds.HT_DETECTING, 4, 14, 10);
        Assert.False(thief.Sc.Has(Sc.Hiding));
    }

    [Fact]
    public void BeastStrafingOnlyHitsBrutesAndInsects()
    {
        var env = new SkillEnv();
        var p = Hunter(env, 10, 10, out var client);
        var golem = env.AddMob("GOLEM", 12, 10); // formless
        var fabre = env.AddMob("FABRE", 10, 12); // insect
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, golem, SkillIds.HT_POWER, 1, env.Clock.NowMs, 0));
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, fabre, SkillIds.HT_POWER, 1, env.Clock.NowMs, 0));
        Assert.DoesNotContain(client.Of<ZcNotifySkill>(), n => n.TargetId == (uint)golem.Id);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.TargetId == (uint)fabre.Id);
    }
}

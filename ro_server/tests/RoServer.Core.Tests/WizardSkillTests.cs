using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Wizard skills (Skills/WizardSkills.cs) and their ground units (Skills/SkillUnits.cs).</summary>
public sealed class WizardSkillTests
{
    internal static Player Wizard(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: 9 /* JOB_WIZARD */, baseLv: 99, intStat: 99, dex: 99);
        // the whole Mage and Wizard trees at their maximum, so every prerequisite is met
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("MG_", StringComparison.Ordinal) || s.Name.StartsWith("WZ_", StringComparison.Ordinal)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        Assert.Equal(10, SkillTree.Check(p, SkillIds.WZ_STORMGUST));
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    private static int HitsOn(FakeClient client, Unit target, int skillId) =>
        client.Of<ZcNotifySkill>().Count(n => n.TargetId == (uint)target.Id && n.SkillId == skillId);

    [Fact]
    public void FirePillarWaitsForAnEnemyThenGoesOff()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 15, 10);
        env.Run(() => SkillImpls.Get(SkillIds.WZ_FIREPILLAR)!.CastEndPos2(env.Map, p, 15, 10, 10, env.Clock.NowMs, 0));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.WZ_FIREPILLAR && g.UnitId == SkillUnits.UntFirePillarWaiting);
        env.Advance(300);
        Assert.True(HitsOn(client, mob, SkillIds.WZ_FIREPILLAR) >= 1);
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.UnitId == SkillUnits.UntFirePillarWaiting);
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.WZ_FIREPILLAR && g.UnitId == SkillUnits.UntUsedTraps);
        env.Advance(2000);
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.WZ_FIREPILLAR);
    }

    [Fact]
    public void FirePillarSplitsItsDamageOverTheHitsForPlayers()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 12, 10);
        var d = env.Run(() => SkillAttack.Calc(env.Map, BattleFlagType.Magic, p, mob, SkillIds.WZ_FIREPILLAR, 10, 0));
        Assert.Equal(12, d.Div); // the hit count of level 10, shown positive after battle_apply_div_fix
    }

    [Fact]
    public void MeteorStormDropsOneMeteorAPerIntervalAfterThePosEffect()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out var client);
        p.Character.Int = 1; // a weak caster, so the target survives every meteor
        p.Status = env.Data.Status.Calc(p);
        var mob = env.AddMob("GOLEM", 16, 10);
        env.Run(() => StatusChange.Start(env.Map, null, mob, Sc.Ankle, 10000, 1, 0, 0, 0, 60_000, ScStart.NoAvoid)); // stays put
        env.Run(() => SkillImpls.Get(SkillIds.WZ_METEOR)!.CastEndPos2(env.Map, p, 16, 10, 5, env.Clock.NowMs, 0));
        var sk = env.Data.Skills.Get(SkillIds.WZ_METEOR)!;
        var meteors = sk.GetTime(5) / sk.UnitInterval; // level 5: splash 3 keeps every meteor on this small map
        Assert.Equal(meteors, SkillUnits.Groups(env.Map).Count(g => g.SkillId == SkillIds.WZ_METEOR));
        Assert.Empty(client.Of<ZcNotifyGroundskill>());
        Assert.Equal(0, HitsOn(client, mob, SkillIds.WZ_METEOR)); // no damage until the meteor falls
        env.Advance(1000);
        Assert.NotEmpty(client.Of<ZcNotifyGroundskill>());
        env.Advance(meteors * 1000 + 1000);
        Assert.Equal(meteors, client.Of<ZcNotifyGroundskill>().Count(e => e.SkillId == SkillIds.WZ_METEOR));
        Assert.Equal(meteors, HitsOn(client, mob, SkillIds.WZ_METEOR)); // each meteor covers the target (range 3, splash 3)
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.WZ_METEOR);
    }

    [Fact]
    public void TwoStormGustsShareOneTickset()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 16, 10);
        env.Run(() =>
        {
            SkillImpls.Get(SkillIds.WZ_STORMGUST)!.CastEndPos2(env.Map, p, 16, 10, 10, env.Clock.NowMs, 0);
            SkillImpls.Get(SkillIds.WZ_STORMGUST)!.CastEndPos2(env.Map, p, 16, 10, 10, env.Clock.NowMs, 0);
        });
        Assert.Equal(2, SkillUnits.Groups(env.Map).Count(g => g.SkillId == SkillIds.WZ_STORMGUST && g.Units.Count == 81));
        env.Advance(100);
        Assert.Equal(1, HitsOn(client, mob, SkillIds.WZ_STORMGUST)); // UF_NOOVERLAP: one hit per 450 ms for both
    }

    [Fact]
    public void QuagmireSlowsAndEndsForAPlayerWhoWalksOut()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 20, 20);
        var (agi, speed) = (mob.Status.Agi, mob.Status.Speed);
        env.Run(() => SkillImpls.Get(SkillIds.WZ_QUAGMIRE)!.CastEndPos2(env.Map, p, 10, 10, 5, env.Clock.NowMs, 0));
        env.Run(() => SkillImpls.Get(SkillIds.WZ_QUAGMIRE)!.CastEndPos2(env.Map, p, 20, 20, 5, env.Clock.NowMs, 0));
        env.Advance(200);
        Assert.Equal(50, mob.Sc.Get(Sc.Quagmire)!.Val2); // monsters: 10 * lv
        Assert.Equal(Math.Max(0, agi - 50), mob.Status.Agi);
        Assert.True(mob.Status.Speed > speed);
        Assert.False(p.Sc.Has(Sc.Quagmire)); // not on its caster
        // a player in a Quagmire keeps it while on its cells and loses it once off them
        env.Run(() => StatusChange.ScStart4(env.Map, mob, p, Sc.Quagmire, 100, 5, 0, 0, 0, 10_000));
        Assert.Equal(25, p.Sc.Get(Sc.Quagmire)!.Val2); // players: 5 * lv
        env.Advance(200);
        Assert.True(p.Sc.Has(Sc.Quagmire));
        env.Run(() => env.Map.MoveBlock(p, 30, 30));
        env.Advance(200);
        Assert.False(p.Sc.Has(Sc.Quagmire));
    }

    [Fact]
    public void IceWallBlocksTheCellsUntilItMelts()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out var client);
        env.Run(() => SkillImpls.Get(SkillIds.WZ_ICEWALL)!.CastEndPos2(env.Map, p, 15, 10, 1, env.Clock.NowMs, 0));
        var g = Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.WZ_ICEWALL);
        Assert.Equal(5, g.Units.Count);
        Assert.All(g.Units, u => Assert.Equal(400, u.Val1));
        // the caster is west of the wall (direction 6): the wall runs north to south
        Assert.All(g.Units, u => Assert.Equal(15, u.X));
        Assert.All(g.Units, u => Assert.False(env.Map.Cells.Walkable(u.X, u.Y)));
        Assert.Contains(client.Of<ZcUpdateMapinfo>(), m => m.Type == 5 && m.X == 15 && m.Y == 10);
        env.Advance(g.Limit + 9000); // the full duration, then 50 HP a second
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.WZ_ICEWALL);
        Assert.True(env.Map.Cells.Walkable(15, 10));
        Assert.Contains(client.Of<ZcUpdateMapinfo>(), m => m.Type == 0 && m.X == 15 && m.Y == 10);
    }

    /// <summary>
    /// skill_initunit (skill.cpp:11730-11751): each Ice Wall cell sends clif_changemapcell(5, AREA), then the entry; the
    /// entry's clif_changemapcell(5, SELF) goes to the unit itself, nobody (clif.cpp:5505-5506). Live batch 45 (item 206):
    /// rathena's trace has one ZC_UPDATE_MAPINFO per cell, ahead of its ZC_SKILL_ENTRY. A player who comes into sight
    /// later gets the entry first, then the cell (clif_getareachar_skillunit to SELF).
    /// </summary>
    [Fact]
    public void APlacedIceWallCellChangesTheCellBeforeItsEntry()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out var client);
        client.Clear();
        env.Run(() => SkillImpls.Get(SkillIds.WZ_ICEWALL)!.CastEndPos2(env.Map, p, 15, 10, 1, env.Clock.NowMs, 0));
        var g = Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.WZ_ICEWALL);
        var seen = client.Sent.Select(s => s switch
        {
            ZcUpdateMapinfo m => $"cell {m.X},{m.Y}",
            ZcSkillEntry e => $"entry {e.X},{e.Y}",
            _ => null,
        }).OfType<string>().ToList();
        Assert.Equal(g.Units.SelectMany(u => new[] { $"cell {u.X},{u.Y}", $"entry {u.X},{u.Y}" }), seen);
        var late = env.AddPlayer(12, 12, out var lc);
        var lateSeen = lc.Sent.Where(s => s is ZcUpdateMapinfo or ZcSkillEntry).Take(2).Select(s => s.GetType().Name).ToList();
        Assert.Equal(["ZcSkillEntry", "ZcUpdateMapinfo"], lateSeen);
    }

    [Fact]
    public void IceWallAndFirewallShowTheGroundEffectOnce()
    {
        // skill_castend_pos2 (skill.cpp:5421-5437) shows the effect for Fire Wall, but not for Ice Wall, which shows it
        // itself (icewall.cpp:14). The live comparison with rAthena (2026-12-15) saw ro_server send Ice Wall's twice.
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out var client);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 15, 10, SkillIds.WZ_ICEWALL, 1, env.Clock.NowMs, 0));
        Assert.Single(client.Of<ZcNotifyGroundskill>(), n => n.SkillId == SkillIds.WZ_ICEWALL);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 10, 14, SkillIds.MG_FIREWALL, 1, env.Clock.NowMs, 0));
        Assert.Single(client.Of<ZcNotifyGroundskill>(), n => n.SkillId == SkillIds.MG_FIREWALL);
        Assert.True(UnitSkill.OwnPosEffect(SkillIds.WZ_METEOR));
        Assert.False(UnitSkill.OwnPosEffect(SkillIds.WZ_QUAGMIRE));
    }

    [Fact]
    public void PneumaShowsOnlyItsCentreCell()
    {
        // UF_RANGEDSINGLEUNIT: the client draws the centre cell (skill.cpp:6299-6300); the other cells go out as
        // UNT_DUMMYSKILL (clif.cpp:5444-5445). The live comparison with rAthena (2026-12-15) saw ro_server send 9 Pneumas.
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out var client);
        env.Run(() => SkillUnits.Place(env.Map, p, SkillIds.AL_PNEUMA, 1, 12, 10, env.Clock.NowMs));
        var entries = client.Of<ZcSkillEntry>().ToList();
        Assert.Equal(9, entries.Count);
        var centre = Assert.Single(entries, e => e.Job == SkillUnits.UntPneuma);
        Assert.Equal((12, 10), (centre.X, centre.Y));
        Assert.Equal(8, entries.Count(e => e.Job == SkillUnits.UntDummySkill));
    }

    [Fact]
    public void JupitelThunderLandsAfterTheTimerSkillDelay()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 14, 10);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, SkillIds.WZ_JUPITEL, 10, env.Clock.NowMs, 0));
        Assert.Equal(0, HitsOn(client, mob, SkillIds.WZ_JUPITEL));
        env.Advance(200);
        Assert.Equal(1, HitsOn(client, mob, SkillIds.WZ_JUPITEL));
    }

    [Fact]
    public void WaterBallShootsOneBallPerWaterCell()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 14, 10);
        for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
                env.Map.Cells.SetCell(10 + dx, 10 + dy, MapCells.CellWater, true);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, SkillIds.WZ_WATERBALL, 2, env.Clock.NowMs, 0));
        Assert.Equal(9, SkillUnits.Groups(env.Map).Single(g => g.SkillId == SkillIds.WZ_WATERBALL).Units.Count);
        env.Advance(3000);
        Assert.Equal(9, HitsOn(client, mob, SkillIds.WZ_WATERBALL));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.WZ_WATERBALL);
    }

    [Fact]
    public void FrostNovaHitsAroundTheCaster()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out var client);
        var near = env.AddMob("GOLEM", 12, 10);
        var far = env.AddMob("GOLEM", 20, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.WZ_FROSTNOVA, 10, env.Clock.NowMs, 0));
        Assert.Equal(1, HitsOn(client, near, SkillIds.WZ_FROSTNOVA));
        Assert.Equal(0, HitsOn(client, far, SkillIds.WZ_FROSTNOVA));
    }

    [Fact]
    public void SightRasherEndsSightAndHitsAround()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out var client);
        var near = env.AddMob("GOLEM", 13, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.MG_SIGHT, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(Sc.Sight));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.WZ_SIGHTRASHER, 10, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(Sc.Sight));
        Assert.Equal(1, HitsOn(client, near, SkillIds.WZ_SIGHTRASHER));
    }

    [Fact]
    public void SightBlasterHitsTheFirstEnemyThatComesClose()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 20, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.WZ_SIGHTBLASTER, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(Sc.SightBlaster));
        env.Advance(100);
        Assert.True(p.Sc.Has(Sc.SightBlaster));
        env.Run(() => env.Map.MoveBlock(mob, 11, 10));
        env.Advance(100);
        Assert.Equal(1, HitsOn(client, mob, SkillIds.WZ_SIGHTBLASTER));
        Assert.False(p.Sc.Has(Sc.SightBlaster));
    }

    [Fact]
    public void SenseShowsTheMonsterInfo()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out var client);
        var poring = env.AddMob("PORING", 12, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, poring, SkillIds.WZ_ESTIMATION, 1, env.Clock.NowMs, 0));
        var info = Assert.Single(client.Of<ZcMonsterInfo>());
        Assert.Equal((ushort)poring.Data.Id, info.Job);
        Assert.Equal(1, info.Element); // water
        Assert.Equal(150, info.Wind); // wind against water 1
        Assert.Equal(25, info.Water);
    }

    [Fact]
    public void LordOfVermilionUsesTheRenewalRatioForPlayers()
    {
        var env = new SkillEnv();
        var p = Wizard(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 12, 10);
        var ratio = 100;
        SkillImpls.Get(SkillIds.WZ_VERMILION)!.CalculateSkillRatio(Combat.Side(p), Combat.Side(mob), 10, ref ratio, 0);
        Assert.Equal(100 + 300 + 1000, ratio);
        ratio = 100;
        SkillImpls.Get(SkillIds.WZ_VERMILION)!.CalculateSkillRatio(Combat.Side(mob), Combat.Side(p), 10, ref ratio, 0);
        Assert.Equal(100 + 180, ratio);
    }
}

// Skill gaps, second round (2026-12-15): the leftovers of the ro_server skill sweep and the stage-3 items of the 4th-job
// round. Expected values follow rathena (commit 1c33058); each test cites its source.
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class SkillGapRound2Tests
{
    [Theory]
    [InlineData(1000, 1000, 5, 880)] // 25000 -> low byte 168 = -88: 88 % of the max HP
    [InlineData(10, 10, 1, 5)] // 50: 50 % of the HP
    [InlineData(1024, 2000, 1, 0)] // 5120 -> low byte 0: nothing
    [InlineData(20, 100, 1, 19)] // 100 > 99: all of the HP, but never the last point
    [InlineData(100, 500, 1, 60)] // 500 -> low byte 244 = -12: 12 % of the max HP
    public void JyusatsuHpLossKeepsTheInt8Rate(long hp, long maxHp, int lv, long expected)
    {
        // illusiondeath.cpp:24 passes tstatus->hp * skill_lv * 5 as status_percent_damage's int8 hp_rate
        Assert.Equal(expected, KagerouOboroSkills.Jyusatsu.JyusatsuHpLoss(hp, maxHp, lv));
    }

    [Fact]
    public void JyusatsuFailsOnMonstersAndCursedPlayers()
    {
        var env = new SkillEnv();
        var src = env.AddPlayer(10, 10, out var client, job: 4211, baseLv: 99);
        var mob = env.AddMob("PORING", 11, 10);
        var hpMob = mob.Hp;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, src, mob, KagerouOboroSkills.KO_JYUSATSU, 5, env.Clock.NowMs, 0));
        Assert.Equal(hpMob, mob.Hp);
        Assert.False(mob.Sc.Has(Sc.Curse));

        var target = env.AddPlayer(12, 10, out _, baseLv: 99);
        env.Run(() => StatusChange.ScStart1(env.Map, target, target, Sc.Curse, 10000, 1, 60_000));
        var hp = Combat.Hp(target);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, src, target, KagerouOboroSkills.KO_JYUSATSU, 5, env.Clock.NowMs, 0));
        Assert.Equal(hp, Combat.Hp(target)); // tsc->getSCE(type) already set: clif_skill_fail
    }

    private static Player Meister(SkillEnv env, out FakeClient client)
    {
        var p = env.AddPlayer(10, 10, out client, job: 4253, baseLv: 200, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['M', 'T', '_', ..] or ['N', 'C', '_', ..] or ['W', 'S', '_', ..] or ['B', 'S', '_', ..] or ['M', 'C', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    [Fact]
    public void AbrSummonSendsItsHpBarToTheMaster()
    {
        // clif_summon_init at clif_spawn (clif.cpp:1735-1736, 23520-23537), clif_summon_hp_bar from mob_damage / mob_heal
        // (mob.cpp:2785-2788, 3878-3881; clif.cpp:23539-23556)
        var env = new SkillEnv();
        var p = Meister(env, out var client);
        client.Clear();
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, MeisterSkills.MT_SUMMON_ABR_BATTLE_WARIOR, 4, env.Clock.NowMs, 0));
        var abr = env.Run(() => env.Map.Units.OfType<Mob>().Single(m => m.MasterId == p.Id));
        var init = Assert.Single(client.Of<Protocol.ZcSummonHpInit>());
        Assert.Equal(((uint)abr.Id, (uint)abr.Status.MaxHp, (uint)abr.Status.MaxHp), (init.SummonAid, init.CurrentHp, init.MaxHp));
        Assert.NotEqual((uint)env.Data.Mobs.Get(abr.Data.Id)!.Status.MaxHp, init.MaxHp); // the master's stats, not the mob_db HP

        env.Run(() => Combat.StatusDamage(env.Map, null, abr, 100, 0));
        var upd = client.Of<Protocol.ZcSummonHpUpdate>().Last();
        Assert.Equal(((uint)abr.Id, (ushort)5, (uint)abr.Hp), (upd.SummonAid, upd.VarId, upd.Value));
        env.Run(() => SkillHelpers.Heal(env.Map, abr, 50, 0));
        Assert.Equal((uint)abr.Hp, client.Of<Protocol.ZcSummonHpUpdate>().Last().Value);

        // a plain monster sends none
        var count = client.Of<Protocol.ZcSummonHpUpdate>().Count();
        var mob = env.AddMob("PORING", 14, 10);
        env.Run(() => Combat.StatusDamage(env.Map, p, mob, 1, 0));
        Assert.Equal(count, client.Of<Protocol.ZcSummonHpUpdate>().Count());
    }

    [Fact]
    public void ShadowScarsKeepOneTimerEach()
    {
        // unit_addshadowscar / unit_shadowscar_timer (unit.cpp:4225-4275), clif_enchantingshadow_spirit (clif.cpp:1568-1580),
        // battle.cpp:1814-1815
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        var mob = env.AddMob("PORING", 11, 10);
        client.Clear();
        env.Run(() => ShadowCrossSkills.AddShadowScar(env.Map, mob, 1000));
        env.Run(() => ShadowCrossSkills.AddShadowScar(env.Map, mob, 3000));
        Assert.Equal(2, mob.Sc.Get(ShadowCrossSc.ShadowScar)!.Val1);
        Assert.Equal(new ushort[] { 1, 2 }, client.Of<Protocol.ZcTargetSpirits>().Select(x => x.Amount));
        Assert.Equal(106, ShadowCrossSkills.TargetDamage(mob, 100));
        env.Advance(1500);
        Assert.True(mob.Sc.Has(ShadowCrossSc.ShadowScar)); // one scar left; val1 stays 2 as in rathena
        Assert.Equal(1, ShadowCrossSkills.ScarCount(mob));
        env.Advance(2000);
        Assert.False(mob.Sc.Has(ShadowCrossSc.ShadowScar));
        Assert.Equal(0, ShadowCrossSkills.ScarCount(mob));
    }

    [Fact]
    public void ShadowScarsKeepRunningAfterAMapChange()
    {
        // unit_shadowscar_timer (unit.cpp:4225-4250) runs on rathena's global timer, so a scar keeps counting when its unit
        // changes maps, and SC_SHADOW_SCAR (no RemoveOnChangeMap, db/re/status.yml:7989-7990) ends with the last one there.
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        env.Run(() => ShadowCrossSkills.AddShadowScar(env.Map, p, 1000));
        env.Run(() => ShadowCrossSkills.AddShadowScar(env.Map, p, 3000));
        env.Advance(500);
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        var other = new MapInstance(TestData.Grid(Enumerable.Repeat(new string('.', 20), 20).ToArray()), env.Clock)
        {
            Data = env.Data, Random = new SeededRandom(2),
        };
        void RunOther(Action a) { other.Actor.Post(a); other.Actor.Pump(); }
        RunOther(() => other.Add(p));
        Assert.True(p.Sc.Has(ShadowCrossSc.ShadowScar));
        Assert.Equal(2, ShadowCrossSkills.ScarCount(p));
        env.Clock.Advance(600); // 1100 ms in: the first scar is gone
        other.Actor.Pump();
        Assert.Equal(1, ShadowCrossSkills.ScarCount(p));
        Assert.True(p.Sc.Has(ShadowCrossSc.ShadowScar));
        env.Clock.Advance(2000); // 3100 ms in: the last one ends the status on the new map
        other.Actor.Pump();
        Assert.Equal(0, ShadowCrossSkills.ScarCount(p));
        Assert.False(p.Sc.Has(ShadowCrossSc.ShadowScar));
    }

    [Fact]
    public void EnchantingShadowLeavesScarsOnHits()
    {
        // skill.cpp:1300-1308: SC_SHADOW_WEAPON val1 % a hit, for SHC_ENCHANTING_SHADOW's Duration2
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ShadowCrossSc.ShadowWeapon, 10000, 100, 60_000)); // val1 100: every hit
        env.Run(() => SkillAttack.AdditionalEffect(env.Map, p, mob, 0, 0, 0x1, DamageLevel.Def, env.Clock.NowMs));
        Assert.Equal(1, ShadowCrossSkills.ScarCount(mob));
        env.Run(() => SkillAttack.AdditionalEffect(env.Map, p, mob, WhitesmithSkills.WS_CARTTERMINATION, 1, 0x1, DamageLevel.Def, env.Clock.NowMs));
        Assert.Equal(1, ShadowCrossSkills.ScarCount(mob)); // the skills left out of the item effects leave none
    }

    [Fact]
    public void InfiltrateBringsTheClonesNextToTheCaster()
    {
        // infiltrate.cpp:61-79 with skill_shimiru_check_cell (skill.cpp:4160-4172) and skill_unit_move_unit_group (12663-12753)
        var env = new SkillEnv();
        var p = env.AddPlayer(20, 20, out var client);
        var g = env.Run(() => SkillUnits.Place(env.Map, p, ShinkiroSkills.SS_SHINKIROU, 1, 5, 5, env.Clock.NowMs))!;
        var id = g.Units[0].Id;
        client.Clear();
        env.Run(() => ShinkiroSkills.Infiltrate.MoveClones(env.Map, p));
        var cell = g.Units[0];
        Assert.Equal(id, cell.Id);
        Assert.NotEqual((20, 20), (cell.X, cell.Y)); // the caster's own cell is taken
        Assert.True(Math.Max(Math.Abs(cell.X - 20), Math.Abs(cell.Y - 20)) <= 3);
        Assert.Contains(client.Of<Protocol.ZcSkillEntry>(), e => e.Aid == (uint)id && e.X == cell.X && e.Y == cell.Y);
        Assert.Single(ShinkiroSkills.Clones(env.Map, p));
    }
    [Fact]
    public void MovingAGroupReusesItsOwnCellsAndEndsPneumaOffTheCells()
    {
        // skill_unit_move_unit_group (skill.cpp:12663-12753): a 3x3 Pneuma moved 1 cell east. The west column lands on the
        // middle column (m_flag 1) and takes the place of the east column's target (m_flag 2, which stays); the middle and
        // east columns (m_flag 3 / 2) are not moved or shown again. skill_unit_effect flag 4 runs onout on the cells left:
        // SC_PNEUMA ends for a player no longer on any cell (skill_unit_onout, skill.cpp:7632-7637).
        var env = new SkillEnv();
        var p = env.AddPlayer(11, 10, out var client);
        var g = env.Run(() => SkillUnits.Place(env.Map, p, SkillIds.AL_PNEUMA, 1, 12, 10, env.Clock.NowMs))!;
        env.Advance(200);
        Assert.True(p.Sc.Has(Sc.Pneuma));
        var ids = g.Units.Select(u => u.Id).ToHashSet();
        var westIds = g.Units.Where(u => u.X == 11).Select(u => u.Id).ToHashSet();
        client.Clear();
        env.Run(() => SkillUnits.MoveGroup(env.Map, g, 1, 0));
        Assert.Equal(ids, g.Units.Select(u => u.Id).ToHashSet());
        Assert.Equal(
            [(12, 9), (12, 10), (12, 11), (13, 9), (13, 10), (13, 11), (14, 9), (14, 10), (14, 11)],
            g.Units.Select(u => (u.X, u.Y)).OrderBy(c => c).ToArray());
        Assert.All(g.Units.Where(u => westIds.Contains(u.Id)), u => Assert.Equal(14, u.X)); // west column -> east of the east column
        var shown = client.Of<Protocol.ZcSkillEntry>().ToList();
        Assert.Equal(3, shown.Count);
        Assert.All(shown, e => Assert.Contains(e.Aid, westIds.Select(x => (uint)x)));
        Assert.Empty(client.Of<Protocol.ZcSkillDisappear>()); // still in sight
        Assert.False(p.Sc.Has(Sc.Pneuma));
    }
}

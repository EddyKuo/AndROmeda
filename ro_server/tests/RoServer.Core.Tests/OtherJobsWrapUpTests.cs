// The 2026-12-15 "other jobs" wrap-up (docs/4-status/42-coverage/423-server-skills-coverage.md 〈其他職業技能收尾〉). Expected behaviour from
// rathena (commit 1c33058), cited per test.
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

public sealed class OtherJobsWrapUpTests
{
    private const int OptionHide = 0x2, OptionCloak = 0x4;

    // status_check_skilluse with flag 2 sets hide_flag = OPTION_HIDE only (status.cpp:2230-2231), and skill_unit_onplace
    // only skips OPTION_HIDE (skill.cpp:6392): a cloaked unit is caught by area hits and ground units, a hidden one is not.
    [Fact]
    public void AreaSearchesAndGroundUnitsSkipTheHiddenButNotTheCloaked()
    {
        var env = new SkillEnv();
        var hidden = env.AddPlayer(12, 10, out _);
        var cloaked = env.AddPlayer(10, 12, out _);
        var plain = env.AddPlayer(8, 10, out _);
        hidden.Character.Option = OptionHide;
        cloaked.Character.Option = OptionCloak;
        var mob = env.AddMob("PORING", 10, 10);
        var found = new List<Unit>();
        env.Run(() => SkillAttack.ForEachInRange(env.Map, mob, 3, mob, SkillFlag.BctEnemy, found.Add));
        Assert.Contains(cloaked, found);
        Assert.Contains(plain, found);
        Assert.DoesNotContain(hidden, found);

        // Pneuma gives its status from skill_unit_onplace only (skill.cpp:6467-6471)
        env.Run(() => SkillUnits.Place(env.Map, plain, SkillIds.AL_PNEUMA, 1, 10, 13, env.Clock.NowMs, 0));
        env.Run(() => SkillUnits.Place(env.Map, plain, SkillIds.AL_PNEUMA, 1, 13, 10, env.Clock.NowMs, 0));
        env.Advance(300);
        Assert.True(cloaked.Sc.Has(Sc.Pneuma));
        Assert.False(hidden.Sc.Has(Sc.Pneuma));
    }
    // Camouflage hides like Stealth Field and Su Hide: status_check_skilluse with skill 0 or flag 0 (status.cpp:2252) and
    // status_check_visibility (2327) keep the player from monsters that are neither bosses nor detectors. At cast end
    // (flag 1) only hiding counts, so a skill already cast still lands (skill.cpp:4989).
    [Fact]
    public void CamouflageHidesFromPlainMonstersButNotFromBosses()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var mob = env.AddMob("PORING", 12, 10);
        var boss = env.AddMob("BAPHOMET", 8, 10);
        Assert.True(Combat.CanTarget(mob, p));
        p.SkillState.Temporary[RangerSkills.RA_CAMOUFLAGE] = 3; // level 3: no wall needed (status.cpp:10512-10514)
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, RangerSc.Camouflage, 100, 3, 0, 0, 0, 60_000));
        Assert.True(p.Sc.Has(RangerSc.Camouflage));
        Assert.False(Combat.CanTarget(mob, p));
        Assert.False(Combat.CheckVisibility(mob, p));
        Assert.True(Combat.CanTarget(boss, p));
        Assert.True(Combat.CheckVisibility(boss, p));
        var bolt = env.Data.Skills.Get(SkillIds.MG_COLDBOLT)!;
        Assert.True(Combat.HiddenFrom(mob, p, bolt, 0));
        Assert.False(Combat.HiddenFrom(mob, p, bolt, 1));
    }

    // Hiding and cloaking stop normal attacks and skill requests (hide_flag OPTION_HIDE|OPTION_CLOAK|OPTION_CHASEWALK at
    // flag 0), cast end and area hits only hiding (status.cpp:2229-2231); a TargetHidden skill sees through hiding
    // (2233-2235); a boss still finds a hidden player (2245-2248).
    [Fact]
    public void HidingAndCloakingFollowTheCheckFlag()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var mob = env.AddMob("PORING", 12, 10);
        var boss = env.AddMob("BAPHOMET", 8, 10);
        p.Character.Option = OptionCloak;
        Assert.False(Combat.CanTarget(mob, p));
        Assert.False(Combat.CheckVisibility(mob, p));
        var bolt = env.Data.Skills.Get(SkillIds.MG_COLDBOLT)!;
        Assert.True(Combat.HiddenFrom(mob, p, bolt, 0));
        Assert.False(Combat.HiddenFrom(mob, p, bolt, 1));
        p.Character.Option = OptionHide;
        Assert.True(Combat.HiddenFrom(mob, p, bolt, 2));
        Assert.False(Combat.HiddenFrom(boss, p, bolt, 0));
        var targetHidden = env.Data.Skills.All.First(s => s.Inf2.Contains("TargetHidden"));
        Assert.False(Combat.HiddenFrom(mob, p, targetHidden, 2));
    }
    // unit_set_walkdelay on a running unit (ud->state.running) does not stop it: unit_resume_running starts SC_RUN again
    // when it can move and sends clif_walkok (unit.cpp:2049-2054, 1846-1859).
    [Fact]
    public void AWalkDelayOnARunnerResumesTheRun()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 10, out var client);
        env.Run(() =>
        {
            Assert.True(StatusChange.ScStart4(env.Map, p, p, TaekwonSc.Run, 100, 5, 6 /* east */, 0, 0, 0));
            Assert.True(TaekwonSkills.Run(env.Map, p));
        });
        env.Advance(200);
        Assert.True(p.IsWalking);
        client.Clear();
        env.Run(() => Assert.True(Combat.SetWalkDelay(env.Map, p, env.Clock.NowMs, 300, 1)));
        Assert.True(p.IsWalking); // not stopped
        Assert.Empty(client.Of<RoServer.Protocol.ZcNotifyPlayermove>());
        env.Advance(350);
        Assert.True(p.Sc.Has(TaekwonSc.Run));
        // clif_walkok, then (SC_RUN's 55% haste, status.cpp:8161-8162) the old path's change of target at the next cell
        Assert.NotEmpty(client.Of<RoServer.Protocol.ZcNotifyPlayermove>());
        Assert.Contains(client.Of<RoServer.Protocol.ZcUseSkill>(), u => u.SkillId == TaekwonSkills.TK_RUN);
    }
    // skill_pos_maxcount_check (skill.cpp:477-506, land_skill_limit 9 = BL_PC | BL_HOM): a fourth Fire Wall
    // (ActiveInstance Max 3) is refused at the request with clif_skill_fail (unit.cpp:2645-2646); a monster is not limited.
    [Fact]
    public void ActiveInstanceLimitsTheCastersUnits()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 2, baseLv: 99, intStat: 99, dex: 99);
        p.SkillState.Temporary[SkillIds.MG_FIREWALL] = 10;
        p.Character.Sp = p.Character.MaxSp = 999;
        for (var i = 0; i < 3; i++)
        {
            Assert.True(env.Run(() => SkillUnits.PosMaxCountCheck(env.Map, p, 16, 30, SkillIds.MG_FIREWALL, 10, 0x1, true)));
            env.Run(() => SkillUnits.Place(env.Map, p, SkillIds.MG_FIREWALL, 10, 14, 6 + 4 * i, env.Clock.NowMs, 0));
        }
        Assert.False(env.Run(() => SkillUnits.PosMaxCountCheck(env.Map, p, 16, 30, SkillIds.MG_FIREWALL, 10, 0x1, false)));
        client.Clear();
        Assert.False(env.Run(() => UnitSkill.RequestPos(env.Map, p, SkillIds.MG_FIREWALL, 10, 16, 10)));
        Assert.Contains(client.Of<RoServer.Protocol.ZcAckTouseskill>(), a => a.SkillId == SkillIds.MG_FIREWALL);
        var mob = env.AddMob("PORING", 20, 20);
        Assert.True(env.Run(() => SkillUnits.PosMaxCountCheck(env.Map, mob, 16, 30, SkillIds.MG_FIREWALL, 10, 0x2, true))); // BL_MOB not in 9
    }
    // status_change_end of SC_FULL_THROTTLE shows EFST_DEC_AGI for the SC_REBOUND time, SC_REBOUND's end takes it off
    // (status.cpp:13924-13933).
    [Fact]
    public void FullThrottleEndsWithTheDecreaseAgiIcon()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ThirdJobGapSc.FullThrottle, 100, 1, 10_000));
        client.Clear();
        env.Run(() => StatusChange.End(env.Map, p, ThirdJobGapSc.FullThrottle));
        Assert.True(p.Sc.Has(ThirdJobGapSc.Rebound));
        var on = Assert.Single(client.Of<RoServer.Protocol.ZcMsgStateChange3>(), c => c.Index == Efst.DecAgi);
        Assert.Equal((uint)UnitSkill.Time2(env.Map, ThirdJobGapSkills.ALL_FULL_THROTTLE, 1), on.Total);
        env.Run(() => StatusChange.End(env.Map, p, ThirdJobGapSc.Rebound));
        Assert.Contains(client.Of<RoServer.Protocol.ZcMsgStateChange>(), c => c.Index == Efst.DecAgi && c.State == 0);
    }
    // skill_produce_mix: pc_additem fails -> clif_additem, and with skill_drop_items_full the item is dropped at the
    // player (skill.cpp:13390-13395). The default (conf/battle/skill.conf:443: no) keeps it off the floor.
    [Fact]
    public void ProducedItemsThatDoNotFitDropOnlyWithSkillDropItemsFull()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        p.Character.InventorySlots = 0; // nothing fits
        var potion = env.Data.Items.Get(501)!;
        env.Run(() => GeneticSkills.AddProduced(p, env.Data, new Items.InventoryItem { NameId = 501, Amount = 2, Identify = true }, potion, 2));
        Assert.Empty(env.Run(() => env.Map.Units.OfType<Items.FloorItem>().ToList()));
        Assert.Contains(client.Of<RoServer.Protocol.ZcItemPickupAck>(), a => a.Result != 0);
        env.Run(() => GeneticSkills.AddProduced(p, env.Data, new Items.InventoryItem { NameId = 501, Amount = 2, Identify = true }, potion, 2, dropItemsFull: true));
        var floor = Assert.Single(env.Run(() => env.Map.Units.OfType<Items.FloorItem>().ToList()));
        Assert.True(Math.Abs(floor.X - 10) <= 1 && Math.Abs(floor.Y - 10) <= 1); // map_addflooritem picks a free cell next to the player
    }
    // SC_FUSION's HP cost on each weapon hit (battle.cpp:5224-5234): 2% of max HP against a monster; a player against a
    // player loses max HP / 13, or all of it at 20% HP or less.
    [Fact]
    public void FusionCostsHpOnEveryWeaponHit()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, baseLv: 99);
        var other = env.AddPlayer(11, 10, out _);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, TaekwonSc.Fusion, 100, 1, 60_000));
        var max = p.Status.MaxHp;
        p.Character.Hp = max;
        env.Run(() => ThirdJobExtras.WeaponCalcCost(env.Map, p, mob));
        Assert.Equal(max - 2 * max / 100, p.Character.Hp);
        env.Run(() => ThirdJobExtras.WeaponCalcCost(env.Map, p, other));
        Assert.Equal(max - 2 * max / 100 - max / 13, p.Character.Hp);
        p.Character.Hp = max / 5; // at 20%: the whole HP
        env.Run(() => ThirdJobExtras.WeaponCalcCost(env.Map, p, other));
        Assert.True(p.IsDead || p.Character.Hp == 0);
    }
}

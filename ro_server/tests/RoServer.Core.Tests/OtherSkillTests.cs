// The skills outside the jobs (Skills/OtherSkills.cs). Expected values follow rathena (commit 1c33058); each test cites
// its source under src/map/skills/other/.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class OtherSkillTests
{
    [Fact]
    public void RecallStartsTheReuseStatusAndFailsWithoutTheMap()
    {
        // guardiansrecall.cpp: sc_start for skill_get_cooldown, clif_skill_fail + SKILL_NOCONSUME_REQ when MAP_MORA is missing
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, baseLv: 99);
        Assert.False(env.Data.Maps.ContainsKey("mora"));
        var impl = SkillImpls.Get(OtherSkills.ALL_GUARDIAN_RECALL)!;
        client.Clear();
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, OtherSkills.ALL_GUARDIAN_RECALL, 1, env.Clock.NowMs, 0));
        var sc = env.Data.Skills.Get(OtherSkills.ALL_GUARDIAN_RECALL)!.Sc;
        Assert.True(sc >= 0);
        var entry = p.Sc.Get(sc);
        Assert.NotNull(entry);
        Assert.Equal(300_000, entry!.EndTick - env.Clock.NowMs); // Cooldown: 300000
        Assert.Equal(OtherSkills.ALL_GUARDIAN_RECALL, Assert.Single(client.Of<ZcAckTouseskill>()).SkillId);
        Assert.True(impl.SkipConsume(p));
        Assert.Equal(p.Map, env.Map);
    }

    [Fact]
    public void OdinsRecallOffersTheSavePointAtEveryLevel()
    {
        // odinsrecall.cpp: the menu is "Random" plus the save point at lv 1 and 2 (AL_TELEPORT lists it only from lv 2)
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, baseLv: 99);
        p.Character.SaveMap = "prontera";
        client.Clear();
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, OtherSkills.ALL_ODINS_RECALL, 2, env.Clock.NowMs, 0));
        var menu = Assert.Single(client.Of<ZcWarplist>());
        Assert.Equal(OtherSkills.ALL_ODINS_RECALL, menu.SkillId);
        Assert.Equal(2, menu.Maps.Count);
        Assert.Equal(OtherSkills.ALL_ODINS_RECALL, p.SkillState.MenuSkillId);
    }

    [Fact]
    public void OdinsPowerAndPartyFleeChangeTheStats()
    {
        // status.cpp:7404-7405, 7470-7471, 7786-7787, 7962-7963 (SC_ODINS_POWER), 7651-7652 (SC_PARTYFLEE)
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, baseLv: 99);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, OtherSkills.ALL_ODINS_POWER, 2, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(OtherSkills.ScOdinsPower));
        Assert.Equal(100, StatusChangeCalc.Watk(p.Sc, 0));
        Assert.Equal(100, StatusChangeCalc.PseudoBuffMatk(p.Sc, 0));
        var s = new StatusData { Def = 100, Mdef = 50, Flee = 10, Hit = 10 };
        OtherSkills.Derived(p.Sc, s);
        Assert.Equal((60, 10), (s.Def, s.Mdef));

        // partyflee.cpp: no party -> clif_skill_fail; flag & 1 starts SC_PARTYFLEE on the member
        var q = env.AddPlayer(11, 10, out var qc, baseLv: 99);
        qc.Clear();
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, q, q, OtherSkills.ALL_PARTYFLEE, 3, env.Clock.NowMs, 0));
        Assert.Single(qc.Of<ZcAckTouseskill>());
        Assert.False(q.Sc.Has(OtherSkills.ScPartyFlee));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, q, q, OtherSkills.ALL_PARTYFLEE, 3, env.Clock.NowMs, SkillFlag.BctParty | 1));
        Assert.True(q.Sc.Has(OtherSkills.ScPartyFlee));
        var f = new StatusData { Flee = 10 };
        OtherSkills.Derived(q.Sc, f);
        Assert.Equal(40, f.Flee);
    }

    [Fact]
    public void EclageHerbsEndTheirStatuses()
    {
        // sadagui.cpp: SC_STUN, SC_CONFUSION, SC_HALLUCINATION, SC_FEAR; sequoiadust.cpp: SC_POISON, SC_CURSE, ...
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, baseLv: 99);
        env.Run(() =>
        {
            StatusChange.ScStart1(env.Map, p, p, Sc.Stun, 10000, 1, 60_000);
            StatusChange.ScStart1(env.Map, p, p, Sc.Poison, 10000, 1, 60_000);
        });
        Assert.True(p.Sc.Has(Sc.Stun) && p.Sc.Has(Sc.Poison));
        client.Clear();
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, OtherSkills.ECL_SADAGUI, 1, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(Sc.Stun));
        Assert.True(p.Sc.Has(Sc.Poison));
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == OtherSkills.ECL_SADAGUI);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, OtherSkills.ECL_SEQUOIADUST, 1, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(Sc.Poison));
    }

    [Fact]
    public void SandmanTogglesSleepAndTheAnimationSkillsPlay()
    {
        // gmsandman.cpp: opt1 OPT1_SLEEP on, then off, with clif_changeoption; catcry.cpp: clif_skill_nodamage only
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, baseLv: 99);
        var mob = env.AddMob("PORING", 11, 10);
        client.Clear();
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, OtherSkills.GM_SANDMAN, 1, env.Clock.NowMs, 0));
        Assert.Equal(4, mob.Sc.Opt1);
        Assert.Contains(client.Of<ZcStateChange>(), s => s.Aid == (uint)mob.Id && s.BodyState == 4);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, OtherSkills.GM_SANDMAN, 1, env.Clock.NowMs, 0));
        Assert.Equal(0, mob.Sc.Opt1);

        client.Clear();
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, OtherSkills.ALL_CATCRY, 1, env.Clock.NowMs, 0));
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == OtherSkills.ALL_CATCRY);
    }
}

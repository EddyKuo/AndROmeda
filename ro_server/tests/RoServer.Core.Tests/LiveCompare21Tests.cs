using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Battle;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Fixes from the 2026-12-16 live comparison against rathena (acceptance batch 21).</summary>
public sealed class LiveCompare21Tests
{
    // clif.cpp:12932-12940: while casting, SO_SPELLFIST (and SA_CASTCANCEL) skip the canact_tick check; unit.cpp:2565-2568
    // runs the cast-time-0 Spell Fist with the bolt's timer still set, and spellfist.cpp cancels the bolt only after
    // clif_skill_nodamage. Live (batch 21): ro_server dropped the request (the bolt's cast had set canact_tick).
    [Fact]
    public void SpellFistDuringABoltCastEndsTheBoltAfterItsOwnPacket()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 4067, baseLv: 175, intStat: 60, dex: 1);
        p.SkillState.Temporary[SkillIds.MG_FIREBOLT] = 10;
        p.SkillState.Temporary[SorcererSkills.SO_SPELLFIST] = 5;
        p.Character.Sp = p.Character.MaxSp = 999;
        var pupa = env.AddMob("PUPA", 12, 10);
        var hp = pupa.Hp;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.MG_FIREBOLT, 10, pupa.Id)));
        env.Advance(800);
        Assert.True(p.Cast.Casting);
        client.Clear();
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SorcererSkills.SO_SPELLFIST, 5, p.Id)));
        var order = client.Sent.Select(x => x switch
        {
            ZcUseskillAck => "ack", ZcUseSkill => "use", ZcDispel => "dispel",
            ZcMsgStateChange3 m when m.Index == 432 => "spellfist", _ => null,
        }).Where(x => x is not null).ToList();
        Assert.Equal(["ack", "use", "dispel", "spellfist"], order);
        Assert.False(p.Cast.Casting);
        var sf = p.Sc.Get(SorcererSc.SpellFist);
        Assert.NotNull(sf);
        Assert.Equal((5, SkillIds.MG_FIREBOLT, 10), (sf.Val1, sf.Val2, sf.Val3));
        env.Advance(5000);
        Assert.Equal(hp, pupa.Hp); // the bolt never lands
    }

    // clif_updatestatus (clif.cpp:3682-3690): a dead player's HP goes out as 1, a novice's as half the max HP.
    // Live (batch 21): rathena's killing hit left "HP 1" on the client, ro_server's "HP 0".
    [Theory]
    [InlineData((short)7, false)]
    [InlineData((short)0, true)]
    public void ADeadPlayersHpIsShownAsOneOrHalfForNovices(short job, bool novice)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: job, baseLv: 50);
        client.Clear();
        env.Run(() => Combat.StatusDamage(env.Map, null, p, p.Character.Hp + 10, 0));
        Assert.True(p.IsDead);
        var hp = client.Of<ZcParChange>().Last(c => c.VarId == Sp.Hp).Count;
        Assert.Equal(novice ? p.Character.MaxHp / 2 : 1, hp);
    }

    // skill_attack's packet switch (skill.cpp:3009-3105): Comet multi-hit at its level from the caster, Chain Lightning's
    // bounce at level -2 one hit, Shield Press at level -1 (DMG_SINGLE goes out as DMG_MULTI_HIT, PACKETVER >= 20131223),
    // an elemental's Fire Arrow as a splash at -1, Severe Rainstorm's melee part under WM_SEVERE_RAINSTORM at -2.
    [Theory]
    [InlineData(WarlockSkills.WL_COMET, 5, WarlockSkills.WL_COMET, 5, DamageType.MultiHit)]
    [InlineData(WarlockSkills.WL_CHAINLIGHTNING_ATK, 5, WarlockSkills.WL_CHAINLIGHTNING_ATK, -2, DamageType.MultiHit)]
    [InlineData(RoyalGuardSkills.LG_SHIELDPRESS, 5, RoyalGuardSkills.LG_SHIELDPRESS, -1, DamageType.MultiHit)]
    [InlineData(ElementalSkills.EL_FIRE_ARROW, 5, ElementalSkills.EL_FIRE_ARROW, -1, DamageType.Splash)]
    [InlineData(MinstrelSkills.WM_SEVERE_RAINSTORM_MELEE, 5, MinstrelSkills.WM_SEVERE_RAINSTORM, -2, DamageType.Splash)]
    public void SpecialSkillDamagePacketsFollowSkillAttack(int skillId, int lv, int shownId, int shownLv, DamageType action)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 4055, baseLv: 175, intStat: 99, dex: 99);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        var type = skillId == RoyalGuardSkills.LG_SHIELDPRESS || skillId == MinstrelSkills.WM_SEVERE_RAINSTORM_MELEE ? BattleFlagType.Weapon : BattleFlagType.Magic;
        env.Run(() => SkillAttack.Attack(env.Map, type, p, p, mob, skillId, lv, env.Clock.NowMs, 0));
        var n = Assert.Single(client.Of<ZcNotifySkill>(), n => n.TargetId == (uint)mob.Id);
        Assert.Equal((shownId, shownLv, (sbyte)action, (uint)p.Id), ((int)n.SkillId, (int)n.Level, n.Action, n.Aid));
    }

    // unit.cpp:2375-2379: Resurrection on a living target that is not undead returns before clif_skillcasting.
    // Live (batch 21): rathena sent nothing for Resurrection 4 on a living Knight, ro_server sent ZC_USESKILL_ACK.
    [Fact]
    public void ResurrectionOnALivingTargetSendsNothing()
    {
        var env = new SkillEnv();
        var priest = env.AddPlayer(10, 10, out var client, job: 8, baseLv: 99, intStat: 40, dex: 99);
        priest.SkillState.Temporary[SkillIds.ALL_RESURRECTION] = 4;
        priest.Inventory.Add(new Items.InventoryItem { Index = 0, NameId = 717 /* Blue_Gemstone */, Amount = 5, Identify = true });
        var knight = env.AddPlayer(12, 10, out _, job: 7, baseLv: 99);
        client.Clear();
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, priest, SkillIds.ALL_RESURRECTION, 4, knight.Id)));
        Assert.Empty(client.Of<ZcUseskillAck>());
        Assert.Empty(client.Of<ZcUseSkill>());
        Assert.Equal(5, priest.Inventory.Single(i => i.NameId == 717).Amount);
    }

    // Live (batch 21, TK_RUN 10 then TK_READYSTORM): rathena runs at speed 67 (SC_RUN's 55% haste, status.cpp:8161-8162),
    // and the stance's castend stops the walk (skill.cpp:5072-5073), which ends SC_RUN (unit.cpp:1749-1752): ACK, STOPMOVE,
    // EFST_RUN off, EFST_STORMKICK_READY. The next TK_RUN starts a new run.
    [Fact]
    public void ASkillWhileRunningStopsTheRunAtItsCastEnd()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 2, out var client, job: 4046, baseLv: 99); // facing south: runs to higher y
        p.SkillState.Temporary[TaekwonSkills.TK_RUN] = 10;
        p.SkillState.Temporary[TaekwonSkills.TK_READYSTORM] = 1;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, TaekwonSkills.TK_RUN, 10, p.Id)));
        Assert.True(p.Sc.Has(TaekwonSc.Run));
        Assert.Equal(67, Combat.StatusOf(p).Speed);
        env.Advance(1000); // TK_RUN's delay; the live run used 1.2-1.5 s
        Assert.True(p.IsWalking, $"{p.X},{p.Y} run={p.Sc.Has(TaekwonSc.Run)} canact={p.CanActTick - env.Clock.NowMs}");
        client.Clear();
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, TaekwonSkills.TK_READYSTORM, 1, p.Id)));
        Assert.False(p.Sc.Has(TaekwonSc.Run));
        Assert.True(p.Sc.Has(TaekwonSc.ReadyStorm));
        Assert.False(p.IsWalking);
        var order = client.Sent.Select(x => x switch
        {
            ZcUseskillAck => "ack",
            ZcStopmove => "stop",
            ZcMsgStateChange { Index: 133, State: 0 } => "run-off",
            ZcUseSkill => "use",
            _ => null,
        }).Where(x => x is not null).ToArray();
        Assert.Equal(new[] { "ack", "stop", "run-off", "use" }, order);
    }

    // Live (batch 21): a Land Mine hit on a running Taekwon did not stop the run on rathena (SC_RUN ends only at the wall):
    // status_isendure counts SC_RUN and SC_WUGDASH when not visible (status.cpp:9334-9336).
    [Fact]
    public void ARunnerIsNotStoppedByDamage()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 2, out _, job: 4046, baseLv: 99);
        env.Run(() =>
        {
            Assert.True(StatusChange.ScStart4(env.Map, p, p, TaekwonSc.Run, 100, 10, (int)p.Dir, 0, 0, 0));
            Assert.True(TaekwonSkills.Run(env.Map, p));
        });
        env.Advance(200);
        Assert.True(p.IsWalking);
        Assert.True(Combat.IsEndure(env.Map, p, env.Clock.NowMs, visible: false));
        Assert.False(Combat.IsEndure(env.Map, p, env.Clock.NowMs, visible: true));
        env.Run(() => Combat.StatusDamage(env.Map, null, p, 10, 230));
        Assert.True(p.IsWalking);
        Assert.True(p.Sc.Has(TaekwonSc.Run));
    }

    // Live (batch 21, Detonator): rathena sent the caster's -30000 ZC_NOTIFY_SKILL as type 6; the DMG_SINGLE to DMG_MULTI_HIT
    // change skips DMGVAL_IGNORE (clif.cpp:6075-6082). A hit with damage still goes out as type 8.
    [Fact]
    public void ANoNumberSkillPacketStaysSingle()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 4056, baseLv: 175);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        env.Run(() =>
        {
            UnitSkill.Damage(env.Map, p, p, env.Clock.NowMs, 420, 0, UnitSkill.DmgValIgnore, 1, RangerSkills.RA_DETONATOR, 1, DamageType.Single);
            UnitSkill.Damage(env.Map, p, mob, env.Clock.NowMs, 420, 0, 100, 1, RangerSkills.RA_DETONATOR, 1, DamageType.Single);
        });
        var n = client.Of<ZcNotifySkill>().ToArray();
        Assert.Equal((sbyte)DamageType.Single, n[0].Action);
        Assert.Equal((sbyte)DamageType.MultiHit, n[1].Action);
    }

    // Live (batch 21, Claymore/Cluster Bomb damage): the Ranger got +10 INT from Research Trap 10 on rathena
    // (ZC_COUPLESTATUS INT 5+10), none on ro_server. status.cpp:4285-4286 (+lv INT), 3312-3313 (+200 + 20 * lv Max SP).
    [Fact]
    public void ResearchTrapGivesIntAndMaxSp()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4056, baseLv: 175);
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        var (int0, sp0) = (Combat.StatusOf(p).Int, Combat.StatusOf(p).MaxSp);
        p.SkillState.Temporary[RangerSkills.RA_RESEARCHTRAP] = 10;
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        Assert.Equal(int0 + 10, Combat.StatusOf(p).Int);
        Assert.True(Combat.StatusOf(p).MaxSp >= sp0 + 400, $"{sp0} -> {Combat.StatusOf(p).MaxSp}");
    }

    // Live (batch 21, Comet kill): rathena sent no ZC_STATE_CHANGE before the death vanish of a player without statuses;
    // status_change_clear returns early on an empty sc (status.cpp:13382-13383).
    [Fact]
    public void DyingWithoutStatusesSendsNoOptionPacket()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 7, baseLv: 99);
        Assert.True(p.Sc.Empty);
        client.Clear();
        env.Run(() => Combat.StatusDamage(env.Map, null, p, Combat.StatusOf(p).MaxHp + 10, 0));
        Assert.True(p.IsDead);
        Assert.Empty(client.Of<ZcStateChange>());

        // with a status to clear the option goes out (status.cpp:13411-13416)
        var q = env.AddPlayer(14, 10, out var client2, job: 7, baseLv: 99);
        Assert.True(env.Run(() => StatusChange.ScStart1(env.Map, q, q, Sc.IncreaseAgi, 100, 1, 60000)));
        client2.Clear();
        env.Run(() => Combat.StatusDamage(env.Map, null, q, Combat.StatusOf(q).MaxHp + 10, 0));
        Assert.Contains(client2.Of<ZcStateChange>(), s => s.Aid == (uint)q.Id && s.BodyState == 0 && s.HealthState == 0);
    }

    // Live (batch 21, Epiclesis revealing a Cloaking Exceed player): rathena sent the icon off (ZC_MSG_STATE_CHANGE)
    // before the option (ZC_STATE_CHANGE); status_change_end does clif_status_change, then clif_changeoption
    // (status.cpp:14083-14088).
    [Fact]
    public void AStatusEndSendsTheIconBeforeTheOption()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 4059, baseLv: 175);
        Assert.True(env.Run(() => StatusChange.ScStart4(env.Map, p, p, Sc.Hiding, 100, 10, 0, 0, 0, 60000)));
        client.Clear();
        env.Run(() => StatusChange.End(env.Map, p, Sc.Hiding));
        var order = client.Sent.Select(x => x switch
        {
            ZcMsgStateChange { State: 0 } => "icon",
            ZcStateChange => "option",
            _ => null,
        }).Where(x => x is not null).ToArray();
        Assert.Equal(new[] { "icon", "option" }, order);
    }

    // Live (batch 21): at the wall rathena sent EFST_TING on, EFST_RUN off, ZC_HIGHJUMP, ZC_STOPMOVE, EFST_TING off
    // (unit_run_hit, unit.cpp:1016-1036); ro_server had no EFST_TING.
    [Fact]
    public void ARunThatHitsTheWallShowsTing()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 35, out var client, job: 4046, baseLv: 99); // facing south: runs to higher y, the edge is near
        env.Run(() =>
        {
            Assert.True(StatusChange.ScStart4(env.Map, p, p, TaekwonSc.Run, 100, 10, (int)p.Dir, 0, 0, 0));
            TaekwonSkills.Run(env.Map, p);
        });
        env.Advance(3000);
        Assert.False(p.Sc.Has(TaekwonSc.Run));
        var ting = client.Of<ZcMsgStateChange>().Where(m => m.Index == 134).Select(m => m.State).ToArray();
        Assert.Contains((byte)0, ting);
        Assert.Contains(client.Sent, x => x is ZcMsgStateChange3 { Index: 134 } or ZcMsgStateChange { Index: 134, State: 1 });
    }

    // Live (batch 21): TK_RUN sent the move before ZC_USE_SKILL and a second walk ok after it (status.cpp:13255-13261,
    // run.cpp:24-25); after a Land Mine hit the runner's move went out again at every cell for a second
    // (unit.cpp:240-245, MOVE_REFRESH_TIME).
    [Fact]
    public void TheRunSendsItsWalkOkAroundTheSkillPacketAndRefreshesAfterAHit()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 2, out var client, job: 4046, baseLv: 99);
        p.SkillState.Temporary[TaekwonSkills.TK_RUN] = 10;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, TaekwonSkills.TK_RUN, 10, p.Id)));
        var order = client.Sent.Select(x => x switch
        {
            ZcNotifyPlayermove => "move",
            ZcUseSkill => "use",
            _ => null,
        }).Where(x => x is not null).ToArray();
        Assert.Equal(new[] { "move", "use", "move" }, order);
        client.Clear();
        env.Advance(150);
        var mob = env.AddMob("ORK_WARRIOR", 30, 30);
        env.Run(() => Combat.StatusDamage(env.Map, mob, p, 10, 0));
        client.Clear();
        env.Advance(300); // about 4 cells at speed 67
        Assert.True(client.Of<ZcNotifyPlayermove>().Count() >= 3);
        env.Advance(1000);
        client.Clear();
        env.Advance(300);
        Assert.True(client.Of<ZcNotifyPlayermove>().Count() <= 1); // only a new path segment, if any
    }
}

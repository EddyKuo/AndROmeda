using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// The C3 leftovers of the Gunslinger / Rebellion and Ninja / Kagerou / Oboro skills (C4, 2026-12-12): charms on death and
/// map change, ZC_C_MARKERINFO, Round Trip's wall hit, Fire Rain clearing units, Heat Barrel, Platinum Alter, Anti-Material
/// Blast, and the Kyomu / Kagehumi / Akaitsuki / Gensou / Zenkai / Zanzou rules. The rathena lines are in the headers of
/// Skills/NinjaSkills.cs, RebellionSkills.cs and KagerouOboroSkills.cs.
/// </summary>
public sealed class NinjaGunC4Tests
{
    private const short JobKagerou = 4211, JobOboro = 4212, JobRebellion = 4215, JobArchBishop = 4057;

    [Fact]
    public void CharmsGoOnDeath()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: JobKagerou, baseLv: 100);
        env.Run(() => { for (var i = 0; i < 3; i++) SpiritCharms.Add(env.Map, p, 60000, SpiritCharms.Max, SpiritCharms.TypeFire); });
        client.Clear();
        env.Run(() => Combat.StatusDamage(env.Map, null, p, p.Character.MaxHp * 2L, 0));
        Assert.True(p.IsDead);
        Assert.Equal(0, SpiritCharms.Count(p));
        Assert.Contains(client.Of<ZcSpiritsAttribute>(), z => z.Num == 0); // pc_delspiritcharm tells the area
    }

    [Fact]
    public void CharmsKeepTheirTimeLeftAcrossAMapChangeAndGoOnLogout()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: JobKagerou, baseLv: 100);
        env.Run(() => { for (var i = 0; i < 3; i++) SpiritCharms.Add(env.Map, p, 5000, SpiritCharms.Max, SpiritCharms.TypeWater); });
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        env.Advance(1000); // between the maps: the old map's timers are gone, and the time left is not counted (as SpiritBalls)
        client.Clear();
        env.Run(() => env.Map.Add(p));
        Assert.Equal(3, SpiritCharms.Count(p));
        Assert.Equal(SpiritCharms.TypeWater, SpiritCharms.Type(p));
        Assert.Contains(client.Of<ZcSpiritsAttribute>(), z => z.Num == 3 && z.Type == SpiritCharms.TypeWater); // clif_spawn
        env.Advance(4500); // 5 s left when it left the map, restarted on entering
        Assert.Equal(3, SpiritCharms.Count(p));
        client.Clear();
        env.Advance(1000);
        Assert.Equal(0, SpiritCharms.Count(p));
        Assert.Contains(client.Of<ZcSpiritsAttribute>(), z => z.Num == 0); // the new map's timer told the player

        env.Run(() => SpiritCharms.Add(env.Map, p, 5000, SpiritCharms.Max, SpiritCharms.TypeWind));
        env.Run(() => env.Map.Remove(p, VanishType.Retired));
        SpiritCharms.Free(p); // unit_free
        env.Run(() => env.Map.Add(p));
        Assert.Equal(0, SpiritCharms.Count(p));
    }

    [Fact]
    public void CrimsonMarkerShowsTheTargetOnTheCastersMiniMap()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: JobRebellion, baseLv: 99);
        var mob = env.AddMob("PORING", 13, 11);
        env.Run(() => SkillImpls.Get(RebellionSkills.RL_C_MARKER)!.CastEndNoDamageId(env.Map, p, mob, 3, env.Clock.NowMs, 0));
        Assert.Contains(client.Of<ZcCMarkerinfo>(), m => m.Aid == (uint)mob.Id && m.X == 13 && m.Y == 11);
        client.Clear();
        env.Advance(1000);
        Assert.Contains(client.Of<ZcCMarkerinfo>(), m => m.Aid == (uint)mob.Id && m.X == mob.X);
        client.Clear();
        env.Run(() => StatusChange.End(env.Map, mob, RebellionSc.CMarker));
        Assert.Contains(client.Of<ZcCMarkerinfo>(), m => m.Aid == (uint)mob.Id && m.X == -1 && m.Y == -1);
    }

    [Fact]
    public void RoundTripHitsAgainWhenTheTargetCannotBePushed()
    {
        // the Golem stands on the west edge: Round Trip pushes it west, it does not move
        var env = new SkillEnv();
        var p = env.AddPlayer(1, 10, out _, job: JobRebellion, baseLv: 99, dex: 99);
        var golem = env.AddMob("GOLEM", 0, 10);
        env.Run(() => SkillImpls.Get(RebellionSkills.RL_R_TRIP)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.Contains(SkillTimers.Of(p), t => t.SkillId == RebellionSkills.RL_R_TRIP_PLUSATK && t.TargetId == golem.Id);

        // in the open it is pushed all three cells: no second hit
        var env2 = new SkillEnv();
        var q = env2.AddPlayer(20, 20, out _, job: JobRebellion, baseLv: 99, dex: 99);
        var golem2 = env2.AddMob("GOLEM", 21, 20);
        env2.Run(() => SkillImpls.Get(RebellionSkills.RL_R_TRIP)!.CastEndNoDamageId(env2.Map, q, q, 1, env2.Clock.NowMs, 0));
        Assert.Equal(24, golem2.X);
        Assert.DoesNotContain(SkillTimers.Of(q), t => t.SkillId == RebellionSkills.RL_R_TRIP_PLUSATK);
    }

    [Fact]
    public void FireRainRemovesTheUnitsThatGiveWay()
    {
        var env = new SkillEnv();
        var ninja = env.AddPlayer(5, 5, out _, job: 25, baseLv: 99);
        env.Run(() => SkillUnits.Place(env.Map, ninja, NinjaSkills.NJ_KAENSIN, 1, 20, 20, env.Clock.NowMs));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == NinjaSkills.NJ_KAENSIN);
        env.Run(() => RebellionSkills.RemoveByFireRain(env.Map, 10, 10, 15, 15)); // elsewhere: stays
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == NinjaSkills.NJ_KAENSIN && g.Units.Any(u => u.Alive));
        env.Run(() => RebellionSkills.RemoveByFireRain(env.Map, 19, 19, 21, 21));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == NinjaSkills.NJ_KAENSIN && g.Units.Any(u => u.Alive));
    }

    [Fact]
    public void HeatBarrelRaisesAtkCastAndAspd()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRebellion, baseLv: 99);
        p.SkillState.SpiritBallOld = 4;
        var before = env.Data.Status.Calc(p).Amotion;
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RebellionSc.HeatBarrel, 100, 5, 60000));
        Assert.Equal(64, NinjaGunHooks.AtkRate(p)); // (6 + 2 lv) n
        Assert.Equal(20, NinjaGunHooks.FixcastRate(p.Sc)); // 5 n
        Assert.Equal(50, NinjaGunHooks.FixAspd(p.Sc)); // lv * 10
        Assert.Equal(before - 50, env.Data.Status.Calc(p).Amotion);
    }

    [Fact]
    public void PlatinumAlterBarrierTakesTheDamageUntilItBreaks()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: JobRebellion, baseLv: 99);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RebellionSc.PAlter, 100, 5, 60000));
        var barrier = p.Sc.Get(RebellionSc.PAlter)!.Val3;
        Assert.Equal(Combat.MaxHp(p) * 25 / 100, barrier);
        long dmg = barrier - 10;
        env.Run(() => NinjaGunHooks.Barrier(p, ref dmg));
        Assert.Equal(0, dmg);
        Assert.Contains(client.Of<ZcNotifyEffect2>(), e => e.EffectId == 336); // EF_GUARD
        dmg = 30;
        env.Run(() => NinjaGunHooks.Barrier(p, ref dmg));
        Assert.Equal(20, dmg);
        Assert.False(p.Sc.Has(RebellionSc.PAlter));
    }

    [Fact]
    public void PlatinumAlterNeedsOneOfItsBullets()
    {
        var env = new SkillEnv();
        var sk = env.Data.Skills.Get(RebellionSkills.RL_P_ALTER)!;
        var p = env.AddPlayer(10, 10, out var client, job: JobRebellion, baseLv: 99);
        Assert.False(MechanicSkills.CheckEquipment(p, sk));
        Assert.Contains(client.Of<ZcMsg>(), m => m.MsgId == 2558); // MSI_FAIL_NEED_EQUIPPED_PROPERTY_SAINT_BULLET
        p.Inventory.Add(new InventoryItem { Index = 90, NameId = 13201 /* Silver_Bullet */, Amount = 100, Equip = (uint)EquipPos.Ammo });
        Assert.True(MechanicSkills.CheckEquipment(p, sk));
    }

    // pc_unequipitem: taking the ammo off ends Platinum Alter (pc.cpp:12491-12493)
    [Fact]
    public void TakingTheBulletsOffEndsPlatinumAlter()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRebellion, baseLv: 99);
        var ammo = new InventoryItem { Index = 90, NameId = 13201 /* Silver_Bullet */, Amount = 100, Identify = true, Equip = (uint)EquipPos.Ammo };
        p.Inventory.Add(ammo);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RebellionSc.PAlter, 100, 5, 60000));
        Assert.True(p.Sc.Has(RebellionSc.PAlter));
        env.Run(() => InventoryOps.Unequip(p, env.Data, ammo));
        Assert.False(p.Sc.Has(RebellionSc.PAlter));
    }

    // skill_check_condition_castend RENEWAL: Fire Rain needs one bullet more than it uses worn (skill.cpp:9508-9524)
    [Fact]
    public void FireRainNeedsAnExtraBulletWorn()
    {
        var env = new SkillEnv();
        var sk = env.Data.Skills.Get(RebellionSkills.RL_FIRE_RAIN)!;
        var p = env.AddPlayer(10, 10, out _, job: JobRebellion, baseLv: 99);
        var qty = Ammo.Requirement(env.Map, p, sk, 1).Qty;
        var ammo = new InventoryItem { Index = 90, NameId = 13200 /* Bullet */, Amount = qty, Identify = true, Equip = (uint)EquipPos.Ammo };
        p.Inventory.Add(ammo);
        Assert.False(env.Run(() => Ammo.CheckSkill(env.Map, p, sk, 1)));
        ammo.Amount = qty + 1;
        Assert.True(env.Run(() => Ammo.CheckSkill(env.Map, p, sk, 1)));
    }

    [Fact]
    public void AntiMaterialBlastRaisesNeutralDamageTaken()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRebellion, baseLv: 99);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.Start(env.Map, p, mob, RebellionSc.AntiMBlast, 10000, 5, 0, 0, 0, 10000, ScStart.NoAvoid));
        Assert.Equal(50, NinjaGunHooks.AttrRatio(mob.Sc, 0)); // val1 * 10
        Assert.Equal(0, NinjaGunHooks.AttrRatio(mob.Sc, 3));
        var rnd = new MapBattleRandom(env.Map.Random);
        Assert.Equal(1500, WeaponAttack.AttrFix(env.Data, rnd, 1000, 0, 0, 1, 0, null, mob.Sc, mob)); // neutral on neutral 1: 100 + 50
    }

    [Fact]
    public void KyomuFailsAQuarterOfTheCastsAndStopsReflection()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: JobKagerou, baseLv: 99);
        Assert.False(env.Run(() => NinjaGunHooks.FailsAfterCast(env.Map, p, 1)));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, KagerouOboroSc.Kyomu, 100, 1, 600000));
        Assert.True(NinjaGunHooks.NoReflect(p));
        var fails = Enumerable.Range(0, 400).Count(_ => env.Run(() => NinjaGunHooks.FailsAfterCast(env.Map, p, 1)));
        Assert.InRange(fails, 60, 140);
        Assert.Equal(fails, client.Of<ZcAckTouseskill>().Count());
    }

    [Fact]
    public void KagehumiBlocksHidingAndTeleport()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobKagerou, baseLv: 99);
        var teleport = env.Data.Skills.Get(SkillIds.AL_TELEPORT)!;
        Assert.False(NinjaGunHooks.BlocksSkill(p, teleport));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, KagerouOboroSc.Kagehumi, 100, 1, 60000));
        Assert.True(NinjaGunHooks.BlocksSkill(p, teleport));
        Assert.False(NinjaGunHooks.BlocksSkill(p, env.Data.Skills.Get(SkillIds.MG_FIREBOLT)!));
    }

    [Fact]
    public void AkaitsukiTurnsHealIntoDamage()
    {
        var env = new SkillEnv();
        var priest = env.AddPlayer(10, 10, out _, job: JobArchBishop, baseLv: 99, intStat: 99);
        var t = env.AddPlayer(11, 10, out _, job: JobOboro, baseLv: 99);
        env.Run(() => StatusChange.ScStart1(env.Map, t, t, KagerouOboroSc.Akaitsuki, 100, 1, 60000));
        var hp = t.Character.Hp;
        env.Run(() => SkillImpls.Get(SkillIds.AL_HEAL)!.CastEndNoDamageId(env.Map, priest, t, 10, env.Clock.NowMs, 0));
        Assert.True(t.Character.Hp < hp);
        Assert.Equal(-7, NinjaGunHooks.HealOrDamage(t, 7));
        Assert.Equal(7, NinjaGunHooks.HealOrDamage(priest, 7));
    }

    [Fact]
    public void GensouSendsHalfOfAMagicHitToAnEnemyAround()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobOboro, baseLv: 99);
        var mob = env.AddMob("GOLEM", 11, 11);
        var caster = env.AddMob("GOLEM", 20, 20);
        Assert.Equal(40, env.Run(() => NinjaGunHooks.MagicHitTaken(env.Map, caster, p, 40, 1, env.Clock.NowMs))); // no Gensou
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, KagerouOboroSc.Gensou, 100, 1, 60000));
        var hp = mob.Hp;
        Assert.Equal(20, env.Run(() => NinjaGunHooks.MagicHitTaken(env.Map, caster, p, 40, 1, env.Clock.NowMs)));
        Assert.Equal(hp - 20, mob.Hp);
    }

    [Fact]
    public void ZenkaiGivesAtkWithAWeaponOfItsElement()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobKagerou, baseLv: 99);
        env.Run(() => StatusChange.ScStart2(env.Map, p, p, KagerouOboroSc.Zenkai, 100, 3, SpiritCharms.TypeFire, 60000));
        Assert.Equal(200, NinjaGunHooks.EquipAtkAdd(p, 3)); // ELE_FIRE == CHARM_TYPE_FIRE
        Assert.Equal(0, NinjaGunHooks.EquipAtkAdd(p, 1));
    }

    [Fact]
    public void ZanzouIsAnEnemyToAllButItsMaster()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobKagerou, baseLv: 99);
        var mob = env.AddMob("PORING", 14, 10);
        var clone = env.Run(() => KagerouOboroSkills.ShadowClone(env.Map, p, KagerouOboroSkills.KO_ZANZOU, 1))!;
        Assert.True(env.Run(() => MobSummons.EnemyRule(mob, clone)));
        Assert.False(env.Run(() => MobSummons.EnemyRule(p, clone)));
    }
}

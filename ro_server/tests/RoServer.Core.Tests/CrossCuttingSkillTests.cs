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
/// Shared skill rules at rathena commit 1c33058: RemoveOnChangeMap and skill_usave (Status/StatusMapChange.cs,
/// Skills/SkillUsave.cs), a fire unit on a Wall of Thorn (Skills/WallOfThornFire.cs), canequip_tick of Desperado /
/// Fire Dance / Arrow Vulcan, spirit counters for late viewers (Skills/SpiritCounters.cs), NoConsumeItem and Elemental
/// Veil, the monster revive (Battle/DeathRevive.cs), Kyomu and the Spirit of Wizard (Battle/MagicReflect.cs).
/// </summary>
public sealed class CrossCuttingSkillTests
{
    private const short JobGenetic = 4071, JobClown = 4012, JobGunslinger = 24;

    private static Player Learned(SkillEnv env, int x, int y, short job, out FakeClient client, params string[] prefixes)
    {
        var p = env.AddPlayer(x, y, out client, job: job, baseLv: 99, intStat: 99, dex: 99);
        p.Character.JobLevel = 50;
        foreach (var s in env.Data.Skills.All.Where(s => prefixes.Any(s.Name.StartsWith)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    private static void Equip(SkillEnv env, Player p, int index, string aegis, EquipPos pos, int amount = 1)
    {
        var item = env.Data.Items.Get(aegis)!;
        p.Inventory.Add(new InventoryItem { Index = index, NameId = item.Id, Amount = amount, Identify = true, Equip = (uint)pos });
        env.Run(() => StatusNotify.Recalc(p, env.Data));
    }

    // ---- 1. RemoveOnChangeMap and skill_usave ----

    [Fact]
    public void LeavingTheMapEndsTheRemoveOnChangeMapStatusesOnly()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var mob = env.AddMob("PORING", 14, 14);
        env.Run(() =>
        {
            StatusChange.ScStart1(env.Map, p, p, Sc.Hiding, 100, 1, 30_000); // RemoveOnChangeMap
            StatusChange.ScStart1(env.Map, p, p, Sc.Blessing, 100, 10, 30_000); // no flag
            StatusChange.ScStart1(env.Map, mob, mob, Sc.Cloaking, 100, 10, 30_000);
        });
        Assert.True(p.Sc.Has(Sc.Hiding));
        Assert.True(mob.Sc.Has(Sc.Cloaking));
        env.Run(() => { env.Map.Remove(p, VanishType.Teleport); env.Map.Remove(mob, VanishType.Teleport); });
        Assert.False(p.Sc.Has(Sc.Hiding)); // unit.cpp:3613
        Assert.True(p.Sc.Has(Sc.Blessing));
        Assert.False(mob.Sc.Has(Sc.Cloaking)); // non-players lose SC_CLOAKING (unit.cpp:3616-3619)
    }

    [Fact]
    public void AnEnsembleIsTakenDownByAWarpAndNotSaved()
    {
        var env = new SkillEnv();
        var p = Learned(env, 30, 30, JobClown, out _, "CG_", "BA_");
        env.Run(() => SkillImpls.Get(ClownSkills.CG_MOONLIT)!.CastEndPos2(env.Map, p, p.X, p.Y, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(ClownSc.Dancing));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == ClownSkills.CG_MOONLIT);
        env.Run(() => { SkillUsave.BeforeWarp(p, sameMap: true); env.Map.Remove(p, VanishType.Teleport); });
        Assert.False(p.Sc.Has(ClownSc.Dancing)); // SC_DANCING is RemoveOnChangeMap and takes the group with it
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == ClownSkills.CG_MOONLIT);
        env.Run(() => { env.Map.Add(p); SkillUsave.LoadEnd(env.Map, p); });
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == ClownSkills.CG_MOONLIT); // not in skill_usave's list
        Assert.True(SkillUsave.Saves(SkillIds.BA_POEMBRAGI)); // kept as rathena lists it, though no Renewal song has a unit
        Assert.Equal(0, env.Data.Skills.Get(SkillIds.BA_POEMBRAGI)!.UnitId);
    }

    // ---- 2. a fire unit on a Wall of Thorn ----

    [Fact]
    public void DemonicFireOnAWallOfThornBurnsItIntoAFireWall()
    {
        var env = new SkillEnv();
        var p = Learned(env, 10, 10, JobGenetic, out _, "AM_", "GN_");
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_WALLOFTHORN)!.CastEndPos2(env.Map, p, 20, 20, 5, env.Clock.NowMs, 0));
        var wall = SkillUnits.Groups(env.Map).Single(g => g.SkillId == GeneticSkills.GN_WALLOFTHORN);
        env.Run(() => SkillImpls.Get(GeneticSkills.GN_DEMONIC_FIRE)!.CastEndPos2(env.Map, p, 18, 20, 5, env.Clock.NowMs, 0));
        var fire = SkillUnits.Groups(env.Map).Single(g => g.SkillId == GeneticSkills.GN_DEMONIC_FIRE);
        env.Advance(150);
        Assert.Equal(SkillUnits.UntUsedTraps, wall.UnitId); // skill.cpp:6781-6782
        Assert.Equal(SkillUnits.UntUsedTraps, fire.UnitId);
        var burned = SkillUnits.Groups(env.Map).Single(g => g.SkillId == GeneticSkills.GN_WALLOFTHORN && g != wall);
        Assert.Equal(SkillUnits.UntFireWall, burned.UnitId); // the wall's Fire Wall (flag 1) on the wall's spot
        env.Advance(200);
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g == wall || g == fire); // limit 0: both go
    }

    [Fact]
    public void OnlyDemonicFireHasAFireUnitThatSearchesSkillUnits()
    {
        var env = new SkillEnv();
        var fireRain = env.Data.Skills.Get(RebellionSkills.RL_FIRE_RAIN)!;
        Assert.Contains("Skill", fireRain.UnitFlag);
        Assert.NotEqual(3, fireRain.GetElement(1)); // ELE_WEAPON: Fire Rain never burns the wall
        var demonic = env.Data.Skills.Get(GeneticSkills.GN_DEMONIC_FIRE)!;
        Assert.Contains("Skill", demonic.UnitFlag);
        Assert.Equal(3, demonic.GetElement(1));
    }

    // ---- 3. canequip_tick ----

    [Fact]
    public void ArrowVulcanLocksEquipmentWhileCastingUntilCancelled()
    {
        var env = new SkillEnv();
        var p = Learned(env, 10, 10, JobClown, out _, "CG_", "BA_");
        Equip(env, p, 50, "Violin", EquipPos.HandR);
        Equip(env, p, 51, "Arrow", EquipPos.Ammo, 100);
        var mob = env.AddMob("PORING", 13, 10);
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, mob.Id, ClownSkills.CG_ARROWVULCAN, 10, casttime: 2000)));
        Assert.True(MinstrelSkills.EquipLocked(p)); // unit.cpp:2522-2527: tick + casttime
        env.Run(() => UnitSkill.CastCancel(env.Map, p));
        Assert.False(MinstrelSkills.EquipLocked(p)); // unit.cpp:3451-3456: back to now
    }

    [Fact]
    public void DesperadoLocksEquipmentForItsDuration()
    {
        var env = new SkillEnv();
        var p = Learned(env, 10, 10, JobGunslinger, out _, "GS_");
        Equip(env, p, 50, "Six_Shooter", EquipPos.HandR);
        Equip(env, p, 51, "Bullet", EquipPos.Ammo, 100);
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, p.Id, GunslingerSkills.GS_DESPERADO, 5, casttime: 0)));
        env.Advance(50);
        Assert.True(MinstrelSkills.EquipLocked(p)); // skill.cpp:5113-5116: tick + skill_get_time
        env.Advance(UnitSkill.Time(env.Map, GunslingerSkills.GS_DESPERADO, 5) + 100);
        Assert.False(MinstrelSkills.EquipLocked(p));
    }

    /// <summary>
    /// desperado.cpp:20-21 sets flag |= 1, so skill_castend_pos2 takes no bullet (skill.cpp:5455-5458); the group was placed
    /// with arrow_atk set, so skill_delunitgroup takes its 10 bullets when the unit goes (skill.cpp:6171-6172, 12062-12063).
    /// </summary>
    [Fact]
    public void DesperadoTakesItsBulletWhenTheUnitGoes()
    {
        var env = new SkillEnv();
        var p = Learned(env, 10, 10, JobGunslinger, out _, "GS_");
        Equip(env, p, 50, "Six_Shooter", EquipPos.HandR);
        Equip(env, p, 51, "Bullet", EquipPos.Ammo, 100);
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, p.Id, GunslingerSkills.GS_DESPERADO, 5, casttime: 0)));
        env.Advance(50);
        var g = Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == GunslingerSkills.GS_DESPERADO);
        Assert.True(g.AmmoConsume);
        Assert.Equal(100, p.Inventory.Single(i => i.Index == 51).Amount); // nothing taken at the cast
        env.Advance(UnitSkill.Time(env.Map, GunslingerSkills.GS_DESPERADO, 5) + 200);
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), x => x.SkillId == GunslingerSkills.GS_DESPERADO);
        Assert.Equal(90, p.Inventory.Single(i => i.Index == 51).Amount); // AmmoAmount 10, taken when the group went
    }

    // ---- 4. spirit counters for late viewers ----

    [Fact]
    public void APlayerWalkingIntoSightSeesTheAbyssBallsAndShields()
    {
        var env = new SkillEnv();
        var holder = env.AddPlayer(5, 10, out _);
        holder.SkillState.AbyssBall = 3;
        env.Run(() => StatusChange.Start(env.Map, holder, holder, RuneKnightSc.MillenniumShield, 10000, 1, 2, 0, 0, 60_000));
        var viewer = env.AddPlayer(30, 10, out var vc);
        vc.Clear();
        env.Run(() => env.Map.MoveBlock(viewer, 15, 10)); // into AREA_SIZE (14) of the holder
        Assert.Contains(vc.Of<ZcSpirits>(), s => s.Aid == (uint)holder.Id && s.Num == 3); // clif_abyssball (clif.cpp:5007)
        var shields = holder.Sc.Get(RuneKnightSc.MillenniumShield)!.Val2;
        Assert.True(shields > 0);
        Assert.Contains(vc.Of<ZcMillenniumshield>(), s => s.Aid == (uint)holder.Id && s.Num == shields); // clif_millenniumshield_single
    }

    [Fact]
    public void APlayerEnteringTheMapSeesTheAbyssAndSoulBalls()
    {
        var env = new SkillEnv();
        var holder = env.AddPlayer(10, 10, out _);
        holder.SkillState.AbyssBall = 4;
        env.Run(() => SoulBalls.Add(env.Map, holder, 2));
        var viewer = env.AddPlayer(12, 10, out var vc);
        Assert.Contains(vc.Of<ZcSpirits>(), s => s.Aid == (uint)holder.Id && s.Num == 4);
        Assert.Contains(vc.Of<ZcSoulenergy>(), s => s.Aid == (uint)holder.Id && s.Num == 2);
    }

    // ---- 5. Handicap states and Elemental Veil ----

    [Fact]
    public void HandicapFrostbiteBlocksItemUseAndEndsOnDamage()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var potion = env.Data.Items.Get("Red_Potion")!;
        Assert.True(ItemUse.IsUsable(env.Map, p, potion));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ElementalMasterSc.HandicapstateFrostbite, 10000, 1, 30_000));
        Assert.True(p.Sc.Has(ElementalMasterSc.HandicapstateFrostbite));
        Assert.False(ItemUse.IsUsable(env.Map, p, potion)); // NoConsumeItem: sc.cant.consume (pc.cpp:6431)
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => Combat.StatusDamage(env.Map, mob, p, 1, 0));
        Assert.False(p.Sc.Has(ElementalMasterSc.HandicapstateFrostbite)); // RemoveOnDamaged
        Assert.True(ItemUse.IsUsable(env.Map, p, potion));
    }

    [Fact]
    public void ElementalVeilHidesFromPlayersAndPlainMonsters()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var mob = env.AddMob("PORING", 12, 10);
        var boss = env.AddMob("BAPHOMET", 14, 10);
        // a stand-in for the veiled spirit: the visibility rule looks at the target's type and its SC_ELEMENTAL_VEIL
        env.Run(() => StatusChange.Start(env.Map, p, mob, ElementalMasterSc.ElementalVeil, 10000, 1, 0, 0, 0, 30_000, ScStart.NoAvoid));
        Assert.False(ElementalVeilHide.Hides(p, mob, skillTargeted: false)); // only BL_ELEM targets are hidden
        Assert.False(ElementalVeilHide.Hides(boss, p, skillTargeted: true)); // no veil
    }

    // ---- 6. monster revive, Kyomu, Spirit of Wizard ----

    [Fact]
    public void AMonsterWithKaizelComesBackOnce()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, DeathRevive.ScKaizel, 10000, 5, 600_000));
        env.Run(() => Combat.StatusDamage(env.Map, p, mob, mob.Hp + 10, 0));
        Assert.False(mob.IsDead);
        Assert.Equal(env.Map, mob.Map);
        Assert.Equal(mob.MaxHp * 50 / 100, mob.Hp); // val2 = 10 * lv %
        Assert.False(mob.Sc.Has(Sc.Kyrie)); // sc_start(SC_KYRIE) is refused on monsters (status.cpp:10332-10336)
        Assert.True(DeathRevive.Reborn(mob));
        Assert.Equal(mob.MaxHp - mob.Hp, DeathRevive.SelfDamage(mob)); // mob_revive's MDLF_SELF entry
        Assert.Contains(client.Of<ZcResurrection>(), r => r.Gid == (uint)mob.Id);
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == SkillIds.ALL_RESURRECTION && u.TargetAid == (uint)mob.Id);
        env.Run(() => Combat.StatusDamage(env.Map, p, mob, mob.Hp + 10, 0));
        Assert.True(mob.IsDead); // the second death is final
        Assert.False(DeathRevive.Reborn(mob));
    }

    [Fact]
    public void RebirthWorksOnceAndNotForPlayers()
    {
        var env = new SkillEnv();
        Assert.Equal(DeathRevive.ScRebirth, env.Data.StatusChanges.IdOf("REBIRTH"));
        var p = env.AddPlayer(10, 10, out _);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, DeathRevive.ScRebirth, 10000, 2, 600_000));
        Assert.Equal(40, mob.Sc.Get(DeathRevive.ScRebirth)!.Val2); // val2 = 20 * val1 (status.cpp:11818-11820)
        env.Run(() => Combat.StatusDamage(env.Map, p, mob, mob.Hp + 10, 0));
        Assert.False(mob.IsDead);
        Assert.Equal(mob.MaxHp * 40 / 100, mob.Hp);
        Assert.False(mob.Sc.Has(Sc.Kyrie));
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, DeathRevive.ScRebirth, 10000, 2, 600_000));
        env.Run(() => Combat.StatusDamage(env.Map, p, mob, mob.Hp + 10, 0));
        Assert.True(mob.IsDead); // md->state.rebirth: only once
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, DeathRevive.ScRebirth, 10000, 2, 600_000));
        Assert.Null(env.Run(() => DeathRevive.Pending(env.Map, p)));
    }

    [Fact]
    public void KyomuTurnsOffMagicMirrorButNotKaite()
    {
        var env = new SkillEnv();
        var caster = env.AddPlayer(10, 10, out _);
        var bl = env.AddPlayer(12, 10, out _);
        env.Run(() => StatusChange.ScStart1(env.Map, bl, bl, MagicReflect.ScMagicMirror, 10000, 5, 60_000)); // 100%
        Assert.Equal(3, env.Run(() => MagicReflect.Check(env.Map, caster, bl, targeted: true)));
        env.Run(() => StatusChange.ScStart1(env.Map, bl, bl, KagerouOboroSc.Kyomu, 10000, 1, 60_000));
        Assert.Equal(0, env.Run(() => MagicReflect.Check(env.Map, caster, bl, targeted: true)));
        env.Run(() => StatusChange.ScStart1(env.Map, bl, bl, MagicReflect.ScKaite, 10000, 5, 60_000));
        Assert.Equal(2, env.Run(() => MagicReflect.Check(env.Map, caster, bl, targeted: true)));
    }

    [Fact]
    public void TheSpiritOfWizardEatsAFragmentToStopKaite()
    {
        var env = new SkillEnv();
        var caster = env.AddPlayer(10, 10, out _, job: 9); // a Wizard: SC_SPIRIT with SL_WIZARD fits (status.cpp:10567-10645)
        var reflector = env.AddPlayer(12, 10, out _);
        env.Run(() => StatusChange.Start(env.Map, caster, caster, TaekwonSc.Spirit, 10000, 5, SoulLinkerSkills.SL_WIZARD, 0, 0, 60_000, ScStart.NoAvoid));
        Assert.Equal(SoulLinkerSkills.SL_WIZARD, caster.Sc.Get(TaekwonSc.Spirit)?.Val2);
        Assert.False(env.Run(() => MagicReflect.SpiritBlocksKaite(env.Map, caster, reflector, SkillIds.MG_FIREBOLT, 2))); // no fragment
        var fragment = env.Data.Items.Get(7321)!;
        caster.Inventory.Add(new InventoryItem { Index = 60, NameId = fragment.Id, Amount = 2, Identify = true });
        Assert.False(env.Run(() => MagicReflect.SpiritBlocksKaite(env.Map, caster, reflector, SkillIds.MG_FIREBOLT, 3))); // only Kaite
        Assert.True(env.Run(() => MagicReflect.SpiritBlocksKaite(env.Map, caster, reflector, SkillIds.MG_FIREBOLT, 2)));
        Assert.Equal(1, caster.Inventory.Single(i => i.NameId == fragment.Id).Amount);
        Assert.Equal(SkillIds.MG_FIREBOLT, caster.Sc.Get(TaekwonSc.Spirit)!.Val3);
        Assert.Equal(reflector.Id, caster.Sc.Get(TaekwonSc.Spirit)!.Val4);
    }

    [Fact]
    public void EnergyCoatCutsAMonstersDamageByItsFullSp()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, ElementalMasterSc.EnergyCoat, 10000, 1, 60_000));
        Assert.Equal(700, ClassicGapSkills.EnergyCoat(mob, 1000, 0x01, 0)); // full SP: per 4, 6% * 5 = 30%
    }

    [Fact]
    public void MagicAtkEleRaisesMagicDamageOfThatElement()
    {
        var b = new BonusState();
        Assert.Equal(1000, MagicAttack.MagicAtkEleFix(b, 3, 1000));
        b.MagicAtkEle[3] += 10; // bMagicAtkEle,Ele_Fire,10
        b.MagicAtkEle[BonusDims.EleAll] += 5;
        Assert.Equal(1150, MagicAttack.MagicAtkEleFix(b, 3, 1000)); // APPLY_CARDFIX_RE (battle.cpp:816, 843)
        Assert.Equal(1050, MagicAttack.MagicAtkEleFix(b, 1, 1000)); // water: ELE_ALL only
        b.MagicAtkEle[1] -= 200;
        Assert.Equal(0, MagicAttack.MagicAtkEleFix(b, 1, 1000)); // max(0, 100 + fix)
    }

    [Fact] // is_infinite_defense (battle.cpp:2890-2915, 5869, 6656); the green plant has all four MD_IGNORE modes
    public void APlantTakesOneAHitFromMagicAndTrapsToo()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 9, intStat: 99, dex: 99);
        var plant = env.AddMob("GREEN_PLANT", 12, 10);
        var rnd = new FuncBattleRandom(_ => 0);
        Assert.Equal(5, MagicAttack.Calc(Combat.Side(p), Combat.Side(plant), env.Data, rnd, SkillIds.MG_FIREBOLT, 5, 0).Damage1); // DAMAGE_DIV_FIX
        Assert.Equal(1, MagicAttack.Calc(Combat.Side(p), Combat.Side(plant), env.Data, rnd, SkillIds.WZ_STORMGUST, 10, 0).Damage1);
        Assert.Equal(1, MiscAttack.Calc(Combat.Side(p), Combat.Side(plant), env.Data, rnd, SkillIds.HT_LANDMINE, 5, 0).Damage1);
    }

    [Fact]
    public void ASpellIsNotRefusedOnAPlant()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 9, intStat: 99, dex: 99);
        var plant = env.AddMob("GREEN_PLANT", 12, 10);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, plant, SkillIds.MG_FIREBOLT, 1, env.Clock.NowMs, 0));
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.MG_FIREBOLT && n.Damage == 1);
        Assert.Empty(client.Of<ZcAckTouseskill>());
    }

    [Fact]
    public void HeavenAndEarthAddsToAFireBolt()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 9, intStat: 99, dex: 99);
        var mob = env.AddMob("PORING", 12, 10);
        var rnd = new FuncBattleRandom(_ => 0);
        var before = MagicAttack.Calc(Combat.Side(p), Combat.Side(mob), env.Data, rnd, SkillIds.MG_FIREBOLT, 1, 0).Damage1;
        StatusCalcPort.BonusOf(p).MagicAtkEle[3] += 100;
        var after = MagicAttack.Calc(Combat.Side(p), Combat.Side(mob), env.Data, rnd, SkillIds.MG_FIREBOLT, 1, 0).Damage1;
        Assert.True(after > before, $"{before} -> {after}");
    }

    // ---- skill_unitsetting's flag: castendPos2's flag |= 1 only keeps the ammo; bit 1 there picks the AlternateId ----

    [Fact]
    public void EveryGroundSkillImplPlacesItsUnit()
    {
        var data = SkillData_.Data();
        var failed = new List<string>();
        foreach (var sk in data.Skills.All.Where(s => s.UnitId != 0))
        {
            if (SkillImpls.Get(sk.Id) is not { } impl
                || impl.GetType().GetMethod(nameof(SkillImpl.CastEndPos2))!.DeclaringType == typeof(SkillImpl)) continue;
            if (GroundUnitExceptions.ContainsKey(sk.Name)) continue;
            var env = new SkillEnv();
            var p = env.AddPlayer(15, 20, out _, baseLv: 99, intStat: 99, dex: 99);
            p.Character.MaxSp = p.Character.Sp = 5000;
            p.Skills[sk.Id] = sk.MaxLevel;
            try
            {
                env.Run(() => impl.CastEndPos2(env.Map, p, 20, 20, sk.MaxLevel, env.Clock.NowMs, 0));
            }
            catch (Exception e) { failed.Add($"{sk.Name}: {e.GetType().Name}"); continue; }
            var placed = SkillUnits.Groups(env.Map).Count > 0;
            for (var t = 0; t < 30 && !placed; t++) // timer skills (Earth Strain, Magma Eruption...) place later
            {
                env.Advance(100);
                placed = SkillUnits.Groups(env.Map).Count > 0;
            }
            if (!placed) failed.Add(sk.Name);
        }
        Assert.True(failed.Count == 0, string.Join(", ", failed));
    }

    /// <summary>Ground skills whose castendPos2 legitimately places nothing in this bare setup.</summary>
    private static readonly Dictionary<string, string> GroundUnitExceptions = new()
    {
        ["AL_WARP"] = "the unit comes after the warp menu reply (skill.cpp:5571)",
        ["GC_POISONSMOKE"] = "needs SC_POISONINGWEAPON (poisonsmoke.cpp:17-22)",
        ["SO_FIREWALK"] = "starts SC_PROPERTYWALK; the units come while walking (map.cpp:611)",
        ["SO_ELECTRICWALK"] = "starts SC_PROPERTYWALK; the units come while walking (map.cpp:611)",
        ["NPC_FIREWALK"] = "starts SC_PROPERTYWALK; the units come while walking (npcfirewalk.cpp:15-21, map.cpp:611)",
        ["NPC_ELECTRICWALK"] = "starts SC_PROPERTYWALK; the units come while walking (npcelectricwalk.cpp:15-21, map.cpp:611)",
        ["KO_BAKURETSU"] = "SkillKunaiExplosion has no castendPos2 placement",
        ["KO_HUUMARANKA"] = "SkillSwirlingPetal has no castendPos2 placement",
        ["KO_MUCHANAGE"] = "SkillRapidThrow only hits the area (rapidthrow.cpp:14-23)",
        ["SKE_STAR_CANNON"] = "needs the caster's SKE_TWINKLING_GALAXY group (starcannon.cpp:30-37)",
        ["SS_KUNAIKUSSETSU"] = "detonates the kunai units around it (kunairefraction.cpp:26-29)",
    };
}

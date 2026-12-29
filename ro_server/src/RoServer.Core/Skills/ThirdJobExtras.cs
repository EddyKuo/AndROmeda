// Third-job cases of the shared skill switches that are not status hooks (those are in ThirdJobHooks.cs): skill unit
// layouts and skill_unit_onplace_timer cases, positional skill_timerskill entries, status_check_skilluse blocks and
// skill_get_range2 / skill_vfcastfix bonuses. Ported from rathena src/map/skill.cpp and status.cpp (commit 1c33058),
// GPL-3.0; each job file names its lines. SkillUnits.cs, SkillTimers.cs, UnitSkill.cs and SkillTree.cs call these.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class ThirdJobExtras
{
    /// <summary>skill_get_unit_layout for the direction layouts of third-job skills; null = not one of them.</summary>
    public static List<(int Dx, int Dy)>? Layout(Data.SkillData sk, int dir) =>
        sk.Id == WarlockSkills.WL_EARTHSTRAIN ? WarlockSkills.EarthStrainLayout(dir)
        : sk.Id == RebellionSkills.RL_FIRE_RAIN ? FireRainLayout(dir)
        : null;

    /// <summary>
    /// firerain_unit_pos (skill.cpp:14391-14416, picked at 1187-1188): three cells across the wave, along y for
    /// directions 2 and 6, along x otherwise.
    /// </summary>
    public static List<(int Dx, int Dy)> FireRainLayout(int dir) =>
        dir is 2 or 6 ? [(0, -1), (0, 0), (0, 1)] : [(-1, 0), (0, 0), (1, 0)];

    /// <summary>skill_unit_onplace_timer for third-job unit ids; hit() is the unit's tickset check. True when handled.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit) =>
        WarlockSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit)
        || ShadowChaserSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit) // Man Hole, Dimension Door, Chaos Panic, Bloody Lust
        || GuillotineCrossSkills.UnitOnPlace(map, g, ss, bl, hit) // Poison Smoke
        || WindhawkSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit) // Windhawk traps (skill.cpp:6812-6822)
        || ArchMageSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit) // Arch Mage units (skill.cpp:6802-6806, 7556-7558)
        || ImperialGuardSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit) // UNT_CROSS_RAIN (skill.cpp:6807)
        || AbyssChaserSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit) // UNT_ABYSS_SQUARE (skill.cpp:7560-7569)
        || ElementalMasterSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit) // UNT_LIGHTNING_LAND / VENOM_SWAMP / CONFLAGRATION (skill.cpp:6809-6811)
        || CardinalSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit) // UNT_PNEUMATICUS_PROCELLA (skill.cpp:6808)
        || ThirdJobHooks2.UnitOnPlace(map, g, u, ss, bl, tick, hit) // Biolo and Hyper Novice units
        || ExpandedJobHooks.UnitOnPlace(map, g, u, ss, bl, tick, hit) // the expanded jobs' units
        || HighWizardSkills.UnitOnPlace(map, g, ss, bl, tick, hit) // UNT_GRAVITATION (skill.cpp:6826-6829, RENEWAL)
        || NinjaGunHooks.UnitOnPlace(map, g, u, ss, bl, tick, hit) // Gunslinger / Ninja line units
        || SoulAsceticSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit) // UNT_TOTEM_OF_TUTELARY (skill.cpp:7571-7590)
        || SkyEmperorSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit) // UNT_STAR_BURST (skill.cpp:6816-6822)
        || TaekwonHooks.UnitOnPlace(map, g, u, ss, bl, tick); // SG warm, SJ creating star, Doram fields

    /// <summary>skill_unit_onplace (skill.cpp:6380-6383): no unit works on someone standing on a Maelstrom.</summary>
    public static bool UnitIneffective(MapInstance map, Unit bl) => ShadowChaserSkills.OnMaelstrom(map, bl);

    /// <summary>skill_unitsetting / skill_initunit: true = do not make a unit on this cell (Maelstrom, skill.cpp:6302-6303, 11706-11707).</summary>
    public static bool SkipCell(MapInstance map, Unit src, Data.SkillData sk, int lv, int x, int y) =>
        ShadowChaserSkills.AbsorbCell(map, src, sk, lv, x, y);

    /// <summary>skill_unitsetting's switch for these jobs before the group is made (Chaos Panic, Poison Smoke).</summary>
    public static bool BeforePlace(MapInstance map, Unit src, int skillId, int lv, ref int val1, ref int val2, ref int val3)
    {
        ShadowChaserSkills.BeforePlace(map, src, skillId);
        return GuillotineCrossSkills.BeforePlace(map, src, skillId, ref val1, ref val2, ref val3);
    }

    /// <summary>skill_unitsetting's limit and unit range for the fourth-job units; null = the database range.</summary>
    public static int? PlaceLimit(Unit src, int skillId, ref long limit, ref int flag) =>
        ArchMageSkills.PlaceLimit(src, skillId, ref limit, ref flag); // AG_VIOLENT_QUAKE(_ATK), AG_ALL_BLOOM(_ATK, _ATK2)

    /// <summary>After skill_unitsetting made the group (Maelstrom's cells).</summary>
    public static void AfterPlace(MapInstance map, SkillUnitGroup g) => ShadowChaserSkills.AfterPlace(map, g);

    /// <summary>skill_delunitgroup's cases for these jobs.</summary>
    public static void OnDelGroup(MapInstance map, SkillUnitGroup g)
    {
        ShadowChaserSkills.OnDelGroup(map, g);
        TaekwonHooks.OnDelGroup(map, g); // SG_*_WARM (skill.cpp:12018-12027)
    }

    /// <summary>skill_unit_timer_sub: a group that expires (Feint Bomb goes off).</summary>
    public static void OnExpire(MapInstance map, SkillUnitGroup g, long tick) => ShadowChaserSkills.OnExpire(map, g, tick);

    /// <summary>status_calc_matk: SC__AUTOSHADOWSPELL (status.cpp:7468-7469).</summary>
    public static int Matk(Status.StatusChanges sc) => sc.Empty ? 0 : ShadowChaserSkills.Matk(sc) + ArchMageSkills.Matk(sc); // + SC_CLIMAX_DES_HU (7476-7477)

    /// <summary>status_calc_pc's status bonuses on the map_session_data fields (status.cpp:4871-4878).</summary>
    public static void PcBonus(Status.StatusChanges sc, Data.BonusState b)
    {
        if (sc.Empty) return;
        ArchMageSkills.PcBonus(sc, b); // SC_CLIMAX_DES_HU, SC_CLIMAX_CRYIMP (status.cpp:4890-4895)
        ImperialGuardSkills.PcBonus(sc, b); // SC_HOLY_S (status.cpp:4898-4902)
        MeisterSkills.PcBonus(sc, b); // SC_RUSH_QUAKE2 (status.cpp:4882-4885)
        // The Sage's endows raise the magic of their element by the level (RENEWAL, status.cpp:4828-4835)
        foreach (var (type, ele) in new[] { (SageSc.FireWeapon, 3), (SageSc.WindWeapon, 4), (SageSc.WaterWeapon, 1), (SageSc.EarthWeapon, 2) })
            if (sc.Get(type) is { } endow) b.MagicAtkEle[ele] += endow.Val1;
        if (sc.Get(BardSc.Fortune) is { } fortune) b.CritAtkRate += 2 * fortune.Val1; // RENEWAL (status.cpp:4863-4866)
        if (sc.Get(ArchBishopSc.LaudaRamus) is { } ramus) b.CritAtkRate += 5 * ramus.Val1; // status.cpp:4861-4862
        if (sc.Get(GuillotineCrossSkills.ScPyrexia) is { Val3: 0 } pyrexia) b.CritAtkRate += pyrexia.Val2;
        if (sc.Get(RuneKnightSc.LuxAnima) is { } lux)
        {
            for (var size = 0; size < 3; size++) b.RightWeapon.AddSize[size] += lux.Val3; // pc_bonus2(SP_ADDSIZE, SZ_ALL)
            b.CritAtkRate += lux.Val3;
            b.ShortAttackAtkRate += lux.Val3;
            b.LongAttackAtkRate += lux.Val3;
        }
    }

    /// <summary>battle_calc_damage's status effects on a weapon hit (battle.cpp:1956-1957, 1988-1996): Deadly Infect,
    /// Poisoning Weapon. Returns the damage.</summary>
    public static long WeaponDamage(Unit? src, Unit? target, long damage, int flag, Battle.IBattleRandom rnd)
    {
        if (src is null || target is null) return damage;
        damage = GuillotineCrossSkills.PoisoningWeaponHit(src, target, damage, flag, rnd);
        ShadowChaserSkills.DeadlyInfect(src, target, damage, flag, rnd);
        return damage;
    }

    /// <summary>skill_check_shadowform: true when SC__SHADOWFORM took the hit (battle.cpp:7431, skill.cpp:3158).</summary>
    public static bool ShadowForm(MapInstance map, Unit target, long damage, int div) =>
        !target.Sc.Has(Devotion.Sc) && ShadowChaserSkills.CheckShadowForm(map, target, damage, div);

    /// <summary>battle_weapon_attack after the hit: SC__AUTOSHADOWSPELL (battle.cpp:7528-7588), SC_WINDSIGN's AP (7765-7766).</summary>
    public static void AfterWeaponHit(MapInstance map, Unit src, Unit target, int flag, long tick)
    {
        ShadowChaserSkills.AutoShadowSpellOnAttack(map, src, target, flag, tick);
        DragonKnightSkills.ServantAutoAttack(map, src, target, tick); // SC_SERVANTWEAPON (battle.cpp:7593-7601)
        CardinalSkills.DupleLightPetitio(map, src, target, tick); // SC_DUPLELIGHT (battle.cpp:7604-7613)
        WindhawkSkills.WindSignAp(map, src, target, flag);
    }

    /// <summary>pc_skillatk_bonus (pc.cpp:9571-9587): the first bSkillAtk entry for the skill (skill_dummy2skill_id first, 9577).</summary>
    public static int SkillAtkBonus(Player sd, int skillId)
    {
        skillId = Parent(sd, skillId);
        return sd.Status.Bonus.SkillAtk.FirstOrDefault(b => b.Id == skillId)?.Val ?? 0;
    }

    private static int Parent(Player sd, int skillId) => sd.Map?.Data?.Skills is { } db ? SkillDummy.ToSkillId(db, skillId) : skillId;

    /// <summary>pc_sub_skillatk_bonus (pc.cpp:9589-9605): the first bSubSkill entry for the skill.</summary>
    public static int SubSkillAtkBonus(Player sd, int skillId)
    {
        skillId = Parent(sd, skillId); // pc.cpp:9595
        return sd.Status.Bonus.SubSkill.FirstOrDefault(b => b.Id == skillId)?.Val ?? 0;
    }

    /// <summary>battle_calc_magic_attack's pc_skillatk_bonus ratio with the statuses added to it (battle.cpp:6118-6162).
    /// SU_CN_METEOR's SC_COLORS_OF_HYUN_ROK_BUFF is not ported.</summary>
    public static int MagicSkillAtkRate(Unit? src, int skillId) =>
        (src is Player sd ? SkillAtkBonus(sd, skillId) : 0) + (src is null ? 0 : ArchMageSkills.ClimaxSkillAtk(src, skillId));

    /// <summary>battle_autocast_aftercast (battle.cpp:7092-7106): the autocast skill's delay on the caster.</summary>
    public static void AutocastAfter(MapInstance map, Unit src, int skillId, int lv, long tick)
    {
        var data = map.Data!;
        if (data.Skills.Get(skillId) is not { } s) return;
        var delay = UnitSkill.DelayFix(data, src, s, lv);
        if (src.CanActTick >= tick + delay) return;
        src.CanActTick = Math.Max(tick + delay, src.CanActTick);
        if (data.Battle.Get("display_status_timers", 1) != 0 && src is Player)
            Status.StatusChange.Icon(map, src, Status.Efst.PostDelay, true, delay, 0, 0, 0);
    }

    /// <summary>skill_timerskill with target 0 (positional entries). True when handled.</summary>
    public static bool PositionalTimer(MapInstance map, Unit src, SkillTimers.Entry skl, long tick) =>
        WarlockSkills.PositionalTimer(map, src, skl, tick) || ExpandedJobHooks.PositionalTimer(map, src, skl, tick)
        || NinjaGunHooks.PositionalTimer(map, src, skl, tick); // RL_FIRE_RAIN

    /// <summary>status_check_skilluse: third-job statuses that block the skill.</summary>
    public static bool Blocks(Unit src, Data.SkillData s) => WarlockSkills.StasisBlocks(src, s);

    /// <summary>skill_get_range2: the third-job range bonuses.</summary>
    public static int RangeBonus(Unit bl, Data.SkillData s) => WarlockSkills.RadiusRange(bl, s);

    /// <summary>skill_vfcastfix: the third-job fixed cast reductions (fixcast_r candidates, the highest wins).</summary>
    public static int FixcastRate(Unit bl, int skillId) => WarlockSkills.RadiusFixcast(bl, skillId);

    // ---- status calc (StatusChangeCalc.cs) ----

    /// <summary>status_calc_str and the other stats: the third-job statuses of these files.</summary>
    public static void Stats(Status.StatusChanges sc, Data.StatusData s)
    {
        s.Str += RuneKnightSkills.Str(sc); // SC_GIANTGROWTH (status.cpp:6789-6790)
        ShadowChaserSkills.Stats(sc, s); // SC__STRIPACCESSORY (status.cpp:7018-7019, 7086-7087, 7143-7144)
        CardinalSkills.Stats(sc, s); // SC_BENEDICTUM, SC_RELIGIO (status.cpp:7180-7281)
    }

    /// <summary>status_calc_hit / flee / def / mdef for the third-job statuses of these files.</summary>
    public static void Derived(Status.StatusChanges sc, Data.StatusData s)
    {
        s.Flee += GuillotineCrossSkills.Flee(sc); // SC_HALLUCINATIONWALK (status.cpp:7655-7656)
        s.Flee += WindhawkSkills.Flee(sc); // SC_WILD_WALK (status.cpp:7663-7664)
        if (GuillotineCrossSkills.Paralysed(sc)) s.Flee -= s.Flee * 10 / 100; // SC_PARALYSE (status.cpp:7685-7686)
        ShadowChaserSkills.Derived(sc, s); // SC__GROOMY, SC__LAZINESS, SC__UNLUCKY (status.cpp:7573-7574, 7689-7690, 7731-7732)
        if (RuneKnightSkills.Feared(sc)) { s.Hit -= s.Hit * 20 / 100; s.Flee -= s.Flee * 20 / 100; } // SC_FEAR (status.cpp:7575-7576, 7683-7684)
        var shs = RuneKnightSkills.Def(sc); // SC_STONEHARDSKIN (status.cpp:7790-7791, 7948-7949)
        s.Def += shs;
        s.Mdef += shs;
        ArchMageSkills.Derived(sc, s); // SC_CLIMAX_CRYIMP (status.cpp:7840-7841, 7968-7969)
        ImperialGuardSkills.Derived(sc, s); // SC_GUARD_STANCE, SC_ATTACK_STANCE (status.cpp:7842-7845, 8563-8564, 8600-8601)
        CardinalSkills.Derived(sc, s); // SC_COMPETENTIA, SC_PRE_ACIES (status.cpp:8555-8556, 8592-8593, 8699-8700)
        MeisterSkills.Derived(sc, s); // SC_D_MACHINE (status.cpp:7838-7839, 8631-8632)
    }

    /// <summary>status_calc_watk: the third-job statuses of these files.</summary>
    public static int Watk(Status.StatusChanges sc) =>
        RuneKnightSkills.Watk(sc) // SC_FIGHTINGSPIRIT (status.cpp:7371-7372)
        + SuraSkills.Watk(sc) // SC_GT_CHANGE, SC_FLASHCOMBO (status.cpp:7377-7378, 7406-7407)
        + ImperialGuardSkills.Watk(sc); // SC_GUARD_STANCE (status.cpp:7418-7419)

    /// <summary>status_get_hpbonus STATUS_BONUS_RATE: the third-job statuses of these files.</summary>
    public static int MaxHpRate(Status.StatusChanges sc) =>
        SuraSkills.MaxHpRate(sc) // SC_RAISINGDRAGON, SC_GT_REVITALIZE (status.cpp:3220-3223)
        + ShadowChaserSkills.MaxHpRate(sc) // SC__WEAKNESS (status.cpp:3252-3253)
        + GuillotineCrossSkills.MaxHpRate(sc) // SC_VENOMBLEED (status.cpp:3248-3249)
        + (sc.Get(RuneKnightSc.LuxAnima)?.Val3 ?? 0); // SC_LUXANIMA (status.cpp:3242-3243)

    /// <summary>status_calc_batk / watk: the percent taken off (SC__ENERVATION, status.cpp:7314-7315, 7379-7380).</summary>
    public static int AtkRate(Status.StatusChanges sc) => ShadowChaserSkills.AtkRate(sc);

    /// <summary>status_calc_critical: SC__INVISIBILITY, SC__UNLUCKY (status.cpp:7523-7526).</summary>
    public static int Critical(Status.StatusChanges sc) => ShadowChaserSkills.Critical(sc);

    /// <summary>skill_castfix_sc: VARCAST_REDUCTION values (SC__LAZINESS, skill.cpp:10317-10318).</summary>
    public static int CastReduction(Status.StatusChanges sc) => ShadowChaserSkills.CastReduction(sc);

    /// <summary>status_get_spbonus STATUS_BONUS_RATE: the third-job statuses of these files.</summary>
    public static int MaxSpRate(Status.StatusChanges sc) => SuraSkills.MaxSpRate(sc) // SC_RAISINGDRAGON (status.cpp:3371-3372)
        + (sc.Get(RuneKnightSc.LuxAnima)?.Val3 ?? 0); // SC_LUXANIMA (status.cpp:3377-3378)

    /// <summary>status_calc_aspd(bl, sc, false): the percent ASPD bonus of the third-job statuses here.</summary>
    public static int AspdBonus(Status.StatusChanges sc) =>
        SuraSkills.AspdBonus(sc) // SC_GT_CHANGE (status.cpp:8331-8332)
        - GuillotineCrossSkills.AspdPenalty(sc) // SC_HALLUCINATIONWALK_POSTDELAY (status.cpp:8315)
        + ShadowChaserSkills.AspdBonus(sc); // SC__BODYPAINT, SC__INVISIBILITY, SC__GROOMY (status.cpp:8319-8324)

    /// <summary>status_calc_speed: the slow value of the third-job statuses here (the largest one counts).</summary>
    public static int Slow(Status.StatusChanges sc) =>
        GuillotineCrossSkills.Slowed(sc) || GuillotineCrossSkills.Paralysed(sc) ? 50 : 0; // SC_HALLUCINATIONWALK_POSTDELAY (status.cpp:8082-8083); SC_PARALYSE +50% (8211-8212)

    /// <summary>status_calc_regen: the HP regen amount with the third-job statuses (SC_GT_REVITALIZE, status.cpp:5450-5453).</summary>
    public static int RegenHp(Status.StatusChanges sc, int hp) => SuraSkills.RegenHp(sc, hp);

    /// <summary>status_calc_fix_aspd: amotion taken off by third-job statuses.</summary>
    public static int FixAspd(Status.StatusChanges sc) => RuneKnightSkills.FixAspd(sc); // SC_FIGHTINGSPIRIT (status.cpp:8385-8386)

    // ---- weapon attacks (Battle/WeaponAttack.cs, Combat.cs, StatusDamage.cs) ----

    /// <summary>modifyElement of the third-job weapon skills here; null = the usual element.</summary>
    public static int? Element(Battle.BattleUnit src, int skillId) =>
        src.Unit is { } u ? RuneKnightSkills.Element(u, skillId) : null;

    /// <summary>battle_calc_skill_base_damage: damage added to damage and weaponAtk; null = not one of these skills.</summary>
    public static long? SkillBaseDamage(Battle.BattleUnit src, int skillId, int lv) =>
        RuneKnightSkills.IsDragonBreath(skillId) ? RuneKnightSkills.DragonBreathDamage(src, lv) : null;

    /// <summary>battle_calc_skill_base_damage: BF_* bits these skills add (Dragon Breath is BF_LONG).</summary>
    public static int SkillBaseFlag(int skillId) => RuneKnightSkills.IsDragonBreath(skillId) ? 0x40 : 0;

    /// <summary>battle_calc_attack_skill_ratio's status part (battle.cpp:4418-4465): Crush Strike, Giant Growth.</summary>
    public static int RatioBonus(Battle.BattleUnit src, Battle.BattleUnit target) =>
        RuneKnightSkills.NormalAttackRatio(src.Unit?.Map, src, target);

    /// <summary>battle_calc_weapon_final_atk_modifiers for normal attacks (battle.cpp:5240-5252): SC_ENCHANTBLADE.</summary>
    public static long NormalAttackAdd(Battle.BattleUnit src, Battle.BattleUnit target, Battle.IBattleRandom rnd) =>
        RuneKnightSkills.EnchantBladeDamage(src, target, rnd);

    /// <summary>battle_weapon_attack after the calc (battle.cpp:7362-7363): SC_GIANTGROWTH's 2.5x hit.</summary>
    public static Battle.Damage AfterNormalAttackCalc(Battle.BattleUnit src, Battle.BattleUnit target, Battle.Damage wd, Battle.IBattleRandom rnd) =>
        wd.Damage1 > 0
            ? wd with { Damage1 = DragonKnightSkills.VigorDamage(src, target, RuneKnightSkills.GiantGrowth(src, wd.Damage1, wd.Flag, rnd), wd.Flag) } // SC_VIGOR (7365-7372)
            : wd;

    /// <summary>battle_range_type: third-job skills that are always ranged.</summary>
    public static bool LongRangeSkill(int skillId) => SuraSkills.IsLongRange(skillId);

    /// <summary>battle_range_type: skills that are ranged depending on the caster (DK_HACKANDSLASHER with a spear).</summary>
    public static bool LongRangeSkill(Battle.BattleUnit src, int skillId) =>
        DragonKnightSkills.LongRange(src, skillId) || CardinalSkills.LongRange(src, skillId); // CD_EFFLIGO, CD_PETITIO with a mace (battle.cpp:2713-2722)

    // ---- fourth jobs ----

    /// <summary>status_change_start's val setup for the fourth-job statuses (ThirdJobHooks.Start calls this).</summary>
    public static void StartValues(MapInstance map, Unit? src, Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4,
        ref long tick, ref int tickTime)
    {
        DragonKnightSkills.StartValues(map, bl, type, val1, ref val2, ref val4, ref tick, ref tickTime); // SC_VIGOR, SC_SERVANTWEAPON
        ImperialGuardSkills.StartValues(bl, type, val1, ref val2, ref val3, ref tick); // status.cpp:12820-12840
        CardinalSkills.StartValues(type, val1, ref val2, ref val4, ref tick, ref tickTime); // status.cpp:12841-12859
        MeisterSkills.StartValues(type, val1, ref val2, ref val3); // SC_D_MACHINE (status.cpp:12867-12870)
        ShadowCrossSkills.StartValues(type, val1, ref val2, ref val4, ref tick, ref tickTime); // status.cpp:12860-12866
        Battle.MagicReflect.StartValues(type, ref val1, ref val2); // SC_KAITE, SC_MAGICMIRROR, SC_KAIZEL (status.cpp:11511, 11757, 11801)
    }

    /// <summary>status_change_end's fourth-job cases (ThirdJobHooks.Ended calls this).</summary>
    public static void Ended(MapInstance map, Unit bl, Status.StatusChangeEntry e) =>
        DragonKnightSkills.Ended(map, bl, e); // SC_SERVANT_SIGN, SC_SERVANTWEAPON

    /// <summary>status_change_timer for the fourth-job statuses: the next interval, 0 to end it, null when not one of them.</summary>
    public static int? Tick(MapInstance map, Unit bl, Status.StatusChangeEntry e, long now) =>
        DragonKnightSkills.Tick(map, bl, e) // SC_SERVANTWEAPON
        ?? CardinalSkills.Tick(map, bl, e, now) // SC_MEDIALE (status.cpp:15129-15135)
        ?? ShadowCrossSkills.Tick(map, bl, e, now); // SC_DANCING_KNIFE (status.cpp:15138-15144)

    /// <summary>battle_range_type: skills with a long cast range whose damage is melee (battle.cpp:2699-2711).</summary>
    public static bool ShortRangeSkill(int skillId) =>
        skillId is GuillotineCrossSkills.GC_CROSSIMPACT or DragonKnightSkills.DK_SERVANT_W_PHANTOM
        || MeisterSkills.ShortRange(skillId) // MT_RUSH_QUAKE, MT_RUSH_STRIKE (battle.cpp:2703-2704)
        || ShadowCrossSkills.ShortRange(skillId); // SHC_SAVAGE_IMPACT, SHC_FATAL_SHADOW_CROW (battle.cpp:2701-2702)

    /// <summary>skill_attack's post-damage switch for the fourth jobs (Charging Pierce counts).</summary>
    public static void AfterSkillAttack(MapInstance map, Unit src, Unit bl, int skillId, long damage)
    {
        DragonKnightSkills.AfterAttack(map, src, bl, skillId, damage);
        // Fire and undead units hit by a Fire Wall cannot be stopped for 2 seconds (skill.cpp:2966-2972)
        if (skillId == SkillIds.MG_FIREWALL && Battle.Combat.StatusOf(bl) is var st
            && (st.DefEle == Primitives.ElementType.EleFire || Status.StatusChange.IsUndead(st.Race, st.DefEle, map.Data!.Battle)))
            bl.EndureTick = map.Now + 2000;
    }

    /// <summary>battle_calc_weapon_final_atk_modifiers' costs on every weapon attack (SC_VIGOR).</summary>
    public static void WeaponCalcCost(MapInstance map, Unit src, Unit? target = null)
    {
        if (src.Sc.Empty) return;
        if (src.Sc.Has(TaekwonSc.Fusion)) TaekwonSkills.FusionCost(map, src, target); // battle.cpp:5224-5234
        DragonKnightSkills.VigorCost(map, src);
    }

    /// <summary>status_calc_pc's fourth-job passives on the bonus fields (DK_TWOHANDDEF).</summary>
    public static void PcPassives(Player p, Data.BonusState b)
    {
        DragonKnightSkills.PcPassives(p, b);
        CardinalSkills.PcPassives(p, b); // CD_MACE_BOOK_M, CD_FIDUS_ANIMUS (status.cpp:4731-4749)
        MeisterSkills.PcPassives(p, b); // MT_TWOAXEDEF (status.cpp:4751-4764)
    }

    /// <summary>battle_calc_element_damage: third-job skills that deal neutral damage after taking the weapon element.</summary>
    public static bool ForcedNeutral(int skillId) => SuraSkills.ForcedNeutral(skillId);

    /// <summary>battle_calc_weapon_attack's skill damage after the critical bonus (battle.cpp:5659-5700).</summary>
    public static long AfterCritAdd(Battle.BattleUnit src, Battle.BattleUnit target, int skillId, int lv, int mflag) =>
        SuraSkills.AfterCritAdd(src, target, skillId, lv, mflag);

    /// <summary>battle_calc_defense_reduction: hard DEF added by the target's third-job statuses.</summary>
    public static int TargetDef1(Unit? target) => SuraSkills.TargetDef1(target);

    /// <summary>battle_status_block_damage for ranged weapon hits (SC_LIGHTNINGWALK): true = ATK_DEF, no damage.</summary>
    public static bool BlockRanged(Unit? src, Unit target, int flag, Battle.IBattleRandom rnd) => SuraSkills.LightningWalk(src, target, flag, rnd);

    /// <summary>battle_calc_damage: what a weapon hit does to the target's third-job statuses (SC_GT_ENERGYGAIN).</summary>
    public static void OnWeaponDamaged(Unit? target, int flag, Battle.IBattleRandom rnd) => SuraSkills.EnergyGainOnHit(target, flag, rnd);

    /// <summary>battle_weapon_attack after the calc: SC_GT_ENERGYGAIN on both sides (battle.cpp:7311-7330).</summary>
    public static void AfterNormalAttack(MapInstance map, Unit src, Unit target) => SuraSkills.EnergyGainOnNormalAttack(map, src, target);

    /// <summary>status_damage: third-job statuses that end at low HP (SC_RAISINGDRAGON).</summary>
    public static void AfterDamage(MapInstance map, Unit target)
    {
        if (target.Sc.Empty) return;
        SuraSkills.AfterDamage(map, target);
        GuillotineCrossSkills.OnDamaged(map, target); // SC_CLOAKINGEXCEED hits (status.cpp:1604-1605)
    }

    /// <summary>battle_status_block_damage: third-job statuses that block the hit (SC_MILLENNIUMSHIELD).</summary>
    public static bool BlockDamage(Unit target, long damage) =>
        ShadowChaserSkills.BlockDamage(target) // SC__MANHOLE (battle.cpp:1480)
        || RuneKnightSkills.MillenniumShield(target, damage);

    /// <summary>battle_calc_return_damage for short-range hits: the damage the target still takes, null = not reflected here.</summary>
    public static long? ReturnDamage(MapInstance map, Unit src, Unit target, long damage, int flag, int skillId, long tick)
    {
        if ((flag & 0x10) == 0) return null;
        if (NinjaGunHooks.NoReflect(target)) return null; // SC_KYOMU reflects nothing (battle.cpp:6810)
        SuraSkills.CrescentElbowReturn(map, src, target, damage, flag, tick); // SC_CRESCENTELBOW (battle.cpp:5207-5221): the target still takes it
        return RuneKnightSkills.DeathBound(map, src, target, damage, skillId, tick);
    }
}

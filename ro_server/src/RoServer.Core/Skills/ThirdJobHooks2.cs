// The second set of third-job hooks: Mechanic, Royal Guard, Sorcerer, Genetic and Minstrel / Wanderer. ThirdJobHooks.cs
// and the shared battle, status and skill unit code call these with one line each, so these jobs stay in their own
// files. Ported from rathena (commit 1c33058), GPL-3.0; each job file names its lines.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class ThirdJobHooks2
{
    public static void Register(Action<SkillImpl> add)
    {
        MechanicSkills.Register(add);
        RoyalGuardSkills.Register(add);
        RebellionSkills.Register(add); // RL_BANISHING_BUSTER
        SorcererSkills.Register(add);
        GeneticSkills.Register(add);
        MinstrelSkills.Register(add);
        ElementalSkills.Register(add); // SO_SUMMON_*, SO_EL_*, the spirits' EL_* skills
        InquisitorSkills.Register(add); // IQ_*
        TroubadourSkills.Register(add); // TR_*
        AbyssChaserSkills.Register(add); // ABC_*
        ElementalMasterSkills.Register(add); // EM_*
        BioloSkills.Register(add); // BO_*
        HyperNoviceSkills.Register(add); // HN_*
        SkyEmperorSkills.Register(add); // SKE_*
    }

    // ---- status_change_start / end / timer ----

    public static bool? Check(MapInstance map, Unit? src, Unit bl, int type, ref int val2, long tick, ScStart flag) =>
        RoyalGuardSkills.Check(map, src, bl, type) ?? AbyssChaserSkills.Check(map, bl, type, tick, flag); // SC_SHADOW_STRIP (status.cpp:10434-10452)

    public static void Start(MapInstance map, Unit? src, Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4,
        ref long tick, ref int tickTime)
    {
        MechanicSkills.StartValues(type, val1, ref val2, ref val3, ref val4, ref tick, ref tickTime);
        RoyalGuardSkills.StartValues(map, src, bl, type, ref val1, ref val2, ref val3, ref val4, ref tick, ref tickTime);
        SorcererSkills.StartValues(bl, type, val1, ref val3, ref val4, ref tick, ref tickTime);
        GeneticSkills.StartValues(bl, type, val1, ref val2, ref val4, ref tick, ref tickTime);
        ElementalSkills.StartValues(type, ref val2, ref val3, ref tickTime);
        MinstrelSkills.StartValues(map, bl, type, val1, ref val2, ref val3, ref val4, tick, ref tickTime);
        InquisitorSkills.StartValues(type, val1, ref val2, ref val3); // the faith series (status.cpp:12808-12819)
        TroubadourSkills.StartValues(type, val1, ref val2, val3); // the TR_ songs (status.cpp:12897-12916)
        AbyssChaserSkills.StartValues(map, bl, type, val1, ref val2, ref val3, ref val4, tick, ref tickTime); // status.cpp:12871-12888
        ElementalMasterSkills.StartValues(type, val1, ref val2); // SC_SPELL_ENCHANTING (status.cpp:12918-12920)
        GeneticSkills.StartValues2(src, bl, type, val1, val2, ref val3); // the thrown potions (status.cpp:12317-12338)
        HyperNoviceSkills.StartValues(type, val1, ref val2, ref val3); // SC_OVERCOMING_CRISIS (status.cpp:13015-13018)
    }

    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        MechanicSkills.Ended(map, bl, e);
        RoyalGuardSkills.Ended(map, bl, e);
        SorcererSkills.Ended(map, bl, e);
        MinstrelSkills.Ended(map, bl, e);
        AbyssChaserSkills.Ended(map, bl, e); // SC_ABYSSFORCEWEAPON
    }

    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        if (MechanicSkills.Tick(map, bl, e) is { } nc) return nc;
        if (RoyalGuardSkills.Tick(map, bl, e) is { } lg) return lg;
        if (SorcererSkills.Tick(map, bl, e) is { } so) return so;
        if (GeneticSkills.Tick(map, bl, e) is { } gn) return gn;
        if (ElementalSkills.Tick(map, bl, e) is { } el) return el;
        if (MinstrelSkills.Tick(map, bl, e) is { } wm) return wm;
        if (AbyssChaserSkills.Tick(map, bl, e) is { } abc) return abc;
        return null;
    }

    // ---- status calc ----

    /// <summary>The end of StatusChangeCalc.Derived: DEF, soft DEF, MDEF, soft MDEF, HIT and FLEE.</summary>
    public static void Derived(StatusChanges sc, StatusData s, bool isPc = true)
    {
        if (sc.Empty) return;
        MechanicSkills.Derived(sc, s);
        RoyalGuardSkills.Derived(sc, s);
        SorcererSkills.Derived(sc, s);
        GeneticSkills.Derived(sc, s);
        ElementalSkills.Derived(sc, s);
        MinstrelSkills.Derived(sc, s);
        InquisitorSkills.Derived(sc, s); // SC_POWERFUL_FAITH P.ATK, SC_FIRM_FAITH RES
        TroubadourSkills.Derived(sc, s); // the TR_ songs' P.ATK, S.MATK, RES, MRES
        AbyssChaserSkills.Derived(sc, s, isPc); // SC_ABYSS_SLAYER, SC_SHADOW_STRIP on monsters
        ElementalMasterSkills.Derived(sc, s); // SC_SPELL_ENCHANTING
        HyperNoviceSkills.Derived(sc, s); // SC_OVERCOMING_CRISIS P.ATK, S.MATK
    }

    /// <summary>status_calc_str..luk: the same bonus on every stat (SC_INSPIRATION).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Empty) return;
        s.Int -= GeneticSkills.IntDown(sc); // SC_MANDRAGORA (status.cpp:6996-6997)
        s.Luk -= GeneticSkills.LukDown(sc); // SC_BANANA_BOMB (status.cpp:7145-7146)
        MinstrelSkills.Stats(sc, s); // SC_HARMONIZE, SC_BEYONDOFWARCRY, SC_MELODYOFSINK
        if (RoyalGuardSkills.AllStats(sc) is not (var all and > 0)) return;
        s.Str += all; s.Agi += all; s.Vit += all; s.Int += all; s.Dex += all; s.Luk += all;
    }

    /// <summary>status_calc_speed's slow values.</summary>
    public static int Slow(StatusChanges sc) => sc.Empty ? 0 : Math.Max(Math.Max(Math.Max(MechanicSkills.Slow(sc), ElementalSkills.Slow(sc)), MinstrelSkills.Slow(sc)), Math.Max(GeneticSkills.Slow(sc), HyperNoviceSkills.Slow(sc)));

    /// <summary>status_calc_speed's haste values (SC_GN_CARTBOOST, SC_SWINGDANCE, SC_WIND_STEP_OPTION: status.cpp:8173-8178).</summary>
    public static int Haste(StatusChanges sc) =>
        sc.Empty ? 0 : Math.Max(Math.Max(ElementalSkills.Haste(sc), TroubadourSkills.Haste(sc)), Math.Max(GeneticSkills.Haste(sc), MinstrelSkills.Haste(sc)));

    /// <summary>status_calc_aspd (RENEWAL_ASPD) percent bonus: Wind Insignia level 2 (status.cpp:8343-8344).</summary>
    public static int AspdBonus(StatusChanges sc) => sc.Empty ? 0 : SorcererSkills.AspdBonus(sc) + MinstrelSkills.AspdBonus(sc) + GeneticSkills.AspdBonus(sc);

    /// <summary>status_calc_fix_aspd: SC_GUST_OPTION / SC_BLAST_OPTION / SC_WILD_STORM_OPTION (status.cpp:8383-8384).</summary>
    public static int FixAspd(StatusChanges sc) => sc.Empty ? 0 : ElementalSkills.FixAspd(sc) + InquisitorSkills.FixAspd(sc); // SC_SINCERE_FAITH (8391-8392)

    /// <summary>status_get_hpbonus / spbonus STATUS_BONUS_FIX: Earth Insignia, SC_SOLID_SKIN_OPTION (status.cpp:3170-3175, 3334-3335).</summary>
    public static int MaxHpFix(StatusChanges sc) => sc.Empty ? 0 : SorcererSkills.MaxHpFix(sc) + ElementalSkills.MaxHpFix(sc) + GeneticSkills.MaxHpFix(sc) + HyperNoviceSkills.MaxHpFix(sc);
    public static int MaxSpFix(StatusChanges sc) => sc.Empty ? 0 : SorcererSkills.MaxSpFix(sc);

    /// <summary>status_get_spbonus STATUS_BONUS_RATE: SC_MELODYOFSINK (status.cpp:3381-3382).</summary>
    public static int MaxSpRate(StatusChanges sc) => sc.Empty ? 0 : MinstrelSkills.MaxSpRate(sc) + GeneticSkills.MaxSpRate(sc);

    /// <summary>status_calc_critical: SC_BEYONDOFWARCRY (status.cpp:7529-7530).</summary>
    public static int Critical(StatusChanges sc) => sc.Empty ? 0 : MinstrelSkills.Critical(sc);

    /// <summary>status_calc_regen_rate (status.cpp:5504-5507): Circle of Nature's Sound, Song of Mana.</summary>
    public static int RegenHp(StatusChanges sc) => sc.Empty ? 0 : MinstrelSkills.RegenHp(sc);
    public static int RegenSp(StatusChanges sc) => sc.Empty ? 0 : MinstrelSkills.RegenSp(sc);

    /// <summary>battle_calc_damage on the attacker (battle.cpp:1983-2011): SC_BLOODSUCKER, SC_DANCEWITHWUG,
    /// SC_UNLIMITEDHUMMINGVOICE.</summary>
    public static long SourceDamage(Unit? src, long damage, int flag, Battle.IBattleRandom? rnd)
    {
        if (src is null || src.Sc.Empty || damage <= 0) return damage;
        if (rnd is not null) HomunBasicSkills.Bloodlust(src, damage, flag, rnd); // SC_BLOODLUST (battle.cpp:1980-1981)
        HomunSSkills.OnAttack(src, rnd); // SC_STYLE_CHANGE fighting: a sphere (battle.cpp:1998-2002)
        if (rnd is not null) GeneticSkills.BloodSucker(src, damage, flag, rnd);
        if ((flag & 1) != 0 && src.Sc.Get(739) is { } addAtk) damage += damage * addAtk.Val1 / 100; // SC_ADD_ATK_DAMAGE, BF_WEAPON (battle.cpp:2004-2005)
        if ((flag & 2) != 0 && src.Sc.Get(740) is { } addMatk) damage += damage * addMatk.Val1 / 100; // SC_ADD_MATK_DAMAGE, BF_MAGIC (2006-2007)
        return MinstrelSkills.SourceDamage(src.Sc, damage, flag);
    }

    /// <summary>NoMoveCond-like checks (Combat.CanMove).</summary>
    public static bool BlocksMove(Unit u) => !u.Sc.Empty && (MechanicSkills.BlocksMove(u) || SorcererSkills.BlocksMove(u));

    /// <summary>status_calc_pc for players: weight = false before the status changes (DEF), true after the weight.</summary>
    public static void CalcPlayer(Player p, StatusData s, bool weight)
    {
        MechanicSkills.CalcPlayer(p, s, weight);
        if (!weight && !p.Sc.Empty) s.Bonus.PerfectHit += SorcererSkills.PerfectHit(p); // SC_STRIKING (status.cpp:4879-4880)
        if (!weight && !p.Sc.Empty) ElementalSkills.SubEle(p.Sc, s.Bonus.SubEle); // the *_OPTION element resists (status.cpp:4841-4860)
        if (!weight && !p.Sc.Empty) MinstrelSkills.SubEle(p.Sc, s.Bonus.SubEle); // SC_SYMPHONYOFLOVER (status.cpp:4867-4870)
        if (!weight) InquisitorSkills.CalcPlayer(p, s); // SC_SINCERE_FAITH, IQ_WILL_OF_FAITH (status.cpp:4718-4730, 4896-4897)
        if (!weight) AbyssChaserSkills.CalcPlayer(p, s); // ABC_DAGGER_AND_BOW_M, ABC_MAGIC_SWORD_M (status.cpp:4763-4790)
        if (!weight) ElementalMasterSkills.CalcPlayer(p, s); // EM_MAGIC_BOOK_M, SC_SUMMON_ELEMENTAL_* (status.cpp:4790-4796, 4903-4912)
    }

    /// <summary>battle_addmastery extras (Mechanic passives).</summary>
    public static long Mastery(Func<int, int> check, int targetDefEle, int weapon) => MechanicSkills.Mastery(check, targetDefEle, weapon);

    /// <summary>status_calc_watk / batk extras (Royal Guard).</summary>
    public static int Watk(StatusChanges sc) => sc.Empty ? 0 : RoyalGuardSkills.Watk(sc) + SorcererSkills.Watk(sc) + ElementalSkills.Watk(sc) + MinstrelSkills.Watk(sc) + InquisitorSkills.Watk(sc);

    /// <summary>status_calc_watk percent parts: a level 2 insignia +10 % (7387-7391), SC_TIDAL_WEAPON (7398-7399).</summary>
    public static int WatkRate(StatusChanges sc) => sc.Empty ? 0 : SorcererSkills.WatkRate(sc) + ElementalSkills.WatkRate(sc);

    /// <summary>status_calc_pseudobuff_matk extras.</summary>
    public static int Matk(StatusChanges sc) => sc.Empty ? 0 : RoyalGuardSkills.Matk(sc) + SorcererSkills.Matk(sc) + ElementalSkills.Matk(sc) + MinstrelSkills.Matk(sc);

    /// <summary>status_calc_attack_element: the element a status endows; -1 = none (Sorcerer insignias).</summary>
    public static int AttackElement(StatusChanges sc) => sc.Empty ? -1 : SorcererSkills.AttackElement(sc);

    /// <summary>The last case of status_calc_attack_element (after Aspersio and the ghost endows): Tidal Weapon (8862-8863).</summary>
    public static int AttackElementLast(StatusChanges sc) => sc.Empty ? -1 : ElementalSkills.AttackElement(sc);

    /// <summary>battle_attr_fix (RENEWAL): the ratio the target's statuses add to this element.</summary>
    public static int AttrRatio(StatusChanges? tsc, int atkElem, bool magic) => SorcererSkills.AttrRatio(tsc, atkElem, magic);

    /// <summary>status_get_hpbonus STATUS_BONUS_RATE extras.</summary>
    public static int MaxHpRate(StatusChanges sc) => sc.Empty ? 0 : RoyalGuardSkills.MaxHpRate(sc) + ElementalSkills.MaxHpRate(sc) + MinstrelSkills.MaxHpRate(sc) + InquisitorSkills.MaxHpRate(sc);

    // ---- skill checks ----

    /// <summary>skill_check_condition_castbegin extras for players. False = fail (sent).</summary>
    public static bool CheckCastBegin(MapInstance map, Player p, SkillData s, int lv) =>
        ShadowChaserSkills.CheckCastBegin(p, s) && MechanicSkills.CheckCastBegin(p, s) && RoyalGuardSkills.CheckCastBegin(map, p, s, lv);

    // ---- battle ----

    /// <summary>battle_calc_skill_base_damage cases: the damage to add to damage and weapon ATK, null for the default branch.</summary>
    public static long? SkillBaseDamage(BattleUnit src, BattleUnit target, int skillId, int lv) =>
        MechanicSkills.SelfDestructionDamage(src, skillId, lv);

    /// <summary>modifyElement for these skills; -1 = no change.</summary>
    public static int Element(BattleUnit src, int skillId) =>
        MechanicSkills.Element(src, skillId) is var e and >= 0 ? e : RoyalGuardSkills.Element(src.Unit, skillId);

    /// <summary>is_attack_hitting: true = the hit misses.</summary>
    public static bool ForceMiss(Unit? target, int flag) => MechanicSkills.BarrierMisses(target, flag);

    /// <summary>battle_calc_damage on the target: Mado Gear heat (any hit) and Force of Vanguard rage counters (weapon hits).</summary>
    /// <summary>skill_castfix_sc (skill.cpp:10347-10359): fixcast_r maxima and the additive fixed cast time. For players
    /// skill_lv was overwritten by pc_checkskill(sd, WL_RADIUS) in the line above (10345), which Swing Dance then reads.</summary>
    public static void CastFix(Unit bl, int lv, ref int fixcastR, ref int fixedTime)
    {
        var sc = bl.Sc;
        if (sc.Empty) return;
        if (bl is Player p) lv = SkillTree.Check(p, WarlockSkills.WL_RADIUS);
        fixcastR = Math.Max(fixcastR, MinstrelSkills.FixcastRate(sc, lv));
        fixedTime += GeneticSkills.FixedCast(sc) + ElementalSkills.FixedCast(sc) + MinstrelSkills.GloomyDayFixedCast(sc, lv); // SC_GLOOMYDAY (10362-10363)
    }

    public static void OnDamage(Unit? target, int element, int flag)
    {
        MechanicSkills.HeatOnDamage(target, element);
        SorcererSkills.ElementHit(target, element); // fire ends SC_CRYSTALIZE (battle.cpp:603-604)
        if (target?.Map is { } map) RoyalGuardSkills.OnHit(target, flag, new MapBattleRandom(map.Random));
    }

    /// <summary>battle_status_block_damage extras: true = blocked (Prestige evades magic).</summary>
    public static bool BlockDamage(Unit target, int flag) =>
        RoyalGuardSkills.KingsGraceBlocks(target) // SC_KINGS_GRACE (battle.cpp:1481)
        || MechanicSkills.BarrierMisses(target, flag) // SC_NEUTRALBARRIER on ranged misc / ignore-flee hits (battle.cpp:1562-1568)
        || (target.Map is { } map && RoyalGuardSkills.PrestigeEvades(target, flag, new MapBattleRandom(map.Random)));

    /// <summary>is_attack_critical first call: skills that always crit.</summary>
    public static bool AlwaysCritical(int skillId) => RoyalGuardSkills.AlwaysCritical(skillId);

    /// <summary>battle_attack_sc_bonus: the ATK rate added to every ATK part (Exceed Break on a normal attack).</summary>
    public static int AtkScBonusRate(Unit? src, int skillId) => RoyalGuardSkills.NormalAttackRate(src, skillId);

    /// <summary>The weapon damage added after the critical bonus (battle.cpp:5659-5700 switch).</summary>
    public static long AfterCritAdd(BattleUnit src, BattleUnit target, int skillId, int lv) => RoyalGuardSkills.AfterCritAdd(src, skillId);

    /// <summary>battle_calc_defense_reduction: the target's hard DEF rate bonus in percent.</summary>
    public static int TargetDefRate(Unit? target) => RoyalGuardSkills.DefRate(target);

    /// <summary>battle_weapon_attack after the normal attack.</summary>
    public static void AfterNormalAttack(MapInstance map, Unit src, Unit target, long damage, long tick)
    {
        RoyalGuardSkills.AfterNormalAttack(map, src);
        GeneticSkills.WallNormalHit(map, target, damage); // a Wall of Thorn cell loses a hit (battle.cpp:7412-7415)
        if (damage > 0) ElementalSkills.AfterNormalAttack(map, src, target, tick); // skill_additional_effect (skill.cpp:1468-1495)
    }

    // ---- skill units ----

    /// <summary>skill_unit_onplace: true = handled (or skipped).</summary>
    public static bool OnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, SkillData sk, long tick)
    {
        if (MinstrelSkills.SirenSparesTrap(ss, bl, sk)) return true; // skill.cpp:6744
        if (MechanicSkills.HoverSkips(bl, sk)) return true;
        return MechanicSkills.OnPlace(map, g, ss, bl) || MechanicSkills.MagmaOnPlace(map, g, u, ss, bl, tick) || RoyalGuardSkills.OnPlace(map, g, u, ss, bl, tick)
            || SorcererSkills.OnPlace(map, g, u, ss, bl, tick) || GeneticSkills.OnPlace(map, g, u, ss, bl, tick)
            || MinstrelSkills.OnPlace(map, g, u, ss, bl, tick) || ElementalSkills.OnPlace(map, g, u, ss, bl, tick)
            || ClownSkills.OnPlace(map, g, ss, bl) || ThirdJobGapSkills.OnPlace(map, g, ss, bl, tick); // UNT_MOONLIT, UNT_NETHERWORLD
    }

    public static void OnOut(MapInstance map, Unit bl)
    {
        MechanicSkills.OnOut(map, bl);
        SorcererSkills.OnOut(map, bl);
        GeneticSkills.OnOut(map, bl);
        RoyalGuardSkills.OnOut(map, bl);
        TaekwonHooks.OnOut(map, bl); // SU_NYANGGRASS, SJ_BOOKOFCREATINGSTAR (skill.cpp:7738-7747)
    }

    /// <summary>skill_unitsetting's per-skill checks and values; false = no unit.</summary>
    public static bool BeforePlace(MapInstance map, Unit src, int skillId, int lv, int x, int y, ref long limit, ref int val1, ref int val2, ref int flag)
    {
        if (!SorcererSkills.BeforePlace(map, src, skillId, x, y)) return false;
        SorcererSkills.UnitValues(map, skillId, lv, x, y, ref limit, ref val1, ref val2);
        GeneticSkills.UnitValues(src, skillId, ref limit, ref flag);
        HyperNoviceSkills.UnitValues(skillId, ref limit, ref flag); // HN_METEOR_STORM_BUSTER (skill.cpp:5825-5828)
        SummonerSkills.UnitValues(skillId, ref limit, ref flag); // SU_CN_METEOR(2) (skill.cpp:5822-5828)
        return true;
    }

    /// <summary>battle_calc_damage's target status changes (Genetic).</summary>
    public static long TargetDamage(Unit target, long damage, int flag) =>
        target.Sc.Empty ? damage : HyperNoviceSkills.TargetDamage(target, GeneticSkills.TargetDamage(target, InquisitorSkills.TargetDamage(target, MinstrelSkills.TargetDamage(target, SorcererSkills.TargetDamage(target, damage)), flag), flag), flag); // + SC_GROUNDGRAVITY, SC_SHIELDCHAINRUSH (battle.cpp:1738-1741)

    /// <summary>battle_calc_damage on the attacker with the skill id (battle.cpp:1965-1979): SC_BREAKINGLIMIT.</summary>
    public static long SourceSkillDamage(Unit? src, int skillId, long damage) =>
        src is null || src.Sc.Empty || skillId == 0 ? damage : HyperNoviceSkills.SourceDamage(src, skillId, damage);

    /// <summary>skill_unit_onplace_timer for the Biolo and Hyper Novice units; hit() is the unit's tickset check. True when handled.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit) =>
        BioloSkills.UnitOnPlace(map, g, u, ss, bl, tick, hit) // UNT_ACIDIFIED_ZONE_* (skill.cpp:7540-7554)
        || HyperNoviceSkills.UnitOnPlace(map, g, ss, bl, tick, hit); // UNT_GROUND_GRAVITATION, UNT_JACK_FROST_NOVA (skill.cpp:6826-6829)

    /// <summary>skill_timerskill's positional cases for these jobs (skill.cpp:3917-3990); true when handled.</summary>
    public static bool PositionalTimer(MapInstance map, Unit src, SkillTimers.Entry skl, long tick) =>
        MechanicSkills.PositionalTimer(map, src, skl, tick) || HyperNoviceSkills.PositionalTimer(map, src, skl, tick)
        || SkyEmperorSkills.PositionalTimer(map, src, skl, tick); // SKE_TWINKLING_GALAXY, SKE_STAR_CANNON (skill.cpp:3985-4004)

    /// <summary>skill_unit_timer_sub: units that hit only when they expire, like WZ_METEOR (skill.cpp:12363-12474).</summary>
    public static bool IsFallingUnit(int skillId) => HyperNoviceSkills.IsFallingUnit(skillId) || SummonerSkills.IsFallingUnit(skillId); // + SU_CN_METEOR(2)

    /// <summary>battle_range_type: skills that are always BF_LONG (battle.cpp:2689-2692).</summary>
    public static bool LongRangeSkill(int skillId) => BioloSkills.LongRange(skillId);

    /// <summary>skill_get_requirement's item amount changes (skill.cpp:10057-10062).</summary>
    public static void AdjustItems(Player p, int skillId, List<(int Item, int Amount)> items)
    {
        BioloSkills.AdjustItems(p, skillId, items);
        MeisterSkills.AdjustItems(p, skillId, items); // SC_ABR_INFINITY (skill.cpp:10064-10067)
    }

    /// <summary>skill_get_requirement / castend SP changes (Great Echo partners).</summary>
    public static int AdjustSp(Player p, int skillId, int sp) =>
        SorcererSkills.SpCost(p, skillId, p.Map is { } map ? MinstrelSkills.SpCost(map, p, skillId, sp) : sp);

    // ---- casting ----

    /// <summary>unit_skilluse_id2: skills that may be used while another cast runs (SO_SPELLFIST).</summary>
    public static bool UsableWhileCasting(int skillId) => SorcererSkills.UsableWhileCasting(skillId);

    /// <summary>unit_skilluse_id2's skill_id_old bookkeeping (the bolts for Spell Fist).</summary>
    public static void OnSkillUse(Unit src, int skillId, int lv)
    {
        if (src is Player sd) SorcererSkills.RememberBolt(sd, skillId, lv);
    }

    /// <summary>battle_weapon_attack right after the calc: SC_SPELLFIST.</summary>
    public static Damage NormalAttackCalc(MapInstance map, Unit src, Unit target, Damage wd) =>
        src.Sc.Empty ? wd : SorcererSkills.SpellFistHit(map, src, target, wd);

    public static void OnDelGroup(MapInstance map, SkillUnitGroup g)
    {
        MechanicSkills.OnDelGroup(map, g);
        // skill_delunitgroup (skill.cpp:12029-12035): the Banding unit takes SC_BANDING with it
        if (g.SkillId == RoyalGuardSkills.LG_BANDING && map.Find(g.SrcId) is { } src && src.Sc.Get(RoyalGuardSc.Banding) is { } b)
        {
            b.Val4 = 0;
            StatusChange.End(map, src, RoyalGuardSc.Banding);
        }
    }
}

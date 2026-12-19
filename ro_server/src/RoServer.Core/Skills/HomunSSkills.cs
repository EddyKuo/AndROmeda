// The homunculus S skills (MH_*) besides the four ground units of HomunSkills.cs, their statuses and the spirit spheres.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - skills/homunculus/homunculus_*.cpp and skill_factory_homunculus.cpp (MH_GOLDENE_FERSE, MH_ANGRIFFS_MODUS are
//    StatusSkillImpl): summonlegion, needleofparalyze, painkiller, lightofregene, overedboost, erasercutter, xenoslasher,
//    silentbreeze, stylechange, sonicclaw, silverveinrush, midnightfrenzy, steelhorn, stonewall, holypole,
//    tinderbreaker, continualbreakcombo, eternalquickcombo, magmaflow, graniticarmor, pyroclastic, tempering,
//    twistercutter, absolutezephyr, blazingandfurious, theonefighterrises, toxinofmandara, needlestinger, glanzenspies,
//    heiligepferd, goldenetone
//  - skill.cpp: skill_isNotOk_hom 1022-1097 (style, combos, Goldene Ferse / Angriffs Modus, spheres), skill_combo
//    2398-2524 (the homunculus branch 2498-2512), skill_combo_toggle_inf 2357-2371, skill_attack 2973-2978 (Blazing
//    and Furious spends every sphere), skill_castend_nodamage_id 4432-4440 (MH_STEINWAND on the homunculus and the
//    master), skill_check_unit_range_sub 3373-3377, skill_unitsetting 5781-5784, skill_unit_onplace 6453-6456 and
//    skill_unit_onout 7632-7635 (UNT_SAFETYWALL with the skill's status)
//  - homunculus.cpp: hom_addspiritball 188-202, hom_delspiritball 210-227, hom_intimacy_intimacy2grade 1454-1464 (grades
//    41-49); clif.cpp: clif_spiritball 8518-8537, clif_homskillinfoblock 1985-1990 (SKILL_FLAG_TMP_COMBO)
//  - status.cpp: status_change_start 12379-12441 (the values), status_change_end 13530-13536 (SC_GRANITIC_ARMOR),
//    13911-13924 (SC_OVERED_BOOST), status_change_timer 14934-14948 (SC_ANGRIFFS_MODUS, SC_CBC); status_calc_batk
//    7310-7313, status_calc_watk 7400-7403, status_calc_flee 7627-7628 / 7697-7698 / 7701-7704 / 7643-7644 (Angriffs:
//    -val3), status_calc_def 7788-7789 / 7832-7837, status_calc_def2 7902-7905, status_calc_mdef 7966-7967,
//    status_calc_aspd 8335-8336, status_calc_fix_aspd 8380-8381, status_calc_patk 8561-8562, status_calc_res
//    8635-8636 / 8641-8642, status_calc_mres 8659-8660, status_get_hpbonus 3224-3225 / 3254-3255;
//    status_calc_homunculus_ 5150-5153 (Eleanor starts in the fighting style)
//  - battle.cpp: battle_calc_damage 1896-1905 (Granitic Armor, Pain Killer, Magma Flow), 1949-1953 and 1998-2002
//    (spheres from being hit / hitting), battle_attack_sc_bonus 4624-4636 (SC_EQC, SC_STYLE_CHANGE),
//    battle_get_weapon_element 3486-3487 (Goldene Ferse), the grappler skills' flat damage 5695-5703
//  - map.cpp: map_moveblock 541-542 (Tinder Breaker ends on a step)
// Revive below is pc_revive_item (pc.cpp:10170-10200), which MapServer runs for CZ_STANDING_RESURRECTION.
// SC_OVERED_BOOST's player DEF (battle_calc_defense, battle.cpp:4776-4777) is in WeaponAttack.
// Left out: the MH passives
// MH_CLASSY_FLUTTER .. MH_BLAZING_LAVA (status.cpp:5123-5146: status_calc_misc at 5160 overwrites what they add, so they
// do nothing in rathena either), SC_PARALYSIS's cast time (skill_castfix_sc is not used with RENEWAL_CAST), the homunculus
// AI using these skills by itself.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

public static class HomunSSkills
{
    public const int MH_SUMMON_LEGION = 8018, MH_NEEDLE_OF_PARALYZE = 8019, MH_PAIN_KILLER = 8021, MH_LIGHT_OF_REGENE = 8022,
        MH_OVERED_BOOST = 8023, MH_ERASER_CUTTER = 8024, MH_XENO_SLASHER = 8025, MH_SILENT_BREEZE = 8026, MH_STYLE_CHANGE = 8027,
        MH_SONIC_CRAW = 8028, MH_SILVERVEIN_RUSH = 8029, MH_MIDNIGHT_FRENZY = 8030, MH_STAHL_HORN = 8031, MH_GOLDENE_FERSE = 8032,
        MH_STEINWAND = 8033, MH_HEILIGE_STANGE = 8034, MH_ANGRIFFS_MODUS = 8035, MH_TINDER_BREAKER = 8036, MH_CBC = 8037,
        MH_EQC = 8038, MH_MAGMA_FLOW = 8039, MH_GRANITIC_ARMOR = 8040, MH_PYROCLASTIC = 8042, MH_TEMPERING = 8045,
        MH_TWISTER_CUTTER = 8047, MH_ABSOLUTE_ZEPHYR = 8048, MH_BLAZING_AND_FURIOUS = 8050, MH_THE_ONE_FIGHTER_RISES = 8051,
        MH_TOXIN_OF_MANDARA = 8053, MH_NEEDLE_STINGER = 8054, MH_GLANZEN_SPIES = 8056, MH_HEILIGE_PFERD = 8057,
        MH_GOLDENE_TONE = 8058;

    /// <summary>sc_type (status.hpp).</summary>
    public const int ScStyleChange = 540, ScTinderBreaker = 541, ScTinderBreaker2 = 542, ScCbc = 543, ScEqc = 544,
        ScGoldeneFerse = 545, ScAngriffsModus = 546, ScOveredBoost = 547, ScLightOfRegene = 548, ScGraniticArmor = 550,
        ScMagmaFlow = 551, ScPyroclastic = 552, ScParalysis = 553, ScPainKiller = 554, ScStoneWall = 753,
        ScToxinOfMandara = 910, ScGoldeneTone = 911, ScTempering = 912;

    /// <summary>MH_MD_FIGHTING, MH_MD_GRAPPLING (homunculus.hpp:73-76).</summary>
    public const int MdFighting = 1, MdGrappling = 2;
    public const int MaxSpiritBall = 15; // MAX_SPIRITBALL (map.hpp)
    public const int ClassEleanor = 6052; // MER_ELEANOR
    private const int IntimacyCordial = 75100; // intimacy_grades[HOMGRADE_CORDIAL] (homunculus.cpp:47)
    private const int ScStun = 2, ScSilence = 6, ScBleeding = 9, ScEndure = 21, ScModeChange = 177, ScSleep = 3,
        ScConfusion = 7, ScHallucination = 52, ScHarmonize = 398, ScVoiceOfSiren = 399, ScDeepSleep = 400, ScMandragora = 426;
    // useskill_fail_cause (clif.hpp:481-490)
    private const SkillFail FailComboSkill = (SkillFail)73, FailRelationGrade = (SkillFail)80,
        FailStyleFighter = (SkillFail)81, FailStyleGrappler = (SkillFail)82;
    private const int SkillMaelstrom = 2302; // SC_MAELSTROM, the Shadow Chaser skill
    // MOBID_S_HORNET, MOBID_S_GIANT_HORNET, MOBID_S_LUCIOLA_VESPA (mob.hpp)
    private static readonly int[] LegionMobs = [2158, 2159, 2159, 2160, 2160];
    private static readonly int[] LegionQty = [3, 3, 4, 4, 5];

    public static void Register(Action<SkillImpl> add)
    {
        add(new SummonLegion());
        add(new Single(MH_NEEDLE_OF_PARALYZE, (lv, s) => -100 + 450 * lv * s.Level / 100 + s.Status.Dex));
        add(new MasterStatus(MH_PAIN_KILLER, self: false, withLevel: false, show: false));
        add(new LightOfRegene());
        add(new OveredBoost());
        add(new Single(MH_ERASER_CUTTER, (lv, s) => -100 + 450 * lv * s.Level / 100 + s.Status.Int));
        add(new XenoSlasher());
        add(new SilentBreeze());
        add(new StyleChange());
        add(new Single(MH_SONIC_CRAW, (lv, s) => -100 + 60 * lv * s.Level / 150, spheresAsHits: true));
        add(new Single(MH_SILVERVEIN_RUSH, (lv, s) => -100 + 250 * lv * s.Level / 100 + s.Status.Str));
        add(new Single(MH_MIDNIGHT_FRENZY, (lv, s) => -100 + 450 * lv * s.Level / 150 + s.Status.Str));
        add(new Single(MH_STAHL_HORN, (lv, s) => -100 + 1000 + 300 * lv * s.Level / 150 + s.Status.Vit));
        add(new StatusSkillImpl(MH_GOLDENE_FERSE));
        add(new Steinwand());
        add(new Splash(MH_HEILIGE_STANGE, (lv, s) => -100 + 1500 + 250 * lv * s.Level / 150 + s.Status.Vit));
        add(new StatusSkillImpl(MH_ANGRIFFS_MODUS));
        add(new GrapplerCombo(MH_TINDER_BREAKER, ScTinderBreaker2));
        add(new GrapplerCombo(MH_CBC, ScCbc));
        add(new GrapplerCombo(MH_EQC, ScEqc));
        add(new MagmaFlow());
        add(new MasterStatus(MH_GRANITIC_ARMOR, self: true, withLevel: true, show: false));
        add(new MasterStatus(MH_PYROCLASTIC, self: true, withLevel: true, show: false));
        add(new MasterStatus(MH_TEMPERING, self: false, withLevel: false, show: true));
        add(new Single(MH_TWISTER_CUTTER, (lv, s) => -100 + 480 * lv * s.Level / 100 + s.Status.Int));
        add(new Splash(MH_ABSOLUTE_ZEPHYR, (lv, s) => -100 + 1000 + 450 * lv * s.Level / 100 + s.Status.Int));
        add(new BlazingAndFurious());
        add(new TheOneFighterRises());
        add(new Splash(MH_TOXIN_OF_MANDARA, (lv, s) => -100 + 400 + 450 * lv * s.Level / 100 + s.Status.Dex));
        add(new Single(MH_NEEDLE_STINGER, (lv, s) => -100 + 200 + 500 * lv * s.Level / 100 + s.Status.Dex));
        add(new Single(MH_GLANZEN_SPIES, (lv, s) => -100 + 300 + 450 * lv * s.Level / 100 + s.Status.Vit));
        add(new HeiligePferd());
        add(new MasterStatus(MH_GOLDENE_TONE, self: false, withLevel: false, show: true));
    }

    // ---- spirit spheres ----

    /// <summary>hom_addspiritball: one more sphere up to max (MAX_SPIRITBALL at most), shown to the area.</summary>
    // Ported from rathena src/map/homunculus.cpp:188-202 (commit 1c33058), GPL-3.0
    public static void AddSpiritBall(MapInstance? map, Homunculus hd, int max)
    {
        max = Math.Min(max, MaxSpiritBall);
        if (hd.SpiritBall < 0) hd.SpiritBall = 0;
        if (hd.SpiritBall != 0 && hd.SpiritBall >= max) hd.SpiritBall = max;
        else hd.SpiritBall++;
        SendSpiritBall(map ?? hd.Map, hd);
    }

    /// <summary>hom_delspiritball: type 1 = the client is not told.</summary>
    // Ported from rathena src/map/homunculus.cpp:210-227 (commit 1c33058), GPL-3.0
    public static void DelSpiritBall(MapInstance? map, Homunculus hd, int count, int type)
    {
        if (hd.SpiritBall <= 0)
        {
            hd.SpiritBall = 0;
            return;
        }
        if (count <= 0) return;
        count = Math.Min(Math.Min(count, MaxSpiritBall), hd.SpiritBall);
        hd.SpiritBall -= count;
        if (type == 0) SendSpiritBall(map ?? hd.Map, hd);
    }

    /// <summary>clif_spiritball for a homunculus: ZC_SPIRITS to the area (clif.cpp:8518-8537).</summary>
    private static void SendSpiritBall(MapInstance? map, Homunculus hd) =>
        map?.SendArea(hd.X, hd.Y, new ZcSpirits { Aid = (uint)hd.Id, Num = (short)hd.SpiritBall });

    private static int Style(Unit bl) => bl.Sc.Get(ScStyleChange)?.Val1 ?? 0;

    // ---- skill_isNotOk_hom ----

    /// <summary>The MH_* cases of skill_isNotOk_hom (skill.cpp:1022-1086): true = the skill cannot be used.</summary>
    public static bool IsNotOk(MapInstance map, Homunculus hd, Player sd, int skillId)
    {
        var combo = hd.Sc.Get(MonkSc.Combo)?.Val1 ?? 0;
        switch (skillId)
        {
            case MH_LIGHT_OF_REGENE: // Must be cordial
                if (hd.Intimacy < IntimacyCordial) { UnitSkill.Fail(sd, skillId, FailRelationGrade); return true; }
                break;
            case MH_GOLDENE_FERSE: // Can't be used with Angriff's Modus
                return hd.Sc.Has(ScAngriffsModus);
            case MH_ANGRIFFS_MODUS:
                return hd.Sc.Has(ScGoldeneFerse);
            case MH_TINDER_BREAKER: // Must be in grappling mode
                if (Style(hd) != MdGrappling) { UnitSkill.Fail(sd, skillId, FailStyleGrappler, 1); return true; }
                break;
            case MH_SONIC_CRAW: // Must be in fighting mode
                if (Style(hd) != MdFighting) { UnitSkill.Fail(sd, skillId, FailStyleFighter); return true; }
                break;
            case MH_SILVERVEIN_RUSH or MH_MIDNIGHT_FRENZY:
            {
                if (Style(hd) != MdFighting) { UnitSkill.Fail(sd, skillId, FailStyleFighter); return true; }
                var need = skillId == MH_SILVERVEIN_RUSH ? MH_SONIC_CRAW : MH_SILVERVEIN_RUSH;
                if (combo != need) { UnitSkill.Fail(sd, skillId, FailComboSkill, need); return true; }
                break;
            }
            case MH_CBC or MH_EQC:
            {
                if (Style(hd) != MdGrappling) { UnitSkill.Fail(sd, skillId, FailStyleGrappler); return true; }
                var need = skillId == MH_CBC ? MH_TINDER_BREAKER : MH_CBC;
                if (combo != need) { UnitSkill.Fail(sd, skillId, FailComboSkill, need); return true; }
                break;
            }
        }
        return false;
    }

    // ---- combos ----

    /// <summary>skill_combo's homunculus branch (skill.cpp:2498-2512): the window and nodelay for the skill just used.</summary>
    public static void ComboWindow(Homunculus hd, int skillId, ref long duration, ref int nodelay)
    {
        switch (skillId)
        {
            case MH_TINDER_BREAKER or MH_CBC or MH_SONIC_CRAW or MH_SILVERVEIN_RUSH:
                if (hd.SpiritBall > 0) duration = 2000;
                nodelay = 1;
                break;
            case MH_EQC or MH_MIDNIGHT_FRENZY:
                if (hd.SpiritBall >= 2) duration = 2000;
                nodelay = 1;
                break;
        }
    }

    /// <summary>
    /// skill_combo_toggle_inf for a homunculus (skill.cpp:2357-2371): after Midnight Frenzy / EQC, Sonic Claw / Tinder
    /// Breaker show as self skills (SKILL_FLAG_TMP_COMBO) until the window ends; clif_homskillinfoblock.
    /// </summary>
    public static void ToggleInf(Homunculus hd, int skillId, int inf)
    {
        if (skillId is not (MH_MIDNIGHT_FRENZY or MH_EQC)) return;
        var skillId2 = skillId == MH_EQC ? MH_TINDER_BREAKER : MH_SONIC_CRAW;
        if (HomunSkillTree.GetIndex(skillId2) == -1) return;
        if (inf != 0) hd.ComboSkills.Add(skillId2);
        else hd.ComboSkills.Remove(skillId2);
        HomunSkillTree.SendList(hd); // refresh info
    }

    /// <summary>skill_attack's MH_BLAZING_AND_FURIOUS case (skill.cpp:2973-2978): every sphere goes after the hits are known.</summary>
    public static void AfterAttackCalc(MapInstance map, Unit src, int skillId)
    {
        if (skillId == MH_BLAZING_AND_FURIOUS && src is Homunculus hd) DelSpiritBall(map, hd, MaxSpiritBall, 1);
    }

    // ---- statuses ----

    /// <summary>status_change_start's values (status.cpp:12379-12441).</summary>
    public static void StartValues(Unit? src, Unit bl, int type, int val1, ref int val2, ref int val3, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case ScAngriffsModus:
                val2 = 50 + 20 * val1; // atk bonus
                val3 = 25 + 10 * val1; // Flee reduction.
                val4 = (int)Math.Min(tick / 1000, int.MaxValue); // hp/sp reduction timer
                tickTime = 1000;
                break;
            case ScGoldeneFerse:
                val2 = 10 + 10 * val1; // flee bonus
                val3 = 6 + 4 * val1; // Aspd Bonus
                val4 = 2 + 2 * val1; // Chance of holy attack
                break;
            case ScStoneWall:
                val2 = 100 * val1; // DEF bonus
                val3 = 30 * val1; // MDEF bonus
                break;
            case ScOveredBoost:
                val2 = 400 + 40 * val1; // flee bonus
                val3 = 180 + 2 * val1; // aspd bonus
                val4 = 50; // def reduc %
                break;
            case ScGraniticArmor:
                val2 = 2 * val1; // dmg reduction
                val3 = 6 * val1; // dmg taken on status end (6%:12%:18%:24%:30%)
                val4 = 5 * val1; // unknow formula
                break;
            case ScMagmaFlow: val2 = 3 * val1; break; // Activation chance
            case ScPyroclastic: val2 += 100 + 10 * val1; break; // atk bonus
            case ScTempering: val2 += 5 + val1; break; // patk bonus
            case ScGoldeneTone: val2 += 3 * val1; break; // res/mres bonus
            case ScParalysis:
                val2 = 2 * val1; // def reduction
                val3 = 500 * val1; // varcast augmentation
                break;
            case ScToxinOfMandara: val2 = 15 * val1; break; // res reduction
            case ScLightOfRegene: val2 = 20 * val1; break; // hp reco on death %
            case ScPainKiller:
                // dmg reduction linear. upto a maximum of 1000 [iRO Wiki]
                val2 = Math.Min(200 * val1 * (src is null ? 1 : Combat.Side(src).Level) / 150, 1000);
                if (bl.Sc.Has(ScParalysis) && bl.Map is { } map)
                    StatusChange.ScStart1(map, src, bl, ScEndure, 100, val1, tick); // Start endure for same duration
                break;
            case ScStyleChange: tick = StatusChange.Infinite; break; // Infinite duration
            case ScCbc:
                val3 = 10; // Drain sp % dmg
                val4 = (int)Math.Min(tick / 1000, int.MaxValue); // dmg each sec
                tick = 1000;
                tickTime = 1000;
                break;
            case ScEqc:
                val2 = 5 * val1; // def % reduc
                val3 = 2 * val1; // HP drain %
                break;
        }
    }

    /// <summary>status_change_timer for SC_ANGRIFFS_MODUS and SC_CBC (status.cpp:14934-14948): next interval, 0 = end, null = not these.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case ScAngriffsModus:
                if (--e.Val4 >= 0) return StatusChange.Charge(map, bl, 100, 20) ? 1000 : 0; // Drain hp/sp
                return 0;
            case ScCbc:
                if (--e.Val4 >= 0)
                {
                    var st = Combat.StatusOf(bl);
                    var sp = st.MaxSp * e.Val3 / 100;
                    var hp = bl is Mob ? sp * 10 : 0;
                    return StatusChange.Charge(map, bl, hp, sp) ? 1000 : 0;
                }
                return 0;
            default:
                return null;
        }
    }

    /// <summary>status_change_end for SC_GRANITIC_ARMOR and SC_OVERED_BOOST (status.cpp:13530-13536, 13911-13924).</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case ScGraniticArmor:
            {
                var damage = (long)Combat.MaxHp(bl) * e.Val3 / 100;
                if (Combat.Hp(bl) < damage) damage = Combat.Hp(bl) - 1; // to not kill him
                if (damage > 0) Combat.StatusDamage(map, null, bl, damage, 1);
                break;
            }
            case ScOveredBoost:
                if (bl is Homunculus hd) hd.Hunger = Math.Max(1, hd.Hunger - 50);
                else if (bl is Player p) ItemVanish.SpDamage(p, p.Status.MaxSp / 2);
                break;
        }
    }

    /// <summary>map_moveblock: Tinder Breaker ends when the unit steps (map.cpp:541-542).</summary>
    public static void OnMoved(MapInstance map, Unit bl)
    {
        if (bl.Sc.Has(ScTinderBreaker)) StatusChange.End(map, bl, ScTinderBreaker);
        if (bl.Sc.Has(ScTinderBreaker2)) StatusChange.End(map, bl, ScTinderBreaker2);
    }

    /// <summary>status_calc_batk for a homunculus: SC_PYROCLASTIC (BL_HOM only) and SC_ANGRIFFS_MODUS (status.cpp:7310-7313).</summary>
    public static int Batk(StatusChanges sc, int batk)
    {
        if (sc.Empty) return batk;
        if (sc.Get(ScPyroclastic) is { } p) batk += p.Val2;
        if (sc.Get(ScAngriffsModus) is { } a) batk += a.Val2;
        return batk;
    }

    /// <summary>status_calc_watk for a player: SC_PYROCLASTIC (status.cpp:7400-7401).</summary>
    public static int PlayerWatk(StatusChanges sc) => sc.Get(ScPyroclastic)?.Val2 ?? 0;

    /// <summary>status_calc_def for a homunculus: SC_OVERED_BOOST's DEF reduction (status.cpp:7832-7833).</summary>
    public static int HomDef(StatusChanges sc, int def) => sc.Get(ScOveredBoost) is { } ob ? def - def * ob.Val4 / 100 : def;

    /// <summary>
    /// The FLEE, DEF, soft DEF, MDEF, P.ATK, RES and MRES of these statuses on any unit (status_calc_flee / def / def2 /
    /// mdef / patk / res / mres, see the header); SC_OVERED_BOOST's FLEE is final unless SC_POISON_MIST zeroes it.
    /// </summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Empty) return;
        if (sc.Get(ScAngriffsModus) is { } am)
        {
            s.Flee -= am.Val3;
            s.Def -= 20 + 10 * am.Val1;
        }
        if (sc.Has(ScTinderBreaker) || sc.Has(ScTinderBreaker2)) s.Flee -= s.Flee * 50 / 100;
        if (sc.Get(ScGoldeneFerse) is { } gf) s.Flee += s.Flee * gf.Val2 / 100;
        if (sc.Get(ScStoneWall) is { } sw) { s.Def += sw.Val2; s.Mdef += sw.Val3; }
        if (sc.Get(ScParalysis) is { } pa) s.Def2 -= s.Def2 * pa.Val2 / 100;
        if (sc.Get(ScEqc) is { } eqc) s.Def2 -= s.Def2 * eqc.Val2 / 100;
        if (sc.Get(ScTempering) is { } te) s.Patk += te.Val2;
        if (sc.Get(ScGoldeneTone) is { } gt) { s.Res += gt.Val2; s.Mres += gt.Val2; }
        if (sc.Get(ScToxinOfMandara) is { } tm) s.Res -= tm.Val2;
        if (sc.Get(ScOveredBoost) is { } ob && !sc.Has(HomunSkills.ScPoisonMist)) s.Flee = ob.Val2; // Should be final and unmodifiable by any means
    }

    /// <summary>status_get_hpbonus STATUS_BONUS_RATE: SC_ANGRIFFS_MODUS +5 % a level, SC_EQC -val3 % (status.cpp:3224-3225, 3254-3255).</summary>
    public static int MaxHpRate(StatusChanges sc) =>
        sc.Empty ? 0 : (sc.Get(ScAngriffsModus) is { } am ? 5 * am.Val1 : 0) - (sc.Get(ScEqc)?.Val3 ?? 0);

    /// <summary>status_calc_aspd(false): SC_GOLDENE_FERSE (status.cpp:8335-8336).</summary>
    public static int AspdBonus(StatusChanges sc) => sc.Get(ScGoldeneFerse)?.Val3 ?? 0;

    /// <summary>status_calc_fix_aspd: SC_OVERED_BOOST sets the attack motion (status.cpp:8380-8381); amotion as is otherwise.</summary>
    public static int FixAspd(StatusChanges sc, int amotion) =>
        sc.Get(ScOveredBoost) is { } ob ? Math.Clamp(2000 - ob.Val3 * 10, 1, 2000) : amotion; // AMOTION_ZERO_ASPD, AMOTION_INTERVAL, MIN_ASPD

    // ---- damage ----

    /// <summary>battle_calc_damage on the target (battle.cpp:1896-1905, 1949-1953): Granitic Armor, Pain Killer, Magma Flow,
    /// and a grappling homunculus's sphere when it is hit.</summary>
    public static long TargetDamage(Unit target, Unit? src, long damage, IBattleRandom? rnd)
    {
        if (target.Sc.Empty) return damage;
        var map = target.Map;
        int Roll(int n) => rnd?.Next(n) ?? map?.Random.Next(n) ?? 0;
        if (target.Sc.Get(ScGraniticArmor) is { } ga) damage -= damage * ga.Val2 / 100;
        if (target.Sc.Get(ScPainKiller) is { } pk) damage = Math.Max(damage - pk.Val2, 1);
        if (target.Sc.Get(ScMagmaFlow) is { } mf && src is not null && map is not null && Roll(100) <= mf.Val2)
        {
            // skill_castend_damage_id(bl, src, MH_MAGMA_FLOW, val1, gettick(), 0) right here, inside the damage
            // calculation, sharing skill_area_temp with the attack being calculated as rathena does
            UnitSkill.CastEndDamageId(map, target, src, MH_MAGMA_FLOW, mf.Val1, map.Now, 0);
        }
        if (Style(target) == MdGrappling && target is Homunculus hd && Roll(100) < 50) // According to WarpPortal, this is a flat 50% chance
            AddSpiritBall(map, hd, 10);
        return damage;
    }

    /// <summary>battle_calc_damage on the attacker (battle.cpp:1998-2002): a fighting homunculus gets a sphere 50 % of the time.</summary>
    public static void OnAttack(Unit src, IBattleRandom? rnd)
    {
        if (src is not Homunculus hd || Style(hd) != MdFighting) return;
        var roll = rnd?.Next(100) ?? hd.Map?.Random.Next(100) ?? 100;
        if (roll < 50) AddSpiritBall(hd.Map, hd, 10);
    }

    /// <summary>The damage the grappler skills add after the critical bonus (battle.cpp:5695-5703): they have no ratio.</summary>
    public static long AfterCritAdd(BattleUnit src, int skillId, int lv) => skillId switch
    {
        MH_TINDER_BREAKER => 2500L * lv + src.Level, // !TODO: Confirm base level bonus
        MH_CBC => 4000L * lv + src.Level,
        MH_EQC => 6000L * lv + src.Level,
        _ => 0,
    };

    /// <summary>battle_attack_sc_bonus: SC_EQC's ATK rate (battle.cpp:4624-4629).</summary>
    public static int EqcAtkRate(Unit? src) => src?.Sc.Get(ScEqc) is { } e ? -e.Val2 : 0;

    /// <summary>battle_attack_sc_bonus: SC_STYLE_CHANGE on a homunculus, 3 ATK a sphere (battle.cpp:4630-4636).</summary>
    public static int StyleAtk(Unit? src) => src is Homunculus hd && hd.Sc.Has(ScStyleChange) ? hd.SpiritBall * 3 : 0;

    /// <summary>
    /// battle_get_weapon_element: Goldene Ferse makes a normal attack holy val4 % of the time (battle.cpp:3486-3487);
    /// MH_STAHL_HORN's modifyElement is holy under Goldene Ferse. -1 = no change.
    /// </summary>
    public static int Element(Unit? src, int skillId, IBattleRandom rnd)
    {
        if (src is null || src.Sc.Get(ScGoldeneFerse) is not { } gf) return -1;
        if (skillId == 0) return rnd.Next(100) < gf.Val4 ? EleHoly : -1;
        return skillId == MH_STAHL_HORN ? EleHoly : -1;
    }

    // ---- MH_STEINWAND units ----

    /// <summary>skill_unitsetting for MH_STEINWAND (skill.cpp:5781-5784): hits and HP like a Renewal Safety Wall.</summary>
    public static void UnitValues(Unit src, int lv, ref int val2, ref int val3)
    {
        var st = Combat.StatusOf(src);
        val2 = 4 + lv;
        val3 = 300 * lv + 65 * (st.Int + Combat.Side(src).Level) + st.MaxSp; // nb hp
    }

    /// <summary>skill_check_unit_range for MH_STEINWAND: a Safety Wall, Steinwand, Pneuma or Maelstrom cell already there.</summary>
    // Ported from rathena src/map/skill.cpp:3352-3445 (commit 1c33058), GPL-3.0
    private static bool UnitThere(MapInstance map, int x, int y) =>
        SkillUnits.Groups(map).Any(g => g.SkillId is SkillIds.MG_SAFETYWALL or MH_STEINWAND or SkillIds.AL_PNEUMA or SkillMaelstrom
            && g.Units.Any(u => u.Alive && u.Covers(x, y)));

    // ---- the skills ----

    public delegate int Ratio(int lv, BattleUnit src);

    /// <summary>A single target attack with the skill's type (skill_attack(skill_get_type(...))), its ratio and effects.</summary>
    public sealed class Single(int skillId, Ratio ratio, bool spheresAsHits = false) : SkillImpl(skillId)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) => r += ratio(lv, src);

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (spheresAsHits && src.Unit is Homunculus hd) d.Div = hd.SpiritBall; // homunculus_sonicclaw.cpp
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            switch (SkillId)
            {
                case MH_NEEDLE_OF_PARALYZE:
                    StatusChange.ScStart1(map, src, target, ScParalysis, 30 + 5 * lv, lv, UnitSkill.Time(map, SkillId, lv));
                    break;
                case MH_STAHL_HORN:
                    StatusChange.ScStart1(map, src, target, ScStun, 20 + 2 * lv, lv, UnitSkill.Time(map, SkillId, lv));
                    break;
            }
        }
    }

    /// <summary>A SkillImplRecursiveDamageSplash with its ratio (Heilige Stange, Absolute Zephyr, Toxin of Mandara).</summary>
    public class Splash(int skillId, Ratio ratio) : SplashSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) => r += ratio(lv, src);

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (SkillId == MH_TOXIN_OF_MANDARA)
                StatusChange.ScStart1(map, src, target, ScToxinOfMandara, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>
    /// The statuses a homunculus starts on its master (and on itself when self): Pain Killer and the master only ones,
    /// Granitic Armor / Pyroclastic with the homunculus level as val2, Goldene Tone / Tempering showing the skill on the master.
    /// </summary>
    public sealed class MasterStatus(int skillId, bool self, bool withLevel, bool show) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            if (type < 0 || src is not Homunculus hd) return;
            var time = UnitSkill.Time(map, SkillId, lv);
            var level = withLevel ? hd.HomLevel : 0;
            if (hd.Owner is { } master && master.Map == map)
            {
                if (show) UnitSkill.NoDamage(map, src, master, SkillId, lv);
                StatusChange.ScStart2(map, src, master, type, 100, lv, level, time); // start on master
            }
            if (self) StatusChange.ScStart2(map, src, target, type, 100, lv, level, time);
        }
    }

    /// <summary>MH_LIGHT_OF_REGENE: the master gets the revival status, the homunculus too with its level.</summary>
    public sealed class LightOfRegene() : SkillImpl(MH_LIGHT_OF_REGENE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Homunculus hd) return;
            var time = UnitSkill.Time(map, SkillId, lv);
            if (hd.Owner is { } master && master.Map == map) StatusChange.ScStart1(map, src, master, ScLightOfRegene, 100, lv, time);
            StatusChange.ScStart2(map, src, src, ScLightOfRegene, 100, lv, hd.HomLevel, time);
        }
    }

    /// <summary>pc_revive_item (pc.cpp:10170-10200, CZ_STANDING_RESURRECTION 0x0292 -> clif_parse_AutoRevive,
    /// clif.cpp:15783-15789): a dead player stands up with a Token of Siegfried (IG_TOKEN_OF_SIEGFRIED, 100 % HP and SP,
    /// one taken) or, without one, under SC_LIGHT_OF_REGENE with val2 % HP and no SP (the status ends). Not while a
    /// respawn timer runs (PvP / battleground death) or under SC_HELLPOWER.</summary>
    // Ported from rathena src/map/pc.cpp:10170-10200 (commit 1c33058), GPL-3.0
    public static bool Revive(MapInstance map, Player sd)
    {
        if (!sd.IsDead || PvpState.Of(sd).RespawnPending) return false;
        var data = map.Data!;
        if (sd.Sc.Has(data.StatusChanges.IdOf("SC_HELLPOWER"))) return false; // Cannot resurrect while under SC_HELLPOWER
        var token = TokenOfSiegfried(data, sd);
        int hp = 100, sp = 100;
        if (token is null)
        {
            if (sd.Sc.Get(ScLightOfRegene) is not { } lr) return false;
            hp = lr.Val2;
            sp = 0;
        }
        if (!PlayerCommands.Revive(map, sd, hp, sp)) return false; // status_revive
        if (token is null) StatusChange.End(map, sd, ScLightOfRegene);
        else InventoryOps.Delete(sd, data, token.Index, 1, reason: 1); // pc_delitem(sd, item_position, 1, 0, 1, LOG_TYPE_CONSUME)
        UnitSkill.NoDamage(map, sd, sd, SkillIds.ALL_RESURRECTION, 4);
        return true;
    }

    /// <summary>itemdb_group.item_exists_pc(sd, IG_TOKEN_OF_SIEGFRIED) (itemdb.cpp:1508-1525): the first stack, by sub
    /// group and entry order, of any item in the group.</summary>
    private static InventoryItem? TokenOfSiegfried(GameData data, Player sd)
    {
        if (data.ItemGroups.Id("TOKEN_OF_SIEGFRIED") is not { } gid || data.ItemGroups.Get(gid) is not { } group) return null;
        foreach (var sub in group.SubGroups.Values)
            foreach (var e in sub.Data.Values)
                if (sd.Inventory.Where(i => i.NameId == e.NameId && i.Amount > 0).OrderBy(i => i.Index).FirstOrDefault() is { } it)
                    return it; // pc_search_inventory
        return null;
    }

    /// <summary>MH_OVERED_BOOST: on the master and the homunculus.</summary>
    public sealed class OveredBoost() : SkillImpl(MH_OVERED_BOOST)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Homunculus hd || hd.Owner is not { } master || master.Map != map) return;
            var time = UnitSkill.Time(map, SkillId, lv);
            StatusChange.ScStart1(map, src, master, ScOveredBoost, 100, lv, time);
            StatusChange.ScStart1(map, src, target, ScOveredBoost, 100, lv, time);
        }
    }

    /// <summary>MH_XENO_SLASHER: a Dummyskill unit that hits once with bleeding.</summary>
    public sealed class XenoSlasher() : SplashSkillImpl(MH_XENO_SLASHER)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) =>
            r += -100 + 450 * lv * src.Level / 100 + src.Status.Int;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart4(map, src, target, ScBleeding, lv, lv, src.Id, 0, 0, UnitSkill.Time2(map, SkillId, lv));

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) =>
            UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, -1, 1, SkillId, lv, DamageType.Single);
    }

    /// <summary>MH_SILENT_BREEZE: silences the homunculus and the target, heals it and cures the sleep-like statuses.</summary>
    public sealed class SilentBreeze() : SkillImpl(MH_SILENT_BREEZE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Homunculus hd) return;
            var heal = 5 * hd.HomLevel + BaseMatkMin(target, hd);
            var time = UnitSkill.Time(map, SkillId, lv);
            StatusChange.Start(map, src, src, ScSilence, 10000, lv, time);
            StatusChange.Start(map, src, target, ScSilence, 10000, lv, time);
            SkillHelpers.Heal(map, target, heal, 0, 3);
            foreach (var type in new[] { ScMandragora, ScHarmonize, ScDeepSleep, ScVoiceOfSiren, ScSleep, ScConfusion, ScHallucination })
                if (target.Sc.Has(type)) StatusChange.End(map, target, type);
        }

        /// <summary>status_base_matk_min(target, &amp;hd->battle_status, hd level): the formula follows the target's type.</summary>
        private static int BaseMatkMin(Unit target, Homunculus hd)
        {
            var s = hd.Status;
            var level = hd.HomLevel;
            switch (target)
            {
                case Homunculus th:
                    int homInt = th.Status.Int + th.StatWeight, homDex = th.Status.Dex + th.StatWeight;
                    return homInt + level + (homInt + homDex) / 5;
                case Mob or Mercenary or Pet or Elemental:
                    return s.Int + level + s.Rhw.Matk * 70 / 100;
                default:
                    return s.Int + s.Int / 2 + s.Dex / 5 + s.Luk / 3 + level / 4 + 5 * s.Spl;
            }
        }
    }

    /// <summary>MH_STYLE_CHANGE: switches between fighting and grappling (fighting the first time).</summary>
    public sealed class StyleChange() : SkillImpl(MH_STYLE_CHANGE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Homunculus hd) return;
            if (hd.Sc.Get(ScStyleChange) is { } sce) sce.Val1 = sce.Val1 == MdFighting ? MdGrappling : MdFighting;
            else StatusChange.Start(map, hd, hd, ScStyleChange, 10000, MdFighting, -1);
        }
    }

    /// <summary>status_calc_homunculus_ SCO_FIRST and hom_revive: Eleanor starts in the fighting style (status.cpp:5150-5153).</summary>
    public static void EnsureEleanorStyle(MapInstance map, Homunculus hd)
    {
        if (hd.Class == ClassEleanor && !hd.Sc.Has(ScStyleChange) && hd.Map == map)
            StatusChange.Start(map, hd, hd, ScStyleChange, 10000, MdFighting, -1);
    }

    /// <summary>MH_STEINWAND: a wall on the homunculus's cell and one under its master (skill.cpp:4432-4440).</summary>
    public sealed class Steinwand() : SkillImpl(MH_STEINWAND)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (!UnitThere(map, src.X, src.Y)) UnitSkill.CastEndPos2(map, src, src.X, src.Y, SkillId, lv, tick, flag); // cast on homon
            if (src is Homunculus hd && hd.Owner is { } master && master.Map == map && !UnitThere(map, master.X, master.Y))
                UnitSkill.CastEndPos2(map, master, master.X, master.Y, SkillId, lv, tick, flag); // cast on master
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0);
    }

    /// <summary>MH_TINDER_BREAKER, MH_CBC, MH_EQC: a hold status on the target (Yommy formula), then the hit.</summary>
    public sealed class GrapplerCombo(int skillId, int status) : SkillImpl(skillId)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var duration = Math.Max(lv, Combat.StatusOf(src).Str / 7 - Combat.StatusOf(target).Str / 10) * 1000; //Yommy formula
            if (SkillId == MH_TINDER_BREAKER && Knockback.MovePos(map, src, target.X, target.Y, true, true))
            {
                Knockback.Blown(map, src);
                UnitSkill.PosEffect(map, src, SkillId, lv, target.X, target.Y, tick);
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv, StatusChange.ScStart4(map, src, target, status, 100, lv, src.Id, 0, 0, duration));
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (SkillId != MH_EQC || src is not Homunculus hd) return;
            StatusChange.ScStart2(map, src, target, ScStun, 100, lv, target.Id, 1000 * hd.HomLevel / 50 + 500 * lv);
            StatusChange.End(map, target, ScTinderBreaker2);
        }
    }

    /// <summary>MH_MAGMA_FLOW: the status on the homunculus; its counter strike splashes around (3 % a level each).</summary>
    public sealed class MagmaFlow() : SplashSkillImpl(MH_MAGMA_FLOW)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            StatusChange.ScStart1(map, src, target, ScMagmaFlow, 100, lv, UnitSkill.Time(map, SkillId, lv));

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0 && map.Random.Next(100) > 3 * lv) return; // chance to not trigger atk
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) =>
            r += -100 + (100 * lv + 3 * src.Level) * src.Level / 120;
    }

    /// <summary>MH_BLAZING_AND_FURIOUS: jumps to an enemy and hits once a sphere (every sphere goes in skill_attack).</summary>
    public sealed class BlazingAndFurious() : SkillImpl(MH_BLAZING_AND_FURIOUS)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Unit is Homunculus hd) d.Div = hd.SpiritBall;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // Check if the target is an enemy; if not, skill should fail so the character doesn't unit_movepos (exploitable)
            if (SkillAttack.CheckTarget(src, target, SkillFlag.BctEnemy))
            {
                if (Knockback.MovePos(map, src, target.X, target.Y, true, true))
                {
                    SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
                    Knockback.Blown(map, src);
                }
            }
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId, (SkillFail)10); // USESKILL_FAIL
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) =>
            r += -100 + 80 * lv * src.Level / 100 + src.Status.Str;
    }

    /// <summary>MH_THE_ONE_FIGHTER_RISES: all the spheres, then a splash around the homunculus.</summary>
    public sealed class TheOneFighterRises() : SplashSkillImpl(MH_THE_ONE_FIGHTER_RISES)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Homunculus hd) AddSpiritBall(map, hd, MaxSpiritBall);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) =>
            r += -100 + 580 * lv * src.Level / 100 + src.Status.Str;
    }

    /// <summary>MH_HEILIGE_PFERD: shown on the homunculus, then a holy splash around it.</summary>
    public sealed class HeiligePferd() : SplashSkillImpl(MH_HEILIGE_PFERD)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) =>
            r += -100 + 1200 + 350 * lv * src.Level / 100 + src.Status.Vit;
    }

    /// <summary>MH_SUMMON_LEGION: hornets of the level's kind for the skill's time, unless that many are already out.</summary>
    public sealed class SummonLegion() : SkillImpl(MH_SUMMON_LEGION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var i = Math.Clamp(lv, 1, 5) - 1;
            var count = map.Units.Count(u => u is Mob md && md.MasterId == src.Id && md.SpecialAi == MobAiType.Legion && md.Data.Id == LegionMobs[i]);
            if (count >= LegionQty[i]) return; // max qty already spawned (SKILL_NOCONSUME_REQ: a homunculus has nothing to consume here)
            var time = UnitSkill.Time(map, SkillId, lv);
            for (var n = 0; n < LegionQty[i]; n++)
            {
                if (MobSummons.Summon(map, src, src.X, src.Y, LegionMobs[i], MobAiType.Legion, time, SkillId, lv) is not { } md) continue;
                StatusChange.ScStart4(map, md, md, ScModeChange, 100, 1, 0, (int)(MobMode.CanAttack | MobMode.Aggressive), 0, 60000);
            }
        }
    }
}

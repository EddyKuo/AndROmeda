// The Sorcerer's spirit skills and the elementals' own skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/mage/summonfirespiritagni.cpp (SO_SUMMON_AGNI / AQUA / VENTUS / TERA through skill_get_elemental_type,
//   skill.cpp:14642-14655), spiritcontrol.cpp (SO_EL_CONTROL), elementalaction.cpp (SO_EL_ACTION), fourspiritanalysis.cpp
//   (SO_EL_ANALYSIS: clif_skill_itemlistwindow, then skill_elementalanalysis skill.cpp:13768-13840 through
//   clif_parse_ItemListWindowSelected clif.cpp:19047-19084), spiritrecovery.cpp (SO_EL_CURE);
//   src/map/skills/elemental/*.cpp: the option pairs (the spirit gets SC_X, its master SC_X_OPTION: pyrotechnic.cpp,
//   heater.cpp, tropic.cpp, aquaplay.cpp, cooler.cpp, coolair.cpp, gust.cpp, blast.cpp, wildstorm.cpp, petrology.cpp,
//   cursedsoil.cpp, upheaval.cpp, circleoffire.cpp, firecloak.cpp, waterscreen.cpp, waterdrop.cpp, windstep.cpp,
//   windcurtain.cpp, solidskin.cpp, stoneshield.cpp), the attacks (firearrow.cpp, iceneedle.cpp, windslasher.cpp,
//   stonehammer.cpp, firebomb.cpp, firewave.cpp, waterscrew.cpp, hurricanerage.cpp, typhoonmissile.cpp, stonerain.cpp,
//   rocklauncher.cpp, tidalweapon.cpp) and the ground units (firemantle.cpp, waterbarrier.cpp, zephyr.cpp, powerofgaia.cpp)
//   with skill_unit_onplace 6524-6531 (Water Barrier / Zephyr / Power of Gaia: not on the elemental), onplace_timer
//   7432-7436 (Zephyr) and 7456-7459 (Fire Mantle);
//   status.cpp: the option values 12198-12256, the spirits' SP upkeep 12257-12287 / 14838-14870 (out of SP: the spirit goes
//   passive and both statuses end), SC_WATER_SCREEN_OPTION heals 1000 HP every 10 s (14872-14875), SC_WATER_BARRIER /
//   SC_ZEPHYR / SC_TIDAL_WEAPON / SC_ROCK_CRUSHER(_ATK) / SC_POWER_OF_GAIA values 12288-12301;
//   status calc: WATK 7356-7357 / 7392-7399, MATK 7452-7457, FLEE 7659-7660 / 7695-7700, DEF 7824-7829, max HP rate
//   3174-3175 / 3226-3233, speed 8116-8119 / 8177-8178, fixed ASPD 8383-8384, sub element 4841-4860, attack element
//   8862-8863; battle.cpp:6214-6234 (bolt / wall bonus damage under the options); skill.cpp:1468-1495 (a normal attack
//   with Wild Storm / Upheaval / Tropic / Chilly Air may cast a level 5 bolt, 25 %).
//   circleoffire.cpp (ratio +200) with battle.cpp:7472-7478 (a melee normal attack on a player under
//   SC_CIRCLE_OF_FIRE_OPTION makes the spirit hit back with EL_CIRCLE_OF_FIRE); waterscreen.cpp (the master's option
//   keeps the spirit's id in val1) with battle.cpp:429-452 (battle_delay_damage: the master takes nothing),
//   7480-7487 (battle_weapon_attack: the spirit takes the hit) and skill.cpp:3163-3166 / 3232-3245 (skill_attack:
//   the same for skills; the reflected-damage branch is not ported, as Devotion's).
// The fourth-job EM_EL_* skills are in ElementalMasterSpirits.cs.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

/// <summary>The elemental sc_type values (status.hpp, SC_CIRCLE_OF_FIRE = 461).</summary>
public static class ElementalSc
{
    public const int CircleOfFire = 461, CircleOfFireOption = 462, FireCloak = 463, FireCloakOption = 464, WaterScreen = 465,
        WaterScreenOption = 466, WaterDrop = 467, WaterDropOption = 468, WaterBarrier = 469, WindStep = 470, WindStepOption = 471,
        WindCurtain = 472, WindCurtainOption = 473, Zephyr = 474, SolidSkin = 475, SolidSkinOption = 476, StoneShield = 477,
        StoneShieldOption = 478, PowerOfGaia = 479, Pyrotechnic = 480, PyrotechnicOption = 481, Heater = 482, HeaterOption = 483,
        Tropic = 484, TropicOption = 485, Aquaplay = 486, AquaplayOption = 487, Cooler = 488, CoolerOption = 489, ChillyAir = 490,
        ChillyAirOption = 491, Gust = 492, GustOption = 493, Blast = 494, BlastOption = 495, WildStorm = 496, WildStormOption = 497,
        Petrology = 498, PetrologyOption = 499, CursedSoil = 500, CursedSoilOption = 501, Upheaval = 502, UpheavalOption = 503,
        TidalWeapon = 504, TidalWeaponOption = 505, RockCrusher = 506, RockCrusherAtk = 507;
}

public static class ElementalSkills
{
    public const int SO_EL_CONTROL = 2456, SO_SUMMON_AGNI = 2457, SO_SUMMON_AQUA = 2458, SO_SUMMON_VENTUS = 2459, SO_SUMMON_TERA = 2460,
        SO_EL_ACTION = 2461, SO_EL_ANALYSIS = 2462, SO_EL_SYMPATHY = 2463, SO_EL_CURE = 2464;
    public const int EL_CIRCLE_OF_FIRE = 8401, EL_FIRE_CLOAK = 8402, EL_FIRE_MANTLE = 8403, EL_WATER_SCREEN = 8404, EL_WATER_DROP = 8405,
        EL_WATER_BARRIER = 8406, EL_WIND_STEP = 8407, EL_WIND_CURTAIN = 8408, EL_ZEPHYR = 8409, EL_SOLID_SKIN = 8410,
        EL_STONE_SHIELD = 8411, EL_POWER_OF_GAIA = 8412, EL_PYROTECHNIC = 8413, EL_HEATER = 8414, EL_TROPIC = 8415,
        EL_AQUAPLAY = 8416, EL_COOLER = 8417, EL_CHILLY_AIR = 8418, EL_GUST = 8419, EL_BLAST = 8420, EL_WILD_STORM = 8421,
        EL_PETROLOGY = 8422, EL_CURSED_SOIL = 8423, EL_UPHEAVAL = 8424, EL_FIRE_ARROW = 8425, EL_FIRE_BOMB = 8426,
        EL_FIRE_BOMB_ATK = 8427, EL_FIRE_WAVE = 8428, EL_FIRE_WAVE_ATK = 8429, EL_ICE_NEEDLE = 8430, EL_WATER_SCREW = 8431,
        EL_WATER_SCREW_ATK = 8432, EL_TIDAL_WEAPON = 8433, EL_WIND_SLASH = 8434, EL_HURRICANE = 8435, EL_HURRICANE_ATK = 8436,
        EL_TYPOON_MIS = 8437, EL_TYPOON_MIS_ATK = 8438, EL_STONE_HAMMER = 8439, EL_ROCK_CRUSHER = 8440,
        EL_ROCK_CRUSHER_ATK = 8441, EL_STONE_RAIN = 8442;
    private const int MG_FROSTDIVER = 15, MG_FIREBOLT = 19, MG_LIGHTNINGBOLT = 20, MG_THUNDERSTORM = 21,
        MG_FIREWALL = 18, WZ_EARTHSPIKE = 90, WZ_HEAVENDRIVE = 91;
    // itemdb.hpp:70-77
    private const int BloodyRed = 990, CrystalBlue = 991, WindOfVerdure = 992, YellowLive = 993, FlameHeart = 994,
        MisticFrozen = 995, RoughWind = 996, GreatNature = 997;

    public static void Register(Action<SkillImpl> add)
    {
        foreach (var id in new[] { SO_SUMMON_AGNI, SO_SUMMON_AQUA, SO_SUMMON_VENTUS, SO_SUMMON_TERA }) add(new Summon(id));
        add(new Control());
        add(new Action());
        add(new Analysis());
        add(new Cure());
        add(new CircleOfFire());
        add(new WaterScreenSkill());
        foreach (var id in new[] { EL_FIRE_CLOAK, EL_WATER_DROP, EL_WIND_STEP, EL_WIND_CURTAIN,
                     EL_SOLID_SKIN, EL_STONE_SHIELD, EL_PYROTECHNIC, EL_HEATER, EL_TROPIC, EL_AQUAPLAY, EL_COOLER, EL_CHILLY_AIR, EL_GUST,
                     EL_BLAST, EL_WILD_STORM, EL_PETROLOGY, EL_CURSED_SOIL, EL_UPHEAVAL })
            add(new OptionPair(id));
        add(new Attack(EL_FIRE_ARROW, 200));
        add(new Attack(EL_ICE_NEEDLE, 400));
        add(new Attack(EL_WIND_SLASH, 100, (map, src, t, lv) =>
            StatusChange.ScStart2(map, src, t, Sc.Bleeding, 25, lv, src.Id, UnitSkill.Time(map, EL_WIND_SLASH, lv))));
        add(new Attack(EL_STONE_HAMMER, 400, (map, src, t, lv) =>
            StatusChange.ScStart1(map, src, t, Sc.Stun, 10 * lv, lv, UnitSkill.Time(map, EL_STONE_HAMMER, lv))));
        add(new SplashChance(EL_FIRE_BOMB, EL_FIRE_BOMB_ATK, 400));
        add(new Ratio(EL_FIRE_BOMB_ATK, 200));
        add(new SplashChance(EL_FIRE_WAVE, EL_FIRE_WAVE_ATK, 1100));
        add(new Ratio(EL_FIRE_WAVE_ATK, 500));
        add(new SplashChance(EL_WATER_SCREW, EL_WATER_SCREW_ATK, 900));
        add(new Ratio(EL_WATER_SCREW_ATK, 900));
        add(new SplashChance(EL_HURRICANE, EL_HURRICANE_ATK, 600));
        add(new Ratio(EL_HURRICANE_ATK, 400));
        add(new SplashChance(EL_TYPOON_MIS, EL_TYPOON_MIS_ATK, 900, (map, src, t, lv) =>
            StatusChange.ScStart1(map, src, t, Sc.Silence, 10 * lv, lv, UnitSkill.Time(map, EL_TYPOON_MIS, lv))));
        add(new Ratio(EL_TYPOON_MIS_ATK, 1100));
        add(new SplashChance(EL_STONE_RAIN, EL_STONE_RAIN, 200));
        add(new RockCrusher());
        add(new Ratio(EL_ROCK_CRUSHER_ATK, 200, (map, src, t, lv) =>
            StatusChange.ScStart1(map, src, t, ElementalSc.RockCrusherAtk, 50, lv, UnitSkill.Time(map, EL_ROCK_CRUSHER, lv))));
        add(new TidalWeapon());
        foreach (var id in new[] { EL_FIRE_MANTLE, EL_WATER_BARRIER, EL_ZEPHYR, EL_POWER_OF_GAIA }) add(new GroundUnit(id));
    }

    // ---- the Sorcerer's skills ----

    /// <summary>SO_SUMMON_*: the old spirit goes, the new one (class by skill and level) comes for Duration1.</summary>
    public sealed class Summon(int id) : SkillImpl(id)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var cls = SkillId switch
            {
                SO_SUMMON_AGNI => ElementalDb.AgniS,
                SO_SUMMON_AQUA => ElementalDb.AquaS,
                SO_SUMMON_VENTUS => ElementalDb.VentusS,
                _ => ElementalDb.TeraS,
            } + lv - 1;
            if (sd.Elem is { } old) ElementalPort.Delete(map, old);
            if (!ElementalPort.Create(map, sd, cls, UnitSkill.Time(map, SkillId, lv)))
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>SO_EL_CONTROL: level 1-3 sets passive / assist / aggressive, level 4 dismisses the spirit.</summary>
    public sealed class Control() : SkillImpl(SO_EL_CONTROL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd || sd.Elem is not { } ed) return;
            if (lv == 4)
            {
                ElementalPort.Delete(map, ed);
                return;
            }
            var mode = lv switch { 2 => Elemental.ModeAssist, 3 => Elemental.ModeAggressive, _ => Elemental.ModePassive };
            if (!ElementalPort.ChangeMode(map, ed, mode))
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>SO_EL_ACTION: the spirit uses its aggressive skill on the target; the skill is blocked 3 / 6 / 9 s by spirit size.</summary>
    public sealed class Action() : SkillImpl(SO_EL_ACTION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd || sd.Elem is not { } ed) return;
            var duration = ed.Db.Id switch
            {
                ElementalDb.AgniM or ElementalDb.AquaM or ElementalDb.VentusM or ElementalDb.TeraM => 6000,
                ElementalDb.AgniL or ElementalDb.AquaL or ElementalDb.VentusL or ElementalDb.TeraL => 9000,
                _ => 3000,
            };
            sd.SkillState.SkillIdOld = SkillId;
            ElementalPort.Action(map, ed, target, tick);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.BlockStart(sd, SkillId, duration, tick);
        }
    }

    /// <summary>SO_EL_ANALYSIS: opens the item list window (level 1 pure to rough, level 2 rough to pure).</summary>
    public sealed class Analysis() : SkillImpl(SO_EL_ANALYSIS)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            OpenItemListWindow(sd, SkillId, lv);
        }
    }

    /// <summary>SO_EL_CURE: the Sorcerer pays 10 % of their HP and SP and the spirit gets them.</summary>
    public sealed class Cure() : SkillImpl(SO_EL_CURE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd || sd.Elem is not { } ed) return;
            var hp = sd.Character.Hp * 10 / 100;
            var sp = sd.Character.Sp * 10 / 100;
            if (!StatusChange.Charge(map, sd, hp, sp))
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            ElementalPort.HealBy(ed, hp, sp);
            UnitSkill.NoDamage(map, src, ed, SkillId, lv);
        }
    }

    /// <summary>clif_skill_itemlistwindow: ZC_ITEMLISTWIN_OPEN (GN_CHANGEMATERIAL sends 0).</summary>
    public static void OpenItemListWindow(Player sd, int skillId, int lv)
    {
        sd.SkillState.MenuSkillId = skillId;
        sd.SkillState.MenuSkillVal = lv;
        sd.Send(new ZcItemlistwinOpen { Type = (uint)(skillId == GeneticSkills.GN_CHANGEMATERIAL ? 0 : lv) });
    }

    /// <summary>clif_parse_ItemListWindowSelected (CZ_ITEMLISTWIN_RES). action 0 = cancel.</summary>
    public static void ItemListWindowSelected(MapInstance map, Player sd, int type, int action, IReadOnlyList<(int Index, int Amount)> items)
    {
        var st = sd.SkillState;
        if (Trade.IsTrading(sd)) return;
        if (action == 0 || items.Count == 0 || st.MenuSkillId is not (SO_EL_ANALYSIS or GeneticSkills.GN_CHANGEMATERIAL))
        {
            st.MenuSkillId = st.MenuSkillVal = 0;
            return;
        }
        switch (type)
        {
            case 0: GeneticSkills.ChangeMaterial(map, sd, items); break;
            case 1 or 2: ElementalAnalysis(map, sd, type, items); break;
        }
        st.MenuSkillId = st.MenuSkillVal = 0;
    }

    /// <summary>skill_elementalanalysis: level 1 turns one pure stone into 5-9 rough ones, level 2 ten rough into one pure (25 % fail).</summary>
    public static void ElementalAnalysis(MapInstance map, Player sd, int lv, IReadOnlyList<(int Index, int Amount)> items)
    {
        var data = map.Data!;
        foreach (var (clientIndex, amount) in items)
        {
            var idx = clientIndex - 2;
            var del = amount;
            if (lv == 2) del -= del % 10;
            var add = lv == 1 ? del * (5 + map.Random.Next(5)) : del / 10;
            var it = sd.Inventory.FirstOrDefault(i => i.Index == idx);
            if (it is null || it.NameId <= 0 || del > it.Amount)
            {
                UnitSkill.Fail(sd, SO_EL_ANALYSIS);
                return;
            }
            var product = it.NameId switch
            {
                FlameHeart => BloodyRed, MisticFrozen => CrystalBlue, RoughWind => WindOfVerdure, GreatNature => YellowLive,
                BloodyRed => FlameHeart, CrystalBlue => MisticFrozen, WindOfVerdure => RoughWind, YellowLive => GreatNature,
                _ => 0,
            };
            if (product == 0 || !InventoryOps.Delete(sd, data, idx, del))
            {
                UnitSkill.Fail(sd, SO_EL_ANALYSIS);
                return;
            }
            if (lv == 2 && map.Random.Next(100) < 25)
            {
                UnitSkill.Fail(sd, SO_EL_ANALYSIS);
                return;
            }
            if (add <= 0 || data.Items.Get(product) is not { } d) continue;
            var tmp = new InventoryItem { NameId = product, Amount = add, Identify = true };
            var res = InventoryOps.Add(sd, data, tmp, add);
            if (res != AddItemResult.Success) sd.Send(InventoryOps.PickupAck(tmp, d, add, (byte)res));
        }
    }

    // ---- the spirits' skills ----

    /// <summary>The option pairs: the spirit gets SC_X (skill Status - 1), the target (its master) SC_X_OPTION.</summary>
    public class OptionPair(int id) : SkillImpl(id)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Elemental) return;
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            if (type < 0) return;
            var type2 = type - 1;
            if (src.Sc.Has(type2) || target.Sc.Has(type))
            {
                // rathena ends (src, type) and (target, type2): neither is running, so a recast does nothing (kept as is)
                StatusChange.End(map, src, type);
                StatusChange.End(map, target, type2);
                return;
            }
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
            UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, SkillId, lv, DamageType.Single);
            var time = UnitSkill.Time(map, SkillId, lv);
            StatusChange.ScStart1(map, src, src, type2, 100, lv, time);
            StatusChange.ScStart1(map, src, target, type, 100, lv, time);
        }
    }

    /// <summary>EL_CIRCLE_OF_FIRE (circleoffire.cpp:13-15): the option pair, and +200 when it hits back.</summary>
    public sealed class CircleOfFire() : OptionPair(EL_CIRCLE_OF_FIRE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 200;
    }

    /// <summary>EL_WATER_SCREEN (waterscreen.cpp:13-33): the master's SC_WATER_SCREEN_OPTION keeps the spirit's id
    /// (val1); a recast ends both statuses.</summary>
    public sealed class WaterScreenSkill() : SkillImpl(EL_WATER_SCREEN)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Elemental) return;
            const int type = ElementalSc.WaterScreenOption, type2 = ElementalSc.WaterScreen;
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
            if (src.Sc.Has(type2) || target.Sc.Has(type))
            {
                StatusChange.End(map, target, type);
                StatusChange.End(map, src, type2);
                return;
            }
            UnitSkill.Damage(map, src, src, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, SkillId, lv, DamageType.Single); // this does not heal at the end
            var time = UnitSkill.Time(map, SkillId, lv);
            StatusChange.ScStart1(map, src, src, type2, 100, lv, time);
            StatusChange.ScStart1(map, src, target, type, 100, src.Id, time);
        }
    }

    /// <summary>The spirit under the target's SC_WATER_SCREEN_OPTION (battle.cpp:429-430 map_id2bl(val1)), if any.</summary>
    public static Unit? WaterScreenHolder(MapInstance map, Unit target) =>
        target.Sc.Empty || target.Sc.Get(ElementalSc.WaterScreenOption) is not { Val1: not 0 } sce ? null : map.Find(sce.Val1);

    /// <summary>battle_weapon_attack (battle.cpp:7472-7487) after the hit: Circle of Fire hits a melee attacker back, the
    /// Water Screen spirit takes the damage.</summary>
    public static void AfterWeaponHit(MapInstance map, Unit src, Unit target, long damage, int div, int wdFlag, long tick)
    {
        if (target.Sc.Empty) return;
        if (target is Player { Elem: { } ed } && (wdFlag & BfShort) != 0 && target.Sc.Get(ElementalSc.CircleOfFireOption) is { } cof)
        {
            UnitSkill.Damage(map, ed, target, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, EL_CIRCLE_OF_FIRE, cof.Val1, DamageType.Single);
            SkillAttack.Attack(map, BattleFlagType.Weapon, ed, ed, src, EL_CIRCLE_OF_FIRE, cof.Val1, tick, wdFlag);
        }
        if (target.Sc.Has(ElementalSc.WaterScreenOption) && WaterScreenHolder(map, target) is { IsDead: false } eBl)
        {
            Combat.ClifDamage(map, eBl, eBl, tick, 0, 0, damage, div, DamageType.Normal, 0, false);
            Combat.StatusDamage(map, src, eBl, damage, 0); // battle_fix_damage(src, e_bl, damage, 0, EL_WATER_SCREEN)
        }
    }

    /// <summary>skill_attack (skill.cpp:3232-3245): the Water Screen spirit takes a skill's damage.</summary>
    public static void AfterSkillHit(MapInstance map, Unit src, Unit bl, long damage, int div, int skillId, long tick)
    {
        if (!bl.Sc.Has(ElementalSc.WaterScreenOption) || WaterScreenHolder(map, bl) is not { } eBl) return;
        var hit = (DamageType)(map.Data!.Skills.Get(skillId)?.Hit ?? (int)DamageType.Single); // skill_get_hit
        UnitSkill.Damage(map, eBl, eBl, tick, 0, 0, damage, div, skillId, -1, hit);
        Combat.StatusDamage(map, src, eBl, damage, 0);
    }

    /// <summary>A skill that only adds to the skill ratio (the _ATK follow-ups).</summary>
    public class Ratio(int id, int add, Action<MapInstance, Unit, Unit, int>? effect = null) : SkillImpl(id)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += add;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            effect?.Invoke(map, src, target, lv);
    }

    /// <summary>Fire Arrow, Ice Needle, Wind Slasher, Stone Hammer: show the cast on the master and hit the target.</summary>
    public sealed class Attack(int id, int add, Action<MapInstance, Unit, Unit, int>? effect = null) : Ratio(id, add, effect)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, Master(src), SkillId, lv);
            UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, SkillId, lv, DamageType.Single);
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>Fire Bomb, Fire Wave, Water Screw, Hurricane Rage, Typhoon Missile, Stone Rain: 30 % the _ATK skill on the area, else the target.</summary>
    public sealed class SplashChance(int id, int atkId, int add, Action<MapInstance, Unit, Unit, int>? effect = null) : Ratio(id, add, effect)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var data = map.Data!;
            if ((flag & 1) != 0)
            {
                SkillAttack.Attack(map, SkillAttack.TypeOf(data.Skills.Get(atkId)!), src, src, target, atkId, lv, tick, flag);
                return;
            }
            var splash = data.Skills.Get(SkillId)!.GetSplash(lv);
            UnitSkill.NoDamage(map, src, Master(src), SkillId, lv);
            UnitSkill.Damage(map, src, SkillId == EL_STONE_RAIN ? src : target, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1,
                SkillId, lv, DamageType.Single);
            if (map.Random.Next(100) < 30)
            {
                var f = flag | SkillFlag.BctEnemy | 1;
                SkillAttack.ForEachInRange(map, target, splash, src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f));
            }
            else SkillAttack.Attack(map, SkillAttack.TypeOf(data.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>EL_ROCK_CRUSHER: 50 % a magic hit, else EL_ROCK_CRUSHER_ATK as a weapon hit.</summary>
    public sealed class RockCrusher() : Ratio(EL_ROCK_CRUSHER, 700, (map, src, t, lv) =>
        StatusChange.ScStart1(map, src, t, ElementalSc.RockCrusher, 50, lv, UnitSkill.Time(map, EL_ROCK_CRUSHER, lv)))
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, Master(src), SkillId, lv);
            UnitSkill.Damage(map, src, src, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, SkillId, lv, DamageType.Single);
            if (map.Random.Next(100) < 50) SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
            else SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, EL_ROCK_CRUSHER_ATK, lv, tick, flag);
        }
    }

    /// <summary>EL_TIDAL_WEAPON: 50 % an attack, else SC_TIDAL_WEAPON on the spirit and SC_TIDAL_WEAPON_OPTION on its master.</summary>
    public sealed class TidalWeapon() : Ratio(EL_TIDAL_WEAPON, 1400)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Elemental ele) return;
            var master = ele.Owner;
            UnitSkill.NoDamage(map, src, master, SkillId, lv);
            UnitSkill.Damage(map, src, src, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, SkillId, lv, DamageType.Single);
            if (src.Sc.Has(ElementalSc.TidalWeapon) || target.Sc.Has(ElementalSc.TidalWeaponOption))
            {
                StatusChange.End(map, master, ElementalSc.TidalWeaponOption);
                StatusChange.End(map, src, ElementalSc.TidalWeapon);
            }
            if (map.Random.Next(100) < 50)
                SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
            else
            {
                var time = UnitSkill.Time(map, SkillId, lv);
                StatusChange.ScStart1(map, src, src, ElementalSc.TidalWeapon, 100, lv, time);
                if (master.Map == map) StatusChange.ScStart1(map, src, master, ElementalSc.TidalWeaponOption, 100, ele.Id, time);
            }
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
        }
    }

    /// <summary>Fire Mantle, Water Barrier, Zephyr, Power of Gaia: a unit on the target's cell.</summary>
    public sealed class GroundUnit(int id) : SkillImpl(id)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, SkillId, lv, DamageType.Single);
            SkillUnits.Place(map, src, SkillId, lv, target.X, target.Y, tick);
        }
    }

    private static Unit Master(Unit src) => src is Companion c ? c.Owner : src;

    /// <summary>skill_unit_onplace / onplace_timer for the spirits' units.</summary>
    public static bool OnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick)
    {
        switch (g.SkillId)
        {
            case EL_WATER_BARRIER or EL_POWER_OF_GAIA or EL_ZEPHYR:
            {
                if (bl.Id == ss.Id) return true; // not on the elemental
                var type = map.Data!.Skills.Get(g.SkillId)?.Sc ?? -1;
                if (type < 0) return true;
                if (g.SkillId == EL_ZEPHYR)
                {
                    if (SkillUnits.Hit(map, g, bl, tick)) StatusChange.ScStart1(map, ss, bl, type, 100, g.SkillLv, g.Interval);
                }
                else if (!bl.Sc.Has(type)) StatusChange.ScStart1(map, ss, bl, type, 100, g.SkillLv, g.Limit);
                return true;
            }
            case EL_FIRE_MANTLE:
                if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !SkillUnits.Hit(map, g, bl, tick)) return true;
                SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
                return true;
        }
        return false;
    }

    // ---- status hooks ----

    /// <summary>status_change_start values (status.cpp:12198-12301).</summary>
    public static void StartValues(int type, ref int val2, ref int val3, ref int tickTime)
    {
        switch (type)
        {
            case ElementalSc.PyrotechnicOption: val2 = 60; break;
            case ElementalSc.HeaterOption: val2 = 120; val3 = EleFire; break;
            case ElementalSc.TropicOption: val2 = 180; val3 = MG_FIREBOLT; break;
            case ElementalSc.AquaplayOption: val2 = 40; break;
            case ElementalSc.CoolerOption: val2 = 80; val3 = EleWater; break;
            case ElementalSc.ChillyAirOption: val2 = 120; val3 = MG_COLDBOLT; break;
            case ElementalSc.WindStepOption: val2 = 50; break;
            case ElementalSc.BlastOption: val2 = 20; val3 = EleWind; break;
            case ElementalSc.WildStormOption: val2 = MG_LIGHTNINGBOLT; break;
            case ElementalSc.PetrologyOption: val2 = 5; val3 = 50; break;
            case ElementalSc.SolidSkinOption: val2 = 33; break;
            case ElementalSc.CursedSoilOption: val2 = 10; val3 = EleEarth; break;
            case ElementalSc.UpheavalOption: val2 = 15; val3 = WZ_EARTHSPIKE; break;
            case ElementalSc.CircleOfFireOption: val2 = 300; break;
            case ElementalSc.WaterScreenOption: tickTime = 10000; break;
            case ElementalSc.FireCloakOption or ElementalSc.WaterDropOption or ElementalSc.WindCurtainOption or ElementalSc.StoneShieldOption:
                val2 = 100;
                break;
            case ElementalSc.WaterBarrier: val2 = 30; break;
            case ElementalSc.Zephyr: val2 = 25; break;
            case ElementalSc.TidalWeapon: val2 = 20; break;
            case ElementalSc.RockCrusher or ElementalSc.RockCrusherAtk or ElementalSc.PowerOfGaia: val2 = 33; val3 = 20; break;
            default:
                if (ElementalMasterSpirits.StartValues(type, ref val3)) break; // the technic options (status.cpp:12935-12949)
                if (Upkeep(type) is var (sp, every))
                {
                    val2 = sp;
                    val3 = every;
                    tickTime = every;
                }
                break;
        }
    }

    /// <summary>The spirits' own statuses: (SP each time, every ms).</summary>
    private static (int Sp, int Every)? Upkeep(int type) => type switch
    {
        ElementalSc.Tropic or ElementalSc.ChillyAir or ElementalSc.WildStorm or ElementalSc.Upheaval => (30, 10000),
        ElementalSc.Heater or ElementalSc.Cooler or ElementalSc.Blast or ElementalSc.CursedSoil => (20, 10000),
        ElementalSc.Pyrotechnic or ElementalSc.Aquaplay or ElementalSc.Gust or ElementalSc.Petrology => (10, 10000),
        ElementalSc.CircleOfFire or ElementalSc.FireCloak or ElementalSc.WaterDrop or ElementalSc.WaterScreen
            or ElementalSc.WindCurtain or ElementalSc.WindStep or ElementalSc.StoneShield or ElementalSc.SolidSkin => (5, 1000),
        _ => ElementalMasterSpirits.Upkeep(type), // the fourth-job spirits (status.cpp:12921-12934, 14853-14870)
    };

    /// <summary>status_change_timer: the spirits pay SP; SC_WATER_SCREEN_OPTION heals 1000 HP.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == ElementalSc.WaterScreenOption)
        {
            SkillHelpers.Heal(map, bl, 1000, 0);
            return 10000;
        }
        if (Upkeep(e.Type) is null) return null;
        if (bl is Elemental ed)
        {
            if (ed.Sp < e.Val2)
            {
                ElementalPort.ChangeMode(map, ed, Elemental.ModePassive);
                if (ed.Owner.Map == map) StatusChange.End(map, ed.Owner, e.Type + 1);
                return 0;
            }
            ed.Sp -= e.Val2;
            ElementalPort.Heal(ed, false, true);
        }
        return e.Val3;
    }

    // ---- status calc on the master ----

    public static int Watk(StatusChanges sc) =>
        -(sc.Get(ElementalSc.WaterBarrier)?.Val2 ?? 0) + (sc.Get(ElementalSc.PyrotechnicOption)?.Val2 ?? 0)
        + (sc.Get(ElementalSc.HeaterOption)?.Val2 ?? 0) + (sc.Get(ElementalSc.TropicOption)?.Val2 ?? 0);

    /// <summary>The percent WATK of SC_TIDAL_WEAPON (status.cpp:7398-7399).</summary>
    public static int WatkRate(StatusChanges sc) => sc.Get(ElementalSc.TidalWeapon)?.Val2 ?? 0;

    public static int Matk(StatusChanges sc) =>
        (sc.Get(ElementalSc.AquaplayOption)?.Val2 ?? 0) + (sc.Get(ElementalSc.ChillyAirOption)?.Val2 ?? 0)
        + (sc.Get(ElementalSc.CoolerOption)?.Val2 ?? 0);

    /// <summary>DEF and FLEE changes (status_calc_def / status_calc_flee).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(ElementalSc.WaterBarrier) is { } wb) s.Flee -= wb.Val2;
        if (sc.Get(ElementalSc.WindStepOption) is { } ws) s.Flee += s.Flee * ws.Val2 / 100;
        if (sc.Get(ElementalSc.Zephyr) is { } z) s.Flee += z.Val2;
        if (sc.Get(ElementalSc.SolidSkinOption) is { } ss) s.Def += s.Def * ss.Val2 / 100;
        if (sc.Get(ElementalSc.RockCrusher) is { } rc) s.Def -= s.Def * rc.Val2 / 100;
        if (sc.Get(ElementalSc.PowerOfGaia) is { } pg) s.Def += s.Def * pg.Val2 / 100;
    }

    /// <summary>status_get_hpbonus STATUS_BONUS_FIX (status.cpp:3174-3175): SC_SOLID_SKIN_OPTION gives 2000 max HP.</summary>
    public static int MaxHpFix(StatusChanges sc) => sc.Has(ElementalSc.SolidSkinOption) ? 2000 : 0;

    /// <summary>status_get_hpbonus STATUS_BONUS_RATE (status.cpp:3226-3233).</summary>
    public static int MaxHpRate(StatusChanges sc) =>
        (sc.Get(ElementalSc.PetrologyOption)?.Val2 ?? 0)
        + (sc.Get(ElementalSc.PowerOfGaia)?.Val3 ?? 0) + (sc.Get(ElementalSc.CursedSoilOption)?.Val2 ?? 0)
        + (sc.Get(ElementalSc.UpheavalOption)?.Val2 ?? 0);

    /// <summary>status_calc_speed: the haste of SC_WIND_STEP_OPTION, the slow of SC_ROCK_CRUSHER_ATK / SC_POWER_OF_GAIA.</summary>
    public static int Haste(StatusChanges sc) => sc.Get(ElementalSc.WindStepOption)?.Val2 ?? 0;

    public static int Slow(StatusChanges sc) =>
        Math.Max(sc.Get(ElementalSc.RockCrusherAtk)?.Val2 ?? 0, sc.Get(ElementalSc.PowerOfGaia)?.Val2 ?? 0);

    /// <summary>status_calc_fix_aspd: +5 ASPD (amotion - 50) with Gust, Blast or Wild Storm.</summary>
    /// <summary>skill_castfix_sc (skill.cpp:10358-10359): the wind options take 1 s off the fixed cast time.</summary>
    public static int FixedCast(StatusChanges sc) =>
        sc.Has(ElementalSc.GustOption) || sc.Has(ElementalSc.BlastOption) || sc.Has(ElementalSc.WildStormOption) ? -1000 : 0;

    public static int FixAspd(StatusChanges sc) =>
        sc.Has(ElementalSc.GustOption) || sc.Has(ElementalSc.BlastOption) || sc.Has(ElementalSc.WildStormOption) ? 50 : 0;

    /// <summary>status_calc_attack_element (status.cpp:8862-8863): water with Tidal Weapon; -1 = none.</summary>
    public static int AttackElement(StatusChanges sc) =>
        sc.Has(ElementalSc.TidalWeaponOption) || sc.Has(ElementalSc.TidalWeapon) ? EleWater : -1;

    /// <summary>status_calc_pc_ sub element (status.cpp:4841-4860).</summary>
    public static void SubEle(StatusChanges sc, int[] subEle)
    {
        void Pair(int type, int plus, int minus)
        {
            if (sc.Get(type) is not { } e) return;
            subEle[plus] += e.Val2;
            subEle[minus] -= e.Val2;
        }
        Pair(ElementalSc.FireCloakOption, EleFire, EleWater);
        Pair(ElementalSc.WaterDropOption, EleWater, EleWind);
        Pair(ElementalSc.WindCurtainOption, EleWind, EleEarth);
        Pair(ElementalSc.StoneShieldOption, EleEarth, EleFire);
        ElementalMasterSpirits.SubEle(sc, subEle); // the fourth-job armor options (status.cpp:4913-4932)
    }

    /// <summary>battle.cpp:6214-6234: the bolts and walls hit harder under the matching option.</summary>
    public static long BoltBonus(BattleUnit src, int skillId)
    {
        var sc = src.Unit?.Sc;
        if (sc is null || sc.Empty) return 0;
        var has = skillId switch
        {
            MG_LIGHTNINGBOLT or MG_THUNDERSTORM => sc.Has(ElementalSc.GustOption),
            MG_FIREBOLT or MG_FIREWALL => sc.Has(ElementalSc.PyrotechnicOption),
            MG_COLDBOLT or MG_FROSTDIVER => sc.Has(ElementalSc.AquaplayOption),
            WZ_EARTHSPIKE or WZ_HEAVENDRIVE => sc.Has(ElementalSc.PetrologyOption),
            _ => false,
        };
        return has ? 6 + src.Status.Int / 4 + Math.Max(src.Status.Dex - 10, 0) / 30 : 0;
    }

    /// <summary>skill_additional_effect (skill.cpp:1468-1495): a normal attack may cast a level 5 bolt with a spirit's option.</summary>
    public static void AfterNormalAttack(MapInstance map, Unit src, Unit target, long tick)
    {
        if (src is not Player sd || sd.Elem is null || src.Sc.Empty || target.IsDead) return;
        var skill = src.Sc.Get(ElementalSc.WildStormOption)?.Val2 ?? src.Sc.Get(ElementalSc.UpheavalOption)?.Val3
            ?? src.Sc.Get(ElementalSc.TropicOption)?.Val3 ?? src.Sc.Get(ElementalSc.ChillyAirOption)?.Val3 ?? 0;
        if (skill == 0 || map.Random.Next(100) >= 25) return;
        UnitSkill.CastEndDamageId(map, src, target, skill, 5, tick, 0);
        if (map.Data?.Skills.Get(skill) is { } s)
            src.CanActTick = Math.Max(src.CanActTick, tick + UnitSkill.DelayFix(map.Data, src, s, 5));
    }
}

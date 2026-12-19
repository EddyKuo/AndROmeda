// The fourth-job spirits' own skills (Ardor, Diluvio, Procella, Terremotus, Serpens: EM_EL_*). Ported from rathena
// (commit 1c33058), GPL-3.0:
//   src/map/skills/elemental/flametechnic.cpp, flamearmor.cpp, coldforce.cpp, crystalarmor.cpp, gracebreeze.cpp,
//   eyesofstorm.cpp, earthcare.cpp, strongprotection.cpp, deeppoisoning.cpp, poisonshield.cpp (the option pairs: the spirit
//   gets SC_X = skill Status - 1, the target (its master) SC_X_OPTION; a recast ends (src, type) and (target, type2) like the
//   old spirits, so it only toggles off through the SP upkeep); flamerock.cpp, ageofice.cpp, stormwind.cpp, avalanche.cpp,
//   deadlypoison.cpp (SkillImplRecursiveDamageSplash with clif_skill_nodamage on the target first, ratio + master level %);
//   status.cpp: the start values 12921-12949 (val2 += 10 SP, val3 += 10000 ms upkeep; the technic options keep the element
//   in val3), the upkeep 14853-14870 (shared with the old spirits in ElementalSkills.Tick), the armor options' sub element
//   4913-4932 and defence element 8774-8783 / 8822-8823;
//   battle.cpp:7745-7755 with battle_autocast_elembuff_skill 7116-7128 (a normal attack under a technic option casts a bolt,
//   7 % each, the level the player knows or 1, paying its SP).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

/// <summary>The fourth-job spirit sc_type values (status.hpp, SC_FLAMETECHNIC = 865).</summary>
public static class ElementalMasterSpiritSc
{
    public const int FlameTechnic = 865, FlameTechnicOption = 866, FlameArmor = 867, FlameArmorOption = 868, ColdForce = 869,
        ColdForceOption = 870, CrystalArmor = 871, CrystalArmorOption = 872, GraceBreeze = 873, GraceBreezeOption = 874,
        EyesOfStorm = 875, EyesOfStormOption = 876, EarthCare = 877, EarthCareOption = 878, StrongProtection = 879,
        StrongProtectionOption = 880, DeepPoisoning = 881, DeepPoisoningOption = 882, PoisonShield = 883, PoisonShieldOption = 884;
}

public static class ElementalMasterSpirits
{
    public const int EM_EL_FLAMETECHNIC = 8443, EM_EL_FLAMEARMOR = 8444, EM_EL_FLAMEROCK = 8445, EM_EL_COLD_FORCE = 8446,
        EM_EL_CRYSTAL_ARMOR = 8447, EM_EL_AGE_OF_ICE = 8448, EM_EL_GRACE_BREEZE = 8449, EM_EL_EYES_OF_STORM = 8450,
        EM_EL_STORM_WIND = 8451, EM_EL_EARTH_CARE = 8452, EM_EL_STRONG_PROTECTION = 8453, EM_EL_AVALANCHE = 8454,
        EM_EL_DEEP_POISONING = 8455, EM_EL_POISON_SHIELD = 8456, EM_EL_DEADLY_POISON = 8457;
    private const int MG_FIREBOLT = 19, MG_LIGHTNINGBOLT = 20, WZ_EARTHSPIKE = 90, SO_POISON_BUSTER = 2448;

    public static void Register(Action<SkillImpl> add)
    {
        foreach (var id in new[] { EM_EL_FLAMETECHNIC, EM_EL_FLAMEARMOR, EM_EL_COLD_FORCE, EM_EL_CRYSTAL_ARMOR, EM_EL_GRACE_BREEZE,
                     EM_EL_EYES_OF_STORM, EM_EL_EARTH_CARE, EM_EL_STRONG_PROTECTION, EM_EL_DEEP_POISONING, EM_EL_POISON_SHIELD })
            add(new OptionPair(id));
        add(new SpiritSplash(EM_EL_FLAMEROCK, 2400));
        add(new SpiritSplash(EM_EL_AGE_OF_ICE, 3700));
        add(new SpiritSplash(EM_EL_STORM_WIND, 2600));
        add(new SpiritSplash(EM_EL_AVALANCHE, 450));
        add(new SpiritSplash(EM_EL_DEADLY_POISON, 700));
    }

    /// <summary>flametechnic.cpp and the nine like it: the spirit gets SC_X, the target SC_X_OPTION.</summary>
    public sealed class OptionPair(int id) : SkillImpl(id)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Elemental) return;
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            if (type < 0) return;
            var type2 = type - 1;
            if (src.Sc.Has(type2) || target.Sc.Has(type))
            {
                // status_change_end(src, type) / (target, type2), as written: neither is running, so a recast does nothing
                StatusChange.End(map, src, type);
                StatusChange.End(map, target, type2);
                return;
            }
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
            var time = UnitSkill.Time(map, SkillId, lv);
            StatusChange.ScStart1(map, src, src, type2, 100, lv, time);
            StatusChange.ScStart1(map, src, target, type, 100, lv, time);
        }
    }

    /// <summary>flamerock.cpp and the four like it: the splash attack, + the master's base level percent of the ratio.</summary>
    public sealed class SpiritSplash(int id, int ratio) : SplashSkillImpl(id)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int baseRatio, int mflag)
        {
            baseRatio += -100 + ratio;
            if (src.Unit is Elemental ed) baseRatio += baseRatio * ed.Owner.Character.BaseLevel / 100;
        }

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    // ---- status hooks ----

    private static bool IsSpiritSide(int type) => type is >= ElementalMasterSpiritSc.FlameTechnic and <= ElementalMasterSpiritSc.PoisonShieldOption
        && (type - ElementalMasterSpiritSc.FlameTechnic) % 2 == 0;

    /// <summary>The spirit's own statuses pay 10 SP every 10 s (status.cpp:12921-12934).</summary>
    public static (int Sp, int Every)? Upkeep(int type) => IsSpiritSide(type) ? (10, 10000) : null;

    /// <summary>status_change_start for the technic options (status.cpp:12935-12949): val3 = the element.</summary>
    public static bool StartValues(int type, ref int val3)
    {
        int? ele = type switch
        {
            ElementalMasterSpiritSc.FlameTechnicOption => EleFire,
            ElementalMasterSpiritSc.ColdForceOption => EleWater,
            ElementalMasterSpiritSc.GraceBreezeOption => EleWind,
            ElementalMasterSpiritSc.EarthCareOption => EleEarth,
            ElementalMasterSpiritSc.DeepPoisoningOption => ElePoison,
            _ => null,
        };
        if (ele is null) return false;
        val3 = ele.Value;
        return true;
    }

    /// <summary>status_calc_pc_ (status.cpp:4913-4932): the armor options resist their element 100 % and take 30 % more of one.</summary>
    public static void SubEle(StatusChanges sc, int[] subEle)
    {
        void Pair(int type, int plus, int minus)
        {
            if (!sc.Has(type)) return;
            subEle[plus] += 100;
            subEle[minus] -= 30;
        }
        Pair(ElementalMasterSpiritSc.FlameArmorOption, EleFire, EleWater);
        Pair(ElementalMasterSpiritSc.CrystalArmorOption, EleWater, EleWind);
        Pair(ElementalMasterSpiritSc.EyesOfStormOption, EleWind, EleEarth);
        Pair(ElementalMasterSpiritSc.StrongProtectionOption, EleEarth, EleFire);
        Pair(ElementalMasterSpiritSc.PoisonShieldOption, ElePoison, EleHoly);
    }

    /// <summary>status_calc_element (status.cpp:8774-8775): Crystal Armor counts as SC_FREEZE.</summary>
    public static bool WaterArmor(StatusChanges sc) => sc.Has(ElementalMasterSpiritSc.CrystalArmorOption);

    /// <summary>status_calc_element (status.cpp:8776-8777): Strong Protection counts as SC_STONE.</summary>
    public static bool EarthArmor(StatusChanges sc) => sc.Has(ElementalMasterSpiritSc.StrongProtectionOption);

    /// <summary>status_calc_element (status.cpp:8778-8783) after Freeze / Stone: -1 = none. The element level of every armor
    /// option is 1 (8822-8823).</summary>
    public static int DefElement(StatusChanges sc)
    {
        if (sc.Empty) return -1;
        if (sc.Has(ElementalMasterSpiritSc.FlameArmorOption)) return EleFire;
        if (sc.Has(ElementalMasterSpiritSc.EyesOfStormOption)) return EleWind;
        if (sc.Has(ElementalMasterSpiritSc.PoisonShieldOption)) return ElePoison;
        return -1;
    }

    /// <summary>battle_weapon_attack (battle.cpp:7745-7755): each technic option may cast its bolt (7 %).</summary>
    public static void AfterWeaponHit(MapInstance map, Unit src, Unit target, long tick)
    {
        if (src is not Player sd || sd.Sc.Empty) return;
        (int Type, int Skill)[] buffs =
        [
            (ElementalMasterSpiritSc.FlameTechnicOption, MG_FIREBOLT), (ElementalMasterSpiritSc.ColdForceOption, MG_COLDBOLT),
            (ElementalMasterSpiritSc.GraceBreezeOption, MG_LIGHTNINGBOLT), (ElementalMasterSpiritSc.EarthCareOption, WZ_EARTHSPIKE),
            (ElementalMasterSpiritSc.DeepPoisoningOption, SO_POISON_BUSTER),
        ];
        foreach (var (type, skill) in buffs)
            if (sd.Sc.Has(type) && map.Random.Next(100) < 7) ElemBuffSkill(map, sd, target, skill, tick);
    }

    /// <summary>battle_autocast_elembuff_skill (battle.cpp:7116-7128).</summary>
    private static void ElemBuffSkill(MapInstance map, Player sd, Unit target, int skillId, long tick)
    {
        var lv = Math.Max(1, SkillTree.Check(sd, skillId));
        if (map.Data!.Skills.Get(skillId) is not { } s) return;
        if (!StatusChange.Charge(map, sd, 0, SkillData.At(s.Require.Sp, lv))) return;
        UnitSkill.CastEndDamageId(map, sd, target, skillId, lv, tick, 0);
        ThirdJobExtras.AutocastAfter(map, sd, skillId, lv, tick);
    }
}

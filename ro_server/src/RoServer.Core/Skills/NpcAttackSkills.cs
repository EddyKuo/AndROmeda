// Monster (NPC_*) damage skills, part 1: the single-target weapon / magic attacks, the breaths, the drains and the
// self-centred splashes. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/npc/skill_factory_npc.cpp (the class each skill id maps to) and the per-skill files named on each class
//   below (src/map/skills/npc/<file>.cpp); src/map/skills/other/skill_factory_other.cpp:119-120 (ITM_TOMAHAWK);
//   src/map/battle.cpp: is_attack_critical 3022 (NPC_CRITICALSLASH always crits), battle_calc_magic_attack 5927-5929
//     (NPC_DARKBREATH: a share of the target's HP) and 5936-5963 (NPC_EARTHQUAKE: ATK based, split between the targets),
//     battle_weapon_attack 7306-7310 (SC_MAGICALATTACK turns normal attacks into NPC_MAGICALATTACK);
//   src/map/skill.cpp: skill_attack 2990-3000 (NPC_SELFDESTRUCTION / NPC_CRITICALSLASH show a normal attack; Self
//     Destruction has no delay and a player's pushes 10 cells), 3014-3022 (NPC_COMET multi hit), 3030-3054
//     (NPC_EARTHQUAKE / NPC_DARKPIERCING splash packets), skill_attack_area 10974-10980 (the breaths keep their animation);
//   src/map/status.cpp status_percent_change 1905-1970 (the SP part of Mental Breaker / Wide Soul Drain).
// Part 2 (ground units, timer skills, warps) is in Skills/NpcAttackSkills2.cs.
// Left out: skill_eightpath_algorithm off (map_foreachinpath is not ported, the breaths always use the eight-path band),
// status_check_skilluse(…, 2) on the breath targets, splash_target's BL_SKILL for monster breaths, BCT_SLAVE and
// alchemist_summon_setting&8 for a Marine Sphere's Self Destruction, the map_delblock / map_addblock dance around it
// (the caster is skipped instead), NPC_EARTHQUAKE_FLAG in battle_calc_damage (SC_DODGE / SC_KAUPE, not ported there),
// NPC_KILLING_AURA (a Support skill whose RecursiveDamageSplash cast does nothing in rathena; only
// its misc formula is in Battle/MiscAttack.cs).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

public static partial class NpcAttackSkills
{
    public const int NPC_PIERCINGATT = 158, NPC_MENTALBREAKER = 159, NPC_RANGEATTACK = 160, NPC_CRITICALSLASH = 170,
        NPC_COMBOATTACK = 171, NPC_GUIDEDATTACK = 172, NPC_SELFDESTRUCTION = 173, NPC_SPLASHATTACK = 174, NPC_SUICIDE = 175,
        NPC_POISON = 176, NPC_BLINDATTACK = 177, NPC_SILENCEATTACK = 178, NPC_STUNATTACK = 179, NPC_PETRIFYATTACK = 180,
        NPC_CURSEATTACK = 181, NPC_SLEEPATTACK = 182, NPC_RANDOMATTACK = 183, NPC_WATERATTACK = 184, NPC_GROUNDATTACK = 185,
        NPC_FIREATTACK = 186, NPC_WINDATTACK = 187, NPC_POISONATTACK = 188, NPC_HOLYATTACK = 189, NPC_DARKNESSATTACK = 190,
        NPC_TELEKINESISATTACK = 191, NPC_MAGICALATTACK = 192, NPC_BLOODDRAIN = 199, NPC_ENERGYDRAIN = 200, NPC_DARKBREATH = 202,
        NPC_LICK = 206, ITM_TOMAHAWK = 337, NPC_DARKCROSS = 338, NPC_DARKSTRIKE = 340, NPC_DARKTHUNDER = 341,
        NPC_ARMORBRAKE = 344, NPC_HELMBRAKE = 345, NPC_SHIELDBRAKE = 346, NPC_UNDEADATTACK = 347, NPC_EARTHQUAKE = 653,
        NPC_FIREBREATH = 654, NPC_ICEBREATH = 655, NPC_THUNDERBREATH = 656, NPC_ACIDBREATH = 657, NPC_DARKNESSBREATH = 658,
        NPC_BLEEDING = 660, NPC_PULSESTRIKE = 661, NPC_HELLJUDGEMENT = 662, NPC_CRITICALWOUND = 673, NPC_EXPULSION = 674,
        NPC_VAMPIRE_GIFT = 679, NPC_WIDESOULDRAIN = 680, NPC_COMET = 708, NPC_PULSESTRIKE2 = 712, NPC_DANCINGBLADE = 713,
        NPC_DANCINGBLADE_ATK = 714, NPC_DARKPIERCING = 715, NPC_MAXPAIN_ATK = 717, NPC_JACKFROST = 720, NPC_WIDESUCK = 722,
        NPC_STORMGUST2 = 723, NPC_FIRESTORM = 724, NPC_ARROWSTORM = 728, NPC_DRAGONBREATH = 731, NPC_FATALMENACE = 732,
        NPC_MAGMA_ERUPTION = 733, NPC_MAGMA_ERUPTION_DOTDAMAGE = 734, NPC_PSYCHIC_WAVE = 736, NPC_RAYOFGENESIS = 737,
        NPC_VENOMIMPRESS = 738, NPC_CLOUD_KILL = 739, NPC_IGNITIONBREAK = 740, NPC_PHANTOMTHRUST = 741, NPC_POISON_BUSTER = 742,
        NPC_ELECTRICWALK = 744, NPC_FIREWALK = 745, NPC_BLEEDING2 = 764, NPC_ICEBREATH2 = 765, NPC_HELLJUDGEMENT2 = 768,
        NPC_RAINOFMETEOR = 769, NPC_GROUNDDRIVE = 770, NPC_KILLING_AURA = 783;

    // status.hpp sc_type values not in Status.Sc
    private const int ScHallucination = 52, ScMagicalAttack = 251, ScCriticalWound = 253, ScFear = 309, ScFreezing = 311,
        ScVenomImpress = 361, ScBurnt = 771;
    private const int EtAnger = 7; // clif.hpp emotion_type ET_ANGER

    /// <summary>How modifyHitRate changes the hit rate: +20 % (the attribute and status attacks) or doubled (the breaths).</summary>
    public enum HitMod { None, Plus20, Double }

    public static void Register(Action<SkillImpl> add)
    {
        // WeaponSkillImpl with nothing else (skill_factory_npc.cpp, skill_factory_other.cpp:119-120)
        add(new WeaponSkillImpl(NPC_CRITICALSLASH));
        add(new WeaponSkillImpl(NPC_GUIDEDATTACK));
        add(new WeaponSkillImpl(NPC_RANGEATTACK));
        add(new WeaponSkillImpl(ITM_TOMAHAWK));
        add(new Weapon(NPC_COMBOATTACK, ratio: lv => 25 * lv)); // multistageattack.cpp
        add(new Weapon(NPC_PIERCINGATT, ratio: _ => -25)); // piercingattack.cpp: 75% base damage
        add(new Weapon(NPC_RANDOMATTACK, ratio: lv => 100 * (lv - 1))); // randomattack.cpp
        // the attribute attacks: fireattributeattack.cpp, waterattributeattack.cpp, earthattributeattack.cpp,
        // windattributeattack.cpp, poisonattributeattack.cpp, holyattributeattack.cpp, shadowattributeattack.cpp,
        // ghostattributeattack.cpp, undeadelementattack.cpp
        foreach (var id in new[] { NPC_FIREATTACK, NPC_WATERATTACK, NPC_GROUNDATTACK, NPC_WINDATTACK, NPC_POISONATTACK, NPC_HOLYATTACK,
                     NPC_DARKNESSATTACK, NPC_TELEKINESISATTACK, NPC_UNDEADATTACK })
            add(new Weapon(id, ratio: lv => 100 * (lv - 1), hit: HitMod.Plus20));
        // the status attacks: stunattack.cpp, curseattack.cpp, blindattack.cpp, poisonattack.cpp, silenceattack.cpp,
        // sleepattack.cpp, petrifyattack.cpp, bleeding.cpp, bleeding2.cpp, criticalwounds.cpp
        add(new Weapon(NPC_STUNATTACK, hit: HitMod.Plus20, effect: (m, s, t, lv) => Start(m, s, t, Sc.Stun, 20 * lv, lv, NPC_STUNATTACK)));
        add(new Weapon(NPC_CURSEATTACK, hit: HitMod.Plus20, effect: (m, s, t, lv) => Start(m, s, t, Sc.Curse, 20 * lv, lv, NPC_CURSEATTACK)));
        add(new Weapon(NPC_BLINDATTACK, hit: HitMod.Plus20, effect: (m, s, t, lv) => Start(m, s, t, Sc.Blind, 20 * lv, lv, NPC_BLINDATTACK)));
        add(new Weapon(NPC_POISON, hit: HitMod.Plus20, effect: (m, s, t, lv) => Start(m, s, t, Sc.Poison, 20 * lv, lv, NPC_POISON)));
        add(new Weapon(NPC_SILENCEATTACK, hit: HitMod.Plus20, effect: (m, s, t, lv) => Start(m, s, t, Sc.Silence, 20 * lv, lv, NPC_SILENCEATTACK)));
        add(new Weapon(NPC_SLEEPATTACK, hit: HitMod.Plus20, effect: (m, s, t, lv) => Start(m, s, t, Sc.Sleep, 20 * lv, lv, NPC_SLEEPATTACK)));
        add(new Weapon(NPC_PETRIFYATTACK, hit: HitMod.Plus20, effect: (m, s, t, lv) =>
            StatusChange.StartStoneWait(m, s, t, 20 * lv, lv, s.Id, UnitSkill.Time2(m, NPC_PETRIFYATTACK, lv), UnitSkill.Time(m, NPC_PETRIFYATTACK, lv))));
        add(new Weapon(NPC_BLEEDING, hit: HitMod.Plus20, effect: (m, s, t, lv) => Start(m, s, t, Sc.Bleeding, 20 * lv, lv, NPC_BLEEDING)));
        add(new Weapon(NPC_BLEEDING2, hit: HitMod.Plus20, effect: (m, s, t, lv) => Start(m, s, t, Sc.Bleeding, 50 + 10 * lv, lv, NPC_BLEEDING2)));
        add(new Weapon(NPC_CRITICALWOUND, effect: (m, s, t, lv) => Start(m, s, t, ScCriticalWound, 100, lv, NPC_CRITICALWOUND)));
        add(new Weapon(NPC_DARKCROSS, ratio: lv => 35 * lv, effect: (m, s, t, lv) => Start(m, s, t, Sc.Blind, 3 * lv, lv, NPC_DARKCROSS))); // crossofdarkness.cpp
        add(new Weapon(NPC_VENOMIMPRESS, effect: (m, s, t, lv) => // npcvenomimpress.cpp
            StatusChange.ScStart1(m, s, t, ScVenomImpress, 100, lv, UnitSkill.Time(m, NPC_VENOMIMPRESS, lv))));
        // the break attacks: breakarmor.cpp, breakshield.cpp, breakhelm.cpp
        add(new Weapon(NPC_ARMORBRAKE, effect: (m, s, t, lv) => EquipBreak.Break(m, s, t, EquipBreak.EqpArmor, 150 * lv, SkillFlag.BctEnemy)));
        add(new Weapon(NPC_SHIELDBRAKE, effect: (m, s, t, lv) => EquipBreak.Break(m, s, t, EquipBreak.EqpShield, 150 * lv, SkillFlag.BctEnemy)));
        add(new Weapon(NPC_HELMBRAKE, effect: (m, s, t, lv) => EquipBreak.Break(m, s, t, EquipBreak.EqpHelm, 150 * lv, SkillFlag.BctEnemy)));
        add(new Weapon(NPC_MENTALBREAKER, hit: HitMod.Plus20, effect: (m, s, t, lv) => MentalBreaker(t, lv))); // spiritdestruction.cpp
        add(new Drain(NPC_BLOODDRAIN, BattleFlagType.Weapon, lv => 100 * (lv - 1))); // suckingblood.cpp
        add(new Drain(NPC_ENERGYDRAIN, BattleFlagType.Magic, lv => 100 * lv)); // energydrain.cpp
        add(new MagicHit(NPC_DARKSTRIKE)); // soulstrikeofdarkness.cpp
        add(new MagicHit(NPC_DARKTHUNDER)); // darknessjupitel.cpp
        add(new DarkBreath());
        add(new MagicalAttack());
        add(new Lick());
        add(new SplashAttack());
        add(new SelfDestruction());
        add(new Suicide());
        add(new WideSoulDrain());
        // the breaths: firebreath.cpp, icebreath.cpp, icebreath2.cpp, thunderbreath.cpp, acidbreath.cpp, darknessbreath.cpp
        add(new Breath(NPC_FIREBREATH, null));
        add(new Breath(NPC_ICEBREATH, (m, s, t, lv) => Start(m, s, t, Sc.Freeze, 70, lv, NPC_ICEBREATH)));
        add(new Breath(NPC_ICEBREATH2, (m, s, t, lv) => Start(m, s, t, Sc.Freeze, 100, lv, NPC_ICEBREATH2)));
        add(new Breath(NPC_THUNDERBREATH, null));
        add(new Breath(NPC_ACIDBREATH, (m, s, t, lv) => Start(m, s, t, Sc.Poison, 70, lv, NPC_ACIDBREATH)));
        add(new Breath(NPC_DARKNESSBREATH, null));
        add(new DarkPiercing());
        // SkillImplRecursiveDamageSplash ones cast on oneself: hellsjudgement.cpp, hellsjudgement2.cpp, pulsestrike.cpp, vampiregift.cpp
        add(new SelfSplash(NPC_HELLJUDGEMENT, lv => 100 * (lv - 1), (m, s, t, lv) => Start(m, s, t, Sc.Curse, 100, lv, NPC_HELLJUDGEMENT)));
        add(new SelfSplash(NPC_HELLJUDGEMENT2, lv => 100 * (lv - 1), HellJudgement2Effect));
        add(new SelfSplash(NPC_PULSESTRIKE, lv => 100 * (lv - 1), null));
        add(new VampireGift());
        add(new SplashSkillImpl(NPC_KILLING_AURA)); // skill_factory_npc.cpp: a RecursiveDamageSplash (Support: its cast does nothing)
        add(new SplashSkillImpl(NPC_MAXPAIN_ATK)); // skill_factory_npc.cpp; cast by SC_MAXPAIN
        RegisterPart2(add);
    }

    /// <summary>sc_start(src, target, type, rate, lv, skill_get_time2(skill, lv)).</summary>
    private static void Start(MapInstance map, Unit src, Unit target, int type, int rate, int lv, int skillId) =>
        StatusChange.ScStart1(map, src, target, type, rate, lv, UnitSkill.Time2(map, skillId, lv));

    /// <summary>A WeaponSkillImpl with a skill ratio, a hit rate change and an additional effect.</summary>
    public class Weapon(int skillId, Func<int, int>? ratio = null, HitMod hit = HitMod.None,
        Action<MapInstance, Unit, Unit, int>? effect = null) : WeaponSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag)
        {
            if (ratio is not null) r += ratio(lv);
        }

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) => ModHit(hit, ref hitRate);

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            effect?.Invoke(map, src, target, lv);
    }

    private static void ModHit(HitMod hit, ref int hitRate)
    {
        if (hit == HitMod.Plus20) hitRate += hitRate * 20 / 100;
        else if (hit == HitMod.Double) hitRate *= 2;
    }

    /// <summary>spiritdestruction.cpp: SP damage of 12 / 16 / 25 / 50 / 100 % of the max SP (the level above 5).</summary>
    private static void MentalBreaker(Unit target, int lv)
    {
        var rate = lv switch { 1 => 12, 2 => 16, 3 => 25, 4 => 50, 5 => 100, _ => lv };
        PercentSpDamage(target, -rate);
    }

    /// <summary>status_percent_damage(src, target, 0, spRate, false) for the SP part: a positive rate is a share of the
    /// current SP, a negative one of the max SP (status.cpp:1919-1928); only players keep SP here.</summary>
    // Ported from rathena src/map/status.cpp:1905-1970 (commit 1c33058), GPL-3.0
    internal static void PercentSpDamage(Unit target, int spRate)
    {
        if (target is not Player tp || spRate == 0) return;
        long sp;
        if (spRate > 99) sp = tp.Character.Sp;
        else if (spRate > 0) sp = ApplyRate(tp.Character.Sp, spRate);
        else if (spRate < -99) sp = tp.Status.MaxSp;
        else sp = ApplyRate(tp.Status.MaxSp, -spRate);
        if (sp == 0) sp = 1;
        ItemVanish.SpDamage(tp, sp);
    }

    /// <summary>utils.hpp apply_rate.</summary>
    private static long ApplyRate(long val, int rate) => rate == 100 ? val : val > 100000 ? val / 100 * rate : val * rate / 100;

    /// <summary>suckingblood.cpp / energydrain.cpp: hit, then the caster heals the damage dealt.</summary>
    public sealed class Drain(int skillId, BattleFlagType type, Func<int, int> ratio) : SkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) => r += ratio(lv);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var heal = (int)SkillAttack.Attack(map, type, src, src, target, SkillId, lv, tick, flag);
            HealCaster(map, src, heal);
        }
    }

    /// <summary>clif_skill_nodamage(nullptr, src, AL_HEAL, heal) and status_heal(src, heal, 0, 0) when heal &gt; 0.</summary>
    private static void HealCaster(MapInstance map, Unit src, int heal)
    {
        if (heal <= 0) return;
        UnitSkill.NoDamage(map, null, src, SkillIds.AL_HEAL, heal);
        SkillHelpers.Heal(map, src, heal, 0);
    }

    /// <summary>soulstrikeofdarkness.cpp / darknessjupitel.cpp: skill_attack(BF_MAGIC, ...).</summary>
    public sealed class MagicHit(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
    }

    /// <summary>darkbreath.cpp: the caster gets angry, then hits only half of the time.</summary>
    public sealed class DarkBreath() : SkillImpl(NPC_DARKBREATH)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            map.SendArea(src.X, src.Y, new Protocol.ZcEmotion { Gid = src.Id, Type = EtAnger }); // clif_emotion
            if (map.Random.Next(2) == 0) return; // 50% chance
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>demonshockattack.cpp: hit, then the caster's normal attacks become this skill for a while (SC_MAGICALATTACK).</summary>
    public sealed class MagicalAttack() : SkillImpl(NPC_MAGICALATTACK)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
            StatusChange.ScStart1(map, src, src, ScMagicalAttack, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>battle_weapon_attack under SC_MAGICALATTACK: the normal attack is NPC_MAGICALATTACK instead
    /// (battle.cpp:7306-7310). Null when the status is not on.</summary>
    public static DamageLevel? MagicalAttackHit(MapInstance map, Unit src, Unit target, long tick)
    {
        if (src.Sc.Empty || src.Sc.Get(ScMagicalAttack) is not { } sce) return null;
        return SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, NPC_MAGICALATTACK, sce.Val1, tick, 0) != 0
            ? DamageLevel.Def : DamageLevel.Miss;
    }

    /// <summary>lick.cpp: 100 SP gone, and the skill's status (stun) at 20 % a level.</summary>
    public sealed class Lick() : SkillImpl(NPC_LICK)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            ItemVanish.SpDamage(target, 100); // status_zap(target, 0, 100)
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                type >= 0 && StatusChange.ScStart1(map, src, target, type, lv * 20, lv, UnitSkill.Time2(map, SkillId, lv)));
        }
    }

    /// <summary>splashattack.cpp: a RecursiveDamageSplash with SD_PREAMBLE.</summary>
    public sealed class SplashAttack() : SplashSkillImpl(NPC_SPLASHATTACK)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            base.CastEndDamageId(map, src, target, lv, tick, flag | SkillFlag.Preamble); // a fake packet for the first target
    }

    /// <summary>suicidebombing.cpp: everyone around is hit (only enemies for a player or a Marine Sphere outside versus
    /// maps), then the caster dies with its drops and experience.</summary>
    public sealed class SelfDestruction() : SkillImpl(NPC_SELFDESTRUCTION)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target.Sc.Has(Sc.Hiding)) return;
            if (src != target)
                SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var vs = map.World is { } w && WoeBattle.FlagVs(w, map.Name);
            var i = (src is not Mob md || md.SpecialAi == MobAiType.Sphere) && !vs ? SkillFlag.BctEnemy : SkillFlag.BctAll;
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
            var f = flag | i;
            // map_delblock(src) keeps the caster out of the search
            SkillAttack.ForEachInShootRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f, bl =>
            {
                if (bl != src) UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f);
            });
            // status_zap(src, hp): won't display the damage, but drops items and gives exp
            if (!src.IsDead) Combat.StatusDamage(map, null, src, Combat.Hp(src), 0);
        }
    }

    /// <summary>npcsuicide.cpp: status_kill(src), no exp and no drops.</summary>
    public sealed class Suicide() : SkillImpl(NPC_SUICIDE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            ScriptUnits.Kill(map, src);
        }
    }

    /// <summary>widesouldrain.cpp: every enemy around loses 20 % a level (cycling every 5 levels) of its current SP.</summary>
    public sealed class WideSoulDrain() : SkillImpl(NPC_WIDESOULDRAIN)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                PercentSpDamage(target, ((lv - 1) % 5 + 1) * 20);
                return;
            }
            SkillAttack.AreaTemp[2] = 0; // for SD_PREAMBLE
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Preamble | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f), hidden: true, preamble: (SkillId, lv, tick));
        }
    }

    /// <summary>The breaths: the eight-path band towards the target (at least the target is hit), ratio +100 a level
    /// above 1, double hit rate.</summary>
    public sealed class Breath(int skillId, Action<MapInstance, Unit, Unit, int>? effect) : SkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) => r += 100 * (lv - 1);
        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) => ModHit(HitMod.Double, ref hitRate);
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            Line(map, src, target, SkillId, lv, tick, flag, animation: false); // skill_attack_area 10974-10980
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            effect?.Invoke(map, src, target, lv);
    }

    /// <summary>darkpiercing.cpp: the same band; the other targets get the splash animation (skill_attack_area default).</summary>
    public sealed class DarkPiercing() : SkillImpl(NPC_DARKPIERCING)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            Line(map, src, target, SkillId, lv, tick, flag, animation: true);
    }

    /// <summary>map_foreachindir(skill_attack_area, ...) with skill_eightpath_algorithm; skill_area_temp[1] is the target,
    /// which gets a full attack; nothing in the band still hits the target.</summary>
    private static void Line(MapInstance map, Unit src, Unit target, int skillId, int lv, long tick, int flag, bool animation)
    {
        var sk = map.Data!.Skills.Get(skillId)!;
        var type = SkillAttack.TypeOf(sk);
        SkillAttack.AreaTemp[1] = target.Id;
        var targetId = target.Id;
        if (SkillAttack.ForEachInDir(map, src.X, src.Y, target.X, target.Y, sk.GetSplash(lv), sk.GetMaxCount(lv), 0, src, SkillFlag.BctEnemy,
                bl => SkillAttack.Attack(map, type, src, src, bl, skillId, lv, tick, animation && bl.Id != targetId ? flag | SkillFlag.Animation : flag)) == 0)
            SkillAttack.Attack(map, type, src, src, target, skillId, lv, tick, flag);
    }

    /// <summary>A RecursiveDamageSplash cast on oneself: castendNoDamageId runs skill_castend_damage_id(src, src, ...).</summary>
    public class SelfSplash(int skillId, Func<int, int>? ratio, Action<MapInstance, Unit, Unit, int>? effect) : SplashSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag)
        {
            if (ratio is not null) r += ratio(lv);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            effect?.Invoke(map, src, target, lv);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.CastEndDamageId(map, src, src, SkillId, lv, tick, flag);
    }

    /// <summary>hellsjudgement2.cpp: one of sleep, confusion, hallucination, stun, fear or curse.</summary>
    private static void HellJudgement2Effect(MapInstance map, Unit src, Unit target, int lv)
    {
        var type = map.Random.Next(6) switch
        {
            0 => Sc.Sleep,
            1 => Sc.Confusion,
            2 => ScHallucination,
            3 => Sc.Stun,
            4 => ScFear,
            _ => Sc.Curse,
        };
        Start(map, src, target, type, 100, lv, NPC_HELLJUDGEMENT2);
    }

    /// <summary>vampiregift.cpp: the caster heals what each splash hit dealt.</summary>
    public sealed class VampireGift() : SelfSplash(NPC_VAMPIRE_GIFT, lv => ((lv - 1) % 5 + 1) * 100, null)
    {
        protected override long SplashDamage(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var heal = (int)base.SplashDamage(map, src, target, lv, tick, flag);
            HealCaster(map, src, heal);
            return heal;
        }
    }

    // ---- hooks into the shared battle code ----

    /// <summary>is_attack_critical: NPC_CRITICALSLASH always crits (battle.cpp:3022).</summary>
    public static bool AlwaysCritical(int skillId) => skillId == NPC_CRITICALSLASH;

    /// <summary>battle_calc_magic_attack's base damage for NPC_DARKBREATH and NPC_EARTHQUAKE (battle.cpp:5927-5929,
    /// 5936-5963); null for other skills. mflag still holds NPC_EARTHQUAKE_FLAG (0x800) for Earthquake.</summary>
    // Ported from rathena src/map/battle.cpp:5927-5963 (commit 1c33058), GPL-3.0
    public static long? MagicBase(BattleUnit src, BattleUnit target, GameData data, IBattleRandom rnd, int skillId, int lv, int mflag)
    {
        switch (skillId)
        {
            case NPC_DARKBREATH:
                return (long)Combat.Hp(target.Unit) * (lv <= 5 ? 100 / (2 * (6 - lv)) : 50) / 100;
            case NPC_EARTHQUAKE:
            {
                mflag &= ~0x800; // NPC_EARTHQUAKE_FLAG: removed before the NK_SPLASHSPLIT check
                // RENEWAL player: STR * 2 + the weapon attack; others: battle_calc_base_damage on the right hand
                long damage = src.Player is not null
                    ? src.Status.Str * 2 + WeaponAttack.Calc(src, target, data, rnd, skillId, lv, mflag).Damage1
                    : WeaponAttack.MobBaseDamage(src, target, data, rnd);
                damage = damage * (200 + 100 * lv + 100 * (lv / 2) + (lv > 4 ? 100 : 0)) / 100; // MATK_RATE
                if ((data.Skills.Get(skillId)?.Nk.Contains("SplashSplit") ?? false) && mflag > 1) damage /= mflag;
                return damage;
            }
        }
        return null;
    }

    /// <summary>skill_attack before the packet: Self Destruction deals its damage at once (the caster is dead by the time a
    /// delay would end) and a player's pushes 10 cells (skill.cpp:2990-2994).</summary>
    public static SkillDamage BeforePacket(Unit src, int skillId, SkillDamage dmg) =>
        skillId == NPC_SELFDESTRUCTION ? dmg with { Amotion = 0, Blewcount = src is Player ? 10 : dmg.Blewcount } : dmg;

    /// <summary>skill_attack's packet for the NPC skills with their own (skill.cpp:2990-3054); false for other skills.</summary>
    public static bool SendDamage(MapInstance map, Unit src, Unit bl, long tick, SkillDamage dmg, long damage, int skillId, int lv)
    {
        switch (skillId)
        {
            case NPC_SELFDESTRUCTION or NPC_CRITICALSLASH or Units.HomunSkillTree.HVAN_EXPLOSION: // shown as a normal attack (skill.cpp:2990-2995)
                Combat.ClifDamage(map, src, bl, tick, dmg.Amotion, dmg.Dmotion, dmg.Damage1, dmg.Div, dmg.Type, dmg.Damage2, false);
                return true;
            case NPC_COMET:
                UnitSkill.Damage(map, src, bl, tick, dmg.Amotion, dmg.Dmotion, damage, dmg.Div, skillId, lv, DamageType.MultiHit);
                return true;
            case NPC_EARTHQUAKE:
                UnitSkill.Damage(map, src, bl, tick, Combat.StatusOf(src).Amotion, dmg.Dmotion, damage, dmg.Div, skillId, -1, DamageType.Splash);
                return true;
            case NPC_DARKPIERCING:
                UnitSkill.Damage(map, src, bl, tick, dmg.Amotion, dmg.Dmotion, damage, dmg.Div, skillId, -1, DamageType.Splash);
                return true;
        }
        return false;
    }

    /// <summary>skill_attack after the hit: a target of NPC_FATALMENACE that took damage is warped next to the caster's
    /// destination 800 ms later (skill.cpp:3248-3259).</summary>
    public static void AfterAttack(MapInstance map, Unit src, Unit bl, int skillId, int lv, long damage, long tick, int flag)
    {
        if (skillId != NPC_FATALMENACE || damage <= 0 || bl is Mob { } m && (m.Mode & MobMode.StatusImmune) != 0) return;
        int x = SkillAttack.AreaTemp[4], y = SkillAttack.AreaTemp[5];
        ScriptUnits.SearchFreeCell(map.Cells, map.Data!.Battle, map.Random, ref x, ref y, 2, 2); // map_search_freecell(nullptr, m, &x, &y, 2, 2, 1)
        SkillTimers.Add(map, bl, tick + 800, bl.Id, x, y, skillId, lv, 0, flag);
    }
}

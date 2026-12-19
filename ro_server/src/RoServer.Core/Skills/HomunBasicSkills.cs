// The basic homunculus skills besides HLIF_HEAL, HAMI_CASTLE, HFLI_MOON and HVAN_CAPRICE (HomunSkills.cs).
// Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/homunculus/skill_factory_homunculus.cpp (HAMI_BLOODLUST, HFLI_FLEET, HFLI_SPEED are StatusSkillImpl),
//   homunculus_avoid.cpp, homunculus_defense.cpp (the master, then the homunculus), homunculus_change.cpp (RENEWAL: no
//   full heal), homunculus_benedictionofchaos.cpp, homunculus_sbr44.cpp, homunculus_bioexplosion.cpp;
//   src/map/skill.cpp:2995 (HVAN_EXPLOSION shown as a normal hit), 3911-3913 (the timer kills the homunculus);
//   src/map/battle.cpp:4130-4133 (HFLI_SBR44's damage is the intimacy), 4380-4383 (battle_get_atkpercent),
//   1980-1981 (SC_BLOODLUST's HP leech);
//   src/map/status.cpp:11672-11699, 11729-11732 (the start values), 6911-6912, 6937-6938, 6972-6973 (VIT / INT),
//   7647-7648 (SC_SPEED flee), 8163-8164 (SC_AVOID haste), 8253-8254 (SC_FLEET ASPD), 13773-13778 (SC_CHANGE ends with
//   10 HP and 10 SP when it runs out); src/map/homunculus.cpp:41-49 (HOMGRADE_HATE_WITH_PASSION is 100 intimacy).
// The homunculus's status calc applies these statuses (HomunculusPort.ApplyStatusChanges); SBR44's intimacy drop is its
// applyCounterAdditionalEffects (skill_counter_additional_effect, after the damage delay).
// Not ported: SC_FLEET's RENEWAL ASPD maximum (status.cpp:8445-8447).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Units.HomunSkillTree;
using static RoServer.Core.Primitives.BattleFlags;

namespace RoServer.Core.Skills;

public static class HomunBasicSkills
{
    public const int ScAvoid = 241, ScChange = 242, ScBloodlust = 243, ScFleet = 244, ScSpeed = 245, ScDefence = 246;
    private const int HateWithPassion = 100; // hom_intimacy_grade2intimacy(HOMGRADE_HATE_WITH_PASSION)

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(HAMI_BLOODLUST));
        add(new StatusSkillImpl(HFLI_FLEET));
        add(new StatusSkillImpl(HFLI_SPEED));
        add(new StatusSkillImpl(HLIF_CHANGE));
        add(new MasterAndSelf(HLIF_AVOID));
        add(new MasterAndSelf(HAMI_DEFENCE));
        add(new BenedictionOfChaos());
        add(new Sbr44());
        add(new BioExplosion());
    }

    /// <summary>status_change_start's values for these statuses (status.cpp:11672-11699, 11729-11732).</summary>
    public static void StartValues(Unit bl, int type, int val1, ref int val2, ref int val3, ref int val4)
    {
        switch (type)
        {
            case ScAvoid: val2 = bl is Homunculus ? 40 * val1 : 10 * val1; break; // speed change rate
            case ScDefence: val2 = 5 + 5 * val1; break; // RENEWAL: VIT for players / DEF for a homunculus
            case ScBloodlust: val2 = 20 + 10 * val1; val3 = 9 * val1; val4 = 20; break; // ATK rate, leech chance, leech %
            case ScFleet: val2 = 30 * val1; val3 = 5 + 5 * val1; break; // ASPD, ATK rate
            case ScChange: val2 = 30 * val1; val3 = 20 * val1; break; // VIT, INT
        }
    }

    /// <summary>status_calc_vit / int: SC_CHANGE, SC_DEFENCE (players; StatusChangeCalc.Stats runs for players and mercenaries).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Get(ScChange) is { } ch) { s.Vit += ch.Val2; s.Int += ch.Val3; }
        if (sc.Get(ScDefence) is { } d) s.Vit += d.Val2;
    }

    /// <summary>status_calc_flee: SC_SPEED (status.cpp:7647-7648).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(ScSpeed) is { } sp) s.Flee += 10 + sp.Val1 * 10;
    }

    /// <summary>status_calc_speed: SC_AVOID (status.cpp:8163-8164).</summary>
    public static int Haste(StatusChanges sc) => sc.Get(ScAvoid)?.Val2 ?? 0;

    /// <summary>battle_get_atkpercent: SC_BLOODLUST, SC_FLEET (battle.cpp:4380-4383).</summary>
    public static int AtkPercent(StatusChanges sc) => (sc.Get(ScBloodlust)?.Val2 ?? 0) + (sc.Get(ScFleet)?.Val3 ?? 0);

    /// <summary>battle_calc_damage on the attacker: SC_BLOODLUST heals val4 % of a weapon hit at val3 % (battle.cpp:1980-1981).</summary>
    public static void Bloodlust(Unit src, long damage, int flag, IBattleRandom rnd)
    {
        if (src.Map is not { } map || (flag & BfWeapon) == 0 || damage <= 0) return;
        if (src.Sc.Get(ScBloodlust) is not { } sce || rnd.Next(100) >= sce.Val3) return;
        SkillHelpers.Heal(map, src, (int)Math.Min(damage * sce.Val4 / 100, int.MaxValue), 0);
    }

    /// <summary>status_change_end with a timer: SC_CHANGE leaves 10 HP and 10 SP (status.cpp:13773-13778).</summary>
    public static void TimedOut(Unit bl, StatusChangeEntry e)
    {
        if (e.Type != ScChange || bl.IsDead) return;
        switch (bl)
        {
            case Homunculus hd:
                hd.Hp = Math.Min(hd.Hp, 10);
                hd.Sp = Math.Min(hd.Sp, 10);
                HomunculusPort.Heal(hd, true, true);
                break;
            case Player p:
                p.Character.Hp = Math.Min(p.Character.Hp, 10);
                p.Character.Sp = Math.Min(p.Character.Sp, 10);
                EnterSequence.Par(p, Sp.Hp, p.Character.Hp); // clif_updatestatus
                EnterSequence.Par(p, Sp.Sp_, p.Character.Sp);
                break;
        }
    }

    /// <summary>HLIF_AVOID, HAMI_DEFENCE: the status on the master (the target), then on the homunculus with the animation.</summary>
    public sealed class MasterAndSelf(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            if (type < 0) return;
            var time = UnitSkill.Time(map, SkillId, lv);
            StatusChange.ScStart1(map, src, target, type, 100, lv, time);
            UnitSkill.NoDamage(map, src, src, SkillId, lv, StatusChange.ScStart1(map, src, src, type, 100, lv, time));
        }
    }

    /// <summary>HVAN_CHAOTIC: heals the homunculus, its master or an enemy targeting the master, by chance.</summary>
    public sealed class BenedictionOfChaos() : SkillImpl(HVAN_CHAOTIC)
    {
        private static readonly int[] ChanceHomunculus = [20, 50, 25, 50, 34];
        private static readonly int[] ChanceMaster = [50, 60, 75, 54, 67];

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var i = Math.Clamp(lv, 1, 5) - 1;
            var chance = map.Random.Between(1, 100);
            var master = src is Homunculus hd ? hd.Owner : null;
            Unit? t = chance <= ChanceHomunculus[i] ? src
                : chance <= ChanceMaster[i] ? master
                : master is null ? null : HomunSkills.GetTargeted(map, master);
            t ??= src; // no enemy: back to the homunculus
            var heal = MagicAttack.Heal(Combat.Side(src), Combat.Side(t), map.Data!, new MapBattleRandom(map.Random), SkillId,
                map.Random.Between(1, Math.Max(1, lv)), heal: true);
            // official servers send the Heal packet with the amount, then this skill with 1
            UnitSkill.NoDamage(map, src, t, SkillIds.AL_HEAL, heal);
            UnitSkill.NoDamage(map, src, t, SkillId, 1);
            SkillHelpers.Heal(map, t, heal, 0);
        }
    }

    /// <summary>HFLI_SBR44: the damage is the intimacy (battle.cpp:4130-4133); a hit drops the intimacy to Hate with passion.</summary>
    public sealed class Sbr44() : WeaponSkillImpl(HFLI_SBR44)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 100 * (lv - 1);

        /// <summary>applyCounterAdditionalEffects: after the hit lands (skill_counter_additional_effect, with the damage
        /// delay), the intimacy drops to Hate with Passion.</summary>
        public override void ApplyCounterAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, ref int attackType)
        {
            if (src is not Homunculus hd) return;
            hd.Intimacy = HateWithPassion;
            HomunculusPort.SendData(hd, HomunculusPort.StateIntimate);
        }

        /// <summary>battle_calc_skill_base_damage: the homunculus's intimacy, nothing for anyone else.</summary>
        public static long BaseDamage(Unit? src) => src is Homunculus hd ? hd.Intimacy : 0;
    }

    /// <summary>HVAN_EXPLOSION: hits the enemies around, drops the intimacy, and kills the homunculus after the skill's time.</summary>
    public sealed class BioExplosion() : SkillImpl(HVAN_EXPLOSION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Homunculus hd) return;
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy;
            SkillAttack.ForEachInShootRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f));
            hd.Intimacy = HateWithPassion;
            HomunculusPort.SendData(hd, HomunculusPort.StateIntimate);
            // there's a delay between the explosion and the homunculus death
            SkillTimers.Add(map, src, tick + UnitSkill.Time(map, SkillId, lv), src.Id, 0, 0, SkillId, lv, 0, flag);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src != target) SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
        }

        /// <summary>skill_timerskill (skill.cpp:3911-3913): status_kill.</summary>
        public static void Timer(MapInstance map, Unit src) => Combat.StatusDamage(map, null, src, Combat.Hp(src), 0, 3);
    }
}

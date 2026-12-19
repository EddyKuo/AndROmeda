// Cardinal (CD_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/acolyte/skill_factory_acolyte.cpp:190-221 (which class each CD_ skill uses: Argutus Vita / Telum,
//     Presens Acies, Religio and Benedictum are plain StatusSkillImpl);
//   acolyte/arbitrium.cpp, competentia.cpp, dilectioheal.cpp, divinusflos.cpp, effligo.cpp, framen.cpp, medialevotum.cpp,
//     petitio.cpp, pneumaticusprocella.cpp, reparatio.cpp (ratios and casts);
//   src/map/skill.cpp:562-568, 663-666, 655-662 (skill_calc_heal: Mediale Votum / Dilectio Heal base, HP_MEDITATIO,
//     SC_MEDIALE and SC_OFFERTORIUM), 743-744 (Dilectio Heal global bonus), 6808 (UNT_PNEUMATICUS_PROCELLA hits);
//   src/map/status.cpp:4731-4749 (CD_MACE_BOOK_M size damage with a mace, two-handed mace or book; CD_FIDUS_ANIMUS
//     holy MATK), 7180-7281 (SC_BENEDICTUM POW / CON / CRT, SC_RELIGIO STA / WIS / SPL), 8555-8556 and 8592-8593
//     (SC_COMPETENTIA P.ATK / S.MATK), 8699-8700 (SC_PRE_ACIES C.RATE), 12841-12859 (status_change_start values),
//     15129-15135 (SC_MEDIALE: every 2 s Mediale Votum heals the party around, effect 1808);
//   src/map/battle.cpp:2713-2722 (battle_range_type: Effligo and Petitio are BF_LONG with a mace or two-handed mace),
//     5596-5597 (SC_A_TELUM ignores RES), 6058-6059 (SC_A_VITA ignores MRES), 7604-7613 (SC_DUPLELIGHT: a melee normal
//     attack autocasts Petitio at its learned level, 20%).
// rathena never fires CD_ARBITRIUM_ATK (skill_dummy2skill_id maps it back to Arbitrium only); its ratio is here so it
// works if something casts it. Arbitrium's Status (HandicapState_DeepSilence) is not started by rathena either.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.RaceType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>Cardinal status change ids (enum sc_type at commit 1c33058).</summary>
public static class CardinalSc
{
    public const int Mediale = 800, AVita = 801, ATelum = 802, PreAcies = 803, Competentia = 804, Religio = 805, Benedictum = 806;
}

public static class CardinalSkills
{
    public const int CD_REPARATIO = 5268, CD_MEDIALE_VOTUM = 5269, CD_MACE_BOOK_M = 5270, CD_ARGUTUS_VITA = 5271,
        CD_ARGUTUS_TELUM = 5272, CD_ARBITRIUM = 5273, CD_ARBITRIUM_ATK = 5274, CD_PRESENS_ACIES = 5275, CD_FIDUS_ANIMUS = 5276,
        CD_EFFLIGO = 5277, CD_COMPETENTIA = 5278, CD_PNEUMATICUS_PROCELLA = 5279, CD_DILECTIO_HEAL = 5280, CD_RELIGIO = 5281,
        CD_BENEDICTUM = 5282, CD_PETITIO = 5283, CD_FRAMEN = 5284, CD_DIVINUS_FLOS = 6518;
    public const int HP_MEDITATIO = 363;
    private const int EfMediale = 1808;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(CD_ARGUTUS_VITA));
        add(new StatusSkillImpl(CD_ARGUTUS_TELUM));
        add(new StatusSkillImpl(CD_PRESENS_ACIES));
        add(new StatusSkillImpl(CD_RELIGIO));
        add(new StatusSkillImpl(CD_BENEDICTUM));
        add(new Reparatio());
        add(new MedialeVotum());
        add(new DilectioHeal());
        add(new Competentia());
        add(new Arbitrium());
        add(new ArbitriumAttack());
        add(new Effligo());
        add(new Petitio());
        add(new Framen());
        add(new DivinusFlos());
        add(new PneumaticusProcella());
    }

    private static int Lv(BattleUnit src, int skillId) => src.Player is { } sd ? SkillTree.Check(sd, skillId) : 0;
    private static void LvlDmod(BattleUnit src, ref int ratio) => RangerSkills.LvlDmod(src, ref ratio, 100);

    // ---- status ----

    /// <summary>status_change_start values (status.cpp:12841-12859).</summary>
    public static void StartValues(int type, int val1, ref int val2, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case CardinalSc.Mediale:
                val2 = 2 * val1; // heal rate
                val4 = (int)Math.Min(tick / 2000, int.MaxValue);
                tickTime = 2000;
                break;
            case CardinalSc.AVita or CardinalSc.ATelum:
                val2 = 5 * val1; // RES / MRES pierce %
                break;
            case CardinalSc.PreAcies:
                val2 = 2 * val1; // C.RATE
                break;
            case CardinalSc.Competentia:
                val2 = 10 * val1; // P.ATK / S.MATK
                break;
            case CardinalSc.Religio or CardinalSc.Benedictum:
                val2 = 2 * val1; // trait stats
                break;
        }
    }

    /// <summary>status_change_timer, SC_MEDIALE (status.cpp:15129-15135): heal the party every 2 s.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        if (e.Type != CardinalSc.Mediale) return null;
        if (--e.Val4 < 0) return 0;
        Units.Disguise.SpecialEffect(map, bl, (int)EfMediale);
        UnitSkill.CastEndNoDamageId(map, bl, bl, CD_MEDIALE_VOTUM, e.Val1, now, 1);
        return 2000;
    }

    /// <summary>status_calc_pow / sta / wis / spl / con / crt (status.cpp:7180-7281).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Get(CardinalSc.Benedictum) is { } b) { s.Pow += b.Val2; s.Con += b.Val2; s.Crt += b.Val2; }
        if (sc.Get(CardinalSc.Religio) is { } r) { s.Sta += r.Val2; s.Wis += r.Val2; s.Spl += r.Val2; }
    }

    /// <summary>status_calc_patk / smatk / crate (status.cpp:8555-8556, 8592-8593, 8699-8700).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(CardinalSc.Competentia) is { } c) { s.Patk += c.Val2; s.Smatk += c.Val2; }
        if (sc.Get(CardinalSc.PreAcies) is { } p) s.Crate += p.Val2;
    }

    /// <summary>status_calc_pc: CD_MACE_BOOK_M and CD_FIDUS_ANIMUS (status.cpp:4731-4749).</summary>
    public static void PcPassives(Player p, BonusState b)
    {
        if (SkillTree.Check(p, CD_MACE_BOOK_M) is var mace and > 0 && p.Status.Weapon is WMace or W2hMace or WBook)
        {
            int[][] bonus = [[1, 2, 3, 4, 5, 6, 7, 8, 9, 10], [2, 3, 5, 6, 8, 9, 11, 12, 14, 15], [3, 5, 7, 9, 10, 12, 13, 15, 16, 18]];
            for (var size = 0; size < 3; size++) b.RightWeapon.AddSize[size] += bonus[size][Math.Min(mace, 10) - 1]; // left_cardfix_to_right: right only
        }
        if (SkillTree.Check(p, CD_FIDUS_ANIMUS) is var fidus and > 0)
            b.MagicAtkEle[EleHoly] += new[] { 1, 3, 4, 6, 7, 9, 10, 12, 13, 15 }[Math.Min(fidus, 10) - 1];
    }

    /// <summary>battle_calc_weapon_attack's ignore_res (battle.cpp:5588-5599): the race bonuses and SC_A_TELUM.</summary>
    public static int IgnoreRes(BattleUnit src, int race)
    {
        var v = src.Player is { } sd ? sd.Status.Bonus.IgnoreResByRace[Math.Clamp(race, 0, RcAll)] + sd.Status.Bonus.IgnoreResByRace[RcAll] : 0;
        if (src.Unit?.Sc.Get(CardinalSc.ATelum) is { } t) v += t.Val2;
        if (src.Unit?.Sc.Get(ShadowCrossSc.PotentVenom) is { } pv) v += pv.Val2; // battle.cpp:5597-5598
        return v;
    }

    /// <summary>battle_calc_magic_attack's ignore_mres (battle.cpp:6050-6060): the race bonuses and SC_A_VITA.</summary>
    public static int IgnoreMres(BattleUnit src, int race)
    {
        var v = src.Player is { } sd ? sd.Status.Bonus.IgnoreMresByRace[Math.Clamp(race, 0, RcAll)] + sd.Status.Bonus.IgnoreMresByRace[RcAll] : 0;
        if (src.Unit?.Sc.Get(CardinalSc.AVita) is { } t) v += t.Val2;
        return v;
    }

    /// <summary>battle_range_type (battle.cpp:2713-2722): Effligo and Petitio count as ranged with a mace.</summary>
    public static bool LongRange(BattleUnit src, int skillId) =>
        skillId is CD_EFFLIGO or CD_PETITIO && src.Player is { } sd && sd.Status.Weapon is WMace or W2hMace;

    /// <summary>modifyElement (divinusflos.cpp): Divinus Flos is neutral under SC_ANCILLA.</summary>
    // Ported from rathena src/map/skills/acolyte/divinusflos.cpp:34 and adoramus.cpp:32-37 (commit 1c33058), GPL-3.0
    public static int Element(BattleUnit src, int skillId, int ele) =>
        skillId is CD_DIVINUS_FLOS or ArchBishopSkills.AB_ADORAMUS && src.Unit?.Sc.Has(ArchBishopSc.Ancilla) == true ? EleNeutral : ele;

    /// <summary>battle_weapon_attack (battle.cpp:7604-7613): SC_DUPLELIGHT autocasts Petitio, 20%.</summary>
    public static void DupleLightPetitio(MapInstance map, Unit src, Unit target, long tick)
    {
        if (src is not Player sd || !sd.Sc.Has(ArchBishopSc.DupleLight) || SkillTree.Check(sd, CD_PETITIO) is not (var lv and > 0)) return;
        if (map.Random.Next(100) >= 20) return;
        UnitSkill.CastEndDamageId(map, src, target, CD_PETITIO, lv, tick, 0);
        ThirdJobExtras.AutocastAfter(map, src, CD_PETITIO, lv, tick);
    }

    // ---- skill_calc_heal ----

    /// <summary>skill.cpp:562-568: the base heal of Mediale Votum and Dilectio Heal; null for other skills.</summary>
    public static int? HealBase(BattleUnit src, int skillId) =>
        skillId is CD_MEDIALE_VOTUM or CD_DILECTIO_HEAL ? (src.Level + src.Status.Int) / 5 * 30 : null;

    /// <summary>skill_calc_heal's hp_bonus for these skills (RENEWAL): HP_MEDITATIO, SC_OFFERTORIUM, SC_MEDIALE.</summary>
    public static int HealBonus(BattleUnit src, int skillId)
    {
        if (skillId is not (CD_MEDIALE_VOTUM or CD_DILECTIO_HEAL)) return 0;
        var bonus = 2 * Lv(src, HP_MEDITATIO); // skill.cpp:565-566
        if (src.Unit is { } u)
        {
            if (u.Sc.Get(ArchBishopSc.Offertorium) is { } off) bonus += off.Val2; // skill.cpp:656-662
            if (skillId == CD_MEDIALE_VOTUM && u.Sc.Get(CardinalSc.Mediale) is { } med) bonus += med.Val2; // 664-665
        }
        return bonus;
    }

    /// <summary>skill_calc_heal's global_bonus (skill.cpp:743-744): Dilectio Heal 1.15 + 0.05 a level.</summary>
    public static float HealGlobal(int skillId, int lv) => skillId == CD_DILECTIO_HEAL ? 1 + 0.15f + 0.05f * lv : 1f;

    private static void HealOne(MapInstance map, Unit src, Unit target, int skillId, int lv)
    {
        var heal = MagicAttack.Heal(Combat.Side(src), Combat.Side(target), map.Data!, new MapBattleRandom(map.Random), skillId, lv, heal: true);
        UnitSkill.NoDamage(map, null, target, SkillIds.AL_HEAL, heal);
        SkillHelpers.Heal(map, target, heal, 0);
    }

    // ---- skills ----

    /// <summary>CD_REPARATIO (reparatio.cpp): a player's HP to full, nothing on an immune target.</summary>
    public sealed class Reparatio() : SkillImpl(CD_REPARATIO)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is not Player)
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                return;
            }
            var heal = RebellionSkills.StatusIsImmune(map, target) == 0 ? Combat.Side(target).Status.MaxHp : 0;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.NoDamage(map, null, target, SkillIds.AL_HEAL, heal);
            SkillHelpers.Heal(map, target, heal, 0);
        }
    }

    /// <summary>CD_MEDIALE_VOTUM (medialevotum.cpp): SC_MEDIALE on the caster; its timer (flag 1) heals the party.</summary>
    public sealed class MedialeVotum() : StatusSkillImpl(CD_MEDIALE_VOTUM)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0)
            {
                base.CastEndNoDamageId(map, src, target, lv, tick, flag);
                return;
            }
            PartyHeal(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>The flag&amp;1 half of Mediale Votum and Dilectio Heal: alone (or flag&amp;2) heal the target, in a party
    /// heal every member in the splash area.</summary>
    private static void PartyHeal(MapInstance map, Unit src, Unit target, int skillId, int lv, long tick, int flag)
    {
        var sd = src as Player;
        if (sd is null || (sd.Character.PartyId ?? 0) == 0 || (flag & 2) != 0)
        {
            HealOne(map, src, target, skillId, lv);
            return;
        }
        var splash = map.Data!.Skills.Get(skillId)!.GetSplash(lv);
        PriestSkills.ForEachPartyMember(map, sd, splash,
            m => UnitSkill.CastEndNoDamageId(map, src, m, skillId, lv, tick, flag | SkillFlag.BctParty | 3));
    }

    /// <summary>CD_DILECTIO_HEAL (dilectioheal.cpp): the animation on the target, then the party heal around it.</summary>
    public sealed class DilectioHeal() : SkillImpl(CD_DILECTIO_HEAL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                PartyHeal(map, src, target, SkillId, lv, tick, flag);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndNoDamageId(map, target, target, SkillId, lv, tick, 1); // skill_castend_nodamage_id(target, target, ...)
        }
    }

    /// <summary>CD_COMPETENTIA (competentia.cpp): 20% a level of Max HP and SP, and SC_COMPETENTIA, on the party.</summary>
    public sealed class Competentia() : SkillImpl(CD_COMPETENTIA)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            if (sd is null || (sd.Character.PartyId ?? 0) == 0 || (flag & 1) != 0)
            {
                var st = Combat.Side(target).Status;
                var hp = (int)((long)st.MaxHp * (20 * lv) / 100);
                var sp = (int)((long)st.MaxSp * (20 * lv) / 100);
                UnitSkill.NoDamage(map, null, target, SkillIds.AL_HEAL, hp);
                SkillHelpers.Heal(map, target, hp, 0);
                UnitSkill.NoDamage(map, null, target, SkillIds.MG_SRECOVERY, sp);
                SkillHelpers.Heal(map, target, 0, sp);
                UnitSkill.NoDamage(map, target, target, SkillId, lv,
                    StatusChange.ScStart1(map, src, target, CardinalSc.Competentia, 100, lv, UnitSkill.Time(map, SkillId, lv)));
                return;
            }
            PriestSkills.ForEachPartyMember(map, sd, map.Data!.Skills.Get(SkillId)!.GetSplash(lv),
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
        }
    }

    /// <summary>A SplashSkillImpl whose splashSearch shows clif_skill_nodamage first.</summary>
    public abstract class Splash(int skillId, bool animation) : SplashSkillImpl(skillId)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            if (animation) UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>CD_ARBITRIUM (arbitrium.cpp).</summary>
    public sealed class Arbitrium() : Splash(CD_ARBITRIUM, false)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1200 * lv;
            ratio += 10 * src.Status.Spl;
            ratio += 35 * Lv(src, CD_FIDUS_ANIMUS) * lv;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>CD_ARBITRIUM_ATK (arbitrium.cpp).</summary>
    public sealed class ArbitriumAttack() : Splash(CD_ARBITRIUM_ATK, false)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1750 * lv + 10 * src.Status.Spl;
            ratio += 50 * Lv(src, CD_FIDUS_ANIMUS) * lv;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>CD_EFFLIGO (effligo.cpp): a single weapon hit, more on undead and demons.</summary>
    public sealed class Effligo() : WeaponSkillImpl(CD_EFFLIGO)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var mace = Lv(src, CD_MACE_BOOK_M);
            ratio += -100 + 1800 * lv;
            ratio += 7 * src.Status.Pow;
            ratio += 8 * mace;
            if (target.Race is RcUndead or RcDemon)
            {
                ratio += 200 * lv;
                ratio += 7 * mace;
            }
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>CD_PETITIO (petitio.cpp).</summary>
    public sealed class Petitio() : Splash(CD_PETITIO, true)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1375 * lv;
            ratio += Lv(src, CD_MACE_BOOK_M) * 50 * lv;
            ratio += 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>CD_FRAMEN (framen.cpp).</summary>
    public sealed class Framen() : Splash(CD_FRAMEN, true)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1550 * lv;
            ratio += 5 * Lv(src, CD_FIDUS_ANIMUS) * lv;
            ratio += 5 * src.Status.Spl;
            if (target.Race is RcUndead or RcDemon) ratio += 50 * lv;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>CD_DIVINUS_FLOS (divinusflos.cpp).</summary>
    public sealed class DivinusFlos() : Splash(CD_DIVINUS_FLOS, true)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 4000 * lv;
            ratio += 70 * Lv(src, CD_FIDUS_ANIMUS);
            ratio += 10 * src.Status.Spl;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>CD_PNEUMATICUS_PROCELLA (pneumaticusprocella.cpp): a ground unit that hits enemies standing in it.</summary>
    public sealed class PneumaticusProcella() : SkillImpl(CD_PNEUMATICUS_PROCELLA)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0); // flag |= 1 only keeps the ammo; skill_unitsetting gets 0 (pneumaticusprocella.cpp:16-18)

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var fidus = Lv(src, CD_FIDUS_ANIMUS);
            ratio += -100 + 150 + 2100 * lv + 10 * src.Status.Spl;
            ratio += 3 * fidus;
            if (target.Race is RcUndead or RcDemon)
            {
                ratio += 50 + 150 * lv;
                ratio += 2 * fidus;
            }
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>skill_unit_onplace_timer, UNT_PNEUMATICUS_PROCELLA (skill.cpp:6808): a plain skill_attack from the unit.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (g.SkillId != CD_PNEUMATICUS_PROCELLA) return false;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !hit()) return true;
        SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
        return true;
    }
}

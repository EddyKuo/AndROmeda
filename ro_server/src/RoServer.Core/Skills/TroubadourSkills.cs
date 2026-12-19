// Troubadour / Trouvere skills. Ported from rathena src/map/skills/archer/roseblossom.cpp (TR_ROSEBLOSSOM and
// TR_ROSEBLOSSOM_ATK), rhythmshooting.cpp, metallicfury.cpp, rhythmicalwave.cpp, retrospection.cpp, geffenianocturn.cpp,
// ainrhapsody.cpp, rokicapriccio.cpp, nipelheimrequiem.cpp, musicalinterlude.cpp, jawaiiserenade.cpp, pronmarch.cpp and
// skill_factory_archer.cpp:301-331 (TR_KVASIR_SONATA, TR_MYSTIC_SYMPHONY are StatusSkillImpl) (commit 1c33058), GPL-3.0,
// with:
//   skill.cpp: skill_check_condition_char_sub 7961-7972 (a song partner is a Troubadour / Trouvere of the other sex in
//   the party, alive and able to cast, within AREA_SIZE) and skill_check_pc_partner 8005-8071 (no average level for
//   TR_GEF_NOCTURN .. TR_PRON_MARCH); skill_check_condition_castbegin 8348-8359 (SC_KVASIR_SONATA skips the chorus and
//   ensemble partner checks); skill_get_requirement 9773-9774 (a song recast by Retrospection costs 30 % less SP);
//   unit.cpp:2313-2321 (Retrospection needs the last song still learned and marks skill_id_old).
//   status.cpp: start values 12897-12916, SC_ROSEBLOSSOM ending by its timer 13667-13674 (TR_ROSEBLOSSOM_ATK from the
//   singer), speed 8189-8191 (SC_JAWAII_SERENADE), P.ATK 8559-8560, S.MATK 8596-8597, RES 8633-8634 / 8639-8640,
//   MRES 8663-8664.
// SC_MYSTIC_SYMPHONY doubles the ratios (and + 50 % on fish and demi-humans); Sound Blend (MinstrelSkills.cs) reads it too.
// The AP these skills give, with Stage Manner and Retrospection, is Status/ApPort.GiveApId; TR_STAGE_MANNER's P.ATK and
// S.MATK is StatusCalcPort.TraitPassives.
// skill_dummy2skill_id (TR_ROSEBLOSSOM_ATK -> TR_ROSEBLOSSOM) is in SkillDummy.cs, the DMG_SPLASH packet of
// TR_ROSEBLOSSOM_ATK (skill.cpp:3116-3118) in SkillAttack.Attack. Left out: SC_HANDICAPSTATE_DEPRESSION / _MISFORTUNE start but do nothing in rathena's
// status_calc yet.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.RaceType;

namespace RoServer.Core.Skills;

/// <summary>The Troubadour / Trouvere sc_type values (status.hpp).</summary>
public static class TroubadourSc
{
    public const int MysticSymphony = 835, KvasirSonata = 836, GefNocturn = 838, AinRhapsody = 839, MusicalInterlude = 840,
        JawaiiSerenade = 841, PronMarch = 842, RoseBlossom = 843, HandicapstateMisfortune = 781, HandicapstateDepression = 783;
}

public static class TroubadourSkills
{
    public const int TR_STAGE_MANNER = 5349, TR_RETROSPECTION = 5350, TR_MYSTIC_SYMPHONY = 5351, TR_KVASIR_SONATA = 5352,
        TR_ROSEBLOSSOM = 5353, TR_ROSEBLOSSOM_ATK = 5354, TR_RHYTHMSHOOTING = 5355, TR_METALIC_FURY = 5356, TR_GEF_NOCTURN = 5358,
        TR_ROKI_CAPRICCIO = 5359, TR_AIN_RHAPSODY = 5360, TR_MUSICAL_INTERLUDE = 5361, TR_JAWAII_SERENADE = 5362,
        TR_NIPELHEIM_REQUIEM = 5363, TR_PRON_MARCH = 5364, TR_RHYTHMICAL_WAVE = 6521;
    private const int AreaSize = 14;
    /// <summary>MAPID_TROUBADOURTROUVERE: Troubadour, Trouvere.</summary>
    private static readonly HashSet<int> TroubadourJobs = [4263, 4264];

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(TR_MYSTIC_SYMPHONY));
        add(new StatusSkillImpl(TR_KVASIR_SONATA));
        add(new RoseBlossom());
        add(new RoseBlossomAttack());
        add(new RhythmShooting());
        add(new MetallicFury());
        add(new RhythmicalWave());
        add(new Retrospection());
        add(new EnemySong(TR_GEF_NOCTURN, null));
        add(new EnemySong(TR_AIN_RHAPSODY, null));
        add(new EnemySong(TR_ROKI_CAPRICCIO, Sc.Confusion));
        add(new EnemySong(TR_NIPELHEIM_REQUIEM, Sc.Curse));
        add(new PartySong(TR_MUSICAL_INTERLUDE));
        add(new PartySong(TR_JAWAII_SERENADE));
        add(new PartySong(TR_PRON_MARCH));
    }

    private static int StageManner(BattleUnit u) => u.Unit is Player sd ? SkillTree.Check(sd, TR_STAGE_MANNER) : 0;

    /// <summary>The SC_MYSTIC_SYMPHONY part after RE_LVL_DMOD: double, then + 50 % on fish and demi-humans.</summary>
    private static void Mystic(BattleUnit src, BattleUnit target, ref int ratio)
    {
        if (src.Unit?.Sc.Has(TroubadourSc.MysticSymphony) != true) return;
        ratio *= 2;
        if (target.Status.Race is RcFish or RcDemihuman) ratio += ratio * 50 / 100;
    }

    private static bool SoundBlended(BattleUnit target) => target.Unit?.Sc.Has(MinstrelSc.SoundBlend) == true;

    /// <summary>skill_check_pc_partner for the TR_ songs: a partner gives flag 2 (stronger statuses).</summary>
    public static bool HasPartner(MapInstance map, Player sd)
    {
        if (map.Data?.Battle.Get("player_skill_partner_check", 1) == 0 || UnitSkill.SkillUnconditional(map, sd)) return true;
        if (sd.Character.PartyId is not > 0) return false;
        return map.Units.OfType<Player>().Any(t => t != sd && !t.IsDead && t.Character.PartyId == sd.Character.PartyId
            && t.Character.Sex != sd.Character.Sex && TroubadourJobs.Contains(t.Character.Class)
            && Math.Abs(t.X - sd.X) <= AreaSize && Math.Abs(t.Y - sd.Y) <= AreaSize && t.Sc.CantCast == 0);
    }

    /// <summary>The singer remembers the song for Retrospection, then looks for a partner.</summary>
    private static int Sing(MapInstance map, Player sd, int skillId, int lv, int flag)
    {
        sd.SkillState.SkillIdSong = skillId;
        sd.SkillState.SkillLvSong = lv;
        return HasPartner(map, sd) ? flag | 2 : flag;
    }

    public sealed class RoseBlossom() : WeaponSkillImpl(TR_ROSEBLOSSOM)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 + 2000 * lv;
            if (StageManner(src) > 0) ratio += 3 * src.Status.Con;
            if (SoundBlended(target)) ratio += 200 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            Mystic(src, target, ref ratio);
        }

        /// <summary>The seed only blooms on a hit: SC_ROSEBLOSSOM (val2 the attack, val3 the singer); Sound Blend ends.</summary>
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            StatusChange.ScStart4(map, src, target, TroubadourSc.RoseBlossom, 100, lv, TR_ROSEBLOSSOM_ATK, src.Id, 0, UnitSkill.Time(map, SkillId, lv));
            StatusChange.End(map, target, MinstrelSc.SoundBlend);
        }
    }

    public sealed class RoseBlossomAttack() : SplashSkillImpl(TR_ROSEBLOSSOM_ATK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 550 + 3850 * lv;
            if (StageManner(src) > 0) ratio += 3 * src.Status.Con;
            if (SoundBlended(target)) ratio += 200 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            Mystic(src, target, ref ratio);
        }
    }

    public sealed class RhythmShooting() : WeaponSkillImpl(TR_RHYTHMSHOOTING)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 550 + 950 * lv;
            if (StageManner(src) > 0) ratio += 5 * src.Status.Con;
            if (SoundBlended(target)) ratio += 300 + 100 * lv + 2 * src.Status.Con;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            Mystic(src, target, ref ratio);
        }
    }

    /// <summary>TR_METALIC_FURY: a magic splash; much stronger on a Sound Blended target. Takes the arrow's element (Element).</summary>
    public sealed class MetallicFury() : SplashSkillImpl(TR_METALIC_FURY)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 3850 * lv;
            if (SoundBlended(target)) ratio += 800 * lv + 2 * StageManner(src) * src.Status.Spl;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>TR_RHYTHMICAL_WAVE: a magic splash around the target (BL_CHAR|BL_SKILL); the arrow is used up here.</summary>
    public sealed class RhythmicalWave() : SkillImpl(TR_RHYTHMICAL_WAVE)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            if ((flag & 1) != 0)
            {
                SkillAttack.Attack(map, SkillAttack.TypeOf(sk), src, src, target, SkillId, lv, tick, flag);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, sk.GetSplash(lv), src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f),
                skillUnits: true);
            if (src is Player sd) Ammo.Consume(map, sd, SkillId, lv); // magic hits reset arrow_atk, so consume here
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 250 + 3650 * lv;
            ratio += StageManner(src) * 25;
            ratio += 5 * src.Status.Spl;
            if (src.Unit?.Sc.Has(TroubadourSc.MysticSymphony) == true) ratio += 200 + 1000 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    public sealed class Retrospection() : SkillImpl(TR_RETROSPECTION)
    {
        /// <summary>unit_skilluse_id2 (unit.cpp:2313-2321): the last song must still be learned.</summary>
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            var st = p.SkillState;
            if (st.SkillIdSong == 0 || SkillTree.Check(p, st.SkillIdSong) <= 0)
            {
                UnitSkill.Fail(p, SkillId);
                return false;
            }
            st.SkillIdOld = SkillId;
            return true;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is Player sd) UnitSkill.UseId(map, src, src.Id, sd.SkillState.SkillIdSong, sd.SkillState.SkillLvSong);
        }
    }

    /// <summary>Geffenia Nocturn, Ain Rhapsody, Roki Capriccio, Nipelheim Requiem: on the enemies around the singer. Roki and
    /// Nipelheim roll their own status (4 % a level) and a handicap state (5 % a level, doubled with a partner) instead.</summary>
    public sealed class EnemySong(int skillId, int? sc) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                if (sc is { } own)
                {
                    var chance = 5 * lv * ((flag & 2) != 0 ? 2 : 1);
                    var handicap = SkillId == TR_ROKI_CAPRICCIO ? TroubadourSc.HandicapstateMisfortune : TroubadourSc.HandicapstateDepression;
                    StatusChange.ScStart1(map, src, target, own, 4 * lv, lv, UnitSkill.Time(map, SkillId, lv));
                    StatusChange.ScStart1(map, src, target, handicap, chance, lv, UnitSkill.Time2(map, SkillId, lv));
                }
                else
                    StatusChange.ScStart4(map, src, target, map.Data!.Skills.Get(SkillId)!.Sc, 100, lv, 0, flag, 0, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            if (src is not Player sd) return;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            flag = Sing(map, sd, SkillId, lv, flag);
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, src, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, f));
        }
    }

    /// <summary>Musical Interlude, Jawaii Serenade, Pron March: the singer's party around, or the target alone.</summary>
    public sealed class PartySong(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd || sd.Character.PartyId is not > 0 || (flag & 1) != 0)
            {
                StatusChange.ScStart4(map, src, target, map.Data!.Skills.Get(SkillId)!.Sc, 100, lv, 0, flag, 0, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            flag = Sing(map, sd, SkillId, lv, flag);
            var f = flag | SkillFlag.BctParty | 1;
            PriestSkills.ForEachPartyMember(map, sd, map.Data!.Skills.Get(SkillId)!.GetSplash(lv),
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, f));
        }
    }

    // ---- hooks (ThirdJobHooks2.cs) ----

    /// <summary>status_change_start values (status.cpp:12897-12916); val3 bit 2 = the singer had a partner.</summary>
    public static void StartValues(int type, int val1, ref int val2, int val3)
    {
        switch (type)
        {
            case TroubadourSc.GefNocturn or TroubadourSc.AinRhapsody: val2 = 10 * val1; break; // MRES / RES down
            case TroubadourSc.MusicalInterlude: val2 = 5 + 5 * val1; break; // RES up
            case TroubadourSc.JawaiiSerenade or TroubadourSc.PronMarch: val2 = 3 * val1; break; // S.MATK / P.ATK up
            default: return;
        }
        if ((val3 & 2) != 0) val2 *= 2;
    }

    /// <summary>status_calc_patk 8559-8560, smatk 8596-8597, res 8633-8634 / 8639-8640, mres 8663-8664.</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(TroubadourSc.PronMarch) is { } pm) s.Patk = Math.Clamp(s.Patk + pm.Val2, 0, short.MaxValue);
        if (sc.Get(TroubadourSc.JawaiiSerenade) is { } js) s.Smatk = Math.Clamp(s.Smatk + js.Val2, 0, short.MaxValue);
        if (sc.Get(TroubadourSc.MusicalInterlude) is { } mi) s.Res = Math.Clamp(s.Res + mi.Val2, 0, short.MaxValue);
        if (sc.Get(TroubadourSc.AinRhapsody) is { } ar) s.Res = Math.Clamp(s.Res - ar.Val2, 0, short.MaxValue);
        if (sc.Get(TroubadourSc.GefNocturn) is { } gn) s.Mres = Math.Clamp(s.Mres - gn.Val2, 0, short.MaxValue);
    }

    /// <summary>status_calc_speed (status.cpp:8189-8191): SC_JAWAII_SERENADE at least + 25 %.</summary>
    public static int Haste(StatusChanges sc) => sc.Has(TroubadourSc.JawaiiSerenade) ? 25 : 0;

    /// <summary>status_change_end of SC_ROSEBLOSSOM by its timer (status.cpp:13667-13674): the rose blooms.</summary>
    public static void TimedOut(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        if (e.Type != TroubadourSc.RoseBlossom || map.Find(e.Val3) is not { } src) return;
        UnitSkill.CastEndDamageId(map, src, bl, e.Val2, e.Val1, now, SkillFlag.Level);
    }

    /// <summary>modifyElement (metallicfury.cpp, rhythmicalwave.cpp): a player's hit takes the arrow's element.</summary>
    public static bool ArrowElement(int skillId) => skillId is TR_METALIC_FURY or TR_RHYTHMICAL_WAVE;

    /// <summary>skill_check_condition_castbegin (skill.cpp:8349, 8355): SC_KVASIR_SONATA needs no partner.</summary>
    public static bool NoPartnerNeeded(Player sd) => sd.Sc.Has(TroubadourSc.KvasirSonata);
}

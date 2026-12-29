// Bard and Dancer skills (Renewal songs). Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/archer/skill_factory_archer.cpp:149-213 and the song classes there (perfecttablature.cpp,
//     impressiveriff.cpp, magicstrings.cpp, songoflutie.cpp, focusballet.cpp, slowgrace.cpp, ladyluck.cpp,
//     gypsyskiss.cpp, unchainedserenade.cpp, hipshaker.cpp, lullaby.cpp, battletheme.cpp, harmoniclick.cpp,
//     acousticrhythm.cpp, mentalsensing.cpp, downtempo.cpp, classicalpluck.cpp, powerchord.cpp, amp.cpp, encore.cpp,
//     melodystrike.cpp, slingingarrow.cpp, pangvoice.cpp, winkofcharm.cpp, unbarringoctave.cpp, dazzler.cpp);
//   src/map/skill.cpp:4278-4354 (skill_apply_songs, skill_castend_song: RENEWAL songs are an area buff around the caster),
//     7900-8075 (skill_check_condition_char_sub / skill_check_pc_partner: the ensemble partner), 8354-8359 (castbegin),
//     3738-3742 / 10871-10897 (Frost Joker / Scream 3 s later), 9600-9625 / 9771-9772 / 9812-9813 / 9941 (SP and gem rules);
//   src/map/unit.cpp:2239-2247 (Encore needs the last dance);
//   src/map/status.cpp:11080-11125 (song values, RENEWAL), 2187 / 2196 (Ensemble Fatigue, Loki's Veil block skills),
//     3202 / 3373 / 4662 / 4864 / 7345 / 7511 / 7553 / 7633 / 7729 / 7756 / 7774 / 7868 / 8070 / 8084 / 8257 / 8288 / 8291
//     (the bonuses), skill.cpp:10332 / 10462 (Poem of Bragi cast and delay).
//
// Coverage (Bard 19 / Dancer 20):
//   BA_WHISTLE, BA_ASSASSINCROSS, BA_POEMBRAGI, BA_APPLEIDUN, DC_HUMMING, DC_DONTFORGETME, DC_FORTUNEKISS,
//   DC_SERVICEFORYOU   done (party buffs; DONTFORGETME on enemies)
//   BA_DISSONANCE, DC_UGLYDANCE   done (enemy area: magic hit with the Job level ratio / SP drain)
//   BD_LULLABY, BD_ETERNALCHAOS, BD_ROKISWEIL, BD_DRUMBATTLEFIELD, BD_RINGNIBELUNGEN, BD_SIEGFRIED, BD_RICHMANKIM,
//   BD_INTOABYSS   done as ensembles (partner of the other sex in the same party next to the caster, average level,
//                  SC_ENSEMBLEFATIGUE on both); SC_NIBELUNGEN's random effect (RINGNBL_*: HIT, FLEE, max HP / SP,
//                  ASPD, all stats, ATK / MATK rate, the mastery ATK, regen, SP cost),
//                  SC_SIEGFRIED's element and status resistances, SC_RICHMANKIM's EXP (Items/MobRewards.cs)
//   BD_ADAPTATION   done (SC_ADAPTATION: songs cost 20% less SP)
//   BD_ENCORE       done (recasts the last dance for half the SP)
//   BA_MUSICALSTRIKE, DC_THROWARROW   done (Renewal ratios)
//   BA_PANGVOICE, DC_WINKCHARM   done (Renewal: confusion + bleeding / confusion + hallucination on players; charm on mobs)
//   BA_FROSTJOKER, DC_SCREAM     done (freeze / stun on everyone around 3 s later; party members a quarter of the chance)
//   BA_MUSICALLESSON, DC_DANCINGLESSON   passives (WeaponAttack.AddMastery, the SP rate and SC_DANCING's speed below)
// The CG_* skills are in ClownSkills.cs. Left out: SC_LONGING (pre-renewal only).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>sc_type values the song code uses (status.hpp).</summary>
public static class BardSc
{
    public const int RichmanKim = 166, EternalChaos = 167, DrumBattle = 168, Nibelungen = 169, Rokisweil = 170, IntoAbyss = 171,
        Siegfried = 172, Whistle = 173, AssnCros = 174, PoemBragi = 175, AppleIdun = 176, Humming = 178, DontForgetMe = 179,
        Fortune = 180, Service4U = 181, Hallucination = 52, WinkCharm = 161, Adaptation = 702, EnsembleFatigue = 745;
}

public static class BardSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        foreach (var id in new[]
        {
            SkillIds.BA_WHISTLE, SkillIds.BA_ASSASSINCROSS, SkillIds.BA_POEMBRAGI, SkillIds.BA_APPLEIDUN, SkillIds.DC_HUMMING,
            SkillIds.DC_DONTFORGETME, SkillIds.DC_FORTUNEKISS, SkillIds.DC_SERVICEFORYOU, SkillIds.DC_UGLYDANCE,
            SkillIds.BD_ETERNALCHAOS, SkillIds.BD_ROKISWEIL, SkillIds.BD_DRUMBATTLEFIELD, SkillIds.BD_RINGNIBELUNGEN,
            SkillIds.BD_SIEGFRIED, SkillIds.BD_RICHMANKIM, SkillIds.BD_INTOABYSS,
        })
            add(new Song(id));
        add(new Dissonance());
        add(new Lullaby());
        add(new UglyDance());
        add(new StatusSkillImpl(SkillIds.BD_ADAPTATION));
        add(new Encore());
        add(new RatioSkill(SkillIds.BA_MUSICALSTRIKE));
        add(new RatioSkill(SkillIds.DC_THROWARROW));
        add(new PangVoice());
        add(new WinkCharm());
        add(new JokeScream(SkillIds.BA_FROSTJOKER, 0));
        add(new JokeScream(SkillIds.DC_SCREAM, 100));
    }

    public static bool IsSong(SkillData s) => s.Inf2.Contains("IsSong") || s.Inf2.Contains("IsEnsemble");

    /// <summary>skill_castend_song (skill.cpp:4313-4354).</summary>
    public static int CastEndSong(MapInstance map, Unit src, int skillId, int lv, long tick)
    {
        if (src is not Player sd || map.Data!.Skills.Get(skillId) is not { } s || !IsSong(s)) return 0;
        var flag = skillId switch
        {
            SkillIds.BD_ROKISWEIL => SkillFlag.BctEnemy | SkillFlag.BctWos, // skill.cpp:4331-4332
            SkillIds.BD_LULLABY or SkillIds.BD_ETERNALCHAOS or SkillIds.BA_DISSONANCE or SkillIds.DC_UGLYDANCE or SkillIds.DC_DONTFORGETME => SkillFlag.BctEnemy,
            _ => SkillFlag.BctParty,
        };
        UnitSkill.NoDamage(map, src, src, skillId, lv);
        sd.SkillState.SkillIdDance = skillId;
        sd.SkillState.SkillLvDance = lv;
        if (s.Inf2.Contains("IsEnsemble")) lv = PartnerCast(map, sd, s, lv);
        var count = 0;
        var splash = s.GetSplash(lv);
        foreach (var t in map.UnitsInRange(src.X, src.Y, splash).Where(u => u is Player or Mob or Companion && Combat.CheckDistance(src, u, splash)).ToList())
            if (Targets(src, t, flag) && Apply(map, src, t, skillId, lv, tick)) count++;
        return count;
    }

    /// <summary>
    /// battle_check_target with BCT_PARTY as rathena reads it: the caster itself and members of the caster's party
    /// (battle.cpp:8137, 8151-8155). SkillAttack.CheckTarget treats BCT_PARTY as any non-enemy, so songs check here.
    /// </summary>
    private static bool Targets(Unit src, Unit target, int flag)
    {
        if ((flag & SkillFlag.BctWos) != 0 && src == target) return false; // battle.cpp:7889-7890
        if ((flag & SkillFlag.BctEnemy) != 0 && SkillAttack.CheckTarget(src, target, SkillFlag.BctEnemy)) return true;
        if ((flag & SkillFlag.BctParty) == 0 || target.IsDead || target.Map is null) return false;
        if (src == target) return true;
        return src is Player sp && target is Player tp && sp.Character.PartyId is > 0 && sp.Character.PartyId == tp.Character.PartyId;
    }

    // Ported from rathena src/map/skill.cpp:4278-4305 (commit 1c33058), GPL-3.0
    private static bool Apply(MapInstance map, Unit src, Unit target, int skillId, int lv, long tick)
    {
        switch (skillId)
        {
            case SkillIds.BA_DISSONANCE:
                SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, skillId, lv, tick, 0);
                return true;
            case SkillIds.DC_UGLYDANCE:
            case SkillIds.BD_LULLABY:
                SkillAttack.AdditionalEffect(map, src, target, skillId, lv, (int)BattleFlagType.Misc | 0x40 | 0x100, DamageLevel.Def, tick);
                return true;
            default:
                var sc = map.Data!.Skills.Get(skillId)!.Sc;
                return sc >= 0 && StatusChange.ScStart1(map, src, target, sc, 100, lv, UnitSkill.Time(map, skillId, lv));
        }
    }

    /// <summary>skill_check_condition_char_sub's ensemble branch: a partner next to the caster, or null.</summary>
    // Ported from rathena src/map/skill.cpp:7900-7999 (commit 1c33058), GPL-3.0
    private static (Player Partner, int Lv)? FindPartner(MapInstance map, Player sd, int skillId, int range)
    {
        var data = map.Data!;
        foreach (var tsd in map.Units.OfType<Player>())
        {
            if (tsd == sd || !Combat.CheckDistance(sd, tsd, range) || tsd.IsDead) continue;
            if (global::RoServer.Core.Units.Sitting.IsSitting(tsd) || !Combat.CanMove(tsd, map.Now)) continue; // pc_issit || !unit_can_move
            if (sd.Character.Sex == tsd.Character.Sex) continue;
            if (!data.Jobs.IsJob(data.Jobs.Get(tsd.Character.Class)?.MapId ?? 0, JobDb.SecondMask, "BARDDANCER")) continue;
            var lv = SkillTree.Check(tsd, skillId);
            if (lv <= 0 || tsd.Status.Weapon is not (WMusical or WWhip)) continue;
            if (sd.Character.PartyId is null or 0 || sd.Character.PartyId != tsd.Character.PartyId) continue;
            if (tsd.Sc.Has(164 /* SC_DANCING */)) continue;
            return (tsd, lv);
        }
        return null;
    }

    /// <summary>The ensemble partner next to the caster (skill_check_pc_partner), null without one or when the check is off.</summary>
    public static Player? EnsemblePartner(MapInstance map, Player sd, int skillId, int range) =>
        NoPartnerCheck(map, sd) ? null : FindPartner(map, sd, skillId, range)?.Partner;

    private static bool NoPartnerCheck(MapInstance map, Player sd) =>
        map.Data!.Battle.Get("player_skill_partner_check", 1) == 0 || UnitSkill.SkillUnconditional(map, sd);

    /// <summary>skill_check_pc_partner(.., 1, 0) in castbegin (skill.cpp:8354-8359): false = no partner (the message is sent).</summary>
    public static bool CheckEnsemble(MapInstance map, Player sd, SkillData s)
    {
        // the chorus check (skill.cpp:8348-8353); SC_KVASIR_SONATA needs no partner for either
        if (s.Id != MinstrelSkills.WM_GREAT_ECHO && s.Inf2.Contains("IsChorus") && !NoPartnerCheck(map, sd)
            && MinstrelSkills.ChorusPartners(map, sd).Count < 1 && !TroubadourSkills.NoPartnerNeeded(sd))
        {
            UnitSkill.Fail(sd, s.Id);
            return false;
        }
        if (!s.Inf2.Contains("IsEnsemble") || NoPartnerCheck(map, sd)) return true;
        if (FindPartner(map, sd, s.Id, 1) is not null || TroubadourSkills.NoPartnerNeeded(sd)) return true;
        UnitSkill.Fail(sd, s.Id);
        return false;
    }

    /// <summary>skill_check_pc_partner(.., 3, 1): the average level, and RENEWAL Ensemble Fatigue on both.</summary>
    private static int PartnerCast(MapInstance map, Player sd, SkillData s, int lv)
    {
        if (NoPartnerCheck(map, sd)) return lv;
        if (FindPartner(map, sd, s.Id, 3) is not var (partner, plv)) return lv;
        var time = UnitSkill.Time(map, SkillIds.CG_SPECIALSINGER, lv); // the single value fills every level (SkillDb.ParseNode)
        StatusChange.ScStart1(map, sd, sd, BardSc.EnsembleFatigue, 100, 1, time);
        StatusChange.ScStart1(map, sd, partner, BardSc.EnsembleFatigue, 100, 1, time);
        return (plv + lv) / 2; // the average of the two
    }

    /// <summary>skill_get_requirement / skill_consume_requirement SP changes for songs (skill.cpp:9600-9625, 9771, 9812).</summary>
    public static int AdjustSp(Player sd, SkillData s, int sp, bool baseSp)
    {
        var st = sd.SkillState;
        if (baseSp)
        {
            if (st.SkillIdOld == SkillIds.BD_ENCORE && s.Id == st.SkillIdDance) sp /= 2;
            if (st.SkillIdOld == TroubadourSkills.TR_RETROSPECTION && s.Id == st.SkillIdSong) sp -= sp * 30 / 100; // skill.cpp:9773-9774
            return sp;
        }
        if (sd.Sc.Has(BardSc.Adaptation) && s.Inf2.Contains("IsSong")) sp -= sp * 20 / 100; // RENEWAL
        return sp;
    }

    /// <summary>skill_consume_requirement type&amp;1: Adaptation and Encore cost no SP; the remembered Encore is cleared.</summary>
    public static bool FreeSp(Player sd, int skillId)
    {
        if (skillId is SkillIds.BD_ADAPTATION or SkillIds.BD_ENCORE) return true;
        var st = sd.SkillState;
        if (st.SkillIdOld == SkillIds.BD_ENCORE && skillId == st.SkillIdDance) st.SkillIdOld = 0;
        return false;
    }

    /// <summary>status_check_skilluse: Ensemble Fatigue and Loki's Veil block skills (status.cpp:2187, 2196).</summary>
    public static bool Allows(Unit src, int skillId) =>
        !(src.Sc.Has(BardSc.EnsembleFatigue) && skillId != SkillIds.CG_SPECIALSINGER)
        && !(src.Sc.Has(BardSc.Rokisweil) && skillId != SkillIds.BD_ADAPTATION);

    /// <summary>status_change_start's song values (status.cpp:11080-11125, RENEWAL).</summary>
    public static void StartValues(MapInstance map, int type, ref int val1, ref int val2, ref int val3)
    {
        switch (type)
        {
            case BardSc.EnsembleFatigue: val2 = 30; break; // SC_ENSEMBLEFATIGUE: speed and ASPD penalty
            case BardSc.RichmanKim: val2 = 10 + 10 * val1; break;
            case BardSc.DrumBattle: val2 = 15 + val1 * 5; val3 = val1 * 15; break;
            case BardSc.Nibelungen: val2 = map.Random.Next(RingNblMax); break; // see e_nibelungen_status (skill.hpp:430-443)
            case BardSc.Siegfried: val2 = val1 * 3; val3 = val1 * 5; break;
            case BardSc.Whistle: val2 = 18 + 2 * val1; val3 = (val1 + 1) / 2 * 10; break;
            case BardSc.AssnCros: val2 = val1 < 10 ? val1 * 2 - 1 : 20; break;
            case BardSc.PoemBragi: val2 = 2 * val1; val3 = 3 * val1; break;
            case BardSc.AppleIdun: val2 = val1 < 10 ? 9 + val1 : 20; val3 = 2 * val1; break;
            case BardSc.Humming: val2 = 4 * val1; break;
            case BardSc.DontForgetMe: val2 = 1 + 30 * val1; val3 = 5 + 2 * val1; break;
            case BardSc.Fortune: val2 = val1 * 10; break;
            case BardSc.Service4U: val2 = val1 < 10 ? 9 + val1 : 20; val3 = 5 + val1; break;
        }
    }

    public static bool HasStartValues(int type) => type is BardSc.EnsembleFatigue or (>= BardSc.RichmanKim and <= BardSc.Service4U);

    // ---- the bonuses (status_calc_*), each read by StatusChangeCalc ----
    // e_nibelungen_status (skill.hpp:430-443): SC_NIBELUNGEN val2 picks one of these at random (RENEWAL)
    public const int RingNblAspdRate = 1, RingNblAtkRate = 2, RingNblMatkRate = 3, RingNblHpRate = 4, RingNblSpRate = 5,
        RingNblAllStat = 6, RingNblHit = 7, RingNblFlee = 8, RingNblSpConsum = 9, RingNblHpRegen = 10, RingNblSpRegen = 11, RingNblMax = 12;

    /// <summary>The Ring of Nibelungen effect running on the unit, or 0.</summary>
    public static int Nibelungen(StatusChanges sc) => sc.Get(BardSc.Nibelungen)?.Val2 ?? 0;

    public static int Flee(StatusChanges sc) => (sc.Get(BardSc.Whistle)?.Val2 ?? 0)                    // status.cpp:7633
        + (Nibelungen(sc) == RingNblFlee ? 50 : 0);                                                     // status.cpp:7668-7669
    public static int Flee2(StatusChanges sc) => sc.Get(BardSc.Whistle)?.Val3 ?? 0;                    // status.cpp:7729
    public static int Hit(StatusChanges sc) => (sc.Get(BardSc.Humming)?.Val2 ?? 0)                     // status.cpp:7553
        + (Nibelungen(sc) == RingNblHit ? 50 : 0);                                                      // status.cpp:7590-7591
    /// <summary>RINGNBL_ALLSTAT: +15 to every stat (status.cpp:6808, 6881, 6942, 7022, 7095, 7156).</summary>
    public static int AllStat(StatusChanges sc) => Nibelungen(sc) == RingNblAllStat ? 15 : 0;
    /// <summary>RINGNBL_ATKRATE: base ATK + 20% (status.cpp:7321-7322).</summary>
    public static int BatkRate(StatusChanges sc) => Nibelungen(sc) == RingNblAtkRate ? 20 : 0;
    /// <summary>RINGNBL_MATKRATE: bMatkRate + 20 (status.cpp:4945-4946).</summary>
    public static int MatkRate(StatusChanges sc) => Nibelungen(sc) == RingNblMatkRate ? 20 : 0;
    /// <summary>RINGNBL_SPCONSUM: SP cost - 30% (skill.cpp skill_get_requirement).</summary>
    public static int SpConsumRate(StatusChanges sc) => Nibelungen(sc) == RingNblSpConsum ? 30 : 0;
    /// <summary>SC_NIBELUNGEN as a mastery (battle.cpp:3853-3856, RENEWAL): val2 added to the mastery ATK.</summary>
    public static int MasteryAtk(StatusChanges sc) => sc.Get(BardSc.Nibelungen)?.Val2 ?? 0;
    /// <summary>SC_SIEGFRIED: -val2% from water, earth, fire and wind (status.cpp:4803-4808, RENEWAL).</summary>
    public static int SiegfriedSubEle(StatusChanges sc) => sc.Get(BardSc.Siegfried)?.Val2 ?? 0;
    /// <summary>SC_SIEGFRIED status resistance (status.cpp:9903-9904, RENEWAL): val3 * 100 for the listed statuses.</summary>
    public static int SiegfriedScDef(StatusChanges sc, int type) =>
        type is Status.Sc.Blind or Status.Sc.StoneWait or Status.Sc.Freeze or Status.Sc.Stun or Status.Sc.Curse or Status.Sc.Sleep or Status.Sc.Silence
            ? (sc.Get(BardSc.Siegfried)?.Val3 ?? 0) * 100 : 0;
    /// <summary>SC_RICHMANKIM on the killer: + val2 % exp (mob.cpp:3090-3091, RENEWAL).</summary>
    public static int ExpBonus(StatusChanges sc) => sc.Get(BardSc.RichmanKim)?.Val2 ?? 0;
    public static int Critical(StatusChanges sc) => sc.Get(BardSc.Fortune)?.Val2 ?? 0;                 // status.cpp:7511
    /// <summary>SC_DRUMBATTLE adds equip ATK in Renewal (battle.cpp:4556-4557; status.cpp:7344-7347 is pre-Renewal).</summary>
    public static int EquipAtk(StatusChanges sc) => sc.Get(BardSc.DrumBattle)?.Val2 ?? 0;
    public static int Def(StatusChanges sc) => sc.Get(BardSc.DrumBattle)?.Val3 ?? 0;                   // status.cpp:7774
    public static int MaxHpRate(StatusChanges sc) => (sc.Get(BardSc.AppleIdun)?.Val2 ?? 0)             // status.cpp:3202
        + (Nibelungen(sc) == RingNblHpRate ? 30 : 0);                                                   // status.cpp:3237-3238
    public static int MaxSpRate(StatusChanges sc) => (sc.Get(BardSc.Service4U)?.Val2 ?? 0)             // status.cpp:3373
        + (Nibelungen(sc) == RingNblSpRate ? 30 : 0);                                                   // status.cpp:3360-3361
    /// <summary>The lesson of the player's sex raises MaxSP by 1 % a level (RENEWAL, status.cpp:3358-3359).</summary>
    public static int LessonSpRate(Player p) =>
        SkillTree.Check(p, p.Character.Sex == "M" ? SkillIds.BA_MUSICALLESSON : SkillIds.DC_DANCINGLESSON);
    public static int DspRate(StatusChanges sc) => sc.Get(BardSc.Service4U)?.Val3 ?? 0;                // status.cpp:4662
    public static int CastRate(StatusChanges sc) => sc.Get(BardSc.PoemBragi)?.Val2 ?? 0;               // skill.cpp:10332
    public static int DelayRate(StatusChanges sc) => sc.Get(BardSc.PoemBragi)?.Val3 ?? 0;              // skill.cpp:10462
    public static bool NoDef(StatusChanges sc) => sc.Has(BardSc.EternalChaos);                         // status.cpp:7756, 7868

    /// <summary>status_calc_speed slow-downs (status.cpp:8070, 8084).</summary>
    public static int Slow(StatusChanges sc) =>
        Math.Max(sc.Get(BardSc.EnsembleFatigue)?.Val2 ?? 0, sc.Get(BardSc.DontForgetMe)?.Val3 ?? 0);

    /// <summary>SC_DANCING of a player without SC_ENSEMBLEFATIGUE: 500 less 40 (50 with SL_BARDDANCER) a level of the lesson.</summary>
    // Ported from rathena src/map/status.cpp:8068-8078 (commit 1c33058), GPL-3.0
    public static int DanceSlow(Player p)
    {
        if (!p.Sc.Has(ClownSc.Dancing) || p.Sc.Has(BardSc.EnsembleFatigue)) return 0;
        var lesson = SkillTree.Check(p, p.Character.Sex == "M" ? SkillIds.BA_MUSICALLESSON : SkillIds.DC_DANCINGLESSON);
        return 500 - (SoulLinkerSkills.HasSpirit(p, SoulLinkerSkills.SL_BARDDANCER) ? 50 : 40) * lesson;
    }

    /// <summary>status_calc_aspd fixed (status.cpp:8257-8259): Impressive Riff raises the fixed bonus up to its value.</summary>
    public static int AspdFixed(StatusChanges sc, int bonus) =>
        sc.Get(BardSc.AssnCros) is { } ac && bonus < ac.Val2 ? bonus + ac.Val2 : bonus;

    /// <summary>status_calc_aspd percent (status.cpp:8288-8292).</summary>
    public static int AspdBonus(StatusChanges sc, bool isPc) =>
        -(isPc ? (sc.Get(BardSc.DontForgetMe)?.Val2 ?? 0) / 10 : 0) - (sc.Get(BardSc.EnsembleFatigue)?.Val2 ?? 0)
        + (Nibelungen(sc) == RingNblAspdRate ? 20 : 0); // status.cpp:8347-8348

    /// <summary>skill_timerskill for Frost Joker / Scream (skill.cpp:3738-3742, 10871-10897).</summary>
    public static void JokeScreamTimer(MapInstance map, Unit src, int skillId, int lv, int x, int y, long tick)
    {
        var range = map.Data!.Skills.Get(skillId)!.GetSplash(lv);
        foreach (var bl in map.UnitsInRange(x, y, range).Where(u => u is Player or Mob or Companion && Math.Abs(u.X - x) <= range && Math.Abs(u.Y - y) <= range).ToList())
        {
            if (bl == src || bl.IsDead) continue;
            if (bl is Player pl && (pl.Sc.Option & 0x40) != 0) continue; // OPTION_INVISIBLE (Madogear not ported)
            if (Targets(src, bl, SkillFlag.BctEnemy | SkillFlag.BctParty))
                SkillAttack.AdditionalEffect(map, src, bl, skillId, lv, (int)BattleFlagType.Misc, DamageLevel.Def, tick);
        }
    }

    public sealed class Song(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            CastEndSong(map, src, SkillId, lv, tick);
    }

    public sealed class Dissonance() : SkillImpl(SkillIds.BA_DISSONANCE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            CastEndSong(map, src, SkillId, lv, tick);

        // RENEWAL: 10 + 50 * lv, times the Job level / 10
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 10 + lv * 50;
            if (src.Player is { } sd) ratio = ratio * sd.Character.JobLevel / 10;
        }
    }

    public sealed class Lullaby() : SkillImpl(SkillIds.BD_LULLABY)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            CastEndSong(map, src, SkillId, lv, tick);

        // RENEWAL: 100% with the song's duration
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Sleep, 100, lv, UnitSkill.Time(map, SkillId, lv));
    }

    public sealed class UglyDance() : SkillImpl(SkillIds.DC_UGLYDANCE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            CastEndSong(map, src, SkillId, lv, tick);

        // RENEWAL: status_zap(target, 0, 2 * lv + 10)
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            var sp = 2 * lv + 10;
            if (target is Player tp) sp = Math.Min(sp, tp.Character.Sp);
            StatusChange.Charge(map, target, 0, sp);
        }
    }

    public sealed class Encore() : SkillImpl(SkillIds.BD_ENCORE)
    {
        /// <summary>unit_skilluse_id2 (unit.cpp:2239-2247): the last dance must still be learned.</summary>
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            var st = p.SkillState;
            if (st.SkillIdDance == 0 || SkillTree.Check(p, st.SkillIdDance) <= 0)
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
            if (src is Player sd) UnitSkill.UseId(map, src, src.Id, sd.SkillState.SkillIdDance, sd.SkillState.SkillLvDance);
        }
    }

    public sealed class RatioSkill(int skillId) : WeaponSkillImpl(skillId)
    {
        // RENEWAL: 10 + 40 * lv for Melody Strike and Slinging Arrow
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 10 + 40 * lv;
    }

    public sealed class PangVoice() : SkillImpl(SkillIds.BA_PANGVOICE)
    {
        // unit.cpp:2248-2254 (checked at cast start there; here when the cast ends)
        public override SkillFail? CheckTarget(Unit src, Unit target) => target is Mob m && m.Data.Class == MobClass.Boss ? SkillFail.Level : null;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            StatusChange.ScStart1(map, src, target, Sc.Confusion, 100, lv, UnitSkill.Time(map, SkillId, lv));
            StatusChange.ScStart1(map, src, target, Sc.Bleeding, 100, lv, UnitSkill.Time2(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>unit_can_attack (unit.cpp:3394-3395): a monster under SC_WINKCHARM does not attack the dancer (val2).</summary>
    public static bool Charmed(Unit src, Unit target) => src is not Player && src.Sc.Get(BardSc.WinkCharm) is { } e && e.Val2 == target.Id;

    public sealed class WinkCharm() : SkillImpl(SkillIds.DC_WINKCHARM)
    {
        public override SkillFail? CheckTarget(Unit src, Unit target) => target is Mob m && m.Data.Class == MobClass.Boss ? SkillFail.Level : null;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is Player)
            {
                StatusChange.ScStart1(map, src, target, Sc.Confusion, 100, lv, UnitSkill.Time(map, SkillId, lv));
                StatusChange.ScStart1(map, src, target, BardSc.Hallucination, 100, lv, UnitSkill.Time2(map, SkillId, lv));
            }
            else if (target is Mob)
            {
                // a chance from the level difference; the 0-damage event makes the monster turn to the caster
                if (StatusChange.ScStart2(map, src, target, BardSc.WinkCharm, Combat.Side(src).Level - Combat.Side(target).Level + 40,
                        lv, src.Id, UnitSkill.Time2(map, SkillId, lv)))
                    Combat.BattleDamage(map, src, target, 0, 1, DamageLevel.Def, tick);
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>Unbarring Octave / Dazzler: the effect lands 3 s later on everyone around.</summary>
    public sealed class JokeScream(int skillId, int extraRate) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillTimers.Add(map, src, tick + 3000, target.Id, src.X, src.Y, SkillId, lv, 0, flag);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            var rate = 150 + 50 * lv + extraRate; // Aegis accuracy (1000 = 100%)
            var duration = UnitSkill.Time2(map, SkillId, lv);
            if (Targets(src, target, SkillFlag.BctParty))
            {
                rate /= 4; // on party members: a quarter of the chance, the fixed duration
                duration = UnitSkill.Time(map, SkillId, lv);
            }
            var sc = map.Data!.Skills.Get(SkillId)!.Sc;
            if (sc >= 0) StatusChange.Start(map, src, target, sc, rate * 10, lv, 0, 0, 0, duration);
        }
    }
}

// Clown / Gypsy skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/archer/vulcanarrow.cpp (CG_ARROWVULCAN, RENEWAL ratio), shelteringbliss.cpp (CG_MOONLIT),
//     marionettecontrol.cpp (CG_MARIONETTE), wandofhermode.cpp (CG_HERMODE, RENEWAL: skill_castend_song),
//     tarotcardoffate.cpp (CG_TAROTCARD and skill_tarotcard), skilledspecialsinger.cpp (CG_SPECIALSINGER),
//     skill_factory_archer.cpp (the class each id maps to);
//   src/map/skill.cpp:4278-4354 (skill_apply_songs: Hermode clears the SCF_REMOVEONHERMODE statuses of the others,
//     skill_castend_song: BCT_PARTY|BCT_GUILD), 6192-6201 (skill_unitsetting's song_dance: SC_DANCING on the caster),
//     6616-6623 (UNT_MOONLIT knocks back whoever is not dancing it), 8567-8580 (Moonlit needs no wall around the caster),
//     9603 (Tarot Card takes its SP in the skill itself);
//   src/map/status.cpp:2178-2179 / 2198 (status_check_skilluse: Marionette, Hermode blocks support skills),
//     5636-5651 (RENEWAL: SC_DANCING of Moonlit stops the dancer moving), 6783-7134 (SC_MARIONETTE / SC_MARIONETTE2 stats),
//     4939-4940 (SC_INCMATKRATE), 7565-7566 (SC_INCHITRATE), 7673-7674 (SC_INCFLEERATE), 7782-7783 (SC_INCDEFRATE),
//     11060-11069 (SC_DANCING values), 11377-11410 (SC_MARIONETTE / SC_MARIONETTE2 values), 11483-11486 (SC_COMA),
//     13630-13660 (SC_DANCING end: the partner and the unit group), 13700-13712 (Marionette ends on both),
//     14409-14460 (SC_DANCING timer: Moonlit SP upkeep), 14541-14550 (Marionette: partner within 7 cells),
//     15324-15384 (status_change_clear_buffs); src/map/battle.cpp:1585-1586 (SC_HERMODE blocks magic),
//     4374-4375 (SC_INCATKRATE in battle_get_atkpercent).
//
// Coverage (Clown 4020 / Gypsy 4021):
//   CG_ARROWVULCAN    done (400 + 100 * lv, RE_LVL_DMOD)
//   CG_MOONLIT        done (UNT_MOONLIT knockback, SC_DANCING on the caster and the partner, no moving while dancing,
//                     4 * lv SP every 10 s, the wall check; no Ensemble Fatigue: RENEWAL gives it only when the caster is not dancing)
//   CG_MARIONETTE     done (half the caster's base stats to the target, capped at max_parameter; both end when apart
//                     more than 7 cells or when cast again; only Marionette usable by the caster, not usable by the target)
//   CG_HERMODE        done (RENEWAL song: SC_HERMODE on self, party and guild; others lose their RemoveOnHermode statuses;
//                     magic blocked, status_isimmune 100 in RebellionSkills.StatusIsImmune, no support skills)
//   CG_TAROTCARD      done (all 14 cards, SP only on success, SC_TAROTCARD immunity)
//   CG_SPECIALSINGER  done (ends SC_ENSEMBLEFATIGUE)
// The Lovers teleports monsters on their map too (unit_warp, Units/ScriptUnits.WarpOnMap).
// EFST_MOON and OPT3_MOONLIT for the dancers of Sheltering Bliss (status.cpp:11069-11070, 13158-13162, 13654-13655, 14044-14048).
// Tarot Card fails on an Emperium only when it is a guardian (guardian_data set, tarotcardoffate.cpp:38).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

/// <summary>The sc_type values the Clown / Gypsy code uses (status.hpp).</summary>
public static class ClownSc
{
    public const int Marionette = 126, Marionette2 = 127, Hermode = 158, Dancing = 164, Coma = 185, IncHitRate = 195,
        IncFleeRate = 197, IncAtkRate = 200, IncMatkRate = 201, IncDefRate = 202, TarotCard = 664;
}

public static class ClownSkills
{
    public const int CG_ARROWVULCAN = 394, CG_MOONLIT = 395, CG_MARIONETTE = 396, CG_HERMODE = 488, CG_TAROTCARD = 489;

    /// <summary>SCCB_* of status_change_clear_buffs (status.hpp:3178-3183).</summary>
    public const int SccbBuffs = 0x01, SccbDebuffs = 0x02, SccbRefresh = 0x04, SccbChemProtect = 0x08, SccbLuxanima = 0x10, SccbHermode = 0x20;

    private const int EfTarotCard1 = 523; // EF_TAROTCARD1 (script.hpp)
    private const int InfSupportSkill = 0x10;

    public static void Register(Action<SkillImpl> add)
    {
        add(new VulcanArrow());
        add(new ShelteringBliss());
        add(new MarionetteControl());
        add(new WandOfHermode());
        add(new TarotCardOfFate());
        add(new SkilledSpecialSinger());
    }

    // ---- skills ----

    public sealed class VulcanArrow() : WeaponSkillImpl(CG_ARROWVULCAN)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 400 + 100 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>CG_MOONLIT: the ensemble unit around the caster (a self skill placed on the caster's cell).</summary>
    public sealed class ShelteringBliss() : SkillImpl(CG_MOONLIT)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            // skill.cpp:8567-8580: no wall in the splash + 1 area around the caster
            var range = (map.Data!.Skills.Get(SkillId)?.GetSplash(lv) ?? 0) + 1;
            for (var dy = -range; dy <= range; dy++)
                for (var dx = -range; dx <= range; dx++)
                {
                    int x = p.X + dx, y = p.Y + dy;
                    if (x < 0 || y < 0 || x >= map.Cells.Width || y >= map.Cells.Height || !map.Cells.Walkable(x, y))
                    {
                        UnitSkill.Fail(p, SkillId);
                        return false;
                    }
                }
            return true;
        }

        // skill_castend_nodamage_id's default case (skill.cpp:4443-4445): a self skill with a unit is placed on the caster
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            CastEndPos2(map, src, src.X, src.Y, lv, tick, flag);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, beforeShow: g => StartDance(map, src, g, lv));

        // skill_unitsetting's dance part (skill.cpp:6191-6200): SC_DANCING on the caster, then skill_check_pc_partner(.., 1, 1).
        // In RENEWAL that branch gives CG_MOONLIT the partner's SC_DANCING and clif_skill_nodamage(tsd, *sd) - the partner
        // as source, the caster as target - and no Ensemble Fatigue (that is the else branch, skill.cpp:8037-8055).
        // Both come before the cells are shown. rAthena did so in acceptance batch 18; ro_server sent the cells first,
        // gave both dancers EFST_ENSEMBLEFATIGUE and sent the partner's ZC_USE_SKILL with the partner as target.
        // Ported from rathena src/map/skill.cpp:6191-6200, 8037-8055 (commit 1c33058), GPL-3.0
        private void StartDance(MapInstance map, Unit src, SkillUnitGroup g, int lv)
        {
            if (src is not Player sd) return;
            sd.SkillState.SkillIdDance = SkillId;
            sd.SkillState.SkillLvDance = lv;
            var limit = g.Limit + 1000;
            var partner = BardSkills.EnsemblePartner(map, sd, SkillId, 1);
            StatusChange.ScStart4(map, src, src, ClownSc.Dancing, 100, SkillId, g.GroupId, lv, partner?.Id ?? SkillFlag.BctSelf, limit);
            if (partner is null || !sd.Sc.Has(ClownSc.Dancing)) return;
            StatusChange.ScStart4(map, sd, partner, ClownSc.Dancing, 100, SkillId, g.GroupId, lv, sd.Id, limit);
            UnitSkill.NoDamage(map, partner, sd, SkillId, lv);
            partner.SkillState.SkillIdDance = SkillId;
            partner.SkillState.SkillLvDance = lv;
        }
    }

    public sealed class MarionetteControl() : SkillImpl(CG_MARIONETTE)
    {
        [ThreadStatic] private static bool _noConsume;

        public override bool SkipConsume(Unit src) => _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            var data = map.Data!;
            var sd = src as Player;
            if ((sd is not null && target is Player dstsd && dstsd.Character.Sex == sd.Character.Sex
                    && data.Jobs.IsJob(data.Jobs.Get(dstsd.Character.Class)?.MapId ?? 0, JobDb.SecondMask, "BARDDANCER"))
                || target.Sc.Has(Sc.Curse) || target.Sc.Has(Sc.Quagmire))
            {
                // not on a bard / dancer of the caster's sex, nor on a cursed or Quagmired target
                if (sd is not null) UnitSkill.Fail(sd, SkillId);
                _noConsume = true;
                return;
            }
            var time = UnitSkill.Time(map, SkillId, lv);
            var mine = src.Sc.Get(ClownSc.Marionette);
            var theirs = target.Sc.Get(ClownSc.Marionette2);
            if (mine is null && theirs is null)
            {
                StatusChange.ScStart1(map, src, src, ClownSc.Marionette, 100, target.Id, time);
                StatusChange.ScStart1(map, src, target, ClownSc.Marionette2, 100, src.Id, time);
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
            }
            else if (mine is not null && mine.Val1 == target.Id && theirs is not null && theirs.Val1 == src.Id)
            {
                StatusChange.End(map, src, ClownSc.Marionette);
                StatusChange.End(map, target, ClownSc.Marionette2);
            }
            else
            {
                if (sd is not null) UnitSkill.Fail(sd, SkillId);
                _noConsume = true;
            }
        }
    }

    /// <summary>CG_HERMODE (RENEWAL): skill_castend_song with BCT_PARTY|BCT_GUILD.</summary>
    public sealed class WandOfHermode() : SkillImpl(CG_HERMODE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd || map.Data!.Skills.Get(SkillId) is not { } s) return;
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
            sd.SkillState.SkillIdDance = SkillId;
            sd.SkillState.SkillLvDance = lv;
            var splash = s.GetSplash(lv);
            var time = UnitSkill.Time(map, SkillId, lv);
            foreach (var t in map.UnitsInRange(src.X, src.Y, splash).Where(u => u is Player or Mob or Companion && Combat.CheckDistance(src, u, splash)).ToList())
            {
                if (!PartyOrGuild(sd, t)) continue;
                if (t != src) ClearBuffs(map, t, SccbHermode); // should dispel only allies
                StatusChange.ScStart1(map, src, t, ClownSc.Hermode, 100, lv, time);
            }
        }

        /// <summary>battle_check_target(src, bl, BCT_PARTY|BCT_GUILD) > 0: the caster, its party and its guild.</summary>
        private static bool PartyOrGuild(Player sd, Unit t)
        {
            if (t.IsDead || t.Map is null) return false;
            if (t == sd) return true;
            if (t is not Player tp) return false;
            if (sd.Character.PartyId is > 0 && sd.Character.PartyId == tp.Character.PartyId) return true;
            int sg = sd.Character.GuildId ?? 0, tg = tp.Character.GuildId ?? 0;
            // same guild or an allied one: guild_isallied (battle.cpp:8163, 8197)
            return sg > 0 && tg > 0 && (sg == tg || sd.Map?.World?.Guilds.IsAllied(sg, tg) == true);
        }
    }

    public sealed class TarotCardOfFate() : SkillImpl(CG_TAROTCARD)
    {
        [ThreadStatic] private static bool _noConsume;

        public override bool SkipConsume(Unit src) => _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (target.Sc.Has(ClownSc.TarotCard))
            {
                // the SUN card's effect makes the target immune to any other card
                _noConsume = true;
                return;
            }
            if (map.Random.Next(100) > lv * 8 || (target is Mob md && ((md.Guardian is not null && md.Data.Id == MobIdEmperium) || md.Data.Class == MobClass.Battlefield))) // tarotcardoffate.cpp:38
            {
                if (src is Player fsd) UnitSkill.Fail(fsd, SkillId);
                _noConsume = true;
                return;
            }
            var s = map.Data!.Skills.Get(SkillId)!;
            var sp = s.Require.Sp[Math.Clamp(lv, 1, s.Require.Sp.Length) - 1];
            if (src is Player csd && sp > 0) SkillHelpers.Heal(map, csd, 0, -sp); // status_zap: SP only on success
            var card = Draw(map, src, target, lv, tick);
            var on = card == 6 ? src : target;
            Units.Disguise.SpecialEffect(map, on, (int)(EfTarotCard1 + card - 1));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>skill_tarotcard: one card's effect; returns the card number (1-14).</summary>
    public static int Draw(MapInstance map, Unit src, Unit target, int lv, long tick, int forced = 0)
    {
        var data = map.Data!;
        int card;
        if (forced > 0) card = forced;
        else if (data.Battle.Get("tarotcard_equal_chance", 0) != 0) card = map.Random.Next(14) + 1;
        else
        {
            var rate = map.Random.Next(100);
            card = rate < 10 ? 1 : rate < 20 ? 2 : rate < 30 ? 3 : rate < 37 ? 4 : rate < 47 ? 5 : rate < 62 ? 6 : rate < 63 ? 7
                : rate < 69 ? 8 : rate < 74 ? 9 : rate < 82 ? 10 : rate < 83 ? 11 : rate < 85 ? 12 : rate < 90 ? 13 : 14;
        }
        var time2 = UnitSkill.Time2(map, CG_TAROTCARD, lv);
        long LookupTime2(int sc) => UnitSkill.Time2(map, data.StatusChanges.Get(sc)?.Skill ?? 0, 1);
        long LookupTime(int sc) => UnitSkill.Time(map, data.StatusChanges.Get(sc)?.Skill ?? 0, 1);
        switch (card)
        {
            case 1: // THE FOOL - SP to 0
                if (target is Player fp && fp.Character.Sp > 0) SkillHelpers.Heal(map, fp, 0, -fp.Character.Sp);
                break;
            case 2: // THE MAGICIAN - MATK halved
                StatusChange.ScStart1(map, src, target, ClownSc.IncMatkRate, 100, -50, time2);
                break;
            case 3: // THE HIGH PRIESTESS - all buffs removed
                ClearBuffs(map, target, SccbBuffs | SccbChemProtect);
                break;
            case 4: // THE CHARIOT - 1000 damage, a random armor piece broken
                FixDamage(map, src, target, 1000, tick);
                if (!target.IsDead)
                {
                    int[] where = [EquipBreak.EqpArmor, EquipBreak.EqpShield, EquipBreak.EqpHelm];
                    EquipBreak.Break(map, src, target, where[map.Random.Next(3)], 10000, SkillFlag.BctEnemy);
                }
                break;
            case 5: // STRENGTH - ATK halved
                StatusChange.ScStart1(map, src, target, ClownSc.IncAtkRate, 100, -50, time2);
                break;
            case 6: // THE LOVERS - 2000 HP healed, teleported away
                SkillHelpers.Heal(map, target, 2000, 0);
                if (map.World is { } w && !WoeBattle.FlagVs(w, map.Name))
                {
                    if (target is Player lp) Items.ItemUse.RandomWarp(w, map, lp);
                    else if (target is Mob && ScriptUnits.PlanWarp(w, target, map, map, -1, -1, map.Random) is { Code: 0 } plan)
                        ScriptUnits.WarpOnMap(map, target, plan.X, plan.Y); // unit_warp(target, -1, -1, -1, CLR_TELEPORT) (unit.cpp:1427-1470)
                }
                break;
            case 7: // WHEEL OF FORTUNE - two other cards
                Draw(map, src, target, lv, tick);
                Draw(map, src, target, lv, tick);
                break;
            case 8: // THE HANGED MAN - Ankle Snare, Freeze or Stone Curse
            {
                int[] scs = [Sc.Ankle, Sc.Freeze, Sc.StoneWait];
                var i = map.Random.Next(3);
                var time = i == 0 ? time2 : LookupTime2(scs[i]);
                if (scs[i] == Sc.StoneWait) StatusChange.StartStoneWait(map, src, target, 100, lv, src.Id, time, (int)LookupTime(Sc.StoneWait));
                else StatusChange.ScStart1(map, src, target, scs[i], 100, lv, time);
                break;
            }
            case 9: // DEATH - coma, curse and poison
                StatusChange.Start(map, src, target, ClownSc.Coma, 10000, lv, 0, src.Id, 0, 1);
                StatusChange.ScStart1(map, src, target, Sc.Curse, 100, lv, LookupTime2(Sc.Curse));
                StatusChange.ScStart2(map, src, target, Sc.Poison, 100, lv, src.Id, LookupTime2(Sc.Poison));
                break;
            case 10: // TEMPERANCE - confusion
                StatusChange.ScStart1(map, src, target, Sc.Confusion, 100, lv, time2);
                break;
            case 11: // THE DEVIL - 6666 damage, ATK and MATK halved, cursed
                FixDamage(map, src, target, 6666, tick);
                StatusChange.ScStart1(map, src, target, ClownSc.IncAtkRate, 100, -50, time2);
                StatusChange.ScStart1(map, src, target, ClownSc.IncMatkRate, 100, -50, time2);
                StatusChange.ScStart1(map, src, target, Sc.Curse, lv, 100, LookupTime2(Sc.Curse)); // rate lv, val1 100 as rathena
                break;
            case 12: // THE TOWER - 4444 damage
                FixDamage(map, src, target, 4444, tick);
                break;
            case 13: // THE STAR - stun
                StatusChange.ScStart1(map, src, target, Sc.Stun, 100, lv, LookupTime2(Sc.Stun));
                break;
            default: // THE SUN - ATK, MATK, HIT, FLEE and DEF reduced, immune to more cards (RENEWAL)
                StatusChange.ScStart1(map, src, target, ClownSc.TarotCard, 100, lv, time2);
                StatusChange.ScStart1(map, src, target, ClownSc.IncAtkRate, 100, -20, time2);
                StatusChange.ScStart1(map, src, target, ClownSc.IncMatkRate, 100, -20, time2);
                StatusChange.ScStart1(map, src, target, ClownSc.IncHitRate, 100, -20, time2);
                StatusChange.ScStart1(map, src, target, ClownSc.IncFleeRate, 100, -20, time2);
                StatusChange.ScStart1(map, src, target, ClownSc.IncDefRate, 100, -20, time2);
                return 14;
        }
        return card;
    }

    /// <summary>battle_fix_damage + clif_damage(src, target, tick, 0, 0, damage, 0, DMG_NORMAL, 0, false).</summary>
    private static void FixDamage(MapInstance map, Unit src, Unit target, int damage, long tick)
    {
        Combat.ClifDamage(map, src, target, tick, 0, 0, damage, 0, DamageType.Normal, 0, false);
        Combat.StatusDamage(map, src, target, damage, 0);
    }

    public sealed class SkilledSpecialSinger() : SkillImpl(SkillIds.CG_SPECIALSINGER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (!target.Sc.Has(BardSc.EnsembleFatigue)) return;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            StatusChange.End(map, target, BardSc.EnsembleFatigue);
        }
    }

    // ---- status_change_clear_buffs ----

    /// <summary>status_change_clear_buffs (status.cpp:15324-15384): the statuses the SCCB_* flags pick, and the bonus scripts.</summary>
    public static void ClearBuffs(MapInstance map, Unit bl, int type)
    {
        var data = map.Data!;
        foreach (var e in bl.Sc.All.ToList())
        {
            if (data.StatusChanges.Get(e.Type) is not { } scdb) continue;
            var f = scdb.Flags;
            if (f.Contains("NoClearbuff")) continue;
            var end = ((type & SccbLuxanima) != 0 && f.Contains("RemoveOnLuxanima"))
                || ((type & SccbChemProtect) != 0 && f.Contains("RemoveChemicalProtect"))
                || ((type & SccbRefresh) != 0 && f.Contains("RemoveOnRefresh"))
                || ((type & SccbDebuffs) != 0 && f.Contains("Debuff"))
                || ((type & SccbBuffs) != 0 && !f.Contains("Debuff"))
                || ((type & SccbHermode) != 0 && f.Contains("RemoveOnHermode"));
            if (end) StatusChange.End(map, bl, e.Type);
        }
        if (bl is Player p) BonusScripts.ClearBuffs(map, p, data, type & (SccbBuffs | SccbDebuffs | SccbRefresh | SccbLuxanima));
    }

    // ---- status hooks ----

    /// <summary>status_change_start's checks: null = go on, false = fails, true = done without starting.</summary>
    public static bool? Check(MapInstance map, Unit bl, int type, int val2)
    {
        if (type != ClownSc.Coma) return null;
        // status.cpp:11483-11486: down to 1 HP (and 1 SP unless val2), nothing is kept
        var hp = Combat.Hp(bl);
        if (hp > 1) Combat.StatusDamage(map, null, bl, hp - 1, 0);
        if (val2 == 0 && bl is Player p && p.Character.Sp > 1) SkillHelpers.Heal(map, p, 0, -(p.Character.Sp - 1));
        return true;
    }

    /// <summary>status_change_start's val setup (status.cpp:11060-11069, 11377-11410).</summary>
    public static void StartValues(MapInstance map, Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4,
        ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case ClownSc.Marionette:
            {
                var b = BaseStats(bl);
                val3 = (Math.Clamp(b.Str / 2, 0, 0xFF) << 16) | (Math.Clamp(b.Agi / 2, 0, 0xFF) << 8) | Math.Clamp(b.Vit / 2, 0, 0xFF);
                val4 = (Math.Clamp(b.Int / 2, 0, 0xFF) << 16) | (Math.Clamp(b.Dex / 2, 0, 0xFF) << 8) | Math.Clamp(b.Luk / 2, 0, 0xFF);
                tickTime = 1000; // status_change_timer keeps it while the partner is near (14541-14550)
                break;
            }
            case ClownSc.Marionette2:
            {
                var psce = map.Find(val1)?.Sc.Get(ClownSc.Marionette);
                if (psce is null) { val3 = val4 = 0; break; }
                var st = Combat.StatusOf(bl); // the battle status
                var max = map.Data!.Battle.Get("max_parameter", 130);
                int Part(int packed, int shift, int cur) => Math.Clamp(Math.Min((packed >> shift) & 0xFF, max - cur), 0, 0xFF) << shift;
                val3 = Part(psce.Val3, 16, st.Str) | Part(psce.Val3, 8, st.Agi) | Part(psce.Val3, 0, st.Vit);
                val4 = Part(psce.Val4, 16, st.Int) | Part(psce.Val4, 8, st.Dex) | Part(psce.Val4, 0, st.Luk);
                tickTime = 1000;
                break;
            }
            case ClownSc.Dancing:
                if (val1 == CG_MOONLIT) StatusChange.Icon(map, bl, Efst.Moon, true, tick, 0, 0, 0); // status.cpp:11069-11070
                val1 |= val3 << 16; // val1: skill id + level
                val3 = (int)Math.Min(tick / 1000, int.MaxValue); // seconds left
                tickTime = 1000;
                break;
        }
    }

    private static (int Str, int Agi, int Vit, int Int, int Dex, int Luk) BaseStats(Unit bl)
    {
        if (bl is Player p)
        {
            var c = p.Character;
            return (c.Str, c.Agi, c.Vit, c.Int, c.Dex, c.Luk);
        }
        var s = Combat.StatusOf(bl);
        return (s.Str, s.Agi, s.Vit, s.Int, s.Dex, s.Luk);
    }

    /// <summary>The opt3 bits status_change_start / status_change_end set beyond the status.yml Opt3: OPT3_MOONLIT (0x200) for the
    /// SC_DANCING of Sheltering Bliss (status.cpp:13158-13162, 14044-14048).</summary>
    public static int ExtraOpt3(StatusChangeEntry e) => e.Type == ClownSc.Dancing && (e.Val1 & 0xFFFF) == CG_MOONLIT ? 0x200 : 0;

    /// <summary>status_change_end (status.cpp:13630-13660, 13700-13712).</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case ClownSc.Marionette or ClownSc.Marionette2:
                if (e.Val1 != 0)
                {
                    var other = e.Type == ClownSc.Marionette ? ClownSc.Marionette2 : ClownSc.Marionette;
                    if (map.Find(e.Val1) is { } pbl && pbl.Sc.Get(other) is { } o)
                    {
                        o.Val1 = 0;
                        StatusChange.End(map, pbl, other);
                    }
                }
                break;
            case ClownSc.Dancing:
                if (e.Val4 != 0 && e.Val4 != SkillFlag.BctSelf && map.Find(e.Val4) is { } dsd && dsd.Sc.Get(ClownSc.Dancing) is { } dsc)
                {
                    // the partner stops too, without removing the unit again
                    dsc.Val2 = 0;
                    dsc.Val4 = SkillFlag.BctSelf;
                    StatusChange.End(map, dsd, ClownSc.Dancing);
                }
                if (e.Val2 != 0 && SkillUnits.Group(map, e.Val2) is { } g)
                {
                    e.Val2 = 0;
                    SkillUnits.DelGroup(map, g);
                }
                if ((e.Val1 & 0xFFFF) == CG_MOONLIT) StatusChange.Icon(map, bl, Efst.Moon, false, 0, 0, 0, 0); // status.cpp:13654-13655
                break;
        }
    }

    /// <summary>status_change_timer: the next interval, 0 to end it, null when not handled here.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case ClownSc.Marionette or ClownSc.Marionette2: // status.cpp:14541-14550
                return map.Find(e.Val1) is { } pbl && pbl.Map == map && Combat.CheckDistance(bl, pbl, 7) ? 1000 : 0;
            case ClownSc.Dancing: // status.cpp:14409-14460 (RENEWAL: only Moonlit costs SP, 4 * lv every 10 s)
            {
                if (--e.Val3 <= 0) return 0;
                if ((e.Val1 & 0xFFFF) == CG_MOONLIT && e.Val3 % 10 == 0)
                {
                    if (!StatusChange.Charge(map, bl, 0, 4 * (e.Val1 >> 16))) return 0;
                    if (bl is Player p && p.Character.Sp == 0) return 0;
                }
                return 1000;
            }
        }
        return null;
    }

    // ---- status calc ----

    /// <summary>The Marionette stat transfer (status.cpp:6783-7134).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Empty) return;
        if (sc.Get(ClownSc.Marionette) is { } m)
        {
            s.Str -= (m.Val3 >> 16) & 0xFF; s.Agi -= (m.Val3 >> 8) & 0xFF; s.Vit -= m.Val3 & 0xFF;
            s.Int -= (m.Val4 >> 16) & 0xFF; s.Dex -= (m.Val4 >> 8) & 0xFF; s.Luk -= m.Val4 & 0xFF;
        }
        if (sc.Get(ClownSc.Marionette2) is { } m2)
        {
            s.Str += (m2.Val3 >> 16) & 0xFF; s.Agi += (m2.Val3 >> 8) & 0xFF; s.Vit += m2.Val3 & 0xFF;
            s.Int += (m2.Val4 >> 16) & 0xFF; s.Dex += (m2.Val4 >> 8) & 0xFF; s.Luk += m2.Val4 & 0xFF;
        }
    }

    /// <summary>SC_INCHITRATE (status.cpp:7565-7566). SC_INCATKRATE, SC_INCFLEERATE and SC_INCDEFRATE are counted in
    /// LordKnightSkills.AtkPercent / Derived already.</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (!sc.Empty && sc.Get(ClownSc.IncHitRate) is { } h) s.Hit += s.Hit * h.Val1 / 100;
    }

    /// <summary>SC_INCMATKRATE: pc_bonus(SP_MATK_RATE) (status.cpp:4939-4940).</summary>
    public static int MatkRate(StatusChanges sc) => sc.Empty ? 0 : sc.Get(ClownSc.IncMatkRate)?.Val1 ?? 0;

    // ---- battle and skill use ----

    /// <summary>battle_status_block_damage: SC_HERMODE blocks magic (battle.cpp:1585-1586).</summary>
    public static bool BlockDamage(Unit target, int flag) => !target.Sc.Empty && target.Sc.Has(ClownSc.Hermode) && (flag & 0x0002) != 0;

    /// <summary>status_check_skilluse (status.cpp:2178-2179, 2198): Marionette and Hermode limit the caster's skills.</summary>
    public static bool Blocks(Unit src, SkillData s)
    {
        if (src.Sc.Empty) return false;
        // Skills that can be used in dancing state (status.cpp:2145-2163), item-casted ones too; RENEWAL dances (SC_DANCING) are
        // Moonlit and Hermode only
        if (src.Sc.Has(ClownSc.Dancing) && !s.Inf2.Contains("AllowWhenPerforming") && !LessonLetsCast(src, s.Id)) return true;
        if (src is Player p && p.SkillState.SkillItem == s.Id) return false; // item-casted skills are not blocked
        if (src.Sc.Has(ClownSc.Marionette) && s.Id != CG_MARIONETTE) return true;
        if (src.Sc.Has(ClownSc.Marionette2) && s.Id == CG_MARIONETTE) return true;
        return src.Sc.Has(ClownSc.Hermode) && (s.Inf & InfSupportSkill) != 0;
    }

    /// <summary>Lvl 5 Lesson or higher allow you use 3rd job skills while dancing (status.cpp:2152-2156).</summary>
    private static bool LessonLetsCast(Unit src, int skillId) =>
        src is Player p && skillId is (>= MinstrelSkills.WA_SWING_DANCE and <= MinstrelSkills.WM_UNLIMITED_HUMMING_VOICE) or MinstrelSkills.WM_FRIGG_SONG
        && SkillTree.Check(p, MinstrelSkills.WM_LESSON) >= 5;

    /// <summary>RENEWAL SC_DANCING of Moonlit (val4 set): the dancer cannot move (status.cpp:5636-5651).</summary>
    public static bool BlocksMove(Unit u) =>
        !u.Sc.Empty && u.Sc.Get(ClownSc.Dancing) is { } d && d.Val4 != 0 && (d.Val1 & 0xFFFF) is CG_MOONLIT or CG_HERMODE;

    /// <summary>skill_unit_onplace UNT_MOONLIT (skill.cpp:6616-6623): whoever is not dancing it is knocked out.</summary>
    public static bool OnPlace(MapInstance map, SkillUnitGroup g, Unit ss, Unit bl)
    {
        if (g.SkillId != CG_MOONLIT) return false;
        if (bl.Sc.Get(ClownSc.Dancing) is { } d && (d.Val1 & 0xFFFF) == CG_MOONLIT) return true;
        if (ss == bl) return true;
        var count = map.Data!.Skills.Get(g.SkillId)?.GetBlewCount(g.SkillLv) ?? 0;
        Knockback.Blown(map, ss, bl, count, (int)bl.Dir, BlownFlag.None);
        return true;
    }
}

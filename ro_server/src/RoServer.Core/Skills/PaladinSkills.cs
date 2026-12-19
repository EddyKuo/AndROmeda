// Paladin skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/swordman/skill_factory_swordman.cpp:246-253, gloriadomini.cpp (PA_PRESSURE, RENEWAL),
//   martyrsreckoning.cpp (PA_SACRIFICE), battlechant.cpp (PA_GOSPEL), shieldchain.cpp (PA_SHIELDCHAIN, RENEWAL);
//   src/map/skill.cpp: UNT_GOSPEL in skill_unit_onplace_timer 7175-7287, its 33-cell layout in skill_init_unit_layout
//   14211-14225, the SC_GOSPEL end when the group goes (skill_delunitgroup 11980-11993), the PA_GOSPEL damage shown as
//   Holy Cross (skill_attack 2986-2988), skill_castend_nodamage_id 4443-4445 (a self skill with a unit is ground placed);
//   src/map/status.cpp: SC_SACRIFICE start 10930-10933, SC_GOSPEL start 11369-11375, its refresh rule 10766-10771, SC_SILENCE
//   ending a casting Gospel 10727-10729, status_change_end 13730-13737, status_change_timer 14552-14562, NoMoveCond
//   5588-5592, status_check_skilluse 2117, status_change_clear_buffs 15324-15372;
//   src/map/battle.cpp: SC_SACRIFICE in battle_weapon_attack 7287-7305, Martyr's base damage 3978-3984, its Lucky Dodge
//   5424, its element 3659-3667, Rapid Smiting's +20 hit after the cap 3314-3315 and its constant addition 4496-4508.
//
// Coverage (Paladin, job 4015):
//   PA_PRESSURE      done (RENEWAL magic attack, ratio 400 + 150 * lv with the level mod; ends Kyrie, StatusDamage)
//   PA_SACRIFICE     done (SC_SACRIFICE: the next 5 normal attacks become a 9% Max HP hit that costs 9% Max HP)
//   PA_GOSPEL        done (the 33-cell unit, 30/45 HP and 20/35 SP every 10 s, no moving or other skills, the 13 party
//                    and 10 enemy effects every 10 s, toggled off by casting again)
//   PA_SHIELDCHAIN   done (RENEWAL ratio with the shield weight and refine, SC_SHIELD_POWER, +20 hit, the random bonus)
// The statuses Gospel gives (SC_INCATKRATE, SC_INCALLSTATUS, SC_INCMHPRATE, SC_INCHIT, SC_INCFLEE, SC_INCFLEERATE,
// SC_INCDEFRATE) get their calc effects in LordKnightSkills (one hook per calc function).
// clif_gospel_info sends ZC_SKILLMSG for the support effects (skill.cpp:7190-7250); SC_INCMSPRATE adds to Max SP
// (status.cpp:3369-3370) and SC_SCRESIST to the status resist (status.cpp:9900-9901).
// Left out: ending a casting Gospel when the caster leaves the map (unit.cpp:3620-3621), the
// battle_get_atkpercent "100 for players unless the skill stacks masteries" rule (the shared AtkPercent has no skill id).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

/// <summary>The Paladin sc_type values and Gospel's random statuses (status.hpp enum sc_type).</summary>
public static class PaladinSc
{
    public const int Gospel = 114, Sacrifice = 135, IncAllStatus = 187, IncHit = 194, IncFlee = 196, IncFleeRate = 197,
        IncMhpRate = 198, IncMspRate = 199, IncAtkRate = 200, IncDefRate = 202, ScResist = 214;
}

public static class PaladinSkills
{
    public const int PA_PRESSURE = 367, PA_SACRIFICE = 368, PA_GOSPEL = 369, PA_SHIELDCHAIN = 480;
    private const int AlHeal = 28, AlBlessing = 34, AlIncAgi = 29, SmProvoke = 6;

    public static void Register(Action<SkillImpl> add)
    {
        add(new GloriaDomini());
        add(new MartyrsReckoning());
        add(new BattleChant());
        add(new ShieldChain());
    }

    /// <summary>PA_PRESSURE (gloriadomini.cpp, RENEWAL): a magic attack.</summary>
    public sealed class GloriaDomini() : SkillImpl(PA_PRESSURE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 500 + 150 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
    }

    /// <summary>PA_SACRIFICE (martyrsreckoning.cpp).</summary>
    public sealed class MartyrsReckoning() : WeaponSkillImpl(PA_SACRIFICE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += -10 + 10 * lv;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart1(map, src, target, PaladinSc.Sacrifice, 100, lv, UnitSkill.Time(map, SkillId, lv)));
    }

    /// <summary>PA_GOSPEL (battlechant.cpp): the unit on the caster, or the end of a running Gospel.</summary>
    public sealed class BattleChant() : SkillImpl(PA_GOSPEL)
    {
        [ThreadStatic] private static bool _noConsume;

        // skill.cpp:4443-4445: a self skill with a unit is ground placed (skill_castend_pos2 shows the self effect)
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src != target) return;
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
            CastEndPos2(map, src, src.X, src.Y, lv, tick, flag);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            _noConsume = false;
            var sce = src.Sc.Get(PaladinSc.Gospel);
            if (sce is { Val4: SkillFlag.BctSelf })
            {
                StatusChange.End(map, src, PaladinSc.Gospel);
                _noConsume = true; // SKILL_NOCONSUME_REQ
                return;
            }
            if (SkillUnits.Place(map, src, SkillId, lv, src.X, src.Y, tick) is not { } sg) return;
            if (sce is not null) StatusChange.End(map, src, PaladinSc.Gospel); // Was under someone else's Gospel. [Skotlex]
            StatusChange.ScStart4(map, src, src, PaladinSc.Gospel, 100, lv, 0, sg.GroupId, SkillFlag.BctSelf, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.PosEffect(map, src, SkillId, lv, 0, 0, tick); // PA_GOSPEL music packet
        }

        public override bool SkipConsume(Unit src)
        {
            var skip = _noConsume;
            _noConsume = false;
            return skip;
        }
    }

    /// <summary>PA_SHIELDCHAIN (shieldchain.cpp, RENEWAL).</summary>
    public sealed class ShieldChain() : WeaponSkillImpl(PA_SHIELDCHAIN)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var shieldPower = src.Unit?.Sc.Has(ImperialGuardSc.ShieldPower) == true;
            ratio = -100 + 300 + 200 * lv;
            if (src.Player is { } sd)
            {
                // Damage affected by the shield's weight and refine.
                if (Shield(sd) is { } sh) ratio += sh.Weight / 10 + 4 * sh.Refine;
                // Damage affected by shield mastery
                if (shieldPower) ratio += lv * 14 * SkillTree.Check(sd, ImperialGuardSkills.IG_SHIELD_MASTERY);
            }
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (shieldPower) ratio += ratio * 50 / 100; // Whats the official increase? [Rytech]
        }
    }

    private static (int Weight, int Refine)? Shield(Player sd) =>
        sd.EquippedAt(Data.EquipPos.HandL) is { } it && sd.Map?.Data?.Items.Get(it.NameId) is { Type: Data.ItemType.Armor } d
            ? (d.Weight, it.Refine) : null;

    /// <summary>battle_calc_skill_constant_addition's PA_SHIELDCHAIN (battle.cpp:4496-4508).</summary>
    public static long ShieldChainAdd(Player? sd, int lv, IBattleRandom rnd)
    {
        if (sd is null || Shield(sd) is not { } sh) return 0;
        var bonus = 7 * sh.Weight / 100 + (int)Math.Pow(lv + sh.Refine, 2);
        int lo = Math.Min(100, bonus), hi = Math.Max(100, bonus);
        return Math.Max(100, lo + rnd.Next(hi - lo + 1)); // rnd_value(100, bonus)
    }

    /// <summary>battle_weapon_attack's SC_SACRIFICE (battle.cpp:7287-7305): the normal attack becomes PA_SACRIFICE.</summary>
    public static DamageLevel? Sacrifice(MapInstance map, Unit src, Unit target, long tick)
    {
        if (src.Sc.Get(PaladinSc.Sacrifice) is not { } sce) return null;
        var lv = sce.Val1;
        if (--sce.Val2 <= 0) StatusChange.End(map, src, PaladinSc.Sacrifice);
        // We need to calculate the DMG before the hp reduction, because it can kill the source.
        var ret = SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, PA_SACRIFICE, lv, tick, 0);
        Combat.StatusDamage(map, null, src, (long)Combat.MaxHp(src) * 9 / 100, 0); // Damage to self is always 9%
        return ret == 0 ? DamageLevel.Miss : DamageLevel.Def;
    }

    /// <summary>battle_calc_skill_base_damage's PA_SACRIFICE (battle.cpp:3978-3984): 9% of the caster's Max HP.</summary>
    public static long SacrificeBase(StatusData s) => (long)s.MaxHp * 9 / 100;

    // ---- status change hooks (Skills/SkillStatusHooks.cs) ----

    /// <summary>status_change_start's checks: a casting Gospel is not overridden, Silence ends it (status.cpp:10727-10771).</summary>
    public static bool? Check(MapInstance map, Unit bl, int type)
    {
        if (type == Sc.Silence && bl.Sc.Get(PaladinSc.Gospel) is { Val4: SkillFlag.BctSelf }) StatusChange.End(map, bl, PaladinSc.Gospel);
        if (type == PaladinSc.Gospel && bl.Sc.Get(PaladinSc.Gospel) is { Val4: SkillFlag.BctSelf }) return false; // Must not override a casting gospel char.
        return null;
    }

    public static void Start(MapInstance map, Unit bl, int type, ref int val2, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case PaladinSc.Sacrifice: // status.cpp:10930-10933
                val2 = 5; // Lasts 5 hits
                tick = StatusChange.Infinite;
                break;
            case PaladinSc.Gospel when val4 == SkillFlag.BctSelf: // Self effect (status.cpp:11369-11375)
                val2 = (int)(tick / 10000);
                tickTime = 10000;
                ClearBuffs(map, bl, BonusScripts.SccbBuffs | BonusScripts.SccbDebuffs, chemProtect: true); // Remove buffs/debuffs
                break;
        }
    }

    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == PaladinSc.Gospel && e.Val3 != 0 && SkillUnits.Group(map, e.Val3) is { } g) SkillUnits.DelGroup(map, g); // Clear the group.
    }

    /// <summary>status_change_timer's SC_GOSPEL (status.cpp:14552-14562).</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type != PaladinSc.Gospel) return null;
        if (e.Val4 == SkillFlag.BctSelf && --e.Val2 > 0)
        {
            int hp = e.Val1 > 5 ? 45 : 30, sp = e.Val1 > 5 ? 35 : 20;
            return StatusChange.Charge(map, bl, hp, sp) ? 10000 : 0;
        }
        return 0;
    }

    /// <summary>status_change_clear_buffs (status.cpp:15324-15372) for the flags used here.</summary>
    public static void ClearBuffs(MapInstance map, Unit bl, int type, bool chemProtect = false)
    {
        if (map.Data is not { } data) return;
        foreach (var e in bl.Sc.All.ToList())
        {
            if (data.StatusChanges.Get(e.Type) is not { } db || db.Flags.Contains("NoClearbuff")) continue;
            var debuff = db.Flags.Contains("Debuff");
            var end = (chemProtect && db.Flags.Contains("RemoveChemicalProtect"))
                || ((type & BonusScripts.SccbRefresh) != 0 && db.Flags.Contains("RemoveOnRefresh"))
                || ((type & BonusScripts.SccbDebuffs) != 0 && debuff)
                || ((type & BonusScripts.SccbBuffs) != 0 && !debuff);
            if (e.Type is LordKnightSc.Berserk || e.Type == MinstrelSc.SaturdayNightFever) e.Val2 = 0; // Mark to not lose HP
            if (end) StatusChange.End(map, bl, e.Type);
        }
        if (bl is Player p) BonusScripts.ClearBuffs(map, p, data, type);
    }

    /// <summary>status_check_skilluse (status.cpp:2117): only PA_GOSPEL while casting Gospel.</summary>
    public static bool BlocksSkill(Unit src, int skillId) =>
        skillId != PA_GOSPEL && src.Sc.Get(PaladinSc.Gospel) is { Val4: SkillFlag.BctSelf };

    /// <summary>SC_GOSPEL's NoMoveCond (status.cpp:5588-5592): cannot move while gospel is in effect.</summary>
    public static bool BlocksMove(Unit u) => u.Sc.Get(PaladinSc.Gospel) is { Val4: SkillFlag.BctSelf };

    /// <summary>clif_gospel_info (clif.cpp:10168-10192): ZC_SKILLMSG to the player only (0x15-0x20 Gospel, 0x28 Full Strip).</summary>
    public static void SkillMsg(Unit bl, int msgId)
    {
        if (bl is Player sd) sd.Send(new ZcSkillmsg { MsgId = (uint)msgId });
    }

    /// <summary>SC_INCMSPRATE's Max SP bonus (status.cpp:3369-3370).</summary>
    public static int MaxSpRate(StatusChanges sc) => sc.Get(PaladinSc.IncMspRate)?.Val1 ?? 0;

    /// <summary>status_get_sc_def's SC_SCRESIST (status.cpp:9900-9904): val1 * 100 resist, else RENEWAL Siegfried's.</summary>
    public static int ScResistScDef(StatusChanges sc, int type) =>
        sc.Get(PaladinSc.ScResist) is { } e ? e.Val1 * 100 : BardSkills.SiegfriedScDef(sc, type);

    // ---- skill unit hooks (Skills/SkillUnits.cs) ----

    /// <summary>skill_init_unit_layout's PA_GOSPEL (skill.cpp:14211-14225): 33 cells.</summary>
    public static List<(int, int)>? Layout(Data.SkillData sk)
    {
        if (sk.Id != PA_GOSPEL) return null;
        int[] dx = [-1, 0, 1, -1, 0, 1, -3, -2, -1, 0, 1, 2, 3, -3, -2, -1, 0, 1, 2, 3, -3, -2, -1, 0, 1, 2, 3, -1, 0, 1, -1, 0, 1];
        int[] dy = [-3, -3, -3, -2, -2, -2, -1, -1, -1, -1, -1, -1, -1, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 2, 2, 2, 3, 3, 3];
        var cells = new List<(int, int)>(dx.Length);
        for (var i = 0; i < dx.Length; i++) cells.Add((dx[i], dy[i]));
        return cells;
    }

    /// <summary>skill_delunitgroup (skill.cpp:11980-11993): the caster's SC_GOSPEL ends with its group.</summary>
    public static void OnDelGroup(MapInstance map, SkillUnitGroup g)
    {
        if (g.SkillId != PA_GOSPEL || map.Find(g.SrcId) is not { } src || src.Sc.Get(PaladinSc.Gospel) is not { } sce) return;
        sce.Val3 = 0; // Remove reference to this group. [Skotlex]
        StatusChange.End(map, src, PaladinSc.Gospel);
    }

    /// <summary>skill_unit_onplace_timer's UNT_GOSPEL (skill.cpp:7175-7287). True = handled.</summary>
    public static bool OnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick)
    {
        if (g.SkillId != PA_GOSPEL) return false;
        if (!SkillUnits.Hit(map, g, bl, tick)) return true;
        var rnd = map.Random;
        if (rnd.Next(100) >= 50 + g.SkillLv * 5 || ss == bl) return true;
        var time = UnitSkill.Time2(map, g.SkillId, g.SkillLv); // Duration
        if (SkillAttack.CheckTarget(ss, bl, SkillFlag.BctParty))
        {
            // Support Effect only on party, not guild
            switch (rnd.Next(13)) // Positive buff count
            {
                case 0: // Heal 1000~9999 HP
                    var heal = rnd.Next(9000) + 1000;
                    UnitSkill.NoDamage(map, ss, bl, AlHeal, heal);
                    SkillHelpers.Heal(map, bl, heal, 0);
                    break;
                case 1: ClearBuffs(map, bl, BonusScripts.SccbDebuffs | BonusScripts.SccbRefresh); SkillMsg(bl, 0x15); break; // End all negative status
                case 2: StatusChange.ScStart1(map, ss, bl, PaladinSc.ScResist, 100, 100, time); SkillMsg(bl, 0x16); break; // Immunity to all status
                case 3: StatusChange.ScStart1(map, ss, bl, PaladinSc.IncMhpRate, 100, 100, time); SkillMsg(bl, 0x17); break; // MaxHP +100%
                case 4: StatusChange.ScStart1(map, ss, bl, PaladinSc.IncMspRate, 100, 100, time); SkillMsg(bl, 0x18); break; // MaxSP +100%
                case 5: StatusChange.ScStart1(map, ss, bl, PaladinSc.IncAllStatus, 100, 20, time); SkillMsg(bl, 0x19); break; // All stats +20
                case 6: StatusChange.ScStart1(map, ss, bl, Sc.Blessing, 100, 10, UnitSkill.Time(map, AlBlessing, 10)); break;
                case 7: StatusChange.ScStart1(map, ss, bl, Sc.IncreaseAgi, 100, 10, UnitSkill.Time(map, AlIncAgi, 10)); break;
                case 8: StatusChange.ScStart1(map, ss, bl, Sc.Aspersio, 100, 1, time); SkillMsg(bl, 0x1c); break; // Enchant weapon with Holy element
                case 9: StatusChange.ScStart1(map, ss, bl, Sc.Benedictio, 100, 1, time); SkillMsg(bl, 0x1d); break; // Enchant armor with Holy element
                case 10: StatusChange.ScStart1(map, ss, bl, PaladinSc.IncDefRate, 100, 25, 10000); SkillMsg(bl, 0x1e); break; // DEF +25%
                case 11: StatusChange.ScStart1(map, ss, bl, PaladinSc.IncAtkRate, 100, 100, time); SkillMsg(bl, 0x1f); break; // ATK +100%
                case 12: // HIT/Flee +50
                    StatusChange.ScStart1(map, ss, bl, PaladinSc.IncHit, 100, 50, time);
                    StatusChange.ScStart1(map, ss, bl, PaladinSc.IncFlee, 100, 50, time);
                    SkillMsg(bl, 0x20);
                    break;
            }
        }
        else if (SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy))
        {
            // Offensive Effect
            var i = rnd.Next(10); // Negative buff count
            switch (i)
            {
                case 0: // Deal 3000~7999 damage reduced by DEF
                case 1: // Deal 1500~5499 damage unreducable
                    SkillAttack.Attack(map, BattleFlagType.Misc, ss, ss, bl, g.SkillId, g.SkillLv, tick, i, u.Id);
                    break;
                case 2: StatusChange.ScStart1(map, ss, bl, Sc.Curse, 100, 1, 1800000); break; // 30 minutes
                case 3: StatusChange.ScStart1(map, ss, bl, Sc.Blind, 100, 1, 1800000); break;
                case 4: StatusChange.ScStart2(map, ss, bl, Sc.Poison, 100, 1, ss.Id, 1800000); break;
                case 5: // Level 10 Provoke
                    UnitSkill.NoDamage(map, null, bl, SmProvoke, 10, StatusChange.ScStart1(map, ss, bl, Sc.Provoke, 100, 10, StatusChange.Infinite));
                    break;
                case 6: StatusChange.ScStart1(map, ss, bl, PaladinSc.IncDefRate, 100, -100, 20000); break; // DEF -100%
                case 7: StatusChange.ScStart1(map, ss, bl, PaladinSc.IncAtkRate, 100, -100, 20000); break; // ATK -100%
                case 8: StatusChange.ScStart1(map, ss, bl, PaladinSc.IncFleeRate, 100, -100, 20000); break; // Flee -100%
                case 9: StatusChange.ScStart4(map, ss, bl, PaladinSc.Gospel, 100, 1, 0, 0, SkillFlag.BctEnemy, 20000); break; // Speed/ASPD -25%
            }
        }
        return true;
    }
}

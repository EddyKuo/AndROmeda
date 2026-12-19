// Mercenary skills: the master's request, the checks of a mercenary caster, the cooldowns and the 41 MS_ / MA_ / ML_ /
// MER_ skills. Ported from rathena (commit 1c33058), GPL-3.0:
//  - clif.cpp: clif_parse_skill_toid 12892-12895 and clif_parse_UseSkillToPosSub 13018-13021 (SKILL_CHK_MERC),
//    clif_parse_UseSkillToId_mercenary 12818-12840, clif_parse_UseSkillToPos_mercenary 12842-12868,
//    clif_mercenary_skillblock 18322-18355 (ZC_MER_SKILLINFO_LIST)
//  - mercenary.cpp: mercenary_checkskill 483-488, the skill list of MercenaryDatabase::parseBodyNode 899-933
//    (Data/MercenaryDb.cs)
//  - skill.cpp: skill_isNotOk_mercenary 1111-1127, skill_check_condition_mercenary 3552-3655 (BL_MER), skill_consume_hpspap
//    3531-3543 (MS_MAGNUM takes no HP), skill_castend_id 5063 and 5098-5103 / skill_castend_pos 5327 (the hooks in
//    UnitSkill.CastEndId / CastEndPos), skill_castend_id_check 4689 (MER_LEXDIVINA, UnitSkill.CastEndIdCheck),
//    skill_timerskill 3758 (MER_LEXDIVINA, SkillTimers), skill_unitsetting 5842 (MA_SKIDTRAP, SkillUnits.Place),
//    skill_blockmerc_end 14004-14013, skill_blockmerc_start 14022-14038, skill_blockmerc_clear 14045-14053
//  - unit.cpp: unit_skilluse_id2 2359-2361 (MA_REMOVETRAP measures the range from the master, UnitSkill.UseId)
//  - battle.cpp: is_attack_critical 3080-3085 (MA_SHARPSHOOTING +300, SniperSkills.CriticalBonus), battle_calc_misc_attack
//    6355-6362 (MA_LANDMINE, Battle/MiscAttack.cs)
//  - skills/mercenary/*.cpp and skill_factory_mercenary.cpp (one class per skill below)
//  - atcommand.cpp: ACMD_FUNC(resetcooltime) 1188-1195 (Api/SkillApiService.cs)
// Not in rathena: ServerAi below. rathena has no server-side mercenary AI; the client's AI scripts (or the player's
// mercenary skill window) send CZ_USE_SKILL with a mercenary skill id. ServerAi is the fallback of CompanionAi (opt-in,
// CompanionServerAi) for clients without AI scripts.
//  - skill_attack 2889-2892: SC_CHANGEUNDEAD makes the Blessing / Increase AGI hit deal 1 (ChangeUndeadHit)
// The cooldowns are saved with the mercenary (skillcooldown_mercenary, Modules.Persistence/CompanionStore.cs) and applied
// when it spawns. MS_REFLECTSHIELD is in skill_additional_effect's list (Skills/ItemAutoEffects.OnAttack); rathena
// never passes it there either, the reflected hit carries CR_REFLECTSHIELD. MER_PROVOKE's Coma needs a player caster
// (battle_check_coma reads the caster's bonuses), so a mercenary never gives it.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

public static class MercenarySkills
{
    // e_skill (skill.hpp), MC_SKILLBASE 8201 and MAX_MERCSKILL 41 (mmo.hpp)
    public const int SkillBase = 8201, MaxMercSkill = 41;
    /// <summary>SC_MERC_QUICKEN (status.hpp sc_type): val2 300 at the start (StatusChange), aspd_rate -val2 (MercenaryPort.AspdRate).</summary>
    public const int ScMercQuicken = 283;
    /// <summary>The kill bonus statuses of mercenary_killbonus (status.hpp sc_type 278-282).</summary>
    public const int ScMercFleeUp = 278, ScMercAtkUp = 279, ScMercHpUp = 280, ScMercSpUp = 281, ScMercHitUp = 282;
    public const int MS_BASH = 8201, MS_MAGNUM = 8202, MS_BOWLINGBASH = 8203, MS_PARRYING = 8204, MS_REFLECTSHIELD = 8205,
        MS_BERSERK = 8206, MA_DOUBLE = 8207, MA_SHOWER = 8208, MA_SKIDTRAP = 8209, MA_LANDMINE = 8210, MA_SANDMAN = 8211,
        MA_FREEZINGTRAP = 8212, MA_REMOVETRAP = 8213, MA_CHARGEARROW = 8214, MA_SHARPSHOOTING = 8215, ML_PIERCE = 8216,
        ML_BRANDISH = 8217, ML_SPIRALPIERCE = 8218, ML_DEFENDER = 8219, ML_AUTOGUARD = 8220, ML_DEVOTION = 8221,
        MER_MAGNIFICAT = 8222, MER_QUICKEN = 8223, MER_SIGHT = 8224, MER_CRASH = 8225, MER_REGAIN = 8226, MER_TENDER = 8227,
        MER_BENEDICTION = 8228, MER_RECUPERATE = 8229, MER_MENTALCURE = 8230, MER_COMPRESS = 8231, MER_PROVOKE = 8232,
        MER_AUTOBERSERK = 8233, MER_DECAGI = 8234, MER_SCAPEGOAT = 8235, MER_LEXDIVINA = 8236, MER_ESTIMATION = 8237,
        MER_KYRIE = 8238, MER_BLESSING = 8239, MER_INCAGI = 8240, MER_INVINCIBLEOFF2 = 8241;

    /// <summary>SKILL_CHK_MERC.</summary>
    public static bool IsMercSkill(int skillId) => skillId is >= SkillBase and < SkillBase + MaxMercSkill;

    public static void Register(Action<SkillImpl> add)
    {
        add(new ArrowRepel());
        add(new DoubleStrafe());
        add(new Trap(MA_FREEZINGTRAP, Sc.Freeze, _ => 100));
        add(new Trap(MA_LANDMINE, Sc.Stun, _ => 10));
        add(new RemoveTrap());
        add(new Trap(MA_SANDMAN, Sc.Sleep, lv => 10 * lv + 40));
        add(new FocusedArrowStrike());
        add(new ArrowShower());
        add(new Trap(MA_SKIDTRAP, Sc.None, _ => 0));
        add(new StatusSkillImpl(MER_AUTOBERSERK, true));
        add(new Cure(MER_BENEDICTION, Sc.Curse, Sc.Blind));
        add(new Buff(MER_BLESSING));
        add(new Cure(MER_COMPRESS, Sc.Bleeding));
        add(new Crash());
        add(new DecreaseAgi());
        add(new Sense());
        add(new Buff(MER_INCAGI));
        add(new MindBlaster());
        add(new Kyrie());
        add(new LexDivina());
        add(new Magnificat());
        add(new Cure(MER_MENTALCURE, Sc.Confusion));
        add(new Provoke());
        add(new StatusSkillImpl(MER_QUICKEN));
        add(new Cure(MER_RECUPERATE, Sc.Poison, Sc.DPoison, Sc.Silence));
        add(new Cure(MER_REGAIN, Sc.Sleep, Sc.Stun));
        add(new Scapegoat());
        add(new Sight());
        add(new Cure(MER_TENDER, Sc.Freeze, Sc.Stone));
        add(new StatusSkillImpl(ML_AUTOGUARD, true));
        add(new BrandishSpear());
        add(new StatusSkillImpl(ML_DEFENDER, true));
        add(new Sacrifice());
        add(new Pierce());
        // ML_SPIRALPIERCE: LordKnightSkills.MercenarySpiralPierce
        add(new Bash());
        add(new StatusSkillImpl(MS_BERSERK));
        add(new BowlingBash());
        add(new MagnumBreak());
        add(new StatusSkillImpl(MS_PARRYING));
        add(new ShieldReflect());
    }

    /// <summary>mercenary_checkskill: the level the mercenary has (0 when it does not have the skill).</summary>
    public static int CheckSkill(Mercenary md, int skillId) => md.Db.Skills.GetValueOrDefault(skillId);

    // ---- the master's requests ----

    /// <summary>CZ_USE_SKILL2 with a mercenary skill id (clif_parse_skill_toid -> clif_parse_UseSkillToId_mercenary).</summary>
    // Ported from rathena src/map/clif.cpp:12880-12895 and 12818-12840 (commit 1c33058), GPL-3.0
    public static bool RequestId(MapInstance map, Player sd, int skillId, int lv, int targetId)
    {
        if (map.Data?.Skills.Get(skillId) is not { } s) return false;
        if ((s.Inf & 0x02) != 0 || s.Inf == 0) return false; // using a ground / passive skill on a target
        if (lv < 1) lv = 1;
        if (sd.Merc is not { } md || md.Map != map) return false;
        if (IsNotOk(map, md, skillId)) return false;
        if (md.Id != targetId && (s.Inf & 0x04) != 0) targetId = md.Id; // INF_SELF_SKILL
        if (md.Cast.Casting)
        {
            if (skillId is not (SkillIds.SA_CASTCANCEL or SorcererSkills.SO_SPELLFIST)) return false;
        }
        else if (map.Now < md.CanActTick) return false;
        lv = Math.Min(lv, CheckSkill(md, skillId));
        if (lv <= 0) return false;
        return UnitSkill.UseId(map, md, targetId, skillId, lv);
    }

    /// <summary>CZ_USE_SKILL_TOGROUND2 with a mercenary skill id (clif_parse_UseSkillToPos_mercenary).</summary>
    // Ported from rathena src/map/clif.cpp:13005-13021 and 12842-12868 (commit 1c33058), GPL-3.0
    public static bool RequestPos(MapInstance map, Player sd, int skillId, int lv, int x, int y)
    {
        if (map.Data?.Skills.Get(skillId) is not { } s) return false;
        if ((s.Inf & 0x02) == 0) return false; // using a target skill on the ground
        if (sd.Merc is not { } md || md.Map != map) return false;
        if (IsNotOk(map, md, skillId)) return false;
        if (md.Cast.Casting) return false;
        if (map.Now < md.CanActTick)
        {
            UnitSkill.Fail(sd, skillId, SkillFail.SkillInterval);
            return false;
        }
        lv = Math.Min(lv, CheckSkill(md, skillId));
        if (lv <= 0) return false;
        return UnitSkill.UsePos(map, md, x, y, skillId, lv);
    }

    /// <summary>skill_isNotOk_mercenary: true when the skill cannot be used (cooldown, then the master's skill_isNotOk).</summary>
    // Ported from rathena src/map/skill.cpp:1111-1127 (commit 1c33058), GPL-3.0
    public static bool IsNotOk(MapInstance map, Mercenary md, int skillId)
    {
        var sd = md.Owner;
        if (Blocked(md, skillId, map.Now))
        {
            UnitSkill.Fail(sd, skillId, SkillFail.SkillInterval);
            return true;
        }
        return UnitSkill.IsNotOk(map, sd, skillId);
    }

    // ---- cast end ----

    /// <summary>
    /// skill_castend_id / skill_castend_pos for a mercenary caster: skill_check_condition_mercenary(type 1) and, for
    /// skill_castend_id, skill_blockmerc_start with the skill's cooldown. True for any other caster.
    /// </summary>
    // Ported from rathena src/map/skill.cpp:5063, 5098-5103 and 5327 (commit 1c33058), GPL-3.0
    public static bool CastEnd(MapInstance map, Unit src, SkillData s, int lv, long tick, bool block)
    {
        if (src is not Mercenary md) return true;
        if (!CheckCondition(map, md, s, lv)) return false;
        if (block) BlockStart(md, s.Id, UnitSkill.Cooldown(s, Math.Max(1, lv)), tick);
        return true;
    }

    /// <summary>skill_check_condition_mercenary with type 1 for BL_MER: HP / SP from the mercenary, items from the master.</summary>
    // Ported from rathena src/map/skill.cpp:3552-3655 and 3531-3543 (commit 1c33058), GPL-3.0
    public static bool CheckCondition(MapInstance map, Mercenary md, SkillData s, int lv)
    {
        var sd = md.Owner;
        var data = map.Data!;
        lv = Math.Clamp(lv, 1, SkillData.MaxSkillLevel);
        var q = s.Require;
        var st = md.Status;
        int hp = q.Hp[lv - 1], sp = q.Sp[lv - 1], hpRate = q.HpRate[lv - 1], spRate = q.SpRate[lv - 1];
        var mhp = q.MaxHpTrigger[lv - 1];
        if (mhp > 0) hp += st.MaxHp * mhp / 100;
        hp += hpRate > 0 ? md.Hp * hpRate / 100 : st.MaxHp * -hpRate / 100;
        sp += spRate > 0 ? md.Sp * spRate / 100 : st.MaxSp * -spRate / 100;
        if (hp > 0 && md.Hp <= hp)
        {
            UnitSkill.Fail(sd, s.Id, SkillFail.HpInsufficient);
            return false;
        }
        if (sp > 0 && md.Sp <= sp)
        {
            UnitSkill.Fail(sd, s.Id, SkillFail.SpInsufficient);
            return false;
        }
        // check item existences (pc_search_inventory: the first stack of that item)
        var take = new List<(int Index, int Amount)>();
        for (var i = 0; i < q.ItemId.Length; i++)
        {
            if (q.ItemId[i] == 0) continue;
            var it = sd.Inventory.FirstOrDefault(x => x.NameId == q.ItemId[i] && x.Amount > 0);
            if (it is null || it.Amount < q.Amount[i])
            {
                UnitSkill.Fail(sd, s.Id);
                return false;
            }
            take.Add((it.Index, q.Amount[i]));
        }
        foreach (var (index, amount) in take) InventoryOps.Delete(sd, data, index, amount, reason: 1); // LOG_TYPE_CONSUME
        // skill_consume_hpspap -> status_zap; Magnum Break needs the HP but does not take it
        if (s.Id == MS_MAGNUM) hp = 0;
        if (hp > 0) md.Hp = Math.Max(0, md.Hp - hp);
        if (sp > 0) md.Sp = Math.Max(0, md.Sp - sp);
        if (hp > 0 || sp > 0) MercenaryPort.Heal(md, hp > 0, sp > 0, map.Now);
        return true;
    }

    /// <summary>skill_attack: SC_CHANGEUNDEAD turns the hit of these skills into 1 damage.</summary>
    // Ported from rathena src/map/skill.cpp:2889-2892 (commit 1c33058), GPL-3.0
    public static bool ChangeUndeadHit(MapInstance map, Unit bl, int skillId)
    {
        if (map.Data is not { } data || bl.Sc.Empty) return false;
        if (!(skillId is SkillIds.AL_INCAGI or SkillIds.AL_BLESSING or MER_INCAGI or MER_BLESSING
              || skillId == data.Skills.IdOf("CASH_BLESSING") || skillId == data.Skills.IdOf("CASH_INCAGI"))) return false;
        return bl.Sc.Has(data.StatusChanges.IdOf("SC_CHANGEUNDEAD"));
    }

    // ---- the kill bonus (mercenary_killbonus) ----

    public static bool IsKillBonus(int type) => type is >= ScMercFleeUp and <= ScMercHitUp;

    /// <summary>mercenary_killbonus: one of the five SC_MERC_* statuses at level 1-5 for 5 minutes.</summary>
    // Ported from rathena src/map/mercenary.cpp:453-457 (commit 1c33058), GPL-3.0
    public static void KillBonus(MapInstance map, Mercenary md)
    {
        int[] scs = [ScMercFleeUp, ScMercAtkUp, ScMercHpUp, ScMercSpUp, ScMercHitUp];
        var type = scs[map.Random.Next(scs.Length)];
        StatusChange.Start(map, md, md, type, 10000, map.Random.Between(1, 5), 0, 0, 0, 300_000); // Bonus lasts for 5 minutes
    }

    /// <summary>status_change_start for SC_MERC_*: val2 (15 per level for FLEE / ATK / HIT, 5 % per level for Max HP / SP).</summary>
    // Ported from rathena src/map/status.cpp:11809-11816 (commit 1c33058), GPL-3.0
    public static int KillBonusVal2(int type, int val1) => type is ScMercHpUp or ScMercSpUp ? 5 * val1 : 15 * val1;

    /// <summary>After the start: SC_MERC_HPUP recovers full HP, SC_MERC_SPUP full SP.</summary>
    // Ported from rathena src/map/status.cpp:13288-13293 (commit 1c33058), GPL-3.0
    public static void KillBonusStarted(MapInstance map, Unit bl, int type)
    {
        if (bl is not Mercenary md || type is not (ScMercHpUp or ScMercSpUp)) return;
        if (type == ScMercHpUp) md.Hp = md.Status.MaxHp;
        else md.Sp = md.Status.MaxSp;
        MercenaryPort.Heal(md, type == ScMercHpUp, type == ScMercSpUp, map.Now);
    }

    // ---- cooldowns (md->scd) ----

    /// <summary>The skill is still blocked (an entry whose time is over is dropped, skill_blockmerc_end).</summary>
    public static bool Blocked(Mercenary md, int skillId, long tick)
    {
        if (!md.SkillCooldowns.TryGetValue(skillId, out var until)) return false;
        if (until > tick) return true;
        md.SkillCooldowns.Remove(skillId);
        return false;
    }

    /// <summary>skill_blockmerc_start (+ clif_skill_cooldown to the master with display_status_timers).</summary>
    // Ported from rathena src/map/skill.cpp:14022-14038 (commit 1c33058), GPL-3.0
    public static bool BlockStart(Mercenary md, int skillId, int ms, long tick)
    {
        if ((md.Map ?? md.Owner.Map)?.Data is not { } data || data.Skills.Get(skillId) is null || ms < 1) return false;
        md.SkillCooldowns[skillId] = tick + ms;
        if (data.Battle.Get("display_status_timers", 1) != 0)
            md.Owner.Send(new ZcSkillPostdelay { SkillId = (ushort)skillId, DelayTm = (uint)ms });
        return true;
    }

    /// <summary>skill_blockmerc_clear.</summary>
    // Ported from rathena src/map/skill.cpp:14045-14053 (commit 1c33058), GPL-3.0
    public static void BlockClear(Mercenary md)
    {
        if ((md.Map ?? md.Owner.Map)?.Data is { } data && data.Battle.Get("display_status_timers", 1) != 0)
            foreach (var id in md.SkillCooldowns.Keys)
                md.Owner.Send(new ZcSkillPostdelay { SkillId = (ushort)id, DelayTm = 0 });
        md.SkillCooldowns.Clear();
    }

    // ---- packets ----

    /// <summary>clif_mercenary_skillblock: ZC_MER_SKILLINFO_LIST (rathena walks an unordered map; this goes by skill id).</summary>
    // Ported from rathena src/map/clif.cpp:18322-18355 (commit 1c33058), GPL-3.0
    public static ZcMerSkillinfoList SkillBlock(Mercenary md, GameData data)
    {
        var packet = new ZcMerSkillinfoList();
        foreach (var (id, lv) in md.Db.Skills.OrderBy(e => e.Key))
        {
            if (!IsMercSkill(id) || data.Skills.Get(id) is not { } s) continue;
            var raw = System.Text.Encoding.ASCII.GetBytes(s.Name);
            packet.Skills.Add(new MerSkillinfo
            {
                Id = (ushort)id, Inf = (uint)s.Inf, Level = (ushort)lv, Sp = (ushort)s.Require.Sp[Math.Clamp(lv, 1, SkillData.MaxSkillLevel) - 1],
                Range = (ushort)SkillTree.Range2(md, s, lv, data), Name = raw.Length > 23 ? raw[..23] : raw, Upgradable = 0,
            });
        }
        return packet;
    }

    // ---- the fallback AI (not in rathena, see the header) ----

    /// <summary>
    /// CompanionAi's server AI for a mercenary with an enemy target: use the first attack skill it has (lowest skill id)
    /// that is off cooldown and that its SP pays for. True when a cast started.
    /// </summary>
    public static bool ServerAi(MapInstance map, Mercenary md, Mob target)
    {
        var data = map.Data;
        if (data is null || md.Cast.Casting || map.Now < md.CanActTick || md.Owner.Map != map) return false;
        foreach (var (id, maxLv) in md.Db.Skills.OrderBy(e => e.Key))
        {
            if (data.Skills.Get(id) is not { } s || (s.Inf & 0x01) == 0) continue; // INF_ATTACK_SKILL
            if (UnitSkill.CastTypeOf(s) != CastType.Damage && id != ML_BRANDISH) continue;
            if (Blocked(md, id, map.Now)) continue;
            var lv = Math.Clamp(maxLv, 1, SkillData.MaxSkillLevel);
            if (s.Require.Sp[lv - 1] >= md.Sp || s.Require.ItemId.Any(i => i != 0)) continue;
            if (!Combat.BattleCheckRange(md, target, SkillTree.Range2(md, s, lv, data))) continue;
            if (RequestId(map, md.Owner, id, lv, target.Id)) return true;
        }
        return false;
    }

    // ---- the skills ----

    /// <summary>MA_CHARGEARROW (mercenary_arrowrepel.cpp).</summary>
    public sealed class ArrowRepel() : WeaponSkillImpl(MA_CHARGEARROW)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 50;
    }

    /// <summary>MA_DOUBLE (mercenary_doublestrafe.cpp).</summary>
    public sealed class DoubleStrafe() : WeaponSkillImpl(MA_DOUBLE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 10 * (lv - 1);
    }

    /// <summary>MA_SHOWER (mercenary_arrowshower.cpp, RENEWAL ratio): SkillImplRecursiveDamageSplash.</summary>
    public sealed class ArrowShower() : SplashSkillImpl(MA_SHOWER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 50 + 10 * lv;
    }

    /// <summary>
    /// MA_SKIDTRAP, MA_LANDMINE, MA_SANDMAN, MA_FREEZINGTRAP (mercenary_skidtrap.cpp, _landmine.cpp, _sandman.cpp,
    /// _freezingtrap.cpp): skill_unitsetting, and the status the trap's hit starts.
    /// </summary>
    public sealed class Trap(int skillId, int sc, Func<int, int> rate) : SkillImpl(skillId)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (sc != Sc.None) StatusChange.ScStart1(map, src, target, sc, rate(lv), lv, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    /// <summary>MA_REMOVETRAP (mercenary_removetrap.cpp): mercenaries can remove any trap; nothing is given back.</summary>
    public sealed class RemoveTrap() : SkillImpl(MA_REMOVETRAP)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is not SkillUnitBl su || su.Group is not { } g || map.Data!.Skills.Get(g.SkillId) is not { } sk
                || !sk.Inf2.Contains("IsTrap")) return;
            UnitSkill.NoDamageOnCell(map, src, su.Cell, SkillId, lv);
            SkillUnits.DelUnit(map, g, su.Cell);
        }
    }

    /// <summary>MA_SHARPSHOOTING (mercenary_focusedarrowstrike.cpp, skill_eightpath_algorithm yes): a line of targets.</summary>
    public sealed class FocusedArrowStrike() : SkillImpl(MA_SHARPSHOOTING)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 300 + 300 * lv; // RENEWAL
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var s = map.Data!.Skills.Get(SkillId)!;
            var type = SkillAttack.TypeOf(s);
            SkillAttack.AreaTemp[1] = target.Id;
            // map_foreachindir(skill_attack_area, ...): the target itself gets a full attack, the others no animation
            var hit = SkillAttack.ForEachInDir(map, src.X, src.Y, target.X, target.Y, s.GetSplash(lv), s.GetMaxCount(lv), 0, src,
                SkillFlag.BctEnemy, t => SkillAttack.Attack(map, type, src, src, t, SkillId, lv, tick,
                    t.Id == SkillAttack.AreaTemp[1] ? flag : flag | SkillFlag.Animation));
            // these skills hit at least the target if the AoE doesn't hit
            if (hit == 0) SkillAttack.Attack(map, type, src, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>MER_BENEDICTION, MER_COMPRESS, MER_MENTALCURE, MER_RECUPERATE, MER_REGAIN, MER_TENDER: end the statuses.</summary>
    public sealed class Cure(int skillId, params int[] types) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            foreach (var type in types) StatusChange.End(map, target, type);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>MER_BLESSING, MER_INCAGI (mercenary_blessing.cpp, _increaseagility.cpp): a player under Change Undead is hurt instead.</summary>
    public sealed class Buff(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var data = map.Data!;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (target is Player p && target.Sc.Has(data.StatusChanges.IdOf("SC_CHANGEUNDEAD")))
            {
                if (p.Character.Hp > 1) SkillAttack.Attack(map, BattleFlagType.Misc, src, src, target, SkillId, lv, tick, flag);
                return;
            }
            if (data.Skills.Get(SkillId)?.Sc is { } type and >= 0)
                StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>MER_CRASH (mercenary_crash.cpp).</summary>
    public sealed class Crash() : WeaponSkillImpl(MER_CRASH)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, 6 * lv, lv, UnitSkill.Time2(map, SkillId, lv));

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 10 * lv;
    }

    /// <summary>MER_DECAGI (mercenary_decreaseagi.cpp).</summary>
    public sealed class DecreaseAgi() : SkillImpl(MER_DECAGI)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var s = Combat.StatusOf(src);
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart1(map, src, target, Sc.DecreaseAgi, 50 + lv * 3 + (SkillHelpers.Level(src) + s.Int) / 5, lv,
                    UnitSkill.Time(map, SkillId, lv)));
        }
    }

    /// <summary>MER_ESTIMATION (mercenary_sense.cpp): the monster's information to the master; fails on players.</summary>
    public sealed class Sense() : SkillImpl(MER_ESTIMATION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Mercenary mer) return;
            var sd = mer.Owner;
            if (target is Player)
            {
                UnitSkill.Fail(sd, SkillId); // Fail on Players
                return;
            }
            if (target is Mob dstmd) WizardSkills.Sense.Estimation(map, sd, dstmd);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>MER_INVINCIBLEOFF2 (mercenary_mindblaster.cpp): ends SC_INVINCIBLE.</summary>
    public sealed class MindBlaster() : SkillImpl(MER_INVINCIBLEOFF2)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            StatusChange.End(map, target, map.Data!.StatusChanges.IdOf("SC_INVINCIBLE"));
        }
    }

    /// <summary>MER_KYRIE (mercenary_kyrieeleison.cpp).</summary>
    public sealed class Kyrie() : SkillImpl(MER_KYRIE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, target, target, SkillId, lv,
                StatusChange.ScStart1(map, src, target, Sc.Kyrie, 100, lv, UnitSkill.Time(map, SkillId, lv)));
    }

    /// <summary>MER_LEXDIVINA (mercenary_lexdivina.cpp): ends silence, or silences after 1 s (SkillTimers).</summary>
    public sealed class LexDivina() : SkillImpl(MER_LEXDIVINA)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target.Sc.Has(Sc.Silence)) StatusChange.End(map, target, Sc.Silence);
            else SkillTimers.Add(map, src, tick + 1000, target.Id, 0, 0, SkillId, lv, 100, flag);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>MER_MAGNIFICAT (mercenary_magnificat.cpp): the mercenary, then its master's party (or the master alone).</summary>
    public sealed class Magnificat() : SkillImpl(MER_MAGNIFICAT)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Mercenary mer) return;
            var time = UnitSkill.Time(map, SkillId, lv);
            UnitSkill.NoDamage(map, target, target, SkillId, lv, StatusChange.ScStart1(map, src, target, Sc.Magnificat, 100, lv, time));
            var master = mer.Owner;
            if ((flag & 1) != 0 || master.Map != map) return;
            if ((master.Character.PartyId ?? 0) != 0)
                PriestSkills.ForEachPartyMember(map, master, map.Data!.Skills.Get(SkillId)!.GetSplash(lv),
                    m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
            else
                UnitSkill.NoDamage(map, src, master, SkillId, lv, StatusChange.ScStart1(map, src, target, Sc.Magnificat, 100, lv, time));
        }
    }

    /// <summary>MER_PROVOKE (mercenary_provoke.cpp).</summary>
    public sealed class Provoke() : SkillImpl(MER_PROVOKE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var data = map.Data!;
            var ts = Combat.StatusOf(target);
            if (target is Mob m0 && (m0.Mode & MobMode.StatusImmune) != 0) return;
            if (StatusChange.IsUndead(ts.Race, ts.DefEle, data.Battle)) return;
            // Official chance is 70% + 3%*skill_lv + srcBaseLevel% - tarBaseLevel%
            if (!StatusChange.ScStart1(map, src, target, Sc.Provoke, 70 + 3 * lv + SkillHelpers.Level(src) - SkillHelpers.Level(target), lv,
                    UnitSkill.Time(map, SkillId, lv)))
                return; // clif_skill_fail only for a player caster
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastCancel(map, target); // unit_skillcastcancel(target, 2)
            if (target is Mob md)
            {
                md.ProvokeFlag = src.Id; // dstmd->state.provoke_flag
                MobAi.Target(map, md, src);
            }
        }
    }

    /// <summary>MER_SCAPEGOAT (mercenary_scapegoat.cpp): the master gets the mercenary's HP, the mercenary dies.</summary>
    public sealed class Scapegoat() : SkillImpl(MER_SCAPEGOAT)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Mercenary mer || mer.Owner.Map != map) return;
            SkillHelpers.Heal(map, mer.Owner, mer.Hp, 0, 2);
            Combat.StatusDamage(map, src, src, mer.Status.MaxHp, 0);
        }
    }

    /// <summary>MER_SIGHT (mercenary_sight.cpp).</summary>
    public sealed class Sight() : SkillImpl(MER_SIGHT)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, Sc.Sight, 100, lv, SkillId, UnitSkill.Time(map, SkillId, lv)));
    }

    /// <summary>ML_BRANDISH (mercenary_brandishspear.cpp): four bands in front, shorter ones for the higher levels.</summary>
    public sealed class BrandishSpear() : SkillImpl(ML_BRANDISH)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var r = 100 + 20 * lv;
            ratio += -100 + r;
            if (lv > 3 && mflag == 0) ratio += r / 2;
            if (lv > 6 && mflag == 0) ratio += r / 4;
            if (lv > 9 && mflag == 0) ratio += r / 8;
            if (lv > 6 && mflag == 1) ratio += r / 2;
            if (lv > 9 && mflag == 1) ratio += r / 4;
            if (lv > 9 && mflag == 2) ratio += r / 2;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!);
            SkillAttack.Attack(map, type, src, src, target, SkillId, lv, tick, SkillAttack.AreaTemp[1] != target.Id ? flag | SkillFlag.Animation : flag);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var s = map.Data!.Skills.Get(SkillId)!;
            SkillAttack.AreaTemp[1] = target.Id;
            int splash = s.GetSplash(lv), max = s.GetMaxCount(lv);
            // the caster is never a player here, so the misc flag (sd ? 1..3 : 0) is always 0
            var f = flag | SkillFlag.BctEnemy;
            void Band(int length, int offset) =>
                SkillAttack.ForEachInDir(map, src.X, src.Y, target.X, target.Y, splash, length, offset, src, f,
                    t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f));
            if (lv >= 10) Band(1, max - 1);
            if (lv >= 7) Band(1, max - 2);
            if (lv >= 4) Band(1, max - 3);
            Band(max - 3, 0);
        }
    }

    /// <summary>ML_DEVOTION (mercenary_sacrifice.cpp): the mercenary devotes its master.</summary>
    public sealed class Sacrifice() : SkillImpl(ML_DEVOTION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Mercenary mer || target is not Player dstsd) return; // Only players can be devoted
            var data = map.Data!;
            var diff = Math.Abs(SkillHelpers.Level(src) - dstsd.Character.BaseLevel);
            if (diff > data.Battle.Get("devotion_level_difference", 10) // Level difference requeriments
                || (dstsd.Sc.Get(Devotion.Sc) is { } other && other.Val1 != src.Id) // Cannot Devote a player devoted from another source
                || dstsd.Merc != mer // Mercenary only can devote owner
                || data.Jobs.IsJob(data.Jobs.Get(dstsd.Character.Class)?.MapId ?? 0, JobDb.SecondMask, "CRUSADER") // Crusader Cannot be devoted
                || dstsd.Sc.Has(data.StatusChanges.IdOf("SC_HELLPOWER"))) // Players affected by SC_HELLPOWER cannot be devoted.
                return;
            mer.DevotionFlag = true; // Mercenary Devoting Owner
            var range = SkillTree.Range2(src, data.Skills.Get(SkillId)!, lv, data);
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart4(map, src, target, Devotion.Sc, 10000, src.Id, 0, range, 0, UnitSkill.Time2(map, SkillId, lv)));
            Devotion.Send(map, mer, null);
        }
    }

    /// <summary>ML_PIERCE (mercenary_pierce.cpp): one hit per size step.</summary>
    public sealed class Pierce() : WeaponSkillImpl(ML_PIERCE)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) =>
            d.Div = d.Div > 0 ? target.Size + 1 : -(target.Size + 1);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 10 * lv;

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) => hitRate += hitRate * 5 * lv / 100;
    }

    /// <summary>MS_BASH (mercenary_bash.cpp).</summary>
    public sealed class Bash() : WeaponSkillImpl(MS_BASH)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 30 * lv;

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) => hitRate += hitRate * 5 * lv / 100;
    }

    /// <summary>MS_BOWLINGBASH (mercenary_bowlingbash.cpp): the old gutter-line Bowling Bash, the target pushed cell by cell.</summary>
    public sealed class BowlingBash() : WeaponSkillImpl(MS_BOWLINGBASH)
    {
        [ThreadStatic] private static HashSet<int>? _bowlingDb; // bowling_db, per map thread

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) => d.Blewcount = 0;

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 40 * lv;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var db = _bowlingDb ??= [];
            var area = map.Data!.Battle.Get("bowling_bash_area", 0);
            // chain effect and check range gets reduction by recursive depth
            var c = (lv - (flag & 0xFFF) + 1) / 2;
            int minX, maxX, minY, maxY;
            if (area == 0) // gutter line system
            {
                minX = Math.Max(src.X - c - (src.X - c) % 40, 0);
                maxX = minX + 39;
                minY = Math.Max(src.Y - c - (src.Y - c) % 40, 0);
                maxY = minY + 39;
            }
            else if (area == 1) // gutter line system without demi gutter bug
            {
                minX = src.X - src.X % 40;
                maxX = minX + 39;
                minY = src.Y - src.Y % 40;
                maxY = minY + 39;
            }
            else // area around caster
            {
                minX = src.X - area;
                maxX = src.X + area;
                minY = src.Y - area;
                maxY = src.Y + area;
            }
            int dir;
            if ((flag & 0xFFF) > 0)
            {
                if (target.X < minX || target.X > maxX || target.Y < minY || target.Y > maxY) return; // outside the area
                if (db.Contains(target.Id)) return; // already hit
                dir = map.Random.Next(8);
            }
            else
            {
                db.Clear();
                dir = ((int)src.Dir + 4) % 8; // direction is walkpath
            }
            db.Add(target.Id);
            int tx = target.X, ty = target.Y;
            for (var i = 0; i < c; i++)
            {
                // target coordinates (get changed even if knockback fails)
                tx -= PathSearchPort.DirX[dir];
                ty -= PathSearchPort.DirY[dir];
                if (!map.Cells.Walkable(tx, ty) && !map.Cells.Shootable(tx, ty)) break; // CELL_CHKWALL
                Knockback.Blown(map, src, target, 1, dir, BlownFlag.None);
                int x0 = Math.Max(minX, tx - 1), y0 = Math.Max(minY, ty - 1), x1 = Math.Min(maxX, tx + 1), y1 = Math.Min(maxY, ty + 1);
                if (x0 > x1 || y0 > y1) continue;
                var count = SkillAttack.ForEachInArea(map, x0, y0, x1, y1, src, flag | SkillFlag.BctEnemy, null);
                if (count == 0) continue;
                var f = (flag | SkillFlag.BctEnemy) + 1; // recursive call
                SkillAttack.ForEachInArea(map, x0, y0, x1, y1, src, f, t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f));
                if (target.X >= minX && target.X <= maxX && target.Y >= minY && target.Y <= maxY) // self-collision
                    base.CastEndDamageId(map, src, target, lv, tick, (flag & 0xFFF) > 0 ? SkillFlag.Animation | count : count);
                break;
            }
            // original hit or chain hit depending on flag
            base.CastEndDamageId(map, src, target, lv, tick, (flag & 0xFFF) > 0 ? SkillFlag.Animation : 0);
        }
    }

    /// <summary>MS_MAGNUM (mercenary_magnumbreak.cpp).</summary>
    public sealed class MagnumBreak() : SkillImpl(MS_MAGNUM)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += mflag == 1 ? 20 * lv : 10 * lv; // inner 3x3 / outer 5x5

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) => hitRate += hitRate * 10 * lv / 100;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0) return;
            // the distance is only added for a player caster
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag | SkillFlag.Animation);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SkillAttack.AreaTemp[1] = 0;
            var splash = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, src, splash, src, f, t =>
            {
                if (Combat.BattleCheckRange(src, t, splash)) UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f); // shoot range
            }, skillUnits: true);
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
            // RENEWAL: 20% of the damage becomes fire
            StatusChange.ScStart4(map, src, src, Sc.SubWeaponProperty, 100, 3 /* ELE_FIRE */, 20, SkillId, 0, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    /// <summary>MS_REFLECTSHIELD (mercenary_shieldreflect.cpp): not under SC_DARKCROW.</summary>
    public sealed class ShieldReflect() : StatusSkillImpl(MS_REFLECTSHIELD)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target.Sc.Has(map.Data!.StatusChanges.IdOf("SC_DARKCROW"))) return; // clif_skill_fail only for a player caster
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
        }
    }
}

// Using a skill: from the client request to the skill's effect. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/clif.cpp clif_parse_skill_toid ~12880-12990 and clif_parse_UseSkillToPosSub 13002-13098 (canact
//     check, level cap, INF_SELF_SKILL), clif_skillcasting 5931-5972, clif_skillcastcancel 5974-5980,
//     clif_skill_fail 6007-6033, clif_skill_cooldown 6035-6044, clif_skill_damage 6050-6160,
//     clif_skill_nodamage 6162-6194, clif_skill_poseffect 6196-6214;
//   src/map/unit.cpp unit_skilluse_id2 2077-2580, unit_skilluse_pos2 2605-2770, unit_set_castdelay 1980-1991,
//     unit_skillcastcancel 3408-3460;
//   src/map/skill.cpp skill_castfix 10122-10185, skill_vfcastfix 10253-10360, skill_delayfix 10385-10490,
//     skill_get_casttype, skill_castend_id 4851-5240, skill_castend_id_check, skill_castend_pos 5246-5397,
//     skill_castend_pos2 5400-5465, skill_castend_damage_id 4178-4250, skill_castend_nodamage_id 4365-4450,
//     skill_check_condition_castbegin 8237-9222 and _castend 9325-9590 (the generic checks: state, weapon,
//     HP/SP/zeny, items), skill_get_requirement 9734-9900 (HP/SP/zeny/items, SP rate, dsprate),
//     skill_consume_requirement 9593-9730, pc_get_skillcooldown 7299-7323, skill_blockpc_start 13915-13950.
// The stepaction of a player walking into range follows unit.cpp:2341-2351 / 2677-2690 and 474-492 (cast on the step).
// Item skills (sd->skillitem, itemskill) follow clif.cpp:12933-12968 / 13050-13085, skill.cpp:823-850 (skill_isNotOk),
// 8244 / 8283-8310 / 9334 / 9367 (castbegin / castend), 9746 (no requirements), 5075 / 5179 / 5224-5230 / 5337 /
// 5365-5381 (no delay unless the skill has one; cleared after the cast) and unit.cpp:1884 (no attack delay).
// Left out: Hocus-Pocus's abra_flag (Skills/SageSkills.cs casts it as an item skill), ksprotection, ignore_range, SC_CLOAKING
// and other status ends on cast, skill_keep_using, the RENEWAL_CAST status reductions other than Suffragium, Poem of
// Bragi and Slow Cast, OFFICIAL_WALKPATH for ground skills, GvG/BG range rules, duel and the rest of skill_isNotOk (noskill,
// skill_amotion_leniency, the other per-skill map rules; UnitSkill.IsNotOk has the vending / buying store flags, the rental
// mount (SC_ALL_RIDING) and npc_isnear).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using RoServer.Core.Primitives;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Skills;

/// <summary>unit_data skilltimer / skill_id / skill_lv / skilltarget / skillx / skilly.</summary>
public sealed class CastState
{
    internal TimerHandle? Timer;
    public bool Casting => Timer is not null;
    public int SkillId { get; internal set; }
    public int SkillLv { get; internal set; }
    public int TargetId { get; internal set; }
    public int X { get; internal set; }
    public int Y { get; internal set; }
    public bool CastCancel { get; internal set; }
    /// <summary>
    /// The bolt's cast timer while SO_SPELLFIST (cast time 0) runs on top of it: rathena keeps ud->skilltimer and
    /// spellfist.cpp's unit_skillcastcancel(src, 1) deletes it after the skill's packet (UnitSkill.CancelHeldCast).
    /// </summary>
    internal TimerHandle? HeldTimer;
    /// <summary>When the running cast ends (map clock).</summary>
    public long CastEnd { get; internal set; }
}

/// <summary>useskill_fail_cause (clif.hpp).</summary>
public enum SkillFail : byte
{
    Level = 0, SpInsufficient = 1, HpInsufficient = 2, StuffInsufficient = 3, SkillInterval = 4, Money = 5, ThisWeapon = 6,
    RedJamstone = 7, BlueJamstone = 8, WeightOver = 9, HolyWater = 13, Ancilla = 14, PaintBrush = 24, Pos = 26, NeedEquipmentKunai = 34, NeedItem = 71, NeedEquipment = 72,
    Spirits = 74, ThereAreNpcAround = 83, NeedMoreBullet = 84, Coins = 85, ApInsufficient = 100, Max = 112,
}

public enum CastType { Ground, Damage, NoDamage }

public static class UnitSkill
{
    public const int SecurityCastTime = 100; // skill.hpp:201
    private const int StMoveEnable = 7, StHidden = 1, StCart = 4, StShield = 5, StWater = 8;
    // e_require_state (skill.hpp:697-717)
    private const int StRiding = 2, StFalcon = 3, StRecoverWeightRate = 6, StRidingDragon = 9, StWug = 10, StRidingWug = 11,
        StElementalSpirit = 13, StElementalSpirit2 = 14, StPeco = 15, StSunStance = 16, StMoonStance = 17, StStarStance = 18,
        StUniverseStance = 19;
    // sc_type (status.hpp:1043-1048)
    private const int ScLunarstance = 709, ScUniversestance = 710, ScSunstance = 711, ScStarstance = 714;
    // useskill_fail_cause (clif.hpp:432, 464, 487)
    private const SkillFail FailDragon = (SkillFail)25, FailCart = (SkillFail)57, FailElSummon = (SkillFail)79;

    // ---- packets ----

    /// <summary>clif_skill_fail (display_skill_fail 2: skip only the "delay" message for... none for players here).</summary>
    public static void Fail(Player p, int skillId, SkillFail cause = SkillFail.Level, int btype = 0, int itemId = 0)
    {
        // Ported from rathena src/map/clif.cpp:6007-6018 and pc.cpp:2170-2171 (commit 1c33058), GPL-3.0
        var conf = p.Map?.Data?.Battle.Get("display_skill_fail", 2) ?? 2;
        if ((conf & 1) != 0) return; // all skill-failed messages off
        if (cause == SkillFail.SkillInterval && !(p.SkillState.ShowDelay ?? (conf & 2) == 0)) return; // sd->state.showdelay
        if (skillId == SkillIds.RG_SNATCHER && (conf & 4) != 0) return;
        if (skillId == SkillIds.TF_POISON && (conf & 8) != 0) return;
        p.Send(new ZcAckTouseskill { SkillId = (ushort)skillId, Btype = btype, ItemId = (uint)itemId, Flag = 0, Cause = (byte)cause });
    }

    /// <summary>clif_skillcasting: ZC_USESKILL_ACK to the area.</summary>
    public static void Casting(MapInstance map, Unit src, Unit? target, int x, int y, int skillId, int lv, int element, long casttime)
    {
        var range = map.Data?.Skills.Get(skillId) is { } s && map.Data is { } d ? SkillTree.Range2(src, s, lv, d) : 0;
        if (target is not null && !Combat.CheckDistance(src, target, range)) element = 0; // ELE_NEUTRAL when out of range
        if (element is < 0 or >= 10) element = 0; // ELE_NONE < property < ELE_ALL, else ELE_NEUTRAL (clif.cpp:5945-5949)
        // a disguised caster: AREA_WOS, then its copy (clif.cpp:5958-5964)
        Units.Disguise.SendAreaWos(map, src, src.X, src.Y, new ZcUseskillAck
        {
            SrcId = (uint)src.Id, DstId = (uint)(target?.Id ?? 0), X = (ushort)x, Y = (ushort)y, SkillId = (ushort)skillId,
            Element = (uint)element, DelayTime = (uint)Math.Max(casttime, 0), Disposable = 0, AttackMt = 0,
        }, c => c.SrcId = Units.Disguise.SelfId(src));
        if (map.Data?.Skills.Get(skillId) is { } sd && sd.Inf2.Contains("ShowScale")) Scale(map, src, skillId, lv, casttime);
    }

    /// <summary>
    /// clif_skill_scale (clif.cpp:5889-5911): the area of an INF2_SHOWSCALE skill being cast, at the caster's cell, when
    /// battle show_skill_scale is on; a disguised caster gets it with its -id after the AREA_WOS one.
    /// </summary>
    private static void Scale(MapInstance map, Unit src, int skillId, int lv, long casttime)
    {
        if (map.Data?.Battle.Get("show_skill_scale", 1) == 0) return;
        Units.Disguise.SendAreaWos(map, src, src.X, src.Y, new ZcSkillScale
        {
            Aid = (uint)src.Id, SkillId = (short)skillId, SkillLv = (short)lv, X = (short)src.X, Y = (short)src.Y,
            Casttime = unchecked((uint)(int)casttime),
        }, c => c.Aid = Units.Disguise.SelfId(src));
    }

    /// <summary>clif_skill_nodamage: ZC_USE_SKILL to the area (heal amounts are capped to int16 for the level field).</summary>
    public static void NoDamage(MapInstance map, Unit? src, Unit dst, int skillId, int heal, bool success = true)
    {
        var p = new ZcUseSkill
        {
            SkillId = (ushort)skillId, Level = Math.Min(heal, short.MaxValue), TargetAid = (uint)dst.Id,
            SrcAid = (uint)(src?.Id ?? 0), Result = (sbyte)(success ? 1 : 0),
        };
        // clif.cpp:6175-6189: a disguised target gets its copy; a disguised source gets one with its -id (the target's
        // own id again when the target is disguised too)
        Units.Disguise.SendAreaWos(map, dst, dst.X, dst.Y, p, c => c.TargetAid = Units.Disguise.SelfId(dst));
        if (src is Player { Disguise: not 0 } sp)
            sp.Send(Units.Disguise.Copy(p, c => c.SrcAid = Units.Disguise.SelfId(src)));
    }

    /// <summary>clif_skill_nodamage on a skill unit (BL_SKILL target).</summary>
    public static void NoDamageOnCell(MapInstance map, Unit src, SkillUnitCell cell, int skillId, int lv)
    {
        var p = new ZcUseSkill
        {
            SkillId = (ushort)skillId, Level = (short)lv, TargetAid = (uint)cell.Id, SrcAid = (uint)src.Id, Result = 1,
        };
        map.SendArea(cell.X, cell.Y, p);
        if (src is Player { Disguise: not 0 } sp) sp.Send(Units.Disguise.Copy(p, c => c.SrcAid = Units.Disguise.SelfId(src))); // clif.cpp:6182-6189
    }

    /// <summary>clif_skill_poseffect: ZC_NOTIFY_GROUNDSKILL to the area (a disguised caster: AREA_WOS and its copy, clif.cpp:6207-6215).</summary>
    public static void PosEffect(MapInstance map, Unit src, int skillId, int lv, int x, int y, long tick) =>
        Units.Disguise.SendAreaWos(map, src, src.X, src.Y, new ZcNotifyGroundskill
        {
            SkillId = (ushort)skillId, Aid = (uint)src.Id, Level = (short)lv, X = (short)x, Y = (short)y, StartTime = (uint)tick,
        }, c => c.Aid = Units.Disguise.SelfId(src));

    /// <summary>DMGVAL_IGNORE (clif.hpp): no damage number is shown.</summary>
    public const int DmgValIgnore = -30000;

    /// <summary>clif_skill_damage: ZC_NOTIFY_SKILL to the area (DMG_SINGLE goes out as DMG_MULTI_HIT, PACKETVER &gt;= 20131223).</summary>
    public static void Damage(MapInstance map, Unit src, Unit dst, long tick, int sdelay, int ddelay, long damage, int div,
        int skillId, int lv, DamageType type, int srcIdOverride = 0)
    {
        // clif_calc_delay (clif.cpp:5143-5172): against endure the hit count picks single or multi first
        if (damage > 0 && Combat.IsEndure(map, dst, tick, visible: true))
        {
            if (div > 1 && type == DamageType.Single) type = DamageType.MultiHit;
            else if (div < 2 && type == DamageType.MultiHit) type = DamageType.Single;
            type = type switch
            {
                DamageType.Splash => DamageType.SplashEndure,
                DamageType.Normal or DamageType.Critical or DamageType.Single => DamageType.Endure,
                DamageType.MultiHit => DamageType.MultiHitEndure,
                _ => type,
            };
        }
        // clif.cpp:6075-6082: not for DMGVAL_IGNORE (-30000, a skill effect without a damage number)
        if (type == DamageType.Single && damage != DmgValIgnore) type = DamageType.MultiHit;
        var p = new ZcNotifySkill
        {
            SkillId = (ushort)skillId, Aid = (uint)(srcIdOverride != 0 ? srcIdOverride : src.Id), TargetId = (uint)dst.Id, StartTime = (uint)tick,
            AttackMt = sdelay, AttackedMt = ddelay, Damage = (int)Math.Clamp(damage, int.MinValue, int.MaxValue),
            Level = (short)lv, Count = (short)div, Action = (sbyte)type,
        };
        // clif.cpp:6084-6102: a disguised target gets its copy; a disguised source gets one with its -id, the target's own
        // id, and a positive damage shown as -1
        Units.Disguise.SendAreaWos(map, dst, dst.X, dst.Y, p, c => c.TargetId = Units.Disguise.SelfId(dst));
        if (src is Player { Disguise: not 0 } sp)
            sp.Send(Units.Disguise.Copy(p, c =>
            {
                c.Aid = Units.Disguise.SelfId(src);
                if (damage > 0) c.Damage = -1;
            }));
    }

    // ---- data helpers ----

    /// <summary>skill_get_casttype.</summary>
    public static CastType CastTypeOf(SkillData s)
    {
        if ((s.Inf & 0x02) != 0) return CastType.Ground; // INF_GROUND_SKILL
        if ((s.Inf & 0x10) != 0) return CastType.NoDamage; // INF_SUPPORT_SKILL
        if ((s.Inf & 0x04) != 0) return s.Inf2.Contains("NoTargetSelf") ? CastType.Damage : CastType.NoDamage; // INF_SELF_SKILL
        return s.Nk.Contains("NoDamage") ? CastType.NoDamage : CastType.Damage;
    }

    /// <summary>skill_castfix (RENEWAL_CAST): the database cast time and the casting_rate config.</summary>
    // Ported from rathena src/map/skill.cpp:10122-10185 (commit 1c33058), GPL-3.0
    public static int CastFix(GameData data, SkillData s, int lv)
    {
        double time = s.GetCast(lv);
        var rate = data.Battle.Get("casting_rate", 100);
        if (rate != 100) time = time * rate / 100;
        return Math.Max((int)time, 0);
    }

    /// <summary>skill_vfcastfix: variable time reduced by DEX/INT, plus the fixed time.</summary>
    // Ported from rathena src/map/skill.cpp:10253-10360 (commit 1c33058), GPL-3.0
    public static int VfCastFix(GameData data, Unit bl, SkillData s, int lv, double time)
    {
        if (time < 0) return 0;
        if (bl is Mob) return (int)time;
        var fixedTime = s.GetFixedCast(lv);
        int fixcastR = 0, reduceCastRate = 0;
        if (fixedTime < 0)
        {
            var dfc = data.Battle.Get("default_fixed_castrate", 20);
            if (dfc > 0)
            {
                fixedTime = (int)time * dfc / 100;
                time = time * (100 - dfc) / 100;
            }
            else fixedTime = 0;
        }
        SkillItemBonus.VfCast(bl, s.Id, s.CastNoDex, ref time, ref fixedTime, ref reduceCastRate, ref fixcastR); // item bonuses (skill.cpp:10276-10310)
        // Adjusted by active statuses (skill.cpp:10312-10368); only the ported ones
        var varcastR = 0;
        void VarcastReduction(int val)
        {
            if ((varcastR += val) != 0 && varcastR >= 0) time *= 1 - (float)Math.Min(val, 100) / 100;
        }
        if (!bl.Sc.Empty && (s.CastNoDex & 2) == 0 && NpcStatusSkills.VarCastReduction(bl.Sc) is var slow and not 0) VarcastReduction(slow); // SC_SLOWCAST (skill.cpp:10315-10316)
        if (!bl.Sc.Empty && (s.CastNoDex & 2) == 0 && ThirdJobExtras.CastReduction(bl.Sc) is var lazy and not 0) VarcastReduction(lazy); // SC__LAZINESS (skill.cpp:10317-10318)
        if (!bl.Sc.Empty && (s.CastNoDex & 2) == 0 && bl.Sc.Get(Status.Sc.Suffragium) is { } suff) VarcastReduction(suff.Val2); // RENEWAL: it stays
        if (!bl.Sc.Empty && (s.CastNoDex & 2) == 0 && WarlockSkills.TelekinesisCast(bl.Sc) is var tki and not 0) VarcastReduction(tki); // SC_TELEKINESIS_INTENSE (skill.cpp:10338-10339)
        if (!bl.Sc.Empty && (s.CastNoDex & 2) == 0 && TaekwonHooks.VarCastReduction(bl.Sc) is var fairy and not 0) VarcastReduction(fairy); // SC_SOULFAIRY (skill.cpp:10340-10341)
        if (!bl.Sc.Empty && (s.CastNoDex & 2) == 0) reduceCastRate += ProfessorSkills.MemorizeRate(bl, s.Id); // SC_MEMORIZE (skill.cpp:10325-10331)
        if (!bl.Sc.Empty) reduceCastRate += BardSkills.CastRate(bl.Sc); // SC_POEMBRAGI (skill.cpp:10332-10333)
        if (!bl.Sc.Empty) fixcastR = Math.Max(fixcastR, ArchBishopSkills.SecramentFixcast(bl.Sc)); // SC_SECRAMENT (skill.cpp:10343-10344)
        if (!bl.Sc.Empty) fixcastR = Math.Max(fixcastR, ThirdJobExtras.FixcastRate(bl, s.Id)); // WL_RADIUS (skill.cpp:10345-10346)
        if (!bl.Sc.Empty) fixcastR = Math.Max(fixcastR, NinjaGunHooks.FixcastRate(bl.Sc)); // SC_HEAT_BARREL (skill.cpp:10349-10350)
        if (!bl.Sc.Empty) ThirdJobHooks2.CastFix(bl, lv, ref fixcastR, ref fixedTime); // SC_DANCEWITHWUG, SC_SWINGDANCE, SC_MANDRAGORA, the wind options (skill.cpp:10347-10359)
        if (varcastR < 0) time *= 1 - (float)Math.Min(varcastR, 100) / 100;
        var st = Combat.StatusOf(bl);
        if ((s.CastNoDex & 1) == 0)
            time *= 1 - Math.Sqrt((float)(st.Dex * 2 + st.Int) / data.Battle.Get("vcast_stat_scale", 530));
        time *= 1 - (float)Math.Min(reduceCastRate, 100) / 100;
        time = Math.Max((int)time, 0) + (1 - (float)Math.Min(fixcastR, 100) / 100) * Math.Max(fixedTime, 0);
        return (int)time;
    }

    /// <summary>skill_delayfix: the after-cast delay (DEX/AGI reductions off by default).</summary>
    // Ported from rathena src/map/skill.cpp:10385-10490 (commit 1c33058), GPL-3.0
    public static int DelayFix(GameData data, Unit bl, SkillData s, int lv)
    {
        var bc = data.Battle;
        if (((bl is Player ? 1 : bl is Mob ? 2 : 0) & bc.Get("no_skill_delay", 2)) != 0) return bc.Get("min_skill_delay_limit", 100);
        double time = s.GetDelay(lv);
        var st = Combat.StatusOf(bl);
        if (time < 0) time = -time + st.Amotion;
        var scale = bc.Get("castrate_dex_scale", 150);
        if (s.Id is SkillIds.MO_TRIPLEATTACK or SkillIds.MO_CHAINCOMBO or SkillIds.MO_COMBOFINISH or ChampionSkills.CH_TIGERFIST or ChampionSkills.CH_CHAINCRUSH or SuraSkills.SR_DRAGONCOMBO
            or SuraSkills.SR_FALLENEMPIRE)
        {
            // skill.cpp:10404-10417: the combo skills' delay is reduced by AGI / DEX (1000 when none is set)
            if (time == 0) time = 1000;
            time -= 4 * st.Agi + 2 * st.Dex;
        }
        else
        {
            if (bc.Get("delay_dependon_dex", 0) != 0 && (s.DelayNoDex & 1) == 0)
                time = scale - st.Dex > 0 ? time * (scale - st.Dex) / scale : 0;
            if (bc.Get("delay_dependon_agi", 0) != 0 && (s.DelayNoDex & 1) == 0)
                time = scale - st.Agi > 0 ? time * (scale - st.Agi) / scale : 0;
        }
        // the Crusader and Assassin links halve Shield Boomerang and Sonic Blow (skill.cpp:10442-10456)
        if (bl.Sc.Get(TaekwonSc.Spirit) is { } link)
        {
            if (s.Id == SkillIds.CR_SHIELDBOOMERANG && link.Val2 == SoulLinkerSkills.SL_CRUSADER) time /= 2;
            else if (s.Id == SkillIds.AS_SONICBLOW && link.Val2 == SoulLinkerSkills.SL_ASSASIN && bl.Map is { } dm
                && !(dm.World is { } dw && (WoeBattle.FlagGvg2(dw, dm.Name) || dw.MapFlags.On(dm.Name, MapFlags.Battleground))))
                time /= 2;
        }
        var delay = (s.DelayNoDex & 2) == 0 ? BardSkills.DelayRate(bl.Sc) : 0; // SC_POEMBRAGI (skill.cpp:10460-10463)
        if ((s.DelayNoDex & 2) == 0 && !bl.Sc.Empty)
        {
            if (bl.Sc.Get(SorcererSc.WindInsignia) is { Val1: 3 } && s.SkillType == 2 && s.GetElement(lv) == EleWind) delay += 50; // skill.cpp:10464-10465
            if (bl.Sc.Get(GuillotineCrossSkills.ScMagicMushroom) is { Val3: 0 } mm) delay += mm.Val2; // the caster's part (skill.cpp:10466-10467)
        }
        SkillItemBonus.Delay(bl, s.Id, s.DelayNoDex, ref time, ref delay); // bDelayrate, bSkillDelay (skill.cpp:10467-10480)
        if (delay != 0) time *= 1 - (float)Math.Min(delay, 100) / 100;
        var delayRate = bc.Get("delay_rate", 100);
        if (delayRate != 100) time = time * delayRate / 100;
        return Math.Max((int)time, 0);
    }

    /// <summary>pc_get_skillcooldown: the database cooldown (the bSkillCooldown bonus is added at the player call sites).</summary>
    public static int Cooldown(SkillData s, int lv) => s.GetCooldown(lv);

    /// <summary>skill_get_requirement for a player: HP, SP, zeny and item costs of one level.</summary>
    // Ported from rathena src/map/skill.cpp:9734-9900 (commit 1c33058), GPL-3.0
    public static (int Hp, int Sp, int Zeny, List<(int Item, int Amount)> Items, int MaxHpTrigger) Requirement(Player p, SkillData s, int lv)
    {
        if (p.SkillState.SkillItem == s.Id && !p.SkillState.SkillItemKeepRequirement)
            return (0, 0, 0, [], 0); // item skills don't have requirements (skill.cpp:9746)
        if (SwitchesOff(p, s)) return (0, 0, 0, [], 0); // disabling a skill: no SP requirements are necessary (skill.cpp:9753-9755)
        lv = Math.Clamp(lv, 1, SkillData.MaxSkillLevel);
        var q = s.Require;
        var st = p.Status;
        var hp = q.Hp[lv - 1];
        var hpRate = q.HpRate[lv - 1];
        hp += hpRate > 0 ? p.Character.Hp * hpRate / 100 : p.Character.MaxHp * -hpRate / 100;
        var sp = BardSkills.AdjustSp(p, s, q.Sp[lv - 1], baseSp: true); // Encore halves the dance (skill.cpp:9771-9772)
        var spRate = q.SpRate[lv - 1];
        sp += spRate > 0 ? p.Character.Sp * spRate / 100 : p.Character.MaxSp * -spRate / 100;
        var dsprate = st.Bonus.DspRate - BardSkills.DspRate(p.Sc); // SC_SERVICE4U (status.cpp:4662-4663)
        if (dsprate != 100) sp = sp * dsprate / 100;
        sp = SkillItemBonus.Sp(p, s.Id, sp, p.SkillState.ReproduceSkillId); // bSkillUseSP(rate), the reproduce cost (skill.cpp:9783-9800)
        sp = ShadowChaserSkills.AdjustSp(p.Sc, sp); // SC__LAZINESS (skill.cpp:9803-9804)
        sp = WarlockSkills.RecognizedSpellSp(p.Sc, sp); // SC_RECOGNIZEDSPELL (skill.cpp:9805-9806)
        sp = ArchBishopSkills.OffertoriumSp(p.Sc, sp); // SC_OFFERTORIUM (skill.cpp:9807-9808)
        sp = WarlockSkills.TelekinesisSp(p.Sc, s.GetElement(lv), sp); // SC_TELEKINESIS_INTENSE (skill.cpp:9809-9810)
        sp = ThirdJobHooks2.AdjustSp(p, s.Id, sp); // WM_GREAT_ECHO partners (skill.cpp:8885-8891)
        sp = SuraSkills.AdjustSp(p, s.Id, sp); // SR_GATEOFHELL in the Fallen Empire combo (skill.cpp:10034-10036)
        sp = SoulLinkerSkills.AdjustSp(p, s.Id, sp); // SL_KAINA on the Es bolts, SL_MONK combos at 2 SP (skill.cpp:9970-9992)
        sp = BardSkills.AdjustSp(p, s, sp, baseSp: false); // SC_ADAPTATION (skill.cpp:9812-9813)
        if (BardSkills.SpConsumRate(p.Sc) is var nblSp and > 0) sp -= sp * nblSp / 100; // RINGNBL_SPCONSUM
        sp = MinstrelSkills.GloomyDaySp(p.Sc, lv, sp); // SC_GLOOMYDAY (skill.cpp:9817-9818)
        sp = WindhawkSkills.AdjustSp(p.Sc, sp); // SC_CRESCIVEBOLT (skill.cpp:9819-9820)
        sp = Math.Clamp(sp, 0, short.MaxValue);
        var zeny = ShadowChaserSkills.AdjustZeny(p.Sc, q.Zeny[lv - 1]); // SC__UNLUCKY (skill.cpp:9832-9837)
        var items = new List<(int, int)>();
        if (q.ItemIdLevelDependent)
        {
            if (q.ItemId[lv - 1] != 0) items.Add((q.ItemId[lv - 1], q.Amount[lv - 1]));
            if (MechanicSkills.LastItemCost(s) is { } last) items.Add(last); // NC_SHAPESHIFT / NC_REPAIR (skill.cpp:9864-9867)
        }
        else if (s.Id is SkillIds.AM_POTIONPITCHER or SkillIds.CR_SLIMPITCHER or CreatorSkills.CR_CULTIVATION) // only the level's item (skill.cpp:9876-9880)
        {
            var i = lv % 11 - 1;
            if (i >= 0 && i < q.ItemId.Length && q.ItemId[i] != 0) items.Add((q.ItemId[i], q.Amount[i]));
        }
        else if (s.Id == SkillIds.AM_CALLHOMUN) // RENEWAL (skill.cpp:9882-9897)
        {
            // no homunculus: the first item (the embryo); recalling from rest: the second
            int[] which = p.Homun is { Vaporize: HomState.Rest } ? [1] : p.Homun is null ? [0] : [0, 1];
            foreach (var i in which)
                if (q.ItemId[i] != 0) items.Add((q.ItemId[i], q.Amount[i]));
        }
        else if ((s.Id is >= SkillIds.HT_SKIDTRAP and <= SkillIds.HT_TALKIEBOX && SkillTree.Check(p, RangerSkills.RA_RESEARCHTRAP) > 0)
                 || s.Id == ThirdJobGapSkills.SC_ESCAPE)
        {
            // skill.cpp:9915-9925: a Ranger's Hunter traps take a Special Alloy Trap when the first stack of Traps is short
            // (SC_ESCAPE the other way round), one of it; nothing after the first item
            var i = Array.FindIndex(q.ItemId, id => id != 0);
            if (i >= 0)
            {
                var stack = p.Inventory.FirstOrDefault(it => it.NameId == q.ItemId[i]);
                items.Add(stack is null || stack.Amount < q.Amount[i]
                    ? (s.Id == ThirdJobGapSkills.SC_ESCAPE ? 1065 /* ITEMID_TRAP */ : 7940 /* ITEMID_TRAP_ALLOY */, 1)
                    : (q.ItemId[i], q.Amount[i]));
            }
        }
        else
            for (var i = 0; i < q.ItemId.Length; i++)
                if (q.ItemId[i] != 0) items.Add((q.ItemId[i], q.Amount[i]));
        // Check requirement for gemstone (skill.cpp:9936-9949): bNoGemstone (Mistress card) or SC_INTOABYSS makes gem
        // skills free, except Hocus Pocus and Ganbantein, which use one gem less (at least 1). VIP no_gemstone 2 not ported.
        if (Status.StatusCalcPort.BonusOf(p).NoGemstone || p.Sc.Has(BardSc.IntoAbyss))
            for (var i = items.Count - 1; i >= 0; i--)
            {
                if (items[i].Item1 is not (715 or 716 or 717)) continue; // IG_GEMSTONE (db/re/item_group_db.yml GEMSTONE)
                if (s.Id is not (SkillIds.SA_ABRACADABRA or SkillIds.HW_GANBANTEIN)) items.RemoveAt(i);
                else items[i] = (items[i].Item1, Math.Max(1, items[i].Item2 - 1));
            }
        // Check requirement for Magic Gear Fuel (skill.cpp:9950-9952): bNoMadoFuel; ITEMID_MAGIC_GEAR_FUEL 6146 (itemdb.hpp:86)
        if (Status.StatusCalcPort.BonusOf(p).NoMadoFuel) items.RemoveAll(it => it.Item1 == 6146);
        // MC_MAMMONITE zeny with MC_DISCOUNT? Renewal: no reduction (skill.cpp only for pre-renewal).
        zeny = WhitesmithSkills.UnfairTrickZeny(p, s.Id, zeny); // BS_UNFAIRLYTRICK -20% (skill.cpp:9958-9968)
        ThirdJobHooks2.AdjustItems(p, s.Id, items); // SC_RESEARCHREPORT (skill.cpp:10057-10062)
        return (hp, sp, zeny, items, q.MaxHpTrigger[lv - 1]);
    }

    /// <summary>pc_check_weapontype.</summary>
    /// <summary>
    /// pc_checkallowskill: end the statuses whose skill needs a weapon type (SCF_REQUIREWEAPON), no weapon
    /// (SCF_REQUIRENOWEAPON) or a shield (SCF_REQUIRESHIELD) the player no longer has. dancing_weaponswitch_fix is
    /// the default (yes); the SC_DEFENDER non-Crusader exception waits for Crusader.
    /// </summary>
    // Ported from rathena src/map/pc.cpp:7434-7463 (commit 1c33058), GPL-3.0
    public static void CheckAllowSkill(Player p, GameData data)
    {
        if (p.Sc.Empty || p.Map is not { } map) return;
        foreach (var e in p.Sc.All.ToList())
        {
            if (data.StatusChanges.Get(e.Type) is not { } scdb || !p.Sc.Has(e.Type)) continue;
            if (scdb.Flags.Contains("RequireWeapon"))
            {
                var mask = data.Skills.Get(scdb.Skill)?.Require.Weapon ?? 0;
                if (mask != 0 && !WeaponOk(p, mask)) { StatusChange.End(map, p, e.Type); continue; }
            }
            if (scdb.Flags.Contains("RequireNoWeapon") && p.Status.Weapon != 0) { StatusChange.End(map, p, e.Type); continue; }
            if (scdb.Flags.Contains("RequireShield") && !p.Status.HasShield) StatusChange.End(map, p, e.Type);
        }
    }

    internal static bool WeaponOk(Player p, int mask)
    {
        var st = p.Status;
        if ((mask & (1 << st.Weapon)) != 0) return true;
        // Dual-wield combinations count as their parts (pc_check_weapontype checks weapontype1/2 for W_DOUBLE_*)
        return st.Weapon > 24 && ((mask & (1 << st.WeaponType1)) != 0 || (mask & (1 << st.WeaponType2)) != 0);
    }

    /// <summary>
    /// skill_check_condition_castbegin's "check state required" switch (skill.cpp:9036-9150): the fail cause to send, or
    /// null when the state is met. ST_MADO is checked earlier with the Mado Gear rules (MechanicSkills.CheckCastBegin).
    /// The older ST_SIGHT / ST_EXPLOSIONSPIRITS / ST_CLOAKING states are gone from e_require_state at this commit
    /// (those skills use Require.Status, checked right after this).
    /// </summary>
    public static SkillFail? StateFail(MapInstance map, Player p, int state)
    {
        var sc = p.Sc;
        switch (state)
        {
            case StHidden:
                return StatusChange.IsHiding(p) ? null : SkillFail.Level;
            case StRiding: // pc_isriding || pc_isridingdragon (9044-9049)
                return IsRiding(p) || RuneKnightSkills.IsRidingDragon(p) ? null : SkillFail.Level;
            case StFalcon: // pc_isfalcon (9050-9055)
                return WindhawkSkills.IsFalcon(p) ? null : SkillFail.Level;
            case StCart: // USESKILL_FAIL_CART (9056-9061)
                return Items.CartState.Of(p).On ? null : FailCart;
            case StShield:
                return p.Status.HasShield ? null : SkillFail.Level;
            case StRecoverWeightRate: // regen.state.overweight (9068-9073; pc_updateweightstatus, Status/WeightStatus.cs)
                return Status.RegenState.Of(p).Overweight ? SkillFail.Level : null;
            case StMoveEnable:
                return Combat.CanMove(p, map.Now) ? null : SkillFail.Level;
            case StWater: // Deluge, Suiton or a water cell outside Land Protector (9083-9089)
                if (sc.Has(SageSc.Deluge) || sc.Has(NinjaSc.Suiton)) return null;
                return map.Cells.HasCell(p.X, p.Y, MapCells.CellWater) && !map.Cells.HasCell(p.X, p.Y, MapCells.CellLandProtector)
                    ? null : SkillFail.Level;
            case StRidingDragon: // USESKILL_FAIL_DRAGON (9090-9095)
                return RuneKnightSkills.IsRidingDragon(p) ? null : FailDragon;
            case StWug: // pc_iswug (9096-9101)
                return RangerSkills.IsWug(p) ? null : SkillFail.Level;
            case StRidingWug: // pc_isridingwug (9102-9107)
                return RangerSkills.IsRidingWug(p) ? null : SkillFail.Level;
            case StElementalSpirit:
            case StElementalSpirit2: // sd->ed, USESKILL_FAIL_EL_SUMMON (9114-9120)
                return p.Elem is not null ? null : FailElSummon;
            case StPeco: // pc_isriding only (9121-9126)
                return IsRiding(p) ? null : SkillFail.Level;
            case StSunStance: // 9127-9150: the stance or Universe Stance
                return sc.Has(ScSunstance) || sc.Has(ScUniversestance) ? null : SkillFail.Level;
            case StMoonStance:
                return sc.Has(ScLunarstance) || sc.Has(ScUniversestance) ? null : SkillFail.Level;
            case StStarStance:
                return sc.Has(ScStarstance) || sc.Has(ScUniversestance) ? null : SkillFail.Level;
            case StUniverseStance:
                return sc.Has(ScUniversestance) ? null : SkillFail.Level;
            default:
                return null;
        }
    }

    /// <summary>pc_isridingwug: OPTION_WUGRIDER (a Ranger riding the warg).</summary>
    public static bool IsRidingWug(Player p) => (p.Character.Option & UnitOption.OptionWugRider) != 0;

    /// <summary>pc_isriding: OPTION_RIDING (Peco Peco and the other second-job mounts).</summary>
    public static bool IsRiding(Player p) => (p.Character.Option & UnitOption.OptionRiding) != 0;

    // Ported from rathena src/map/skill.cpp:14623-14640 (commit 1c33058), GPL-3.0
    /// <summary>skill_disable_check: the cast ends the caster's own running status of a skill with the Toggleable flag (coming
    /// out of Hiding, putting Defender down).</summary>
    public static bool SwitchesOff(Unit u, SkillData s)
    {
        if (u.Sc.Empty || s.Sc < 0 || !s.Inf2.Contains("Toggleable")) return false;
        return u.Sc.Has(s.Sc);
    }

    // Ported from rathena src/map/skill.cpp:8237-9222 (commit 1c33058), GPL-3.0
    public static bool CheckCastBegin(MapInstance map, Player p, SkillData s, int lv)
    {
        var data = map.Data!;
        var isItem = p.SkillState.SkillItem == s.Id;
        // GMs don't override the skillItem check, otherwise they can use items without them being consumed
        if (SkillUnconditional(map, p) && !isItem)
        {
            p.SkillState.ArrowAtk = s.Require.Ammo.Count > 0; // need to do arrow state check
            p.SkillState.SpiritBallOld = p.SkillState.SpiritBall; // need to do spiritball check (skill.cpp:8247)
            return true; // PC_PERM_SKILL_UNCONDITIONAL (admin group)
        }
        if (isItem)
        {
            // When a target was selected, consume items that were skipped in pc_use_item (skill.cpp:8283-8310)
            var st = p.SkillState;
            var i = st.ItemIndex;
            var it = p.Inventory.FirstOrDefault(x => x.Index == i);
            st.ItemIndex = -1;
            var itemId = st.ItemId;
            st.ItemId = 0;
            if (i < 0 || it is null || it.NameId != itemId || it.Amount < 1 || data.Items.Get(it.NameId) is not { IsDelayConsume: true } used)
                return false; // something went wrong, item exploit?
            if (it.ExpireTime is null && !used.NoConsume) Items.InventoryOps.Delete(p, data, i, 1); // rental items are not consumed until expiration
            if (!st.SkillItemKeepRequirement) return true;
        }
        if (p.Sc.Has(Status.Sc.Weight90)) { Fail(p, s.Id, SkillFail.WeightOver); return false; } // skill.cpp:8312-8315
        if (SwitchesOff(p, s)) return true; // Checks if disabling skill - in which case no SP requirements are necessary (skill.cpp:8320-8322)
        // on a warg only AllowOnWarg skills (skill.cpp:8326-8330); in official there is no message
        if (IsRidingWug(p) && !s.Inf2.Contains("AllowOnWarg")) return false;
        if (!ThirdJobHooks2.CheckCastBegin(map, p, s, lv)) return false; // Mado Gear rules (skill.cpp:8331-8337, 9108-9113)
        if (SkillImpls.Get(s.Id) is { } impl && !impl.CheckCastBegin(map, p, lv)) return false;
        var req = Requirement(p, s, lv);
        p.SkillState.ArrowAtk = Ammo.Requirement(map, p, s, lv).Types.Count > 0; // skill.cpp:8345
        if (StateFail(map, p, s.Require.State) is { } stateFail) { Fail(p, s.Id, stateFail); return false; }
        foreach (var sc in s.Require.Status)
            if (!p.Sc.Has(sc)) { Fail(p, s.Id); return false; }
        if (!MechanicSkills.CheckEquipment(p, s)) return false; // Equipment requirements (skill.cpp:9165-9215)
        if (req.MaxHpTrigger > 0 && p.Character.Hp * 100 / Math.Max(p.Character.MaxHp, 1) > req.MaxHpTrigger)
        {
            Fail(p, s.Id, SkillFail.HpInsufficient);
            return false;
        }
        if (s.Require.Weapon != 0 && !WeaponOk(p, s.Require.Weapon) && s.Id != RangerSkills.RA_AIMEDBOLT) // skill.cpp:9224-9248
        {
            // (uint32)log2(require.weapon): the highest weapon type of the mask picks a gun message
            var msg = (31 - System.Numerics.BitOperations.LeadingZeroCount((uint)s.Require.Weapon)) switch
            {
                17 => 2557, // W_REVOLVER: MSI_FAIL_NEED_EQUIPPED_GUN_HANDGUN
                18 => 2556, // W_RIFLE: MSI_FAIL_NEED_EQUIPPED_GUN_RIFLE
                19 => 2554, // W_GATLING: MSI_FAIL_NEED_EQUIPPED_GUN_GATLING
                20 => 2555, // W_SHOTGUN: MSI_FAIL_NEED_EQUIPPED_GUN_SHOTGUN
                21 => 2561, // W_GRENADE: MSI_FAIL_NEED_EQUIPPED_GUN_GRANADE (clif.hpp:638-653)
                _ => 0,
            };
            if (msg != 0) p.Send(new ZcMsg { MsgId = (ushort)msg });
            else Fail(p, s.Id, SkillFail.ThisWeapon);
            return false;
        }
        if (req.Sp > 0 && p.Character.Sp < req.Sp) { Fail(p, s.Id, SkillFail.SpInsufficient); return false; }
        if (!Status.ApPort.CheckCastBegin(p, s, lv)) return false; // AP (skill.cpp:9258-9261)
        if (req.Zeny > 0 && p.Character.Zeny < req.Zeny) { Fail(p, s.Id, SkillFail.Money); return false; }
        if (!MonkSkills.CheckCastBegin(p, s, lv)) return false; // spirit spheres and combos (skill.cpp:8406-8476, 9268-9310)
        if (p.Map is { } ensembleMap && !BardSkills.CheckEnsemble(ensembleMap, p, s)) return false; // skill.cpp:8354-8359
        return true;
    }

    // Ported from rathena src/map/skill.cpp:9325-9590 (commit 1c33058), GPL-3.0
    public static bool CheckCastEnd(MapInstance map, Player p, SkillData s, int lv)
    {
        var isItem = p.SkillState.SkillItem == s.Id;
        if (SkillUnconditional(map, p) && !isItem)
        {
            p.SkillState.ArrowAtk = s.Require.Ammo.Count > 0;
            return true;
        }
        if (isItem && !p.SkillState.SkillItemKeepRequirement) return true; // casting finished (item skill)
        if (p.Sc.Has(Status.Sc.Weight90)) { Fail(p, s.Id, SkillFail.WeightOver); return false; } // skill.cpp:9374-9377
        if (SkillImpls.Get(s.Id) is { } impl && !impl.CheckCastEnd(map, p, lv)) return false; // the per-skill switch (skill.cpp:9379-9490)
        if (!Ammo.CheckSkill(map, p, s, lv)) return false; // skill.cpp:9506-9546
        var req = Requirement(p, s, lv);
        if (req.Hp > 0 && p.Character.Hp <= req.Hp) { Fail(p, s.Id, SkillFail.HpInsufficient); return false; }
        if (req.Sp > 0 && p.Character.Sp < req.Sp) { Fail(p, s.Id, SkillFail.SpInsufficient); return false; }
        foreach (var (item, amount) in req.Items)
        {
            if (p.Inventory.Where(i => i.NameId == item).Sum(i => i.Amount) >= Math.Max(amount, 1)) continue; // an amount of 0 still needs one (skill.cpp:9553)
            // skill.cpp:9553-9566: Holy Water 523, Red Gemstone 716, Blue Gemstone 717, Paint Brush 6122 and Ancilla 12333
            // have their own causes; any other item is USESKILL_FAIL_NEED_ITEM with the amount and the item
            var cause = item switch
            {
                523 => SkillFail.HolyWater, 716 => SkillFail.RedJamstone, 717 => SkillFail.BlueJamstone,
                6122 => SkillFail.PaintBrush, 12333 => SkillFail.Ancilla, _ => SkillFail.NeedItem,
            };
            if (cause == SkillFail.NeedItem) Fail(p, s.Id, cause, amount, item);
            else Fail(p, s.Id, cause);
            return false;
        }
        return true;
    }

    /// <summary>
    /// pc_has_permission(sd, PC_PERM_SKILL_UNCONDITIONAL): the player's group in conf/groups.yml has skill_unconditional.
    /// rathena's Admin group 99 does not (groups.yml "skill_unconditional: false"), so a level 99 GM pays SP, items and
    /// the map rules like everyone else; checking "group 99" here left the sweep's GM accounts paying nothing
    /// (AG_ENERGY_CONVERSION then found the SP still full). Without a loaded groups.yml (unit tests with an empty
    /// GameData) a group 99 GM keeps the old behaviour.
    /// </summary>
    // Ported from rathena src/map/pc.hpp pc_has_permission, src/map/pc_groups.cpp:361-370, conf/groups.yml:227-244
    // (commit 1c33058), GPL-3.0
    public static bool SkillUnconditional(MapInstance? map, Player p) =>
        map?.Data is { Groups.Loaded: true } d ? p.HasPermission(d.Groups, PcPermission.SkillUnconditional)
            : p.GroupId >= 99;

    /// <summary>skill_consume_requirement: type 1 = HP/SP/zeny, type 2 = items, 3 = both. autocast is sd->state.autocast
    /// (item autospells): no SP except for AL_HOLYLIGHT (skill.cpp:9614-9620).</summary>
    // Ported from rathena src/map/skill.cpp:9593-9730 (commit 1c33058), GPL-3.0
    public static void Consume(MapInstance map, Player p, SkillData s, int lv, int type, bool autocast = false)
    {
        if (SkillUnconditional(map, p)) return; // skill_get_requirement returns nothing (skill.cpp:9334)
        var req = Requirement(p, s, lv);
        var c = p.Character;
        if ((type & 1) != 0)
        {
            if (s.Id == SkillIds.MC_IDENTIFY) req.Sp = 0; // consumed in type 2 (skill.cpp:9604)
            if (s.Id == ClownSkills.CG_TAROTCARD) req.Sp = 0; // taken by the skill on success (skill.cpp:9603)
            if (BardSkills.FreeSp(p, s.Id)) req.Sp = 0; // BD_ADAPTATION / BD_ENCORE (skill.cpp:9605-9623)
            req.Sp = ClassicGapSkills.ConsumeSp(p, s.Id, req.Sp); // SM_AUTOBERSERK free, AL_HOLYLIGHT x5 (skill.cpp:9600-9612)
            if (autocast && s.Id != ClassicGapSkills.AL_HOLYLIGHT) req.Sp = 0; // the default case (skill.cpp:9618-9620)
            if (req.Hp > 0 || req.Sp > 0) StatusChange.Charge(map, p, req.Hp, req.Sp);
            Status.ApPort.Consume(p, s, lv); // skill_consume_hpspap's AP (skill.cpp:3543)
            MonkSkills.Consume(map, p, s, lv); // spirit spheres (skill.cpp:9629-9665)
            if (req.Zeny > 0 && !NinjaGunHooks.KeepsZeny(s.Id)) Experience.PayZeny(p, Math.Min(req.Zeny, c.Zeny));
        }
        if ((type & 2) != 0 && s.Id == SkillIds.MC_IDENTIFY && (req.Hp > 0 || req.Sp > 0))
            StatusChange.Charge(map, p, req.Hp, req.Sp); // skill.cpp:9679
        if ((type & 2) != 0)
            foreach (var (item, amount) in req.Items)
            {
                if (KeepsItem(map, p, s.Id, item)) continue;
                var left = amount;
                foreach (var it in p.Inventory.Where(i => i.NameId == item).OrderBy(i => i.Index).ToList())
                {
                    var n = Math.Min(left, it.Amount);
                    Items.InventoryOps.Delete(p, map.Data!, it.Index, n, reason: 1); // pc_delitem(sd, n, amount, 0, 1, ...): DELITEM_SKILLUSE (skill.cpp:9722)
                    left -= n;
                    if (left == 0) break;
                }
            }
    }

    /// <summary>skill_consume_requirement (skill.cpp:9695-9718): the Wizard link checks gemstones but keeps them (not for
    /// Ganbantein); the Sorcerer spirits' options keep the elemental converter half of the time.</summary>
    private static bool KeepsItem(MapInstance map, Player p, int skillId, int itemId)
    {
        if (p.Sc.Empty) return false;
        if (itemId is 715 or 716 or 717 && skillId != SkillIds.HW_GANBANTEIN && SoulLinkerSkills.HasSpirit(p, SoulLinkerSkills.SL_WIZARD))
            return true; // IG_GEMSTONE
        var option = skillId switch
        {
            SkillIds.SA_SEISMICWEAPON => ElementalSc.UpheavalOption,
            SkillIds.SA_FLAMELAUNCHER or SkillIds.SA_VOLCANO => ElementalSc.TropicOption,
            SkillIds.SA_FROSTWEAPON or SkillIds.SA_DELUGE => ElementalSc.ChillyAirOption,
            SkillIds.SA_LIGHTNINGLOADER or SkillIds.SA_VIOLENTGALE => ElementalSc.WildStormOption,
            _ => 0,
        };
        return option != 0 && p.Sc.Has(option) && map.Random.Next(100) < 50;
    }

    // ---- the cast flow ----

    /// <summary>
    /// CZ_USE_SKILL2 (clif_parse_skill_toid): checks that do not need the target, then unit_skilluse_id2.
    /// </summary>
    // Ported from rathena src/map/clif.cpp:12880-12990 (commit 1c33058), GPL-3.0
    public static bool RequestId(MapInstance map, Player p, int skillId, int lv, int targetId)
    {
        if (HomunSkillTree.IsHomunSkill(skillId)) return HomunSkills.RequestId(map, p, skillId, lv, targetId); // clif.cpp:12887-12890
        if (MercenarySkills.IsMercSkill(skillId)) return MercenarySkills.RequestId(map, p, skillId, lv, targetId); // clif.cpp:12892-12895
        var data = map.Data;
        // clif.cpp:12897-12900: the char ain't idle, whether the skill fails or not; a ground or passive skill returned before
        if (data?.Skills.Get(skillId) is { Inf: not 0 } si && (si.Inf & 0x02) == 0)
        {
            PlayerIdle.Touch(p, PlayerIdle.UseSkillToId, data.Battle);
            if (!CanActToId(map, p, data, skillId, si.Inf)) return false;
        }
        if (data?.Skills.Get(skillId) is not { } s || p.IsDead || !p.OnMap) return false;
        if (Units.Sitting.IsSitting(p)) return false; // clif.cpp:12926-12927
        var tick = map.Now;
        if ((s.Inf & 0x04) != 0) targetId = p.Id; // INF_SELF_SKILL
        targetId = Units.Disguise.RequestTarget(p, targetId); // clif.cpp:12930-12931: for disguises [Valaris]
        var st = p.SkillState;
        // clif.cpp:12932-12940: while casting only SA_CASTCANCEL and SO_SPELLFIST go on, and they skip the canact_tick check
        if (p.Cast.Casting)
        {
            if (skillId != SkillIds.SA_CASTCANCEL && !ThirdJobHooks2.UsableWhileCasting(skillId)) return false;
        }
        else if (tick < p.CanActTick && st.SkillItem != skillId) { Fail(p, skillId, SkillFail.SkillInterval); return false; }
        if (!MenuAllows(st)) return false; // clif.cpp:12951-12957
        if (st.SkillItem == skillId)
        {
            if ((s.Inf & 0x04) == 0) Battle.WarpInvincibility.Del(p); // Target skills thru items cancel invincibility (clif.cpp:12963-12964)
            return UseId(map, p, targetId, skillId, st.SkillItemLv); // the item's level
        }
        st.ClearSkillItem();
        var learned = SkillTree.Check(p, skillId);
        Battle.WarpInvincibility.Del(p); // pc_delinvincibletimer (clif.cpp:12981)
        if (learned <= 0) return false;
        lv = Math.Min(lv, learned);
        return UseId(map, p, targetId, skillId, lv);
    }

    /// <summary>
    /// clif_parse_skill_toid after the idle time (clif.cpp:12906-12919): in an NPC dialog only a self skill with items
    /// allowed (npc_item_flag) and no progress bar goes on, the others get MSI_BUSY (RENEWAL); then pc_cant_act2 or a chat
    /// room drops the request, except RK_REFRESH, SR_GENTLETOUCH_CURE / SU_GROOMING under stone, freeze or stun, and a
    /// self skill with the storage open (issue 8027).
    /// </summary>
    // Ported from rathena src/map/clif.cpp:12906-12919 (commit 1c33058), GPL-3.0
    private static bool CanActToId(MapInstance map, Player p, GameData data, int skillId, int inf)
    {
        var self = (inf & 0x04) != 0; // INF_SELF_SKILL
        if (map.World?.NpcScripts?.IsBusy(p.CharId) == true // sd->npc_id
            && (ScriptUnits.HasProgress(p) || !ScriptUnits.ItemUseAllowed(p, data) || !self))
        {
            p.Send(new ZcMsg { MsgId = NpcClick.MsiBusy });
            return false;
        }
        if (!NpcClick.CantAct2(p) && Social.SocialState.Of(p).ChatId == 0) return true;
        if (skillId == RuneKnightSkills.RK_REFRESH) return true;
        if (skillId is SuraSkills.SR_GENTLETOUCH_CURE or SummonerSkills.SU_GROOMING && p.Sc.Opt1 is Opt1Stone or Opt1Freeze or Opt1Stun) return true;
        return Items.StorageState.Of(p).Open && self;
    }

    /// <summary>OPT1_STONE, OPT1_FREEZE, OPT1_STUN (status.hpp e_sc_opt1).</summary>
    private const int Opt1Stone = 1, Opt1Freeze = 2, Opt1Stun = 3;

    /// <summary>CZ_USE_SKILL_TOGROUND2 (clif_parse_UseSkillToPosSub).</summary>
    // Ported from rathena src/map/clif.cpp:13002-13098 (commit 1c33058), GPL-3.0
    public static bool RequestPos(MapInstance map, Player p, int skillId, int lv, int x, int y)
    {
        if (HomunSkillTree.IsHomunSkill(skillId)) return HomunSkills.RequestPos(map, p, skillId, lv, x, y); // clif.cpp:13013-13016
        if (MercenarySkills.IsMercSkill(skillId)) return MercenarySkills.RequestPos(map, p, skillId, lv, x, y); // clif.cpp:13018-13021
        var data = map.Data;
        // clif.cpp:13030-13032: the char ain't idle, whether the skill fails or not; a target skill returned before
        if (data?.Skills.Get(skillId) is { } sp && (sp.Inf & 0x02) != 0) PlayerIdle.Touch(p, PlayerIdle.UseSkillToPos, data.Battle);
        if (data?.Skills.Get(skillId) is not { } s || p.IsDead || !p.OnMap) return false;
        if (Units.Sitting.IsSitting(p)) return false; // clif_parse_UseSkillToPos (clif.cpp:13109-13110)
        if ((s.Inf & 0x02) == 0) return false; // not a ground skill
        var tick = map.Now;
        if (p.Cast.Casting) return false;
        var st = p.SkillState;
        if (tick < p.CanActTick && st.SkillItem != skillId) { Fail(p, skillId, SkillFail.SkillInterval); return false; }
        if (!MenuAllows(st)) return false; // clif.cpp:13067-13073
        Battle.WarpInvincibility.Del(p); // pc_delinvincibletimer (clif.cpp:13076)
        if (st.SkillItem == skillId) return UsePos(map, p, x, y, skillId, st.SkillItemLv);
        st.ClearSkillItem();
        var learned = SkillTree.Check(p, skillId);
        if (learned <= 0) return false;
        lv = Math.Min(lv, learned);
        return UsePos(map, p, x, y, skillId, lv);
    }

    /// <summary>
    /// The open-menu check in clif_parse_UseSkillToId / ToPos: a pet-capture or SG_FEEL menu is cancelled
    /// (clif_menuskill_clear) and the skill goes on; SA_AUTOSPELL's menu lets skills through; any other menu drops the request.
    /// </summary>
    // Ported from rathena src/map/clif.cpp:12951-12957, 13067-13073 (commit 1c33058), GPL-3.0
    internal static bool MenuAllows(PlayerSkills st)
    {
        if (st.MenuSkillId == 0) return true;
        if (st.MenuSkillId is SkillIds.SA_TAMINGMONSTER or TaekwonSkills.SG_FEEL)
        {
            st.MenuSkillId = st.MenuSkillVal = 0; // clif_menuskill_clear
            return true;
        }
        return st.MenuSkillId == SkillIds.SA_AUTOSPELL;
    }

    private static bool CoolingDown(Player p, int skillId, long tick) =>
        p.SkillState.Cooldowns.TryGetValue(skillId, out var until) && until > tick;

    /// <summary>status_check_skilluse for the caster side: dead, NoCast states, Hiding casting only what needs it.</summary>
    private static bool CanUse(Unit src, Unit? target, SkillData s, int flag = 0)
    {
        if (src.IsDead) return false;
        // You can't use skills while in the new mounts (status.cpp:2093-2095): the client does not let you, cheat-safe
        if (src.Sc.Has(Sc.AllRiding)) return false;
        // "Do not block item-casted skills" (status.cpp:2169-2172): a Fly Wing works while silenced
        var ofItem = src is Player user && user.SkillState.SkillItem == s.Id;
        // RK_REFRESH and SR_GENTLETOUCH_CURE can be used under any cast block (status.cpp:2107, 2174; clif.cpp:12917)
        if (!ofItem && src.Sc.CantCast > 0 && s.Id is not (RuneKnightSkills.RK_REFRESH or SuraSkills.SR_GENTLETOUCH_CURE)) return false;
        // status.cpp:2204-2208: a hidden player uses only AllowWhenHidden skills (TF_HIDING, AS_GRIMTOOTH, RG_RAID,
        // NJ_SHADOWJUMP, NJ_KIRIKAGE, KO_YAMIKUMO); monsters are not checked here
        if (src is Player && (StatusChange.Option(src) & OptionHide) != 0 && !s.Inf2.Contains("AllowWhenHidden")) return false;
        if (src.Sc.Has(Sc.TrickDead) && s.Id != SkillIds.NV_TRICKDEAD) return false;
        if (src.Sc.Has(Sc.AutoCounter)) return false; // status.cpp:2116 (SC_AUTOCOUNTER && !flag && skill_id)
        if (!MonkSkills.BladeStopAllows(src, s.Id)) return false; // status.cpp:2122-2140
        if (!ofItem && !BardSkills.Allows(src, s.Id)) return false; // SC_ENSEMBLEFATIGUE / SC_ROKISWEIL (status.cpp:2187, 2196)
        if (!StalkerSkills.Allows(src, s.Id)) return false; // OPTION_CHASEWALK (status.cpp:2210-2211)
        if (!ofItem && ThirdJobExtras.Blocks(src, s)) return false; // SC_STASIS (status.cpp:2181)
        if (!ofItem && NinjaGunHooks.BlocksSkill(src, s)) return false; // SC_KAGEHUMI (status.cpp:2185)
        if (ClownSkills.Blocks(src, s)) return false; // SC_MARIONETTE(2), SC_HERMODE (status.cpp:2178-2179, 2198)
        if (PaladinSkills.BlocksSkill(src, s.Id)) return false; // a casting SC_GOSPEL (status.cpp:2117)
        if (!ofItem && Manner.Blocks(src, Manner.NoSkill)) return false; // SC_NOCHAT with MANNER_NOSKILL (status.cpp:2199)
        if (target is not null && target != src)
        {
            if (target.IsDead && !s.Inf2.Contains("TargetDead") && s.Id is not (SkillIds.ALL_RESURRECTION or WeddingRingSkills.WE_ONEFOREVER or MinstrelSkills.WM_DEADHILLHERE)) return false;
            // hiding, cloaking, Chase Walk, Camouflage, Stealth Field, Su Hide, Cloaking Exceed, New Moon, Feint Bomb
            // (status.cpp:2229-2276); flag 1 at cast end: only hiding
            if (Combat.HiddenFrom(src, target, s, flag)) return false;
            if (ElementalVeilHide.Hides(src, target, skillTargeted: true)) return false; // SC_ELEMENTAL_VEIL (status.cpp:2271)
            if (target.Sc.Has(Sc.TrickDead)) return false;
            if (s.Id == SkillIds.PR_LEXAETERNA && (target.Sc.Has(Sc.Freeze) || target.Sc.Has(Sc.Stone))) return false; // status.cpp:2224
            if (target.Sc.Has(ShadowChaserSc.Manhole) && !s.Inf2.Contains("TargetManHole")) return false; // status.cpp:2226-2227
        }
        return true;
    }

    /// <summary>battle_check_target(src, target, BCT_ENEMY / BCT_NOENEMY) without parties, guilds or PvP.</summary>
    public static bool CheckTarget(Unit src, Unit target, string flag) => flag switch
    {
        "Enemy" => Combat.IsEnemy(src, target),
        "NoEnemy" or "Friend" => !Combat.IsEnemy(src, target),
        "Self" => src == target,
        "All" => true,
        "Party" or "Guild" or "SameGuild" or "NoGuild" or "NoParty" => src == target || (src is Player && target is Player),
        _ => false,
    };

    /// <summary>unit_skilluse_id2 for a player or monster.</summary>
    // Ported from rathena src/map/unit.cpp:2077-2580 (commit 1c33058), GPL-3.0
    public const int AllBuyingStore = 2535; // ALL_BUYING_STORE

    /// <summary>
    /// skill_isNotOk, the parts ported: the admin bypass, Teleport lv3 from an item, item skills skipping the map rules,
    /// skill_nocast_db, the rental mount (SC_ALL_RIDING, no message), the MC_VENDING / ALL_BUYING_STORE map flags (msg 276 +
    /// USESKILL_FAIL_LEVEL) and npc_isnear (USESKILL_FAIL_THERE_ARE_NPC_AROUND). True = the skill cannot be used here.
    /// </summary>
    // Ported from rathena src/map/skill.cpp:819-850, 901-937 (commit 1c33058), GPL-3.0
    public static bool IsNotOk(MapInstance map, Player sd, int skillId)
    {
        if (SkillUnconditional(map, sd)) return false; // PC_PERM_SKILL_UNCONDITIONAL
        var st = sd.SkillState;
        if (skillId == SkillIds.AL_TELEPORT && st.SkillItem == skillId && st.SkillItemLv > 2) return false; // Teleport lv 3 bypasses this check
        // item-cast skills bypass all mapflag restrictions
        if (st.SkillItem == skillId && !st.SkillItemKeepRequirement) return false;
        var world = map.World;
        // skill.cpp:853-863: skill_nocast_db restrictions
        if (world is not null && map.Data?.Skills.Get(skillId) is { NoCast: var nocast and not 0 } && NoCastHere(world, map.Name, nocast))
        {
            sd.Send(new ZcMsgColor { MsgId = MsiImpossibleSkillArea, Color = ColorCyanBgr }); // This skill cannot be used within this area.
            return true;
        }
        // You can't use skills while in the new mounts (skill.cpp:865-866): the client does not let you, this is cheat-safe
        if (sd.Sc.Has(Status.Sc.AllRiding)) return true;
        if (world is null) return false;
        var flag = skillId switch
        {
            SkillIds.MC_VENDING => MapFlags.NoVending,
            AllBuyingStore => MapFlags.NoBuyingStore,
            _ => -1,
        };
        if (flag >= 0 && Items.Market.MapFlag(world, sd, flag))
        {
            Items.Cart.Display(sd, Items.Market.NoShopHere); // msg 276: You can't open a shop on this map
            Fail(sd, skillId);
            return true;
        }
        if (flag >= 0 && NpcIsNear(map, sd))
        {
            Fail(sd, skillId, SkillFail.ThereAreNpcAround);
            return true;
        }
        if (skillId == SkillIds.WZ_ICEWALL && world.MapFlags.On(map.Name, MapFlags.NoIceWall)) // noicewall flag (skill.cpp:943-948)
        {
            Fail(sd, skillId);
            return true;
        }
        return false;
    }

    private const int MsiImpossibleSkillArea = 1334; // clif.hpp:564
    private const uint ColorCyanBgr = 0xFFFF00; // color_table[COLOR_CYAN] as clif_msg_color sends it

    /// <summary>The skill_nocast checks of skill_isNotOk (skill.cpp:853-860); the zone is mapdata->zone (map.cpp:4884-4890).</summary>
    public static bool NoCastHere(GameWorld world, string map, int nocast)
    {
        var f = world.MapFlags;
        var restricted = f.Get(map, MapFlags.Restricted);
        var zone = restricted > 0 && restricted < 27 ? (1 << (restricted + 1)) << 3 : 0;
        return ((nocast & 1) != 0 && !WoeBattle.FlagVs2(world, map))
            || ((nocast & 2) != 0 && f.On(map, MapFlags.Pvp))
            || ((nocast & 4) != 0 && WoeBattle.FlagGvg2NoTe(world, map))
            || ((nocast & 8) != 0 && f.On(map, MapFlags.Battleground))
            || ((nocast & 16) != 0 && WoeBattle.FlagGvg2Te(world, map))
            || (zone != 0 && (nocast & zone) != 0 && restricted != 0);
    }

    /// <summary>
    /// npc_isnear (skill_id 0): a visible NPC within min_npc_vendchat_distance cells (map_foreachinallrange, a square).
    /// Dynamic NPCs (dynamicnpc.owner_char_id) do not count (npc.cpp:917-919).
    /// </summary>
    // Ported from rathena src/map/npc.cpp:911-949 (commit 1c33058), GPL-3.0
    public static bool NpcIsNear(MapInstance map, Unit bl)
    {
        var range = map.Data?.Battle.Get("min_npc_vendchat_distance", 3) ?? 3;
        if (range <= 0) return false;
        foreach (var u in map.ForRange(bl.X, bl.Y, range, mobs: false)) // the square only (perf48)
            if (u is Npc nd && (nd.Option & UnitOption.OptionHide) == 0 && nd.OwnerCharId == 0
                && Math.Abs(nd.X - bl.X) <= range && Math.Abs(nd.Y - bl.Y) <= range)
                return true;
        return false;
    }

    /// <summary>unit_stop_stepaction (unit.cpp:2848-2866): forget a remembered request.</summary>
    public static void StopStepAction(Unit u)
    {
        u.StepAction = u.StepActionTried = false;
        u.TargetTo = 0;
        u.StepSkillId = u.StepSkillLv = 0;
        u.StepTimer?.Cancel();
        u.StepTimer = null;
    }

    public static bool UseId(MapInstance map, Unit src, int targetId, int skillId, int lv, int casttime = -1, bool castcancel = true)
    {
        var data = map.Data!;
        if (src.IsDead || data.Skills.Get(skillId) is not { } s) return false;
        var tick = map.Now;
        var sd = src as Player;
        if (sd is not null && CoolingDown(sd, skillId, tick)) { Fail(sd, skillId, SkillFail.SkillInterval); return false; }
        if (sd is not null && IsNotOk(map, sd, skillId)) return false;
        var combo = false;
        if (Combo.Target(map, src, targetId, s, lv) is { } comboTarget) { targetId = comboTarget; combo = true; } // unit.cpp:2111-2129
        if (sd is not null && WeddingRingSkills.Target(map, sd, skillId) is { } partnerTarget) // unit.cpp:2158-2168
        {
            if (partnerTarget == 0) return false;
            if (partnerTarget < 0) { Fail(sd, skillId); return false; }
            targetId = partnerTarget;
        }
        var target = targetId == src.Id ? src : map.Find(targetId);
        // INF_TRAP_SKILL (HT_REMOVETRAP, HT_SPRINGTRAP): the target is a skill unit (BL_SKILL)
        if (target is null && (s.Inf & 0x20) != 0 && sd is not null && SkillUnits.FindCell(map, targetId) is { } trapCell)
            return UseOnTrap(map, sd, trapCell, s, lv, tick);
        target ??= SkillUnitBlocks.Find(map, targetId); // map_id2bl: an Ice Wall or trap (BL_SKILL) as the target
        if (target is null || target.Map != src.Map) return false;
        if (src.Cast.Casting && skillId != SkillIds.SA_CASTCANCEL && !ThirdJobHooks2.UsableWhileCasting(skillId)) return false; // unit.cpp:2211
        if (s.Inf2.Contains("NoTargetSelf") && src.Id == targetId) return false;
        if (!CanUse(src, target, s)) return false;
        if (sd is not null && !CheckCastBegin(map, sd, s, lv)) return false;
        if (SkillImpls.Get(skillId) is { } useImpl && !useImpl.CheckUseTarget(map, src, target, lv)) return false; // unit.cpp:2270-2320, 2437-2446
        if (MobSkills.SummonBlocked(src, skillId)) return false; // unit.cpp:2328-2336 (Units/MobSkills.cs)

        var range = SkillTree.Range2(src, s, lv, data);
        // unit.cpp:2341-2351: a new request drops the remembered one; a player still walking toward the target
        // remembers this one and casts it from MapInstance's step once in range (unit_step_timer)
        StopStepAction(src);
        if (sd is not null && src.IsWalking && !Combat.BattleCheckRange(src, target, range - 1))
        {
            (src.StepAction, src.TargetTo, src.StepSkillId, src.StepSkillLv) = (true, target.Id, skillId, lv);
            return false;
        }
        // a combo skill during an attack has the attack's range (unit.cpp:2353-2364)
        if (src != target && (!combo || !src.IsAttacking))
        {
            if (s.Require.State == StMoveEnable)
            {
                if (!map.CanReachBl(src, target, range + 1, true, out _, out _)) return false;
            }
            else if (src is Mercenary rtm && skillId == MercenarySkills.MA_REMOVETRAP) // unit.cpp:2359-2361: from the master's position
            {
                if (!Combat.BattleCheckRange(rtm.Owner, target, range + 1)) return false;
            }
            else if (!Combat.BattleCheckRange(src, target, range)) return false;
        }
        if (!combo) Combat.StopAttack(map, src); // stop attack on non-combo skills
        // unit.cpp:2375-2379: Resurrection on a living target that is not undead is dropped without a packet
        if (skillId == SkillIds.ALL_RESURRECTION && !target.IsDead
            && !StatusChange.IsUndead(Combat.StatusOf(target).Race, Combat.StatusOf(target).DefEle, data.Battle)) return false;
        if (casttime < 0) casttime = CastFix(data, s, lv);
        var impl = SkillImpls.Get(skillId);
        impl?.BeforeCast(map, src, target, lv, ref casttime);
        casttime = VfCastFix(data, src, s, lv, casttime);
        if (skillId == SkillIds.SA_CASTCANCEL) SageSkills.RecordCastCancel(map, src); // unit.cpp:2231-2237, the old cast ends
        else if (ThirdJobHooks2.UsableWhileCasting(skillId) && src.Cast.Timer is { } held)
        {
            // SO_SPELLFIST: the bolt's timer stays until the skill's castend cancels it (unit.cpp:2565-2568 calls
            // skill_castend_id with the old skilltimer; spellfist.cpp unit_skillcastcancel(src, 1) after clif_skill_nodamage)
            src.Cast.HeldTimer = held;
            src.Cast.Timer = null;
        }
        ThirdJobHooks2.OnSkillUse(src, skillId, lv); // unit.cpp:2259-2265: the bolts set skill_id_old
        // unit.cpp:2474-2478: a running unit keeps running until the skill's castend
        if (RangerSkills.RunningLevel(src) == 0) Combat.StopWalking(map, src, StopFlag.FixPos);

        Casting(map, src, target, 0, 0, skillId, lv, s.GetElement(lv), casttime);
        if (sd is not null && target is Mob ctm) MobSkills.CastTargeted(map, ctm, src, tick); // unit.cpp:2488-2516
        var ud = src.Cast;
        ud.CastCancel = casttime > 0 && castcancel && s.CastCancel;
        if (sd is not null && skillId == ClownSkills.CG_ARROWVULCAN) MinstrelSkills.SetCanEquipTick(sd, tick + casttime); // unit.cpp:2522-2527
        ud.TargetId = target.Id;
        ud.X = ud.Y = 0;
        ud.SkillId = skillId;
        ud.SkillLv = lv;
        if (sd?.SkillState.SkillItem != skillId) Combat.SetAttackDelay(map, src, tick, Combat.DelayEvent.CastBegin); // DELAY_EVENT_CASTBEGIN_ID (none for item skills)
        SetCastDelay(map, src, tick, s.GetCast(lv) != 0 ? casttime : 0);
        ShowOnCast(map, src, skillId);
        if (casttime > 0)
        {
            ud.CastEnd = tick + casttime;
            ud.Timer = map.Actor.AddTimer(tick + casttime, t => CastEndId(map, src, t));
            SageSkills.FreeCastRecalc(map, sd); // unit.cpp:2565-2566
        }
        else CastEndId(map, src, tick);
        PreventLogout.Touch(src, PreventLogout.Trigger.Skill, data.Battle, map.Now); // unit.cpp:2570-2571
        return true;
    }

    /// <summary>
    /// Beginning a skill ends Cloaking and Cloaking Exceed (unless val4&amp;4, a monster's) and New Moon. The skills that keep
    /// them only do so in unit_skilluse_id2; skillId 0 = a ground skill (unit_skilluse_pos2, no exceptions).
    /// </summary>
    // Ported from rathena src/map/unit.cpp:2542-2559, 2729-2747 (commit 1c33058), GPL-3.0
    private static void ShowOnCast(MapInstance map, Unit src, int skillId)
    {
        var sc = src.Sc;
        if (sc.Empty) return;
        if (sc.Get(Sc.Cloaking) is { } cloak && (cloak.Val4 & 4) == 0 && skillId is not (SkillIds.AS_CLOAKING or ShadowCrossSkills.SHC_SHADOW_STAB))
            StatusChange.End(map, src, Sc.Cloaking);
        else if (sc.Get(GuillotineCrossSc.CloakingExceed) is { } exceed && (exceed.Val4 & 4) == 0
                 && skillId is not (GuillotineCrossSkills.GC_CLOAKINGEXCEED or ShadowCrossSkills.SHC_SHADOW_STAB or ShadowCrossSkills.SHC_SAVAGE_IMPACT))
            StatusChange.End(map, src, GuillotineCrossSc.CloakingExceed);
        else if (sc.Has(StarEmperorSc.NewMoon) && skillId != StarEmperorSkills.SJ_NEWMOONKICK) StatusChange.End(map, src, StarEmperorSc.NewMoon);
    }

    /// <summary>unit_skilluse_pos2.</summary>
    // Ported from rathena src/map/unit.cpp:2605-2770 (commit 1c33058), GPL-3.0
    public static bool UsePos(MapInstance map, Unit src, int x, int y, int skillId, int lv, int casttime = -1, bool castcancel = true)
    {
        var data = map.Data!;
        if (src.IsDead || data.Skills.Get(skillId) is not { } s) return false;
        var tick = map.Now;
        var sd = src as Player;
        if (sd is not null && CoolingDown(sd, skillId, tick)) { Fail(sd, skillId, SkillFail.SkillInterval); return false; }
        if (sd is not null && IsNotOk(map, sd, skillId)) return false;
        if (src.Cast.Casting) return false;
        if (!CanUse(src, null, s)) return false;
        if (!map.Cells.Walkable(x, y)) { if (sd is not null) Fail(sd, skillId, SkillFail.Pos); return false; }
        if (sd is not null && !CheckCastBegin(map, sd, s, lv)) return false;
        // Fire Wall alone checks its ActiveInstance at the request (unit.cpp:2645-2646)
        if (sd is not null && skillId == SkillIds.MG_FIREWALL && !SkillUnits.PosMaxCountCheck(map, src, x, y, skillId, lv, (int)BlType.Pc, true)) return false;
        var range = SkillTree.Range2(src, s, lv, data);
        // unit.cpp:2677-2690: the same for a ground skill; target_to keeps the cell as x + y * xs
        StopStepAction(src);
        if (sd is not null && src.IsWalking && !Combat.BattleCheckRange(src, x, y, range - 1))
        {
            (src.StepAction, src.TargetTo, src.StepSkillId, src.StepSkillLv) = (true, x + y * map.Cells.Width, skillId, lv);
            return false;
        }
        // unit.cpp:2691-2697: a walk path when ud->skill_id (still the previous skill here, set at unit.cpp:2718) is
        // ST_MOVE_ENABLE, else battle_check_range (circular for players)
        if (src.Cast.SkillId != 0 && data.Skills.Get(src.Cast.SkillId)?.Require.State == StMoveEnable)
        {
            if (!map.CanReachCell(src, x, y, range + 1, true, out _, out _)) return false;
        }
        else if (!Combat.BattleCheckRange(src, x, y, range)) return false;
        Combat.StopAttack(map, src);
        if (casttime < 0) casttime = CastFix(data, s, lv);
        casttime = VfCastFix(data, src, s, lv, casttime);
        Combat.StopWalking(map, src, StopFlag.FixPos);
        var ud = src.Cast;
        ud.CastCancel = casttime > 0 && castcancel && s.CastCancel;
        ud.SkillId = skillId;
        ud.SkillLv = lv;
        ud.X = x;
        ud.Y = y;
        ud.TargetId = 0;
        if (sd?.SkillState.SkillItem != skillId) Combat.SetAttackDelay(map, src, tick, Combat.DelayEvent.CastBegin); // DELAY_EVENT_CASTBEGIN_POS
        SetCastDelay(map, src, tick, s.GetCast(lv) != 0 ? casttime : 0);
        ShowOnCast(map, src, 0);
        Casting(map, src, null, x, y, skillId, lv, s.GetElement(lv), casttime);
        if (casttime > 0)
        {
            ud.CastEnd = tick + casttime;
            ud.Timer = map.Actor.AddTimer(tick + casttime, t => CastEndPos(map, src, t));
            SageSkills.FreeCastRecalc(map, sd); // unit.cpp:2763-2764
        }
        else CastEndPos(map, src, tick);
        PreventLogout.Touch(src, PreventLogout.Trigger.Skill, data.Battle, map.Now); // unit.cpp:2770-2771
        return true;
    }

    // Ported from rathena src/map/unit.cpp:1980-1991 (commit 1c33058), GPL-3.0
    private static void SetCastDelay(MapInstance map, Unit u, long tick, int casttime)
    {
        long castDelay = Math.Max(casttime, map.Data!.Battle.Get("min_skill_delay_limit", 100));
        u.CanActTick = Math.Max(u.CanActTick, tick + castDelay);
        u.CanActTick += SecurityCastTime;
    }

    /// <summary>unit_skillcastcancel: stop a running cast (type 0: by damage / movement).</summary>
    // Ported from rathena src/map/unit.cpp:3408-3460 (commit 1c33058), GPL-3.0
    public static bool CastCancel(MapInstance map, Unit u, bool onlyIfCancelable = false)
    {
        var ud = u.Cast;
        if (ud.Timer is null) return false;
        // type&2: only casts that damage can interrupt (castcancel), not with bNoCastCancel(2) or SC_UNLIMITEDHUMMINGVOICE
        if (onlyIfCancelable && (!ud.CastCancel || MinstrelSkills.NoCastCancel(map, u))) return false;
        if (u is Player cp && ud.SkillId == ClownSkills.CG_ARROWVULCAN) MinstrelSkills.SetCanEquipTick(cp, map.Now); // unit.cpp:3451-3456
        ud.Timer.Cancel();
        ud.Timer = null;
        u.CanActTick = map.Now; // rathena: canact_tick = tick (Renewal: no extra delay for an interrupted cast)
        SageSkills.FreeCastRecalc(map, u as Player); // unit.cpp:3448-3449
        if (u is Mob cm) MobSkills.CastCancelled(map, cm, ud.SkillId); // unit.cpp:3462-3466: DELAY_EVENT_CASTCANCEL, skill_idx = -1
        map.SendArea(u.X, u.Y, new ZcDispel { Gid = (uint)u.Id });
        ud.SkillId = ud.SkillLv = ud.TargetId = 0;
        return true;
    }

    /// <summary>
    /// unit_skillcastcancel(src, 1) from SO_SPELLFIST's castend (spellfist.cpp): the held bolt cast ends, canact_tick is
    /// now, ZC_DISPEL goes out after the skill's own packet.
    /// </summary>
    // Ported from rathena src/map/unit.cpp:3408-3468 (commit 1c33058), GPL-3.0
    public static bool CancelHeldCast(MapInstance map, Unit u)
    {
        if (u.Cast.HeldTimer is not { } held) return false;
        held.Cancel();
        u.Cast.HeldTimer = null;
        u.CanActTick = map.Now;
        SageSkills.FreeCastRecalc(map, u as Player);
        map.SendArea(u.X, u.Y, new ZcDispel { Gid = (uint)u.Id });
        return true;
    }

    /// <summary>skill_castend_id.</summary>
    // Ported from rathena src/map/skill.cpp:4851-5240 (commit 1c33058), GPL-3.0
    public static void CastEndId(MapInstance map, Unit src, long tick)
    {
        var ud = src.Cast;
        var hadTimer = ud.Timer is not null;
        ud.Timer = null;
        if (hadTimer) SageSkills.FreeCastRecalc(map, src as Player); // skill.cpp:4888-4892: restore the walk speed
        var data = map.Data!;
        var sd = src as Player;
        if (src.Map != map || data.Skills.Get(ud.SkillId) is not { } s) { ud.SkillId = 0; return; }
        var target = ud.TargetId == src.Id ? src : SkillUnitBlocks.FindTarget(map, ud.TargetId);
        var ok = false;
        do
        {
            if (src.IsDead) break;
            Combat.SetAttackDelay(map, src, tick, Combat.DelayEvent.CastEnd); // DELAY_EVENT_CASTEND
            if (src is Mob emd) MobSkills.CastEndEmotion(map, emd); // skill.cpp:4910-4913
            if (target is null || target.Map != map) break;
            // WE_CALLPARTNER / CALLPARENT / CALLBABY: the one called is autotrading or has /call off (skill.cpp:4924-4955)
            if (sd is not null && WeddingSkills.CallRefused(map, sd, s.Id)) { Fail(sd, s.Id); break; }
            if (sd is not null && s.Id == WeddingSkills.WE_CALLPARTNER) WeddingSkills.CallPartnerName(map, sd); // clif_callpartner (skill.cpp:4932)
            var res = CastEndIdCheck(src, target, s);
            if (res != null)
            {
                if (sd is not null && res != SkillFail.Max) Fail(sd, s.Id, res.Value);
                break;
            }
            if (!CanUse(src, target, s, hadTimer ? 1 : 0)) break; // status_check_skilluse(src, target, skill_id, 1) after a cast (skill.cpp:4989)
            if (hadTimer && NinjaGunHooks.FailsAfterCast(map, src, s.Id)) break; // status_check_skilluse flag 1: SC_KYOMU (skill.cpp:4988-4989)
            var addRange = data.Battle.Get("skill_add_range", 0);
            if (src != target && addRange != 0 && !Combat.CheckDistance(src, target, SkillTree.Range2(src, s, ud.SkillLv, data) + addRange))
            {
                if (sd is not null) Fail(sd, s.Id);
                break;
            }
            // OFFICIAL_WALKPATH
            if (CastTypeOf(s) != CastType.NoDamage && !Combat.PathSearchLong(map.Cells, src.X, src.Y, target.X, target.Y))
            {
                if (sd is not null) { Fail(sd, s.Id); Consume(map, sd, s, ud.SkillLv, 3); }
                break;
            }
            if (ProfessorSkills.CastEndIdToPos(map, src, target, s.Id, tick)) return; // PF_SPIDERWEB on the ground (skill.cpp:4957-4968)
            if (sd is not null)
            {
                if (!CheckCastEnd(map, sd, s, ud.SkillLv)) break;
                Consume(map, sd, s, ud.SkillLv, 1);
                Status.ApPort.GiveApId(sd, s, ud.SkillLv); // skill.cpp:5019-5054
                if (src != target && target is Mob tm && (tm.Mode & MobMode.SkillImmune) != 0) { Fail(sd, s.Id); break; }
            }
            if (!HomunSkills.CastEnd(map, src, s, ud.SkillLv, tick, block: true)) break; // BL_HOM (skill.cpp:5063, 5088-5095)
            if (!MercenarySkills.CastEnd(map, src, s, ud.SkillLv, tick, block: true)) break; // BL_MER (skill.cpp:5063, 5098-5103)
            // skill.cpp:5072-5073: TK_RUN and RA_WUGDASH keep walking; any other skill stops, and a run with it (unit.cpp:1749-1752)
            if (src.IsWalking && s.Id is not (TaekwonSkills.TK_RUN or RangerSkills.RA_WUGDASH)) Combat.StopWalking(map, src, StopFlag.FixPos);
            if (!ItemSkillNoDelay(sd, s, ud.SkillLv))
                src.CanActTick = Math.Max(tick + DelayFix(data, src, s, ud.SkillLv), src.CanActTick - SecurityCastTime);
            if (sd is not null)
            {
                var cd = Cooldown(s, ud.SkillLv) - SummonerSkills.CooldownCut(map, sd, s.Id, ud.SkillLv) // SU_SPIRITOFSEA (pc.cpp:7309-7310)
                    + SkillItemBonus.Cooldown(sd, s.Id); // bSkillCooldown (pc.cpp:7314-7319)
                if (cd > 0) BlockStart(sd, s.Id, cd, tick);
                if (data.Battle.Get("display_status_timers", 1) != 0)
                    StatusChange.Icon(map, sd, Efst.PostDelay, true, DelayFix(data, src, s, ud.SkillLv), 0, 0, 0);
                SelfLock(map, sd, s.Id, ud.SkillLv, tick);
            }
            if (s.Require.State != StMoveEnable)
                Combat.SetWalkDelay(map, src, tick, (src is Mob ? 0 : data.Battle.Get("default_walk_delay", 300)) + s.GetWalkDelay(ud.SkillLv), 1);
            var lv = ud.SkillLv;
            RangerSkills.EndCamouflageOnSkill(map, src, s.Id); // skill.cpp:5165
            if (CastTypeOf(s) == CastType.NoDamage) CastEndNoDamageId(map, src, target, s.Id, lv, tick, 0);
            else CastEndDamageId(map, src, target, s.Id, lv, tick, 0);
            sd?.SkillState.ClearSkillItem();
            ok = true;
        } while (false);
        if (!ok)
        {
            if (!ItemSkillNoDelay(sd, s, ud.SkillLv)) src.CanActTick = tick;
            if (sd is not null && s.Id == SkillIds.MO_EXTREMITYFIST) MonkSkills.AsuraFailed(map, sd, s, ud.SkillLv, target, tick);
            sd?.SkillState.ClearSkillItem();
        }
        if (src is Mob dmd) MobSkills.CastEndDone(dmd, ok, s.Id); // skill.cpp:5181-5185, 5239: skill_idx = -1
        if (ud.Timer is null) { ud.SkillId = 0; ud.SkillLv = 0; ud.TargetId = 0; }
    }

    /// <summary>skill_castend_id: Brandish Spear locks the weapon, Grand Cross the shield and the feet for the skill's time.</summary>
    // Ported from rathena src/map/skill.cpp:5117-5138 (commit 1c33058), GPL-3.0
    private static void SelfLock(MapInstance map, Player sd, int skillId, int lv, long tick)
    {
        // skill.cpp:5113-5116: no equipment change for the skill's time after Desperado / Fire Dance
        if (skillId is GunslingerSkills.GS_DESPERADO or RebellionSkills.RL_FIREDANCE) MinstrelSkills.SetCanEquipTick(sd, tick + Time(map, skillId, lv));
        if (skillId is not (SkillIds.KN_BRANDISHSPEAR or SkillIds.CR_GRANDCROSS)) return;
        var type = skillId == SkillIds.KN_BRANDISHSPEAR ? StripSc.StripWeapon : StripSc.StripShield;
        var time = Time(map, skillId, lv);
        // a longer strip already running is kept
        if (sd.Sc.Get(type) is { } sce && sce.EndTick - (tick + time) > 0) return;
        StatusChange.ScStart2(map, sd, sd, type, 100, 0, 1, time);
        if (skillId == SkillIds.CR_GRANDCROSS) StatusChange.ScStart1(map, sd, sd, Sc.Ankle, 100, 0, time); // cannot move or teleport
    }

    /// <summary>"!sd || sd->skillitem != ud->skill_id || skill_get_delay(...)": item skills without a delay leave canact_tick alone.</summary>
    private static bool ItemSkillNoDelay(Player? sd, SkillData s, int lv) =>
        sd is not null && sd.SkillState.SkillItem == s.Id && s.GetDelay(lv) == 0;

    /// <summary>
    /// unit_skilluse_id2 + skill_castend_id for a skill aimed at a skill unit (BL_SKILL). Skill units are not blocks
    /// on the map here, so the cast runs straight through: range, conditions, requirements, delay, then the skill.
    /// </summary>
    // Ported from rathena src/map/unit.cpp unit_skilluse_id2 and src/map/skill.cpp skill_castend_id (commit 1c33058), GPL-3.0
    private static bool UseOnTrap(MapInstance map, Player sd, SkillUnitCell cell, SkillData s, int lv, long tick)
    {
        var data = map.Data!;
        if (sd.Cast.Casting || SkillImpls.Get(s.Id) is not TrapTargetSkill impl) return false;
        if (!CheckCastBegin(map, sd, s, lv)) return false;
        if (Math.Max(Math.Abs(sd.X - cell.X), Math.Abs(sd.Y - cell.Y)) > SkillTree.Range2(sd, s, lv, data)) return false;
        if (SkillUnits.Groups(map).FirstOrDefault(g => g.Units.Contains(cell)) is not { } group) return false;
        Combat.StopAttack(map, sd);
        if (!CheckCastEnd(map, sd, s, lv)) return false;
        Consume(map, sd, s, lv, 1);
        sd.CanActTick = Math.Max(tick + DelayFix(data, sd, s, lv), sd.CanActTick - SecurityCastTime);
        impl.CastEndTrap(map, sd, cell, group, lv, tick);
        Consume(map, sd, s, lv, 2);
        return true;
    }

    /// <summary>skill_castend_id_check: null when the target is fine, else the fail cause (Max = no message).</summary>
    private static SkillFail? CastEndIdCheck(Unit src, Unit target, SkillData s)
    {
        if (src != target && target is Mob m && (m.Mode & MobMode.SkillImmune) != 0) return SkillFail.Max;
        if (target.Map is { } tm && SkillUnitBlocks.CannotAimAtTrap(tm, s.Id, target)) return SkillFail.Max; // skill.cpp:4708-4722
        if (SkillImpls.Get(s.Id) is { } impl && impl.CheckTarget(src, target) is { } cause) return cause;
        // PR_LEXDIVINA: not on allies unless they are silenced, and then no further target check (skill.cpp:4688-4696)
        if (s.Id is SkillIds.PR_LEXDIVINA or MercenarySkills.MER_LEXDIVINA)
            return CheckTarget(src, target, "Enemy") || target.Sc.Has(Sc.Silence) ? null : SkillFail.Level;
        string? flag = null;
        if ((s.Inf & 0x01) != 0 || ((s.Inf & 0x04) != 0 && s.Inf2.Contains("NoTargetSelf"))) flag = "Enemy";
        else if (s.Inf2.Contains("NoTargetEnemy")) flag = "NoEnemy";
        // PartyOnly / GuildOnly on another unit add BCT_PARTY / BCT_GUILD and drop BCT_NEUTRAL (skill.cpp:4794-4800)
        var partyOnly = s.Inf2.Contains("PartyOnly");
        var guildOnly = s.Inf2.Contains("GuildOnly");
        if ((partyOnly || guildOnly) && src != target)
        {
            var bct = flag == "Enemy" ? SkillFlag.BctEnemy : flag == "NoEnemy" ? SkillFlag.BctNoEnemy : 0;
            bct |= (partyOnly ? SkillFlag.BctParty : 0) | (guildOnly ? SkillFlag.BctGuild : 0);
            bct &= ~SkillFlag.BctNeutral;
            if (SkillAttack.CheckTarget(src, target, bct)) return null;
            // skill.cpp:4815-4823
            return s.Id is RuneKnightSkills.RK_PHANTOMTHRUST or ArchBishopSkills.AB_CLEARANCE ? (SkillFail)11 /* USESKILL_FAIL_TOTARGET */ : SkillFail.Level;
        }
        if (flag is not null && !CheckTarget(src, target, flag)) return SkillFail.Level;
        if (ProfessorSkills.FogMiss(target, flag == "Enemy", s.Id)) return SkillFail.Level; // SC_FOGWALL (skill.cpp:4826-4829)
        return null;
    }

    /// <summary>chrif_skillcooldown_load: start the cooldowns read from the database (one ZC_SKILL_POSTDELAY each).</summary>
    // Ported from rathena src/map/chrif.cpp:1406-1440 (commit 1c33058), GPL-3.0
    public static void LoadCooldowns(Player p, long tick)
    {
        var st = p.SkillState;
        foreach (var (skill, left) in st.PendingCooldowns)
            if (left > 0) BlockStart(p, skill, (int)Math.Min(left, int.MaxValue), tick);
        st.PendingCooldowns.Clear();
    }

    /// <summary>skill_blockpc_start + clif_skill_cooldown.</summary>
    // Ported from rathena src/map/skill.cpp:13915-13950 (commit 1c33058), GPL-3.0
    public static void BlockStart(Player p, int skillId, int ms, long tick)
    {
        p.SkillState.Cooldowns[skillId] = tick + ms;
        p.Send(new ZcSkillPostdelay { SkillId = (ushort)skillId, DelayTm = (uint)ms });
    }

    /// <summary>skill_castend_pos.</summary>
    // Ported from rathena src/map/skill.cpp:5246-5397 (commit 1c33058), GPL-3.0
    public static void CastEndPos(MapInstance map, Unit src, long tick)
    {
        var ud = src.Cast;
        var hadTimer = ud.Timer is not null;
        ud.Timer = null;
        if (hadTimer) SageSkills.FreeCastRecalc(map, src as Player); // skill.cpp:5269-5273
        var data = map.Data!;
        var sd = src as Player;
        if (src.Map != map || data.Skills.Get(ud.SkillId) is not { } s) { ud.SkillId = 0; return; }
        var ok = false;
        do
        {
            if (src.IsDead) break;
            Combat.SetAttackDelay(map, src, tick, Combat.DelayEvent.CastEnd);
            if (src is Mob emd) MobSkills.CastEndEmotion(map, emd); // skill.cpp:5281-5284
            if (!SkillUnits.PosMaxCountCheck(map, src, ud.X, ud.Y, s.Id, ud.SkillLv, Combat.BlTypeBits(src), true)) break; // skill.cpp:5287-5288
            if (!CanUse(src, null, s)) break;
            if (hadTimer && NinjaGunHooks.FailsAfterCast(map, src, s.Id)) break; // status_check_skilluse flag 1: SC_KYOMU (skill.cpp:5290-5293)
            if (sd is not null)
            {
                // Warp Portal checks its gem in skill_castend_map (skill.cpp:5302-5307)
                if (s.Id != SkillIds.AL_WARP && !CheckCastEnd(map, sd, s, ud.SkillLv)) break;
                if (SkillImpls.Get(s.Id) is { } impl && !impl.CheckCastEndPos(map, sd, ud.X, ud.Y, ud.SkillLv)) break;
                Consume(map, sd, s, ud.SkillLv, 1); // HP / SP / zeny
                Status.ApPort.GiveApPos(sd, s, ud.SkillLv); // skill.cpp:5309-5323
            }
            if (!HomunSkills.CastEnd(map, src, s, ud.SkillLv, tick, block: false)) break; // BL_HOM (skill.cpp:5327)
            if (!MercenarySkills.CastEnd(map, src, s, ud.SkillLv, tick, block: false)) break; // BL_MER (skill.cpp:5327)
            if (src.IsWalking) Combat.StopWalking(map, src, StopFlag.FixPos);
            if (!ItemSkillNoDelay(sd, s, ud.SkillLv))
                src.CanActTick = Math.Max(tick + DelayFix(data, src, s, ud.SkillLv), src.CanActTick - SecurityCastTime);
            if (sd is not null)
            {
                var cd = Cooldown(s, ud.SkillLv) - SummonerSkills.CooldownCut(map, sd, s.Id, ud.SkillLv) // SU_SPIRITOFSEA (pc.cpp:7309-7310)
                    + SkillItemBonus.Cooldown(sd, s.Id); // bSkillCooldown (pc.cpp:7314-7319)
                if (cd > 0) BlockStart(sd, s.Id, cd, tick);
                if (data.Battle.Get("display_status_timers", 1) != 0)
                    StatusChange.Icon(map, sd, Efst.PostDelay, true, DelayFix(data, src, s, ud.SkillLv), 0, 0, 0);
            }
            if (s.Require.State != StMoveEnable)
                Combat.SetWalkDelay(map, src, tick, (src is Mob ? 0 : data.Battle.Get("default_walk_delay", 300)) + s.GetWalkDelay(ud.SkillLv), 1);
            RangerSkills.EndCamouflageOnSkill(map, src, s.Id); // skill.cpp:5363
            CastEndPos2(map, src, ud.X, ud.Y, s.Id, ud.SkillLv, tick, 0);
            // Warp Portal through items clears the item data in skill_castend_map
            if (sd is not null && sd.SkillState.SkillItem != SkillIds.AL_WARP) sd.SkillState.ClearSkillItem();
            ok = true;
        } while (false);
        if (!ok)
        {
            if (!ItemSkillNoDelay(sd, s, ud.SkillLv)) src.CanActTick = tick;
            sd?.SkillState.ClearSkillItem();
        }
        if (src is Mob dmd) MobSkills.CastEndDone(dmd, ok, s.Id); // skill.cpp:5368-5372, 5383: skill_idx = -1
        if (ud.Timer is null) { ud.SkillId = 0; ud.SkillLv = 0; }
    }

    /// <summary>
    /// The skills skill_castend_pos2 shows no ground effect for, "Effect is displayed on respective switch case"
    /// (skill.cpp:5421-5432): Ice Wall, Plant Cultivation and Ganbantein show it themselves when they work, the meteors
    /// when each one falls, Snap with clif_snap, Emergency Escape and Grenades Dropping not at all.
    /// </summary>
    public static bool OwnPosEffect(int skillId) => skillId is SkillIds.WZ_METEOR or SkillIds.WZ_ICEWALL or SkillIds.MO_BODYRELOCATION
        or CreatorSkills.CR_CULTIVATION or HighWizardSkills.HW_GANBANTEIN or ThirdJobGapSkills.SC_ESCAPE or SummonerSkills.SU_CN_METEOR
        or NpcAttackSkills.NPC_RAINOFMETEOR or HyperNoviceSkills.HN_METEOR_STORM_BUSTER
        || ExpandedJobHooks.NoPosEffect(skillId); // NW_GRENADES_DROPPING

    /// <summary>skill_castend_pos2: show the effect, run the skill, take the items.</summary>
    // Ported from rathena src/map/skill.cpp:5400-5465 (commit 1c33058), GPL-3.0
    public static void CastEndPos2(MapInstance map, Unit src, int x, int y, int skillId, int lv, long tick, int flag)
    {
        var s = map.Data!.Skills.Get(skillId)!;
        if (OwnPosEffect(skillId)) { } // skill.cpp:5421-5432
        else if ((s.Inf & 0x04) != 0) NoDamage(map, src, src, skillId, lv); // self skills placed on the caster's cell
        else PosEffect(map, src, skillId, lv, x, y, tick); // skill.cpp:5433-5437
        var impl = SkillImpls.Get(skillId);
        if (impl is { UnknownInRathena: true }) return; // skill.cpp:5443-5446, no message
        if (impl is not null) impl.CastEndPos2(map, src, x, y, lv, tick, flag);
        else
        {
            // an unknown skill returns 1 before the ammo and item consumption (skill.cpp:5440-5446)
            if (src is Player p) Fail(p, skillId);
            return;
        }
        if (src is Player sd)
        {
            if (sd.SkillState.ArrowAtk && (flag & 1) == 0 && impl?.AmmoAtGroupDelete != true) Ammo.Consume(map, sd, skillId, lv); // consume arrow if this is a ground skill
            ItemAutoEffects.OnSkillUsage(map, sd, null, skillId, tick); // skill.cpp:5459
            if (impl?.SkipConsume(src) != true && (flag & 0x20) == 0) Consume(map, sd, s, lv, 2); // SKILL_NOCONSUME_REQ (skill.cpp:5461-5462)
        }
    }

    /// <summary>skill_castend_damage_id: the offensive part.</summary>
    // Ported from rathena src/map/skill.cpp:4178-4250 (commit 1c33058), GPL-3.0
    public static void CastEndDamageId(MapInstance map, Unit src, Unit bl, int skillId, int lv, long tick, int flag)
    {
        if (src.Map != map || bl.Map != map || bl.IsDead) return;
        var s = map.Data!.Skills.Get(skillId)!;
        // GTB makes all targeted magic display a miss with a single bolt (skill.cpp:4199-4206)
        if (skillId != ArchMageSkills.AG_DEADLY_PROJECTION && s.SkillType == 2 && RebellionSkills.StatusIsImmune(map, bl) == 100)
        {
            if (s.Sc >= 0) StatusChange.End(map, bl, s.Sc);
            Damage(map, src, bl, tick, Combat.StatusOf(src).Amotion, Combat.StatusOf(bl).Dmotion, 0, 1, skillId, lv, (DamageType)s.Hit);
            return;
        }
        if (SkillImpls.Get(skillId) is { } impl) impl.CastEndDamageId(map, src, bl, lv, tick, flag);
        else
        {
            // an unknown skill returns 1 before the ammo and item consumption (skill.cpp:4242-4246)
            if (src is Player p) Fail(p, skillId);
            return;
        }
        if ((flag & 1) == 0 && src is Player sd)
        {
            if (sd.SkillState.ArrowAtk) Ammo.Consume(map, sd, skillId, lv); // consume arrow on last invocation to this skill
            Consume(map, sd, s, lv, 2);
        }
    }

    /// <summary>skill_castend_nodamage_id: support and self skills.</summary>
    // Ported from rathena src/map/skill.cpp:4365-4450 (commit 1c33058), GPL-3.0
    public static void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int skillId, int lv, long tick, int flag)
    {
        if (src.Map != map || bl.Map != map) return;
        var data = map.Data!;
        var s = data.Skills.Get(skillId)!;
        if (src != bl && bl.IsDead && skillId is not (SkillIds.ALL_RESURRECTION or SkillIds.PR_REDEMPTIO or WeddingRingSkills.WE_ONEFOREVER or MinstrelSkills.WM_DEADHILLHERE) && !s.Inf2.Contains("TargetDead")) return; // skill.cpp:4398-4410
        // Heal, Resurrection and Aspersio on undead are offensive, for player casters only (skill.cpp:4413-4425)
        if (skillId is SkillIds.AL_HEAL or SkillIds.ALL_RESURRECTION or SkillIds.PR_ASPERSIO or ArchBishopSkills.AB_HIGHNESSHEAL && src is Player caster)
        {
            var ts = Combat.StatusOf(bl);
            if (StatusChange.IsUndead(ts.Race, ts.DefEle, data.Battle))
            {
                if (!Combat.IsEnemy(src, bl)) { Fail(caster, skillId); return; }
                CastEndDamageId(map, src, bl, skillId, lv, tick, flag);
                return;
            }
        }
        // skill.cpp:4442-4445: a skill with a skill unit cast on oneself is ground placed (AL_HEAL and the other cases of
        // that switch were handled above; NPC_SMOKING and MH_STEINWAND have their own paths)
        if (src == bl && s.UnitId != 0 && skillId is not (SkillIds.AL_HEAL or SkillIds.ALL_RESURRECTION or SkillIds.PR_ASPERSIO
                or ArchBishopSkills.AB_HIGHNESSHEAL) && s.Name is not ("NPC_SMOKING" or "MH_STEINWAND"))
        {
            CastEndPos2(map, src, bl.X, bl.Y, skillId, lv, tick, 0);
            return;
        }
        var impl = SkillImpls.Get(skillId);
        if (impl is not null) impl.CastEndNoDamageId(map, src, bl, lv, tick, flag);
        else
        {
            // a skill without code returns 1 before the ammo and item consumption (skill.cpp:4593-4596)
            if (src is Player p) Fail(p, skillId);
            return;
        }
        SuraSkills.AfterNoDamage(map, src, skillId); // SC_CURSEDCIRCLE_ATKER ends (skill.cpp:4600-4603)
        if (bl is Mob nmd) MobSkills.NoDamageSkillUsed(map, nmd, src, skillId, tick); // skill.cpp:4605-4609
        if ((flag & 1) == 0 && src is Player usd) ItemAutoEffects.OnSkillUsage(map, usd, bl, skillId, tick); // skill.cpp:4619
        if ((flag & 1) == 0 && src is Player sd && impl?.SkipConsume(src) != true)
        {
            if (sd.SkillState.ArrowAtk) Ammo.Consume(map, sd, skillId, lv);
            Consume(map, sd, s, lv, 2);
        }
    }

    /// <summary>skill_get_time / time2 helpers.</summary>
    public static int Time(MapInstance map, int skillId, int lv) => map.Data?.Skills.Get(skillId)?.GetTime(lv) ?? 0;
    public static int Time2(MapInstance map, int skillId, int lv) => map.Data?.Skills.Get(skillId)?.GetTime2(lv) ?? 0;
}

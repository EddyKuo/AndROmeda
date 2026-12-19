// Dragon Knight skills. Ported from rathena src/map/skills/swordman/dragonicaura.cpp, dragonicbreath.cpp,
// dragonicpierce.cpp, hackandslasher.cpp, madnesscrusher.cpp, stormslash.cpp and skill_factory_swordman.cpp:116-143
// (DK_CHARGINGPIERCE and DK_VIGOR are StatusSkillImpl) (commit 1c33058), GPL-3.0, with:
//   skill.cpp skill_attack 2950-2965 (KN_PIERCE, LK_SPIRALPIERCE, RK_HUNDREDSPEAR and DK_MADNESS_CRUSHER count
//     SC_CHARGINGPIERCE_COUNT up to 10; the hit after the 10th ends it), skill_check_condition_castbegin 9090-9095
//     (ST_RIDINGDRAGON for Dragonic Breath, in UnitSkill.cs);
//   status.cpp status_change_start 12804-12807 (SC_VIGOR's HP cost), status_calc_pc 4706-4716 (DK_TWOHANDDEF);
//   battle.cpp battle_range_type 2722-2731 (Hack and Slasher is ranged with a spear), battle_calc_skill_base_damage
//     4081-4092 (Dragon Breath with DK_DRAGONIC_AURA learned and under SC_DRAGONIC_AURA), 5529-5531 (P.ATK only counts for
//     Dragon Breath once DK_DRAGONIC_AURA is learned), battle_calc_weapon_final_atk_modifiers 5236-5237 (SC_VIGOR costs HP
//     on every weapon attack), battle_weapon_attack 7365-7372 (SC_VIGOR raises short-range normal attacks).
// Servant Weapon family: servantweapon.cpp, servantweaponsign.cpp, servantweaponphantom.cpp,
// servantweapondemolition.cpp and skill_factory_swordman.cpp:130-139, with pc.cpp pc_addservantball /
// pc_delservantball 1031-1050 (MAX_SERVANTBALL 5, pc.hpp:46-47), clif.cpp clif_servantball 1495-1507 (ZC_SPIRITS with
// the servant count); status.cpp status_change_start 12791-12799 (SC_SERVANTWEAPON: 5 servants, regen interval =
// Duration2, at least 500 ms), status_change_end 14003-14021 (SC_SERVANT_SIGN frees the caster's slot,
// SC_SERVANTWEAPON drops every servant), status_change_timer 15146-15153 and 15218-15223; skill.cpp
// skill_check_condition_castbegin 8962-8968 and 9291-9300 (Sign and Demolition need the servants, USESKILL_FAIL_SPIRITS;
// Phantom works without), skill_consume_requirement 9651-9655, skill_attack 2947-2949 (Demolition gives a servant back
// per marked target); unit.cpp unit_skilluse_id2 2294-2311 (Sign: lv slots) and 2437-2446 (Phantom: only on a target
// the caster marked); battle.cpp battle_range_type 2700 (Phantom is melee) and battle_weapon_attack 7593-7601
// (5 x lv % chance per normal attack to fire DK_SERVANTWEAPON_ATK for one servant); pc.cpp pc_dead 9824-9831, 9907-9908.
// Left out: DK_HACKANDSLASHER_ATK has a ratio but nothing in rathena casts it. skill_dummy2skill_id (skill.cpp:421) is in
// SkillDummy.cs.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

/// <summary>The Dragon Knight sc_type values (status.hpp enum sc_type order).</summary>
public static class DragonKnightSc
{
    public const int ServantWeapon = 785, ServantSign = 786, ChargingPierce = 787, ChargingPierceCount = 788, DragonicAura = 789, Vigor = 790;
}

public static class DragonKnightSkills
{
    public const int DK_CHARGINGPIERCE = 5206, DK_TWOHANDDEF = 5207, DK_HACKANDSLASHER = 5208, DK_HACKANDSLASHER_ATK = 5209,
        DK_DRAGONIC_AURA = 5210, DK_MADNESS_CRUSHER = 5211, DK_VIGOR = 5212, DK_STORMSLASH = 5213, DK_DRAGONIC_BREATH = 6001,
        DK_DRAGONIC_PIERCE = 6502, DK_SERVANTWEAPON = 5201, DK_SERVANTWEAPON_ATK = 5202, DK_SERVANT_W_SIGN = 5203,
        DK_SERVANT_W_PHANTOM = 5204, DK_SERVANT_W_DEMOL = 5205;
    public const int MaxServantBall = 5, MaxServantSign = 5; // pc.hpp:46-47
    private const int RC_DEMIHUMAN = 7, RC_ANGEL = 8, W_1HSPEAR = 4, W_2HSPEAR = 5, W_2HSWORD = 3, W_2HAXE = 7;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(DK_CHARGINGPIERCE));
        add(new StatusSkillImpl(DK_VIGOR));
        add(new DragonicAura());
        add(new DragonicBreath());
        add(new NodamageWeapon(DK_DRAGONIC_PIERCE, (src, t, lv) =>
        {
            var r = -100 + 900 + 730 * lv + 7 * src.Status.Pow;
            if (src.Unit?.Sc.Has(DragonKnightSc.DragonicAura) == true) r += 200 + 50 * lv;
            return r;
        }));
        add(new NodamageWeapon(DK_STORMSLASH, (src, t, lv) => -100 + 300 + 750 * lv + 5 * src.Status.Pow, stormSlash: true));
        add(new HackAndSlasher(DK_HACKANDSLASHER));
        add(new HackAndSlasher(DK_HACKANDSLASHER_ATK));
        add(new MadnessCrusher());
        add(new ServantWeapon());
        add(new ServantWeaponAttack());
        add(new ServantWeaponSign());
        add(new ServantWeaponPhantom());
        add(new ServantWeaponDemolition());
    }

    private static void LvlDmod(BattleUnit src, ref int ratio) => RangerSkills.LvlDmod(src, ref ratio, 100);

    /// <summary>A WeaponSkillImpl that shows clif_skill_nodamage first (dragonicpierce.cpp, stormslash.cpp).</summary>
    private sealed class NodamageWeapon(int skillId, Func<BattleUnit, BattleUnit, int, int> ratio, bool stormSlash = false) : WeaponSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag)
        {
            r += ratio(src, target, lv);
            LvlDmod(src, ref r);
            // Storm Slash under Giant Growth: 60% chance of double damage (stormslash.cpp)
            if (stormSlash && src.Unit is { } u && u.Sc.Has(RuneKnightSc.GiantGrowth) && (u.Map?.Random.Next(100) ?? 100) < 60) r *= 2;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>DK_DRAGONIC_AURA: a hit, then SC_DRAGONIC_AURA on the caster.</summary>
    public sealed class DragonicAura() : WeaponSkillImpl(DK_DRAGONIC_AURA)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 3650 * lv + 10 * src.Status.Pow;
            if (target.Race is RC_DEMIHUMAN or RC_ANGEL) ratio += 150 * lv;
            LvlDmod(src, ref ratio);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            StatusChange.ScStart1(map, src, src, DragonKnightSc.DragonicAura, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>DK_DRAGONIC_BREATH: splash from the target; the ratio reads max HP and SP.</summary>
    public sealed class DragonicBreath() : SplashSkillImpl(DK_DRAGONIC_BREATH)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var s = src.Status;
            ratio += -100 + 250 + 400 * lv + 7 * s.Pow;
            var aura = src.Unit?.Sc.Has(DragonKnightSc.DragonicAura) == true;
            if (aura) ratio += 3 * s.Pow;
            var k = aura ? 7 : 5;
            ratio += lv * (s.MaxHp * 25 / 100) * k / 100;
            ratio += lv * s.MaxSp * k / 100;
            LvlDmod(src, ref ratio);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0) UnitSkill.NoDamage(map, src, target, SkillId, lv); // splashSearch
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>DK_HACKANDSLASHER and its _ATK: splash hits.</summary>
    public sealed class HackAndSlasher(int skillId) : SplashSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 500 + 1000 * lv + 7 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0 && SkillId == DK_HACKANDSLASHER) UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>DK_MADNESS_CRUSHER: weapon weight and level count; ten Charging Pierce charges double it.</summary>
    public sealed class MadnessCrusher() : SplashSkillImpl(DK_MADNESS_CRUSHER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1750 + 4350 * lv + 10 * src.Status.Pow;
            if (src.Player is { } sd && sd.EquippedAt(Data.EquipPos.HandR) is { } w && sd.Map?.Data?.Items.Get(w.NameId) is { } d)
                ratio += d.Weight / 10 * d.WeaponLevel;
            LvlDmod(src, ref ratio);
            if (src.Unit?.Sc.Get(DragonKnightSc.ChargingPierceCount) is { Val1: >= 10 }) ratio *= 2;
        }
    }

    // ---- shared hooks (ThirdJobExtras.cs) ----

    /// <summary>skill_attack's post-damage switch (skill.cpp:2950-2965): Charging Pierce counts the pierce skills.</summary>
    public static void AfterAttack(MapInstance map, Unit src, Unit bl, int skillId, long damage)
    {
        if (damage <= 0 || skillId is not (SkillIds.KN_PIERCE or 397 /* LK_SPIRALPIERCE */ or RuneKnightSkills.RK_HUNDREDSPEAR or DK_MADNESS_CRUSHER)) return;
        if (!src.Sc.Has(DragonKnightSc.ChargingPierce)) return;
        var time2 = map.Data!.Skills.Get(DK_CHARGINGPIERCE)!.GetTime2(1);
        if (src.Sc.Get(DragonKnightSc.ChargingPierceCount) is { } cnt)
        {
            if (cnt.Val1 < 10) StatusChange.ScStart1(map, src, src, DragonKnightSc.ChargingPierceCount, 100, cnt.Val1 + 1, time2);
            else
            {
                Units.Disguise.SpecialEffect(map, bl, 1767); // clif_specialeffect
                StatusChange.End(map, src, DragonKnightSc.ChargingPierceCount);
            }
        }
        else StatusChange.ScStart1(map, src, src, DragonKnightSc.ChargingPierceCount, 100, 1, time2);
    }

    /// <summary>battle_range_type (battle.cpp:2722-2731): Hack and Slasher with a spear is ranged.</summary>
    public static bool LongRange(BattleUnit src, int skillId) =>
        skillId is DK_HACKANDSLASHER or DK_HACKANDSLASHER_ATK && src.Player is { } sd && sd.Status.Weapon is W_1HSPEAR or W_2HSPEAR;

    /// <summary>battle_calc_weapon_final_atk_modifiers (battle.cpp:5236-5237): SC_VIGOR costs HP on each weapon attack.</summary>
    public static void VigorCost(MapInstance map, Unit src)
    {
        if (src.Sc.Get(DragonKnightSc.Vigor) is { Val2: > 0 } v) SkillHelpers.Heal(map, src, -v.Val2, 0); // status_zap
    }

    /// <summary>battle_weapon_attack (battle.cpp:7365-7372): SC_VIGOR on a short-range normal attack.</summary>
    public static long VigorDamage(BattleUnit src, BattleUnit target, long damage, int flag)
    {
        if ((flag & 0x10) == 0 || src.Unit?.Sc.Get(DragonKnightSc.Vigor) is not { } v) return damage; // BF_SHORT
        var mod = 100 + v.Val1 * 15;
        if (target.Race is RC_DEMIHUMAN or RC_ANGEL) mod += v.Val1 * 10;
        return damage + damage * mod / 100;
    }

    /// <summary>status_calc_pc (status.cpp:4706-4716): DK_TWOHANDDEF with a two-handed sword, spear or axe.</summary>
    public static void PcPassives(Player p, BonusState b)
    {
        if (SkillTree.Check(p, DK_TWOHANDDEF) is not (var lv and > 0) || p.Status.Weapon is not (W_2HSWORD or W_2HSPEAR or W_2HAXE)) return;
        int[][] bonus = [[1, 2, 3, 4, 5, 6, 7, 8, 9, 10], [2, 3, 5, 6, 8, 9, 11, 12, 14, 15], [3, 5, 7, 9, 10, 12, 13, 15, 16, 18]];
        for (var size = 0; size < 3; size++) b.WeaponSubSize[size] += bonus[size][Math.Min(lv, 10) - 1];
    }

    /// <summary>battle_calc_skill_base_damage's Dragon Breath (battle.cpp:4081-4092): the DK parts.</summary>
    public static long DragonBreathAura(BattleUnit src, long damagevalue, int dragonTraining)
    {
        if (src.Player is { } sd && SkillTree.Check(sd, DK_DRAGONIC_AURA) >= 1)
            damagevalue = damagevalue * (90 + 10 * dragonTraining + src.Status.Pow / 5) / 100;
        else if (src.Player is not null)
            damagevalue = damagevalue * (90 + 10 * dragonTraining) / 100;
        if (src.Unit?.Sc.Get(DragonKnightSc.DragonicAura) is { } aura) damagevalue += damagevalue * aura.Val1 * 10 / 100;
        return damagevalue;
    }

    /// <summary>battle.cpp:5529-5531: Dragon Breath gets P.ATK only once DK_DRAGONIC_AURA is learned.</summary>
    public static bool NoPatk(BattleUnit src, int skillId) =>
        RuneKnightSkills.IsDragonBreath(skillId) && (src.Player is not { } sd || SkillTree.Check(sd, DK_DRAGONIC_AURA) == 0);

    /// <summary>status_change_start's values (status.cpp:12791-12799 SC_SERVANTWEAPON, 12804-12807 SC_VIGOR).</summary>
    public static void StartValues(MapInstance map, Unit bl, int type, int val1, ref int val2, ref int val4, ref long tick, ref int tickTime)
    {
        if (type == DragonKnightSc.Vigor) val2 = Math.Max(100 - 10 * (val1 - 1), 0);
        else if (type == DragonKnightSc.ServantWeapon)
        {
            if (bl is Player sd) AddServantBall(map, sd, MaxServantBall); // generate 5 servants on start
            tickTime = Math.Max(500, UnitSkill.Time2(map, DK_SERVANTWEAPON, val1)); // servant regen interval
            val4 = (int)Math.Min(tick - tickTime, int.MaxValue); // remaining time
        }
    }

    /// <summary>status_change_timer (status.cpp:15146-15153, 15218-15223): refill the servants every interval.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type != DragonKnightSc.ServantWeapon) return null;
        var interval = 0;
        if (e.Val4 >= 0)
        {
            if (bl is Player sd && sd.SkillState.ServantBall < MaxServantBall) AddServantBall(map, sd, MaxServantBall);
            interval = Math.Max(500, UnitSkill.Time2(map, DK_SERVANTWEAPON, e.Val1));
        }
        if (interval > 0 && e.Val4 >= 100)
        {
            var next = Math.Min(e.Val4, interval);
            e.Val4 -= interval;
            return next;
        }
        return 0;
    }

    /// <summary>status_change_end (status.cpp:14003-14021).</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == DragonKnightSc.ServantSign)
        {
            if (map.Find(e.Val1) is Player tsd && e.Val2 is >= 0 and < MaxServantSign) tsd.SkillState.ServantSign[e.Val2] = 0;
        }
        else if (e.Type == DragonKnightSc.ServantWeapon && bl is Player sd)
            DelServantBall(map, sd, sd.SkillState.ServantBall);
    }

    /// <summary>pc_dead (pc.cpp:9824-9831, 9907-9908): the marks this player gave end and the servants go.</summary>
    public static void OnDead(MapInstance map, Player sd)
    {
        var signs = sd.SkillState.ServantSign;
        for (var k = 0; k < MaxServantSign; k++)
        {
            if (signs[k] == 0) continue;
            if (map.Find(signs[k]) is Player ssignsd) StatusChange.End(map, ssignsd, DragonKnightSc.ServantSign);
            signs[k] = 0;
        }
        if (sd.SkillState.ServantBall != 0) DelServantBall(map, sd, sd.SkillState.ServantBall);
    }

    // ---- servant weapons ----

    /// <summary>pc_addservantball (pc.cpp:1035-1039).</summary>
    public static void AddServantBall(MapInstance map, Player sd, int count = 1)
    {
        sd.SkillState.ServantBall = Math.Clamp(sd.SkillState.ServantBall + count, 0, MaxServantBall);
        SendServantBall(map, sd);
    }

    /// <summary>pc_delservantball (pc.cpp:1046-1050).</summary>
    public static void DelServantBall(MapInstance map, Player sd, int count = 1)
    {
        sd.SkillState.ServantBall = Math.Clamp(sd.SkillState.ServantBall - count, 0, MaxServantBall);
        SendServantBall(map, sd);
    }

    /// <summary>clif_servantball (clif.cpp:1495-1507): ZC_SPIRITS carrying the servant count, to the area.</summary>
    public static void SendServantBall(MapInstance map, Player sd) =>
        map.SendArea(sd.X, sd.Y, new Protocol.ZcSpirits { Aid = (uint)sd.Id, Num = (short)sd.SkillState.ServantBall });

    public static bool IsServantSkill(int skillId) => skillId is DK_SERVANT_W_SIGN or DK_SERVANT_W_PHANTOM or DK_SERVANT_W_DEMOL;

    /// <summary>
    /// skill_check_condition_castbegin's servant parts (skill.cpp:8962-8968, 9291-9300) in place of the spirit sphere check:
    /// Phantom and Demolition use what is there when it is fewer; Sign and Demolition fail without enough servants.
    /// </summary>
    public static bool CheckServants(Player sd, Data.SkillData s, int lv)
    {
        var st = sd.SkillState;
        var req = s.Require.SpiritBall[Math.Clamp(lv, 1, Data.SkillData.MaxSkillLevel) - 1];
        if (s.Id is DK_SERVANT_W_PHANTOM or DK_SERVANT_W_DEMOL)
        {
            if (st.ServantBall > 0 && st.ServantBall < req) st.ServantBallOld = req = st.ServantBall;
            else st.ServantBallOld = req;
        }
        if (s.Id is DK_SERVANT_W_SIGN or DK_SERVANT_W_DEMOL && st.ServantBall < req)
        {
            UnitSkill.Fail(sd, s.Id, SkillFail.Spirits);
            return false;
        }
        return true;
    }

    /// <summary>skill_consume_requirement (skill.cpp:9651-9655): the servants the skill needs.</summary>
    public static void ConsumeServants(MapInstance map, Player sd, Data.SkillData s, int lv)
    {
        var req = s.Require.SpiritBall[Math.Clamp(lv, 1, Data.SkillData.MaxSkillLevel) - 1];
        if (req > 0) DelServantBall(map, sd, req);
    }

    /// <summary>Phantom and Demolition hit once per servant used (modifyDamageData).</summary>
    private static void ServantDiv(DamageData d, BattleUnit src)
    {
        if (src.Unit is Player sd && sd.SkillState.ServantBall + sd.SkillState.ServantBallOld < d.Div)
            d.Div = sd.SkillState.ServantBall + sd.SkillState.ServantBallOld;
    }

    private static bool MarkedBy(Unit target, Unit src) => target.Sc.Get(DragonKnightSc.ServantSign) is { } s && s.Val1 == src.Id;

    /// <summary>battle_weapon_attack (battle.cpp:7593-7601): a normal attack may send one servant as DK_SERVANTWEAPON_ATK.</summary>
    public static void ServantAutoAttack(MapInstance map, Unit src, Unit target, long tick)
    {
        if (src is not Player sd || sd.Sc.Get(DragonKnightSc.ServantWeapon) is not { } sce || sd.SkillState.ServantBall <= 0) return;
        if (map.Random.Next(100) >= 5 * sce.Val1) return;
        var lv = sce.Val1;
        DelServantBall(map, sd, 1);
        UnitSkill.CastEndDamageId(map, src, target, DK_SERVANTWEAPON_ATK, lv, tick, 0);
        ThirdJobExtras.AutocastAfter(map, src, DK_SERVANTWEAPON_ATK, lv, tick);
    }

    /// <summary>DK_SERVANTWEAPON: SC_SERVANTWEAPON (val1 lv, val2 the caster).</summary>
    public sealed class ServantWeapon() : SkillImpl(DK_SERVANTWEAPON)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, DragonKnightSc.ServantWeapon, 100, lv, src.Id, UnitSkill.Time(map, SkillId, lv)));
    }

    /// <summary>DK_SERVANTWEAPON_ATK: the splash hit of one servant.</summary>
    public sealed class ServantWeaponAttack() : SplashSkillImpl(DK_SERVANTWEAPON_ATK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 600 + 850 * lv + 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>DK_SERVANT_W_SIGN: mark a player or monster for Phantom and Demolition (up to 5 marks per caster).</summary>
    public sealed class ServantWeaponSign() : SkillImpl(DK_SERVANT_W_SIGN)
    {
        /// <summary>unit_skilluse_id2 (unit.cpp:2294-2311): the first lv slots, a target already marked is fine.</summary>
        public override bool CheckUseTarget(MapInstance map, Unit src, Unit target, int lv)
        {
            if (src is not Player sd) return true;
            var count = Math.Min(lv, MaxServantSign);
            var signs = sd.SkillState.ServantSign;
            for (var i = 0; i < count; i++) if (signs[i] == target.Id) return true;
            for (var i = 0; i < count; i++) if (signs[i] == 0) return true;
            UnitSkill.Fail(sd, SkillId);
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            var type = DragonKnightSc.ServantSign;
            if ((target is not Player && target is not Mob) || (sd is null && src is not Mob))
            {
                if (sd is not null) UnitSkill.Fail(sd, SkillId);
                return;
            }
            if (target.Sc.Get(type) is { } other && other.Val1 != src.Id) // already marked by someone else
            {
                if (sd is not null) UnitSkill.Fail(sd, SkillId);
                return;
            }
            if (sd is not null)
            {
                var signs = sd.SkillState.ServantSign;
                var i = Array.IndexOf(signs, target.Id);
                if (i < 0)
                {
                    i = Array.IndexOf(signs, 0);
                    if (i < 0) { UnitSkill.Fail(sd, SkillId); return; } // max number of targets marked
                    signs[i] = target.Id;
                }
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
                StatusChange.ScStart4(map, src, target, type, 100, src.Id, i, lv, 0, UnitSkill.Time(map, SkillId, lv));
                signs[i] = target.Id; // a refreshed mark ran the end case above (StatusChange.Start ends the old one), rathena keeps it
            }
            else // monsters cannot track with this skill: just the status
                UnitSkill.NoDamage(map, src, target, SkillId, lv,
                    StatusChange.ScStart4(map, src, target, type, 100, 0, 0, lv, 0, UnitSkill.Time(map, SkillId, lv)));
        }
    }

    /// <summary>DK_SERVANT_W_PHANTOM: jump to a marked target and hit around it with the servants (melee).</summary>
    public sealed class ServantWeaponPhantom() : SplashSkillImpl(DK_SERVANT_W_PHANTOM)
    {
        /// <summary>unit.cpp:2437-2446: only on a target the caster marked, so no servant is spent on others.</summary>
        public override bool CheckUseTarget(MapInstance map, Unit src, Unit target, int lv)
        {
            if (MarkedBy(target, src)) return true;
            if (src is Player sd) UnitSkill.Fail(sd, SkillId, (SkillFail)10); // USESKILL_FAIL
            return false;
        }

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) => ServantDiv(d, src);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 + 300 * lv + 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            var sc = map.Data!.Skills.Get(SkillId)?.Sc ?? -1; // SC_HANDICAPSTATE_DEEPBLIND
            if (sc >= 0) StatusChange.ScStart1(map, src, target, sc, 30 + 10 * lv, lv, UnitSkill.Time(map, SkillId, lv));
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0) // splashSearch
            {
                // jump to the target, then one cell away from it, opposite its facing (map_calc_dir on the same cell)
                if (Knockback.CheckUnitMovePos(map, 5, src, target.X, target.Y, false, true))
                    Knockback.Blown(map, src, src, 1, ((int)target.Dir + 4) % 8, BlownFlag.None);
                UnitSkill.NoDamage(map, src, target, SkillId, lv); // the servants' animation
                Knockback.Blown(map, src); // clif_blown
                if (!MarkedBy(target, src)) return; // no damage without the caster's Servant Sign
            }
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>DK_SERVANT_W_DEMOL: hit every target around the caster that it marked; each gives a servant back.</summary>
    public sealed class ServantWeaponDemolition() : SplashSkillImpl(DK_SERVANT_W_DEMOL)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) => ServantDiv(d, src);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 500 * lv + 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }

        protected override long SplashDamage(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (!MarkedBy(target, src)) return 0; // only targets marked by this caster
            var damage = base.SplashDamage(map, src, target, lv, tick, flag);
            if (src is Player sd) AddServantBall(map, sd); // skill_attack (skill.cpp:2947-2949)
            return damage;
        }
    }
}

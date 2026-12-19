// Item HP / SP vanish: bHPVanishRate, bSPVanishRate (battle_vanish_damage, at the end of battle_calc_attack for every
// attack and skill that deals more than 1 damage) and bHPVanishRaceRate / bSPVanishRaceRate (battle_vellum_damage, a
// normal attack's damage becomes a % of the target's max HP, or of its max SP dealt as SP damage: wd.isspdamage). Ported from rathena src/map/battle.cpp:6710-6742 (battle_vanish_damage),
// 6789-6794 (its call in battle_calc_attack), 6951-6981 (battle_vellum_damage), 7342 (its call in battle_weapon_attack),
// 319-325 (battle_damage: SP damage only zaps SP) and src/map/status.cpp:1905-1970 (status_percent_change with flag 2) (commit 1c33058), GPL-3.0.
// Callers: Skills/SkillAttack.Calc (battle_calc_attack of skills) and Combat's normal attack.
// Left out: the SP a monster loses to SP damage (monsters here have no SP pool; rathena's status_zap lowers md->status.sp,
// which nothing shows).
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Battle;

public static class ItemVanish
{
    private static bool FlagMatches(int bonusFlag, int flag) =>
        (bonusFlag & flag & BonusDims.BfWeaponMask) != 0 && (bonusFlag & flag & BonusDims.BfRangeMask) != 0 && (bonusFlag & flag & BonusDims.BfSkillMask) != 0;

    /// <summary>battle_calc_attack: battle_vanish_damage when sd's hit deals more than 1.</summary>
    public static void AfterCalc(MapInstance map, Unit src, Unit target, long total, int flag)
    {
        if (src is Player sd && total > 1) Vanish(map, sd, target, flag);
    }

    /// <summary>battle_vanish_damage: the % of the target's max HP / SP each bonus takes, applied once, never killing.</summary>
    // Ported from rathena src/map/battle.cpp:6710-6742 (commit 1c33058), GPL-3.0
    public static void Vanish(MapInstance map, Player sd, Unit target, int flag)
    {
        var b = StatusCalcPort.BonusOf(sd);
        if (b.HpVanish.Count == 0 && b.SpVanish.Count == 0) return;
        short vanishHp = 0, vanishSp = 0;
        foreach (var it in b.HpVanish) // bHPVanishRate
        {
            if (!FlagMatches(it.Flag, flag)) continue;
            if (it.Rate != 0 && (it.Rate >= 1000 || map.Random.Next(1000) < it.Rate)) vanishHp += (short)it.Per;
        }
        foreach (var it in b.SpVanish) // bSPVanishRate
        {
            if (!FlagMatches(it.Flag, flag)) continue;
            if (it.Rate != 0 && (it.Rate >= 1000 || map.Random.Next(1000) < it.Rate)) vanishSp += (short)it.Per;
        }
        if (vanishHp > 0 || vanishSp > 0) PercentDamage(map, sd, target, (sbyte)vanishHp, (sbyte)vanishSp); // Damage HP/SP applied once
    }

    /// <summary>status_percent_damage(src, target, -hp, -sp, false): % of the max values, the HP part never kills (flag 2).</summary>
    // Ported from rathena src/map/status.cpp:1905-1970 (commit 1c33058), GPL-3.0
    private static void PercentDamage(MapInstance map, Unit src, Unit target, int hpRate, int spRate)
    {
        var cur = Combat.Hp(target);
        long hp = 0, sp = 0;
        if (hpRate > 99) hp = Combat.MaxHp(target);
        else if (hpRate > 0) hp = ApplyRate(Combat.MaxHp(target), hpRate);
        if (hpRate != 0 && hp == 0) hp = 1;
        if (hp >= cur) hp = cur - 1; // Must not kill target.
        if (target is Player tp)
        {
            if (spRate > 99) sp = tp.Status.MaxSp;
            else if (spRate > 0) sp = ApplyRate(tp.Status.MaxSp, spRate);
            if (spRate != 0 && sp == 0) sp = 1;
            sp = Math.Min(sp, tp.Character.Sp);
            if (sp > 0)
            {
                tp.Character.Sp -= (int)sp;
                EnterSequence.Par(tp, Sp.Sp_, tp.Character.Sp);
            }
        }
        if (hp > 0) Combat.StatusDamage(map, src, target, hp, 0);
    }

    /// <summary>utils.hpp apply_rate.</summary>
    private static long ApplyRate(long val, int rate) => rate == 100 ? val : val > 100000 ? val / 100 * rate : val * rate / 100;

    /// <summary>battle_vellum_damage, HP part only (the SP part is <see cref="Vellum(MapInstance, Player, Unit, out bool)"/>).</summary>
    public static long? Vellum(MapInstance map, Player sd, Unit target) => Vellum(map, sd, target, out _);

    /// <summary>
    /// battle_vellum_damage: with bHPVanishRaceRate for the target's race the normal attack's damage becomes that % of the
    /// target's max HP; otherwise with bSPVanishRaceRate that % of its max SP, dealt as SP damage (isSp). Both do not stack
    /// (right hand only). Null when it does not apply.
    /// </summary>
    // Ported from rathena src/map/battle.cpp:6951-6981 (commit 1c33058), GPL-3.0
    public static long? Vellum(MapInstance map, Player sd, Unit target, out bool isSp)
    {
        isSp = false;
        var b = StatusCalcPort.BonusOf(sd);
        var race = Combat.Side(target).Race;
        if (race < 0 || race >= BonusDims.RcMax) return null;
        var rateHp = (short)Math.Clamp(b.HpVanishRace[race].Rate + b.HpVanishRace[BonusDims.RcAll].Rate, 0, short.MaxValue);
        var perHp = (sbyte)Math.Clamp(b.HpVanishRace[race].Per + b.HpVanishRace[BonusDims.RcAll].Per, sbyte.MinValue, sbyte.MaxValue);
        var rateSp = (short)Math.Clamp(b.SpVanishRace[race].Rate + b.SpVanishRace[BonusDims.RcAll].Rate, 0, short.MaxValue);
        var perSp = (sbyte)Math.Clamp(b.SpVanishRace[race].Per + b.SpVanishRace[BonusDims.RcAll].Per, sbyte.MinValue, sbyte.MaxValue);
        if (perHp != 0 && rateHp != 0 && (rateHp >= 1000 || map.Random.Next(1000) < rateHp))
            return ApplyRate(Combat.MaxHp(target), perHp);
        if (perSp != 0 && rateSp != 0 && (rateSp >= 1000 || map.Random.Next(1000) < rateSp))
        {
            isSp = true;
            return ApplyRate(Combat.StatusOf(target).MaxSp, perSp);
        }
        return null;
    }

    /// <summary>battle_damage with isspdamage: status_zap(target, 0, damage, 0), nothing else happens.</summary>
    // Ported from rathena src/map/battle.cpp:323-325 and status.cpp:1492-1790 (status_damage's SP part) (commit 1c33058), GPL-3.0
    public static void SpDamage(Unit target, long damage)
    {
        if (target is not Player tp || damage <= 0) return;
        var sp = (int)Math.Min(damage, tp.Character.Sp);
        if (sp <= 0) return;
        tp.Character.Sp -= sp;
        EnterSequence.Par(tp, Sp.Sp_, tp.Character.Sp);
    }
}

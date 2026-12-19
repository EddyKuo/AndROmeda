// Item HP / SP drains (bHPDrainRate, bSPDrainRate, bHPDrainValue, bSPDrainValue, bHpDrainValueRace, bSpDrainValueRace,
// bHPDrainValueClass, bSPDrainValueClass). Ported from rathena src/map/battle.cpp:2253-2267 (battle_calc_drain) and
// 6983-7047 (battle_drain) (commit 1c33058), GPL-3.0.
// Callers: battle_weapon_attack (battle.cpp:7757-7762, Combat.WeaponAttack) and skill_attack (skill.cpp:3261-3269).
// Left out: the drains of reflected damage (battle.cpp:5119, 5371, 7074), which need the reflect path to pass the damage.
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Battle;

public static class ItemDrain
{
    /// <summary>battle_calc_drain: per % of the damage with a rate / 1000 chance (always above 1000); at least 1 either way.</summary>
    public static int CalcDrain(long damage, int rate, int per, IRandom rnd)
    {
        long diff = 0;
        if (per != 0 && (rate > 1000 || rnd.Next(1000) < rate))
        {
            diff = damage * per / 100;
            if (diff == 0) diff = per > 0 ? 1 : -1;
        }
        return (int)Math.Clamp(diff, int.MinValue, int.MaxValue);
    }

    /// <summary>battle_drain: the HP / SP sd gains from rdamage (right hand) and ldamage (left hand) dealt to tbl.</summary>
    public static (int Hp, int Sp) Amount(BonusState b, long rdamage, long ldamage, int race, int cls, IRandom rnd)
    {
        var raceOk = race >= 0 && race < BonusDims.RcMax;
        var classOk = cls >= 0 && cls < BonusDims.ClassMax;
        if (!raceOk && !classOk) return (0, 0);
        int thp = 0, tsp = 0;
        for (var i = 0; i < 4; i++)
        {
            // first two iterations: right hand
            var wd = i < 2 ? b.RightWeapon : b.LeftWeapon;
            var damage = i < 2 ? rdamage : ldamage;
            if (damage <= 0) continue;
            int hp, sp;
            if (i == 1 || i == 3)
            {
                hp = (classOk ? wd.HpDrainClass[cls] : 0) + wd.HpDrainClass[BonusDims.ClassAll];
                hp += CalcDrain(damage, wd.HpDrainRateRate, wd.HpDrainRatePer, rnd);
                sp = (classOk ? wd.SpDrainClass[cls] : 0) + wd.SpDrainClass[BonusDims.ClassAll];
                sp += CalcDrain(damage, wd.SpDrainRateRate, wd.SpDrainRatePer, rnd);
            }
            else
            {
                hp = (raceOk ? wd.HpDrainRace[race] : 0) + wd.HpDrainRace[BonusDims.RcAll];
                sp = (raceOk ? wd.SpDrainRace[race] : 0) + wd.SpDrainRace[BonusDims.RcAll];
            }
            thp += hp;
            tsp += sp;
        }
        return (thp, tsp);
    }

    /// <summary>battle_drain for a hit sd made on tbl; left_cardfix_to_right drains the left hand from the right hand's damage too.</summary>
    public static void Apply(MapInstance map, Player sd, Unit tbl, long damage1, long damage2)
    {
        if (map.Data is not { } data) return;
        var t = Combat.Side(tbl);
        var cls = tbl is Mob m ? (int)m.Data.Class : 0; // status->class_
        var ldamage = data.Battle.Get("left_cardfix_to_right", 1) != 0 ? damage1 : damage2;
        var (hp, sp) = Amount(StatusCalcPort.BonusOf(sd), damage1, ldamage, t.Race, cls, map.Random);
        if (hp == 0 && sp == 0) return;
        SkillHelpers.Heal(map, sd, hp, sp, data.Battle.Get("show_hp_sp_drain", 0) != 0 ? 3 : 1);
    }
}

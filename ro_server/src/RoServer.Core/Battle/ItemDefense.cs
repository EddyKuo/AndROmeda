// The target's item bonuses that cut a hit after the damage formula: bNoWeaponDamage, bNoMagicDamage, bNoMiscDamage
// (the start of battle_calc_damage) and bAbsorbDmgMaxHP, bAbsorbDmgMaxHP2 (battle_absorb_damage). Ported from rathena
// src/map/battle.cpp:1685-1699 and 1225-1270 (commit 1c33058), GPL-3.0.
// Callers: WeaponAttack.CalcDamage and MagicAttack.CalcDamage (magic and misc); the ends of battle_calc_weapon_attack
// (5787), battle_calc_magic_attack (6277) and battle_calc_misc_attack (6697).
using RoServer.Core.Status;
using static RoServer.Core.Primitives.BattleFlags;

namespace RoServer.Core.Battle;

public static class ItemDefense
{
    /// <summary>"Special no damage states" of a player target: the % of the hit its no_*_damage bonuses take away.</summary>
    // Ported from rathena src/map/battle.cpp:1685-1699 (commit 1c33058), GPL-3.0
    public static long NoDamage(BattleUnit target, long damage, int flag)
    {
        if (target.Player is not { } p) return damage;
        var b = StatusCalcPort.BonusOf(p);
        if ((flag & BfWeapon) != 0 && b.NoWeaponDamage != 0) damage -= damage * b.NoWeaponDamage / 100;
        if ((flag & BfMagic) != 0 && b.NoMagicDamage != 0) damage -= damage * b.NoMagicDamage / 100;
        if ((flag & BfMisc) != 0 && b.NoMiscDamage != 0) damage -= damage * b.NoMiscDamage / 100;
        return damage;
    }

    /// <summary>
    /// battle_absorb_damage: a player's bAbsorbDmgMaxHP takes off what is above n% of its max HP, bAbsorbDmgMaxHP2 cuts the
    /// hit down to n% of its max HP. With both hands hit, the new total is split by the old share of the left hand.
    /// </summary>
    // Ported from rathena src/map/battle.cpp:1225-1270 (commit 1c33058), GPL-3.0
    public static (long Damage1, long Damage2) Absorb(BattleUnit target, long damage, long damage2)
    {
        if (damage == 0 && damage2 == 0) return (damage, damage2);
        if (target.Player is not { } p) return (damage, damage2);
        var b = StatusCalcPort.BonusOf(p);
        var dmgOri = damage + damage2;
        var dmgNew = dmgOri;
        var maxHp = target.Status.MaxHp;
        if (b.AbsorbDmgMaxHp != 0)
        {
            var hp = (int)((long)b.AbsorbDmgMaxHp * maxHp / 100);
            if (dmgOri > hp) dmgNew = dmgOri - hp;
        }
        if (b.AbsorbDmgMaxHp2 != 0)
        {
            var hp = (int)((long)b.AbsorbDmgMaxHp2 * maxHp / 100);
            if (dmgOri > hp) dmgNew = hp;
        }
        if (dmgOri == dmgNew) return (damage, damage2);
        if (damage2 == 0) return (dmgNew, damage2);
        if (damage == 0) return (damage, dmgNew);
        var d2 = dmgNew * damage2 / dmgOri / 100;
        if (d2 < 1) d2 = 1;
        return (dmgNew - d2, d2);
    }
}

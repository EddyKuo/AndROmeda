// Breaking and stripping equipment. Ported from rathena src/map/skill.cpp skill_break_equip 1944-2077 and
// skill_strip_equip 2087-2199 (commit 1c33058), GPL-3.0; the strip statuses' start checks (status_change_start
// 10372-10430: what is taken off, unstripable_equip) and the monster reductions (10968-10983), and pc_isequip's strip
// checks (src/map/pc.cpp:1942-1950).
// Used by Acid Terror / Demonstration (AlchemistSkills.cs), the Strip skills (RogueSkills.cs) and the Chemical
// Protections (SC_CP_*). Left out: SC__STRIPACCESSORY / SC_SHADOW_STRIP / SC_PROTECTSHADOWEQUIP (third jobs),
// SC_MELTDOWN (break_mob_equip bypass), the GS_DISARM / WL_EARTHSTRAIN / ST_FULLSTRIP / GC_WEAPONCRUSH rates;
// clif_equiplist is answered with the whole inventory list.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

/// <summary>The strip and chemical protection sc_type values (status.hpp).</summary>
public static class StripSc
{
    public const int StripWeapon = 68, StripShield = 69, StripArmor = 70, StripHelm = 71;
    public const int CpWeapon = 72, CpShield = 73, CpArmor = 74, CpHelm = 75;
}

public static class EquipBreak
{
    // pc.hpp EQP_* groups
    public const int EqpWeapon = (int)EquipPos.HandR, EqpShield = (int)EquipPos.HandL, EqpArmor = (int)EquipPos.Armor,
        EqpHelm = (int)(EquipPos.HeadLow | EquipPos.HeadTop | EquipPos.HeadMid), EqpAcc = (int)EquipPos.AccRL;

    // the break order of skill_break_equip and the strip order of skill_strip_equip
    private static readonly (int Where, int Atk, int Def)[] BreakList =
    [
        (EqpWeapon, StripSc.StripWeapon, StripSc.CpWeapon), (EqpArmor, StripSc.StripArmor, StripSc.CpArmor),
        (EqpShield, StripSc.StripShield, StripSc.CpShield), (EqpHelm, StripSc.StripHelm, StripSc.CpHelm),
    ];
    private static readonly (int Where, int Atk, int Def)[] StripList =
    [
        (EqpWeapon, StripSc.StripWeapon, StripSc.CpWeapon), (EqpShield, StripSc.StripShield, StripSc.CpShield),
        (EqpArmor, StripSc.StripArmor, StripSc.CpArmor), (EqpHelm, StripSc.StripHelm, StripSc.CpHelm),
    ];

    // W_FIST, W_1HAXE, W_2HAXE, W_MACE, W_2HMACE, W_STAFF, W_2HSTAFF, W_BOOK, W_HUUMA, W_DOUBLE_AA, W_DOUBLE_DA, W_DOUBLE_SA
    private static bool Unbreakable(int weapon) => weapon is 0 or 6 or 7 or 8 or 9 or 10 or 23 or 15 or 22 or 27 or 29 or 30;

    /// <summary>skill_break_equip: rate in 1/10000; flag a BCT_* telling enemy or own breaks. Returns the broken EQP bits.</summary>
    public static int Break(MapInstance map, Unit src, Unit bl, int where, int rate, int flag)
    {
        var data = map.Data!;
        if (data.Battle.Get("break_mob_equip", 0) == 0 && bl is not Player && !WhitesmithSkills.BreaksMobEquip(src)) return 0; // WS_MELTDOWN is exempt
        var sd = bl as Player;
        var sc = bl.Sc.Empty ? null : bl.Sc;
        if (sd is not null)
        {
            var b = sd.Status.Bonus;
            if (b.UnbreakableEquip != 0) where &= ~b.UnbreakableEquip;
            if (b.Unbreakable != 0) rate -= rate * b.Unbreakable / 100;
            if ((where & EqpWeapon) != 0 && Unbreakable(sd.Status.Weapon)) where &= ~EqpWeapon; // axes, maces, rods and books
        }
        if ((flag & SkillFlag.BctEnemy) != 0)
        {
            var r = data.Battle.Get("equip_skill_break_rate", 100);
            if (r != 100) rate = rate * r / 100;
        }
        else if ((flag & (SkillFlag.BctParty | SkillFlag.BctSelf)) != 0)
        {
            var r = data.Battle.Get("equip_self_break_rate", 100);
            if (r != 100) rate = rate * r / 100;
        }
        foreach (var (w, atk, def) in BreakList)
        {
            if ((where & w) == 0) continue;
            if (sc is not null && sc.Has(def)) where &= ~w;
            else if (map.Random.Next(10000) >= rate) where &= ~w;
            else if (sd is null) // cause strip effect
                StatusChange.ScStart1(map, src, bl, atk, 100, 0, UnitSkill.Time(map, data.StatusChanges.Get(atk)?.Skill ?? 0, 1));
        }
        if (where == 0 || sd is null) return where;
        foreach (var it in sd.Inventory.Where(i => i.Equip != 0 && i.Attribute != 1).ToList())
        {
            if (data.Items.Get(it.NameId) is not { } d) continue;
            var pos = (EquipPos)it.Equip;
            var hit = false;
            if ((pos & EquipPos.HeadTop) != 0) hit = (where & EqpHelm) != 0;
            else if ((pos & EquipPos.Armor) != 0) hit = (where & EqpArmor) != 0;
            else if ((pos & EquipPos.Arms) != 0)
                hit = ((where & EqpWeapon) != 0 && d.Type == ItemType.Weapon) || ((where & EqpShield) != 0 && d.Type == ItemType.Armor);
            else if ((pos & EquipPos.Shoes) != 0) hit = (where & (int)EquipPos.Shoes) != 0;
            else if ((pos & EquipPos.Garment) != 0) hit = (where & (int)EquipPos.Garment) != 0;
            else if ((pos & EquipPos.AccL) != 0) hit = (where & (int)EquipPos.AccL) != 0;
            else if ((pos & EquipPos.AccR) != 0) hit = (where & (int)EquipPos.AccR) != 0;
            if (!hit) continue;
            it.Attribute = 1;
            InventoryOps.Unequip(sd, data, it);
        }
        World.EnterSequence.SendInventory(sd, data.Items); // clif_equiplist
        return where;
    }

    /// <summary>skill_strip_equip for the Rogue strips: the chance, the duration and the statuses. True when something came off.</summary>
    public static bool Strip(MapInstance map, Unit src, Unit target, int skillId, int lv)
    {
        var tsc = target.Sc;
        var sstatus = Combat.StatusOf(src);
        var tstatus = Combat.StatusOf(target);
        int rate, mod = 100;
        switch (skillId)
        {
            case SkillIds.RG_STRIPWEAPON or SkillIds.RG_STRIPARMOR or SkillIds.RG_STRIPSHIELD or SkillIds.RG_STRIPHELM
                or GuillotineCrossSkills.GC_WEAPONCRUSH:
                rate = 50 * (lv + 1) + 2 * (sstatus.Dex - tstatus.Dex);
                mod = 1000;
                break;
            case StalkerSkills.ST_FULLSTRIP: // skill.cpp:2103-2110
            {
                var minRate = 50 + 20 * lv;
                rate = Math.Max(minRate, minRate + 2 * (sstatus.Dex - tstatus.Dex));
                mod = 1000;
                break;
            }
            default:
                return false;
        }
        if (map.Random.Next(mod) >= rate) return false;
        long time = UnitSkill.Time(map, skillId, lv);
        if (target is Player) time += Math.Max(1, lv + 500 * (sstatus.Dex - tstatus.Dex));
        else
        {
            time += 15000;
            time += Math.Max(1, lv + 500 * (sstatus.Dex - tstatus.Dex));
        }
        var location = skillId switch
        {
            SkillIds.RG_STRIPWEAPON or GuillotineCrossSkills.GC_WEAPONCRUSH => EqpWeapon,
            SkillIds.RG_STRIPARMOR => EqpArmor,
            SkillIds.RG_STRIPSHIELD => EqpShield,
            StalkerSkills.ST_FULLSTRIP => EqpWeapon | EqpShield | EqpArmor | EqpHelm, // skill.cpp:2179-2181
            _ => EqpHelm,
        };
        foreach (var (w, _, def) in StripList)
            if ((location & w) != 0 && tsc.Has(def)) location &= ~w;
        if (location == 0) return false;
        foreach (var (w, atk, _) in StripList)
            if ((location & w) != 0 && !StatusChange.ScStart1(map, src, target, atk, 100, lv, time)) location &= ~w;
        return location != 0;
    }

    /// <summary>
    /// status_change_start's strip cases (status.cpp:10372-10430): a player loses the piece (or the status fails when
    /// there is none or it is unstripable); val2 1 (Brandish Spear / Grand Cross) only lowers the stat. Null = go on,
    /// false = fail, true = done without the status (tick 1).
    /// </summary>
    public static bool? CheckStart(MapInstance map, Unit bl, int type, ref int val2, long tick, ScStart flag)
    {
        if (type is not (StripSc.StripWeapon or StripSc.StripShield or StripSc.StripArmor or StripSc.StripHelm)) return null;
        if (type is StripSc.StripWeapon or StripSc.StripShield && val2 == 1) { val2 = 0; return null; }
        if (bl is Player sd && (flag & ScStart.Loaded) == 0)
        {
            var data = map.Data!;
            var b = sd.Status.Bonus;
            switch (type)
            {
                case StripSc.StripWeapon:
                {
                    if ((b.UnstripableEquip & EqpWeapon) != 0) return false;
                    var any = false;
                    foreach (var pos in new[] { EquipPos.HandL, EquipPos.HandR })
                        if (sd.EquippedAt(pos) is { } it && data.Items.Get(it.NameId)?.Type == ItemType.Weapon)
                        {
                            any = true;
                            InventoryOps.Unequip(sd, data, it);
                        }
                    if (!any) return false;
                    break;
                }
                case StripSc.StripShield:
                {
                    if ((b.UnstripableEquip & EqpShield) != 0) return false;
                    if (sd.EquippedAt(EquipPos.HandL) is not { } it || data.Items.Get(it.NameId)?.Type != ItemType.Armor) return false;
                    InventoryOps.Unequip(sd, data, it);
                    break;
                }
                case StripSc.StripArmor:
                {
                    if ((b.UnstripableEquip & EqpArmor) != 0) return false;
                    if (sd.EquippedAt(EquipPos.Armor) is not { } it) return false;
                    InventoryOps.Unequip(sd, data, it);
                    break;
                }
                case StripSc.StripHelm:
                {
                    if ((b.UnstripableEquip & EqpHelm) != 0) return false;
                    if (sd.EquippedAt(EquipPos.HeadTop) is not { } it) return false;
                    InventoryOps.Unequip(sd, data, it);
                    break;
                }
            }
        }
        if (tick == 1) return true; // minimal duration: only strip without causing the SC
        return null;
    }

    /// <summary>status.cpp:10968-10983: on monsters val2 is the reduction (Watk 25%, Def 15%, Vit 40%, Int 40%).</summary>
    public static void StartValues(Unit bl, int type, ref int val2)
    {
        if (bl is Player) return;
        val2 = type switch
        {
            StripSc.StripWeapon => 25,
            StripSc.StripShield => 15,
            StripSc.StripArmor => 40,
            StripSc.StripHelm => 40,
            _ => val2,
        };
    }

    /// <summary>pc_isequip's strip checks (pc.cpp:1942-1950): false when a strip status forbids wearing the item.</summary>
    public static bool CanWear(Player sd, ItemData d)
    {
        var sc = sd.Sc;
        if (sc.Empty) return true;
        var loc = (int)d.Locations;
        if ((loc & (int)EquipPos.Arms) != 0 && d.Type == ItemType.Weapon && sc.Has(StripSc.StripWeapon)) return false;
        if ((loc & EqpShield) != 0 && d.Type == ItemType.Armor && sc.Has(StripSc.StripShield)) return false;
        if ((loc & EqpArmor) != 0 && sc.Has(StripSc.StripArmor)) return false;
        if ((loc & (int)EquipPos.HeadTop) != 0 && sc.Has(StripSc.StripHelm)) return false;
        if ((loc & (int)EquipPos.AccRL) != 0 && sc.Has(ShadowChaserSc.StripAccessory)) return false; // pc.cpp:1951
        if (!AbyssChaserSkills.CanWear(sd, d)) return false; // SC_SHADOW_STRIP (pc.cpp:1955)
        return true;
    }
}

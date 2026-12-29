// Arrows and other ammunition: what a bow attack or an ammo skill needs, and taking one per shot.
// Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/battle.cpp battle_weapon_attack 7161-7205 (the ammo check of a normal attack) and 7382-7383,
//     battle_consume_ammo 2645-2669 (arrow_decrement);
//   src/map/skill.cpp skill_get_requirement 9844-9853 (ammo type and amount, skill_isammotype 8143-8155),
//     skill_check_condition_castbegin 8345 (sd->state.arrow_atk), skill_check_condition_castend 9506-9546,
//     skill_castend_damage_id 4255-4262, skill_castend_nodamage_id 4612-4618, skill_castend_pos2 5452-5458;
//   src/map/clif.cpp clif_arrow_fail 4228-4235 (ZC_ACTION_FAILURE).
//   The 2016 kRO extra ammo: WM_SEVERE_RAINSTORM, RL_FIREDANCE, RL_R_TRIP and RL_FIRE_RAIN need one more ammo worn than they
//   use (skill.cpp:9508-9520, 9524; only checked, not taken).
// Too few arrows for a skill: msg 381 in red (skill.cpp:9534-9539, NeedsMoreAmmo).
// The extra arrows of SC_FEARBREEZE: Skills/RangerSkills.cs.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

public static class Ammo
{
    public const ushort ArrowFailNoAmmo = 0; // ARROWFAIL_NO_AMMO
    private static readonly string[] Guns = ["Bullet", "Grenade", "Shell"];

    /// <summary>The worn ammo (sd->equip_index[EQI_AMMO]).</summary>
    public static InventoryItem? Equipped(Player p) => p.EquippedAt(EquipPos.Ammo);

    private static bool UsesAmmo(Player p) => p.Status.Weapon == WBow || (p.Status.Weapon >= WRevolver && p.Status.Weapon <= WGrenade);

    /// <summary>clif_arrow_fail.</summary>
    public static void ArrowFail(Player p, ushort type = ArrowFailNoAmmo) => p.Send(new ZcActionFailure { Type = type });

    /// <summary>
    /// battle_weapon_attack's check: a bow (or gun) needs the right ammo worn. Sets the arrow state; false = no attack.
    /// </summary>
    public static bool CheckAttack(MapInstance map, Player sd)
    {
        sd.SkillState.ArrowAtk = UsesAmmo(sd);
        if (!sd.SkillState.ArrowAtk) return true;
        var ammo = Equipped(sd);
        if (ammo is null)
        {
            if (sd.Status.WeaponType1 > WKatar && sd.Status.WeaponType1 < WHuuma) UnitSkill.Fail(sd, 0, SkillFail.NeedMoreBullet);
            else ArrowFail(sd);
            return false;
        }
        if (map.Data!.Items.Get(ammo.NameId) is { } d)
        {
            var sub = d.SubType ?? "";
            if (sd.Status.Weapon == WBow)
            {
                if (!sub.Equals("Arrow", StringComparison.OrdinalIgnoreCase)) { ArrowFail(sd); return false; }
            }
            else if (!sub.Equals("Bullet", StringComparison.OrdinalIgnoreCase)) // RENEWAL: grenade launchers use bullets too
            {
                UnitSkill.Fail(sd, 0, SkillFail.NeedMoreBullet);
                return false;
            }
        }
        return true;
    }

    /// <summary>The ammo part of skill_get_requirement: the allowed ammo types (empty = none) and the amount.</summary>
    public static (IReadOnlySet<string> Types, int Qty) Requirement(MapInstance map, Player p, SkillData s, int lv)
    {
        if (p.SkillState.SkillItem == s.Id && !p.SkillState.SkillItemKeepRequirement) return (Empty, 0);
        var qty = s.Require.AmmoQty[Math.Clamp(lv, 1, SkillData.MaxSkillLevel) - 1];
        qty += ExpandedJobHooks.ExtraAmmo(p, s.Id); // NW_MAGAZINE_FOR_ONE with a gatling gun (skill.cpp:9845-9846)
        IReadOnlySet<string> types = qty != 0 ? s.Require.Ammo : Empty;
        if (types.Count == 0 && IsAmmoType(map, p, s))
            return (All, 1); // assume this skill is using the weapon, therefore it requires arrows
        return (types, qty);
    }

    private static readonly HashSet<string> Empty = [];
    private static readonly HashSet<string> All = new(["Arrow", "Dagger", "Bullet", "Shell", "Grenade", "Shuriken", "Kunai", "Cannonball", "ThrowWeapon"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>skill_isammotype: only with arrow_decrement 2, a weapon skill of a bow or gun.</summary>
    private static bool IsAmmoType(MapInstance map, Player p, SkillData s) =>
        map.Data!.Battle.Get("arrow_decrement", 1) == 2 && UsesAmmo(p) && s.Id != 1009 /* HT_PHANTASMIC */
        && s.SkillType == 1 /* BF_WEAPON */ && !s.Nk.Contains("NoDamage") && s.Require.SpiritBall[0] == 0;

    /// <summary>skill_check_condition_castend's ammo check.</summary>
    public static bool CheckSkill(MapInstance map, Player sd, SkillData s, int lv)
    {
        var (types, qty) = Requirement(map, sd, s, lv);
        if (types.Count == 0) return true;
        var ammo = Equipped(sd);
        if (ammo is null || map.Data!.Items.Get(ammo.NameId) is not { } d) { ArrowFail(sd); return false; }
        if (ammo.Amount < qty + ExtraAmmoCheck(s.Id))
        {
            if (types.Overlaps(Guns)) { UnitSkill.Fail(sd, s.Id, SkillFail.NeedMoreBullet); return false; }
            if (types.Contains("Kunai")) { UnitSkill.Fail(sd, s.Id, SkillFail.NeedEquipmentKunai); return false; }
            NeedsMoreAmmo(map, sd, s, qty, d);
            return false;
        }
        if (!types.Contains(d.SubType ?? "")) { ArrowFail(sd); return false; } // wrong ammo type
        return true;
    }

    /// <summary>
    /// skill_check_condition_castend (skill.cpp:9534-9539): too few arrows (or other non-gun, non-kunai ammo) for the skill
    /// sends msg 381 "Skill Failed. [%s] requires %dx %s." in red to the player alone, with the skill's description, the
    /// required amount and the worn ammo's English name (clif_messagecolor, COLOR_RED).
    /// </summary>
    // Ported from rathena src/map/skill.cpp:9534-9539 (commit 1c33058), GPL-3.0
    private static void NeedsMoreAmmo(MapInstance map, Player sd, SkillData s, int qty, ItemData ammo)
    {
        var text = map.Data!.Messages.Format(381, s.Description, qty, ammo.Name);
        if (text.Length > 99) text = text[..99]; // char e_msg[100]
        sd.Send(ScriptUnits.MessagePacket(sd, System.Text.Encoding.Latin1.GetBytes(text), true, 0xFF0000));
    }

    /// <summary>skill_check_condition_castend RENEWAL extra_ammo (skill.cpp:9508-9520).</summary>
    private static int ExtraAmmoCheck(int skillId) => skillId is MinstrelSkills.WM_SEVERE_RAINSTORM or RebellionSkills.RL_FIREDANCE
        or RebellionSkills.RL_R_TRIP or RebellionSkills.RL_FIRE_RAIN ? 1 : 0;

    /// <summary>battle_consume_ammo: one (or the skill's AmmoAmount) of the worn ammo.</summary>
    public static void Consume(MapInstance map, Player sd, int skillId, int lv)
    {
        var data = map.Data!;
        if (data.Battle.Get("arrow_decrement", 1) == 0) return;
        var qty = 1;
        if (skillId != 0 && data.Skills.Get(skillId) is { } s)
        {
            qty = s.Require.AmmoQty[Math.Clamp(lv, 1, SkillData.MaxSkillLevel) - 1];
            if (qty == 0) qty = 1;
            qty += ExpandedJobHooks.ExtraAmmo(sd, skillId); // battle.cpp:2660-2662
        }
        if (Equipped(sd) is { } ammo) InventoryOps.Delete(sd, data, ammo.Index, Math.Min(qty, ammo.Amount), reason: 1); // pc_delitem(..., 0, 1, ...): DELITEM_SKILLUSE (battle.cpp:2666)
        sd.SkillState.ArrowAtk = false;
    }
}

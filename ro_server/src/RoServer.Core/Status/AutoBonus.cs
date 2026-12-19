// Item autobonus: autobonus (on attack), autobonus2 (when hit), autobonus3 (on skill use). A trigger runs the entry's
// other script once and keeps its bonus script in every status calculation for the duration. Ported from rathena
// (commit 1c33058), GPL-3.0:
//   src/map/pc.hpp:339-348 (struct s_autobonus), 617 (sd->autobonus, autobonus2, autobonus3);
//   src/map/pc.cpp:3349-3364 (~s_autobonus), 3378-3420 (pc_addautobonus), 3429-3457 (pc_delautobonus),
//     3466-3486 (pc_exeautobonus), 3491-3507 (pc_endautobonus), 12289-12317 (pc_deleteautobonus on unequip);
//   src/map/script.cpp:4587-4606 (script_run_autobonus), 10128-10250 (buildin_autobonus, autobonus2, autobonus3);
//   src/map/status.cpp:3894-3896 (pc_delautobonus(restore) before the equipment scripts);
//   src/map/skill.cpp:1655-1669 (autobonus3 in skill_onskillusage), 1865-1916 (autobonus and autobonus2 in
//     skill_counter_additional_effect);
//   src/map/unit.cpp:3936-3938 (unit_free: pc_delautobonus without restore).
// The lists live with the Player (not with one status calculation), like map_session_data. StatusCalcPort runs the
// active bonus scripts; Skills/ItemAutoEffects.cs calls the triggers; Items/InventoryOps.Unequip removes the entries of
// the item; the Host frees them at logout.
// Combos (Status/ItemCombos.cs) pass current_equip_combo_pos as pos, so their entries stay while all the combo's
// positions are worn and run without an item (script_run_autobonus finds no item at exactly pos).
// Pet autobonus (petautobonus, petautobonus2, petautobonus3 in a pet_db Script), ported from rathena
// src/map/pet.cpp:2367-2410 (pet_addautobonus), 2418-2435 (pet_delautobonus), 2443-2453 (pet_exeautobonus),
// 2458-2475 (pet_endautobonus); script.cpp:10252-10340 (buildin_petautobonus, petautobonus3); status.cpp:3898-3902;
// skill.cpp:1671-1683, 1883-1897, 1918-1932 (the triggers); unit.cpp:4046-4048 (unit_free BL_PET). The lists live with
// the pet (pd->autobonus).
using System.Runtime.CompilerServices;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;

namespace RoServer.Core.Status;

/// <summary>Which list an autobonus goes to: autobonus, autobonus2 or autobonus3.</summary>
public enum AutoBonusKind { Attack = 1, WhenHit = 2, OnSkill = 3 }

/// <summary>struct s_autobonus.</summary>
public sealed class AutoBonusEntry
{
    public required string BonusScript { get; init; }
    public string? OtherScript { get; init; }
    /// <summary>Chance in 1/1000, capped to -10000..10000.</summary>
    public int Rate { get; init; }
    /// <summary>The battle flag (autobonus, autobonus2) or the skill id (autobonus3).</summary>
    public int AtkType { get; init; }
    public long Duration { get; init; }
    /// <summary>The equip positions of the item (or combo) the bonus came from.</summary>
    public uint Pos { get; init; }
    /// <summary>The bonus script as an item for StatusCalcPort; the other script likewise.</summary>
    internal ItemData BonusItem { get; init; } = null!;
    internal ItemData? OtherItem { get; init; }
    /// <summary>autobonus->active: the end timer while the bonus runs.</summary>
    internal TimerHandle? Active { get; set; }
    public bool IsActive => Active is { IsCancelled: false };
}

public static class AutoBonus
{
    /// <summary>MAX_PC_BONUS (pc.hpp:38).</summary>
    public const int MaxPcBonus = 50;
    // battle.hpp e_battle_flag
    private const int BfWeaponMask = 0xf, BfRangeMask = 0xf0, BfSkillMask = 0xf00;

    private sealed class Lists
    {
        public readonly List<AutoBonusEntry> Attack = [], WhenHit = [], OnSkill = [];
        public List<AutoBonusEntry> Of(AutoBonusKind k) => k switch { AutoBonusKind.WhenHit => WhenHit, AutoBonusKind.OnSkill => OnSkill, _ => Attack };
    }

    private static readonly ConditionalWeakTable<Player, Lists> All = new();
    private static readonly ConditionalWeakTable<Pet, Lists> PetAll = new();

    private static Lists Of(Player p) => All.GetValue(p, _ => new Lists());

    /// <summary>The entries of one list (a copy).</summary>
    public static IReadOnlyList<AutoBonusEntry> Entries(Player p, AutoBonusKind kind)
    {
        if (!All.TryGetValue(p, out var l)) return [];
        var list = l.Of(kind);
        lock (list) return [.. list];
    }

    /// <summary>
    /// pc_addautobonus: false when the same script already came from the same position, or the list is full.
    /// <paramref name="flag"/> is the battle flag (filled in as rathena does) or, for <see cref="AutoBonusKind.OnSkill"/>, the skill id.
    /// </summary>
    // Ported from rathena src/map/pc.cpp:3378-3420 (commit 1c33058), GPL-3.0
    public static bool Add(Player p, AutoBonusKind kind, string script, int rate, long duration, int flag, string? otherScript, uint pos)
    {
        var list = Of(p).Of(kind);
        lock (list)
        {
            // Check if the same bonus already exists: compare based on position and bonus script
            foreach (var e in list)
                if (e.Pos == pos && string.Equals(e.BonusScript, script, StringComparison.Ordinal)) return false;
            if (list.Count == MaxPcBonus) return false; // ShowWarning: reached max number of autobonus per character
            if (kind != AutoBonusKind.OnSkill)
            {
                if ((flag & BfRangeMask) == 0) flag |= BfShort | BfLong; // No range defined? Use both.
                if ((flag & BfWeaponMask) == 0) flag |= BfWeapon; // No attack type defined? Use weapon.
                if ((flag & BfSkillMask) == 0)
                {
                    if ((flag & (BfMagic | BfMisc)) != 0) flag |= BfSkill; // These two would never trigger without BF_SKILL
                    if ((flag & BfWeapon) != 0) flag |= BfNormal | BfSkill;
                }
                flag &= 0xffff; // uint16 atk_type
            }
            list.Add(new AutoBonusEntry
            {
                BonusScript = script,
                OtherScript = otherScript,
                Rate = Math.Clamp(rate, -10000, 10000),
                AtkType = flag,
                Duration = duration,
                Pos = pos,
                BonusItem = ScriptItem(script),
                OtherItem = otherScript is null ? null : ScriptItem(otherScript),
            });
        }
        return true;
    }

    private static ItemData ScriptItem(string script) => new() { Id = 0, AegisName = "", Name = "autobonus", Script = script };

    /// <summary>The equip bits of every worn item (equip_pos_idx in pc_delautobonus / pc_exeautobonus).</summary>
    private static uint EquippedPositions(InventoryItem?[] eqIndex)
    {
        uint idx = 0;
        foreach (var it in eqIndex)
            if (it is not null) idx |= it.Equip;
        return idx;
    }

    /// <summary>script_run_autobonus: the item at current_equip_item_index, the one worn exactly at pos (null for a combo).</summary>
    // Ported from rathena src/map/script.cpp:4587-4606 (commit 1c33058), GPL-3.0
    private static InventoryItem? ItemAt(InventoryItem?[] eqIndex, uint pos)
    {
        foreach (var it in eqIndex)
            if (it is not null && it.Equip == pos) return it;
        return null;
    }

    /// <summary>
    /// pc_delautobonus(sd, list, true) for the three lists at the start of status_calc_pc: the bonus script of each active
    /// entry runs (through <paramref name="run"/>) while its items are still worn. Once an entry's items are gone, rathena
    /// stops restoring: that entry and every one after it in the list are removed.
    /// </summary>
    // Ported from rathena src/map/pc.cpp:3429-3457 and src/map/status.cpp:3894-3896 (commit 1c33058), GPL-3.0
    internal static void Restore(Player p, InventoryItem?[] eqIndex, Action<ItemData, InventoryItem?> run)
    {
        if (!All.TryGetValue(p, out var l)) return;
        foreach (var list in new[] { l.Attack, l.WhenHit, l.OnSkill })
        {
            List<AutoBonusEntry> copy;
            lock (list) copy = [.. list];
            var restore = true;
            foreach (var b in copy)
            {
                if (b.IsActive && restore)
                {
                    // Create a list of all equipped positions to see if all items needed for the autobonus are still present [Playtester]
                    if ((EquippedPositions(eqIndex) & b.Pos) == b.Pos) run(b.BonusItem, ItemAt(eqIndex, b.Pos));
                    else restore = false; // Not all required items equipped anymore
                }
                if (restore) continue;
                b.Active?.Cancel(); // ~s_autobonus: delete_timer
                lock (list) list.Remove(b);
            }
        }
    }

    /// <summary>pc_deleteautobonus for the three lists: an item comes off, the entries whose positions it covers go.</summary>
    // Ported from rathena src/map/pc.cpp:12289-12317 (commit 1c33058), GPL-3.0
    public static void Unequipped(Player p, uint position)
    {
        if (!All.TryGetValue(p, out var l)) return;
        foreach (var list in new[] { l.Attack, l.WhenHit, l.OnSkill })
            lock (list)
                list.RemoveAll(b =>
                {
                    if ((b.Pos & position) != b.Pos) return false;
                    b.Active?.Cancel();
                    return true;
                });
    }

    /// <summary>unit_free: pc_delautobonus without restore for the three lists (the timers stop with them).</summary>
    // Ported from rathena src/map/unit.cpp:3936-3938 (commit 1c33058), GPL-3.0
    public static void Free(Player p)
    {
        if (!All.TryGetValue(p, out var l)) return;
        foreach (var list in new[] { l.Attack, l.WhenHit, l.OnSkill })
            lock (list)
            {
                foreach (var b in list) b.Active?.Cancel();
                list.Clear();
            }
    }

    private static bool Triggers(int atkType, int attackType) =>
        (atkType & attackType & BfWeaponMask) != 0 && (atkType & attackType & BfRangeMask) != 0 && (atkType & attackType & BfSkillMask) != 0;

    /// <summary>"Check for player autobonuses when attacking" (skill_counter_additional_effect): sd's autobonus list.</summary>
    // Ported from rathena src/map/skill.cpp:1865-1881 (commit 1c33058), GPL-3.0
    public static void OnAttack(MapInstance map, Player sd, int attackType)
    {
        foreach (var it in Entries(sd, AutoBonusKind.Attack))
        {
            if (map.Random.Between(0, 1000) >= it.Rate) continue;
            if (!Triggers(it.AtkType, attackType)) continue; // one or more trigger conditions were not fulfilled
            Exe(map, sd, it);
        }
        PetTriggers(map, sd, AutoBonusKind.Attack, attackType); // Pet (skill.cpp:1883-1897)
    }

    /// <summary>
    /// "Check for player autobonuses when attacked": dstsd's autobonus2 list. The caller checks that dstsd is alive and
    /// that the skill deals damage.
    /// </summary>
    // Ported from rathena src/map/skill.cpp:1900-1916 (commit 1c33058), GPL-3.0
    public static void OnHit(MapInstance map, Player dstsd, int attackType)
    {
        foreach (var it in Entries(dstsd, AutoBonusKind.WhenHit))
        {
            if (map.Random.Between(0, 1000) >= it.Rate) continue;
            if (!Triggers(it.AtkType, attackType)) continue;
            Exe(map, dstsd, it);
        }
        PetTriggers(map, dstsd, AutoBonusKind.WhenHit, attackType); // Pet (skill.cpp:1918-1932)
    }

    /// <summary>"Check for player autobonuses when being attacked by skill_id" (skill_onskillusage): sd's autobonus3 list.</summary>
    // Ported from rathena src/map/skill.cpp:1655-1669 (commit 1c33058), GPL-3.0
    public static void OnSkill(MapInstance map, Player sd, int skillId)
    {
        foreach (var it in Entries(sd, AutoBonusKind.OnSkill))
        {
            if (map.Random.Between(0, 1000) >= it.Rate) continue;
            if (it.AtkType != skillId) continue;
            Exe(map, sd, it);
        }
        if (Units.PetPort.PetOf(sd) is { } pd) // Pet (skill.cpp:1671-1683)
            foreach (var it in PetEntries(pd, AutoBonusKind.OnSkill))
            {
                if (map.Random.Between(0, 1000) >= it.Rate) continue;
                if (it.AtkType != skillId) continue;
                ExePet(map, sd, it);
            }
    }

    /// <summary>
    /// pc_exeautobonus: the other script runs (when the items are still worn), the end timer (re)starts and the status is
    /// calculated again, so the bonus script now applies.
    /// </summary>
    // Ported from rathena src/map/pc.cpp:3466-3486 (commit 1c33058), GPL-3.0
    public static void Exe(MapInstance map, Player sd, AutoBonusEntry autobonus)
    {
        if (map.Data is not { } data) return;
        autobonus.Active?.Cancel();
        if (autobonus.OtherItem is { } other && data.Status.Scripts is { } runner)
        {
            var eqIndex = EquipSlots.Index(sd);
            if ((EquippedPositions(eqIndex) & autobonus.Pos) == autobonus.Pos)
                runner.Run(new ItemScriptCall(sd, other, ItemScriptKind.Bonus, ItemAt(eqIndex, autobonus.Pos)));
        }
        autobonus.Active = Arm(map, sd, data, autobonus);
        StatusNotify.Recalc(sd, data); // status_calc_pc(sd, SCO_FORCE)
    }

    /// <summary>pc_endautobonus: the entry is no longer active and the status is calculated again (on the player's map).</summary>
    // Ported from rathena src/map/pc.cpp:3491-3507 (commit 1c33058), GPL-3.0
    private static TimerHandle Arm(MapInstance map, Player sd, GameData data, AutoBonusEntry e)
    {
        TimerHandle? handle = null;
        handle = map.Actor.AddTimer(map.Now + e.Duration, _ =>
        {
            if (e.Active == handle) e.Active = null;
            if (sd.Map is not { } m) return; // map_id2sd: the player is gone
            if (m == map) StatusNotify.Recalc(sd, data);
            else m.Actor.Post(() => { if (sd.Map == m) StatusNotify.Recalc(sd, data); });
        });
        return handle;
    }

    // ------------------------------------------------------------------ pet autobonus (pd->autobonus, autobonus2, autobonus3)

    /// <summary>The entries of one of the pet's lists (a copy).</summary>
    public static IReadOnlyList<AutoBonusEntry> PetEntries(Pet pd, AutoBonusKind kind)
    {
        if (!PetAll.TryGetValue(pd, out var l)) return [];
        var list = l.Of(kind);
        lock (list) return [.. list];
    }

    /// <summary>pet_addautobonus: false when the same bonus script is already in the list, or the list is full.</summary>
    // Ported from rathena src/map/pet.cpp:2367-2410 (commit 1c33058), GPL-3.0
    public static bool AddPet(Pet pd, AutoBonusKind kind, string script, int rate, long duration, int flag, string? otherScript)
    {
        var list = PetAll.GetValue(pd, _ => new Lists()).Of(kind);
        lock (list)
        {
            foreach (var e in list)
                if (string.Equals(e.BonusScript, script, StringComparison.Ordinal)) return false; // Compare based on bonus script
            if (list.Count == MaxPcBonus) return false; // "Reached max (%d) number of petautobonus per pet!"
            if (kind != AutoBonusKind.OnSkill)
            {
                if ((flag & BfRangeMask) == 0) flag |= BfShort | BfLong; // No range defined? Use both.
                if ((flag & BfWeaponMask) == 0) flag |= BfWeapon; // No attack type defined? Use weapon.
                if ((flag & BfSkillMask) == 0)
                {
                    if ((flag & (BfMagic | BfMisc)) != 0) flag |= BfSkill; // These two would never trigger without BF_SKILL
                    if ((flag & BfWeapon) != 0) flag |= BfNormal | BfSkill;
                }
                flag &= 0xffff; // uint16 flag
            }
            list.Add(new AutoBonusEntry
            {
                BonusScript = script,
                OtherScript = string.IsNullOrEmpty(otherScript) ? null : otherScript,
                Rate = Math.Clamp(rate, -10000, 10000),
                AtkType = flag,
                Duration = duration,
                BonusItem = ScriptItem(script),
                OtherItem = string.IsNullOrEmpty(otherScript) ? null : ScriptItem(otherScript),
            });
        }
        return true;
    }

    /// <summary>pet_delautobonus(sd, list, true) at the start of status_calc_pc: the bonus scripts of the running entries.</summary>
    // Ported from rathena src/map/pet.cpp:2418-2435 and src/map/status.cpp:3898-3902 (commit 1c33058), GPL-3.0
    internal static void RestorePet(Pet? pd, Action<ItemData> run)
    {
        if (pd is null || !PetAll.TryGetValue(pd, out var l)) return;
        foreach (var list in new[] { l.Attack, l.WhenHit, l.OnSkill })
        {
            List<AutoBonusEntry> copy;
            lock (list) copy = [.. list];
            foreach (var b in copy)
                if (b.IsActive) run(b.BonusItem);
        }
    }

    /// <summary>unit_free BL_PET: pet_delautobonus without restore for the pet's three lists.</summary>
    // Ported from rathena src/map/unit.cpp:4046-4048 (commit 1c33058), GPL-3.0
    public static void FreePet(Pet pd)
    {
        if (!PetAll.TryGetValue(pd, out var l)) return;
        foreach (var list in new[] { l.Attack, l.WhenHit, l.OnSkill })
            lock (list)
            {
                foreach (var b in list) b.Active?.Cancel();
                list.Clear();
            }
    }

    /// <summary>The pet part of the attack (skill.cpp:1883-1897) and attacked (1918-1932) checks.</summary>
    private static void PetTriggers(MapInstance map, Player sd, AutoBonusKind kind, int attackType)
    {
        if (Units.PetPort.PetOf(sd) is not { } pd) return;
        foreach (var it in PetEntries(pd, kind))
        {
            if (map.Random.Between(0, 1000) >= it.Rate) continue;
            if (!Triggers(it.AtkType, attackType)) continue; // one or more trigger conditions were not fulfilled
            ExePet(map, sd, it);
        }
    }

    /// <summary>pet_exeautobonus: the other script runs, the end timer (re)starts and the status is calculated again.</summary>
    // Ported from rathena src/map/pet.cpp:2443-2475 (commit 1c33058), GPL-3.0
    public static void ExePet(MapInstance map, Player sd, AutoBonusEntry autobonus)
    {
        if (map.Data is not { } data) return;
        autobonus.Active?.Cancel();
        if (autobonus.OtherItem is { } other && data.Status.Scripts is { } runner)
            runner.Run(new ItemScriptCall(sd, other, ItemScriptKind.Bonus, null));
        autobonus.Active = Arm(map, sd, data, autobonus);
        StatusNotify.Recalc(sd, data); // status_calc_pc(&sd, SCO_FORCE)
    }
}

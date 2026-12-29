// Using an item from the inventory and what consumable scripts do to the player.
// Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/clif.cpp: clif_parse_UseItem 12079-12102, clif_useitemack 4467-4497 (ZC_USE_ITEM_ACK2);
//   src/map/pc.cpp: pc_isUseitem 6276-6440, pc_useitem 6450-6560, pc_itemheal 10695-10785,
//     pc_percentheal 10792-10822, pc_randomwarp 7208-7227; potion_flag 2 (pc.cpp:6541-6542, 10700-10705, 10727-10729:
//     a potion made by a top 10 Alchemist heals 50% more, HP twice that again with SL_ROGUE; Social/Fame.cs);
//   src/map/status.cpp: status_percent_change 1905-1970; status.hpp status_percent_heal/damage 3546-3554.
//
// Left out: the mail and progress-bar busy checks; the party checks of a Giant Fly Wing (IG_GIANT_FLY_WING);
// itemdb_isNoEquip; MF_NOPETCAPTURE; the seconds left of a cooldown kept by a status (clif_msg_value, ZC_MSG_VALUE is not
// in protocol/packets.yaml; the item is refused without the line); item cooldowns are forgotten at a logout (rathena
// keeps them in item_cds); idle time.
// itemskill goes through the skill system (Skills/SkillItems.cs); pc_useitem keeps sd->itemid / itemindex for it.
// pc_randomwarp does not avoid OnTouch NPC areas (teleport_on_portal).
using System.Runtime.CompilerServices;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Items;

public static class ItemUse
{
    public const int SkillAlTeleport = 26, SkillSmRecovery = 4, SkillMgSrecovery = 9, SkillAmLearningPotion = 227; // skill_db.yml Id
    private const int MapEdgeSize = 15; // battle_config.map_edge_size default
    /// <summary>MSI_PICKUP_FAILED_ITEMCREATE (clif.hpp:665).</summary>
    public const int MsiPickupFailedItemCreate = 3022;
    /// <summary>color_table[COLOR_RED]: 0xFF0000 as BGR (clif.cpp:25858-25872).</summary>
    private const uint ColorRed = 0x0000FF;

    /// <summary>sd->itemid / sd->itemindex while an item script runs.</summary>
    private sealed record UseFrame(Player Player, int Index, int ItemId, UseFrame? Outer);

    [ThreadStatic] private static UseFrame? _use;

    /// <summary>sd->canuseitem_tick (kept here, not on Player, until Player grows a use state).</summary>
    private static readonly ConditionalWeakTable<Player, StrongBox<long>> CanUseTick = new();

    /// <summary>sd->canusecashfood_tick and sd->item_delay (item id to the time it may be used again).</summary>
    private sealed class Cooldowns { public long CashFood; public readonly Dictionary<int, long> Items = []; }
    private static readonly ConditionalWeakTable<Player, Cooldowns> CooldownsOf = new();

    /// <summary>sd->canuseitem_tick = tick (SR_FLASHCOMBO blocks items for its duration).</summary>
    public static void SetCanUseItemTick(Player p, long tick) => CanUseTick.AddOrUpdate(p, new StrongBox<long>(tick));

    /// <summary>sd->itemid of the item whose script is running for <paramref name="p"/> on this thread, else 0.</summary>
    public static int CurrentItem(Player p)
    {
        for (var f = _use; f is not null; f = f.Outer) if (f.Player == p) return f.ItemId;
        return 0;
    }

    /// <summary>sd->itemindex of the item whose script is running for <paramref name="p"/> on this thread, else -1.</summary>
    public static int CurrentItemIndex(Player p)
    {
        for (var f = _use; f is not null; f = f.Outer) if (f.Player == p) return f.Index;
        return -1;
    }

    // Ported from rathena src/map/clif.cpp:12079-12102 (commit 1c33058), GPL-3.0
    /// <summary>clif_parse_UseItem: <paramref name="index"/> is the server index (client index - 2).</summary>
    public static void Request(GameWorld world, MapInstance map, Player p, int index)
    {
        if (p.IsDead) return; // clif_clearunit_area(CLR_DEAD) not sent
        if (index < 0) return;
        if (!Use(world, map, p, index)) Ack(map, p, index, 0, false); // send an empty ack or the client gets stuck
    }

    // Ported from rathena src/map/pc.cpp:6276-6440 (commit 1c33058), GPL-3.0
    /// <summary>pc_isUseitem (the checks this server has data for).</summary>
    public static bool IsUsable(MapInstance map, Player p, ItemData d)
    {
        // IT_DELAYCONSUME is loaded as IT_USABLE with flag.delay_consume in rathena
        if (d.Type is not (ItemType.Healing or ItemType.Usable or ItemType.Cash or ItemType.DelayConsume)) return false;
        // pc.cpp:6293-6294: PC_PERM_ITEM_UNCONDITIONAL skips every check below. Only with a loaded groups.yml: without one
        // every permission is granted (PlayerGroupDb.HasPermission), and unit tests on an empty GameData keep the checks
        // (code review round 5, R5-7)
        if (map.Data is { Groups.Loaded: true } gd && p.HasPermission(gd.Groups, PcPermission.ItemUnconditional)) return true;
        if (On(map, MapFlags.NoItemConsumption)) return false; // consumable but mapflag prevent it (pc.cpp:6296-6297)
        if (CanUseTick.TryGetValue(p, out var tick) && tick.Value - map.Now > 0) return false; // prevent mass item usage
        if (InGroup(map, "CASH_FOOD", d.Id) && CooldownsOf.TryGetValue(p, out var cd) && cd.CashFood - map.Now > 0) return false; // canusecashfood_tick
        if (UseBlocked(map, p, d)) return false; // pc.cpp:6304-6390
        // Ported from rathena src/map/pc.cpp:6392-6415 (commit 1c33058), GPL-3.0
        // Safe check type cash disappear when overweight [Napster]
        if (d.Container || d.Type == ItemType.Cash)
        {
            // Check if the player is not overweighted (RENEWAL: MSI_PICKUP_FAILED_ITEMCREATE)
            if (WeightStatus.Percent(p) >= (map.Data?.Battle.Get("open_box_weight_rate", 90) ?? 90))
            {
                p.Send(new ZcMsgColor { MsgId = MsiPickupFailedItemCreate, Color = ColorRed });
                return false;
            }
            // Official servers use 10 as the minimum amount of slots required to get the items;
            // the <= is intentional, as in official servers you actually need an extra empty slot
            if (ItemViews.InventoryBlank(p) <= 10)
            {
                p.Send(new ZcMsgColor { MsgId = MsiPickupFailedItemCreate, Color = ColorRed });
                return false;
            }
        }
        var c = p.Character;
        if (d.Gender is 0 or 1 && (c.Sex == "F" ? 0 : 1) != d.Gender) return false;
        if (d.EquipLevelMin > 0 && c.BaseLevel < d.EquipLevelMin) return false;
        if (d.EquipLevelMax > 0 && c.BaseLevel > d.EquipLevelMax) return false;
        // Not equipable by class (pc.cpp:6427-6435): an Awakening Potion is not for an Acolyte, a Berserk Potion not for an Archer
        if (map.Data is { } jd && jd.Jobs.Get(c.Class) is not null && !InventoryOps.JobCanUse(p, jd, d)) return false;
        if (CantConsume(map, p)) return false; // sc.cant.consume (pc.cpp:6431-6432)
        if (map.Data is { } cdb && cdb.Jobs.Get(c.Class) is not null && !InventoryOps.IsItemClass(p, cdb, d)) return false;
        return true;
    }

    private static bool On(MapInstance map, int flag) => map.World?.MapFlags.On(map.Name, flag) == true;

    /// <summary>itemdb_group.item_exists(IG_name, nameid).</summary>
    private static bool InGroup(MapInstance map, string group, int nameId) =>
        map.Data is { } data && data.ItemGroups.Id(group) is { } id && data.ItemGroups.ItemExists(id, nameId);

    // Ported from rathena src/map/pc.cpp:6304-6390 (commit 1c33058), GPL-3.0
    /// <summary>The middle of pc_isUseitem: sitting, an open storage, dead branches, wings where nobody may teleport or
    /// return, the mercenary's potions and the Neuralizer. True = refused, with rathena's message.</summary>
    private static bool UseBlocked(MapInstance map, Player p, ItemData d)
    {
        if (d.NoUseSitting && Sitting.IsSitting(p) && (map.Data?.Groups.Level(p.GroupId) ?? 0) < d.NoUseOverride)
        {
            p.Send(new ZcMsg { MsgId = MsiCantUseWhenSitdown }); // You cannot use this item while sitting.
            return true;
        }
        if ((StorageState.Of(p).Open || GuildStorage.IsOpen(p)) && d.Type != ItemType.Cash)
        {
            // You cannot use this item while storage is open.
            p.Send(ScriptUnits.MessagePacket(p, System.Text.Encoding.Latin1.GetBytes(map.Data?.Msg(388) ?? ""), true, 0xFF0000));
            return true;
        }
        var gvg = map.World?.MapFlags is { } flags && (flags.On(map.Name, MapFlags.Gvg) || flags.On(map.Name, MapFlags.GvgTe)
            || flags.On(map.Name, MapFlags.GvgCastle) || flags.On(map.Name, MapFlags.GvgTeCastle)); // mapdata_flag_gvg2
        if (d.DeadBranch && (On(map, MapFlags.NoBranch) || gvg)) return true;
        var duel = map.Data?.Battle.Get("duel_allow_teleport", 0) == 0 && Battle.PvpState.Of(p).DuelGroup != 0;
        if (InGroup(map, "MF_NOTELEPORT", d.Id))
        {
            if (On(map, MapFlags.NoTeleport) || gvg)
            {
                p.Send(new ZcNotifyMapinfo { Type = Skills.WarpMenu.CantTp }); // clif_skill_teleportmessage: the wing is not taken
                return true;
            }
            if (duel) { DuelMessage(map, p); return true; }
        }
        if (InGroup(map, "MF_NORETURN", d.Id))
        {
            if (On(map, MapFlags.NoReturn)) return true;
            if (duel) { DuelMessage(map, p); return true; }
        }
        switch (d.Id)
        {
            case 12184 or 12185 or 12241 or 12242 or 12243: // ITEMID_MERCENARY_RED_POTION .. ITEMID_M_BERSERK_POTION
                if (p.Merc is not { } md || !md.Sc.Empty && md.Sc.All.Any(e => map.Data?.StatusChanges.Get(e.Type)?.States.Contains("NoConsumeItem") == true)) return true;
                if (d.Id == 12242 && md.Db.Level < 40 || d.Id == 12243 && md.Db.Level < 80) return true;
                break;
            case 12213 when !On(map, MapFlags.Reset): return true; // ITEMID_NEURALIZER
        }
        return p.Merc is not null && InGroup(map, "MERCENARY", d.Id); // Mercenary Scrolls
    }

    /// <summary>msg_txt 663: "Duel: Can't use this item in duel."</summary>
    private static void DuelMessage(MapInstance map, Player p) =>
        p.Send(new ZcNotifyPlayerchat { Message = System.Text.Encoding.Latin1.GetBytes(map.Data?.Msg(663) ?? "") });

    // Ported from rathena src/map/pc.cpp:14720-14785 (commit 1c33058), GPL-3.0
    /// <summary>pc_itemcd_check: true while the item is cooling down (Yggdrasil Berry 5 s); else the cooldown begins.</summary>
    private static bool CoolingDown(MapInstance map, Player p, ItemData d)
    {
        var data = map.Data!;
        if (d.DelayStatus is { } name && data.StatusChanges.IdOf(name) is var sc and > 0 && data.StatusChanges.Get(sc) is not null)
        {
            if (p.Sc.Has(sc)) return true; // MSI_ITEM_REUSE_LIMIT_SECOND
            StatusChange.ScStart1(map, p, p, sc, 100, d.Id, d.DelayMs);
            return false;
        }
        var items = CooldownsOf.GetOrCreateValue(p).Items;
        if (items.TryGetValue(d.Id, out var until) && until - map.Now > 0)
        {
            var left = (until - map.Now) / 1000;
            var text = left > 99
                ? data.Msg(379).Replace("%s", d.Name).Replace("%.1f", (left / 60.0).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)) // Wait %.1f minutes.
                : data.Msg(380).Replace("%s", d.Name).Replace("%d", (left + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)); // Wait %d seconds.
            p.Send(ScriptUnits.MessagePacket(p, System.Text.Encoding.Latin1.GetBytes(text), true, 0xFFFF00));
            return true;
        }
        foreach (var id in items.Where(e => e.Value <= map.Now).Select(e => e.Key).ToList()) items.Remove(id);
        items[d.Id] = map.Now + d.DelayMs;
        return false;
    }

    /// <summary>sc.cant.consume (status_calc_state, status.cpp:5795-5813): a status with the NoConsumeItem state (Hiding,
    /// Berserk, Deep Sleep, the Handicap states Frostbite / Swooning / Lightning Strike / Crystallization and others).
    /// Of the NoConsumeItemCond ones SC_NOCHAT with MANNER_NOITEM is checked (live batch 44), SC_GRAVITATION by its caster is not.</summary>
    public static bool CantConsume(MapInstance map, Player p) =>
        !p.Sc.Empty && map.Data is { } data && (p.Sc.All.Any(e => data.StatusChanges.Get(e.Type)?.States.Contains("NoConsumeItem") == true)
            || Status.Manner.Blocks(p, Status.Manner.NoItem));

    private const int ReinsOfMount = 12622, Nauthiz = 12725; // ITEMID_REINS_OF_MOUNT, ITEMID_NAUTHIZ
    private const int Opt1StoneWait = 6, Opt1Burning = 7; // status.hpp OPT1_STONEWAIT, OPT1_BURNING
    private const ushort MsiCantUseWhenSitdown = 663; // clif.hpp MSI_CANT_USE_WHEN_SITDOWN

    // Ported from rathena src/map/pc.cpp:6450-6560 (commit 1c33058), GPL-3.0
    /// <summary>pc_useitem: false when the item cannot be used (the caller acks with failure).</summary>
    public static bool Use(GameWorld world, MapInstance map, Player p, int index)
    {
        // pc.cpp:6464-6476: in an NPC dialog (sd->npc_id, no npc_item_flag) items cannot be used; RENEWAL
        // sends MSI_BUSY (review I4). A progress bar is ended first (MapServer.Routes.cs).
        if (world.NpcScripts?.IsBusy(p.CharId) == true && !ScriptUnits.ItemUseAllowed(p, world.Data)) // !sd->npc_item_flag
        {
            p.Send(new ZcMsg { MsgId = NpcClick.MsiBusy });
            return false;
        }
        var data = world.Data;
        var it = p.Inventory.FirstOrDefault(i => i.Index == index);
        if (it is null || it.NameId == 0 || it.Amount <= 0) return false;
        if (data.Items.Get(it.NameId) is not { } d) return false;
        if (!IsUsable(map, p, d)) return false;
        // Frozen, stunned, asleep, petrified: only a Nauthiz Rune (pc.cpp:6489-6490)
        if (d.Id != Nauthiz && p.Sc.Opt1 is > 0 and not (Opt1StoneWait or Opt1Burning)) return false;
        // Items with delayed consume are not meant to work while in mounts except reins of mount(12622) (pc.cpp:6492-6504)
        if (d.IsDelayConsume && (d.Id != ReinsOfMount && ScriptUnits.Options(p, data).Mounting || Sitting.IsSitting(p) || p.Cast.Casting))
            return false;

        var unconditional = data.Groups.Loaded && p.HasPermission(data.Groups, PcPermission.ItemUnconditional);
        if (d.DelayMs > 0 && !unconditional && CoolingDown(map, p, d)) return false; // pc.cpp:6506-6507

        var nameId = d.Id;
        var amount = it.Amount;
        var cards = (int[])it.Cards.Clone(); // pc_useitem keeps a copy of the item (pc.cpp:6541 reads it after the delete)
        p.SkillState.ItemId = nameId; // sd->itemid / sd->itemindex: itemskill takes a delay-consume item when its skill is cast
        p.SkillState.ItemIndex = index;
        // Check if the item is to be consumed immediately
        if (d.IsDelayConsume)
            Ack(map, p, index, amount, true);
        else if (it.ExpireTime is null)
        {
            Ack(map, p, index, amount - 1, true);
            InventoryOps.Delete(p, data, index, 1, notify: false); // pc_delitem type 1: the ack carries the new amount
        }
        else
            Ack(map, p, index, 0, false);

        CanUseTick.AddOrUpdate(p, new StrongBox<long>(map.Now + data.Battle.Get("item_use_interval", 100)));

        if (InGroup(map, "CASH_FOOD", nameId)) // pc.cpp:6546-6547
            CooldownsOf.GetOrCreateValue(p).CashFood = map.Now + data.Battle.Get("cashfood_use_interval", 60000);

        if (world.ItemUseHooks.TryRun(map, p, d)) return true; // a plugin took the item's script part (Items/ItemUseHooks.cs)
        if (data.Status.Scripts is { } runner && !string.IsNullOrWhiteSpace(d.Script))
        {
            _use = new UseFrame(p, index, nameId, _use);
            // Famous player's potions have 50% more efficiency (pc.cpp:6541-6542); potion_flag = 0 after the script (6574)
            var famous = cards.Length > 0 && cards[0] == Card0Create && Social.Fame.CrafterRank(p, cards, Social.FameRank.Alchemist) > 0;
            if (famous) _potionFlag = 2;
            try { runner.Run(new ItemScriptCall(p, d, ItemScriptKind.Use)); } // no current_equip_item_index in pc_useitem
            finally
            {
                _use = _use.Outer;
                if (famous) _potionFlag = 0;
            }
        }
        return true;
    }

    // Ported from rathena src/map/clif.cpp:4467-4497 (commit 1c33058), GPL-3.0
    /// <summary>clif_useitemack: AREA on success, SELF on failure.</summary>
    private static void Ack(MapInstance map, Player p, int index, int amount, bool ok)
    {
        var it = p.Inventory.FirstOrDefault(i => i.Index == index);
        if (it is null || it.NameId == 0) return;
        var pkt = new ZcUseItemAck { Index = (short)(index + 2), ItemId = (uint)it.NameId, Aid = (uint)p.Id, Amount = (short)amount, Result = (byte)(ok ? 1 : 0) };
        if (ok && p.Map == map) map.SendArea(p.X, p.Y, pkt);
        else p.Send(pkt);
    }

    /// <summary>pc_get_itemgroup_bonus: the bAddItemGroupHealRate / bAddItemGroupSPHealRate total of the groups listing the item.</summary>
    // Ported from rathena src/map/pc.cpp:15266-15281 (commit 1c33058), GPL-3.0
    private static int GroupBonus(MapInstance map, int itemId, List<Data.ItemBonus> bonuses)
    {
        if (bonuses.Count == 0 || map.Data is not { } data) return 0;
        short bonus = 0;
        foreach (var it in bonuses)
            if (it.Id != 0 && data.ItemGroups.ItemExists(it.Id, itemId)) bonus += (short)it.Val;
        return bonus;
    }

    // Ported from rathena src/map/pc.cpp:10695-10785 (commit 1c33058), GPL-3.0
    /// <summary>pc_itemheal: HP/SP from a consumable with the VIT/INT, skill and item-bonus rates; returns HP + SP healed.</summary>
    public static int ItemHeal(MapInstance map, Player p, int itemId, int hp, int sp)
    {
        if (_potionFlag == 1) { PotionHp = hp; PotionSp = sp; return 0; } // buildin_itemheal: the potion pitcher reads the values
        var st = p.Status;
        var b = st.Bonus;
        int bonus, tmp;
        if (hp != 0)
        {
            bonus = 100 + st.Vit * 2 + Skill(p, SkillSmRecovery) * 10 + Skill(p, SkillAmLearningPotion) * 5;
            if (_potionFlag == 2) // a potion produced by an Alchemist in the Fame Top 10 gets +50% effect
            {
                bonus += bonus * 50 / 100;
                if (Skills.SoulLinkerSkills.HasSpirit(p, Skills.SoulLinkerSkills.SL_ROGUE)) bonus += bonus; // +100% more to HP only
            }
            bonus += b.ItemHealRate2; // all item bonuses
            bonus += bonus * GroupBonus(map, itemId, b.ItemGroupHealRate) / 100; // item group bonuses
            foreach (var r in b.ItemHealRate) // individual item bonuses
            {
                if (r.Id == itemId) { bonus += bonus * r.Val / 100; break; }
            }
            tmp = hp * bonus / 100; // overflow check
            if (bonus != 100 && tmp > hp) hp = tmp;
        }
        if (sp != 0)
        {
            bonus = 100 + st.Int * 2 + Skill(p, SkillMgSrecovery) * 10 + Skill(p, SkillAmLearningPotion) * 5;
            if (_potionFlag == 2) bonus += bonus * 50 / 100; // Fame Top 10 Alchemist's potion
            bonus += b.ItemSpHealRate2;
            bonus += bonus * GroupBonus(map, itemId, b.ItemGroupSpHealRate) / 100;
            foreach (var r in b.ItemSpHealRate)
            {
                if (r.Id == itemId) { bonus += bonus * r.Val / 100; break; }
            }
            tmp = sp * bonus / 100;
            if (bonus != 100 && tmp > sp) sp = tmp;
        }
        if (!p.Sc.Empty) // pc.cpp:10748-10783
        {
            var penalty = 0;
            if (p.Sc.Get(253) is { } wound) penalty += wound.Val2; // SC_CRITICALWOUND; Critical Wound and Death Hurt stack
            if (p.Sc.Get(Skills.GuillotineCrossSkills.ScDeathHurt) is { Val3: 1 }) penalty += 20;
            if (p.Sc.Has(627)) penalty = 100; // SC_NORECOVER_STATE
            if (p.Sc.Has(Skills.RuneKnightSc.VitalityActivation)) hp += hp / 2; // 1.5 times
            if (p.Sc.Get(Skills.SorcererSc.WaterInsignia) is { Val1: 2 }) { hp += hp / 10; sp += sp / 10; }
            if (p.Sc.Get(Skills.BardSc.AppleIdun) is { } idun) hp += idun.Val3 / 100; // RENEWAL
            if (penalty > 0) { hp -= hp * penalty / 100; sp -= sp * penalty / 100; }
            if (p.Sc.Has(Skills.MonkSc.ExtremityFist)) sp = 0; // RENEWAL
            if (p.Sc.Has(633)) hp = 0; // SC_BITESCAR
        }
        return PlayerCommands.Heal(map, p, hp, sp, 1); // status_heal(sd, hp, sp, 1)
    }

    private static int Skill(Player p, int id) => p.Skills.GetValueOrDefault(id);

    // potion_flag / potion_hp / potion_sp / potion_per_hp / potion_per_sp (script.cpp globals): set while Aid Potion
    // (Skills/AlchemistSkills.cs) runs the thrown potion's script, so itemheal / percentheal store instead of healing.
    // potion_flag 2: the item being used was made by a fame-ranked Alchemist (pc_useitem).
    [ThreadStatic] private static int _potionFlag;
    [ThreadStatic] public static int PotionHp, PotionSp, PotionPerHp, PotionPerSp;

    public static void BeginPotion()
    {
        _potionFlag = 1;
        PotionHp = PotionSp = PotionPerHp = PotionPerSp = 0;
    }

    public static void EndPotion() => _potionFlag = 0;

    // Ported from rathena src/map/script.cpp:6062-6093 (BUILDIN_FUNC(percentheal)) (commit 1c33058), GPL-3.0
    /// <summary>
    /// The script command: no SP after an Asura Strike, nothing under SC_NORECOVER_STATE, no HP with a bite scar.
    /// areapercentheal goes to pc_percentheal without these.
    /// </summary>
    public static int ScriptPercentHeal(MapInstance map, Player p, int hp, int sp)
    {
        if (_potionFlag != 1)
        {
            if (p.Sc.Has(Skills.MonkSc.ExtremityFist)) sp = 0;
            if (p.Sc.Has(Primitives.GameConstants.ScNoRecoverState)) hp = sp = 0;
            if (p.Sc.Has(Skills.SummonerSc.BiteScar)) hp = 0;
        }
        return PercentHeal(map, p, hp, sp);
    }

    // Ported from rathena src/map/pc.cpp:10792-10822 (commit 1c33058), GPL-3.0
    /// <summary>pc_percentheal: rates of max HP/SP (negative damages; -100 HP may kill).</summary>
    public static int PercentHeal(MapInstance map, Player p, int hp, int sp)
    {
        if (_potionFlag == 1) { PotionPerHp = hp; PotionPerSp = sp; return 0; } // buildin_percentheal with potion_flag 1
        hp = Math.Clamp(hp, -100, 100);
        sp = Math.Clamp(sp, -100, 100);
        if (hp >= 0 && sp >= 0) return PercentChange(map, p, hp, sp, heal: true, kill: false);
        if (hp <= 0 && sp <= 0) return PercentChange(map, p, -hp, -sp, heal: false, kill: hp == -100);
        // crossed signs
        if (hp != 0)
        {
            if (hp > 0) PercentChange(map, p, hp, 0, heal: true, kill: false);
            else PercentChange(map, p, -hp, 0, heal: false, kill: hp == -100);
        }
        if (sp != 0)
        {
            if (sp > 0) PercentChange(map, p, 0, sp, heal: true, kill: false);
            else PercentChange(map, p, 0, -sp, heal: false, kill: false);
        }
        return 0;
    }

    // Ported from rathena src/map/status.cpp:1905-1970 (commit 1c33058), GPL-3.0
    /// <summary>
    /// status_percent_change as status_percent_heal / status_percent_damage call it from pc_percentheal: both
    /// pass a negative rate, so the amount is a percentage of the maximum.
    /// </summary>
    private static int PercentChange(MapInstance map, Player p, int hpRate, int spRate, bool heal, bool kill)
    {
        var c = p.Character;
        long hp = 0, sp = 0;
        if (hpRate > 99) hp = c.MaxHp;
        else if (hpRate > 0) hp = ApplyRate(c.MaxHp, hpRate);
        if (hpRate != 0 && hp == 0) hp = 1;
        if (!heal && !kill && hp >= c.Hp) hp = c.Hp - 1; // flag 2: must not kill
        if (spRate > 99) sp = c.MaxSp;
        else if (spRate > 0) sp = ApplyRate(c.MaxSp, spRate);
        if (spRate != 0 && sp == 0) sp = 1;
        hp = Math.Min(hp, int.MaxValue);
        sp = Math.Min(sp, int.MaxValue);
        return heal ? PlayerCommands.Heal(map, p, (int)hp, (int)sp, 1) : PlayerCommands.Heal(map, p, -(int)Math.Max(hp, 0), -(int)sp);
    }

    /// <summary>utils.hpp apply_rate.</summary>
    private static long ApplyRate(long val, int rate) => rate == 100 ? val : val > 100000 ? val / 100 * rate : val * rate / 100;

    // itemskill (the skill an item casts, with the delay-consume item taken at cast time) is in Skills/SkillItems.cs.

    // Ported from rathena src/map/pc.cpp:7208-7227 (commit 1c33058), GPL-3.0
    /// <summary>pc_randomwarp: a random passable cell away from the map edge (MF_NOTELEPORT not loaded yet).</summary>
    public static bool RandomWarp(GameWorld world, MapInstance map, Player p)
    {
        var cells = map.Cells;
        int x, y, i = 0;
        do
        {
            x = map.Random.Between(MapEdgeSize, cells.Width - MapEdgeSize - 1);
            y = map.Random.Between(MapEdgeSize, cells.Height - MapEdgeSize - 1);
        } while (!cells.Walkable(x, y) && i++ < 1000);
        if (i >= 1000) return false;
        _ = world.WarpAsync(p, map.Name, x, y, map.Random); // pc_setpos; queued, never awaited on the map thread
        return true;
    }
}

// @autoloot, @alootid and @aloottype: the player's autoloot settings and the autoloot part of a monster's drops.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/pc.hpp:427-430 state.autoloot / autolootid / autoloottype / autolooting; src/config/core.hpp:15 AUTOLOOTITEM_SIZE
//  - src/map/pc.cpp:2158-2159 pc_authok (item_auto_get), 13144-13158 pc_isautolooting
//  - src/map/mob.cpp:2582-2620 mob_item_drop (test_autoloot, then party_share_loot; AUTOLOOT_DISTANCE is not defined,
//    mob.hpp:19-22, so the distance does not count)
//  - src/map/atcommand.cpp:6986-7224 ACMD_FUNC(autoloot), ACMD_FUNC(autolootitem), ACMD_FUNC(autoloottype)
//
// The settings live with the session like rathena's sd->state (not saved). The special item broadcast of an autolooted
// item is Items/SpecialItemBroadcast.cs (mob.cpp:2602-2606). Left out: item logs.
using System.Runtime.CompilerServices;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Items;

public static class AutoLoot
{
    /// <summary>AUTOLOOTITEM_SIZE (config/core.hpp:15).</summary>
    public const int ItemListSize = 10;

    /// <summary>
    /// ACMD_FUNC(autoloottype)'s ITEM_MAX (atcommand.cpp:7146): every type @aloottype takes (healing, usable, etc, armor,
    /// weapon, card, petegg, petarmor, ammo).
    /// </summary>
    public const int AllTypes = 1533;

    /// <summary>IT_MAX (mmo.hpp:238): the type bits @aloottype lists.</summary>
    public const int TypeMax = 19;

    private sealed class State
    {
        public int Rate;
        public readonly int[] Ids = new int[ItemListSize];
        public int Types;
        public bool Autolooting;
    }

    private static readonly ConditionalWeakTable<Player, State> States = new();

    private static State Of(Player p) => States.GetValue(p, _ => new State());

    /// <summary>sd->state.autoloot: the highest drop rate (in 1/100 %) that is looted, 0 = off.</summary>
    public static int Rate(Player p) => States.TryGetValue(p, out var s) ? s.Rate : 0;

    /// <summary>sd->state.autoloot = rate, kept in 0..10000 like ACMD_FUNC(autoloot).</summary>
    public static void SetRate(Player p, int rate) => Of(p).Rate = Math.Clamp(rate, 0, 10000);

    /// <summary>sd->state.autolootid without the empty entries, in list order.</summary>
    public static IReadOnlyList<int> Items(Player p) =>
        States.TryGetValue(p, out var s) ? [.. s.Ids.Where(i => i != 0)] : [];

    /// <summary>sd->state.autoloottype: bit (1 &lt;&lt; item type).</summary>
    public static int Types(Player p) => States.TryGetValue(p, out var s) ? s.Types : 0;

    /// <summary>pc_authok (pc.cpp:2158-2159): item_auto_get turns autoloot on at 100 %.</summary>
    public static void Login(Player p, BattleConfig? bc)
    {
        if (bc is not null && bc.Get("item_auto_get", 0) != 0) SetRate(p, 10000);
    }

    /// <summary>What a change to the @alootid or @aloottype list did.</summary>
    public enum Change { Done, Already, NotListed, Full }

    /// <summary>ACMD_FUNC(autolootitem) case 1 (atcommand.cpp:7057-7071): into the first empty entry.</summary>
    public static Change AddItem(Player p, int nameId)
    {
        var s = Of(p);
        if (Array.IndexOf(s.Ids, nameId) >= 0) return Change.Already;
        var i = Array.IndexOf(s.Ids, 0);
        if (i < 0) return Change.Full;
        s.Ids[i] = nameId;
        s.Autolooting = true;
        return Change.Done;
    }

    /// <summary>ACMD_FUNC(autolootitem) case 2 (atcommand.cpp:7072-7084).</summary>
    public static Change RemoveItem(Player p, int nameId)
    {
        var s = Of(p);
        var i = Array.IndexOf(s.Ids, nameId);
        if (nameId == 0 || i < 0) return Change.NotListed;
        s.Ids[i] = 0;
        if (s.Ids.All(id => id == 0)) s.Autolooting = false;
        return Change.Done;
    }

    /// <summary>ACMD_FUNC(autolootitem) case 4 (atcommand.cpp:7110-7114).</summary>
    public static void ResetItems(Player p)
    {
        var s = Of(p);
        Array.Clear(s.Ids);
        s.Autolooting = false;
    }

    /// <summary>ACMD_FUNC(autoloottype) case 1 (atcommand.cpp:7179-7190).</summary>
    public static Change AddType(Player p, int type)
    {
        var s = Of(p);
        if ((s.Types & (1 << type)) != 0) return Change.Already;
        if (s.Types == AllTypes) return Change.Full;
        s.Types |= 1 << type;
        return Change.Done;
    }

    /// <summary>ACMD_FUNC(autoloottype) case 2 (atcommand.cpp:7191-7199).</summary>
    public static Change RemoveType(Player p, int type)
    {
        var s = Of(p);
        if ((s.Types & (1 << type)) == 0) return Change.NotListed;
        s.Types &= ~(1 << type);
        return Change.Done;
    }

    /// <summary>ACMD_FUNC(autoloottype) case 4 (atcommand.cpp:7218-7221).</summary>
    public static void ResetTypes(Player p) => Of(p).Types = 0;

    /// <summary>pc_isautolooting (pc.cpp:13144-13158): the item's type is on @aloottype or the item on @alootid.</summary>
    public static bool IsAutolooting(Player p, ItemData item)
    {
        if (!States.TryGetValue(p, out var s)) return false;
        if (s.Types != 0 && (s.Types & (1 << (int)item.LoadedType)) != 0) return true; // itemdb_type
        return s.Autolooting && Array.IndexOf(s.Ids, item.Id) >= 0;
    }

    /// <summary>
    /// mob_item_drop's autoloot (mob.cpp:2589-2617): the first of first / second / third loot priority who is online gets
    /// the item into the inventory (party_share_loot) when the drop rate is at most their @autoloot rate or the item is on
    /// their lists. homMercOnly is mob_dead's homkillonly || merckillonly; then homunculus_autoloot / mercenary_autoloot
    /// decide instead of idle_no_autoloot. True when someone took the item, so it does not drop.
    /// </summary>
    public static bool TryLoot(MapInstance map, GameData data, Player? first, Player? second, Player? third,
        InventoryItem item, int dropRate, bool homMercOnly, long now, int mobId = 0)
    {
        var sd = first ?? second ?? third; // map_charid2sd(first_charid), then second, then third
        if (sd is null || data.Items.Get(item.NameId) is not { } d) return false;
        if (!(dropRate <= Rate(sd) || IsAutolooting(sd, d))) return false;
        var bc = data.Battle;
        if (homMercOnly)
        {
            // pc_isidle_hom / pc_isidle_mer (pc.hpp:1153-1154)
            var hom = bc.Get("homunculus_autoloot", 0) != 0
                      && (bc.Get("hom_idle_no_share", 0) == 0 || !PlayerIdle.IdleForHom(sd, bc, now)); // sd->idletime_hom
            var mer = bc.Get("mercenary_autoloot", 0) != 0
                      && (bc.Get("mer_idle_no_share", 0) == 0 || !PlayerIdle.IdleForMer(sd, bc, now)); // sd->idletime_mer
            if (!hom && !mer) return false;
        }
        else
        {
            var idle = bc.Get("idle_no_autoloot", 0);
            if (idle != 0 && PlayerIdle.Seconds(sd, now) >= idle) return false; // DIFF_TICK(last_tick, sd->idletime) < idle_no_autoloot
        }
        // Somehow, if party's pickup distribution is 'Even Share', no announcemet (mob.cpp:2602-2606)
        if (mobId != 0 && SpecialItemBroadcast.Announces(map, sd, d)) SpecialItemBroadcast.MonsterItem(map.World, data, sd, d.Id, mobId);
        var party = map.Social?.Parties.Of(sd);
        var (flag, _) = Social.PartyRewards.ShareLoot(map.Social?.Parties, party, sd, item, item.Amount, sd.CharId, data, map.Random);
        return flag == AddItemResult.Success; // party_share_loot == 0
    }
}

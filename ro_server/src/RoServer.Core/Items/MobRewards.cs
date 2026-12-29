// What a dead monster gives: experience shares, the MVP reward and item drops.
// Ported from rathena src/map/mob.cpp (commit 1c33058), GPL-3.0: the reward part
// of mob_dead 2934-3538 (damage log filtering, loot priority, exp shares, drop
// rolls, MVP exp and items), mob_getdroprate 2818-2890, mob_data::get_mvp_player
// 2898-2928, mob_setdropitem 2495-2506, mob_process_drop_list 2531-2550,
// mob_delay_item_drop 2556-2574, mob_item_drop 2582-2620 (autoloot in Items/AutoLoot.cs; looted items are marked FloorItem.Looted), and
// the load-time rate adjustment mob_drop_adjust 4808-4820 / mob_drop_ratio_adjust
// 6770-6905 (applied here per roll because MobDb keeps the raw rates). Renewal
// level penalties come from pc_level_penalty_mod (pc.cpp:13325, LevelPenaltyDb).
// Common helpers: utils.hpp apply_rate / apply_rate2, itemdb.cpp itemdb_isidentified 3343.
// Parties: the pooling of mob_dead 3180-3227 (members of an even-share party add
// their exp and zeny to the party's pool, party_exp_share splits it, Social/PartyRewards.cs).
//
// Left out (each needs a system that is not ported yet):
//  - pet and slave damage-log entries and their shares; damage tanked (the MVP is chosen by damage dealt
//    only). Homunculus and mercenary damage counts for their master (Battle/Combat.cs), hom_idle_no_share since perm48,
//    and the homunculus gets homunculus_exp_gain % of its master's base exp share (mob.cpp:3201-3204, Renewal)
//  - exp bonuses from the Star Gladiator feel/hate skills (SC_RICHMANKIM is in)
//  - the item group drop's adj_rate (item_group_rate and its min / max), VIP rates (drops_by_luk and drops_by_luk2 are ported)
//  - rare drop broadcasts and item logs (the special item broadcast is Items/SpecialItemBroadcast.cs)
//  - mob_item_ratio.yml overrides (the file is empty in db/ and db/re)
//  - the MVP chat message (the looted items of MD_LOOTER drop here, Units/MobSkills.cs)
//  - Kaizel/rebirth checks, mission/Taekwon ranking, NPC kill events, achievements
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

public static class MobRewards
{
    // map.hpp e_bl_type: BL_CHAR = PC|MOB|HOM|MER|ELEM
    private const BlType BlChar = BlType.Pc | BlType.Mob | BlType.Hom | BlType.Mer | BlType.Elem;

    /// <summary>utils.hpp apply_rate on integers.</summary>
    /// <summary>util::safe_addition_cap(a, b, MAX_EXP).</summary>
    private static long AddCap(long a, long b) => b > 0 && a > Experience.MaxExp - b ? Experience.MaxExp : a + b;

    public static long ApplyRate(long val, long rate) => rate == 100 ? val : val > 100000 ? val / 100 * rate : val * rate / 100;
    private static double ApplyRateD(double val, int rate) => rate == 100 ? val : val > 100000 ? val / 100 * rate : val * rate / 100;

    /// <summary>itemdb_isidentified: equipment drops unidentified.</summary>
    public static bool IsIdentified(ItemData d) => d.Type is not (ItemType.Weapon or ItemType.Armor or ItemType.PetArmor or ItemType.ShadowGear);

    /// <summary>mob_drop_adjust.</summary>
    public static int DropAdjust(int baseRate, int rateAdjust, int rateMin, int rateMax, BattleConfig bc)
    {
        double rate = baseRate;
        if (bc.Get("item_logarithmic_drops", 0) != 0 && rateAdjust > 0 && rateAdjust != 100 && baseRate > 0)
            rate = rate * Math.Pow(5.0 - Math.Log10(rate), Math.Log(rateAdjust / 100.0) / Math.Log(5.0)) + 0.5;
        else
            rate = rate * rateAdjust / 100; // classical linear adjustment (double, truncated below)
        return (int)Math.Clamp(rate, rateMin, rateMax);
    }

    internal const int Rc2Treasure = 9; // map.hpp e_race2
    private const int ScItemBoost = 258, ScPeriodReceiveItem2nd = 948; // status.hpp sc_type

    /// <summary>mob_drop_ratio_adjust for one normal drop; 0 means rathena removes the entry.</summary>
    public static int AdjustedDropRate(MobData mob, MobDrop drop, ItemData item, BattleConfig bc)
    {
        if (drop.ItemId == 0 || drop.Rate == 0) return 0;
        var rate = drop.Rate;
        if (bc.Get("drop_rateincrease", 0) != 0 && rate < 5000) rate++;
        if (mob.Race2.Contains(Rc2Treasure)) // Treasure box drop rates (6847-6853)
        {
            var treasure = bc.Get("item_rate_treasure", 100);
            return treasure == 0 ? 0 : DropAdjust(rate, treasure, bc.Get("item_drop_treasure_min", 1), bc.Get("item_drop_treasure_max", 10000), bc);
        }
        var mvp = mob.IsMvp;
        var boss = !mvp && mob.Class == MobClass.Boss;
        string kind;
        switch (item.Type)
        {
            case ItemType.Healing: kind = "heal"; break;
            case ItemType.Usable or ItemType.Cash: kind = "use"; break;
            case ItemType.Weapon or ItemType.Armor or ItemType.PetArmor: kind = "equip"; break;
            case ItemType.Card: kind = "card"; break;
            default: kind = "common"; break;
        }
        var adjust = bc.Get(mvp ? $"item_rate_{kind}_mvp" : boss ? $"item_rate_{kind}_boss" : $"item_rate_{kind}", 100);
        if (adjust == 0) return 0;
        return DropAdjust(rate, adjust, bc.Get($"item_drop_{kind}_min", 1), bc.Get($"item_drop_{kind}_max", 10000), bc);
    }

    /// <summary>mob_drop_ratio_adjust for an MVP reward entry.</summary>
    public static int AdjustedMvpDropRate(MobDrop drop, BattleConfig bc)
    {
        if (drop.ItemId == 0 || drop.Rate == 0) return 0;
        var adjust = bc.Get("item_rate_mvp", 100);
        if (adjust == 0) return 0;
        return DropAdjust(drop.Rate, adjust, bc.Get("item_drop_mvp_min", 1), bc.Get("item_drop_mvp_max", 10000), bc);
    }

    /// <summary>mob_getdroprate. src is the killer (null when killed by a script); size is the spawn size (0 normal).</summary>
    public static int GetDropRate(Player? src, MobData mob, int baseRate, int dropModifier, BattleConfig bc, int factor = 1, int size = 0)
    {
        var dropRate = baseRate;
        if (bc.Get("mob_size_influence", 0) != 0)
        {
            if (size == 1 && dropRate >= 2) dropRate /= 2; // SZ_MEDIUM is the small-size modification
            else if (size == 2) dropRate *= 2;
        }
        if (src is not null)
        {
            var luk = src.Status.Luk;
            var byLuk = bc.Get("drops_by_luk", 0);
            if (byLuk != 0) dropRate += luk * byLuk / 100 * factor;
            var byLuk2 = bc.Get("drops_by_luk2", 0);
            if (byLuk2 != 0) dropRate += (int)(0.5 + dropRate * luk * byLuk2 / 10000.0) * factor;

            var bonus = 100;
            if (bc.Get("pk_mode", 0) != 0 && mob.Level - src.Character.BaseLevel >= 20) bonus += 25;
            // class and race specific item bonuses, bDropAddClass / bDropAddRace (mob.cpp:2845-2847)
            var b = StatusCalcPort.BonusOf(src);
            var cls = (int)mob.Class;
            if (cls >= 0 && cls < BonusDims.ClassMax) bonus += b.DropAddClass[cls];
            bonus += b.DropAddClass[BonusDims.ClassAll];
            if (mob.Race >= 0 && mob.Race < BonusDims.RcMax) bonus += b.DropAddRace[mob.Race];
            bonus += b.DropAddRace[BonusDims.RcAll];
            bonus += (src.Sc.Get(ScItemBoost)?.Val1 ?? 0) + (src.Sc.Get(ScPeriodReceiveItem2nd)?.Val1 ?? 0); // Bubble Gum and the like (2849-2852)
            var cap = bc.Get("drop_rate_cap", 9000) * factor;
            dropRate = (int)(0.5 + dropRate * bonus / 100.0);
            if (dropRate > cap && baseRate < cap) dropRate = cap;
        }
        dropRate = (int)ApplyRate((long)dropRate, dropModifier); // RENEWAL_DROP
        dropRate = Math.Min(dropRate, 10000 * factor);
        return bc.Get("drop_rate0item", 0) != 0 ? Math.Max(dropRate, 0) : Math.Max(dropRate, 1);
    }

    /// <summary>
    /// mob_dead, the drops the killer's item bonuses add (bAddMonsterDropItem, bAddMonsterIdDropItem, bAddClassDropItem and the
    /// item group forms) before the regular drops, then the bGetZenyNum zeny.
    /// </summary>
    // Ported from rathena src/map/mob.cpp:3269-3317 (commit 1c33058), GPL-3.0
    private static void AddDropBonuses(MapInstance map, GameData data, Player sd, MobData mob, int level,
        Action<InventoryItem, MobData?, int> drop, IBattleRandom rnd)
    {
        var bc = data.Battle;
        var b = StatusCalcPort.BonusOf(sd);
        foreach (var it in b.AddDrops)
        {
            if (it.NameId == 0 && it.Group == 0) continue;
            if (!((it.Race < -1 && it.Race == -mob.Id) // Race < RC_NONE_, use mob_id
                || it.Race == BonusDims.RcAll || it.Race == mob.Race // matched race
                || it.Class == BonusDims.ClassAll || it.Class == (int)mob.Class)) // matched class
                continue;
            int dropRate;
            if (it.Rate < 0) // negative: multiplied with mob_level / 10
                dropRate = Math.Clamp(-it.Rate * level / 10 + 1, Math.Max(bc.Get("item_drop_add_min", 1), 1), Math.Min(bc.Get("item_drop_add_max", 10000), 10000));
            else dropRate = it.Rate;
            // ro_server's own (100 = rathena, which takes the rate as it is and no item_rate_*): @droprate, at most 100 %
            if (bc.Get(BattleConfig.BonusDropRate, 100) is var own and not 100) dropRate = (int)Math.Clamp((long)dropRate * own / 100, 0, 10000);
            if (rnd.Next(10000) >= dropRate) continue;
            int nameId, mobdropRate; // mobdrop->rate, the rate autoloot compares (mob.cpp:3296-3305)
            if (it.NameId > 0) (nameId, mobdropRate) = (it.NameId, dropRate);
            else
            {
                // itemdb_group.get_random_entry(group, 1, GROUP_ALGORITHM_DROP); adj_rate is the entry's rate here (Data/ItemGroupDb.cs)
                if (data.ItemGroups.Get(it.Group) is not { } g || !g.SubGroups.TryGetValue(1, out var sub)) continue;
                if (ItemGroupDb.RandomEntry(sub, map.Random, GroupAlgorithm.Drop) is not { } entry) continue;
                (nameId, mobdropRate) = (entry.NameId, entry.Rate * dropRate / 10000);
            }
            if (data.Items.Get(nameId) is not { } item) continue;
            drop(new InventoryItem { NameId = item.Id, Amount = 1, Identify = IsIdentified(item) }, mob, mobdropRate); // mob_setdropitem, mob_item_drop
        }
        // script-granted zeny bonus (get_zeny_num)
        if (b.GetZenyNum != 0 && rnd.Next(100) < b.GetZenyRate)
        {
            var i = b.GetZenyNum > 0 ? b.GetZenyNum : -level * b.GetZenyNum;
            if (i == 0) i = 1;
            Experience.GetZeny(sd, 1 + rnd.Next(i));
        }
    }

    /// <summary>
    /// BS_FINDINGORE (mob.cpp:3357-3370): when the player with loot priority (first_sd, not necessarily the killer) knows Ore
    /// Discovery, one entry of IG_ORE is drawn with GROUP_ALGORITHM_DROP (its own rate decides) and added to the drops.
    /// </summary>
    // Ported from rathena src/map/mob.cpp:3357-3370 (commit 1c33058), GPL-3.0
    public static void OreDiscovery(MapInstance map, GameData data, Player? firstSd, MobData mob, List<(InventoryItem Item, MobData? Mob)> drops) =>
        OreDiscovery(map, data, firstSd, mob, (item, m, _) => drops.Add((item, m)));

    // mob_item_drop with mobdrop->rate = entry->adj_rate (the entry's rate here, Data/ItemGroupDb.cs)
    private static void OreDiscovery(MapInstance map, GameData data, Player? firstSd, MobData mob, Action<InventoryItem, MobData?, int> drop)
    {
        if (firstSd is null || Skills.SkillTree.Check(firstSd, Skills.SkillIds.BS_FINDINGORE) <= 0) return;
        if (data.ItemGroups.Id("ORE") is not { } ore || data.ItemGroups.Get(ore) is not { } g || !g.SubGroups.TryGetValue(1, out var sub)) return;
        if (ItemGroupDb.RandomEntry(sub, map.Random, GroupAlgorithm.Drop) is not { } entry || data.Items.Get(entry.NameId) is not { } item) return;
        drop(new InventoryItem { NameId = item.Id, Amount = 1, Identify = IsIdentified(item) }, mob, entry.Rate); // mob_setdropitem
    }

    /// <summary>mob_setdropitem: one new item with the entry's random options (mob_setdropitem_option 2484-2490).</summary>
    private static InventoryItem DropItem(MapInstance map, ItemData it, MobDrop entry)
    {
        var item = new InventoryItem { NameId = it.Id, Amount = 1, Identify = IsIdentified(it) };
        entry.Options?.Apply(item, map.Random);
        return item;
    }

    /// <summary>
    /// The drops of db/map_drops.yml (Data/MapDropDb.cs): those of every monster of the map, then those of this one. The rates
    /// are of 100000; with enable_bonus_map_drops the first by damage (first_sd, not the killer) and the level penalty change
    /// them as they do the monster's own drops. item_rate_* do not count here, map_drop_rate is ro_server's own (100 = rathena).
    /// </summary>
    // Ported from rathena src/map/mob.cpp:3372-3422 (commit 1c33058), GPL-3.0
    private static void MapDropRolls(MapInstance map, GameData data, Player? firstSd, MobData mob, int dropModifier, int size,
        Action<InventoryItem, MobData?, int> drop, IBattleRandom rnd)
    {
        if (data.MapDrops.Find(map.InstanceSource ?? map.Name) is not { } drops) return; // an instance map: those of its original map
        var bc = data.Battle;
        var bonus = bc.Get("enable_bonus_map_drops", 1) != 0;
        void Roll(IEnumerable<MobDrop> entries)
        {
            foreach (var entry in entries)
            {
                if (data.Items.Get(entry.ItemId) is not { } it) continue;
                var rate = (int)Math.Clamp((long)entry.Rate * bc.Get(BattleConfig.MapDropRate, 100) / 100, 1, MapDropDb.MaxRate);
                if (bonus) rate = GetDropRate(firstSd, mob, rate, dropModifier, bc, factor: 10, size: size);
                if (rnd.Next(MapDropDb.MaxRate) >= rate) continue; // rnd_chance(final_rate, 100000)
                drop(DropItem(map, it, entry), mob, Math.Max(1, rate / 10)); // autoloot compares with n/10000
            }
        }
        Roll(drops.Globals.Values);
        if (drops.Specific.TryGetValue(mob.Id, out var own)) Roll(own.Values);
    }

    private sealed class LootEntry(Player p, long damage)
    {
        public Player Player { get; } = p;
        public long Damage { get; set; } = damage;
    }

    /// <summary>
    /// The loot priority part of mob_dead (mob.cpp:2952-2956, 2985-3066): the players in the damage log on the map, the
    /// first / second / third by damage (the first attacker gets first_attack_loot_bonus % of the total), the attacker
    /// count, the total damage and homkillonly.
    /// </summary>
    private static (Player? First, Player? Second, Player? Third, Player?[] Eligible, int Count, long TotalDamage, bool HomKillOnly) Priority(
        MapInstance map, IReadOnlyList<(Player Player, long Damage)> damageLog, Player? sd, long selfDamage, BattleConfig bc,
        IReadOnlyList<int>? logFlags)
    {
        Player? first = sd, second = null, third = null;
        var eligible = new Player?[damageLog.Count];
        var lootDmg = new List<LootEntry>();
        var count = selfDamage > 0 ? 1 : 0; // Self damage counts as exp tap
        long totalDamage = Math.Max(0, selfDamage);
        for (var i = 0; i < damageLog.Count; i++)
        {
            var (p, d) = damageLog[i];
            totalDamage = d > 0 && totalDamage > long.MaxValue - d ? long.MaxValue : totalDamage + d;
            if (p.Map != map || !p.OnMap) continue; // offline or on another map
            count++;
            if (p.Character.Hp <= 0) continue;   // dead
            eligible[i] = p;
            if (lootDmg.Find(l => l.Player == p) is { } existing) existing.Damage += d;
            else lootDmg.Add(new LootEntry(p, d));
        }
        if (lootDmg.Count > 0)
        {
            // The first attacker gets first_attack_loot_bonus % of the total damage for loot priority.
            lootDmg[0].Damage += totalDamage * bc.Get("first_attack_loot_bonus", 30) / 100;
            lootDmg = [.. lootDmg.OrderByDescending(l => l.Damage)];
            first = lootDmg[0].Player;
            if (lootDmg.Count > 1) second = lootDmg[1].Player;
            if (lootDmg.Count > 2) third = lootDmg[2].Player;
        }

        // homkillonly (mob.cpp:3066): every counted entry is a homunculus's (dmgbltypes is BL_HOM alone)
        var homKillOnly = logFlags is not null && eligible.Any(e => e is not null)
            && eligible.Select((e, i) => e is null || logFlags[i] == MobDamageLogEntry.FlagHomun).All(x => x);
        return (first, second, third, eligible, count, totalDamage, homKillOnly);
    }

    /// <summary>
    /// mob_dead without rewards ((type &amp; 3) == 3, or a player's summon that gives neither): the looted items still go
    /// through mob_item_drop with the loot priority (autoloot, rate 10000, mob.cpp:3233-3249), then "Loot MUST drop!"
    /// (mob.cpp:3431-3435) with the first / second / third as the floor items' owners.
    /// </summary>
    public static void DropLooted(MapInstance map, GameData data, MobData mob, int x, int y,
        IReadOnlyList<(Player Player, long Damage)> damageLog, Player? killer, long selfDamage,
        IReadOnlyList<(InventoryItem Item, MobData? Mob)> looted, IReadOnlyList<int>? logFlags, IBattleRandom rnd)
    {
        if (looted.Count == 0) return;
        var bc = data.Battle;
        var sd = killer is not null && killer.Map == map ? killer : null;
        var (first, second, third, _, _, _, homKillOnly) = Priority(map, damageLog, sd, selfDamage, bc, logFlags);
        var now = PlayerIdle.Now(map);
        var loot = looted.Where(l => !AutoLoot.TryLoot(map, data, first, second, third, l.Item, 10000, homKillOnly, now, mob.Id)).ToList();
        if (loot.Count == 0) return;
        int c1 = first?.CharId ?? 0, c2 = second?.CharId ?? 0, c3 = third?.CharId ?? 0;
        var delay = bc.Get("delay_battle_damage", 1) == 0 ? 500 : 0;
        map.Actor.AddTimer(map.Now + delay, _ => ProcessDropList(map, data, x, y, c1, c2, c3, loot, loot: true, rnd));
    }

    /// <summary>
    /// The reward part of mob_dead. Call on the map's actor after the monster died at (x, y).
    /// damageLog is md->dmglog in order of first hit (one entry per player). level is md->level.
    /// killer is the player whose hit killed it (rathena src; null for scripts or non-players).
    /// selfDamage is the MDLF_SELF entry mob_revive logs (the HP a revived monster came back without, mob.cpp:3669-3670):
    /// it counts in the total damage and as one attacker (mob.cpp:2991-2996). rebirth is md->state.rebirth: one less attacker
    /// per share (mob.cpp:3124-3125) and no item drops (3251).
    /// </summary>
    public static void Distribute(MapInstance map, MobData mob, int level, int x, int y,
        IReadOnlyList<(Player Player, long Damage)> damageLog, GameData data, Player? killer = null, IBattleRandom? random = null,
        IReadOnlyList<long>? damageTanked = null, long selfDamage = 0, bool rebirth = false,
        IReadOnlyList<(InventoryItem Item, MobData? Mob)>? looted = null, int size = 0, IReadOnlyList<int>? logFlags = null)
    {
        var rnd = random ?? SharedBattleRandom.Instance;
        var bc = data.Battle;
        var sd = killer is not null && killer.Map == map ? killer : null;
        var (first, second, third, eligible, count, totalDamage, homKillOnly) = Priority(map, damageLog, sd, selfDamage, bc, logFlags);
        var dmg = damageLog.Select(e => e.Damage).ToArray();
        var idleNow = PlayerIdle.Now(map);

        var mvp = MvpPlayer(map, mob, damageLog, damageTanked, first, bc);

        if (bc.Get("exp_calc_type", 0) == 2 && count > 1 && dmg.Length > 0)
        {
            totalDamage += dmg[0];
            dmg[0] += dmg[0];
        }

        // Experience
        var pt = new List<(int Id, Social.PartyView Party, long BaseExp, long JobExp, int Zeny)>(); // mob_dead pt[]
        var bonus = 100;
        if (bc.Get("mobs_level_up", 0) != 0 && level > mob.Level) bonus += (level - mob.Level) * bc.Get("mobs_level_up_exp_rate", 1);
        if (sd is not null) bonus += Skills.BardSkills.ExpBonus(sd.Sc); // SC_RICHMANKIM (mob.cpp:3090-3091, RENEWAL)
        if (sd is not null) bonus += Skills.TaekwonSkills.BlessExpBonus(map, sd, mob.Id); // SG_*_BLESS (mob.cpp:3093-3100)
        // The map's flags (mob.cpp:3079-3081, 3155-3178): "noexp", "pvp" with pvp_exp off, and the rates of "bexp" / "jexp"
        var flags = map.World?.MapFlags;
        bool Flag(int f) => flags?.On(map.Name, f) == true;
        var (noBase, noJob) = (Flag(MapFlags.NoBaseExp), Flag(MapFlags.NoJobExp));
        var noExp = (noBase && noJob) || (Flag(MapFlags.Pvp) && bc.Get("pvp_exp", 1) == 0);
        var (baseRate, jobRate) = (flags?.ExpRate(map.Name, MapFlags.BaseExpRate) ?? 100, flags?.ExpRate(map.Name, MapFlags.JobExpRate) ?? 100);
        for (var i = 0; i < damageLog.Count && !noExp; i++)
        {
            if (eligible[i] is not { } tsd) continue;
            double per = bc.Get("exp_calc_type", 0) == 1 || totalDamage == 0
                ? (double)dmg[i] / mob.Status.MaxHp
                : (double)dmg[i] / totalDamage;
            if (per > 1) per = 1;
            if (rebirth) count--; // Exclude rebirth tap from this calculation
            var attackerBonus = bc.Get("exp_bonus_attacker", 25);
            if (count > 1 && attackerBonus != 0)
            {
                var maxAttacker = bc.Get("exp_bonus_max_attacker", 12);
                if (count > maxAttacker) count = maxAttacker;
                per += per * ((count - 1) * attackerBonus) / 100.0;
            }
            // change experience for different sized monsters [Valaris] (mob.cpp:3133-3143)
            if (bc.Get("mob_size_influence", 0) != 0)
            {
                if (size == 1) per /= 2.0; // SZ_MEDIUM
                else if (size == 2) per *= 2.0; // SZ_BIG
            }

            var zeny = 0;
            if (bc.Get("zeny_from_mobs", 0) != 0 && level > 0)
            {
                zeny = (int)((level + rnd.Next(level)) * per * bonus / 100.0);
                if (mob.IsMvp) zeny *= rnd.Next(250);
            }

            long baseExp = 0, jobExp = 0;
            if (mob.BaseExp != 0 && !noBase)
            {
                var exp = per == 1 ? mob.BaseExp : mob.BaseExp * per; // apply_rate2(base_exp, per, 1)
                exp = ApplyRateD(exp, bonus);
                baseExp = (long)Math.Clamp(ApplyRateD(exp, baseRate), 1, Experience.MaxExp);
            }
            if (mob.JobExp != 0 && !noJob)
            {
                var exp = per == 1 ? mob.JobExp : mob.JobExp * per;
                exp = ApplyRateD(exp, bonus);
                jobExp = (long)Math.Clamp(ApplyRateD(exp, jobRate), 1, Experience.MaxExp);
            }
            // mob.cpp:3177-3178: a homunculus-only kill gives an idle master (hom_idle_no_share, pc_isidle_hom) nothing
            if ((baseExp > 0 || jobExp > 0) && logFlags?[i] == MobDamageLogEntry.FlagHomun && homKillOnly
                && bc.Get("hom_idle_no_share", 0) != 0 && PlayerIdle.IdleForHom(tsd, bc, idleNow))
                baseExp = jobExp = 0;

            // Ported from rathena src/map/mob.cpp:3180-3200 (commit 1c33058), GPL-3.0: an even-share party pools it
            var flag = true;
            if ((tsd.Character.PartyId ?? 0) is > 0 and var temp)
            {
                var j = pt.FindIndex(e => e.Id == temp);
                if (j < 0)
                {
                    if (map.Social?.Parties.Get(temp) is { Exp: not 0 } party)
                    {
                        pt.Add((temp, party, baseExp, jobExp, zeny));
                        flag = false;
                    }
                }
                else
                {
                    pt[j] = (pt[j].Id, pt[j].Party, AddCap(pt[j].BaseExp, baseExp), AddCap(pt[j].JobExp, jobExp), pt[j].Zeny + zeny);
                    flag = false;
                }
            }
            if (baseExp != 0 && tsd.Homun is { } hd) // homunculi only receive 10 % of the exp
                HomunculusPort.GainExp(map, hd, baseExp * bc.Get("homunculus_exp_gain", 10) / 100, data, map.Random);
            if (!flag) continue; // the party shares it below
            if (baseExp > 0 || jobExp > 0)
            {
                var rate = data.LevelPenalty.Mod(tsd, PenaltyType.Exp, mob, level); // RENEWAL_EXP
                if (rate != 100)
                {
                    if (baseExp != 0) baseExp = Math.Clamp(ApplyRate(baseExp, (long)rate), 1, Experience.MaxExp);
                    if (jobExp != 0) jobExp = Math.Clamp(ApplyRate(jobExp, (long)rate), 1, Experience.MaxExp);
                }
                Experience.Gain(tsd, data, baseExp, jobExp, Experience.GainFlag.None, level, mob);
            }
            if (zeny > 0) Experience.GetZeny(tsd, zeny);
        }
        foreach (var e in pt) // party share
            Social.PartyRewards.ExpShare(map, e.Party, mob, level, e.BaseExp, e.JobExp, e.Zeny, data);

        // mob_item_drop (mob.cpp:2582-2620): autoloot takes an item before it joins the drop list (Items/AutoLoot.cs)
        var lootNow = PlayerIdle.Now(map);
        void ItemDrop(List<(InventoryItem Item, MobData? Mob)> list, InventoryItem item, MobData? from, int dropRate)
        {
            if (!AutoLoot.TryLoot(map, data, first, second, third, item, dropRate, homKillOnly, lootNow, mob.Id)) list.Add((item, from));
        }
        // the items a looter picked up go first, with rate 10000 (mob.cpp:3242-3249)
        var loot = new List<(InventoryItem Item, MobData? Mob)>();
        foreach (var (item, from) in looted ?? []) ItemDrop(loot, item, from, 10000);

        // Item drops
        var drops = new List<(InventoryItem Item, MobData? Mob)>();
        void Drop(InventoryItem item, MobData? from, int dropRate) => ItemDrop(drops, item, from, dropRate);
        var dropModifier = data.LevelPenalty.Mod(first ?? second ?? third, PenaltyType.Drop, mob, level); // RENEWAL_DROP
        var noDrops = rebirth || Flag(MapFlags.NoMobLoot); // mob.cpp:3251
        if (sd is not null && !noDrops) AddDropBonuses(map, data, sd, mob, level, Drop, rnd); // bAddMonsterDropItem..., get_zeny_num
        foreach (var entry in noDrops ? [] : mob.Drops)
        {
            if (entry.ItemId == 0 || data.Items.Get(entry.ItemId) is not { } it) continue;
            var rate = AdjustedDropRate(mob, entry, it, bc);
            if (rate == 0) continue; // removed at load time in rathena
            var dropRate = GetDropRate(sd, mob, rate, dropModifier, bc, size: size);
            if (rnd.Next(10000) >= dropRate) continue;
            if (first is not null && it.Type == ItemType.PetEgg)
            {
                Units.PetPort.CreateEgg(first, data, it.Id); // mob.cpp:3338-3341 pet_create_egg (Units/PetPort.cs)
                continue;
            }
            // By popular demand, use base drop rate for autoloot code (mob.cpp:3352-3354)
            Drop(DropItem(map, it, entry), mob, bc.Get("autoloot_adjust", 0) != 0 ? dropRate : rate);
        }
        if (!noDrops) OreDiscovery(map, data, first, mob, Drop);
        if (!noDrops) MapDropRolls(map, data, first, mob, dropModifier, size, Drop, rnd);
        // the items a looter picked up (mob.cpp:3233-3249) drop in the same timer, after the drops (mob_delay_item_drop 2556-2574)
        if (drops.Count > 0 || loot.Count > 0)
        {
            int c1 = first?.CharId ?? 0, c2 = second?.CharId ?? 0, c3 = third?.CharId ?? 0;
            var delay = bc.Get("delay_battle_damage", 1) == 0 ? 500 : 0;
            map.Actor.AddTimer(map.Now + delay, _ =>
            {
                if (drops.Count > 0) ProcessDropList(map, data, x, y, c1, c2, c3, drops, loot: false, rnd);
                if (loot.Count > 0) ProcessDropList(map, data, x, y, c1, c2, c3, loot, loot: true, rnd);
            });
        }

        // MVP reward
        if (mvp is not null)
        {
            map.SendArea(mvp.X, mvp.Y, new ZcMvp { Aid = (uint)mvp.Id }); // clif_mvp_effect
            if (mob.MvpExp > 0 && !noBase) // mob.cpp:3445
            {
                var mexp = mob.MvpExp;
                var penalty = data.LevelPenalty.Mod(mvp, PenaltyType.MvpExp, mob, level);
                mexp = Math.Clamp(ApplyRate(mexp, (long)penalty), 0, Experience.MaxExp);
                var attackerBonus = bc.Get("exp_bonus_attacker", 25);
                if (attackerBonus > 0 && count > 1)
                {
                    var maxAttacker = bc.Get("exp_bonus_max_attacker", 12);
                    if (count > maxAttacker) count = maxAttacker;
                    mexp += mexp * (attackerBonus * (count - 1)) / 100;
                }
                mexp = Math.Clamp(mexp, 1, Experience.MaxExp);
                // clif_mvp_exp (clif.cpp:8595-8601): PACKETVER >= 20131223 sends no ZC_MVP_GETTING_SPECIAL_EXP, only
                // msg 717 in COLOR_CYAN (0x00FFFF as BGR) when mvp_exp_reward_message is on (conf/battle/client.conf:132, default no).
                if (bc.Get("mvp_exp_reward_message", 0) != 0)
                    mvp.Send(new ZcNpcChat
                    {
                        Gid = (uint)mvp.Id, Color = 0xFFFF00,
                        Message = System.Text.Encoding.Latin1.GetBytes($"Congratulations! You are the MVP! Your reward EXP Points are {mexp} !!\0"),
                    });
                Experience.Gain(mvp, data, mexp, 0, Experience.GainFlag.None, level, mob);
            }

            var list = Flag(MapFlags.NoMvpLoot) ? [] : mob.MvpDrops.ToList(); // mob.cpp:3468
            var mode = bc.Get("item_drop_mvp_mode", 0);
            if (mode == 1) // rnd_vector_order
                for (var i = list.Count - 1; i > 0; i--)
                {
                    var j = rnd.Next(i + 1);
                    (list[i], list[j]) = (list[j], list[i]);
                }
            var mvpPenalty = data.LevelPenalty.Mod(mvp, PenaltyType.MvpDrop, mob, level);
            foreach (var entry in list)
            {
                if (entry.ItemId == 0 || data.Items.Get(entry.ItemId) is not { } it) continue;
                var temp = AdjustedMvpDropRate(entry, bc);
                if (temp == 0) continue;
                temp = (int)Math.Clamp(ApplyRate((long)temp, mvpPenalty), 0, 10000);
                if (temp != 10000)
                {
                    if (temp <= 0 && bc.Get("drop_rate0item", 0) == 0) temp = 1;
                    if (rnd.Next(10000) >= temp) continue;
                }
                var item = DropItem(map, it, entry); // mob.cpp:3518
                mvp.Send(new ZcMvpGettingItem { ItemId = (uint)it.Id });
                var flag = InventoryOps.Add(mvp, data, item, 1);
                if (flag != AddItemResult.Success)
                {
                    mvp.Send(new ZcItemPickupAck
                    {
                        Index = 2, Count = 0, Result = (byte)flag,
                        Slot = new Equipslotinfo(), OptionData = Enumerable.Range(0, 5).Select(_ => new ItemOptions()).ToArray(),
                    });
                    FloorItems.Add(map, data, item, 1, mvp.X, mvp.Y, mvp.CharId, second?.CharId ?? 0, third?.CharId ?? 0, 1, null, true, Dir.Center, 0, rnd);
                }
                if (it.DropAnnounce) SpecialItemBroadcast.MonsterItem(map.World, data, mvp, it.Id, mob.Id); // mob.cpp:3525-3526
                if (mode != 2) break;
            }
        }
    }

    /// <summary>mob_data::get_mvp_player: highest damage among living players on the map (MVPs only).</summary>
    /// <remarks>mob_data::get_mvp_player (mob.cpp:2910-2926) compares dmg + dmg_tanked of each entry (review M8).</remarks>
    internal static Player? MvpPlayer(MapInstance map, MobData mob, IReadOnlyList<(Player Player, long Damage)> log, IReadOnlyList<long>? tanked,
        Player? first, BattleConfig bc)
    {
        if (!mob.IsMvp) return null;
        if (bc.Get("mvp_to_loot_priority", 0) != 0) return first;
        long best = 0;
        Player? mvp = null;
        for (var i = 0; i < log.Count; i++)
        {
            var (p, d) = log[i];
            if (p.Map != map || !p.OnMap || p.Character.Hp <= 0) continue;
            var t = tanked is not null && i < tanked.Count ? tanked[i] : 0;
            var sum = t > long.MaxValue - d ? long.MaxValue : d + t; // util::safe_addition_cap
            if (best >= sum) continue;
            best = sum;
            mvp = p;
        }
        return mvp;
    }

    /// <summary>mob_process_drop_list: the first drop lands on the centre, then SE, W, N in turn (loot starts north).</summary>
    internal static void ProcessDropList(MapInstance map, GameData data, int x, int y, int first, int second, int third,
        List<(InventoryItem Item, MobData? Mob)> items, bool loot, IBattleRandom rnd)
    {
        Dir dir = loot ? Dir.North : Dir.Center;
        foreach (var (item, mob) in items)
        {
            if (FloorItems.Add(map, data, item, item.Amount, x, y, first, second, third, 4, mob, !loot, dir, BlChar | BlType.Pet, rnd) is { } f)
                f.Looted = loot;
            dir = dir is Dir.Center or Dir.North ? Dir.SouthEast : dir == Dir.SouthEast ? Dir.West : Dir.North;
        }
    }
}

// Party experience and loot sharing. Ported from rathena (commit 1c33058), GPL-3.0:
// src/map/party.cpp party_exp_share 1238-1296 (RENEWAL_EXP level penalty per member)
// and party_share_loot 1298-1363; the party part of src/map/pc.cpp pc_takeitem
// 6203-6244 (loot priority for party members of the top attackers).
//
// idle_no_share is pc_isidle_party (Units/PlayerIdle.cs, feat46).
// Left out: clif_party_show_picker
// (packet 0x02b8 is not in the 20260219 length table), homunculus shares.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Social;

public static class PartyRewards
{
    /// <summary>battle_config.idle_no_share &amp;&amp; pc_isidle_party (party.cpp:1253, 1315, 1332).</summary>
    private static bool Idle(Player p, BattleConfig bc) => PlayerIdle.IdleForParty(p, bc, PlayerIdle.Now(p));

    /// <summary>
    /// party_exp_share: the party's pooled exp and zeny split evenly between the members alive on the
    /// monster's map, each then reduced by their own Renewal level penalty. Map queue.
    /// </summary>
    public static void ExpShare(MapInstance map, PartyView p, MobData mob, int level, long baseExp, long jobExp, int zeny, GameData data)
    {
        var bc = data.Battle;
        var sd = p.OnlinePlayers.Where(s => s.Map == map && s.OnMap && s.Character.Hp > 0 && !Idle(s, bc)).ToList();
        var c = sd.Count;
        if (c < 1) return;
        baseExp /= c;
        jobExp /= c;
        zeny /= c;
        var evenBonus = bc.Get("party_even_share_bonus", 0);
        if (evenBonus != 0 && c > 1)
        {
            double bonus = 100 + evenBonus * (c - 1);
            if (baseExp != 0) baseExp = (long)Math.Clamp(baseExp * bonus / 100, 0, Experience.MaxExp);
            if (jobExp != 0) jobExp = (long)Math.Clamp(jobExp * bonus / 100, 0, Experience.MaxExp);
            if (zeny != 0) zeny = (int)Math.Clamp(zeny * bonus / 100, int.MinValue, int.MaxValue);
        }
        foreach (var s in sd)
        {
            long baseGained = baseExp, jobGained = jobExp;
            if (baseExp != 0 || jobExp != 0)
            {
                var rate = data.LevelPenalty.Mod(s, PenaltyType.Exp, mob, level);
                if (rate != 100)
                {
                    if (baseExp != 0) baseGained = Math.Clamp(MobRewards.ApplyRate(baseExp, rate), 1, Experience.MaxExp);
                    if (jobExp != 0) jobGained = Math.Clamp(MobRewards.ApplyRate(jobExp, rate), 1, Experience.MaxExp);
                }
            }
            Experience.Gain(s, data, baseGained, jobGained, Experience.GainFlag.None, level, mob);
            if (zeny != 0) Experience.GetZeny(s, zeny);
        }
    }

    /// <summary>
    /// pc_takeitem's wait: whose loot priority applies to sd. With shared pickup (item &amp; 1) a party
    /// member of an online top attacker waits like that attacker; without it only the attackers themselves count.
    /// </summary>
    public static long ItemGetTick(GameWorld? world, Player sd, FloorItem fitem, PartyView? p)
    {
        var share = p is not null && (p.Item & 1) != 0;
        var charId = sd.CharId;
        if (fitem.FirstGetCharId == 0 || fitem.FirstGetCharId == charId) return 0;
        if (fitem.SecondGetCharId > 0 && fitem.SecondGetCharId == charId && !share) return fitem.FirstGetTick;
        if (fitem.ThirdGetCharId > 0 && fitem.ThirdGetCharId == charId && !share) return fitem.SecondGetTick;
        if (share && world is not null)
        {
            // only while the top attackers are online do their party members get the priority
            var pid = sd.Character.PartyId ?? 0;
            Player? first = fitem.FirstGetCharId > 0 ? world.OnlineByChar(fitem.FirstGetCharId) : null;
            Player? second = fitem.SecondGetCharId > 0 ? world.OnlineByChar(fitem.SecondGetCharId) : null;
            Player? third = fitem.ThirdGetCharId > 0 ? world.OnlineByChar(fitem.ThirdGetCharId) : null;
            if (first is not null && first.Character.PartyId == pid) return 0;
            if (second is not null && second.Character.PartyId == pid) return fitem.FirstGetTick;
            if (third is not null && third.Character.PartyId == pid) return fitem.SecondGetTick;
        }
        return fitem.ThirdGetTick;
    }

    /// <summary>
    /// party_share_loot: with random share (item &amp; 2) a member alive on the picker's map gets the item;
    /// whoever cannot carry it is skipped. Otherwise (or when nobody could take it) the picker takes it.
    /// Returns the pc_additem result for the picker (Success when someone got it) and who got it.
    /// </summary>
    public static (AddItemResult Result, Player? Target) ShareLoot(PartyService? parties, PartyView? p, Player sd, InventoryItem item, int amount,
        int firstCharId, GameData data, IRandom rnd)
    {
        var bc = data.Battle;
        Player? target = null;
        var shareType = bc.Get("party_item_share_type", 0);
        if (p is not null && (p.Item & 2) != 0 && (firstCharId != 0 || (shareType & 1) == 0))
        {
            bool Eligible(Player m) => m.Map == sd.Map && m.OnMap && m.Character.Hp > 0 && !Idle(m, bc);
            if ((shareType & 2) != 0 && parties is not null)
                target = parties.RoundRobin(p.Id, m => Eligible(m) && InventoryOps.Add(m, data, item, amount) == AddItemResult.Success);
            else
            {
                var psd = p.OnlinePlayers.Where(Eligible).ToList();
                var count = psd.Count;
                while (count > 0)
                {
                    var i = rnd.Between(0, count - 1);
                    if (InventoryOps.Add(psd[i], data, item, amount) != AddItemResult.Success)
                    {
                        psd[i] = psd[count - 1]; // discard this receiver
                        count--;
                    }
                    else
                    {
                        target = psd[i];
                        break;
                    }
                }
            }
        }
        if (target is null)
        {
            var flag = InventoryOps.Add(sd, data, item, amount);
            if (flag != AddItemResult.Success) return (flag, null);
            target = sd;
        }
        return (AddItemResult.Success, target);
    }
}

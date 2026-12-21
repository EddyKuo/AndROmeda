// The roulette window. Ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0:
// roulette_generate_bonus 20832-20850, clif_roulette_open 20854-20874, clif_parse_roulette_open 20878-20887,
// clif_roulette_info 20892-20915, clif_parse_roulette_info 20919-20928, clif_parse_roulette_close 20932-20943,
// clif_roulette_recvitem_ack 20945-20958, clif_roulette_getitem 20964-21013, clif_roulette_generate 21016-21031,
// clif_parse_roulette_generate 21035-21099, clif_parse_roulette_item 21103-21136; enums clif.hpp:106-123;
// points pc.cpp:2385-2390 (pc_reg_received) and pc_setreg2(ROULETTE_*_VAR) as in pc_setparam 10606-10617.
// The prize is written like the other economy changes (EconomyCommit, PRD §3.2 #8).
// Left out: log_pick (LOG_TYPE_ROULETTE); the reload of the table at run time (@reloaditemdb).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Items;

/// <summary>GENERATE_ROULETTE_ACK (clif.hpp:118-123).</summary>
public enum RouletteGenerate : byte { Success = 0, Failed = 1, NoEnoughPoint = 2, Losing = 3 }

/// <summary>RECV_ROULETTE_ITEM_REQ (clif.hpp:106-111).</summary>
public enum RouletteRecv : byte { Success = 0, Failed = 1, OverCount = 2, OverWeight = 3 }

public static class Roulette
{
    public const string BronzeVar = "RouletteBronze", SilverVar = "RouletteSilver", GoldVar = "RouletteGold"; // pc.hpp:54-56
    private const int MsgRouletteDisabled = 1497;

    public static bool Enabled(GameData data) => data.Battle.Get("feature.roulette", 1) != 0;
    private static bool BonusEnabled(GameData data) => data.Battle.Get("feature.roulette_bonus_reward", 1) != 0;

    /// <summary>pc_reg_received: read the points once from the character variables.</summary>
    public static ItemUiState Points(GameWorld world, Player p)
    {
        var st = ItemUiState.Of(p);
        if (st.RoulettePointsLoaded || world.CharVariables is not { } vars || !vars.IsLoaded(p.CharId)) return st;
        st.RouletteBronze = (int)vars.GetNum(p.CharId, BronzeVar);
        st.RouletteSilver = (int)vars.GetNum(p.CharId, SilverVar);
        st.RouletteGold = (int)vars.GetNum(p.CharId, GoldVar);
        st.RoulettePointsLoaded = true;
        return st;
    }

    /// <summary>pc_setparam SP_ROULETTE_* / the generate step: the copy and pc_setreg2.</summary>
    public static void SetPoints(GameWorld world, Player p, int? gold = null, int? silver = null, int? bronze = null)
    {
        var st = Points(world, p);
        if (gold is { } g) { st.RouletteGold = g; world.CharVariables?.SetNum(p.CharId, GoldVar, g); }
        if (silver is { } s) { st.RouletteSilver = s; world.CharVariables?.SetNum(p.CharId, SilverVar, s); }
        if (bronze is { } b) { st.RouletteBronze = b; world.CharVariables?.SetNum(p.CharId, BronzeVar, b); }
    }

    /// <summary>clif_messagecolor(sd, color_table[COLOR_RED], msg_txt(sd,1497), false, SELF).</summary>
    private static void Disabled(Player p) =>
        p.Send(new ZcNpcChat { Gid = (uint)p.Id, Color = 0x0000FF, Message = System.Text.Encoding.Latin1.GetBytes("Roulette is disabled\0") }); // msg 1497, RGB FF0000 as BGR

    /// <summary>roulette_generate_bonus.</summary>
    public static void GenerateBonus(GameData data, ItemUiState st, IRandom rnd)
    {
        if (BonusEnabled(data) && st.RouletteBonusItemId == 0)
        {
            var nextStage = 0;
            if (st.RouletteBronze > 0) nextStage = 0;
            else if (st.RouletteSilver > 9) nextStage = 2;
            else if (st.RouletteGold > 9) nextStage = 4;
            // Get bonus item stage only from current stage or higher
            var rewardStage = rnd.Between(nextStage, RouletteDb.MaxLevel - 1);
            var level = data.ItemUi.Roulette.Level(rewardStage);
            st.RouletteBonusItemId = level[rnd.Next(level.Count)].ItemId;
        }
        else st.RouletteBonusItemId = 0;
    }

    /// <summary>clif_roulette_open (also buildin_open_roulette).</summary>
    public static void Open(GameWorld world, Player p, IRandom rnd)
    {
        var st = Points(world, p);
        GenerateBonus(world.Data, st, rnd);
        st.RouletteOpen = true;
        p.Send(new ZcAckOpenRoulette
        {
            Result = 0, Serial = 0,
            Step = (sbyte)(st.RouletteClaimPrize ? st.RouletteStage - 1 : 0),
            Idx = (sbyte)(st.RouletteClaimPrize ? st.RoulettePrizeIdx : -1),
            AdditionItemId = (uint)st.RouletteBonusItemId,
            GoldPoint = st.RouletteGold, SilverPoint = st.RouletteSilver, BronzePoint = st.RouletteBronze,
        });
    }

    /// <summary>clif_parse_roulette_open.</summary>
    public static void ParseOpen(GameWorld world, Player p, IRandom rnd)
    {
        if (!Enabled(world.Data)) { Disabled(p); return; }
        Open(world, p, rnd);
    }

    /// <summary>clif_roulette_info: every cell of the 7 levels (9 + 8 + ... + 3 = 42).</summary>
    public static ZcAckRouletteInfo Info(GameData data)
    {
        var pkt = new ZcAckRouletteInfo { RouletteSerial = 1 };
        for (var i = 0; i < RouletteDb.MaxLevel; i++)
        {
            var level = data.ItemUi.Roulette.Level(i);
            for (var j = 0; j < RouletteDb.MaxColumns - i && j < level.Count; j++)
                pkt.ItemInfo.Add(new RouletteItemInfo { Row = (ushort)i, Position = (ushort)j, ItemId = (uint)level[j].ItemId, Count = (ushort)level[j].Amount });
        }
        return pkt;
    }

    /// <summary>clif_parse_roulette_info.</summary>
    public static void ParseInfo(GameData data, Player p)
    {
        if (!Enabled(data)) { Disabled(p); return; }
        p.Send(Info(data));
    }

    /// <summary>clif_parse_roulette_close (no answer).</summary>
    public static void ParseClose(GameData data, Player p)
    {
        if (!Enabled(data)) { Disabled(p); return; }
        ItemUiState.Of(p).RouletteOpen = false;
    }

    /// <summary>
    /// clif_roulette_getitem: gives the prize (twice the amount when it is the bonus item), then resets the game.
    /// Returns the pc_additem result. When the add was not written (the database write failed, or a cross-map trade of
    /// the player is not settled yet) nothing changes, the bonus included: the prize waits and Invalid is returned.
    /// </summary>
    public static AddItemResult GetItem(GameWorld world, Player p, IRandom rnd)
    {
        var data = world.Data;
        var st = Points(world, p);
        if (st.RoulettePrizeIdx < 0) return AddItemResult.Invalid; // RECV_ITEM_FAILED (1) is ADDITEM_INVALID's value
        var cell = data.ItemUi.Roulette.Level(st.RoulettePrizeStage)[st.RoulettePrizeIdx];
        // clif.cpp:20979-20997, worked out on a copy: the bonus is spent only with the claim
        var factor = 1;
        var bonus = st.RouletteBonusItemId;
        if (bonus != 0)
        {
            if (bonus == cell.ItemId && BonusEnabled(data) && (cell.Flag & 1) == 0)
            {
                factor = 2;
                bonus = 0; // reset the bonus item to trigger a new calculation
            }
            else
            {
                for (var i = 0; i < RouletteDb.MaxLevel && bonus != 0; i++)
                {
                    var level = data.ItemUi.Roulette.Level(i);
                    for (var j = 0; j < level.Count && bonus != 0; j++)
                        // reached a level at or above the first level with the bonus item: the chance is missed
                        if (level[j].ItemId == bonus && st.RoulettePrizeStage >= i) bonus = 0;
                }
            }
        }

        AddItemResult? res = null; // null: EconomyCommit refused before the add (an unsettled cross-map trade)
        var committed = EconomyCommit.Run(world.Economy, [p], () =>
        {
            res = InventoryOps.Add(p, data, new InventoryItem { NameId = cell.ItemId, Identify = true }, cell.Amount * factor);
            return res == AddItemResult.Success;
        });
        if (res is null || (res == AddItemResult.Success && !committed)) return AddItemResult.Invalid; // the prize stays

        // the add was done or refused by a game rule (full, overweight): rathena drops the prize then (clif.cpp:20999-21010)
        st.RouletteBonusItemId = bonus;
        if (st.RouletteBonusItemId == 0) GenerateBonus(data, st, rnd);
        st.RouletteClaimPrize = false;
        st.RoulettePrizeStage = 0;
        st.RoulettePrizeIdx = -1;
        st.RouletteStage = 0;
        return res.Value;
    }

    /// <summary>clif_roulette_generate.</summary>
    private static void SendGenerate(GameData data, Player p, ItemUiState st, RouletteGenerate result) => p.Send(new ZcAckGenerateRoulette
    {
        Result = (byte)result,
        Step = (ushort)st.RoulettePrizeStage,
        Idx = (ushort)(st.RoulettePrizeIdx == -1 ? 0 : st.RoulettePrizeIdx),
        AdditionItemId = BonusEnabled(data) ? (uint)st.RouletteBonusItemId : 0,
        RemainGold = st.RouletteGold, RemainSilver = st.RouletteSilver, RemainBronze = st.RouletteBronze,
    });

    /// <summary>clif_parse_roulette_generate: one spin. Null when ignored (disabled, or the previous spin still turns).</summary>
    public static RouletteGenerate? Generate(GameWorld world, Player p, IRandom rnd)
    {
        var data = world.Data;
        if (!Enabled(data)) { Disabled(p); return null; }
        var st = Points(world, p);
        var now = world.Clock.NowMs;
        if (st.RouletteTick != 0 && st.RouletteTick - now > 0) return null;

        if (st.RouletteClaimPrize) // the player has not claimed his prize yet
        {
            GetItem(world, p, rnd);
            // the claim was not written (GetItem keeps the prize then): stop before the spin changes anything, so the
            // prize is neither dropped at the last level nor overwritten by the next one. rathena has no failed write.
            if (st.RouletteClaimPrize)
            {
                SendGenerate(data, p, st, RouletteGenerate.Failed);
                return RouletteGenerate.Failed;
            }
        }

        if (st.RouletteStage >= RouletteDb.MaxLevel)
        {
            st.RouletteStage = 0;
            st.RouletteClaimPrize = false;
            st.RoulettePrizeStage = 0;
            st.RoulettePrizeIdx = -1;
        }

        RouletteGenerate result;
        if (st.RouletteStage == 0 && st.RouletteBronze <= 0 && st.RouletteSilver < 10 && st.RouletteGold < 10)
            result = RouletteGenerate.NoEnoughPoint;
        else
        {
            if (st.RouletteStage == 0)
            {
                if (st.RouletteBronze > 0) SetPoints(world, p, bronze: st.RouletteBronze - 1);
                else if (st.RouletteSilver > 9) { SetPoints(world, p, silver: st.RouletteSilver - 10); st.RouletteStage = 2; }
                else if (st.RouletteGold > 9) { SetPoints(world, p, gold: st.RouletteGold - 10); st.RouletteStage = 4; }
            }
            var level = data.ItemUi.Roulette.Level(st.RouletteStage);
            st.RoulettePrizeStage = st.RouletteStage;
            st.RoulettePrizeIdx = rnd.Next(level.Count);
            st.RouletteClaimPrize = true;
            st.RouletteTick = now + Math.Max(1, RouletteDb.MaxColumns - st.RoulettePrizeStage - 3) * 1000L;
            if ((level[st.RoulettePrizeIdx].Flag & 1) != 0)
            {
                result = RouletteGenerate.Losing;
                st.RouletteStage = 0;
            }
            else
            {
                result = RouletteGenerate.Success;
                st.RouletteStage++;
            }
        }
        SendGenerate(data, p, st, result);
        return result;
    }

    /// <summary>clif_parse_roulette_item: claim the prize. Null when ignored (disabled or still turning).</summary>
    public static RouletteRecv? Claim(GameWorld world, Player p, IRandom rnd)
    {
        var data = world.Data;
        if (!Enabled(data)) { Disabled(p); return null; }
        var st = Points(world, p);
        if (st.RouletteTick != 0 && st.RouletteTick - world.Clock.NowMs > 0) return null;
        var type = RouletteRecv.Failed;
        if (st.RouletteClaimPrize && st.RoulettePrizeIdx != -1)
            type = GetItem(world, p, rnd) switch
            {
                AddItemResult.Success => RouletteRecv.Success,
                AddItemResult.Invalid or AddItemResult.OverItem or AddItemResult.OverAmount => RouletteRecv.OverCount,
                AddItemResult.Overweight => RouletteRecv.OverWeight,
                _ => RouletteRecv.Failed,
            };
        p.Send(new ZcRecvRouletteItem { Result = (byte)type, AdditionItemId = (uint)st.RouletteBonusItemId });
        return type;
    }
}

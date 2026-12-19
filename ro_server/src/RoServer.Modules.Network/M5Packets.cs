// Packets of the smaller M5 systems; Register adds their routes to the map server's router (like ItemUiPackets).
// Ported from rathena src/map/clif.cpp (commit 1c33058), GPL-3.0:
//  - 7392-7575 clif_parse_BankOpen, clif_parse_BankClose, clif_parse_BankCheck, clif_parse_BankDeposit,
//    clif_parse_BankWithdraw (feature.banking on, MF_NOBANK refuses)
//  - 17266-17300 clif_parse_cashshop_open_request, clif_parse_cashshop_close; 17398-17406
//    clif_parse_cashshop_list_request (once per login); 17548-17560 clif_parse_cashshop_buy
//  - 20646-20660 clif_parse_clan_chat
//  - 21870-21916 clif_parse_AchievementCheckReward, clif_parse_change_title (achievement.cpp achievement_check_reward)
//  - 17598-17650 clif_parse_Adopt_request, clif_parse_Adopt_reply
//  - 2317-2322 clif_parse_NPCShopClosed (CZ_NPC_TRADE_QUIT: sd->npc_shopid = 0)
// Work that changes a player runs on its map queue (MapActor routes). Left out: the "Banking is disabled" / "You cannot use the
// Bank on this map" / msg 451 chat lines (the request is ignored, as rathena does after printing them).
using RoServer.Bootstrap;
using RoServer.Core.Achievements;
using RoServer.Core.Api;
using RoServer.Core.Economy;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal static class M5Packets
{
    /// <summary>
    /// Adds the routes (MapServer.Routes.cs). Every MapActor route has JobGuard.OnMap: none of these clif_parse_* checks
    /// anything of its own before its work, so only clif_parse's sd->prev check (clif.cpp:25792) stops them, and here
    /// that is the job finding the player still on the map. The feature.banking check runs in the job, where rathena's
    /// parse function makes it, before the MF_NOBANK and account id checks.
    /// </summary>
    public static void Register(MapPacketRouter r, GameWorld world, GameApiFacade api)
    {
        int MapFlag(string map, int flag) => api.World.GetMapFlag(new CallContext(Caller.System), map, flag) is { Ok: true } x ? x.Value : 0;
        bool BankingOn() => world.Data.Battle.Get("feature.banking", 1) != 0;

        r
            // achievements
            .OnMapActor(CzReqAchReward.PacketId, JobGuard.OnMap, c =>
            {
                var id = (int)CzReqAchReward.Decode(c.Bytes).AchId;
                return _ => world.Achievements.ClaimReward(c.Player, id);
            })
            .OnMapActor(CzReqChangeTitle.PacketId, JobGuard.OnMap, c =>
            {
                var title = (int)CzReqChangeTitle.Decode(c.Bytes).TitleId;
                return _ => world.Achievements.ChangeTitle(c.Player, title);
            })

            // cash shop
            .OnMapActor(CzSeCashshopOpen1.PacketId, JobGuard.OnMap, c => CashShopOpen(c.Player, 0))
            .OnMapActor(CzSeCashshopOpen2.PacketId, JobGuard.OnMap, c => CashShopOpen(c.Player, (int)CzSeCashshopOpen2.Decode(c.Bytes).Tab))
            .OnMapActor(CzSeCashshopClose.PacketId, JobGuard.OnMap, c => _ => // clif_parse_cashshop_close (clif.cpp:17290-17296): the window and npc_shopid are reset
            {
                CashShopState.Of(c.Player).Open = false;
                NpcPlayerState.Of(c.Player).ShopId = 0;
            })
            .OnMapActor(CzNpcTradeQuit.PacketId, JobGuard.OnMap, c => _ => NpcPlayerState.Of(c.Player).ShopId = 0) // clif_parse_NPCShopClosed
            .OnMapActor(CzReqSchedulerCashitem.PacketId, JobGuard.OnMap, c => _ =>
            {
                var st = CashShopState.Of(c.Player);
                if (st.ListSent) return;
                foreach (var packet in CashShop.List(world.Data.CashShop)) c.Player.Send(packet);
                st.ListSent = true; // sale_notify_login: no sales (left out)
            })
            .OnMapActor(CzSePcBuyCashitemList.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzSePcBuyCashitemList.Decode(c.Bytes);
                // the length check of clif_parse_cashshop_buy: count must match the items sent
                if (x.Items.Count != x.Count) return null;
                var list = x.Items.Select(i => ((int)i.ItemId, (int)Math.Min(i.Amount, int.MaxValue), (int)i.Tab)).ToList();
                return _ => CashShop.BuyList(world, world.Data.CashShop, c.Player, (int)Math.Min(x.KafraPoints, int.MaxValue), list);
            })

            // bank
            .OnMapActor(CzReqOpenBanking.PacketId, JobGuard.OnMap, c =>
            {
                var aid = (int)CzReqOpenBanking.Decode(c.Bytes).Aid;
                return map =>
                {
                    if (!BankingOn()) return;
                    if (MapFlag(map.Name, Bank.MapFlagNoBank) != 0 || aid != c.Player.AccountId) return;
                    BankState.Of(c.Player).Open = true;
                    c.Player.Send(new ZcAckOpenBanking { Unknown = 0 });
                };
            })
            .OnMapActor(CzReqCloseBanking.PacketId, JobGuard.OnMap, c =>
            {
                var aid = (int)CzReqCloseBanking.Decode(c.Bytes).Aid;
                return _ =>
                {
                    if (aid != c.Player.AccountId) return;
                    BankState.Of(c.Player).Open = false;
                    c.Player.Send(new ZcAckCloseBanking { Unknown = 0 });
                };
            })
            .OnMapActor(CzReqBankingCheck.PacketId, JobGuard.OnMap, c =>
            {
                var aid = (int)CzReqBankingCheck.Decode(c.Bytes).Aid;
                return map =>
                {
                    if (!BankingOn()) return;
                    if (MapFlag(map.Name, Bank.MapFlagNoBank) != 0 || aid != c.Player.AccountId) return;
                    c.Player.Send(Bank.Check(world, c.Player));
                };
            })
            .OnMapActor(CzReqBankingDeposit.PacketId, JobGuard.OnMap, c =>
            {
                var req = CzReqBankingDeposit.Decode(c.Bytes);
                return map =>
                {
                    if (!BankingOn()) return;
                    if (MapFlag(map.Name, Bank.MapFlagNoBank) != 0 || (int)req.Aid != c.Player.AccountId) return;
                    var reason = Bank.Deposit(world, c.Player, Math.Max(0, req.Zeny));
                    c.Player.Send(Bank.DepositAck(world, c.Player, reason));
                };
            })
            .OnMapActor(CzReqBankingWithdraw.PacketId, JobGuard.OnMap, c =>
            {
                var req = CzReqBankingWithdraw.Decode(c.Bytes);
                return map =>
                {
                    if (!BankingOn()) return;
                    if (MapFlag(map.Name, Bank.MapFlagNoBank) != 0 || (int)req.Aid != c.Player.AccountId) return;
                    var reason = Bank.Withdraw(world, c.Player, Math.Max(0, req.Zeny));
                    c.Player.Send(Bank.WithdrawAck(world, c.Player, reason));
                };
            })

            // clan
            .OnConnection(CzClanChat.PacketId, RouteGate.OnMap, c => world.Clans.Message(c.Player, CzClanChat.Decode(c.Bytes).Message))

            // adoption
            .OnMapActor(CzReqJoinBaby.PacketId, JobGuard.OnMap, c =>
            {
                var aid = (int)CzReqJoinBaby.Decode(c.Bytes).Aid;
                return _ =>
                {
                    var sd = c.Player;
                    var baby = world.OnlineByAccount(aid);
                    var partner = sd.Character.PartnerId is > 0 and var pid ? world.OnlineByChar(pid) : null;
                    if (Family.TryAdopt(sd, partner, baby) == AdoptResponse.Allowed) Family.Request(baby!, sd, partner!.AccountId);
                };
            })
            .OnConnection(CzJoinBaby.PacketId, RouteGate.OnMap, c =>
            {
                var x = CzJoinBaby.Decode(c.Bytes);
                // pc_adoption changes three players that may be on different maps: off the map queue, the API puts each part on its own
                _ = Task.Run(() => api.AdoptReply(c.Player, (int)x.FatherAid, (int)x.MotherAid, x.Accepted != 0));
            });

        Action<MapInstance> CashShopOpen(Player p, int tab) => map =>
        {
            if (MapFlag(map.Name, CashShop.MapFlagNoCashShop) != 0) return; // msg 451 left out
            CashShopState.Of(p).Open = true;
            NpcPlayerState.Of(p).ShopId = -1; // clif.cpp:17284: npc_shopid set while the cash shop window is open
            p.Send(CashShop.Open(world, p, tab));
        };
    }
}

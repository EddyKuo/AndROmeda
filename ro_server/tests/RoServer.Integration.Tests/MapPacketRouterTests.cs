// MapPacketRouter (code review §4.3 axis A item 2, Wave 2; guards matched to rathena on 2026-12-18): the table of every
// client packet the map server takes. Started as the inventory of the old switch in Bootstrap/Network/MapServer.cs
// OnPacket (013d077, L70-615); the per-system dispatchers that switch fell back to (guilds, ItemUiPackets, M5Packets,
// SocialPackets, PetPackets, MarketPackets, CompanionPackets, BattlegroundPackets, FamePackets) are routes too now.
// rathena runs every clif_parse_* but clif_parse_LoadEndAck only while sd->prev != nullptr (clif.cpp:25788-25795), so
// the routes of the old switch all have RouteGate.OnMap and, on the map queue, JobGuard.OnMap; the "was" comments mark
// what 2026-12-18 changed. The per-system MapActor rows marked "was None (router3)" got JobGuard.OnMap the same way:
// their clif_parse_* functions (item windows, roulette, stylist, merge, achievements, cash shop, bank, adoption, party
// leave / expel) check nothing of their own before clif_parse's sd->prev check would have dropped them.
// No server needed.
using RoServer.Modules.Network;
using RoServer.Core;
using RoServer.Core.Data;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

public sealed class MapPacketRouterTests
{
    private const JobGuard OnMap = JobGuard.OnMap, None = JobGuard.None, Alive = JobGuard.Alive, Skill = JobGuard.SkillAllowed,
        CanAct = JobGuard.CanActNotSitting;

    /// <summary>Every route: (id, runs before LoadEnd, posts to the map queue, job guards).</summary>
    private static readonly (ushort Id, RouteGate Gate, bool Actor, JobGuard Guards)[] Table =
    [
        // MapServer.Routes.cs
        (CzNotifyActorinit.PacketId, RouteGate.Always, false, None),
        (CzRequestTime2.PacketId, RouteGate.OnMap, false, None), // was Always: clif.cpp:25792 drops it before the map
        (CzBlockingPlayCancel.PacketId, RouteGate.OnMap, true, OnMap), // was Always on the connection: dropped before the map, answered after the LoadEnd job
        (CzPingLive.PacketId, RouteGate.OnMap, false, None), // was Always and answered with ZC_PING_LIVE: clif_parse_dull (clif_packetdb.hpp:1944)
        (CzRequestMove2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzRequestAct2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzCancelLockon.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzRequestChat.PacketId, RouteGate.OnMap, false, None),
        (CzWhisper.PacketId, RouteGate.OnMap, false, None),
        (CzReqGiveMannerPoint.PacketId, RouteGate.OnMap, false, None), // rules47a: clif_parse_GMReqNoChat runs is_atcommand
        (CzDisconnectCharacter.PacketId, RouteGate.OnMap, false, None), // gm49: clif_parse_GMKick runs is_atcommand or posts the kill
        (CzItemCreate.PacketId, RouteGate.OnMap, false, None), // gm49: clif_parse_GM_Item_Monster runs is_atcommand
        (CzReqNextScript.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzChooseMenu.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzInputEditdlg.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzInputEditdlgstr.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzCloseDialog.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzContactnpc.PacketId, RouteGate.OnMap, true, OnMap),
        (CzAckSelectDealtype.PacketId, RouteGate.OnMap, true, OnMap),
        (CzPcPurchaseItemlist.PacketId, RouteGate.OnMap, true, OnMap),
        (CzNpcMarketPurchase.PacketId, RouteGate.OnMap, true, OnMap),
        (CzNpcMarketClose.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzNpcBarterMarketPurchase.PacketId, RouteGate.OnMap, true, OnMap),
        (CzNpcBarterMarketClose.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzNpcExpandedBarterMarketPurchase.PacketId, RouteGate.OnMap, true, OnMap),
        (CzNpcExpandedBarterMarketClose.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzPcBuyCashPointItem.PacketId, RouteGate.OnMap, true, OnMap),
        (CzPcSellItemlist.PacketId, RouteGate.OnMap, true, OnMap),
        (CzActiveQuest.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzMoveItemFromBodyToStore2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzMoveItemFromStoreToBody2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzCloseStore.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzReqExchangeItem.PacketId, RouteGate.OnMap, true, OnMap | Alive),
        (CzAckExchangeItem.PacketId, RouteGate.OnMap, true, OnMap),
        (CzAddExchangeItem.PacketId, RouteGate.OnMap, true, OnMap),
        (CzConcludeExchangeItem.PacketId, RouteGate.OnMap, true, OnMap),
        (CzCancelExchangeItem.PacketId, RouteGate.OnMap, true, OnMap),
        (CzExecExchangeItem.PacketId, RouteGate.OnMap, true, OnMap),
        (CzUseSkill2.PacketId, RouteGate.OnMap, true, OnMap | Skill),
        (CzUseSkillToground2.PacketId, RouteGate.OnMap, true, OnMap | CanAct | Skill), // CanAct since rules47a: clif.cpp:13107-13110
        (CzUseSkillTogroundWithtalkbox2.PacketId, RouteGate.OnMap, true, OnMap | CanAct | Skill), // rules47a: clif.cpp:13136-13139
        (CzSelectWarppoint.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqMakingarrow.PacketId, RouteGate.OnMap, true, OnMap),
        (CzSelectautospell.PacketId, RouteGate.OnMap, true, OnMap),
        (CzSkillSelectResponse.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqItemcompositionList.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqItemcomposition.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqItemidentify.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqItemrepair2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqWeaponrefine.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqmakingitem.PacketId, RouteGate.OnMap, true, OnMap),
        (CzAgreeStarplace.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqMakingitem.PacketId, RouteGate.OnMap, true, OnMap),
        (CzItemlistwinRes.PacketId, RouteGate.OnMap, true, OnMap),
        (CzStandingResurrection.PacketId, RouteGate.OnMap, true, OnMap),
        (CzRememberWarppoint.PacketId, RouteGate.OnMap, true, OnMap | Alive),
        (CzUpgradeSkilllevel.PacketId, RouteGate.OnMap, true, OnMap),
        (CzStatusChange.PacketId, RouteGate.OnMap, true, OnMap),
        (CzAdvancedStatusChange.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqWearEquip.PacketId, RouteGate.OnMap, true, OnMap),
        (CzUseItem2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzItemPickup2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzItemThrow2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqTakeoffEquip.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqTakeoffEquipAll.PacketId, RouteGate.OnMap, true, OnMap), // rules47a: clif_parse_unequipall
        (CzChangeDirection.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzShortcutKeyChange2.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzShortcutkeybarRotate2.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzReqEmotion.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzReqname.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzReqDisconnect.PacketId, RouteGate.OnMap, false, None),
        (CzRestart.PacketId, RouteGate.OnMap, false, None),
        (CzProgress.PacketId, RouteGate.OnMap, true, OnMap), // was None
        (CzMemorialdungeonCommand.PacketId, RouteGate.OnMap, true, OnMap), // was None
        // ItemUiPackets.Enchant.cs
        (CzRequestRandomEnchant.PacketId, RouteGate.OnMap, true, OnMap),
        (CzRequestPerfectEnchant.PacketId, RouteGate.OnMap, true, OnMap),
        (CzRequestUpgradeEnchant.PacketId, RouteGate.OnMap, true, OnMap),
        (CzRequestResetEnchant.PacketId, RouteGate.OnMap, true, OnMap),
        (CzCloseUiEnchant.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzGradeEnchantSelectEquipment.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzGradeEnchantRequest.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzGradeEnchantCloseUi.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        // ItemUiPackets.Reform.cs
        (CzCloseReformUi.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzItemReform.PacketId, RouteGate.OnMap, true, OnMap),
        // ItemUiPackets.Laphine.cs
        (CzRandomCombineItemUiClose.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqRandomCombineItem.PacketId, RouteGate.OnMap, true, OnMap),
        (CzRandomUpgradeItemUiClose.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqRandomUpgradeItem.PacketId, RouteGate.OnMap, true, OnMap),
        // ItemUiPackets.Roulette.cs
        (CzReqOpenRoulette.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqRouletteInfo.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqCloseRoulette.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqGenerateRoulette.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzRecvRouletteItem.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        // ItemUiPackets.Stylist.cs
        (CzReqStyleChange.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqStyleChange2.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqStyleClose.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        // ItemUiPackets.Merge.cs
        (CzReqMergeItem.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzCancelMergeItem.PacketId, RouteGate.OnMap, false, None),
        // M5Packets.cs
        (CzReqAchReward.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqChangeTitle.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzSeCashshopOpen1.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzSeCashshopOpen2.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzSeCashshopClose.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzNpcTradeQuit.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqSchedulerCashitem.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzSePcBuyCashitemList.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqOpenBanking.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqCloseBanking.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqBankingCheck.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqBankingDeposit.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqBankingWithdraw.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzClanChat.PacketId, RouteGate.OnMap, false, None),
        (CzReqJoinBaby.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzJoinBaby.PacketId, RouteGate.OnMap, false, None),
        // SocialPackets.cs
        (CzMakeGroup2.PacketId, RouteGate.OnMap, false, None),
        (CzPartyJoinReq.PacketId, RouteGate.OnMap, false, None),
        (CzPartyJoinReqAck.PacketId, RouteGate.OnMap, false, None),
        (CzReqLeaveGroup.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzReqExpelGroupMember.PacketId, RouteGate.OnMap, true, OnMap), // was None (router3)
        (CzChangeGroupexpoption.PacketId, RouteGate.OnMap, false, None),
        (CzGroupinfoChangeV2.PacketId, RouteGate.OnMap, false, None),
        (CzRequestChatParty.PacketId, RouteGate.OnMap, false, None),
        (CzChangeGroupMaster.PacketId, RouteGate.OnMap, false, None),
        (CzPartyConfig.PacketId, RouteGate.OnMap, false, None),
        (CzAddFriends.PacketId, RouteGate.OnMap, false, None),
        (CzAckReqAddFriends.PacketId, RouteGate.OnMap, false, None),
        (CzDeleteFriends.PacketId, RouteGate.OnMap, false, None),
        (CzCreateChatroom.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqEnterRoom.PacketId, RouteGate.OnMap, true, OnMap),
        (CzChangeChatroom.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqRoleChange.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqExpelMember.PacketId, RouteGate.OnMap, true, OnMap),
        (CzExitRoom.PacketId, RouteGate.OnMap, true, OnMap),
        // PetPackets.cs
        (CzTrycaptureMonster.PacketId, RouteGate.OnMap, true, OnMap),
        (CzCommandPet.PacketId, RouteGate.OnMap, true, OnMap),
        (CzRenamePet.PacketId, RouteGate.OnMap, true, OnMap),
        (CzSelectPetegg.PacketId, RouteGate.OnMap, true, OnMap),
        (CzPetAct.PacketId, RouteGate.OnMap, true, OnMap),
        (CzPetEvolution.PacketId, RouteGate.OnMap, true, OnMap),
        (CzConfig.PacketId, RouteGate.OnMap, true, OnMap),
        // MarketPackets.cs
        (CzMoveItemFromBodyToCart.PacketId, RouteGate.OnMap, true, OnMap),
        (CzMoveItemFromCartToBody.PacketId, RouteGate.OnMap, true, OnMap),
        (CzMoveItemFromCartToStore.PacketId, RouteGate.OnMap, true, OnMap),
        (CzMoveItemFromStoreToCart.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqChangecart.PacketId, RouteGate.OnMap, true, OnMap),
        (CzSelectcart.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqCartoff.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqOpenstore2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqClosestore.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqBuyFrommc.PacketId, RouteGate.OnMap, true, OnMap),
        (CzPcPurchaseItemlistFrommc2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqOpenBuyingStore.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqCloseBuyingStore.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqClickToBuyingStore.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqTradeBuyingStore.PacketId, RouteGate.OnMap, true, OnMap),
        (CzOpenMailbox2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqRefreshMailList2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzCloseMailbox.PacketId, RouteGate.OnMap, false, None),
        (CzReqReadMail.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqZenyFromMail.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqItemFromMail.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqDeleteMail.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqOpenWriteMail.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqCancelWriteMail.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqAddItemToMail.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqRemoveItemMail.PacketId, RouteGate.OnMap, true, OnMap),
        (CzCheckname2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqWriteMail2.PacketId, RouteGate.OnMap, true, OnMap),
        (CzSearchStoreInfo.PacketId, RouteGate.OnMap, true, OnMap),
        (CzSearchStoreInfoNextPage.PacketId, RouteGate.OnMap, true, OnMap),
        (CzCloseSearchStoreInfo.PacketId, RouteGate.OnMap, true, OnMap),
        (CzSsilistItemClick.PacketId, RouteGate.OnMap, true, OnMap),
        (CzRefiningSelectItem.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqRefining.PacketId, RouteGate.OnMap, true, OnMap),
        (CzCloseRefiningUi.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqOpenMsgboxExtendBodyitemSize.PacketId, RouteGate.OnMap, true, OnMap), // feat46: inventory expansion
        (CzReqExtendBodyitemSize.PacketId, RouteGate.OnMap, true, OnMap),
        (CzCloseMsgboxExtendBodyitemSize.PacketId, RouteGate.OnMap, true, OnMap),
        // CompanionPackets.cs
        (CzCommandMer.PacketId, RouteGate.OnMap, true, OnMap),
        (CzRenameMer.PacketId, RouteGate.OnMap, true, OnMap),
        (CzRequestMovenpc.PacketId, RouteGate.OnMap, true, OnMap),
        (CzRequestActnpc.PacketId, RouteGate.OnMap, true, OnMap),
        (CzRequestMovetoowner.PacketId, RouteGate.OnMap, true, OnMap),
        (CzMerCommand.PacketId, RouteGate.OnMap, true, OnMap),
        // BattlegroundPackets.cs
        (CzReqEntryQueueApply.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqEntryQueueCancel.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReplyLobbyAdmission.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqEntryQueueRanking.PacketId, RouteGate.OnMap, true, OnMap),
        // FamePackets.cs
        (CzReqRanking.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqnameBygid2.PacketId, RouteGate.OnMap, false, None),
        // MapServer.MacroPackets.cs
        (CzReqUploadMacroDetector.PacketId, RouteGate.OnMap, true, OnMap),
        (CzUploadMacroDetectorCaptcha.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqPreviewMacroDetector.PacketId, RouteGate.OnMap, true, OnMap),
        (CzCompleteApplyMacroDetectorCaptcha.PacketId, RouteGate.OnMap, true, OnMap),
        (CzAckAnswerMacroDetector.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqPlayerAidInRange.PacketId, RouteGate.OnMap, true, OnMap),
        (CzReqApplyMacroDetector.PacketId, RouteGate.OnMap, false, None),
        (CzGmChecker.PacketId, RouteGate.OnMap, false, None),
    ];

    /// <summary>The guild packets go to GuildService.HandlePacket on the map queue, decoded there, while on the map
    /// (CZ_UPGRADE_SKILLLEVEL is in the table above: its GD_* skills go there from its own route).</summary>
    private static IEnumerable<(ushort, RouteGate, bool, JobGuard)> GuildRows =>
        GuildService.Packets.Where(id => id != CzUpgradeSkilllevel.PacketId).Select(id => (id, RouteGate.OnMap, true, OnMap));

    private static MapServer Server() => new(null!, null!, null!, null!, null!, null!, null!);

    [Fact]
    public void TheRoutingTableIsPinned()
    {
        Assert.Equal(198, Table.Length);
        Assert.Equal(23, GuildRows.Count());
        var expected = Table.Concat(GuildRows).ToList();
        Assert.Equal(expected.Count, expected.Select(e => e.Item1).Distinct().Count());
        var routes = Server().Router.Routes.ToDictionary(r => r.Id);
        Assert.Equal(expected.Select(e => e.Item1).Order(), routes.Keys.Order());
        foreach (var (id, gate, actor, guards) in expected)
            Assert.Equal(new MapPacketRouteInfo(id, gate, actor, guards), routes[id]);
    }

    [Fact]
    public void EveryMapServerClientPacketHasExactlyOneRoute()
    {
        // CZ_ENTER2 is read before there is a player (MapServer.OnPacket); every other one goes through the router.
        var clientPackets = PacketTable.All.Where(p => p.ClientToServer && p.Server == "map" && p.Id != CzEnter2.PacketId)
            .Select(p => p.Id).ToList();
        Assert.Equal(clientPackets.Count, clientPackets.Distinct().Count());
        var routed = Server().Router.Routes.Select(r => r.Id).ToList();
        Assert.Equal(routed.Count, routed.Distinct().Count());
        Assert.Equal(clientPackets.Order(), routed.Order());
    }

    [Fact]
    public void EveryRoutedPacketIsAClientPacketForTheMapServer()
    {
        foreach (var r in Server().Router.Routes)
        {
            var info = PacketTable.All.Single(p => p.Id == r.Id);
            Assert.True(info.ClientToServer && info.Server == "map", $"0x{r.Id:x4} {info.Name}");
        }
    }

    private sealed class RecordingClient : IClient
    {
        public readonly List<IPacket> Sent = [];
        public void Send(IPacket packet) => Sent.Add(packet);
        public void Disconnect() { }
    }

    private static Player NewPlayer(IClient? client = null) =>
        new(client ?? new RecordingClient(), 1, 0, new CharacterRow { CharId = 990100, Name = "router" });

    /// <summary>A packet of each route that 2026-12-18 changed, as the client sends it.</summary>
    private static IEnumerable<IPacket> ChangedRoutePackets() =>
    [
        new CzBlockingPlayCancel(), new CzCancelLockon(), new CzReqNextScript { NpcId = 1 }, new CzChooseMenu { NpcId = 1, Choice = 1 },
        new CzInputEditdlg { NpcId = 1, Value = 1 }, new CzInputEditdlgstr { NpcId = 1, Value = [(byte)'a', 0] },
        new CzCloseDialog { NpcId = 1 }, new CzNpcMarketClose(), new CzNpcBarterMarketClose(), new CzNpcExpandedBarterMarketClose(),
        new CzActiveQuest { QuestId = 1, Active = 1 }, new CzCloseStore(), new CzChangeDirection { HeadDir = 1, Dir = 2 },
        new CzShortcutKeyChange2(), new CzShortcutkeybarRotate2 { Rowshift = 1 }, new CzReqEmotion { EmotionType = 1 },
        new CzReqname { Aid = 1 }, new CzProgress(), new CzMemorialdungeonCommand { Command = 3 },
    ];

    [Fact]
    public async Task TheChangedRoutesDoNothingOnceThePlayerIsOffTheMap()
    {
        // rathena: sd->prev == nullptr drops the packet (clif.cpp:25792). Here the packet was let through while LoadEnd
        // was queued, and the job finds the player still off the map (LoadEnd rewarped, or a warp came first).
        var jobs = new List<Action<MapInstance>>();
        var router = Server().BuildRouter((_, job) => { jobs.Add(job); return true; });
        var client = new RecordingClient();
        var (s, p) = (new MapServer.Session { LoadEndPending = true }, NewPlayer(client));
        var packets = ChangedRoutePackets().ToList();
        foreach (var packet in packets)
        {
            var bytes = packet.Encode();
            await router.DispatchAsync(new MapPacketContext(null!, s, p, BitConverter.ToUInt16(bytes, 0), bytes));
        }
        Assert.Equal(packets.Count, jobs.Count); // each was decoded and queued
        foreach (var job in jobs) job(null!); // the guard returns before the job touches the map, the world or the API
        Assert.Empty(client.Sent);
        Assert.Equal(0, p.HeadDir);
    }

    /// <summary>A packet of each per-system route router3 gave JobGuard.OnMap (the "was None (router3)" rows).</summary>
    private static IEnumerable<IPacket> Router3Packets() =>
    [
        new CzCloseUiEnchant(), new CzGradeEnchantSelectEquipment(), new CzGradeEnchantRequest(), new CzGradeEnchantCloseUi(),
        new CzCloseReformUi(), new CzRandomCombineItemUiClose(), new CzRandomUpgradeItemUiClose(),
        new CzReqOpenRoulette(), new CzReqRouletteInfo(), new CzReqCloseRoulette(), new CzReqGenerateRoulette(), new CzRecvRouletteItem(),
        new CzReqStyleChange(), new CzReqStyleChange2(), new CzReqStyleClose(), new CzReqMergeItem(),
        new CzReqAchReward(), new CzReqChangeTitle(), new CzSeCashshopOpen1(), new CzSeCashshopOpen2(), new CzSeCashshopClose(),
        new CzNpcTradeQuit(), new CzReqSchedulerCashitem(), new CzSePcBuyCashitemList(),
        new CzReqOpenBanking(), new CzReqCloseBanking(), new CzReqBankingCheck(), new CzReqBankingDeposit(), new CzReqBankingWithdraw(),
        new CzReqJoinBaby(), new CzReqLeaveGroup(), new CzReqExpelGroupMember(),
    ];

    [Fact]
    public async Task TheRouter3RoutesDoNothingOnceThePlayerIsOffTheMap()
    {
        var packets = Router3Packets().ToList();
        Assert.Equal(32, packets.Count);
        var ids = packets.Select(p => BitConverter.ToUInt16(p.Encode(), 0)).ToHashSet();
        var routes = Server().Router.Routes.Where(r => ids.Contains(r.Id)).ToList();
        Assert.Equal(32, routes.Count);
        Assert.All(routes, r => Assert.Equal(JobGuard.OnMap, r.Guards));

        // as above: let through while LoadEnd was queued, the job finds the player still off the map
        var jobs = new List<Action<MapInstance>>();
        var router = Server().BuildRouter((_, job) => { jobs.Add(job); return true; });
        var client = new RecordingClient();
        var (s, p) = (new MapServer.Session { LoadEndPending = true }, NewPlayer(client));
        foreach (var packet in packets)
        {
            var bytes = packet.Encode();
            await router.DispatchAsync(new MapPacketContext(null!, s, p, BitConverter.ToUInt16(bytes, 0), bytes));
        }
        Assert.Equal(packets.Count, jobs.Count);
        foreach (var job in jobs) job(null!); // null map, world and API: the guard returns before any of them is touched
        Assert.Empty(client.Sent);
    }

    [Fact]
    public async Task BeforeLoadEndTheTimeThePingAndTheLoadConfirmAreDropped()
    {
        var jobs = new List<Action<MapInstance>>();
        var router = Server().BuildRouter((_, job) => { jobs.Add(job); return true; });
        var client = new RecordingClient();
        var (s, p) = (new MapServer.Session(), NewPlayer(client));
        foreach (IPacket packet in new IPacket[] { new CzRequestTime2 { ClientTime = 1 }, new CzPingLive(), new CzBlockingPlayCancel() })
        {
            var bytes = packet.Encode();
            await router.DispatchAsync(new MapPacketContext(null!, s, p, BitConverter.ToUInt16(bytes, 0), bytes));
        }
        Assert.Empty(jobs);
        Assert.Empty(client.Sent);
    }

    /// <summary>A router whose "map queue" runs the job at once, as long as the test says the player has a map.</summary>
    private static (MapPacketRouter Router, List<string> Ran) Router(bool hasMap = true)
    {
        var ran = new List<string>();
        var router = new MapPacketRouter((_, job) => { if (hasMap) job(null!); return hasMap; }, _ => true,
            c => { ran.Add($"fallback 0x{c.Id:x4}"); return Task.CompletedTask; });
        router.OnConnection(1, RouteGate.Always, c => ran.Add("always"))
            .OnConnection(2, RouteGate.OnMap, c => ran.Add("connection"))
            .OnMapActor(3, JobGuard.OnMap, c => { ran.Add("decode 3"); return _ => ran.Add("job 3"); })
            .OnMapActor(4, JobGuard.None, c => { ran.Add("decode 4"); return _ => ran.Add("job 4"); })
            .OnMapActor(5, JobGuard.None, c => null);
        return (router, ran);
    }

    private static MapPacketContext Packet(MapServer.Session s, Player p, ushort id) => new(null!, s, p, id, [(byte)id, 0]);

    [Fact]
    public async Task BeforeTheMapOnlyAlwaysRoutesRun()
    {
        var (router, ran) = Router();
        var (s, p) = (new MapServer.Session(), NewPlayer());
        foreach (ushort id in new ushort[] { 1, 2, 3, 4, 5, 99 }) await router.DispatchAsync(Packet(s, p, id));
        Assert.Equal(["always"], ran); // clif.cpp:25792: everything else is dropped while sd->prev == nullptr
    }

    [Fact]
    public async Task WhileLoadEndIsQueuedTheJobGuardsStillApply()
    {
        var (router, ran) = Router();
        var (s, p) = (new MapServer.Session { LoadEndPending = true }, NewPlayer());
        foreach (ushort id in new ushort[] { 2, 3, 4, 5, 99 }) await router.DispatchAsync(Packet(s, p, id));
        // 3 is decoded on the connection, but its job finds the player still off the map (the LoadEnd job rewarped)
        Assert.Equal(["connection", "decode 3", "decode 4", "job 4", "fallback 0x0063"], ran);
    }

    [Fact]
    public void ARouteCannotBeAddedTwice()
    {
        var (router, _) = Router();
        Assert.Throws<InvalidOperationException>(() => router.OnMapActor(3, JobGuard.OnMap, _ => null));
    }
}

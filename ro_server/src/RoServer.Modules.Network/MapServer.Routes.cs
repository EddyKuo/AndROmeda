// The map server's packet routes (MapPacketRouter.cs), every client packet of the map server that has a handler.
// rathena runs a clif_parse_* function only while the player is on a map (sd->prev != nullptr, clif.cpp:25792), apart
// from clif_parse_LoadEndAck; it checks that when the packet is read, and the function runs right then. Here a
// MapActor route's job runs later on the map queue, so JobGuard.OnMap checks the same thing again when the job
// starts (the player may have left the map in between). The per-system files (ItemUiPackets, M5Packets,
// SocialPackets, PetPackets, MarketPackets, CompanionPackets, BattlegroundPackets, FamePackets) add their own routes
// in Register. Tests/RoServer.Integration.Tests/MapPacketRouterTests.cs pins the table.
using System.Text;
using RoServer.Bootstrap;
using RoServer.Core;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Quests;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

public sealed partial class MapServer
{
    private MapPacketRouter? _router;

    /// <summary>The routing table (built once, on the first packet).</summary>
    internal MapPacketRouter Router => LazyInitializer.EnsureInitialized(ref _router, () => BuildRouter(Post));

    /// <summary>Builds the table; <paramref name="post"/> puts a job on the player's map queue (tests pass their own).</summary>
    internal MapPacketRouter BuildRouter(Func<Player, Action<MapInstance>, bool> post)
    {
        var r = new MapPacketRouter(post, SkillAllowed, ReportUnhandled);
        AddMapRoutes(r);
        AddMacroRoutes(r); // macro detector, captcha upload and /macrochecker (MapServer.MacroPackets.cs)
        // The per-system packets, in the order the old fallback chain tried them (a packet id has one route).
        foreach (var id in Core.Social.GuildService.Packets) // guilds (M4): CZ_REQ_MAKE_GUILD and the rest, Social/GuildRequests.cs
            if (id != CzUpgradeSkilllevel.PacketId) // routed above: only its GD_* skills go to the guilds
                r.OnMapActor(id, JobGuard.OnMap, c => _ => world.Guilds.HandlePacket(c.Player, c.Id, c.Bytes)); // decoded on the map queue
        ItemUiPackets.Register(r, world); // item windows (M5)
        M5Packets.Register(r, world, api); // achievements, cash shop, bank, clan, adoption (M5)
        _social.Register(r); // parties, friends, chat rooms (SocialPackets.cs)
        PetPackets.Register(r, world); // pets (PetPackets.cs)
        MarketPackets.Register(r, world); // cart, vending, buying store, mail, refine (MarketPackets.cs)
        CompanionPackets.Register(r, world); // homunculi and mercenaries (CompanionPackets.cs)
        BattlegroundPackets.Register(r, world); // battleground queue (BattlegroundPackets.cs)
        FamePackets.Register(r, world, async cid => (await chars.GetAsync(cid))?.Name ?? ""); // fame ranking, names by char id (FamePackets.cs)
        return r;
    }

    /// <summary>The packets the old switch in OnPacket handled itself.</summary>
    private void AddMapRoutes(MapPacketRouter router) => router
        // Before the player is on a map rathena lets only clif_parse_LoadEndAck through (clif.cpp:25792).
        .OnConnection(CzNotifyActorinit.PacketId, RouteGate.Always, LoadEnd)
        // clif_parse_TickSend (clif.cpp:11202-11208): only once on a map, like every packet but LoadEndAck
        .OnConnection(CzRequestTime2.PacketId, RouteGate.OnMap, c => c.Player.Send(new ZcNotifyTime { Time = (uint)world.Clock.NowMs }))
        .OnMapActor(CzBlockingPlayCancel.PacketId, JobGuard.OnMap, c => map =>
        {
            // clif_parse_blocking_playcancel -> clif_loadConfirm: ZC_NOTIFY_ACTORINIT, then clif_instance_info
            // (clif.cpp:19999-20016, PACKETVER >= 20190403); not on LoadEnd (live batch 42: a client that never
            // sends this gets no ZC_MEMORIALDUNGEON_INFO on loading a map from rathena). On the map queue, so it
            // comes after the LoadEnd job's packets as in rathena, where LoadEndAck has run to the end first.
            c.Player.Send(new ZcNotifyActorinit());
            world.Instances.LoadEnd(c.Player);
            // clif.cpp:20018-20022: MF_SPECIALPOPUP > 0 -> clif_specialpopup (PACKETVER >= 20221005, clif.cpp:25597-25606)
            if (world.MapFlags.Get(map.Name, Core.World.MapFlags.SpecialPopup) is var popup and > 0)
                c.Player.Send(new ZcSpecialpopup { PpId = popup });
        })
        // CZ_PING_LIVE is clif_parse_dull in rathena (clif_packetdb.hpp:1944): the client's answer to ZC_PING_LIVE,
        // which rathena's clif_ping_timer sends; nothing goes back.
        .OnConnection(CzPingLive.PacketId, RouteGate.OnMap, _ => { })

        // Walking, attacking, chat
        .OnMapActor(CzRequestMove2.PacketId, JobGuard.OnMap, c =>
        {
            var p = c.Player;
            var dest = CzRequestMove2.Decode(c.Bytes).Dest;
            return map =>
            {
                if (p.IsDead) { Combat.ActionRequest(map, p, 0, 0); return; } // clif_parse_WalkToXY: dead, resend CLR_DEAD
                if (p.Sc.Opt1 is 6 or 7) { } // OPT1_STONEWAIT, OPT1_BURNING: You CAN walk on this OPT1 value (clif.cpp:11387-11388)
                else if (ScriptUnits.AbortProgress(p)) return; // First walk attempt cancels the progress bar
                else if (NpcClick.CantAct(map, p)) return; // pc_cant_act (clif.cpp:11392-11393)
                if (Core.Skills.RangerSkills.IsRunning(p)) return; // clif.cpp:11395: not while running (SC_WUGDASH)
                if (Core.Skills.TaekwonSkills.IsRunning(p)) return; // clif.cpp:11395 (SC_RUN)
                if (map.WestStepBlocked(p, dest.X, dest.Y)) return; // clif.cpp:11401-11404 (official_cell_stack_limit)
                Core.Skills.WindhawkSkills.EndCresciveBolt(map, p); // clif.cpp:11411: moving drops the stacks
                Core.Battle.WarpInvincibility.Del(p); // pc_delinvincibletimer (clif.cpp:11414)
                PlayerIdle.Touch(p, PlayerIdle.Walk, world.Data.Battle); // clif.cpp:11416-11418
                map.RequestWalk(p, dest.X, dest.Y); // unit_walktoxy(sd, x, y, 4)
            };
        })
        .OnMapActor(CzRequestAct2.PacketId, JobGuard.OnMap, c => // clif_parse_ActionRequest: 0 attack, 7 continuous attack
        {
            var p = c.Player;
            var r = CzRequestAct2.Decode(c.Bytes);
            return map =>
            {
                if (Core.Social.SocialState.Of(p).ChatId != 0) return; // pc_cant_act
                var block = ScriptUnits.BlockOf(p);
                if (r.Action is 0 or 7 && (block & ScriptUnits.PcBlockAttack) != 0) return; // unit_attack: PCBLOCK_ATTACK
                if (r.Action is 2 or 3 && (block & ScriptUnits.PcBlockSitStand) != 0) // clif_parse_ActionRequest_sub: PCBLOCK_SITSTAND
                {
                    p.Send(new ZcNotifyPlayerchat { Message = Encoding.Latin1.GetBytes(world.Data.Msg(794)) }); // This action is currently blocked.
                    return;
                }
                Combat.ActionRequest(map, p, r.Action, (int)r.TargetGid);
            };
        })
        .OnMapActor(CzCancelLockon.PacketId, JobGuard.OnMap, c => map => Combat.StopAttackRequest(map, c.Player)) // clif_parse_StopAttack (clif.cpp:12580-12584)
        .OnConnection(CzRequestChat.PacketId, RouteGate.OnMap, c => OnChat(c.Player, Encoding.Latin1.GetString(CzRequestChat.Decode(c.Bytes).Message)))
        .OnConnection(CzWhisper.PacketId, RouteGate.OnMap, c => OnWhisper(c.Player, CzWhisper.Decode(c.Bytes)))
        .OnConnection(CzReqGiveMannerPoint.PacketId, RouteGate.OnMap, c => OnGiveMannerPoint(c.Player, CzReqGiveMannerPoint.Decode(c.Bytes)))
        .OnConnection(CzDisconnectCharacter.PacketId, RouteGate.OnMap, c => OnGmKick(c.Player, CzDisconnectCharacter.Decode(c.Bytes)))
        .OnConnection(CzItemCreate.PacketId, RouteGate.OnMap, c => OnGmItemMonster(c.Player, CzItemCreate.Decode(c.Bytes)))

        // Dialog answers (clif_parse_NpcNextClicked, NpcSelectMenu 13318, NpcCloseClicked, NpcAmountInput,
        // NpcStringInput): resume the waiting session on the player's map queue.
        .OnMapActor(CzReqNextScript.PacketId, JobGuard.OnMap, c =>
        {
            var r = CzReqNextScript.Decode(c.Bytes);
            return _ =>
            {
                PlayerIdle.Touch(c.Player, PlayerIdle.NpcNext, world.Data.Battle); // clif.cpp:13349-13351
                api.Dialogs.AnswerNext(c.Player.CharId, (int)r.NpcId);
            };
        })
        .OnMapActor(CzChooseMenu.PacketId, JobGuard.OnMap, c =>
        {
            var p = c.Player;
            var r = CzChooseMenu.Decode(c.Bytes);
            return _ =>
            {
                // clif_parse_NpcSelectMenu (clif.cpp:13328-13333): an option the menu does not have kicks the player
                // (clif_GM_kick -> clif_authfail_fd(fd, 15))
                if (api.Dialogs.MenuAnswerKicks(p.CharId, r.Choice))
                {
                    Console.WriteLine($"map: {p.Character.Name}: invalid menu selection on npc {r.NpcId} - got {r.Choice}, valid range is [1..{api.Dialogs.Current(p.CharId)?.MenuCount}]");
                    p.Send(new ScNotifyBan { ErrorCode = 15 });
                    p.Client.Disconnect();
                    return;
                }
                PlayerIdle.Touch(p, PlayerIdle.NpcMenu, world.Data.Battle); // clif.cpp:13337-13339
                api.Dialogs.AnswerMenu(p.CharId, (int)r.NpcId, r.Choice);
            };
        })
        .OnMapActor(CzInputEditdlg.PacketId, JobGuard.OnMap, c =>
        {
            var r = CzInputEditdlg.Decode(c.Bytes);
            return _ =>
            {
                PlayerIdle.Touch(c.Player, PlayerIdle.NpcInput, world.Data.Battle); // clif.cpp:13368-13370
                api.Dialogs.AnswerNumber(c.Player.CharId, (int)r.NpcId, r.Value);
            };
        })
        .OnMapActor(CzInputEditdlgstr.PacketId, JobGuard.OnMap, c =>
        {
            // clif_parse_NpcStringInput (clif.cpp:13384-13387): a packet with no text bytes at all (only the 8-byte
            // head) is invalid input and dropped; the script keeps waiting. An empty answer comes as a lone NUL.
            if (c.Bytes.Length <= 8) return null;
            var r = CzInputEditdlgstr.Decode(c.Bytes);
            var text = r.Value.AsSpan().TrimEnd((byte)0).ToArray();
            return _ =>
            {
                PlayerIdle.Touch(c.Player, PlayerIdle.NpcInput, world.Data.Battle); // clif.cpp:13395-13397
                api.Dialogs.AnswerText(c.Player.CharId, r.NpcId, text);
            };
        })
        .OnMapActor(CzCloseDialog.PacketId, JobGuard.OnMap, c =>
        {
            var r = CzCloseDialog.Decode(c.Bytes);
            return _ =>
            {
                // clif.cpp:13409-13416: nothing without a dialog (sd->npc_id), else the char ain't idle
                if (world.NpcScripts?.IsBusy(c.Player.CharId) == true) PlayerIdle.Touch(c.Player, PlayerIdle.NpcClose, world.Data.Battle);
                api.Dialogs.AnswerClose(c.Player.CharId, (int)r.NpcId);
            };
        })

        // NPCs and shops (clif_parse_NpcClicked 12199, NpcBuySellSelected 12259, NpcBuyListSend 12290,
        // NpcSellListSend 12345): on the player's map queue.
        .OnMapActor(CzContactnpc.PacketId, JobGuard.OnMap, c =>
        {
            var p = c.Player;
            var r = CzContactnpc.Decode(c.Bytes);
            return map =>
            {
                // pc_hasprogress (WIP_DISABLE_NPC) and npc_click's PCBLOCK_NPCCLICK answer MSI_BUSY in NpcClick (live batch 47)
                NpcClick.Contact(map, p, (int)r.NpcId);
            };
        })
        .OnMapActor(CzAckSelectDealtype.PacketId, JobGuard.OnMap, c =>
        {
            var r = CzAckSelectDealtype.Decode(c.Bytes);
            return map => NpcShop.SelectDealType(map, c.Player, (int)r.NpcId, r.Type);
        })
        .OnMapActor(CzPcPurchaseItemlist.PacketId, JobGuard.OnMap, c => // review M15: not while between maps
        {
            var items = CzPcPurchaseItemlist.Decode(c.Bytes).Items.Select(i => ((int)i.ItemId, (int)i.Amount)).ToList();
            return map => NpcShop.HandleBuy(map, c.Player, items);
        })
        .OnMapActor(CzNpcMarketPurchase.PacketId, JobGuard.OnMap, c => // clif_parse_NPCMarketPurchase (Core/Economy/NpcShops.cs)
        {
            var items = CzNpcMarketPurchase.Decode(c.Bytes).Items.Select(i => ((int)i.ItemId, i.Qty)).ToList();
            return map => Core.Economy.NpcShops.MarketPurchase(map, c.Player, items);
        })
        .OnMapActor(CzNpcMarketClose.PacketId, JobGuard.OnMap, c => _ => Core.Economy.NpcShops.MarketClosed(c.Player)) // clif_parse_NPCMarketClosed
        .OnMapActor(CzNpcBarterMarketPurchase.PacketId, JobGuard.OnMap, c => // clif_parse_barter_buy (Core/Economy/NpcBarter.cs)
        {
            var lines = CzNpcBarterMarketPurchase.Decode(c.Bytes).Items.Select(i => new Core.Economy.BarterLine((int)i.ShopIndex, i.Amount)).ToList();
            return map => Core.Economy.NpcBarter.Buy(map, c.Player, lines, extended: false);
        })
        .OnMapActor(CzNpcBarterMarketClose.PacketId, JobGuard.OnMap, c => _ => Core.Economy.NpcBarter.Close(c.Player, extended: false)) // clif_parse_barter_close
        .OnMapActor(CzNpcExpandedBarterMarketPurchase.PacketId, JobGuard.OnMap, c => // clif_parse_barter_extended_buy
        {
            var lines = CzNpcExpandedBarterMarketPurchase.Decode(c.Bytes).Items.Select(i => new Core.Economy.BarterLine((int)i.ShopIndex, i.Amount)).ToList();
            return map => Core.Economy.NpcBarter.Buy(map, c.Player, lines, extended: true);
        })
        .OnMapActor(CzNpcExpandedBarterMarketClose.PacketId, JobGuard.OnMap, c => _ => Core.Economy.NpcBarter.Close(c.Player, extended: true)) // clif_parse_barter_extended_close
        .OnMapActor(CzPcBuyCashPointItem.PacketId, JobGuard.OnMap, c => // clif_parse_npccashshop_buy
        {
            var r = CzPcBuyCashPointItem.Decode(c.Bytes);
            if (r.Count != r.Items.Count) return null; // incorrect cash shop buy packet length: ignored
            var items = r.Items.Select(i => ((int)i.ItemId, (int)i.Amount)).ToList();
            var points = (int)Math.Min(r.KafraPoints, int.MaxValue);
            return map => Core.Economy.NpcShops.CashShopBuy(map, c.Player, points, items);
        })
        .OnMapActor(CzPcSellItemlist.PacketId, JobGuard.OnMap, c =>
        {
            var items = CzPcSellItemlist.Decode(c.Bytes).Items.Select(i => ((int)i.Index, (int)i.Amount)).ToList();
            return map => NpcShop.HandleSell(map, c.Player, items);
        })
        .OnMapActor(CzActiveQuest.PacketId, JobGuard.OnMap, c => // clif_parse_questStateAck
        {
            var r = CzActiveQuest.Decode(c.Bytes);
            return _ => QuestPort.ParseStateAck(c.Player, (int)r.QuestId, r.Active != 0);
        })

        // Storage (clif_parse_MoveToKafra, MoveFromKafra, CloseKafra); storage_flag == 2 is the guild storage
        .OnMapActor(CzMoveItemFromBodyToStore2.PacketId, JobGuard.OnMap, c =>
        {
            var p = c.Player;
            var r = CzMoveItemFromBodyToStore2.Decode(c.Bytes);
            return map =>
            {
                if (map.World?.NpcScripts?.IsBusy(p.CharId) == true) return; // pc_istrading: npc_id
                if (GuildStorage.IsOpen(p)) { GuildStorage.Add(map, p, r.Index, (int)Math.Min(r.Amount, int.MaxValue)); return; }
                Storage.Add(map, p, r.Index, (int)Math.Min(r.Amount, int.MaxValue));
            };
        })
        .OnMapActor(CzMoveItemFromStoreToBody2.PacketId, JobGuard.OnMap, c =>
        {
            var p = c.Player;
            var r = CzMoveItemFromStoreToBody2.Decode(c.Bytes);
            return map =>
            {
                if (GuildStorage.IsOpen(p)) GuildStorage.Get(map, p, r.Index, (int)Math.Min(r.Amount, int.MaxValue));
                else Storage.Get(map, p, r.Index, (int)Math.Min(r.Amount, int.MaxValue));
            };
        })
        .OnMapActor(CzCloseStore.PacketId, JobGuard.OnMap, c => _ =>
        {
            var p = c.Player;
            if (GuildStorage.IsOpen(p)) GuildStorage.Close(p, world); else Storage.Close(p); // storage_guild_storageclose
        })

        // Trade (clif_parse_TradeRequest, TradeAck, TradeAddItem, TradeOk, TradeCancel, TradeCommit)
        .OnMapActor(CzReqExchangeItem.PacketId, JobGuard.OnMap | JobGuard.Alive, c =>
        {
            var r = CzReqExchangeItem.Decode(c.Bytes);
            return map => Trade.Request(map, c.Player, (int)r.Aid);
        })
        .OnMapActor(CzAckExchangeItem.PacketId, JobGuard.OnMap, c =>
        {
            var r = CzAckExchangeItem.Decode(c.Bytes);
            return map => Trade.Ack(map, c.Player, r.Result);
        })
        .OnMapActor(CzAddExchangeItem.PacketId, JobGuard.OnMap, c =>
        {
            var r = CzAddExchangeItem.Decode(c.Bytes);
            return map => Trade.AddItemPacket(map, c.Player, r.Index, r.Amount);
        })
        .OnMapActor(CzConcludeExchangeItem.PacketId, JobGuard.OnMap, c => map => Trade.Ok(map, c.Player))
        .OnMapActor(CzCancelExchangeItem.PacketId, JobGuard.OnMap, c => map => Trade.Cancel(map, c.Player))
        .OnMapActor(CzExecExchangeItem.PacketId, JobGuard.OnMap, c => map => Trade.Commit(map, c.Player))

        // Skills
        .OnMapActor(CzUseSkill2.PacketId, JobGuard.OnMap | JobGuard.SkillAllowed, c => // clif_parse_UseSkillToId (clif.cpp:12440)
        {
            var r = CzUseSkill2.Decode(c.Bytes);
            return map => Core.Skills.UnitSkill.RequestId(map, c.Player, r.SkillId, r.SkillLv, (int)r.TargetId);
        })
        .OnMapActor(CzUseSkillToground2.PacketId, JobGuard.OnMap | JobGuard.CanActNotSitting | JobGuard.SkillAllowed, c => // clif_parse_UseSkillToPos (clif.cpp:12560)
        {
            var r = CzUseSkillToground2.Decode(c.Bytes);
            return map => Core.Skills.UnitSkill.RequestPos(map, c.Player, r.SkillId, r.SkillLv, r.X, r.Y);
        })
        .OnMapActor(CzUseSkillTogroundWithtalkbox2.PacketId, JobGuard.OnMap | JobGuard.CanActNotSitting | JobGuard.SkillAllowed, c => // clif_parse_UseSkillToPosMoreInfo (clif.cpp:13128)
        {
            var r = CzUseSkillTogroundWithtalkbox2.Decode(c.Bytes);
            return map => Core.Skills.HunterSkills.RequestWithText(map, c.Player, r.SkillId, r.SkillLv, r.X, r.Y, r.Contents);
        })
        .OnMapActor(CzSelectWarppoint.PacketId, JobGuard.OnMap, c => // clif_parse_UseSkillMap (clif.cpp:13153)
        {
            var r = CzSelectWarppoint.Decode(c.Bytes);
            var name = Core.Skills.WarpMenu.MapName(r.MapName);
            return map => Core.Skills.WarpMenu.Select(map, c.Player, r.SkillId, name);
        })
        .OnMapActor(CzReqMakingarrow.PacketId, JobGuard.OnMap, c => // clif_parse_SelectArrow
        {
            var r = CzReqMakingarrow.Decode(c.Bytes);
            return map => Core.Skills.SageSkills.SelectArrow(map, c.Player, (int)r.ItemId);
        })
        .OnMapActor(CzSelectautospell.PacketId, JobGuard.OnMap, c => // clif_parse_SelectAutoSpell
        {
            var r = CzSelectautospell.Decode(c.Bytes);
            return map => Core.Skills.SageSkills.SelectAutoSpell(map, c.Player, (int)r.SkillId);
        })
        .OnMapActor(CzSkillSelectResponse.PacketId, JobGuard.OnMap, c => // clif_parse_SkillSelectMenu (clif.cpp:19845-19867)
        {
            var r = CzSkillSelectResponse.Decode(c.Bytes);
            return map => Core.Skills.ShadowChaserSkills.SkillSelectMenu(map, c.Player, r.SkillId);
        })
        .OnMapActor(CzReqItemidentify.PacketId, JobGuard.OnMap, c => // clif_parse_ItemIdentify (clif.cpp:13428)
        {
            var r = CzReqItemidentify.Decode(c.Bytes);
            return _ => Core.Skills.MerchantSkills.Identify(c.Player, world.Data, r.Index);
        })
        .OnMapActor(CzReqItemcompositionList.PacketId, JobGuard.OnMap, c => // clif_parse_UseCard (clif.cpp:13505)
        {
            var r = CzReqItemcompositionList.Decode(c.Bytes);
            return _ => InsertCard.List(c.Player, world.Data, r.Index);
        })
        .OnMapActor(CzReqItemcomposition.PacketId, JobGuard.OnMap, c => // clif_parse_InsertCard (clif.cpp:13523)
        {
            var r = CzReqItemcomposition.Decode(c.Bytes);
            return _ => InsertCard.Insert(c.Player, world.Data, r.IndexCard, r.IndexEquip);
        })
        .OnMapActor(CzReqItemrepair2.PacketId, JobGuard.OnMap, c => // clif_parse_RepairItem (clif.cpp:13266-13288)
        {
            var r = CzReqItemrepair2.Decode(c.Bytes);
            return map => Core.Skills.BlacksmithSkills.Repair(map, c.Player, (ushort)r.Item.Index);
        })
        .OnMapActor(CzReqWeaponrefine.PacketId, JobGuard.OnMap, c => // clif_parse_WeaponRefine (clif.cpp:13290-13307)
        {
            var r = CzReqWeaponrefine.Decode(c.Bytes);
            return map => Core.Skills.WhitesmithSkills.WeaponRefineRequest(map, c.Player, (int)r.Index);
        })
        .OnMapActor(CzReqmakingitem.PacketId, JobGuard.OnMap, c => // clif_parse_ProduceMix (clif.cpp:13194-13222)
        {
            var r = CzReqmakingitem.Decode(c.Bytes);
            return map => Core.Skills.ProduceMix.Request(map, c.Player, (int)r.ItemId, (int)r.Material0, (int)r.Material1, (int)r.Material2);
        })
        .OnMapActor(CzAgreeStarplace.PacketId, JobGuard.OnMap, c => // clif_parse_FeelSaveOk (clif.cpp:15651)
        {
            var r = CzAgreeStarplace.Decode(c.Bytes);
            return map => Core.Skills.TaekwonSkills.FeelSaveOk(map, c.Player, r.Which);
        })
        .OnMapActor(CzReqMakingitem.PacketId, JobGuard.OnMap, c => // clif_parse_Cooking (clif.cpp:13235-13260)
        {
            var r = CzReqMakingitem.Decode(c.Bytes);
            return map => Core.Skills.ProduceMix.Cooking(map, c.Player, r.Type, (int)r.ItemId);
        })
        .OnMapActor(CzItemlistwinRes.PacketId, JobGuard.OnMap, c => // clif_parse_ItemListWindowSelected (clif.cpp:19053-19090)
        {
            var r = CzItemlistwinRes.Decode(c.Bytes);
            var list = r.Items.Select(i => ((int)i.Index, (int)i.Amount)).ToList();
            return map => Core.Skills.ElementalSkills.ItemListWindowSelected(map, c.Player, (int)r.Type, (int)r.Action, list);
        })
        .OnMapActor(CzStandingResurrection.PacketId, JobGuard.OnMap, c => map => Core.Skills.HomunSSkills.Revive(map, c.Player)) // clif_parse_AutoRevive (clif.cpp:15783-15789): pc_revive_item
        .OnMapActor(CzRememberWarppoint.PacketId, JobGuard.OnMap | JobGuard.Alive, c => map => Core.Skills.WarpMenu.Memo(map, c.Player, -1)) // clif_parse_RequestMemo (clif.cpp:13185)
        .OnMapActor(CzUpgradeSkilllevel.PacketId, JobGuard.OnMap, c => // clif_parse_SkillUp
        {
            var p = c.Player;
            var r = CzUpgradeSkilllevel.Decode(c.Bytes);
            if (r.SkillId is >= GuildDb.SkillBase and < GuildDb.SkillBase + GuildDb.MaxGuildSkill)
                return _ => world.Guilds.HandlePacket(p, c.Id, c.Bytes); // GD_* -> guild_skillup (Social/GuildRequests.cs)
            return _ => Core.Skills.SkillTree.SkillUp(p, world.Data, r.SkillId);
        })
        .OnMapActor(CzStatusChange.PacketId, JobGuard.OnMap, c =>
        {
            var r = CzStatusChange.Decode(c.Bytes);
            return _ => StatPoints.Raise(c.Player, world.Data, r.StatusId, r.Amount);
        })
        .OnMapActor(CzAdvancedStatusChange.PacketId, JobGuard.OnMap, c => // clif_parse_traitstatus_up (clif.cpp:12740-12752)
        {
            var r = CzAdvancedStatusChange.Decode(c.Bytes);
            if (r.Amount < 0) return null; // a negative increase is only logged there
            return _ => Core.Status.ScriptStats.TraitStatusUp(c.Player, world.Data, r.StatusId, r.Amount);
        })

        // Items and equipment
        .OnMapActor(CzReqWearEquip.PacketId, JobGuard.OnMap, c => // clif_parse_EquipItem (pet armor, ammo, dead, NPC dialog)
        {
            var p = c.Player;
            var r = CzReqWearEquip.Decode(c.Bytes);
            return map =>
            {
                if ((ScriptUnits.BlockOf(p) & ScriptUnits.PcBlockEquip) != 0) { p.Send(new ZcMsgColor { MsgId = EquipRequest.MsiCanNotEquipItem, Color = 0x0000FF }); return; } // PCBLOCK_EQUIP
                EquipRequest.Wear(map, p, world.Data, r.Index - 2, r.Position);
            };
        })
        .OnMapActor(CzUseItem2.PacketId, JobGuard.OnMap, c => // clif_parse_UseItem (clif.cpp:12079)
        {
            var p = c.Player;
            var r = CzUseItem2.Decode(c.Bytes);
            return map =>
            {
                if (Core.Social.SocialState.Of(p).ChatId != 0) { p.Send(new ZcMsg { MsgId = NpcClick.MsiBusy }); return; } // clif_parse_UseItem: in a chat room
                if ((ScriptUnits.BlockOf(p) & ScriptUnits.PcBlockUseItem) != 0) { p.Send(new ZcMsg { MsgId = NpcClick.MsiBusy }); return; } // PCBLOCK_USEITEM
                if (!p.IsDead) PlayerIdle.Touch(p, PlayerIdle.UseItem, world.Data.Battle); // clif.cpp:12093-12095: used or not, the char ain't idle
                if (ScriptUnits.AbortProgress(p)) return; // pc_useitem: First item use attempt cancels the progress bar
                ItemUse.Request(world, map, p, r.Index - 2);
            };
        })
        .OnMapActor(CzItemPickup2.PacketId, JobGuard.OnMap, c => // clif_parse_TakeItem (review M15: OnMap)
        {
            var p = c.Player;
            var r = CzItemPickup2.Decode(c.Bytes);
            return map =>
            {
                if (NpcClick.CantAct(map, p)) { FloorItems.HandlePickup(p, world.Data, 0); return; } // pc_cant_act (clif.cpp:12024-12025): fail ack
                FloorItems.HandlePickup(p, world.Data, (int)r.ObjectId);
            };
        })
        .OnMapActor(CzItemThrow2.PacketId, JobGuard.OnMap, c => // clif_parse_DropItem
        {
            var r = CzItemThrow2.Decode(c.Bytes);
            return _ => FloorItems.Drop(c.Player, world.Data, r.Index - 2, r.Count);
        })
        .OnMapActor(CzReqTakeoffEquip.PacketId, JobGuard.OnMap, c => // clif_parse_UnequipItem
        {
            var r = CzReqTakeoffEquip.Decode(c.Bytes);
            return map => EquipRequest.TakeOff(map, c.Player, world.Data, r.Index - 2);
        })
        .OnMapActor(CzReqTakeoffEquipAll.PacketId, JobGuard.OnMap, c => // clif_parse_unequipall (clif.cpp:22818-22843)
        {
            var r = CzReqTakeoffEquipAll.Decode(c.Bytes);
            return map => EquipRequest.TakeOffAll(map, c.Player, world.Data, r.Location);
        })

        // Looks, hotkeys, names
        .OnMapActor(CzChangeDirection.PacketId, JobGuard.OnMap, c =>
        {
            var p = c.Player;
            var cd = CzChangeDirection.Decode(c.Bytes);
            return map =>
            {
                p.SetDirection((Dir)(cd.Dir & 7), cd.HeadDir & 0xff);
                map.SendArea(p.X, p.Y, new ZcChangeDirection { SrcId = (uint)p.Id, HeadDir = (ushort)p.HeadDir, Dir = (byte)p.Dir }, p);
                // clif_changed_dir(AREA_WOS), then the disguise's copy with head 0 (clif.cpp:11595-11600)
                if (p.Disguise != 0) p.Send(new ZcChangeDirection { SrcId = Core.Units.Disguise.SelfId(p), HeadDir = 0, Dir = (byte)p.Dir });
            };
        })
        .OnMapActor(CzShortcutKeyChange2.PacketId, JobGuard.OnMap, c =>
        {
            var hk = CzShortcutKeyChange2.Decode(c.Bytes); // clif_parse_Hotkey
            return _ => HotkeyOps.Set(c.Player, hk.Tab, hk.Index, hk.Hotkey.IsSkill != 0, (int)hk.Hotkey.Id, hk.Hotkey.Count);
        })
        .OnMapActor(CzShortcutkeybarRotate2.PacketId, JobGuard.OnMap, c =>
        {
            var rs = CzShortcutkeybarRotate2.Decode(c.Bytes); // clif_parse_HotkeyRowShift
            return _ => HotkeyOps.RowShift(c.Player, rs.Tab, rs.Rowshift);
        })
        .OnMapActor(CzReqEmotion.PacketId, JobGuard.OnMap, c =>
        {
            var p = c.Player;
            var emotion = CzReqEmotion.Decode(c.Bytes).EmotionType;
            // clif_parse_Emotion (clif.cpp:11624-11668): Core/Units/PlayerEmotion.cs
            return map => PlayerEmotion.Request(map, p, emotion, world.WallClock.UnixSeconds(), world.Data.Battle, map.Random);
        })
        .OnMapActor(CzReqname.PacketId, JobGuard.OnMap, c =>
        {
            var p = c.Player;
            var target = (int)CzReqname.Decode(c.Bytes).Aid;
            return map =>
            {
                // clif_parse_GetCharNameRequest (clif.cpp:11470-11481): -own id is the disguise's; a unit off this map or
                // past AREA_SIZE (battle_config.area_size, check_distance_bl: the larger of dx and dy) gets no answer
                var id = target < 0 && -target == p.Id ? p.Id : target;
                if (map.Find(id) is not { } unit) return;
                var area = world.Data.Battle.Get("area_size", MapInstance.AreaSize);
                if (Math.Max(Math.Abs(p.X - unit.X), Math.Abs(p.Y - unit.Y)) > area) return;
                if (unit is Player t)
                {
                    var name = world.Social.Parties.NamePacket(t); // clif_name: party, guild and position names
                    if (t == p && p.Disguise != 0) name.Gid = -p.Id; // Requesting your own "shadow" name (clif.cpp:9940-9942)
                    p.Send(name);
                }
                else if (unit is Companion co) p.Send(co.NamePacket()); // clif_name BL_HOM / BL_MER
                else if (unit is Mob gm && Core.Social.GuildService.GuardianNamePacket(gm) is { } gn) p.Send(gn); // clif_name BL_MOB guardian
                // clif_name BL_NPC, and BL_MOB without guardian data or show_mob_info (conf/battle/monster.conf
                // default 0): ZC_ACK_REQNAMEALL_NPC with safestrncpy(name, nd->name / md->name, NAME_LENGTH).
                // The bytes are the script's / spawn line's own (§5.9); ud->title is setunittitle's.
                else if (unit is Npc or Mob or Pet && (unit is not Mob || world.Data.Battle.Get("show_mob_info", 0) == 0)) // BL_PET: pet.name
                {
                    var name = Encoding.Latin1.GetBytes(unit.DisplayName);
                    p.Send(new ZcAckReqnameallNpc { Gid = unit.Id, GroupId = unit.UnitGroupId, UnitName = name.Length > 23 ? name[..23] : name, Title = unit.Title }); // ud->group_id, ud->title
                }
            };
        })

        // Leaving
        .OnConnection(CzReqDisconnect.PacketId, RouteGate.OnMap, c => // clif_parse_QuitGame (clif.cpp:11449-11463)
        {
            var p = c.Player;
            void Quit(long now)
            {
                if (!PreventLogout.CanLog(p, world.Data.Battle, now)) { p.Send(new ZcAckReqDisconnect { Result = 1 }); return; }
                p.Send(new ZcAckReqDisconnect { Result = 0 });
                // drop_connection_on_quit (default no, battle.cpp:8834): the client closes the connection itself
                if (world.Data.Battle.Get("drop_connection_on_quit", 0) != 0) c.Conn.Close();
            }
            if (!Post(p, map => Quit(map.Now))) Quit(world.Clock.NowMs);
        })
        .OnConnection(CzRestart.PacketId, RouteGate.OnMap, async c =>
        {
            var p = c.Player;
            var type = CzRestart.Decode(c.Bytes).Type;
            if (type == 0) await RespawnAsync(p); // pc_respawn
            else if (type == 1 && !PreventLogout.CanLog(p, world.Data.Battle, world.Clock.NowMs))
                p.Send(new ZcAckReqDisconnect { Result = 1 }); // clif_parse_Restart: clif_disconnect_ack(sd, 1) (clif.cpp:11845-11853)
            else if (type == 1) // back to character select (clif_parse_Restart case 0x01)
            {
                c.Session.Restarting = true;
                p.Send(new ZcRestartAck { Type = 1 });
                c.Conn.Close();
            }
        })
        .OnMapActor(CzProgress.PacketId, JobGuard.OnMap, c => map => ScriptUnits.ProgressDone(c.Player, map.Now)) // clif_parse_progressbar (clif.cpp:11322-11350)
        .OnMapActor(CzMemorialdungeonCommand.PacketId, JobGuard.OnMap, c => // clif_parse_MemorialDungeonCommand (clif.cpp:18897-18909)
        {
            var p = c.Player;
            var command = CzMemorialdungeonCommand.Decode(c.Bytes).Command;
            return map =>
            {
                if (p.IsDead || map.InstanceId > 0) return; // pc_istrading is checked by the trade window
                if (command == 3) world.Instances.DestroyCommand(p); // COMMAND_MEMORIALDUNGEON_DESTROY_FORCE
            };
        });

    /// <summary>Packets without a route (clif_parse with no packet_db func: nothing happens), logged once each.</summary>
    private static Task ReportUnhandled(MapPacketContext c)
    {
        if (c.Session.Unhandled.Add(c.Id)) Console.WriteLine($"map: {c.Player.Character.Name}: unhandled 0x{c.Id:x4} ({c.Bytes.Length} bytes)");
        return Task.CompletedTask;
    }
}

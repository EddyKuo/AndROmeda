// The cart, vending, buying store, RODEX mail and refine window packets of the map server
// (clif_parse_PutItemToCart, clif_parse_GetItemFromCart, clif_parse_RemoveOption,
// clif_parse_OpenVending, clif_parse_CloseVending, clif_parse_VendingListReq,
// clif_parse_PurchaseReq2, clif_parse_ReqOpenBuyingStore, clif_parse_ReqCloseBuyingStore,
// clif_parse_ReqClickBuyingStore, clif_parse_ReqTradeBuyingStore, clif_parse_Mail_refreshinbox,
// clif_parse_Mail_read, clif_parse_Mail_getattach, clif_parse_Mail_delete, clif_parse_Mail_beginwrite,
// clif_parse_Mail_cancelwrite, clif_parse_Mail_setattach, clif_parse_Mail_winopen,
// clif_parse_Mail_Receiver_Check, clif_parse_Mail_send, clif_parse_refineui_add,
// clif_parse_refineui_refine, clif_parse_refineui_close; upstream/rathena/src/map/clif.cpp, commit 1c33058).
// Each runs on the player's map queue (Register adds the routes); the rules are in RoServer.Core/Items (Cart, Vending,
// BuyingStore, Mail, Refine). Written for ro_server.
using System.Text;
using RoServer.Bootstrap;
using RoServer.Core;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal static class MarketPackets
{
    private const int MailHeaderLength = 68; // clif_parse_Mail_send: PACKETVER > 20160330

    /// <summary>Adds the routes (MapServer.Routes.cs); each job runs only while the player is on the map.</summary>
    public static void Register(MapPacketRouter r, GameWorld world)
    {
        bool SearchStores() => world.Data.Battle.Get("feature.search_stores", 1) != 0;
        r
            // cart
            .OnMapActor(CzMoveItemFromBodyToCart.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzMoveItemFromBodyToCart.Decode(c.Bytes);
                return _ => // clif_parse_PutItemToCart: pc_istrading, pc_iscarton, pc_cant_act2, then MF_NOUSECART (clif.cpp:12590-12593)
                {
                    if (Cart.PutRequestBlocked(world, c.Player)) return;
                    if (!Market.MapFlag(world, c.Player, MapFlags.NoUseCart)) Cart.Put(world, c.Player, x.Index - 2, x.Count);
                };
            })
            .OnMapActor(CzMoveItemFromCartToBody.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzMoveItemFromCartToBody.Decode(c.Bytes);
                return _ => // clif_parse_GetItemFromCart: pc_iscarton, pc_cant_act2, then MF_NOUSECART (clif.cpp:12609-12612)
                {
                    if (Cart.TakeRequestBlocked(c.Player)) return;
                    if (!Market.MapFlag(world, c.Player, MapFlags.NoUseCart)) Cart.Take(world, c.Player, x.Index - 2, x.Amount);
                };
            })
            .OnMapActor(CzMoveItemFromCartToStore.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzMoveItemFromCartToStore.Decode(c.Bytes);
                return _ => { if (!Market.MapFlag(world, c.Player, MapFlags.NoUseCart)) Cart.ToStorage(world, c.Player, x.Index, x.Amount); };
            })
            .OnMapActor(CzMoveItemFromStoreToCart.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzMoveItemFromStoreToCart.Decode(c.Bytes);
                return _ => { if (!Market.MapFlag(world, c.Player, MapFlags.NoUseCart)) Cart.FromStorage(world, c.Player, x.Index, x.Amount); };
            })
            .OnMapActor(CzReqChangecart.PacketId, JobGuard.OnMap, c =>
            {
                var type = CzReqChangecart.Decode(c.Bytes).Type;
                return _ => Cart.Change(world, c.Player, type);
            })
            .OnMapActor(CzSelectcart.PacketId, JobGuard.OnMap, c => // clif_parse_SelectCart (MC_CARTDECORATE, Skills/ClassicGapSkills.cs)
            {
                var x = CzSelectcart.Decode(c.Bytes);
                return _ => Core.Skills.ClassicGapSkills.SelectCart(world, c.Player, (int)x.Aid, x.Type);
            })
            .OnMapActor(CzReqCartoff.PacketId, JobGuard.OnMap, c => _ => Cart.Remove(world, c.Player))

            // vending
            .OnMapActor(CzReqOpenstore2.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzReqOpenstore2.Decode(c.Bytes);
                var items = x.Items.Select(i => ((int)i.Index, (int)i.Amount, (int)Math.Min(i.Price, int.MaxValue))).ToList();
                var title = Mail.CString(x.StoreName, Vending.MessageSize - 1);
                return _ => Vending.HandleOpen(world, c.Player, title, x.Result != 0, items);
            })
            .OnMapActor(CzReqClosestore.PacketId, JobGuard.OnMap, c => _ => Vending.Close(c.Player))
            .OnMapActor(CzReqBuyFrommc.PacketId, JobGuard.OnMap, c =>
            {
                var aid = (int)CzReqBuyFrommc.Decode(c.Bytes).Aid;
                return map => Vending.ListRequest(map, c.Player, aid);
            })
            .OnMapActor(CzPcPurchaseItemlistFrommc2.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzPcPurchaseItemlistFrommc2.Decode(c.Bytes);
                var items = x.Items.Select(i => ((int)i.Count, (int)i.Index)).ToList();
                return map => Vending.Purchase(world, map, c.Player, (int)x.Aid, (int)x.UniqueId, items);
            })

            // buying store
            .OnMapActor(CzReqOpenBuyingStore.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzReqOpenBuyingStore.Decode(c.Bytes);
                var items = x.Items.Select(i => ((int)i.ItemId, (int)i.Amount, (int)Math.Min(i.Price, int.MaxValue))).ToList();
                var title = Mail.CString(x.StoreName, Vending.MessageSize - 1);
                return _ => BuyingStore.Create(world, c.Player, (int)Math.Min(x.ZenyLimit, int.MaxValue), x.Result != 0, title, items);
            })
            .OnMapActor(CzReqCloseBuyingStore.PacketId, JobGuard.OnMap, c => _ => BuyingStore.Close(c.Player))
            .OnMapActor(CzReqClickToBuyingStore.PacketId, JobGuard.OnMap, c =>
            {
                var aid = (int)CzReqClickToBuyingStore.Decode(c.Bytes).Aid;
                return map => BuyingStore.OpenList(world, map, c.Player, aid);
            })
            .OnMapActor(CzReqTradeBuyingStore.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzReqTradeBuyingStore.Decode(c.Bytes);
                var items = x.Items.Select(i => ((int)i.Index, (int)i.ItemId, (int)i.Amount)).ToList();
                return map => BuyingStore.Trade(world, map, c.Player, (int)x.Aid, (int)x.StoreId, items);
            })

            // RODEX mail
            .OnMapActor(CzOpenMailbox2.PacketId, JobGuard.OnMap, c => _ => { if (!Mail.InvalidOperation(world, c.Player)) Mail.Open(world, c.Player, reload: false); })
            .OnMapActor(CzReqRefreshMailList2.PacketId, JobGuard.OnMap, c => _ => { if (!Mail.InvalidOperation(world, c.Player)) Mail.Open(world, c.Player, reload: true); })
            .OnConnection(CzCloseMailbox.PacketId, RouteGate.OnMap, _ => { }) // clif_parse_Mail_close: nothing on RODEX
            .OnMapActor(CzReqReadMail.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzReqReadMail.Decode(c.Bytes);
                return _ => { if (!Mail.InvalidOperation(world, c.Player)) Mail.Read(world, c.Player, x.MailId); };
            })
            .OnMapActor(CzReqZenyFromMail.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzReqZenyFromMail.Decode(c.Bytes);
                return _ => { if (!Mail.InvalidOperation(world, c.Player)) Mail.GetAttachment(world, c.Player, x.MailId, zeny: true); };
            })
            .OnMapActor(CzReqItemFromMail.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzReqItemFromMail.Decode(c.Bytes);
                return _ => { if (!Mail.InvalidOperation(world, c.Player)) Mail.GetAttachment(world, c.Player, x.MailId, zeny: false); };
            })
            .OnMapActor(CzReqDeleteMail.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzReqDeleteMail.Decode(c.Bytes);
                return _ => { if (!Mail.InvalidOperation(world, c.Player)) Mail.Delete(world, c.Player, x.MailId); };
            })
            .OnMapActor(CzReqOpenWriteMail.PacketId, JobGuard.OnMap, c =>
            {
                var name = Mail.CString(CzReqOpenWriteMail.Decode(c.Bytes).ReceiveName, Mail.NameLength - 1);
                return _ => { if (!Mail.InvalidOperation(world, c.Player)) Mail.BeginWrite(c.Player, name); };
            })
            .OnMapActor(CzReqCancelWriteMail.PacketId, JobGuard.OnMap, c => _ => Mail.CancelWrite(c.Player))
            .OnMapActor(CzReqAddItemToMail.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzReqAddItemToMail.Decode(c.Bytes);
                return _ => { if (!Mail.InvalidOperation(world, c.Player)) Mail.Attach(world, c.Player, x.Index, x.Count); };
            })
            .OnMapActor(CzReqRemoveItemMail.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzReqRemoveItemMail.Decode(c.Bytes);
                return _ => Mail.RemoveItem(c.Player, world.Data, x.Index, x.Cnt);
            })
            .OnMapActor(CzCheckname2.PacketId, JobGuard.OnMap, c =>
            {
                var name = Encoding.Latin1.GetString(Mail.CString(CzCheckname2.Decode(c.Bytes).Name, Mail.NameLength - 1));
                return _ => { if (!Mail.InvalidOperation(world, c.Player)) Mail.CheckReceiver(world, c.Player, name); };
            })
            .OnMapActor(CzReqWriteMail2.PacketId, JobGuard.OnMap, c =>
            {
                var p = c.Player;
                Action<MapInstance> failed = _ => p.Send(new ZcWriteMailResult { Result = (sbyte)MailSendResult.Failed });
                if (c.Bytes.Length < MailHeaderLength) return failed;
                // the decoder reads Titlelength then TextcontentsLength bytes after the header and fails when either runs
                // past the packet: rathena's "Invalid Rodex mail content length" (clif.cpp:16862-16866)
                CzReqWriteMail2 x;
                try { x = CzReqWriteMail2.Decode(c.Bytes); }
                catch (ProtocolException) { return failed; }
                var title = Mail.CString(x.Title, Mail.TitleLength - 1);
                var text = Mail.CString(x.Text, Mail.BodyLength - 1);
                var receiver = Encoding.Latin1.GetString(Mail.CString(x.ReceiveName, Mail.NameLength - 1));
                var zeny = x.Zeny;
                return _ => { if (!Mail.InvalidOperation(world, p)) Mail.Send(world, p, receiver, title, text, zeny, world.Clock.NowMs); };
            })

            // shop search window (clif.cpp:19448-19628)
            .OnMapActor(CzSearchStoreInfo.PacketId, JobGuard.OnMap, c =>
            {
                if (!SearchStores()) return null;
                var bytes = c.Bytes;
                const int header = 15; // sizeof(PACKET_CZ_SEARCH_STORE_INFO)
                if (bytes.Length < header || (bytes.Length - header) % 4 != 0) return null; // malformed / unexpected item list size
                var x = CzSearchStoreInfo.Decode(bytes);
                var ids = x.Entries.Select(e => (int)e.ItemId).ToList();
                var maxValue = (uint)world.Data.Battle.Get("vending_max_value", 1_000_000_000);
                if (ids.Count < x.ItemsCount + x.CardsCount || x.SearchType > SearchStore.TypeBuyingStore
                    || x.MinPrice > maxValue || x.MaxPrice > maxValue) return null;
                var items = ids.Take(x.ItemsCount).ToList();
                var cards = ids.Skip(x.ItemsCount).Take(x.CardsCount).ToList();
                return _ => SearchStore.Query(world, c.Player, x.SearchType, x.MinPrice, x.MaxPrice, items, cards, world.WallClock.UnixSeconds());
            })
            .OnMapActor(CzSearchStoreInfoNextPage.PacketId, JobGuard.OnMap, c => SearchStores() ? _ => SearchStore.Next(world, c.Player) : null)
            .OnMapActor(CzCloseSearchStoreInfo.PacketId, JobGuard.OnMap, c => SearchStores() ? _ => SearchStore.Close(c.Player) : null)
            .OnMapActor(CzSsilistItemClick.PacketId, JobGuard.OnMap, c =>
            {
                if (!SearchStores()) return null;
                var x = CzSsilistItemClick.Decode(c.Bytes);
                return map => SearchStore.Click(world, map, c.Player, (int)x.Aid, (int)x.StoreId, (int)x.ItemId);
            })

            // refine window
            .OnMapActor(CzRefiningSelectItem.PacketId, JobGuard.OnMap, c =>
            {
                var index = CzRefiningSelectItem.Decode(c.Bytes).Index;
                return _ => Refine.Select(c.Player, world.Data, index);
            })
            .OnMapActor(CzReqRefining.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzReqRefining.Decode(c.Bytes);
                return map => Refine.Request(world, c.Player, x.Index, (int)x.ItemId, x.BlacksmithBlessing != 0, map.Random);
            })
            .OnMapActor(CzCloseRefiningUi.PacketId, JobGuard.OnMap, c => _ => Refine.CloseUi(c.Player));
    }
}

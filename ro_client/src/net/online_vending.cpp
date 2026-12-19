// Online packet handlers: 擺攤、收購攤、攤販搜尋 (refactor stage B). The cases were moved
// unchanged out of the switch in Online::handle(); a `break` that left the
// switch is now `return`. Registered in register_vending_handlers().
#include "net/online.hpp"

namespace client {

void Online::register_vending_handlers(Dispatcher& table) {
    using namespace ro::protocol;
    constexpr const char* here = "online_vending.cpp";
    RO_ONLINE_PACKET(table, zc_open_search_store_info, on_zc_open_search_store_info, here);
    RO_ONLINE_PACKET(table, zc_search_store_info_ack, on_zc_search_store_info_ack, here);
    RO_ONLINE_PACKET(table, zc_search_store_info_failed, on_zc_search_store_info_failed, here);
    RO_ONLINE_PACKET(table, zc_ssilist_item_click_ack, on_zc_ssilist_item_click_ack, here);
    RO_ONLINE_PACKET(table, zc_open_buying_store, on_zc_open_buying_store, here);
    RO_ONLINE_PACKET(table, zc_failed_open_buying_store, on_zc_failed_open_buying_store, here);
    RO_ONLINE_PACKET(table, zc_myitemlist_buying_store, on_zc_myitemlist_buying_store, here);
    RO_ONLINE_PACKET(table, zc_buying_store_entry, on_zc_buying_store_entry, here);
    RO_ONLINE_PACKET(table, zc_disappear_buying_store_entry, on_zc_disappear_buying_store_entry, here);
    RO_ONLINE_PACKET(table, zc_ack_itemlist_buying_store, on_zc_ack_itemlist_buying_store, here);
    RO_ONLINE_PACKET(table, zc_update_item_from_buying_store2, on_zc_update_item_from_buying_store2, here);
    RO_ONLINE_PACKET(table, zc_item_delete_buying_store, on_zc_item_delete_buying_store, here);
    RO_ONLINE_PACKET(table, zc_failed_trade_buying_store_to_buyer, on_zc_failed_trade_buying_store_to_buyer, here);
    RO_ONLINE_PACKET(table, zc_failed_trade_buying_store_to_seller, on_zc_failed_trade_buying_store_to_seller, here);
    RO_ONLINE_PACKET(table, zc_openstore, on_zc_openstore, here);
    RO_ONLINE_PACKET(table, zc_store_entry, on_zc_store_entry, here);
    RO_ONLINE_PACKET(table, zc_disappear_entry, on_zc_disappear_entry, here);
    RO_ONLINE_PACKET(table, zc_ack_openstore2, on_zc_ack_openstore2, here);
    RO_ONLINE_PACKET(table, zc_pc_purchase_myitemlist, on_zc_pc_purchase_myitemlist, here);
    RO_ONLINE_PACKET(table, zc_pc_purchase_itemlist_frommc, on_zc_pc_purchase_itemlist_frommc, here);
    RO_ONLINE_PACKET(table, zc_deleteitem_from_mcstore2, on_zc_deleteitem_from_mcstore2, here);
    RO_ONLINE_PACKET(table, zc_pc_purchase_result_frommc, on_zc_pc_purchase_result_frommc, here);
}

RO_ONLINE_HANDLER(Online::on_zc_open_search_store_info) {
    using namespace ro::protocol;
    store_search_open = true;
    store_search_effect = packet.size() >= 4 ? std::uint16_t(packet[2] | packet[3] << 8) : 0;
    store_search_uses = packet.size() >= 5 ? packet[4] : 0;
    chat_lines.push_back({"商店搜尋開啟（剩 " + std::to_string(store_search_uses) +
                              " 次）：打 /search 物品名稱或編號 [卡:卡片] [收購] [最低價-最高價]",
                          ro::Rgba{200, 220, 255, 255}});
    if (link_ && link_->trace) {
        link_->trace("store search open, effect " + std::to_string(store_search_effect) + ", " +
                     std::to_string(store_search_uses) + " uses");
    }
}

RO_ONLINE_HANDLER(Online::on_zc_search_store_info_ack) {
    using namespace ro::protocol;
    auto result = decode_store_search(packet);
    store_search_uses = result.uses;
    if (!result.first_page && store_search_result) {
        for (auto& hit : result.hits) store_search_result->hits.push_back(std::move(hit));
        store_search_result->more = result.more;
    } else {
        store_search_result = std::move(result);
    }
    if (link_ && link_->trace) {
        link_->trace("store search: " + std::to_string(store_search_result->hits.size()) + " hits" +
                     (store_search_result->more ? ", more" : "") + ", " + std::to_string(store_search_uses) +
                     " uses left");
    }
}

RO_ONLINE_HANDLER(Online::on_zc_search_store_info_failed) {
    using namespace ro::protocol;
    static const char* const why[] = {"找不到符合的商店", "結果太多，請把條件寫得更精確", "搜尋次數用完了",
                                      "還不能再搜尋，請稍等", "那家店已經沒在賣（收）這個了"};
    const auto reason = packet.size() >= 3 ? packet[2] : 0;
    chat_lines.push_back({reason < 5 ? why[reason] : "商店搜尋失敗", ro::Rgba{255, 200, 120, 255}});
    if (link_->trace) link_->trace("store search failed " + std::to_string(reason));
}

RO_ONLINE_HANDLER(Online::on_zc_ssilist_item_click_ack) {
    using namespace ro::protocol;
    const auto x = packet.size() >= 6 ? std::int16_t(packet[2] | packet[3] << 8) : std::int16_t(-1);
    const auto y = packet.size() >= 6 ? std::int16_t(packet[4] | packet[5] << 8) : std::int16_t(-1);
    if (x < 0) {
        store_search_mark.reset();
        chat_lines.push_back({"那家店不在這張地圖", ro::Rgba{255, 200, 120, 255}});
    } else {
        store_search_mark = std::array<int, 2>{x, y};
        chat_lines.push_back({"商店在 (" + std::to_string(x) + ", " + std::to_string(y) + ")，小地圖上標了黃點",
                              ro::Rgba{200, 255, 200, 255}});
    }
    if (link_->trace) link_->trace("store at " + std::to_string(x) + "," + std::to_string(y));
}

RO_ONLINE_HANDLER(Online::on_zc_open_buying_store) {
    using namespace ro::protocol;
    buystore_slots = packet.size() >= 3 ? packet[2] : std::uint8_t(0);
    if (link_->trace) link_->trace("buying store setup, " + std::to_string(*buystore_slots) + " slots");
}

RO_ONLINE_HANDLER(Online::on_zc_failed_open_buying_store) {
    using namespace ro::protocol;
    const auto result = packet.size() >= 4 ? packet[2] | packet[3] << 8 : 0;
    chat_lines.push_back({result == 2   ? "收購商店開不成：收齊後會超過負重"
                          : result == 8 ? "收購商店開不成：沒有收購資料"
                                        : "收購商店開不成（代碼 " + std::to_string(result) + "）",
                          ro::Rgba{255, 120, 120, 255}});
}

RO_ONLINE_HANDLER(Online::on_zc_myitemlist_buying_store) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    my_buystore = decode_buystore_list(packet);
    buystore_signs[self] = buystore_title;
    ++my_buystore_version;
    if (link_->trace) {
        for (const auto& item : my_buystore->items) {
            link_->trace("my buying store wants " + std::to_string(item.amount) + " x " +
                         std::to_string(item.item_id) + " at " + std::to_string(item.price));
        }
    }
}

RO_ONLINE_HANDLER(Online::on_zc_buying_store_entry) {
    using namespace ro::protocol;
    auto sign = decode_vend_sign(packet); // same layout as ZC_STORE_ENTRY
    buystore_signs[sign.account_id] = std::move(sign.title);
    if (link_->trace) link_->trace("buying store sign " + buystore_signs[sign.account_id]);
}

RO_ONLINE_HANDLER(Online::on_zc_disappear_buying_store_entry) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto owner = packet.size() >= 6 ? std::uint32_t(packet[2] | packet[3] << 8 | packet[4] << 16 |
                                                          std::uint32_t(packet[5]) << 24)
                                          : 0u;
    buystore_signs.erase(owner);
    if (owner == self) {
        my_buystore.reset();
        ++my_buystore_version;
    }
}

RO_ONLINE_HANDLER(Online::on_zc_ack_itemlist_buying_store) {
    using namespace ro::protocol;
    buystore_list = decode_buystore_list(packet);
    if (link_->trace) {
        link_->trace("buying store of " + std::to_string(buystore_list->account_id) + ", " +
                     std::to_string(buystore_list->items.size()) + " items, limit " +
                     std::to_string(buystore_list->zeny_limit));
    }
}

RO_ONLINE_HANDLER(Online::on_zc_update_item_from_buying_store2) {
    using namespace ro::protocol;
    const auto update = decode_buystore_update(packet);
    if (my_buystore) {
        for (auto& item : my_buystore->items) {
            if (item.item_id == update.item_id) {
                item.amount = std::uint16_t(item.amount > update.amount ? item.amount - update.amount : 0);
            }
        }
        std::erase_if(my_buystore->items, [](const auto& item) { return item.amount == 0; });
        my_buystore->zeny_limit = update.zeny_limit;
        ++my_buystore_version;
    }
    chat_lines.push_back({"收到 " + std::to_string(update.amount) + " 個，付出 " + std::to_string(update.zeny) +
                              " Zeny",
                          ro::Rgba{200, 255, 200, 255}});
    if (link_->trace) link_->trace("bought " + std::to_string(update.amount) + " for " + std::to_string(update.zeny));
}

RO_ONLINE_HANDLER(Online::on_zc_item_delete_buying_store) {
    using namespace ro::protocol;
    const auto sold = decode_buystore_sold(packet);
    if (const auto it = inventory_.find(sold.index); it != inventory_.end()) {
        if (it->second.amount <= sold.amount) inventory_.erase(it);
        else it->second.amount = std::uint16_t(it->second.amount - sold.amount);
        ++inventory_version_;
    }
    chat_lines.push_back({"賣給收購商店 " + std::to_string(sold.amount) + " 個，每個 " + std::to_string(sold.price) +
                              " Zeny",
                          ro::Rgba{200, 255, 200, 255}});
    if (link_->trace) {
        link_->trace("sold to buying store " + std::to_string(sold.amount) + " at " + std::to_string(sold.price));
    }
}

RO_ONLINE_HANDLER(Online::on_zc_failed_trade_buying_store_to_buyer) {
    using namespace ro::protocol;
    const auto result = packet.size() >= 4 ? packet[2] | packet[3] << 8 : 0;
    chat_lines.push_back({result == 3   ? "收購上限的 Zeny 用完了，收購商店關閉"
                          : result == 4 ? "要收的東西都收齊了，收購商店關閉"
                                        : "收購商店關閉（代碼 " + std::to_string(result) + "）",
                          ro::Rgba{200, 220, 255, 255}});
}

RO_ONLINE_HANDLER(Online::on_zc_failed_trade_buying_store_to_seller) {
    using namespace ro::protocol;
    const auto result = packet.size() >= 4 ? packet[2] | packet[3] << 8 : 0;
    chat_lines.push_back({result == 6   ? "賣不成：數量超過對方要收的"
                          : result == 7 ? "賣不成：對方的 Zeny 不夠"
                                        : "賣不成（代碼 " + std::to_string(result) + "）",
                          ro::Rgba{255, 120, 120, 255}});
    if (link_->trace) link_->trace("buying store trade failed " + std::to_string(result));
}

RO_ONLINE_HANDLER(Online::on_zc_openstore) {
    using namespace ro::protocol;
    vend_slots = packet.size() >= 4 ? std::uint16_t(packet[2] | packet[3] << 8) : std::uint16_t(0);
    if (link_->trace) link_->trace("vending setup, " + std::to_string(*vend_slots) + " slots");
}

RO_ONLINE_HANDLER(Online::on_zc_store_entry) {
    using namespace ro::protocol;
    auto sign = decode_vend_sign(packet);
    vend_signs[sign.account_id] = std::move(sign.title);
    if (link_->trace) link_->trace("shop sign " + vend_signs[sign.account_id]);
}

RO_ONLINE_HANDLER(Online::on_zc_disappear_entry) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto owner = packet.size() >= 6 ? std::uint32_t(packet[2] | packet[3] << 8 | packet[4] << 16 |
                                                          std::uint32_t(packet[5]) << 24)
                                          : 0u;
    vend_signs.erase(owner);
    if (owner == self) {
        my_vend.reset();
        ++my_vend_version;
    }
}

RO_ONLINE_HANDLER(Online::on_zc_ack_openstore2) {
    using namespace ro::protocol;
    if (packet.size() > 2 && packet[2] != 0) {
        chat_lines.push_back({"開店失敗（代碼 " + std::to_string(packet[2]) + "）", ro::Rgba{255, 120, 120, 255}});
    }
}

RO_ONLINE_HANDLER(Online::on_zc_pc_purchase_myitemlist) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    my_vend = decode_vend_own_list(packet);
    vend_signs[self] = vend_title;
    ++my_vend_version;
    if (link_->trace) link_->trace("my shop open, " + std::to_string(my_vend->items.size()) + " items");
}

RO_ONLINE_HANDLER(Online::on_zc_pc_purchase_itemlist_frommc) {
    using namespace ro::protocol;
    vend_list = decode_vend_list(packet);
    if (link_->trace) link_->trace("shop of " + std::to_string(vend_list->account_id) + ", " +
                                   std::to_string(vend_list->items.size()) + " items");
}

RO_ONLINE_HANDLER(Online::on_zc_deleteitem_from_mcstore2) {
    using namespace ro::protocol;
    const auto sold = decode_vend_sold(packet);
    if (my_vend) {
        // VendingReport row (Store.js onDeleteVendingItem; date at offset 10).
        for (const auto& item : my_vend->items) {
            if (item.index == sold.index) {
                // live-verify: VendingReport.js add looks the buyer up by CID
                // (EntityManager.getByCID) when the row arrives.
                std::string buyer;
                for (const auto& [id, actor] : actors_) {
                    if (actor.info.char_id == sold.buyer) buyer = ro::protocol::display_name(actor.info.name);
                }
                shop_enchant.vending_sold({item.item_id, sold.amount, sold.buyer,
                                           std::uint32_t(packet[10] | packet[11] << 8 | packet[12] << 16 |
                                                         std::uint32_t(packet[13]) << 24),
                                           std::int32_t(sold.zeny), buyer});
            }
        }
        for (auto& item : my_vend->items) {
            if (item.index == sold.index) item.amount = std::uint16_t(item.amount > sold.amount ? item.amount - sold.amount : 0);
        }
        std::erase_if(my_vend->items, [](const auto& item) { return item.amount == 0; });
        ++my_vend_version;
    }
    chat_lines.push_back({"賣出 " + std::to_string(sold.amount) + " 個，得到 " + std::to_string(sold.zeny) + " Zeny",
                          ro::Rgba{200, 255, 200, 255}});
    if (link_->trace) link_->trace("sold " + std::to_string(sold.amount) + " for " + std::to_string(sold.zeny));
}

RO_ONLINE_HANDLER(Online::on_zc_pc_purchase_result_frommc) {
    using namespace ro::protocol;
    vend_buy_result = decode_vend_buy_result(packet);
    if (link_->trace) link_->trace("vending buy result " + std::to_string(*vend_buy_result));
}

} // namespace client

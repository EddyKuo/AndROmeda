// Online packet handlers: NPC 對話、NPC 商店、NPC 音樂與圖片、小地圖標記 (refactor stage B). The cases were moved
// unchanged out of the switch in Online::handle(); a `break` that left the
// switch is now `return`. Registered in register_npc_handlers().
#include "net/online.hpp"

namespace client {

void Online::register_npc_handlers(Dispatcher& table) {
    using namespace ro::protocol;
    constexpr const char* here = "online_npc.cpp";
    RO_ONLINE_PACKET(table, zc_compass, on_zc_compass, here);
    RO_ONLINE_PACKET(table, zc_show_image, on_zc_show_image, here);
    RO_ONLINE_PACKET(table, zc_select_dealtype, on_zc_select_dealtype, here);
    RO_ONLINE_PACKET(table, zc_pc_purchase_itemlist, on_zc_pc_purchase_itemlist, here);
    RO_ONLINE_PACKET(table, zc_pc_sell_itemlist, on_zc_pc_sell_itemlist, here);
    RO_ONLINE_PACKET(table, zc_pc_purchase_result, on_zc_pc_purchase_result, here);
    RO_ONLINE_PACKET(table, zc_pc_sell_result, on_zc_pc_sell_result, here);
    RO_ONLINE_PACKET(table, zc_say_dialog, on_zc_say_dialog, here);
    RO_ONLINE_PACKET(table, zc_wait_dialog, on_zc_say_dialog, here);
    RO_ONLINE_PACKET(table, zc_close_dialog, on_zc_say_dialog, here);
    RO_ONLINE_PACKET(table, zc_menu_list, on_zc_say_dialog, here);
    RO_ONLINE_PACKET(table, zc_open_editdlg, on_zc_say_dialog, here);
    RO_ONLINE_PACKET(table, zc_open_editdlgstr, on_zc_say_dialog, here);
    RO_ONLINE_PACKET(table, zc_clear_dialog, on_zc_say_dialog, here);
    RO_ONLINE_PACKET(table, npc_media::zc_play_npc_bgm, on_npc_media_zc_play_npc_bgm, here);
    RO_ONLINE_PACKET(table, npc_media::zc_play_npc_bgm_old, on_npc_media_zc_play_npc_bgm, here);
    RO_ONLINE_PACKET(table, npc_media::zc_sound, on_npc_media_zc_play_npc_bgm, here);
}

RO_ONLINE_HANDLER(Online::on_zc_compass) {
    using namespace ro::protocol;
    const auto mark = decode_compass(packet);
    const auto key = std::pair{mark.npc, mark.id};
    if (mark.type == 2) {
        marks.erase(key);
    } else {
        const ro::Rgba colour{std::uint8_t(mark.color >> 16), std::uint8_t(mark.color >> 8),
                              std::uint8_t(mark.color), 255};
        marks[key] = {mark.x, mark.y, colour, mark.type == 0 ? double(SDL_GetTicks()) + 15000 : 0};
    }
    if (link_->trace) {
        link_->trace("mark " + std::to_string(mark.id) + " at " + std::to_string(mark.x) + "," +
                     std::to_string(mark.y) + " type " + std::to_string(mark.type));
    }
}

RO_ONLINE_HANDLER(Online::on_zc_show_image) {
    using namespace ro::protocol;
    cutin = decode_cutin(packet);
    if (cutin.type == 255) cutin.image.clear();
    ++cutin_version;
    if (link_->trace) link_->trace("cutin '" + cutin.image + "' at " + std::to_string(cutin.type));
}

RO_ONLINE_HANDLER(Online::on_zc_select_dealtype) {
    using namespace ro::protocol;
    deal_npc = decode_deal_type(packet);
    if (link_->trace) link_->trace("shop " + std::to_string(*deal_npc) + ": buy or sell?");
}

RO_ONLINE_HANDLER(Online::on_zc_pc_purchase_itemlist) {
    using namespace ro::protocol;
    buy_list = decode_buy_list(packet);
    if (link_->trace) link_->trace("shop sells " + std::to_string(buy_list->size()) + " items");
}

RO_ONLINE_HANDLER(Online::on_zc_pc_sell_itemlist) {
    using namespace ro::protocol;
    sell_list = decode_sell_list(packet);
    if (link_->trace) link_->trace("shop buys " + std::to_string(sell_list->size()) + " of ours");
}

RO_ONLINE_HANDLER(Online::on_zc_pc_purchase_result) {
    using namespace ro::protocol;
    if (shops_inv.purchase_result(decode_shop_result(packet))) { // shops_inv: a barter's result
        if (feed) tap().buy_answer(decode_shop_result(packet));
        return;
    }
    buy_result = decode_shop_result(packet);
    if (feed) tap().buy_answer(*buy_result);
    if (link_->trace) link_->trace("buy result " + std::to_string(*buy_result));
}

RO_ONLINE_HANDLER(Online::on_zc_pc_sell_result) {
    using namespace ro::protocol;
    sell_result = decode_shop_result(packet);
    if (feed) tap().sell_answer(*sell_result);
    if (link_->trace) link_->trace("sell result " + std::to_string(*sell_result));
}

// zc_say_dialog, zc_wait_dialog, zc_close_dialog, zc_menu_list, zc_open_editdlg, zc_open_editdlgstr, zc_clear_dialog
RO_ONLINE_HANDLER(Online::on_zc_say_dialog) {
    using namespace ro::protocol;
    auto dialog = decode_npc_dialog(packet);
    if (link_->trace) {
        static const char* const kinds[] = {"say", "next", "close", "menu", "number", "text", "clear"};
        std::string what = std::string("npc ") + kinds[int(dialog.kind)];
        if (!dialog.message.empty()) what += ": " + dialog.message;
        for (const auto& option : dialog.options) what += " [" + option + "]";
        link_->trace(what);
    }
    dialogs.push_back(std::move(dialog));
}

// npc_media::zc_play_npc_bgm, npc_media::zc_play_npc_bgm_old, npc_media::zc_sound
RO_ONLINE_HANDLER(Online::on_npc_media_zc_play_npc_bgm) {
    using namespace ro::protocol;
    npc_audio.handle(packet);
}

} // namespace client

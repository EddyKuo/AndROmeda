// The feature modules as ClientModule adapters and their phase orders
// (refactor stage C, docs/9-archive/94-client-features/refactor.md §11).
//
// Each adapter forwards to the feature's objects in Online (*_data) and
// GameWindows (*_windows) exactly as online.cpp and game_windows.cpp called
// them before stage C; the comments name the old call site. The orders below
// are the old call orders, one list per phase.
#include "app/client_module.hpp"

#include "net/online.hpp"
#include "net/online_localize.hpp"

#include "ui/game_windows.hpp"
#include "ui/npc_markup.hpp"

#include <SDL3/SDL_timer.h>

#include <ctime>

#include <iostream>
#include <map>
#include <stdexcept>

namespace client {

// Private members the adapters need (friend of Online and GameWindows).
struct ModuleAccess {
    static void send(Online& online, const ro::protocol::Bytes& packet) { online.send(packet); }
    // online.cpp: `if (link_ && link_->trace) link_->trace(line);`
    static void trace(Online& online, const std::string& line) {
        if (online.link_ && online.link_->trace) online.link_->trace(line);
    }
    // What a plugin bought. The market gives no reason for a refusal.
    static void market_answer(Online& online, int code) {
        if (online.feed) online.tap().buy_answer(code);
    }
    static void apply_window_edits(Online& online) { online.apply_window_edits(); }
    // 0179 index.W result.B, after the bag shows it (a plugin's ticket).
    static void identify_answer(Online& online, const ro::protocol::Bytes& packet) {
        if (!online.feed || packet.size() < 5 || (packet[0] | packet[1] << 8) != window_data::zc_ack_itemidentify) return;
        online.tap().identify_answer(packet[2] | packet[3] << 8, packet[4] == 0);
    }
    // 018f result.W item.L; 0, 2: made, 1, 3: not (a plugin's ticket).
    static void make_answer(Online& online, const ro::protocol::Bytes& packet) {
        if (!online.feed || packet.size() < 8 || (packet[0] | packet[1] << 8) != equip_misc::zc_ack_reqmakingitem) return;
        const auto item = std::uint32_t(packet[4]) | std::uint32_t(packet[5]) << 8 | std::uint32_t(packet[6]) << 16 |
                          std::uint32_t(packet[7]) << 24;
        online.tap().make_answer(item, (packet[2] & 1) == 0);
    }
    // 0188 result.W index.W refine.W and 017d equip.W card.W result.B, after the bag shows them (a plugin's ticket).
    static void smith_answer(Online& online, const ro::protocol::Bytes& packet) {
        if (!online.feed || packet.size() < 7) return;
        const auto u16 = [&](std::size_t at) { return packet[at] | packet[at + 1] << 8; };
        if (u16(0) == window_data::zc_ack_itemrefining && packet.size() >= 8) {
            online.tap().refine_answer(u16(4), u16(2), u16(6));
        } else if (u16(0) == window_data::zc_ack_itemcomposition) {
            online.tap().card_answer(u16(2), u16(4), packet[6] == 0);
        }
    }
    static void apply_fx(Online& online, World& world, Character& hero, const Online::MapChange& map_change) {
        online.apply_fx(world, hero, map_change);
    }
    // shops_inv: ZC_INVENTORY_TAB moves bag items between tabs.
    static void apply_tab_moves(Online& online) {
        for (const auto& [index, favorite] : online.shops_inv.take_tab_moves()) {
            if (const auto it = online.inventory_.find(index); it != online.inventory_.end()) {
                it->second.place_etc_tab = favorite;
                ++online.inventory_version_;
            }
        }
    }

    // GameWindows (game_windows.cpp).
    static void polish_after_click(GameWindows& windows, const WindowContext& ctx) { windows.polish_after_click(ctx); }
    static void after_social_click(GameWindows& windows, const WindowContext& ctx) { windows.after_social_click(ctx); }
    static void after_equip_misc_click(GameWindows& windows, const WindowContext& ctx) {
        windows.after_equip_misc_click(ctx);
    }
    // The context of the last draw (chat commands have none of their own).
    static const WindowContext* last_ctx(const GameWindows& windows) {
        return windows.last_ctx_ ? &*windows.last_ctx_ : nullptr;
    }
    static std::uint32_t selected_quest(const GameWindows& windows) { return windows.quest_.selected(); }
};

namespace {

using ro::protocol::Bytes;

double now_ms() { return double(SDL_GetTicks()); }

void claim(ModuleClaims& claims, std::uint16_t id, std::string_view constant, std::string_view module) {
    claims.add(id, nullptr, constant, module);
}
#define RO_CLAIM(ns, id) claim(claims, ns::id, #id, name())

// Sends a module's outbox and copies its notices into the chat (the lines
// Online::update() repeated per module).
template <typename Module>
void send_outbox(Online& online, Module& module) {
    for (auto& request : module.take_outbox()) ModuleAccess::send(online, request);
}
template <typename Module>
void notices_to_chat(Online& online, Module& module) {
    for (auto& line : module.take_notices()) online.chat_lines.push_back({line.text, line.color});
}
template <typename Module>
void traces(Online& online, Module& module) {
    for (auto& line : module.take_traces()) ModuleAccess::trace(online, line);
}

// Quests, pet, homunculus, mercenary and item dialogs (window_data.hpp).
// Its windows are GameWindows' own panels.
class WindowDataModule final : public ClientModule {
public:
    std::string_view name() const override { return "window_data"; }
    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(window_data, zc_all_quest_list3);
        RO_CLAIM(window_data, zc_add_quest_ex);
        RO_CLAIM(window_data, zc_hunting_quest_info);
        RO_CLAIM(window_data, zc_update_mission_hunt_ex);
        RO_CLAIM(window_data, zc_del_quest);
        RO_CLAIM(window_data, zc_active_quest);
        RO_CLAIM(window_data, zc_petegg_list);
        RO_CLAIM(window_data, zc_property_pet);
        RO_CLAIM(window_data, zc_feed_pet);
        RO_CLAIM(window_data, zc_changestate_pet);
        RO_CLAIM(window_data, zc_property_homun);
        RO_CLAIM(window_data, zc_changestate_mer);
        RO_CLAIM(window_data, zc_feed_mer);
        RO_CLAIM(window_data, zc_ho_par_change);
        RO_CLAIM(window_data, zc_mer_init);
        RO_CLAIM(window_data, zc_mer_par_change);
        RO_CLAIM(window_data, zc_itemidentify_list);
        RO_CLAIM(window_data, zc_itemcomposition_list);
        RO_CLAIM(window_data, zc_notify_weaponitemlist);
        RO_CLAIM(window_data, zc_repairitemlist);
        RO_CLAIM(window_data, zc_ack_itemidentify);
        RO_CLAIM(window_data, zc_ack_itemcomposition);
        RO_CLAIM(window_data, zc_ack_itemrefining);
        RO_CLAIM(window_data, zc_ack_weaponrefine);
        RO_CLAIM(window_data, zc_ack_itemrepair);
    }
    // handle_unclaimed: `if (window_data.handle(packet)) apply_window_edits();`
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        if (!online.window_data.handle(packet)) return false;
        ModuleAccess::apply_window_edits(online);
        ModuleAccess::identify_answer(online, packet);
        ModuleAccess::smith_answer(online, packet);
        localize_server_words(online);
        return true;
    }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.window_data);
        notices_to_chat(online, online.window_data);
    }
};

// RODEX mail and the refine UI (mail_refine_data.hpp, mail_refine_windows.hpp).
class MailRefineModule final : public ClientModule {
public:
    std::string_view name() const override { return "mail_refine"; }
    // --- windows: GameWindows::mail_refine (mail_refine_windows.hpp) ---
    bool command(GameWindows& w, const std::string& line, std::string&) const override {
        return w.mail_refine.command(line);
    }
    bool key(GameWindows& w, SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx) const override {
        return w.mail_refine.key(key, mod, ctx);
    }
    bool typing(const GameWindows& w) const override { return w.mail_refine.typing(); }
    bool text_input(GameWindows& w, const std::string& utf8) const override {
        if (!w.mail_refine.typing()) return false;
        w.mail_refine.text_input(utf8);
        return true;
    }
    bool contains(const GameWindows& w, float x, float y) const override { return w.mail_refine.contains(x, y); }
    bool mouse_down(GameWindows& w, float x, float y, int clicks, const WindowContext& ctx) const override {
        return w.mail_refine.mouse_down(x, y, clicks, ctx, std::uint32_t(std::time(nullptr)));
    }
    void mouse_up(GameWindows& w) const override { w.mail_refine.mouse_up(); }
    void mouse_move(GameWindows& w, float x, float y, int sw, int sh) const override { w.mail_refine.mouse_move(x, y, sw, sh); }
    // The wheel over its windows does nothing but is not passed on.
    bool wheel(GameWindows& w, float x, float y, float) const override { return w.mail_refine.contains(x, y); }
    bool bag_drop(GameWindows& w, std::uint16_t index, float x, float y, const WindowContext& ctx) const override {
        return w.mail_refine.bag_drop(index, x, y, ctx);
    }
    // Drawn on top of GameWindows' own panels.
    void draw(GameWindows& w, const WindowContext& ctx, std::uint32_t now_s, const Put& put) const override {
        w.mail_refine.draw(ctx, now_s, put);
    }

    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(mail_refine, zc_notify_unreadmail);
        RO_CLAIM(mail_refine, zc_ack_mail_list3);
        RO_CLAIM(mail_refine, zc_ack_read_rodex);
        RO_CLAIM(mail_refine, zc_ack_zeny_from_mail);
        RO_CLAIM(mail_refine, zc_ack_item_from_mail);
        RO_CLAIM(mail_refine, zc_ack_delete_mail);
        RO_CLAIM(mail_refine, zc_ack_open_write_mail);
        RO_CLAIM(mail_refine, zc_checkname);
        RO_CLAIM(mail_refine, zc_ack_add_item_rodex);
        RO_CLAIM(mail_refine, zc_ack_remove_item_mail);
        RO_CLAIM(mail_refine, zc_write_mail_result);
        RO_CLAIM(mail_refine, zc_open_refining_ui);
        RO_CLAIM(mail_refine, zc_refining_material_list);
        RO_CLAIM(mail_refine, zc_broadcast_itemrefining_result);
        RO_CLAIM(mail_refine, zc_ack_itemrefining); // falls through to window_data when not taken
    }
    // handle_unclaimed: ZC_ACK_ITEMREFINING falls through to window_data.
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        const bool taken = online.mail_refine.handle(packet);
        if (taken) localize_server_words(online);
        return taken;
    }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.mail_refine);
        notices_to_chat(online, online.mail_refine);
    }
};

// Escape menu, equipment view / switch, making lists (equip_misc_data.hpp, equip_misc_windows.hpp).
class EquipMiscModule final : public ClientModule {
public:
    std::string_view name() const override { return "equip_misc"; }
    // --- windows: GameWindows::equip_misc (equip_misc_windows.hpp) ---
    // Chat commands use the context of the last draw; none before the first.
    bool command(GameWindows& w, const std::string& line, std::string&) const override {
        const auto* ctx = ModuleAccess::last_ctx(w);
        return ctx && w.equip_misc.command(line, *ctx);
    }
    // Only while no box of GameWindows takes typed text.
    bool key(GameWindows& w, SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx) const override {
        return !w.typing() && w.equip_misc.key(key, mod, ctx);
    }
    bool contains(const GameWindows& w, float x, float y) const override { return w.equip_misc.contains(x, y); }
    bool mouse_down(GameWindows& w, float x, float y, int clicks, const WindowContext& ctx) const override {
        if (!w.equip_misc.mouse_down(x, y, clicks, ctx, now_ms())) return false;
        ModuleAccess::after_equip_misc_click(w, ctx); // Escape's settings / shortcut buttons
        return true;
    }
    void mouse_up(GameWindows& w) const override { w.equip_misc.mouse_up(); }
    void mouse_move(GameWindows& w, float x, float y, int sw, int sh) const override { w.equip_misc.mouse_move(x, y, sw, sh); }
    bool wheel(GameWindows& w, float x, float y, float dy) const override { return w.equip_misc.wheel(x, y, dy); }
    bool bag_drop(GameWindows& w, std::uint16_t index, float x, float y, const WindowContext& ctx) const override {
        return w.equip_misc.bag_drop(index, x, y, ctx);
    }
    void draw(GameWindows& w, const WindowContext& ctx, std::uint32_t, const Put& put) const override {
        w.equip_misc.draw(ctx, now_ms(), put);
    }

    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(equip_misc, zc_restart_ack);
        RO_CLAIM(equip_misc, zc_ack_req_disconnect);
        RO_CLAIM(equip_misc, zc_equipwin_microscope);
        RO_CLAIM(equip_misc, zc_config); // type 0 only (bugfix.md §1)
        RO_CLAIM(equip_misc, zc_config_notify);
        RO_CLAIM(equip_misc, zc_send_swap_equipitem_info);
        RO_CLAIM(equip_misc, zc_switchequip_add_result);
        RO_CLAIM(equip_misc, zc_switchequip_remove_result);
        RO_CLAIM(equip_misc, zc_ack_fullswitch);
        RO_CLAIM(equip_misc, zc_makingarrow_list);
        RO_CLAIM(equip_misc, zc_makableitemlist);
        RO_CLAIM(equip_misc, zc_makingitem_list);
        RO_CLAIM(equip_misc, zc_ack_reqmakingitem);
    }
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        if (!online.equip_misc.handle(packet, now_ms())) return false;
        ModuleAccess::make_answer(online, packet);
        return true;
    }
    void update(Online& online, double now) const override { online.equip_misc.tick(now); }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.equip_misc);
        // With the chat filter (the only module whose notices carry one).
        for (auto& line : online.equip_misc.take_notices()) online.chat_lines.push_back({line.text, line.color, line.filter});
    }
};

// Cash shop, roulette, enchant, Laphine, carts, vending report, guild dialog
// (shop_enchant_data.hpp, shop_enchant_windows.hpp).
class ShopEnchantModule final : public ClientModule {
public:
    std::string_view name() const override { return "shop_enchant"; }
    // --- windows: GameWindows::shop_enchant (shop_enchant_windows.hpp) ---
    bool command(GameWindows& w, const std::string& line, std::string&) const override {
        return w.shop_enchant.command(line);
    }
    bool key(GameWindows& w, SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx) const override {
        return w.shop_enchant.key(key, mod, ctx);
    }
    bool typing(const GameWindows& w) const override { return w.shop_enchant.typing(); }
    bool text_input(GameWindows& w, const std::string& utf8) const override {
        if (!w.shop_enchant.typing()) return false;
        w.shop_enchant.text_input(utf8);
        return true;
    }
    // Its windows and the cash shop / roulette buttons (GameWindows::contains
    // asked the buttons right after partials; a pure or, so same result).
    bool contains(const GameWindows& w, float x, float y) const override {
        return w.shop_enchant.contains(x, y) || w.shop_enchant.icons_contain(x, y);
    }
    // The buttons take clicks last (GameWindows::mouse_down), not here.
    bool mouse_down(GameWindows& w, float x, float y, int clicks, const WindowContext& ctx) const override {
        return w.shop_enchant.mouse_down(x, y, clicks, ctx);
    }
    void mouse_up(GameWindows& w) const override { w.shop_enchant.mouse_up(); }
    void mouse_move(GameWindows& w, float x, float y, int sw, int sh) const override { w.shop_enchant.mouse_move(x, y, sw, sh); }
    // Swallowed over its windows (not the buttons).
    bool wheel(GameWindows& w, float x, float y, float) const override { return w.shop_enchant.contains(x, y); }
    // EnchantGrade / LaphineSys / LaphineUpg / ItemReform onDrop.
    bool bag_drop(GameWindows& w, std::uint16_t index, float x, float y, const WindowContext& ctx) const override {
        if (!w.shop_enchant.contains(x, y)) return false;
        w.shop_enchant.bag_double_click(index, ctx);
        return true;
    }
    // partials: CashShopIcon under the windows.
    void draw_under(GameWindows& w, const WindowContext& ctx, const Put& put) const override {
        w.shop_enchant.draw_icons(ctx, put);
    }
    void draw(GameWindows& w, const WindowContext& ctx, std::uint32_t, const Put& put) const override {
        w.shop_enchant.draw(ctx, put);
    }

    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(shop_enchant, zc_ack_scheduler_cashitem);
        RO_CLAIM(shop_enchant, zc_se_cashshop_open);
        RO_CLAIM(shop_enchant, zc_se_pc_buy_cashitem_result);
        RO_CLAIM(shop_enchant, zc_notify_bargain_sale_selling);
        RO_CLAIM(shop_enchant, zc_ack_count_bargain_sale_item);
        RO_CLAIM(shop_enchant, zc_notify_bargain_sale_close);
        RO_CLAIM(shop_enchant, zc_ack_open_roulette);
        RO_CLAIM(shop_enchant, zc_ack_roulette_info);
        RO_CLAIM(shop_enchant, zc_ack_generate_roulette);
        RO_CLAIM(shop_enchant, zc_recv_roulette_item);
        RO_CLAIM(shop_enchant, zc_ui_open); // after world_info, which leaves the other types
        RO_CLAIM(shop_enchant, zc_ui_open_v3);
        RO_CLAIM(shop_enchant, zc_response_enchant);
        RO_CLAIM(shop_enchant, zc_grade_enchant_material_list);
        RO_CLAIM(shop_enchant, zc_grade_enchant_ack);
        RO_CLAIM(shop_enchant, zc_grade_enchant_broadcast_result);
        RO_CLAIM(shop_enchant, zc_open_reform_ui);
        RO_CLAIM(shop_enchant, zc_item_reform_ack);
        RO_CLAIM(shop_enchant, zc_random_combine_item_ui_open);
        RO_CLAIM(shop_enchant, zc_ack_random_combine_item);
        RO_CLAIM(shop_enchant, zc_random_upgrade_item_ui_open);
        RO_CLAIM(shop_enchant, zc_ack_random_upgrade_item);
        RO_CLAIM(shop_enchant, zc_selectcart);
    }
    // handle(): cards / options / grade of bag items.
    void observe(Online& online, const Bytes& packet) const override { online.shop_enchant.observe(packet); }
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        return online.shop_enchant.handle(packet);
    }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.shop_enchant);
        notices_to_chat(online, online.shop_enchant);
    }
};

// Homunculus / mercenary skills and orders, pet capture, auto-feed and
// evolution (companion_data.hpp, companion_windows.hpp: GameWindows' own panels).
class CompanionsModule final : public ClientModule {
public:
    std::string_view name() const override { return "companions"; }
    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(companion, zc_hoskillinfo_list);
        RO_CLAIM(companion, zc_mer_skillinfo_list);
        RO_CLAIM(companion, zc_hoskillinfo_update);
        RO_CLAIM(companion, zc_mer_skillinfo_update);
        RO_CLAIM(companion, zc_start_capture);
        RO_CLAIM(companion, zc_trycapture_monster);
        RO_CLAIM(companion, zc_config); // types 2 and 3, after equip_misc leaves them (bugfix.md §1)
        RO_CLAIM(companion, zc_config_notify4);
        RO_CLAIM(companion, zc_pet_evolution_result);
    }
    // handle_unclaimed: the last one, `else companions.handle(packet);`.
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        return online.companions.handle(packet);
    }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.companions);
        notices_to_chat(online, online.companions);
    }
};

// Achievements, bank, clan, reputation, navigation requests, ...
// (world_info_data.hpp, world_info_windows.hpp).
class WorldInfoModule final : public ClientModule {
public:
    std::string_view name() const override { return "world_info"; }
    // --- windows: GameWindows::world_info (world_info_windows.hpp) ---
    bool command(GameWindows& w, const std::string& line, std::string& reply) const override {
        return w.world_info.command(line, reply);
    }
    bool key(GameWindows& w, SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx) const override {
        return w.world_info.key(key, mod, ctx);
    }
    bool typing(const GameWindows& w) const override { return w.world_info.typing(); }
    bool text_input(GameWindows& w, const std::string& utf8) const override {
        if (!w.world_info.typing()) return false;
        w.world_info.text_input(utf8);
        return true;
    }
    bool contains(const GameWindows& w, float x, float y) const override { return w.world_info.contains(x, y); }
    bool mouse_down(GameWindows& w, float x, float y, int clicks, const WindowContext& ctx) const override {
        return w.world_info.mouse_down(x, y, clicks, ctx);
    }
    void mouse_up(GameWindows& w) const override { w.world_info.mouse_up(); }
    void mouse_move(GameWindows& w, float x, float y, int sw, int sh) const override { w.world_info.mouse_move(x, y, sw, sh); }
    bool wheel(GameWindows& w, float x, float y, float dy) const override { return w.world_info.wheel(x, y, dy); }
    // gps: the GPS button left of the minimap, under the windows.
    void draw_under(GameWindows& w, const WindowContext& ctx, const Put& put) const override {
        w.world_info.draw_under(ctx, put);
    }
    // The quest window's selection, for the quest helper.
    void draw(GameWindows& w, const WindowContext& ctx, std::uint32_t, const Put& put) const override {
        w.world_info.draw(ctx, w.quest_db, ModuleAccess::selected_quest(w), put);
    }

    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(world_info, zc_all_ach_list);
        RO_CLAIM(world_info, zc_ach_update);
        RO_CLAIM(world_info, zc_req_ach_reward_ack);
        RO_CLAIM(world_info, zc_ack_open_banking);
        RO_CLAIM(world_info, zc_banking_check);
        RO_CLAIM(world_info, zc_ack_banking_deposit);
        RO_CLAIM(world_info, zc_ack_banking_withdraw);
        RO_CLAIM(world_info, zc_ack_close_banking);
        RO_CLAIM(world_info, zc_ui_open); // its own types only, else shop_enchant
        RO_CLAIM(world_info, zc_ui_action);
        RO_CLAIM(world_info, zc_claninfo);
        RO_CLAIM(world_info, zc_notify_clan_connectinfo);
        RO_CLAIM(world_info, zc_ack_clan_leave);
        RO_CLAIM(world_info, zc_notify_clan_chat);
        RO_CLAIM(world_info, zc_repute_info);
        RO_CLAIM(world_info, zc_repute_open);
        RO_CLAIM(world_info, zc_mapproperty_r2);
        RO_CLAIM(world_info, zc_notify_ranking);
        RO_CLAIM(world_info, zc_monster_info);
        RO_CLAIM(world_info, zc_goldpccafe_point);
        RO_CLAIM(world_info, zc_navigation_active);
        RO_CLAIM(world_info, zc_ack_upload_macro_detector);
        RO_CLAIM(world_info, zc_complete_upload_macro_detector_captcha);
        RO_CLAIM(world_info, zc_ack_apply_macro_detector);
        RO_CLAIM(world_info, zc_apply_macro_detector);
        RO_CLAIM(world_info, zc_apply_macro_detector_captcha);
        RO_CLAIM(world_info, zc_preview_macro_detector_captcha);
        RO_CLAIM(world_info, zc_req_answer_macro_detector);
        RO_CLAIM(world_info, zc_close_macro_detector);
        RO_CLAIM(world_info, zc_ack_preview_macro_detector);
        RO_CLAIM(world_info, zc_ack_player_aid_in_range);
    }
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        const bool taken = online.world_info.handle(packet);
        if (taken) localize_server_words(online);
        return taken;
    }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.world_info);
        notices_to_chat(online, online.world_info);
    }
};

// The plugin window, the plugins' panels and the button left of the minimap (plugin_ui_window.hpp). No
// packets: what plugins do reaches the server through the plugin host's own actions.
class PluginsModule final : public ClientModule {
public:
    std::string_view name() const override { return "plugins"; }
    bool command(GameWindows& w, const std::string& line, std::string& reply) const override { return w.plugin_ui.command(line, reply); }
    bool key(GameWindows& w, SDL_Keycode key, SDL_Keymod, const WindowContext&) const override { return w.plugin_ui.key(key); }
    bool typing(const GameWindows& w) const override { return w.plugin_ui.typing(); }
    bool text_input(GameWindows& w, const std::string& utf8) const override {
        if (!w.plugin_ui.typing()) return false;
        w.plugin_ui.text_input(utf8);
        return true;
    }
    bool contains(const GameWindows& w, float x, float y) const override { return w.plugin_ui.contains(x, y); }
    bool mouse_down(GameWindows& w, float x, float y, int, const WindowContext& ctx) const override { return w.plugin_ui.mouse_down(x, y, ctx); }
    void mouse_up(GameWindows& w) const override { w.plugin_ui.mouse_up(); }
    void mouse_move(GameWindows& w, float x, float y, int sw, int sh) const override { w.plugin_ui.mouse_move(x, y, sw, sh); }
    bool wheel(GameWindows& w, float x, float y, float dy) const override { return w.plugin_ui.wheel(x, y, dy); }
    void draw_under(GameWindows& w, const WindowContext& ctx, const Put& put) const override { w.plugin_ui.draw_under(ctx, now_ms(), put); }
    void draw(GameWindows& w, const WindowContext& ctx, std::uint32_t, const Put& put) const override { w.plugin_ui.draw(ctx, put); }
};

// Announcements, pickups, whisper boxes, Private Airship (partials_data.hpp, partials_windows.hpp).
class PartialsModule final : public ClientModule {
public:
    std::string_view name() const override { return "partials"; }
    // --- windows: GameWindows::partials (partials_windows.hpp) ---
    bool command(GameWindows& w, const std::string& line, std::string& reply) const override {
        return w.partials.command(line, w.world_info.navi.target_map(), reply);
    }
    bool key(GameWindows& w, SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx) const override {
        return w.partials.key(key, mod, ctx);
    }
    bool typing(const GameWindows& w) const override { return w.partials.typing(); }
    bool text_input(GameWindows& w, const std::string& utf8) const override {
        if (!w.partials.typing()) return false;
        w.partials.text_input(utf8);
        return true;
    }
    bool contains(const GameWindows& w, float x, float y) const override { return w.partials.contains(x, y); }
    bool mouse_down(GameWindows& w, float x, float y, int clicks, const WindowContext& ctx) const override {
        if (!w.partials.mouse_down(x, y, clicks, ctx)) return false;
        ModuleAccess::polish_after_click(w, ctx); // ui-polish: ItemInfo preview / read
        return true;
    }
    void mouse_up(GameWindows& w) const override { w.partials.mouse_up(); }
    void mouse_move(GameWindows& w, float x, float y, int sw, int sh) const override { w.partials.mouse_move(x, y, sw, sh); }
    bool wheel(GameWindows& w, float x, float y, float dy) const override { return w.partials.wheel(x, y, dy); }
    bool bag_drop(GameWindows& w, std::uint16_t index, float x, float y, const WindowContext& ctx) const override {
        return w.partials.bag_drop(index, x, y, ctx);
    }
    // final-polish: the map name under the windows.
    void draw_under(GameWindows& w, const WindowContext& ctx, const Put& put) const override {
        w.partials.draw_under(ctx, now_ms(), put);
    }
    void draw(GameWindows& w, const WindowContext& ctx, std::uint32_t, const Put& put) const override {
        w.partials.draw(ctx, now_ms(), put);
    }

    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(partials, zc_private_airship_response);
    }
    // handle(): announce, obtain, whisper boxes.
    void observe(Online& online, const Bytes& packet) const override {
        const auto seen = online.partials.announce_version;
        online.partials.observe(packet, now_ms());
        // The banner in Chinese too, from the text without its "blue" /
        // "ssss" prefix (online_chat.cpp does the same for the chat line).
        if (online.partials.announce_version != seen && online.partials.announce && online.twro_text) {
            online.partials.announce->text = npc_markup::chat_line(online.twro_text->chat(online.partials.announce->text), true,
                                                                   online.window_data.item_name);
        }
    }
    // handle_unclaimed: ZC_PRIVATE_AIRSHIP_RESPONSE.
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        return online.partials.handle(packet);
    }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.partials);
        notices_to_chat(online, online.partials);
    }
};

// Chat commands, warp list, progress bar, ping and the other messages of the
// coverage inventory (coverage_extras.hpp; no windows).
class ExtrasModule final : public ClientModule {
public:
    std::string_view name() const override { return "extras"; }
    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(coverage, zc_ping_live);
        RO_CLAIM(coverage, zc_user_count);
        RO_CLAIM(coverage, zc_setting_whisper_pc);
        RO_CLAIM(coverage, zc_setting_whisper_state);
        RO_CLAIM(coverage, zc_whisper_list);
        RO_CLAIM(coverage, zc_ack_remember_warppoint);
        RO_CLAIM(coverage, zc_notify_mapinfo);
        RO_CLAIM(coverage, zc_warplist);
        RO_CLAIM(coverage, zc_autospelllist);
        RO_CLAIM(coverage, zc_skill_select_request);
        RO_CLAIM(coverage, zc_action_failure);
        RO_CLAIM(coverage, zc_msg_skill);
        RO_CLAIM(coverage, zc_starskill);
        RO_CLAIM(coverage, zc_starplace);
        RO_CLAIM(coverage, zc_notify_exp2);
        RO_CLAIM(coverage, zc_mvp_getting_item);
        RO_CLAIM(coverage, zc_boss_info);
        RO_CLAIM(coverage, zc_recover_penalty_overweight);
        RO_CLAIM(coverage, zc_progress);
        RO_CLAIM(coverage, zc_progress_cancel);
        RO_CLAIM(coverage, zc_ack_status_gm);
    }
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        // Type 0: nobody teleports on this map (rathena NOTIFY_MAPINFO_CANT_TP).
        const bool barred = packet.size() >= 4 && packet[0] == (coverage::zc_notify_mapinfo & 0xff) &&
                            packet[1] == (coverage::zc_notify_mapinfo >> 8) && packet[2] == 0 && packet[3] == 0;
        if (barred && online.feed) online.tap().teleport_barred();
        return online.extras.handle(packet, now_ms());
    }
    void update(Online& online, double now) const override { online.extras.tick(now); }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.extras);
        notices_to_chat(online, online.extras);
        for (auto& dialog : online.extras.take_dialogs()) online.dialogs.push_back(std::move(dialog));
        if (online.extras.take_no_ammunition() && online.feed) online.tap().no_ammunition();
        for (auto& id : online.extras.take_self_effects()) online.effect_events.push_back({std::move(id), online.self(), {}});
    }
};

// Market / barter / point shops, inventory expansion and tabs, material list
// (shops_inv_data.hpp, shops_inv_windows.hpp).
class ShopsInvModule final : public ClientModule {
public:
    std::string_view name() const override { return "shops_inv"; }
    // --- windows: GameWindows::shops_inv (shops_inv_windows.hpp) ---
    bool key(GameWindows& w, SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx) const override {
        return w.shops_inv.key(key, mod, ctx);
    }
    bool contains(const GameWindows& w, float x, float y) const override { return w.shops_inv.contains(x, y); }
    bool mouse_down(GameWindows& w, float x, float y, int clicks, const WindowContext& ctx) const override {
        return w.shops_inv.mouse_down(x, y, clicks, ctx);
    }
    void mouse_up(GameWindows& w) const override { w.shops_inv.mouse_up(); }
    void mouse_move(GameWindows& w, float x, float y, int sw, int sh) const override { w.shops_inv.mouse_move(x, y, sw, sh); }
    bool wheel(GameWindows& w, float x, float y, float dy) const override { return w.shops_inv.wheel(x, y, dy); }
    void draw(GameWindows& w, const WindowContext& ctx, std::uint32_t, const Put& put) const override {
        w.shops_inv.draw(ctx, put);
    }

    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(shops_inv, zc_npc_market_open);
        RO_CLAIM(shops_inv, zc_npc_market_purchase_result);
        RO_CLAIM(shops_inv, zc_npc_barter_market_iteminfo);
        RO_CLAIM(shops_inv, zc_npc_expanded_barter_market_iteminfo);
        RO_CLAIM(shops_inv, zc_pc_cash_point_itemlist);
        RO_CLAIM(shops_inv, zc_pc_cash_point_update);
        RO_CLAIM(shops_inv, zc_ack_open_msgbox_extend_bodyitem_size);
        RO_CLAIM(shops_inv, zc_ack_extend_bodyitem_size);
        RO_CLAIM(shops_inv, zc_extend_bodyitem_size);
        RO_CLAIM(shops_inv, zc_inventory_tab);
        RO_CLAIM(shops_inv, zc_itemlistwin_open);
    }
    // handle_unclaimed: the first; ZC_INVENTORY_TAB moves bag items between tabs.
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        if (!online.shops_inv.handle(packet)) return false;
        if (const auto code = online.shops_inv.take_market_answer()) ModuleAccess::market_answer(online, *code);
        ModuleAccess::apply_tab_moves(online);
        return true;
    }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.shops_inv);
        notices_to_chat(online, online.shops_inv);
        traces(online, online.shops_inv);
    }
};

// Party / guild options, titles, pet acts and other social packets
// (social_data.hpp, social_windows.hpp).
class SocialModule final : public ClientModule {
public:
    std::string_view name() const override { return "social"; }
    // --- windows: GameWindows::social (social_windows.hpp) ---
    bool command(GameWindows& w, const std::string& line, std::string& reply) const override {
        return w.social.command(line, ModuleAccess::last_ctx(w), reply);
    }
    bool key(GameWindows& w, SDL_Keycode key, SDL_Keymod mod, const WindowContext& ctx) const override {
        return w.social.key(key, mod, ctx);
    }
    bool typing(const GameWindows& w) const override { return w.social.typing(); }
    bool text_input(GameWindows& w, const std::string& utf8) const override {
        if (!w.social.typing()) return false;
        w.social.text_input(utf8);
        return true;
    }
    bool contains(const GameWindows& w, float x, float y) const override { return w.social.contains(x, y); }
    bool mouse_down(GameWindows& w, float x, float y, int clicks, const WindowContext& ctx) const override {
        if (!w.social.mouse_down(x, y, clicks, ctx)) return false;
        ModuleAccess::after_social_click(w, ctx); // menu entries that open other windows
        return true;
    }
    void mouse_up(GameWindows& w) const override { w.social.mouse_up(); }
    void mouse_move(GameWindows& w, float x, float y, int sw, int sh) const override { w.social.mouse_move(x, y, sw, sh); }
    bool wheel(GameWindows& w, float x, float y, float) const override { return w.social.contains(x, y); }
    // Menus above the windows they came from.
    void draw(GameWindows& w, const WindowContext& ctx, std::uint32_t, const Put& put) const override {
        w.social.draw(ctx, put);
    }

    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(social, zc_req_groupinfo_change_v2);
        RO_CLAIM(social, zc_party_config);
        RO_CLAIM(social, zc_group_isalive);
        RO_CLAIM(social, zc_ack_guild_menuinterface);
        RO_CLAIM(social, zc_notify_position_to_guildm);
        RO_CLAIM(social, zc_ban_list3);
        RO_CLAIM(social, zc_guild_agit_info);
        RO_CLAIM(social, zc_ack_change_title);
        RO_CLAIM(social, zc_pet_act);
        RO_CLAIM(social, zc_ack_mail_return);
        RO_CLAIM(social, zc_ack_reqname_bygid); // after ranks, which takes its own requests
        RO_CLAIM(social, zc_notify_mapproperty2);
    }
    // handle(): title in ZC_ACK_REQNAMEALL2, pet feeding emotion.
    void observe(Online& online, const Bytes& packet) const override { online.social.observe(packet); }
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        return online.social.handle(packet);
    }
    void update(Online& online, double now) const override { online.social.tick(now); }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.social);
        notices_to_chat(online, online.social);
        for (const auto& [id, type] : online.social.take_emotes()) online.emotes[id] = {type, 0}; // ZC_PET_ACT
    }
};

// fx-family: marriage and adoption packets (family_data.hpp; the proposal box is ClientApp's).
class FamilyModule final : public ClientModule {
public:
    std::string_view name() const override { return "family"; }
    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(family, zc_req_couple);
        RO_CLAIM(family, zc_req_baby);
        RO_CLAIM(family, zc_start_couple);
        RO_CLAIM(family, zc_start_baby);
        RO_CLAIM(family, zc_couplename);
        RO_CLAIM(family, zc_congratulation);
        RO_CLAIM(family, zc_divorce);
        RO_CLAIM(family, zc_babymsg);
    }
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        return online.family.handle(packet);
    }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.family);
        notices_to_chat(online, online.family);
        for (const auto unit : online.family.take_weddings()) online.effect_events.push_back({family::wedding_effect, unit});
        traces(online, online.family);
    }
};

// final-polish: Pet.js petTalk, "NAME : text" in the chat and over the pet (pet_talk.hpp).
class PetTalkModule final : public ClientModule {
public:
    std::string_view name() const override { return "pet_talk"; }
    // handle(): pet talk triggers and lines.
    void observe(Online& online, const Bytes& packet) const override { online.pet_talk.observe(packet, now_ms()); }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.pet_talk);
        traces(online, online.pet_talk);
        for (auto& talk : online.pet_talk.take_talks()) {
            std::string name;
            if (const auto it = online.actors().find(talk.gid); it != online.actors().end()) {
                name = ro::protocol::display_name(it->second.info.name);
            }
            if (name.empty() && talk.gid == online.window_data.pet.gid) name = online.window_data.pet.name;
            if (name.empty()) continue; // getPetName: nothing until the name is known
            online.chat_lines.push_back({name + " : " + talk.text, ro::Rgba{255, 255, 255, 255}, chat_filter::public_chat});
            online.speech[talk.gid] = {talk.text, 0};
        }
    }
};

// Unit effects, item skills, quest icons, hat effects, ... (entity_fx.hpp; entity-fx).
class FxModule final : public ClientModule {
public:
    std::string_view name() const override { return "fx"; }
    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(entity_fx, zc_showscript);
        RO_CLAIM(entity_fx, zc_skill_entry2);
        RO_CLAIM(entity_fx, zc_skill_scale);
        RO_CLAIM(entity_fx, zc_highjump);
        RO_CLAIM(entity_fx, zc_npcsprite_change);
        RO_CLAIM(entity_fx, zc_fastmove);
        RO_CLAIM(entity_fx, zc_bladestop);
        RO_CLAIM(entity_fx, zc_quest_notify_effect);
        RO_CLAIM(entity_fx, zc_hat_effect);
        RO_CLAIM(entity_fx, zc_mvp);
        RO_CLAIM(entity_fx, zc_millenniumshield);
        RO_CLAIM(entity_fx, zc_devotionlist);
        RO_CLAIM(entity_fx, zc_autorun_skill);
        RO_CLAIM(entity_fx, zc_ack_reqnameall_npc);
    }
    // handle(): boss mark, overweight percentage, map change.
    void observe(Online& online, const Bytes& packet) const override { online.fx.observe(packet); }
    // handle_unclaimed: apply_fx() may call handle() again (rewritten packets).
    bool handle(Online& online, const Bytes& packet, World& world, Character& hero,
                const MapChange& map_change) const override {
        if (!online.fx.handle(packet)) return false;
        ModuleAccess::apply_fx(online, world, hero, map_change);
        return true;
    }
    // entity-fx: quest marks (ZC_QUEST_NOTIFY_EFFECT) and the boss cross
    // (ZC_BOSS_INFO) on the minimap, kept while the map lasts.
    void drain_outbox(Online& online) const override {
        std::erase_if(online.marks, [](const auto& mark) { return mark.first.second >= 0xfe; });
        for (const auto& [npc, quest] : online.fx.quest_marks()) {
            if (quest.colour) online.marks[{npc, 0xfe}] = {quest.x, quest.y, *quest.colour, 0};
        }
        if (const auto boss = online.fx.boss_mark()) {
            online.marks[{0, 0xff}] = {boss->first, boss->second, ro::Rgba{255, 0, 0, 255}, 0};
        }
    }
};

// entity-fx: ranking names by character ID (rank_names.hpp).
class RanksModule final : public ClientModule {
public:
    std::string_view name() const override { return "ranks"; }
    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(rank_names, zc_ack_reqname_bygid); // only the names it asked for
        RO_CLAIM(rank_names, zc_ack_ranking2);
    }
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        return online.ranks.handle(packet, now_ms());
    }
    void update(Online& online, double now) const override { online.ranks.tick(now); }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.ranks);
        notices_to_chat(online, online.ranks);
    }
};

// entity-fx: the GraphicsOption window (graphics_option.hpp); no packets.
// A change of its options counts as a settings change (saved with the
// preferences).
class GraphicsModule final : public ClientModule {
public:
    std::string_view name() const override { return "graphics"; }
    bool command(GameWindows& w, const std::string& line, std::string& reply) const override {
        const auto seen = w.graphics.options.version;
        if (!w.graphics.command(line, reply)) return false;
        if (w.graphics.options.version != seen) ++w.settings.version;
        return true;
    }
    bool contains(const GameWindows& w, float x, float y) const override { return w.graphics.contains(x, y); }
    bool mouse_down(GameWindows& w, float x, float y, int, const WindowContext& ctx) const override {
        const auto seen = w.graphics.options.version;
        if (!w.graphics.mouse_down(x, y, ctx.text)) return false;
        if (w.graphics.options.version != seen) ++w.settings.version;
        return true;
    }
    void mouse_up(GameWindows& w) const override { w.graphics.mouse_up(); }
    void mouse_move(GameWindows& w, float x, float y, int sw, int sh) const override { w.graphics.mouse_move(x, y, sw, sh); }
    // review full A6: the wheel over its window does nothing but is not
    // passed on to a window under it.
    bool wheel(GameWindows& w, float x, float y, float) const override { return w.graphics.contains(x, y); }
    void draw(GameWindows& w, const WindowContext& ctx, std::uint32_t, const Put& put) const override {
        w.graphics.draw(ctx.text, put);
    }
};

// memorial: Memorial Dungeon packets (memorial_data.hpp) and its window
// (memorial_window.hpp): reservation, standby position, time and idle
// limits, Destroy.
class MemorialModule final : public ClientModule {
public:
    std::string_view name() const override { return "memorial"; }
    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(memorial, zc_subscription_info);
        RO_CLAIM(memorial, zc_subscription_notify);
        RO_CLAIM(memorial, zc_info);
        RO_CLAIM(memorial, zc_notify);
    }
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        const bool taken = online.memorial.handle(packet);
        if (taken) localize_server_words(online);
        return taken;
    }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.memorial);
        notices_to_chat(online, online.memorial);
        traces(online, online.memorial);
    }
    // --- windows: GameWindows::memorial (memorial_window.hpp) ---
    bool command(GameWindows& w, const std::string& line, std::string& reply) const override {
        const auto* ctx = ModuleAccess::last_ctx(w);
        return w.memorial.command(line, ctx ? ctx->memorial : nullptr, reply);
    }
    bool key(GameWindows& w, SDL_Keycode key, SDL_Keymod, const WindowContext&) const override {
        return key == SDLK_ESCAPE && !w.typing() && w.memorial.escape();
    }
    bool contains(const GameWindows& w, float x, float y) const override { return w.memorial.contains(x, y); }
    bool mouse_down(GameWindows& w, float x, float y, int, const WindowContext& ctx) const override {
        return w.memorial.mouse_down(x, y, ctx.memorial);
    }
    void mouse_up(GameWindows& w) const override { w.memorial.mouse_up(); }
    void mouse_move(GameWindows& w, float x, float y, int sw, int sh) const override { w.memorial.mouse_move(x, y, sw, sh); }
    // The wheel over its window is not passed on to a window under it.
    bool wheel(GameWindows& w, float x, float y, float) const override { return w.memorial.contains(x, y); }
    void draw(GameWindows& w, const WindowContext& ctx, std::uint32_t, const Put& put) const override {
        // The deadlines are Unix times (rathena time(nullptr) + limit).
        w.memorial.draw(ctx.text, ctx.memorial, std::uint64_t(std::time(nullptr)), put);
    }
};

// The battleground queue (bg_queue_data.hpp, bg_queue_window.hpp).
class BgQueueModule final : public ClientModule {
public:
    std::string_view name() const override { return "bg_queue"; }
    void register_packets(ModuleClaims& claims) const override {
        RO_CLAIM(bg_queue, zc_ack_apply);
        RO_CLAIM(bg_queue, zc_notify_apply);
        RO_CLAIM(bg_queue, zc_ack_cancel);
        RO_CLAIM(bg_queue, zc_notify_lobby);
        RO_CLAIM(bg_queue, zc_ack_lobby);
        RO_CLAIM(bg_queue, zc_entry_init);
        RO_CLAIM(bg_queue, zc_notify_point);
    }
    bool handle(Online& online, const Bytes& packet, World&, Character&, const MapChange&) const override {
        online.bg_queue.set_map_moves(online.map_moves); // the score belongs to this map
        return online.bg_queue.handle(packet, now_ms());
    }
    void update(Online& online, double now) const override {
        online.bg_queue.set_map_moves(online.map_moves); // a map change drops the score (events.rs:1526)
        online.bg_queue.tick(now);
    }
    void drain_outbox(Online& online) const override {
        send_outbox(online, online.bg_queue);
        notices_to_chat(online, online.bg_queue);
        traces(online, online.bg_queue);
    }
    // --- windows: GameWindows::bg_queue (bg_queue_window.hpp) ---
    bool command(GameWindows& w, const std::string& line, std::string& reply) const override {
        const auto* ctx = ModuleAccess::last_ctx(w);
        return w.bg_queue.command(line, ctx ? ctx->bg_queue : nullptr, reply);
    }
    // Esc closes the window (the lobby question answers no) before the game menu opens.
    bool key(GameWindows& w, SDL_Keycode key, SDL_Keymod, const WindowContext& ctx) const override {
        return key == SDLK_ESCAPE && !w.typing() && w.bg_queue.escape(ctx.bg_queue);
    }
    bool contains(const GameWindows& w, float x, float y) const override { return w.bg_queue.contains(x, y); }
    bool mouse_down(GameWindows& w, float x, float y, int, const WindowContext& ctx) const override {
        return w.bg_queue.mouse_down(x, y, ctx.bg_queue);
    }
    void mouse_up(GameWindows& w) const override { w.bg_queue.mouse_up(); }
    void mouse_move(GameWindows& w, float x, float y, int sw, int sh) const override { w.bg_queue.mouse_move(x, y, sw, sh); }
    bool wheel(GameWindows& w, float x, float y, float) const override { return w.bg_queue.contains(x, y); }
    void draw(GameWindows& w, const WindowContext& ctx, std::uint32_t, const Put& put) const override {
        w.bg_queue.draw(ctx.text, ctx.bg_queue, now_ms(), put, ctx.read_file);
    }
};

#undef RO_CLAIM

const WindowDataModule window_data_module;
const MailRefineModule mail_refine_module;
const EquipMiscModule equip_misc_module;
const ShopEnchantModule shop_enchant_module;
const CompanionsModule companions_module;
const WorldInfoModule world_info_module;
const PluginsModule plugins_module;
const PartialsModule partials_module;
const ExtrasModule extras_module;
const ShopsInvModule shops_inv_module;
const SocialModule social_module;
const FamilyModule family_module;
const PetTalkModule pet_talk_module;
const FxModule fx_module;
const RanksModule ranks_module;
const GraphicsModule graphics_module;
const MemorialModule memorial_module;
const BgQueueModule bg_queue_module;

// The orders, as the old code called the modules (refactor.md §11.3).
struct PhaseNames {
    const char* phase;
    std::vector<const char*> modules;
};

const std::vector<PhaseNames>& phase_names() {
    static const std::vector<PhaseNames> names{
        // Online::handle() before the handler table.
        {"observe", {"shop_enchant", "partials", "social", "pet_talk", "fx"}},
        // Online::handle_unclaimed(): the first that takes the packet ends it.
        {"claim",
         {"shops_inv", "ranks", "fx", "extras", "partials", "social", "family", "world_info", "mail_refine",
          "equip_misc", "shop_enchant", "window_data", "companions", "memorial", "bg_queue"}},
        // Online::update() after the packets: update() then drain_outbox() per module.
        {"drain",
         {"window_data", "mail_refine", "shop_enchant", "companions", "equip_misc", "world_info", "partials", "extras",
          "shops_inv", "social", "family", "pet_talk", "ranks", "fx", "memorial", "bg_queue"}},
        // GameWindows::command(), before its own window commands.
        {"command",
         {"partials", "social", "mail_refine", "equip_misc", "shop_enchant", "world_info", "graphics", "memorial", "bg_queue",
          "plugins"}},
        // GameWindows::key(), before its own shortcuts.
        {"key", {"plugins", "partials", "shops_inv", "social", "mail_refine", "shop_enchant", "world_info", "bg_queue", "memorial", "equip_misc"}},
        // GameWindows::typing(), after the pet / homunculus name boxes (an or).
        {"typing", {"mail_refine", "shop_enchant", "world_info", "partials", "social", "plugins"}},
        // GameWindows::text_input(): the first one typing takes it, then the name boxes.
        {"text_input", {"partials", "social", "mail_refine", "shop_enchant", "world_info", "plugins"}},
        // GameWindows::contains() (an or), after the BasicInfo menu, before its own panels.
        // bugfix 2: contains, mouse_down and wheel are the reverse of draw
        // (top window first; --list-modules checks it).
        {"contains",
         {"plugins", "bg_queue", "memorial", "partials", "social", "shops_inv", "shop_enchant", "equip_misc", "mail_refine", "graphics",
          "world_info"}},
        // GameWindows::mouse_down(), before its own panels, the BasicInfo menu
        // and the cash shop buttons.
        {"mouse_down",
         {"plugins", "bg_queue", "memorial", "partials", "social", "shops_inv", "shop_enchant", "equip_misc", "mail_refine", "graphics",
          "world_info"}},
        {"mouse_up",
         {"partials", "shops_inv", "social", "mail_refine", "equip_misc", "shop_enchant", "world_info", "graphics",
          "memorial", "bg_queue", "plugins"}},
        {"mouse_move",
         {"partials", "shops_inv", "social", "mail_refine", "equip_misc", "shop_enchant", "world_info", "graphics",
          "memorial", "bg_queue", "plugins"}},
        // GameWindows::wheel(), before the quest and command windows.
        // review full A6: graphics too (it was missing, the wheel went through it).
        {"wheel",
         {"plugins", "bg_queue", "memorial", "partials", "social", "shops_inv", "shop_enchant", "equip_misc", "mail_refine", "graphics",
          "world_info"}},
        // GameWindows::bag_drop() (ui_polish_windows.cpp): top windows first.
        {"bag_drop", {"partials", "shop_enchant", "equip_misc", "mail_refine"}},
        // GameWindows::draw_under(), before ClientApp's own windows.
        {"draw_under", {"partials", "shop_enchant", "world_info", "plugins"}},
        // GameWindows::draw(), after its own panels; later ones on top.
        {"draw",
         {"world_info", "graphics", "mail_refine", "equip_misc", "shop_enchant", "shops_inv", "social", "partials",
          "memorial", "bg_queue", "plugins"}},
    };
    return names;
}

} // namespace

const std::vector<const ClientModule*>& client_modules() {
    static const std::vector<const ClientModule*> modules{
        &window_data_module, &mail_refine_module, &equip_misc_module, &shop_enchant_module, &companions_module,
        &world_info_module,  &partials_module,    &extras_module,     &shops_inv_module,    &social_module,
        &family_module,      &pet_talk_module,    &fx_module,         &ranks_module,        &graphics_module,
        &memorial_module,    &bg_queue_module,    &plugins_module,
    };
    return modules;
}

const ModuleOrder& module_order() {
    static const ModuleOrder order = [] {
        std::map<std::string_view, const ClientModule*> by_name;
        for (const auto* module : client_modules()) by_name.emplace(module->name(), module);
        ModuleOrder out;
        const std::map<std::string_view, std::vector<const ClientModule*>*> lists{
            {"observe", &out.observe},       {"claim", &out.claim},           {"drain", &out.drain},
            {"command", &out.command},       {"key", &out.key},               {"typing", &out.typing},
            {"text_input", &out.text_input}, {"contains", &out.contains},     {"mouse_down", &out.mouse_down},
            {"mouse_up", &out.mouse_up},     {"mouse_move", &out.mouse_move}, {"wheel", &out.wheel},
            {"bag_drop", &out.bag_drop},     {"draw_under", &out.draw_under}, {"draw", &out.draw},
        };
        for (const auto& [phase, names] : phase_names()) {
            auto* list = lists.at(phase);
            for (const char* name : names) {
                const auto found = by_name.find(name);
                // A typo here is a programming error: fail at startup.
                if (found == by_name.end()) throw std::logic_error(std::string("module_order: no module ") + name);
                list->push_back(found->second);
            }
        }
        return out;
    }();
    return order;
}

std::vector<std::pair<std::string, std::vector<std::string>>> module_order_names() {
    std::vector<std::pair<std::string, std::vector<std::string>>> out;
    for (const auto& [phase, names] : phase_names()) {
        out.emplace_back(phase, std::vector<std::string>(names.begin(), names.end()));
    }
    return out;
}

} // namespace client

#include "app/client_game_api.hpp"

#include "app/client_app.hpp"
#include "app/client_module.hpp"
#include "plugins/plugin_keys.hpp"

namespace client {

GameApi::GameApi(ClientApp& app, PluginSession& session)
    : app_(app), session_(session), hands_(app, session.game().reader()) {}

void GameApi::leave() {
    if (!in_game_) return;
    in_game_ = watching_input_ = false;
    if (app_.online) app_.online->sent_ids = nullptr;
    session_.game().leave();
    hands_.forget();
}

void GameApi::pump() {
    if (!app_.online) return;
    auto& online = *app_.online;
    const double now = double(SDL_GetTicks()); // the packet handlers stamp their events with it
    const auto& ticket = online.ticket();
    const auto& account = app_.login_account ? *app_.login_account : app_.options.account;
    if (!in_game_) hands_.forget();
    in_game_ = true;
    session_.game().game(online.connected() ? &hands_ : nullptr, online.map_moves,
                         account.host + ":" + std::to_string(account.port) + "/" + std::to_string(ticket.login.account_id) + "/" +
                             std::to_string(ticket.character.char_id));

    auto& windows = app_.game_windows;
    game_api::ReaderContext context;
    context.online = &online;
    context.world = &app_.world;
    context.hero = &app_.hero;
    context.gps = &windows.world_info.gps;
    context.navigator = &windows.world_info.navi;
    context.world_info = &windows.world_info.db;
    context.db = app_.db ? &*app_.db : nullptr;
    context.twro_text = &app_.twro_text;
    context.map_npcs = &app_.map_npcs;
    context.mob_elements = &app_.mob_element_table;
    context.quests = &windows.quest_db;
    context.dialog = &app_.npc_window;
    context.server_page = &hands_.server_page();
    context.shop = &app_.shop;
    context.npc_shop = app_.vend_role == 0;
    context.other_window = windows.typing() || app_.amount_prompt.visible || (app_.shop.place.visible && app_.vend_role != 0);
    const auto stop = windows.bindings.current(plugins::emergency_key);
    session_.host().set_stop_key(stop && stop->key ? stop->text() : std::string{});
    session_.read(context, now);
    if (online.connected()) hands_.clean_up();
    session_.pump(now);

    // The player's GPS would fight the plugin for the character. The route stays on the minimap.
    auto& gps = windows.world_info.gps;
    if (session_.controls() && gps.active() && !session_.game().runner().navigating()) {
        gps.stop(windows.world_info.navi, "GPS 已暫停：外掛正在控制角色");
    }
}

// Sends what the feature modules have queued, so that it is told apart from what comes later in the frame.
void GameApi::flush() {
    for (const auto* module : module_order().drain) module->drain_outbox(*app_.online);
}

player_input::Hands GameApi::look() const {
    player_input::Hands out;
    out.walk_held = app_.hold_walk.held();
    out.gps = app_.game_windows.world_info.gps.version;
    out.aiming = app_.aiming ? app_.aiming->skill : 0;
    out.amount_prompts = app_.amount_prompt.visible ? app_.amount_prompt.serial() : 0;
    out.amount = app_.amount_prompt.visible ? std::to_string(app_.amount_prompt.value()) : std::string{};
    if (app_.npc_window.place.visible) {
        out.dialog_npc = app_.npc_window.npc();
        out.dialog_choice = app_.npc_window.selected();
        out.dialog_input = app_.npc_window.input();
    }
    out.shop_mode = app_.shop.place.visible ? int(app_.shop.mode()) : 0;
    out.shop_total = app_.shop.place.visible ? app_.shop.total() : 0;
    out.dragging = app_.dragged_item || app_.dragged_skill || app_.dragged_cart_slot || app_.dragged_storage_slot;
    return out;
}

void GameApi::before_input() {
    watching_input_ = session_.active() && app_.online.has_value();
    if (!watching_input_) return;
    flush();
    before_ = look();
    sent_.clear();
    app_.online->sent_ids = &sent_;
}

void GameApi::after_input() {
    if (!watching_input_) return;
    watching_input_ = false;
    flush();
    app_.online->sent_ids = nullptr;
    const auto act = player_input::act_between(before_, look(), sent_);
    if (!act) return;
    if (*act == game_api::Input::dialog) hands_.leave_dialog();
    session_.player_acted(*act);
}

} // namespace client

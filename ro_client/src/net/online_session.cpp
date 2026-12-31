// Online packet handlers: 連線、進圖、換圖 (refactor stage B). The cases were moved
// unchanged out of the switch in Online::handle(); a `break` that left the
// switch is now `return`. Registered in register_session_handlers().
#include "net/online.hpp"

namespace client {

void Online::register_session_handlers(Dispatcher& table) {
    using namespace ro::protocol;
    constexpr const char* here = "online_session.cpp";
    RO_ONLINE_PACKET(table, zc_aid, on_zc_aid, here);
    RO_ONLINE_PACKET(table, zc_notify_time, on_zc_notify_time, here);
    RO_ONLINE_PACKET(table, zc_accept_enter, on_zc_accept_enter, here);
    RO_ONLINE_PACKET(table, zc_npcack_mapmove, on_zc_npcack_mapmove, here);
    RO_ONLINE_PACKET(table, zc_refuse_enter, on_zc_refuse_enter, here);
    RO_ONLINE_PACKET(table, sc_notify_ban, on_sc_notify_ban, here);
}

RO_ONLINE_HANDLER(Online::on_zc_aid) {
    // final-polish: MapEngine.js onReceiveAccountID (Session.AID = AID)
    using namespace ro::protocol;
    const auto aid = decode_account_id(packet);
    if (link_->trace) link_->trace("aid " + std::to_string(aid));
    if (aid) ticket_.login.account_id = aid;
}

RO_ONLINE_HANDLER(Online::on_zc_notify_time) {
    // final-polish: MapEngine.js onPong (Session.serverTick)
    using namespace ro::protocol;
    server_clock.pong(decode_server_time(packet), double(SDL_GetTicks()));
    round_trip_.observe(server_clock.ping()); // mouse-walk
    mouse_walk::trace().note(double(SDL_GetTicksNS()) / 1e6, "pong server " + std::to_string(decode_server_time(packet)) +
                                                             " ping " + std::to_string(int(server_clock.ping())));
    if (link_->trace) {
        link_->trace("server time " + std::to_string(decode_server_time(packet)) + " ping " +
                     std::to_string(int(server_clock.ping())));
    }
}

RO_ONLINE_HANDLER(Online::on_zc_accept_enter) {
    using namespace ro::protocol;
    const auto entered = decode_map_accepted(packet);
    hero.act.reset();
    hero.sitting = false;
    hero.stop({entered.x, entered.y});
    hero.direction = sprite_direction(entered.direction);
    if (feed) tap().stopped({entered.x, entered.y});
    status_ = "accepted at (" + std::to_string(entered.x) + ", " + std::to_string(entered.y) + ")";
}

RO_ONLINE_HANDLER(Online::on_zc_npcack_mapmove) {
    using namespace ro::protocol;
    const auto moved = decode_map_move(packet);
    const auto name = map_stem(moved.map);
    actors_.clear();
    items_.clear();
    refused.clear();
    requested_.clear();
    pickup_ = 0;
    pending_ground_.reset(); // clientfix A
    // clientfix E: roBrowserLegacy MapRenderer.js setMap calls
    // UIManager.removeComponents() on every map change, NpcBox, NpcMenu,
    // NpcStore and CutIn included, without sending anything (their onRemove
    // only clears them). rathena F_KafTele (npc/kafras/functions_kafras.txt:287)
    // warps and ends without close, so nothing else closes the dialog.
    dialogs.clear();
    effect_events.clear(); // clientfix B: effects of the old map's units (EffectManager.free)
    deal_npc.reset();
    buy_list.reset();
    sell_list.reset();
    window_data.drop_pick();
    equip_misc.drop_make();
    shops_inv.drop_store(); // a plugin would take it for a shop that can still be bought from
    mail_refine.refine_drop(); // rathena pc_setpos: sd->state.refineui_open = false
    const bool storage_was_open = storage_open_;
    if (storage_was_open) {
        // rathena unit_remove_map_pc: storage_flag = 0 without ZC_CLOSE_STORE. What is asked of it afterwards is dropped
        // without a word. (A trade is cancelled with a packet: trade_tradecancel.)
        storage_open_ = false;
        ++storage_version_;
        if (feed) tap().storage_closed();
    }
    if (!cutin.image.empty()) {
        cutin.image.clear();
        ++cutin_version;
    }
    ++map_moves;
    server_clock.map_changed();
    // Of units that are not here any more; the server sends a cart with its owner, a name is asked for again.
    carts.clear();
    death_sync_.clear();
    names_asked_.clear();
    std::erase_if(name_info, [&](const auto& entry) { return entry.first != self(); });
    popups.clear();
    skill_units.clear();
    unit_statuses.clear();
    spirits.clear();
    charms.clear();
    summon_hp.clear();
    shadow_scars.clear();
    // review full A5 / client#18: what belongs to the old map's units, as
    // MapRenderer.setMap frees them (roBrowserLegacy src/Renderer/MapRenderer.js:
    // UIManager.removeComponents -> MiniMap onRemove clears the marks,
    // EntityManager.free, Damage.free, EffectManager.free).
    marks.clear();
    boss_radar.clear(); // boss55: the new map's list follows its load
    store_search_mark.reset();
    vend_signs.clear();
    buystore_signs.clear();
    room_signs.clear();
    later.clear();
    casts.clear();
    speech.clear();
    emotes.clear();
    awaiting_move_ = false;
    chase_pending_ = false;
    chase_tries_ = 0;
    target_ = 0;
    dead_ = false; // hp_ is right already: rathena pc_respawn sends the HP (pc_setrestartvalue) before the move (pc_setpos)
    stand_pending_ = false;
    hero.act.reset();
    hero.sitting = false;
    if (feed) tap().map_changed(name, {moved.x, moved.y});
    // Not the first load: the server may still be reading the character then, and drops what comes before that.
    const bool in_game = initialized_;
    if (name != world.name) map_change(name);
    hero.stop({moved.x, moved.y});
    // The client has loaded the map: rathena now spawns the hero and
    // sends everything in sight (clif_parse_LoadEndAck).
    send(encode_actor_init());
    // rathena leaves the storage open behind a warp while the menu of Teleport is up (unit_remove_map_pc, menuskill_id);
    // clif_parse_CloseKafra does nothing when it is closed already.
    if (storage_was_open) send(encode_storage_close());
    social.map_loaded(); // social: CZ_BLOCKING_PLAY_CANCEL
    initialized_ = true;
    next_time_sync_ = ro::net::Clock::now();
    ready_at_ = ro::net::Clock::now() + std::chrono::seconds(1);
    load_property_ = in_game ? std::optional(world_info.pvp_version) : std::nullopt;
    status_ = "online";
}

RO_ONLINE_HANDLER(Online::on_zc_refuse_enter) {
    using namespace ro::protocol;
    throw ro::net::NetError("map: refused, error " + std::to_string(decode_result_byte(packet)));
}

RO_ONLINE_HANDLER(Online::on_sc_notify_ban) {
    using namespace ro::protocol;
    ban_code_ = decode_result_byte(packet);
    throw ro::net::NetError("map: " + ro::net::ban_text(ban_code_));
}

} // namespace client

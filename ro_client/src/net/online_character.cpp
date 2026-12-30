// Online packet handlers: 角色數值、熱鍵、回復 (refactor stage B). The cases were moved
// unchanged out of the switch in Online::handle(); a `break` that left the
// switch is now `return`. Registered in register_character_handlers().
#include "net/online.hpp"

namespace client {

void Online::register_character_handlers(Dispatcher& table) {
    using namespace ro::protocol;
    constexpr const char* here = "online_character.cpp";
    RO_ONLINE_PACKET(table, zc_par_change, on_zc_par_change, here);
    RO_ONLINE_PACKET(table, zc_longpar_change, on_zc_par_change, here);
    RO_ONLINE_PACKET(table, zc_longlongpar_change, on_zc_par_change, here);
    RO_ONLINE_PACKET(table, zc_status_change, on_zc_par_change, here);
    RO_ONLINE_PACKET(table, zc_status, on_zc_status, here);
    RO_ONLINE_PACKET(table, zc_couplestatus, on_zc_couplestatus, here);
    RO_ONLINE_PACKET(table, zc_status_change_ack, on_zc_status_change_ack, here);
    RO_ONLINE_PACKET(table, zc_shortcut_key_list, on_zc_shortcut_key_list, here);
    RO_ONLINE_PACKET(table, zc_recovery, on_zc_recovery, here);
}

// zc_par_change, zc_longpar_change, zc_longlongpar_change, zc_status_change
RO_ONLINE_HANDLER(Online::on_zc_par_change) {
    using namespace ro::protocol;
    const auto change = decode_parameter(packet);
    sheet_.set(change.id, change.value);
    if (link_->trace && packet_id(packet) == zc_longlongpar_change) {
        link_->trace("param " + std::to_string(change.id) + " = " + std::to_string(change.value));
    }
    if (change.id == sp_speed && change.value > 0) hero.speed = change.value;
    if (change.id == sp_hp) hp_ = change.value;
    if (change.id == sp_max_hp) max_hp_ = change.value;
    if (change.id == sp_weight) weight_ = change.value;
    if (change.id == sp_max_weight) max_weight_ = change.value;
}

RO_ONLINE_HANDLER(Online::on_zc_status) {
    using namespace ro::protocol;
    sheet_.apply(decode_status(packet));
}

RO_ONLINE_HANDLER(Online::on_zc_couplestatus) {
    using namespace ro::protocol;
    const auto stat = decode_couple_status(packet);
    sheet_.set(std::uint16_t(stat.id), stat.base);
    sheet_.set_bonus(std::uint16_t(stat.id), stat.bonus);
    // The end of a warp inside the map (online.hpp ready()): the stats follow the units in sight.
    if (load_property_ && world_info.pvp_version != *load_property_) {
        load_property_.reset();
        ready_at_ = ro::net::Clock::now();
    }
}

RO_ONLINE_HANDLER(Online::on_zc_status_change_ack) {
    using namespace ro::protocol;
    // A value over 255 follows as ZC_COUPLESTATUS (rathena pc_statusup).
    const auto ack = decode_status_up_result(packet);
    if (feed) tap().stat_answer(ack.id, ack.ok, ack.value);
    if (ack.ok && ack.value < 255) sheet_.set(ack.id, ack.value);
    if (!ack.ok) status_ = "cannot raise that stat";
    if (link_->trace) {
        link_->trace(std::string("stat ") + std::to_string(ack.id) + (ack.ok ? " -> " : " refused ") +
                     std::to_string(ack.value));
    }
}

RO_ONLINE_HANDLER(Online::on_zc_shortcut_key_list) {
    using namespace ro::protocol;
    auto list = decode_hotkey_list(packet);
    std::size_t used = 0;
    for (const auto& key : list.keys) used += key.id != 0;
    if (list.tab == 0) {
        hotkeys_ = std::move(list.keys);
        hotkey_row_ = list.row % 4;
    }
    if (link_->trace) {
        link_->trace("hotkeys tab " + std::to_string(list.tab) + " row " + std::to_string(list.row) + ", " +
                     std::to_string(used) + " used");
    }
}

RO_ONLINE_HANDLER(Online::on_zc_recovery) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto healed = decode_recovery(packet);
    if (healed.amount > 0 && (healed.id == sp_hp || healed.id == sp_sp)) {
        // rustnarok-client events.rs Recovered: a heal's number, green for HP and blue for SP.
        popups.push_back(number_over(self, damage_number::Kind::heal, healed.amount,
                                     healed.id == sp_hp ? ro::Rgba{0, 255, 0, 255} : ro::Rgba{0, 0, 255, 255}, hero));
        // rathena pc_heal type & 2 sends only ZC_RECOVERY (clif_heal), no
        // ZC_PAR_CHANGE: the amount is added here, as roBrowserLegacy
        // Main.js onRecovery does (life.hp += amount), capped at the maximum.
        if (healed.id == sp_hp) {
            hp_ = max_hp_ > 0 ? std::min<std::int64_t>(hp_ + healed.amount, max_hp_) : hp_ + healed.amount;
            sheet_.set(sp_hp, hp_);
        } else {
            const auto sp = sheet_.get(sp_sp) + healed.amount;
            const auto max_sp = sheet_.get(sp_max_sp);
            sheet_.set(sp_sp, max_sp > 0 ? std::min<std::int64_t>(sp, max_sp) : sp);
        }
    }
}

} // namespace client

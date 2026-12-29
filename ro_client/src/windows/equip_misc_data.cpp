#include "windows/equip_misc_data.hpp"
#include "locale/fallback_names.hpp"

#include "ui/chat_tabs.hpp"

#include <algorithm>
#include <cstring>

using namespace equip_misc;
using ro::protocol::Bytes;

namespace {

struct In {
    std::span<const std::uint8_t> p;
    [[nodiscard]] bool has(std::size_t at, std::size_t n) const { return at + n <= p.size(); }
    [[nodiscard]] std::uint8_t u8(std::size_t at) const { return has(at, 1) ? p[at] : 0; }
    [[nodiscard]] std::uint16_t u16(std::size_t at) const {
        return has(at, 2) ? std::uint16_t(p[at] | (p[at + 1] << 8)) : 0;
    }
    [[nodiscard]] std::uint32_t u32(std::size_t at) const {
        return has(at, 4) ? std::uint32_t(p[at] | (p[at + 1] << 8) | (p[at + 2] << 16) | (std::uint32_t(p[at + 3]) << 24))
                          : 0;
    }
    [[nodiscard]] std::string str(std::size_t at, std::size_t n) const {
        if (at >= p.size()) return {};
        n = std::min(n, p.size() - at);
        std::string out(reinterpret_cast<const char*>(p.data() + at), n);
        out.resize(std::strlen(out.c_str()));
        return ro::protocol::display_name(out);
    }
};

struct Out {
    Bytes b;
    explicit Out(std::size_t n, std::uint16_t id) : b(n, 0) { u16(0, id); }
    Out& u8(std::size_t at, std::uint8_t v) {
        b[at] = v;
        return *this;
    }
    Out& u16(std::size_t at, std::uint16_t v) {
        b[at] = std::uint8_t(v);
        b[at + 1] = std::uint8_t(v >> 8);
        return *this;
    }
    Out& u32(std::size_t at, std::uint32_t v) {
        for (int i = 0; i < 4; ++i) b[at + std::size_t(i)] = std::uint8_t(v >> (8 * i));
        return *this;
    }
};

constexpr ro::Rgba info{200, 220, 255, 255}, error{255, 120, 120, 255}, blue{140, 200, 255, 255};

} // namespace

void EquipMiscData::add_lengths(ro::protocol::PacketLengths& lengths) {
    // sizeof the rathena structs at PACKETVER 20260219; -1 = length at offset 2.
    constexpr std::pair<std::uint16_t, int> known[]{
        {cz_restart, 3},           {zc_restart_ack, 3},           {cz_req_disconnect, 4},
        {zc_ack_req_disconnect, 4}, {cz_equipwin_microscope, 6},  {zc_equipwin_microscope, -1},
        {cz_config, 10},           {zc_config, 10},               {zc_config_notify, 3},
        {cz_switchequip_add, 8},   {zc_switchequip_add_result, 10}, {cz_switchequip_remove, 4},
        {zc_switchequip_remove_result, 10}, {zc_send_swap_equipitem_info, -1}, {cz_req_fullswitch, 2},
        {zc_ack_fullswitch, 4},    {zc_makingarrow_list, -1},     {cz_req_makingarrow, 6},
        {zc_makableitemlist, -1},  {cz_reqmakingitem, 18},        {zc_ack_reqmakingitem, 8},
        {zc_makingitem_list, -1},  {cz_req_makingitem, 8},
    };
    for (const auto& [id, length] : known) lengths.set(id, length);
}

std::string EquipMiscData::name_of(std::uint32_t item) const {
    auto out = item_name ? item_name(item) : std::string{};
    return out.empty() ? fallback_names::item(item) : out;
}

bool EquipMiscData::handle(std::span<const std::uint8_t> packet, double now_ms) {
    (void)now_ms;
    if (packet.size() < 2) return false;
    const In in{packet};
    switch (in.u16(0)) {
    case zc_restart_ack:
        // MapEngine.js onRestartAnswer: 0 = wait (msg 502), else back to the
        // char server.
        if (in.u8(2)) to_char_select = true;
        else notice("現在無法回到角色選擇，請稍候再試", error);
        return true;
    case zc_ack_req_disconnect:
        // MapEngine.js onDisconnectAnswer: 0 = leave, 1 = refused (msg 502).
        if (in.u16(2) == 0) {
            quit_now = true;
        } else if (!char_select_asked) {
            // Refused (rathena prevent_logout: 10 s after a fight or a skill,
            // clif_parse_QuitGame). Leave anyway: closing the connection is
            // allowed, the server keeps the character in the world 10 s more
            // and then logs it out (clif.cpp clif_quitsave -> clif_delayquit).
            quit_now = true;
        } else {
            // rathena clif_parse_Restart answers a refused CZ_RESTART 1 with
            // this packet too (clif_disconnect_ack(sd, 1)), not ZC_RESTART_ACK 0;
            // roBrowser shows msg 502 for both (live-verify2).
            quit_asked_ms = -1;
            notice(char_select_asked ? "現在無法回到角色選擇，請等 10 秒後再試" : "現在無法離開遊戲，請等 10 秒後再試", error);
            char_select_asked = false;
        }
        return true;
    case zc_equipwin_microscope: {
        // PlayerViewEquip (Item.js onShowPlayerEquip).
        ViewedPlayer who;
        who.name = in.str(4, 24);
        who.look.job = in.u16(28);
        who.look.hair = in.u16(30);
        who.look.head_bottom = in.u16(32); // accessory
        who.look.head_mid = in.u16(34);    // accessory2
        who.look.head_top = in.u16(36);    // accessory3
        who.look.robe = in.u16(38);
        who.look.hair_palette = in.u16(40);
        who.look.body_palette = in.u16(42);
        who.body2 = in.u16(44);
        who.look.sex = in.u8(46);
        const std::size_t length = std::min<std::size_t>(in.u16(2), packet.size());
        for (std::size_t at = 47; at + 68 <= length; at += 68) {
            ViewedItem item;
            item.index = in.u16(at);
            item.item_id = in.u32(at + 2);
            item.type = in.u8(at + 6);
            item.location = in.u32(at + 7);
            item.wear = in.u32(at + 11);
            for (std::size_t c = 0; c < 4; ++c) item.cards[c] = in.u32(at + 15 + 4 * c);
            item.sprite = in.u16(at + 37);
            item.refine = in.u8(at + 65);
            item.grade = in.u8(at + 66);
            item.identified = (in.u8(at + 67) & 1) != 0;
            item.damaged = (in.u8(at + 67) & 2) != 0;
            who.items.push_back(item);
        }
        viewed = std::move(who);
        ++viewed_version;
        return true;
    }
    case zc_config:
        // MapEngine.js onConfig. Types 0, 1 and 5 are this module's; 2 (pet)
        // and 3 (homunculus auto-feed) go on to companions in the claim order
        // (bugfix 1, docs/9-archive/94-client-features/bugfix.md; rathena
        // clif_configuration). Texts: twRO data/msgstringtable.csv.
        switch (in.u32(2)) {
        case config_open_equipment: // Equipment.setEquipConfig + msg 1358 / 1359
            show_equip = in.u32(6) != 0;
            notice(*show_equip ? "開放裝備視窗" : "不開放裝備視窗", info);
            return true;
        case config_call:
            // Session.Entity.call_flag = Value; msg 2978 + (Value ? 0 : 1).
            // rathena stores this value as status.disable_call (clif.cpp
            // clif_parse_configuration), so its 1 means calls are refused;
            // the two disagree on the wording and this follows roBrowserLegacy
            // (docs/9-archive/94-client-features/config-types.md).
            call_flag = in.u32(6) != 0;
            notice(*call_flag ? "呼叫功能開啟中" : "呼叫功能關閉中", info);
            return true;
        case config_hide_costumes:
            // Equipment.setCostumeConfig(Value): the check box only, no message.
            hide_costumes = in.u32(6) != 0;
            return true;
        default: return false;
        }
    case zc_config_notify:
        // onConfigNotify show_eq_flag (sent once at login, rathena
        // clif_equipcheckbox): the value and msg 1358 + (flag ? 1 : 0).
        show_equip = in.u8(2) != 0;
        notice(*show_equip ? "開放裝備視窗" : "不開放裝備視窗", info);
        return true;
    case zc_send_swap_equipitem_info: {
        // Item.js onSwitchEquipList.
        switch_items.clear();
        const std::size_t length = std::min<std::size_t>(in.u16(2), packet.size());
        for (std::size_t at = 4; at + 6 <= length; at += 6) switch_items[in.u16(at)] = in.u32(at + 2);
        ++switch_version;
        return true;
    }
    case zc_switchequip_add_result: {
        // Item.js onSwitchEquipAdd: flag 0 = added (Inventory.addItemtoSwitch,
        // which also drops what held the same position, and msg 3143).
        const auto index = in.u16(2);
        const auto position = in.u32(4);
        if (in.u16(8) == 0) {
            std::erase_if(switch_items, [&](const auto& e) { return e.first != index && (e.second & position); });
            switch_items[index] = position;
            ++switch_version;
            notice("已加入裝備切換", blue, 5);
        } else {
            notice("無法加入裝備切換", error, 5);
        }
        return true;
    }
    case zc_switchequip_remove_result:
        // Item.js onSwitchEquipRemove: flag 0 = removed (msg 3144).
        if (in.u16(8) == 0) {
            switch_items.erase(in.u16(2));
            ++switch_version;
            notice("已從裝備切換移除", blue, 5);
        }
        return true;
    case zc_ack_fullswitch:
        // <failed>.W (clif_equipswitch_reply). rathena sends 0 both when the
        // switch is cast (src/map/skills/other/equipswitch.cpp) and when
        // nothing waits in it (clif.cpp clif_parse_equipswitch_request, "the
        // client should not even come here"); this window does not send an
        // empty switch, so 0 is read as done. roBrowserLegacy does not hook it.
        if (packet.size() >= 4 && in.u16(2) != 0) notice("沒有可以切換的裝備", error, 5);
        else notice("已切換裝備", info, 5);
        return true;
    case zc_makingarrow_list:
    case zc_makableitemlist:
    case zc_makingitem_list: {
        MakeList list;
        const auto id = in.u16(0);
        const std::size_t length = std::min<std::size_t>(in.u16(2), packet.size());
        std::size_t at = 4, step = 4;
        if (id == zc_makingarrow_list) list.kind = MakeList::Kind::arrow;
        if (id == zc_makableitemlist) list.kind = MakeList::Kind::produce, step = 16;
        if (id == zc_makingitem_list) list.kind = MakeList::Kind::cooking, list.make_type = in.u16(4), at = 6;
        for (; at + step <= length; at += step) list.items.push_back(in.u32(at));
        // Skill.js onMakingarrowList / Item.js onMakeitemList: an empty list opens nothing.
        if (list.items.empty()) return true;
        make = std::move(list);
        ++make_version;
        return true;
    }
    case zc_ack_reqmakingitem: {
        // clif_produceeffect: 0 success, 1 failure, 2 / 3 the same for
        // alchemists. roBrowserLegacy has no handler; this line is this
        // client's own.
        const auto result = in.u16(2);
        const auto item = in.u32(4);
        notice(name_of(item) + ((result == 0 || result == 2) ? " 製作成功" : " 製作失敗"),
               (result == 0 || result == 2) ? blue : error, 5);
        return true;
    }
    default: return false;
    }
}

void EquipMiscData::tick(double now_ms) {
    // MapEngine.js onExitRequest: no answer within a second leaves anyway.
    if (quit_asked_ms >= 0 && now_ms - quit_asked_ms > 1000) quit_now = true;
}

void EquipMiscData::restart(std::uint8_t type) {
    outbox_.push_back(Out(3, cz_restart).u8(2, type).b);
    char_select_asked = type == 1;
}

void EquipMiscData::quit(double now_ms) {
    outbox_.push_back(Out(4, cz_req_disconnect).u16(2, 0).b);
    quit_asked_ms = now_ms;
    char_select_asked = false;
}

void EquipMiscData::view_equip(std::uint32_t aid) { outbox_.push_back(Out(6, cz_equipwin_microscope).u32(2, aid).b); }

void EquipMiscData::set_show_equip(bool show) {
    outbox_.push_back(Out(10, cz_config).u32(2, config_open_equipment).u32(6, show ? 1 : 0).b);
}

void EquipMiscData::set_call(bool value) {
    outbox_.push_back(Out(10, cz_config).u32(2, config_call).u32(6, value ? 1 : 0).b);
}

void EquipMiscData::set_hide_costumes(bool hide) {
    outbox_.push_back(Out(10, cz_config).u32(2, config_hide_costumes).u32(6, hide ? 1 : 0).b);
}

void EquipMiscData::switch_add(std::uint16_t index, std::uint32_t position) {
    outbox_.push_back(Out(8, cz_switchequip_add).u16(2, index).u32(4, position).b);
}

void EquipMiscData::switch_remove(std::uint16_t index) {
    outbox_.push_back(Out(4, cz_switchequip_remove).u16(2, index).b);
}

void EquipMiscData::full_switch(double now_ms) {
    // SwitchEquip.RequestSwitch: the button is disabled for 10 s (skill
    // ALL_EQSWITCH has Cooldown 10000 in rathena db/re/skill_db.yml).
    if (now_ms < switch_ready_ms) return;
    switch_ready_ms = now_ms + 10000;
    outbox_.push_back(Out(2, cz_req_fullswitch).b);
}

const char* make_kind(MakeList::Kind kind) {
    switch (kind) {
    case MakeList::Kind::arrow: return "arrow";
    case MakeList::Kind::produce: return "produce";
    case MakeList::Kind::cooking: return "cooking";
    case MakeList::Kind::none: break;
    }
    return "";
}

void EquipMiscData::drop_make() {
    if (make.kind == MakeList::Kind::none) return;
    make = {};
    ++make_version;
}

void EquipMiscData::answer_make(std::uint32_t item, std::array<std::uint32_t, 3> materials) {
    switch (make.kind) {
    case MakeList::Kind::arrow: outbox_.push_back(Out(6, cz_req_makingarrow).u32(2, item).b); break;
    case MakeList::Kind::produce:
        // Item.js onIndexSelected: material_ID[0..2], 0 when not chosen
        // (rathena clif_parse_ProduceMix -> skill_produce_mix slot1..3).
        outbox_.push_back(
            Out(18, cz_reqmakingitem).u32(2, item).u32(6, materials[0]).u32(10, materials[1]).u32(14, materials[2]).b);
        break;
    case MakeList::Kind::cooking:
        outbox_.push_back(Out(8, cz_req_makingitem).u16(2, make.make_type).u32(4, item).b);
        break;
    default: break;
    }
    make = {};
    ++make_version;
}

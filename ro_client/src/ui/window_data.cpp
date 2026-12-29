#include "ui/window_data.hpp"
#include "locale/fallback_names.hpp"

#include <algorithm>
#include <cstring>

using namespace window_data;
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
    [[nodiscard]] std::uint64_t u64(std::size_t at) const {
        return std::uint64_t(u32(at)) | (std::uint64_t(u32(at + 4)) << 32);
    }
    // A NUL-padded string field, cut short by the end of the packet.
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
        b[at] = std::uint8_t(v), b[at + 1] = std::uint8_t(v >> 8);
        return *this;
    }
    Out& u32(std::size_t at, std::uint32_t v) {
        for (int i = 0; i < 4; ++i) b[at + i] = std::uint8_t(v >> (8 * i));
        return *this;
    }
    Out& str(std::size_t at, const std::string& s, std::size_t n) {
        std::memcpy(b.data() + at, s.data(), std::min(s.size(), n - 1));
        return *this;
    }
};

// msgstringtable lines carry one "%s" for a name.
std::string with_name(std::string text, const std::string& name) {
    if (const auto at = text.find("%s"); at != std::string::npos) text.replace(at, 2, name);
    return text;
}

} // namespace

void WindowData::add_lengths(ro::protocol::PacketLengths& lengths) {
    // Sizes of the structs rathena sends at PACKETVER 20260219 (comments in
    // handle()); -1 = length at offset 2.
    constexpr std::pair<std::uint16_t, int> known[]{
        {zc_all_quest_list3, -1}, {zc_add_quest_ex, 143},   {zc_hunting_quest_info, -1},
        {zc_update_mission_hunt_ex, -1}, {zc_del_quest, 6}, {zc_active_quest, 7},
        {cz_active_quest, 7},     {zc_petegg_list, -1},     {zc_property_pet, 37},
        {zc_feed_pet, 7},         {zc_changestate_pet, 11}, {cz_command_pet, 3},
        {cz_select_petegg, 4},    {cz_rename_pet, 26},      {zc_property_homun, 85},
        {zc_changestate_mer, 12}, {zc_feed_mer, 7},         {zc_ho_par_change, 12},
        {cz_command_mer, 5},      {cz_rename_mer, 26},      {zc_mer_init, 80},
        {zc_mer_par_change, 8},   {cz_mer_command, 3},      {zc_itemidentify_list, -1},
        {cz_req_itemidentify, 4}, {zc_ack_itemidentify, 5}, {cz_req_itemcomposition_list, 4},
        {zc_itemcomposition_list, -1}, {cz_req_itemcomposition, 6}, {zc_ack_itemcomposition, 7},
        {zc_notify_weaponitemlist, -1}, {cz_req_weaponrefine, 6}, {zc_ack_weaponrefine, 10},
        {zc_ack_itemrefining, 8}, {zc_repairitemlist, -1},  {cz_req_itemrepair2, 26},
        {zc_ack_itemrepair, 5},
    };
    for (const auto& [id, length] : known) lengths.set(id, length);
}

std::string WindowData::name_of(std::uint32_t item_id) const {
    if (item_name) {
        auto name = item_name(item_id);
        if (!name.empty()) return name;
    }
    return fallback_names::item(item_id);
}

const char* pick_kind(ItemPick::Kind kind) {
    switch (kind) {
    case ItemPick::Kind::egg: return "egg";
    case ItemPick::Kind::identify: return "identify";
    case ItemPick::Kind::card: return "card";
    case ItemPick::Kind::refine: return "refine";
    case ItemPick::Kind::repair: return "repair";
    case ItemPick::Kind::none: break;
    }
    return "";
}

bool apply_edit(Bag& bag, const InventoryEdit& edit) {
    const auto found = bag.find(edit.index);
    if (found == bag.end()) return false;
    auto& item = found->second;
    if (edit.identified) item.identified = *edit.identified;
    if (edit.refine) item.refine = *edit.refine;
    if (edit.card_from) {
        const auto card = bag.find(*edit.card_from);
        const auto slot = std::find(item.cards.begin(), item.cards.end(), 0u);
        if (card != bag.end() && slot != item.cards.end()) *slot = card->second.item_id;
    }
    if (edit.amount_delta < 0 && item.amount <= -edit.amount_delta) bag.erase(found);
    else item.amount = std::uint16_t(item.amount + edit.amount_delta);
    return true;
}

bool WindowData::handle(std::span<const std::uint8_t> packet) {
    const In in{packet};
    switch (in.u16(0)) {
    // --- quests (roBrowserLegacy Engine/MapEngine/Quest.js) ----------------
    case zc_all_quest_list3: {
        // 09f8 len.W count.L { id.L active.B start.L end.L objectives.W
        //   { hunt.L type.L mob.L minLv.W maxLv.W killed.W total.W name.24B }* }*
        quests.clear();
        const std::uint32_t count = in.u32(4);
        std::size_t at = 8;
        for (std::uint32_t i = 0; i < count && in.has(at, 15); ++i) {
            QuestEntry quest;
            quest.id = in.u32(at);
            quest.active = in.u8(at + 4) != 0;
            quest.start = in.u32(at + 5);
            quest.end = in.u32(at + 9);
            const std::uint16_t objectives = in.u16(at + 13);
            at += 15;
            for (std::uint16_t j = 0; j < objectives && in.has(at, 20); ++j) {
                QuestObjective o;
                o.hunt_id = in.u32(at), o.mob_type = in.u32(at + 4), o.mob_id = in.u32(at + 8);
                o.min_level = in.u16(at + 12), o.max_level = in.u16(at + 14);
                o.count = in.u16(at + 16), o.total = in.u16(at + 18);
                o.sent = o.mob_name = in.str(at + 20, 24);
                quest.objectives.push_back(std::move(o));
                at += 44;
            }
            quests[quest.id] = std::move(quest);
        }
        ++quest_version;
        return true;
    }
    case zc_add_quest_ex: {
        // 09f9 id.L active.B start.L (rathena writes it from byte 7 as one
        // byte; read as the client does) end.L@11 objectives.W@15
        //   { hunt.L type.L mob.L minLv.W maxLv.W killed.W name.24B }* from 17
        // The packet is 143 bytes, so a third objective's name is cut short.
        QuestEntry quest;
        quest.id = in.u32(2);
        quest.active = in.u8(6) != 0;
        quest.start = in.u32(7);
        quest.end = in.u32(11);
        const std::uint16_t objectives = std::min<std::uint16_t>(in.u16(15), 3);
        std::size_t at = 17;
        for (std::uint16_t j = 0; j < objectives && in.has(at, 18); ++j) {
            QuestObjective o;
            o.hunt_id = in.u32(at), o.mob_type = in.u32(at + 4), o.mob_id = in.u32(at + 8);
            o.min_level = in.u16(at + 12), o.max_level = in.u16(at + 14), o.count = in.u16(at + 16);
            o.sent = o.mob_name = in.str(at + 18, 24);
            quest.objectives.push_back(std::move(o));
            at += 42;
        }
        // Keep the totals ZC_HUNTING_QUEST_INFO may already have set.
        if (const auto old = quests.find(quest.id); old != quests.end()) {
            for (auto& o : quest.objectives) {
                for (const auto& before : old->second.objectives) {
                    if (before.hunt_id == o.hunt_id) o.total = before.total;
                }
            }
        }
        quests[quest.id] = std::move(quest);
        ++quest_version;
        return true;
    }
    case zc_hunting_quest_info: {
        // 08fe len.W { hunt.L mob.L total.W current.W }* ; hunt = quest * 1000 + n
        for (std::size_t at = 4; in.has(at, 12); at += 12) {
            const std::uint32_t hunt = in.u32(at);
            const auto quest = quests.find(hunt / 1000);
            if (quest == quests.end()) continue;
            for (auto& o : quest->second.objectives) {
                if (o.hunt_id == hunt) o.total = in.u16(at + 8), o.count = in.u16(at + 10);
            }
        }
        ++quest_version;
        return true;
    }
    case zc_update_mission_hunt_ex: {
        // 09fa len.W count.W { quest.L hunt.L total.W current.W }*
        const std::uint16_t count = in.u16(4);
        std::size_t at = 6;
        for (std::uint16_t i = 0; i < count && in.has(at, 12); ++i, at += 12) {
            const auto quest = quests.find(in.u32(at));
            if (quest == quests.end()) continue;
            for (auto& o : quest->second.objectives) {
                if (o.hunt_id == in.u32(at + 4)) o.total = in.u16(at + 8), o.count = in.u16(at + 10);
            }
        }
        ++quest_version;
        return true;
    }
    case zc_del_quest:
        quests.erase(in.u32(2));
        ++quest_version;
        return true;
    case zc_active_quest:
        if (const auto quest = quests.find(in.u32(2)); quest != quests.end()) quest->second.active = in.u8(6) != 0;
        ++quest_version;
        return true;

    // --- pets (roBrowserLegacy Engine/MapEngine/Pet.js) --------------------
    case zc_petegg_list: {
        // 01a6 len.W { index.W }* (client indexes)
        eggs.clear();
        pick_list = {};
        pick_list.kind = ItemPick::Kind::egg;
        for (std::size_t at = 4; in.has(at, 2); at += 2) {
            eggs.push_back(in.u16(at));
            pick_list.rows.push_back({in.u16(at)});
        }
        // Pet.js onPetList: nothing to show without eggs.
        if (pick_list.rows.empty()) pick_list.kind = ItemPick::Kind::none;
        ++pick_version;
        ++pet_version;
        return true;
    }
    case zc_property_pet:
        // 01a2 name.24B modified.B level.W fullness.W intimacy.W ITID.W job.W
        pet.known = true;
        pet.name = in.str(2, 24);
        pet.renamed = in.u8(26) != 0;
        pet.level = in.u16(27), pet.hunger = in.u16(29), pet.intimacy = in.u16(31);
        pet.accessory = in.u16(33), pet.job = in.u16(35);
        ++pet_version;
        return true;
    case zc_feed_pet:
        // 01a3 result.B itemId.L ; Pet.js onFeedResult: msg 591 on failure.
        if (!in.u8(2)) notice(with_name(msg(591, "沒有 %s"), name_of(in.u32(3))), {255, 120, 120, 255});
        return true;
    case zc_changestate_pet: {
        // 01a4 type.B GID.L data.L ; type 0 init, 1 intimacy, 2 hunger,
        // 3 accessory, 4 performance, 5 hairstyle, 6 egg update.
        const std::uint8_t type = in.u8(2);
        const std::uint32_t gid = in.u32(3), data = in.u32(7);
        if (type == 4 && data) pet_performances.push_back({gid, data});
        if (type == 3) { // anybody's pet: its look (Pet.js case 3)
            if (data) pet_accessories[gid] = data;
            else pet_accessories.erase(gid);
            pet_looks_changed.push_back(gid);
        }
        if (type == 0) {
            pet.gid = gid;
        } else if (gid == pet.gid && pet.gid) {
            if (type == 1) pet.intimacy = std::uint16_t(data);
            if (type == 2) pet.hunger = std::uint16_t(data);
            if (type == 3) pet.accessory = std::uint16_t(data);
        }
        if (type == 6) {
            // Close the egg selection (rathena: PACKETVER >= 20180704).
            if (pick_list.kind == ItemPick::Kind::egg) {
                pick_list = {};
                ++pick_version;
            }
        }
        ++pet_version;
        return true;
    }

    // --- homunculus (roBrowserLegacy Engine/MapEngine/Homun.js) ------------
    case zc_property_homun:
        // 0ba4 name.24B flags.B level.W hunger.W intimacy.W atk.W matk.W hit.W
        // crit.W def.W mdef.W flee.W aspd.W hp.L maxHp.L sp.L maxSp.L
        // exp.Q expNext.Q skillPoints.W range.W (PACKET_ZC_PROPERTY_HOMUN4)
        homun.known = true;
        homun.name = in.str(2, 24);
        homun.flags = in.u8(26);
        homun.level = in.u16(27), homun.hunger = in.u16(29), homun.intimacy = in.u16(31);
        homun.atk = in.u16(33), homun.matk = in.u16(35), homun.hit = in.u16(37), homun.crit = in.u16(39);
        homun.def = in.u16(41), homun.mdef = in.u16(43), homun.flee = in.u16(45), homun.aspd = in.u16(47);
        homun.hp = in.u32(49), homun.max_hp = in.u32(53), homun.sp = in.u32(57), homun.max_sp = in.u32(61);
        homun.exp = in.u64(65), homun.exp_next = in.u64(73);
        homun.skill_points = in.u16(81), homun.range = in.u16(83);
        ++homun_version;
        return true;
    case zc_changestate_mer: {
        // 0230 type.B state.B GID.L data.L ; state 0 init, 1 intimacy, 2 hunger
        const std::uint8_t state = in.u8(3);
        const std::uint32_t gid = in.u32(4), data = in.u32(8);
        if (state == 0) homun.gid = gid;
        if (state == 1) homun.intimacy = std::uint16_t(data);
        if (state == 2) homun.hunger = std::uint16_t(data);
        ++homun_version;
        return true;
    }
    case zc_feed_mer:
        if (!in.u8(2)) notice(with_name(msg(591, "沒有 %s"), name_of(in.u32(3))), {255, 120, 120, 255});
        return true;
    case zc_ho_par_change: {
        // 0ba5 type.W value.Q ; Homun.js onHomunParameterChange
        const std::uint16_t type = in.u16(2);
        const std::uint64_t value = in.u64(4);
        switch (type) {
        case 1: homun.exp = value; break;  // SP_BASEEXP
        case 5: homun.hp = std::uint32_t(value); break;
        case 6: homun.max_hp = std::uint32_t(value); break;
        case 7: homun.sp = std::uint32_t(value); break;
        case 8: homun.max_sp = std::uint32_t(value); break;
        case 11: homun.level = std::uint16_t(value); break; // SP_BASELEVEL
        case 22: homun.exp_next = value; break;              // SP_NEXTBASEEXP
        default: break;
        }
        ++homun_version;
        return true;
    }

    // --- mercenary (roBrowserLegacy Engine/MapEngine/Mercenary.js) ---------
    case zc_mer_init:
        // 029b id.L atk.W matk.W hit.W crit.W def.W mdef.W flee.W aspd.W
        // name.24B level.W hp.L maxhp.L sp.L maxsp.L expire.L faith.W
        // calls.L kills.L range.W (rathena clif_mercenary_info)
        merc.known = true;
        merc.gid = in.u32(2);
        merc.atk = in.u16(6), merc.matk = in.u16(8), merc.hit = in.u16(10), merc.crit = in.u16(12);
        merc.def = in.u16(14), merc.mdef = in.u16(16), merc.flee = in.u16(18), merc.aspd = in.u16(20);
        merc.name = in.str(22, 24);
        merc.level = in.u16(46);
        merc.hp = in.u32(48), merc.max_hp = in.u32(52), merc.sp = in.u32(56), merc.max_sp = in.u32(60);
        merc.expire = in.u32(64), merc.faith = in.u16(68), merc.calls = in.u32(70), merc.kills = in.u32(74);
        merc.range = in.u16(78);
        ++merc_version;
        return true;
    case zc_mer_par_change: {
        // 02a2 type.W value.L (clif_mercenary_updatestatus; rathena map.hpp _sp)
        const std::uint16_t type = in.u16(2);
        const std::uint32_t value = in.u32(4);
        switch (type) {
        case 41: merc.atk = std::uint16_t(value); break;  // SP_ATK1
        case 43: merc.matk = std::uint16_t(value); break; // SP_MATK1
        case 49: merc.hit = std::uint16_t(value); break;  // SP_HIT
        case 52: merc.crit = std::uint16_t(value); break; // SP_CRITICAL
        case 45: merc.def = std::uint16_t(value); break;  // SP_DEF1
        case 47: merc.mdef = std::uint16_t(value); break; // SP_MDEF1
        case 165: merc.flee = std::uint16_t(value); break; // SP_MERCFLEE
        case 53: merc.aspd = std::uint16_t(value); break;  // SP_ASPD
        case 5: merc.hp = value; break;
        case 6: merc.max_hp = value; break;
        case 7: merc.sp = value; break;
        case 8: merc.max_sp = value; break;
        case 189: merc.kills = value; break; // SP_MERCKILLS
        case 190: merc.faith = std::uint16_t(value); break; // SP_MERCFAITH
        default: break;
        }
        ++merc_version;
        return true;
    }

    // --- item selection dialogs -------------------------------------------
    // roBrowserLegacy Engine/MapEngine/Skill.js onIdentifyList /
    // onRefineList / onRepairList, Item.js onItemCompositionList.
    case zc_itemidentify_list:
    case zc_itemcomposition_list: {
        // 0177 / 017b len.W { index.W }* (client indexes)
        pick_list = {};
        pick_list.kind = in.u16(0) == zc_itemidentify_list ? ItemPick::Kind::identify : ItemPick::Kind::card;
        pick_list.card_index = pending_card_;
        for (std::size_t at = 4; in.has(at, 2); at += 2) pick_list.rows.push_back({in.u16(at)});
        if (pick_list.rows.empty()) pick_list.kind = ItemPick::Kind::none;
        ++pick_version;
        return true;
    }
    case zc_notify_weaponitemlist: {
        // 0221 len.W { index.W itemId.L refine.B cards.4L }* (23 bytes each)
        pick_list = {};
        pick_list.kind = ItemPick::Kind::refine;
        for (std::size_t at = 4; in.has(at, 23); at += 23) {
            ItemPick::Row row{in.u16(at), in.u32(at + 2), in.u8(at + 6)};
            for (int c = 0; c < 4; ++c) row.cards[c] = in.u32(at + 7 + 4 * c);
            pick_list.rows.push_back(row);
        }
        if (pick_list.rows.empty()) pick_list.kind = ItemPick::Kind::none;
        ++pick_version;
        return true;
    }
    case zc_repairitemlist: {
        // 0b65 len.W { index.W itemId.L cards.4L refine.B grade.B }* (24 bytes,
        // REPAIRITEM_INFO2; rathena sends the raw server index here)
        pick_list = {};
        pick_list.kind = ItemPick::Kind::repair;
        for (std::size_t at = 4; in.has(at, 24); at += 24) {
            ItemPick::Row row{in.u16(at), in.u32(at + 2)};
            for (int c = 0; c < 4; ++c) row.cards[c] = in.u32(at + 6 + 4 * c);
            row.refine = in.u8(at + 22), row.grade = in.u8(at + 23);
            pick_list.rows.push_back(row);
        }
        if (pick_list.rows.empty()) pick_list.kind = ItemPick::Kind::none;
        ++pick_version;
        return true;
    }
    case zc_ack_itemidentify:
        // 0179 index.W result.B ; Skill.js onIdentifyResult: msg 491 / 492.
        if (in.u8(4) == 0) {
            edits_.push_back({in.u16(2), 0, true});
            notice(msg(491, "鑑定成功"), {140, 200, 255, 255});
        } else {
            notice(msg(492, "鑑定失敗"), {255, 120, 120, 255});
        }
        return true;
    case zc_ack_itemcomposition:
        // 017d equip.W card.W result.B ; Item.js onItemCompositionResult:
        // success puts the card into the item's first empty slot (as
        // pc_insert_card, rathena pc.cpp) and takes one out of the bag.
        if (in.u8(6) == 0) {
            InventoryEdit filled{in.u16(2)};
            filled.card_from = in.u16(4);
            edits_.push_back(filled); // before the card is taken out
            edits_.push_back({in.u16(4), -1});
            notice("卡片插入成功", {140, 200, 255, 255});
        } else {
            notice("卡片插入失敗", {255, 120, 120, 255});
        }
        return true;
    case zc_ack_itemrefining: {
        // 0188 result.W index.W value.W ; Item.js onRefineResult: 0 success
        // (msg 498), 1 failure (499), 2 downgrade (1537).
        const std::uint16_t result = in.u16(2);
        edits_.push_back({in.u16(4), 0, std::nullopt, std::uint8_t(in.u16(6))});
        if (result == 0) notice(msg(498, "精煉成功！"), {140, 200, 255, 255});
        else if (result == 1) notice(msg(499, "精煉失敗！"), {255, 120, 120, 255});
        else if (result == 2) notice(msg(1537, "精煉值下降了"), {255, 120, 120, 255});
        return true;
    }
    case zc_ack_weaponrefine: {
        // 0223 result.L itemId.L (rathena clif_upgrademessage): 0 / 1
        // upgraded (msg 911 / 912), 2 skill level too low (913), 3 material
        // missing (914).
        const std::uint32_t result = in.u32(2);
        static constexpr const char* fallback[]{"武器精煉：%s", "武器精煉：%s", "技能等級不足，無法精煉 %s", "缺少 %s，無法精煉"};
        if (result < 4) {
            notice(with_name(msg(911 + result, fallback[result]), name_of(in.u32(6))),
                   result < 2 ? ro::Rgba{0, 255, 255, 255} : ro::Rgba{255, 200, 200, 255});
        }
        return true;
    }
    case zc_ack_itemrepair:
        // 01fe index.W result.B ; roBrowserLegacy has no handler (推論: show a line).
        notice(in.u8(4) == 0 ? "修理完成" : "修理失敗", in.u8(4) == 0 ? ro::Rgba{140, 200, 255, 255}
                                                                       : ro::Rgba{255, 120, 120, 255});
        return true;
    default: return false;
    }
}

void WindowData::quest_set_active(std::uint32_t id, bool active) {
    // CZ_ACTIVE_QUEST 02b6 id.L active.B (QuestCommon.js onClickQuestCheckbox)
    outbox_.push_back(Out(7, cz_active_quest).u32(2, id).u8(6, active ? 1 : 0).b);
}

void WindowData::pet_command(std::uint8_t sub) {
    outbox_.push_back(Out(3, cz_command_pet).u8(2, sub).b);
}

void WindowData::pet_rename(const std::string& name) {
    outbox_.push_back(Out(26, cz_rename_pet).str(2, name, 24).b);
}

void WindowData::homun_command(std::uint8_t command) {
    // CZ_COMMAND_MER 022d type.W command.B (Homun.js: type 0x22f for feed and
    // delete, 0 for the rest; rathena ignores type)
    outbox_.push_back(Out(5, cz_command_mer).u16(2, command ? 0x22f : 0).u8(4, command).b);
}

void WindowData::homun_rename(const std::string& name) {
    outbox_.push_back(Out(26, cz_rename_mer).str(2, name, 24).b);
}

void WindowData::merc_command(std::uint8_t command) {
    outbox_.push_back(Out(3, cz_mer_command).u8(2, command).b);
}

void WindowData::request_card_list(std::uint16_t card_index) {
    // Item.js onUseCard: CZ_REQ_ITEMCOMPOSITION_LIST instead of using the card.
    pending_card_ = card_index;
    outbox_.push_back(Out(4, cz_req_itemcomposition_list).u16(2, card_index).b);
}

void WindowData::insert_card(std::uint16_t card_index, std::uint16_t gear_index) {
    outbox_.push_back(Out(6, cz_req_itemcomposition).u16(2, card_index).u16(4, gear_index).b);
}

void WindowData::pick(std::optional<std::size_t> row) {
    const auto kind = pick_list.kind;
    const ItemPick::Row* chosen = row && *row < pick_list.rows.size() ? &pick_list.rows[*row] : nullptr;
    switch (kind) {
    case ItemPick::Kind::egg:
        if (chosen) outbox_.push_back(Out(4, cz_select_petegg).u16(2, chosen->index).b);
        break;
    case ItemPick::Kind::identify:
        // Cancel sends index -1 (Skill.js: index >= -1), which rathena takes
        // as "cancel pressed" and so releases the work-in-progress lock.
        outbox_.push_back(Out(4, cz_req_itemidentify).u16(2, chosen ? chosen->index : 0xffff).b);
        break;
    case ItemPick::Kind::card:
        if (chosen) {
            outbox_.push_back(Out(6, cz_req_itemcomposition).u16(2, pick_list.card_index).u16(4, chosen->index).b);
        }
        break;
    case ItemPick::Kind::refine:
        // Cancel sends index -1 too (Skill.js onRefineList: index >= -1):
        // rathena clears menuskill_id only on an answer
        // (clif_parse_WeaponRefine), and drops every skill until then.
        outbox_.push_back(Out(6, cz_req_weaponrefine).u32(2, chosen ? chosen->index : 0xffffffffu).b);
        break;
    case ItemPick::Kind::repair:
        if (!chosen) {
            // Cancel: index 0xFFFF (skill_repairweapon "'Cancel' clicked"),
            // which clif_parse_RepairItem answers by clearing the menu.
            Out out(26, cz_req_itemrepair2);
            out.u16(2, 0xffff);
            outbox_.push_back(out.b);
        } else {
            // CZ_REQ_ITEMREPAIR2 0b66: REPAIRITEM_INFO2 sent back as listed.
            Out out(26, cz_req_itemrepair2);
            out.u16(2, chosen->index).u32(4, chosen->item_id);
            for (int c = 0; c < 4; ++c) out.u32(8 + 4 * c, chosen->cards[c]);
            out.u8(24, chosen->refine).u8(25, chosen->grade);
            outbox_.push_back(out.b);
        }
        break;
    case ItemPick::Kind::none: break;
    }
    pick_list = {};
    ++pick_version;
}

void WindowData::drop_pick() {
    if (pick_list.kind == ItemPick::Kind::none) return;
    pick_list = {};
    ++pick_version;
}

void WindowData::emote(std::uint8_t type) { outbox_.push_back(ro::protocol::encode_emotion(type)); }

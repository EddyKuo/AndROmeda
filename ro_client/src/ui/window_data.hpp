#pragma once

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <span>
#include <string>
#include <utility>
#include <vector>

// What the server tells the client for the quest log, the pet, the
// homunculus, the mercenary and the item selection dialogs (pet eggs,
// identify, cards, weapon refine, repair), and the requests
// those windows send back. Packets at PACKETVER 20260219 (Main); offsets
// from rathena/src/map/clif.cpp and packets_struct.hpp (cited per packet in
// window_data.cpp). The windows themselves are in game_windows.hpp.
namespace window_data {

// --- packet IDs ---------------------------------------------------------
// Quests (rathena clif_quest_send_list / _add / _delete /
// _update_objective / _update_status, PACKETVER >= 20150513).
inline constexpr std::uint16_t zc_all_quest_list3 = 0x09f8, zc_add_quest_ex = 0x09f9,
                               zc_hunting_quest_info = 0x08fe, zc_update_mission_hunt_ex = 0x09fa,
                               zc_del_quest = 0x02b4, zc_active_quest = 0x02b7, cz_active_quest = 0x02b6;
// Pets (clif_sendegg, clif_send_petstatus, clif_pet_food, clif_send_petdata,
// clif_parse_PetMenu / SelectEgg / ChangePetName).
inline constexpr std::uint16_t zc_petegg_list = 0x01a6, zc_property_pet = 0x01a2, zc_feed_pet = 0x01a3,
                               zc_changestate_pet = 0x01a4, cz_command_pet = 0x01a1, cz_select_petegg = 0x01a7,
                               cz_rename_pet = 0x01a5;
// Homunculus (clif_hominfo PACKET_ZC_PROPERTY_HOMUN4, clif_send_homdata,
// clif_hom_food, clif_homunculus_updatestatus ZC_HO_PAR_CHANGE2,
// clif_parse_HomMenu / ChangeHomunculusName).
inline constexpr std::uint16_t zc_property_homun = 0x0ba4, zc_changestate_mer = 0x0230, zc_feed_mer = 0x022f,
                               zc_ho_par_change = 0x0ba5, cz_command_mer = 0x022d, cz_rename_mer = 0x0231;
// Mercenary (clif_mercenary_info, clif_mercenary_updatestatus,
// clif_parse_mercenary_action).
inline constexpr std::uint16_t zc_mer_init = 0x029b, zc_mer_par_change = 0x02a2, cz_mer_command = 0x029f;
// Item selection dialogs.
inline constexpr std::uint16_t zc_itemidentify_list = 0x0177, cz_req_itemidentify = 0x0178,
                               zc_ack_itemidentify = 0x0179, cz_req_itemcomposition_list = 0x017a,
                               zc_itemcomposition_list = 0x017b, cz_req_itemcomposition = 0x017c,
                               zc_ack_itemcomposition = 0x017d, zc_notify_weaponitemlist = 0x0221,
                               cz_req_weaponrefine = 0x0222, zc_ack_weaponrefine = 0x0223,
                               zc_ack_itemrefining = 0x0188, zc_repairitemlist = 0x0b65,
                               cz_req_itemrepair2 = 0x0b66, zc_ack_itemrepair = 0x01fe;
} // namespace window_data

struct QuestObjective {
    std::uint32_t hunt_id = 0, mob_type = 0, mob_id = 0;
    std::uint16_t min_level = 0, max_level = 0, count = 0, total = 0;
    std::string mob_name; // as it is shown
    std::string sent;     // as the server wrote it: what mob_name is made from, each time anew
};
struct QuestEntry {
    std::uint32_t id = 0;
    bool active = true;
    std::uint32_t start = 0, end = 0; // unix seconds as rathena sends them (end 0: no limit)
    std::vector<QuestObjective> objectives;
};

struct PetState {
    bool known = false;        // ZC_PROPERTY_PET arrived
    std::uint32_t gid = 0;     // the pet unit (ZC_CHANGESTATE_PET type 0)
    std::string name;
    bool renamed = false;      // bModified: the name can no longer be changed
    std::uint16_t level = 0, hunger = 0, intimacy = 0, accessory = 0, job = 0;
};

struct HomunState {
    bool known = false;
    std::uint32_t gid = 0;
    std::string name;
    std::uint8_t flags = 0; // bit 0 renamed, bit 1 resting (vaporized), bit 2 alive
    std::uint16_t level = 0, hunger = 0, intimacy = 0, atk = 0, matk = 0, hit = 0, crit = 0, def = 0, mdef = 0,
                  flee = 0, aspd = 0, skill_points = 0, range = 0;
    std::uint32_t hp = 0, max_hp = 0, sp = 0, max_sp = 0;
    std::uint64_t exp = 0, exp_next = 0;
};

struct MercState {
    bool known = false;
    std::uint32_t gid = 0;
    std::uint16_t atk = 0, matk = 0, hit = 0, crit = 0, def = 0, mdef = 0, flee = 0, aspd = 0, level = 0, faith = 0,
                  range = 0;
    std::string name;
    std::uint32_t hp = 0, max_hp = 0, sp = 0, max_sp = 0, expire = 0, calls = 0, kills = 0;
};

// One of the server's "pick an item" dialogs.
struct ItemPick {
    enum class Kind { none, egg, identify, card, refine, repair } kind = Kind::none;
    struct Row {
        std::uint16_t index = 0; // as the server sent it (and expects it back)
        std::uint32_t item_id = 0; // 0: look the index up in the bag
        std::uint8_t refine = 0, grade = 0;
        std::array<std::uint32_t, 4> cards{};
    };
    std::vector<Row> rows;
    std::uint16_t card_index = 0; // kind card: the card being inserted
};

// Changes the client has to make to its own copy of the bag after an
// answer (rathena does not resend the item; roBrowserLegacy
// Engine/MapEngine/Item.js and Skill.js edit their copy the same way).
struct InventoryEdit {
    std::uint16_t index = 0;
    int amount_delta = 0;
    std::optional<bool> identified;
    std::optional<std::uint8_t> refine;
    std::optional<std::uint16_t> card_from; // bag index of the card that went into this item
};
using Bag = std::map<std::uint16_t, ro::protocol::InventoryItem>;
// Applies one edit; false when the bag has no such item.
bool apply_edit(Bag& bag, const InventoryEdit& edit);

// For the plugin interface: identify, egg, card, refine, repair; empty for none.
[[nodiscard]] const char* pick_kind(ItemPick::Kind kind);

class WindowData {
public:
    // Overrides the lengths this file handles (roBrowserLegacy's 2025 table
    // matches them, but the windows depend on these exact sizes).
    static void add_lengths(ro::protocol::PacketLengths& lengths);

    // Returns false when the packet is not one of the above.
    bool handle(std::span<const std::uint8_t> packet);

    // Requests (queued; Online sends them).
    void quest_set_active(std::uint32_t id, bool active);
    void pet_command(std::uint8_t sub); // 0 info, 1 feed, 2 performance, 3 return to egg, 4 unequip
    void pet_rename(const std::string& name);
    void homun_command(std::uint8_t command); // 0 info, 1 feed, 2 delete
    void homun_rename(const std::string& name);
    void merc_command(std::uint8_t command); // 1 info, 2 delete
    void request_card_list(std::uint16_t card_index);
    // For a plugin: without the list (rathena clif_parse_InsertCard does not ask for it).
    void insert_card(std::uint16_t card_index, std::uint16_t gear_index);
    // The row picked in the open ItemPick; nullopt = cancel.
    void pick(std::optional<std::size_t> row);
    void emote(std::uint8_t type);
    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }
    std::vector<InventoryEdit> take_inventory_edits() { return std::exchange(edits_, {}); }
    struct Notice {
        std::string text;
        ro::Rgba color;
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }

    // Item names for notices (set by the caller; may be empty).
    std::function<std::string(std::uint32_t)> item_name;
    // The text roBrowserLegacy takes from msgstringtable line id. twRO's
    // data/msgstringtable.csv stores those lines with U+FFFD in place of the
    // Chinese text (checked in data.grf), so this client's own wording is used;
    // id only documents the source.
    [[nodiscard]] static std::string msg(std::size_t id, const std::string& text) {
        (void)id;
        return text;
    }

    std::map<std::uint32_t, QuestEntry> quests;
    unsigned quest_version = 0;
    PetState pet;
    // Every pet in view: unit -> worn accessory (ZC_CHANGESTATE_PET type 3), and the units whose look to rebuild.
    std::map<std::uint32_t, std::uint32_t> pet_accessories;
    std::vector<std::uint32_t> pet_looks_changed;
    // Performances to play (type 4): unit, 1..3 normal, 4 special.
    std::vector<std::pair<std::uint32_t, std::uint32_t>> pet_performances;
    std::vector<std::uint16_t> eggs; // ZC_PETEGG_LIST, until one is picked
    unsigned pet_version = 0;
    HomunState homun;
    unsigned homun_version = 0;
    MercState merc;
    unsigned merc_version = 0;
    ItemPick pick_list;
    // A map move or a death: rathena forgets the list by itself (unit_remove_map, pc_dead clear menuskill_id).
    void drop_pick();
    unsigned pick_version = 0;

private:
    void notice(std::string text, ro::Rgba color = {255, 220, 120, 255}) {
        notices_.push_back({std::move(text), color});
    }
    std::string name_of(std::uint32_t item_id) const;

    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<InventoryEdit> edits_;
    std::vector<Notice> notices_;
    std::uint16_t pending_card_ = 0;
};

#pragma once

#include "ro/appearance.hpp"
#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <cstdint>
#include <filesystem>
#include <map>
#include <optional>
#include <set>
#include <span>
#include <string>
#include <utility>
#include <vector>

// Entity effects found by the coverage inventory (421-client-coverage.md §8 item 4):
// packets that change how a unit looks or moves, or put an effect on it.
// Each is a port of the roBrowserLegacy handler named in entity_fx.cpp.
// Layouts at PACKETVER 20260219 (Main) from rathena src/map/packets.hpp,
// packets_struct.hpp and clif.cpp, checked against Hercules
// src/map/packets_struct.h.
//
// Some packets carry the same data as one ro_client already handles; those
// are rewritten into that packet (take_rewrites) and fed back to the
// dispatcher, so the existing code draws them:
//   ZC_SHOWSCRIPT 0x08b3   -> ZC_NOTIFY_CHAT 0x008d (Entity.js onEntityTalk, same handler)
//   ZC_SKILL_ENTRY2 0x01c9 -> ZC_SKILL_ENTRY5 0x09ca (Entity.js onSkillAppear, same handler)
//   ZC_SKILL_SCALE 0x0a41  -> ZC_NOTIFY_GROUNDSKILL 0x0117 (Skill.js onSkillToGround, same handler)
//   ZC_HIGHJUMP 0x01ff     -> ZC_STOPMOVE 0x0088 (Entity.js onEntityJump: resetRoute + new position)
//   ZC_NPCSPRITE_CHANGE 0x01b0 -> ZC_SPRITE_CHANGE2 0x01d7 type 0 (Entity.js onNPCViewChange: entity.job)
namespace entity_fx {

inline constexpr std::uint16_t
    zc_showscript = 0x08b3, zc_npcsprite_change = 0x01b0, zc_highjump = 0x01ff, zc_fastmove = 0x08d2,
    zc_bladestop = 0x01d1, zc_skill_entry2 = 0x01c9, zc_skill_scale = 0x0a41, zc_quest_notify_effect = 0x0446,
    zc_hat_effect = 0x0a3b, zc_mvp = 0x010c, zc_millenniumshield = 0x0440, zc_devotionlist = 0x01cf,
    zc_autorun_skill = 0x0147, zc_ack_reqnameall_npc = 0x0adf,
    // Read, not consumed (coverage_extras.cpp keeps its chat lines).
    zc_boss_info = 0x0293, zc_overweight_percent = 0x0ade,
    // Client -> server: CZ_REQ_CARTOFF (rathena clif_parse_RemoveOption, 2 bytes;
    // roBrowserLegacy src/Network/PacketStructure.js REQ_CARTOFF writes 0x12a).
    cz_req_cartoff = 0x012a;

// rathena OPTION_* (src/map/status.hpp) that the equipment window's "off"
// button removes (EquipmentCommon.js HasAttachmentState): falcon, riding,
// dragons, Madogear and the five carts.
inline constexpr std::uint32_t attachment_options =
    0x10 | 0x20 | 0x80000 | 0x800000 | 0x1000000 | 0x2000000 | 0x4000000 | 0x400000 | 0x8 | 0x80 | 0x100 | 0x200 | 0x400;

// EffectConst.js IDs.
inline constexpr const char* ef_mvp = "68";             // EF_MVP
inline constexpr const char* ef_linelink = "232";       // EF_LINELINK (Sacrifice)
inline constexpr const char* ef_milshield_str = "749";  // EF_MILSHIELD_STR

// An effect for main.cpp's effect queue (EffectEvent).
struct Effect {
    std::string id; // EffectTable ID, or "hat:N" for a hat effect row (effect_rows)
    std::uint32_t unit = 0, other = 0;
    bool endless = false;
    std::uint32_t token = 0; // EffectEvent::status for endless ones: holds() says when it ends
};

// ZC_BLADESTOP: both units face each other, READYFIGHT while on, IDLE after.
struct BladeStop {
    std::uint32_t source = 0, target = 0;
    bool on = false;
};

// ZC_FASTMOVE: Entity.js onEntityFastMove -> fastMoveTo (15 ms a cell).
struct FastMove {
    std::uint32_t id = 0;
    std::uint16_t x = 0, y = 0;
};

// ZC_AUTORUN_SKILL (item skills): SkillWindow.useSkill(data).
struct AutoSkill {
    std::uint16_t skill = 0, level = 0, sp = 0, range = 0;
    std::uint32_t type = 0; // rathena skill inf (INF_SELF 4, INF_GROUND 2, INF_ATTACK 1, INF_SUPPORT 16)
    std::string name;
};

// ZC_QUEST_NOTIFY_EFFECT: an icon over the NPC and a mark on the minimap.
struct QuestMark {
    std::uint16_t x = 0, y = 0;
    int action = -1; // emotion.act action (effect + 80; Emotions.js indexes[effect + 81]); -1 none
    std::optional<ro::Rgba> colour; // minimap mark (MiniMap.addNpcMark)
};

// hateffectinfo.lub row (tools/datagen/build_hat_effects.py).
struct HatInfo {
    std::string resource; // under data/texture/effect/, without the .str for the row file
    float x = 0, y = 0;   // hatEffectPosX, hatEffectPos
    bool head = false, before = false;
    int effect_id = 0; // hatEffectID: an EffectTable ID instead of a resource
};

} // namespace entity_fx

class EntityFx {
public:
    // rathena struct sizes at PACKETVER 20260219; -1 = length at offset 2.
    static void add_lengths(ro::protocol::PacketLengths& lengths);

    // hat_effect_db.tsv; false when missing.
    bool load_hats(const std::filesystem::path& path);
    bool load_hats_text(const std::string& text);
    [[nodiscard]] std::size_t hat_count() const { return hats_.size(); }

    // The packets above; false for any other packet.
    bool handle(std::span<const std::uint8_t> packet);
    // ZC_BOSS_INFO and ZC_RECOVER_PENALTY_OVERWEIGHT, which coverage_extras
    // still consumes for its chat lines.
    void observe(std::span<const std::uint8_t> packet);

    std::vector<ro::protocol::Bytes> take_rewrites() { return std::exchange(rewrites_, {}); }
    std::vector<entity_fx::Effect> take_effects() { return std::exchange(effects_, {}); }
    std::vector<entity_fx::BladeStop> take_blade_stops() { return std::exchange(blade_stops_, {}); }
    std::vector<entity_fx::FastMove> take_fast_moves() { return std::exchange(fast_moves_, {}); }
    std::optional<entity_fx::AutoSkill> take_autorun() { return std::exchange(autorun_, std::nullopt); }
    // ZC_ACK_REQNAMEALL_NPC: the unit's shown name (Entity.js onEntityIdentity).
    std::vector<std::pair<std::uint32_t, std::string>> take_names() { return std::exchange(names_, {}); }

    [[nodiscard]] const std::map<std::uint32_t, entity_fx::QuestMark>& quest_marks() const { return quests_; }
    // ZC_BOSS_INFO type 1 or 2: the boss's cell (Entity.js onMarkMvp, red
    // cross; rathena clif_bossmapinfo fills x / y for BOSS_INFO_ALIVE and
    // BOSS_INFO_ALIVE_WITHMSG). Type 0 and 3 (dead) remove it.
    [[nodiscard]] std::optional<std::pair<std::uint16_t, std::uint16_t>> boss_mark() const { return boss_; }
    // minimap-markers: the boss's name from the same packet (md->db->jname,
    // 51 bytes at 19), for the minimap tooltip.
    [[nodiscard]] const std::string& boss_name() const { return boss_name_; }
    // ZC_RECOVER_PENALTY_OVERWEIGHT: weight percentage drawn in red (rathena
    // clif_weight_limit sends battle_config natural_heal_weight_rate).
    [[nodiscard]] int overweight_percent() const { return overweight_percent_; }
    // A new map: quest marks and the boss mark go.
    void clear_map();

    // Endless effects (hat effects, Sacrifice links) carry a token in
    // EffectEvent::status; Online::has_status asks here while it is one.
    [[nodiscard]] static bool owns_token(std::uint32_t status) { return status >= token_base && status < token_end; }
    [[nodiscard]] bool holds(std::uint32_t unit, std::uint32_t token) const;
    // Effect rows for "hat:N" IDs (a STR file from hateffectinfo.lub).
    [[nodiscard]] const std::vector<ro::EffectRow>* effect_rows(const std::string& id) const;

    // The equipment window's "off" button (EquipmentCommon.js onRemoveOption).
    [[nodiscard]] static ro::protocol::Bytes encode_cartoff();
    [[nodiscard]] static bool shows_off_button(bool has_cart, std::uint32_t option) {
        return has_cart || (option & entity_fx::attachment_options) != 0;
    }

private:
    static constexpr std::uint32_t token_base = 0x7d000000, hat_base = 0x7e000000, token_end = 0x7f000000;
    void hats_changed(std::uint32_t unit);

    std::vector<ro::protocol::Bytes> rewrites_;
    std::vector<entity_fx::Effect> effects_;
    std::vector<entity_fx::BladeStop> blade_stops_;
    std::vector<entity_fx::FastMove> fast_moves_;
    std::optional<entity_fx::AutoSkill> autorun_;
    std::vector<std::pair<std::uint32_t, std::string>> names_;
    std::map<std::uint32_t, entity_fx::QuestMark> quests_;
    std::optional<std::pair<std::uint16_t, std::uint16_t>> boss_;
    std::string boss_name_;
    int overweight_percent_ = 50; // rathena conf/battle/player.conf natural_heal_weight_rate default
    std::map<int, entity_fx::HatInfo> hats_;
    mutable std::map<std::string, std::vector<ro::EffectRow>> hat_rows_;
    // Hat effects worn by each unit and the generation of their tokens
    // (bumped on every change, so the old endless effects end).
    struct Worn {
        std::uint8_t generation = 0;
        std::set<int> ids;
    };
    std::map<std::uint32_t, Worn> worn_;
    // Sacrifice (Devotion) links per caster: up to five targets.
    struct Links {
        std::uint16_t generation = 0;
        std::vector<std::uint32_t> targets;
    };
    std::map<std::uint32_t, Links> links_;
};

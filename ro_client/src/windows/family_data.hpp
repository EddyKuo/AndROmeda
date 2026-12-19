#pragma once

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <cstdint>
#include <optional>
#include <span>
#include <string>
#include <utility>
#include <vector>

// fx-family: marriage and adoption packets. roBrowserLegacy only registers
// them (src/Network/PacketRegister.js 0x1e2, 0x1e4, 0x1e6, 0x1ea, 0x1f6,
// 0x205, 0x216; src/Network/PacketStructure.js CZ.JOIN_COUPLE 0x1e3,
// CZ.REQ_JOIN_COUPLE 0x1e5, CZ.JOIN_BABY 0x1f7, CZ.REQ_JOIN_BABY 0x1f9) with
// no handler in src/Engine or src/UI, so what is done with them here is this
// project's own, after the layouts in rathena src/map/clif.cpp
// (clif_Adopt_request, clif_parse_Adopt_request, clif_parse_Adopt_reply,
// clif_Adopt_reply, clif_callpartner, clif_wedding_effect, clif_divorced, the
// commented-out clif_marriage_proposal), src/map/packets.hpp
// (PACKET_CZ_JOIN_BABY, PACKET_ZC_COUPLENAME, PACKET_ZC_DIVORCE),
// clif_packetdb.hpp, Hercules src/map/clif.cpp and openkore
// src/Network/Receive.pm, with the texts of twRO msgstringtable (IDs as in
// Hercules src/map/messages_main.h).
namespace family {
inline constexpr std::uint16_t
    zc_req_couple = 0x01e2,     // 34: AID.L GID.L name.24B (rathena / Hercules never send it)
    cz_join_couple = 0x01e3,    // 14: AID.L GID.L answer.L (rathena: length only, no parser)
    zc_start_couple = 0x01e4,   // 2 (no longer sent)
    cz_req_join_couple = 0x01e5, // 6: AID.L (rathena: length only, no parser)
    zc_couplename = 0x01e6,     // 26: partner name.24B (clif_callpartner)
    zc_congratulation = 0x01ea, // 6: GID.L (clif_wedding_effect)
    zc_req_baby = 0x01f6,       // 34: father AID.L, mother AID.L, father name.24B (clif_Adopt_request)
    cz_join_baby = 0x01f7,      // 14: father AID.L mother AID.L accepted.L (clif_parse_Adopt_reply)
    zc_start_baby = 0x01f8,     // 2
    cz_req_join_baby = 0x01f9,  // 6: AID.L of the child to be (clif_parse_Adopt_request)
    zc_divorce = 0x0205,        // 26: partner name.24B (clif_divorced)
    zc_babymsg = 0x0216;        // 6: type.L (clif_Adopt_reply: 0 more children, 1 level 70, 2 married)

[[nodiscard]] ro::protocol::Bytes encode_join_couple(std::uint32_t aid, std::uint32_t gid, bool accept);
[[nodiscard]] ro::protocol::Bytes encode_join_baby(std::uint32_t father, std::uint32_t mother, bool accept);
[[nodiscard]] ro::protocol::Bytes encode_req_join_baby(std::uint32_t aid);

// EF_COLORPAPER (347, "Wedding Ceremony" in roBrowserLegacy EffectTable.js,
// wav effect/wedding): played on ZC_CONGRATULATION's unit (推論: no client
// source in reach says which effect the packet plays).
inline constexpr const char* wedding_effect = "347";
// WE_CALLPARTNER: the wedding rings give it (rathena db/re/item_db_equip.yml
// 2634 / 2635), and adopting needs the ring on (pc_try_adopt).
inline constexpr std::uint16_t we_callpartner = 336;
// WE_MALE / WE_FEMALE (I Will Protect You), the other wedding skills.
inline constexpr std::uint16_t we_male = 334, we_female = 335;

// The words over the caster's head for a skill: "<name> !!"; for the hero's
// own wedding skills the partner's name first: "<partner> !!  <protect words>"
// for WE_MALE / WE_FEMALE, "<partner> !!  <name> ♡" for Call Partner.
// Ported from rustnarok-client src/overhead.rs shout_text (MIT OR Apache-2.0);
// the official client's wording is not in reach (推論).
[[nodiscard]] std::string shout_text(std::uint16_t skill, const std::string& name, const std::string& partner,
                                     const std::string& protect_words);
} // namespace family

class FamilyData {
public:
    static void add_lengths(ro::protocol::PacketLengths& lengths);
    // The packets only this class handles; true when used.
    bool handle(std::span<const std::uint8_t> packet);

    // Set by main.cpp.
    const std::vector<std::string>* messages = nullptr;
    std::string self_name;
    bool self_male = true;

    // A proposal (ZC_REQ_COUPLE) or an adoption offer (ZC_REQ_BABY) waiting
    // for an answer.
    struct Invite {
        bool baby = false;
        std::uint32_t aid = 0, gid = 0; // couple: AID, GID; baby: father AID, mother AID
        std::string name;
    };
    std::optional<Invite> invite;
    // The box's title and lines for the invite (msgstringtable 737 / 794, and
    // 2965 for the adoption's warning).
    [[nodiscard]] std::pair<std::string, std::vector<std::string>> invite_text() const;
    // Answers it: CZ_JOIN_COUPLE / CZ_JOIN_BABY.
    void answer(bool accept);
    // CZ_REQ_JOIN_BABY (msgstringtable 887 in the player menu).
    void adopt(std::uint32_t aid, const std::string& name);

    // The last ZC_COUPLENAME naming someone else (AREA: a nearby caster's
    // partner). Empty names and the hero's own name (the called partner gets
    // its own name) are skipped, like rustnarok-client events.rs PartnerName.
    std::string partner;
    // msgstringtable 759, the I Will Protect You words (rustnarok-client
    // main.rs PROTECT_WORDS).
    [[nodiscard]] std::string protect_words() const { return msg(759, "我會保護你！"); }
    unsigned version = 0;

    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }
    struct Notice {
        std::string text;
        ro::Rgba color;
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }
    // Units to play the wedding effect on (ZC_CONGRATULATION).
    std::vector<std::uint32_t> take_weddings() { return std::exchange(weddings_, {}); }
    std::vector<std::string> take_traces() { return std::exchange(traces_, {}); }

    [[nodiscard]] std::string msg(std::size_t id, const char* fallback) const;

private:
    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<Notice> notices_;
    std::vector<std::uint32_t> weddings_;
    std::vector<std::string> traces_;
};

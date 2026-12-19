#pragma once

// Character rename and slot move on the character screen (char-manage,
// docs/9-archive/94-client-features/char-manage.md). roBrowserLegacy lists both as TODO
// (src/Engine/CharEngine.js, end of file), so the layouts follow rathena
// src/common/packets.hpp compiled at PACKETVER 20260219 (Main) and the
// handlers in rathena src/char/char_clif.cpp; lengths match roBrowserLegacy
// src/Network/Packets/packets2025_len_main.js (0x08fc 30, 0x08fd 6,
// 0x08d4 8, 0x0b70 variable).

#include "ro/protocol.hpp"

#include <cstdint>
#include <span>
#include <string_view>
#include <vector>

namespace ro::protocol {

enum CharManagePacket : std::uint16_t {
    // PACKETVER >= 20111101: CH_REQ_CHANGE_CHARNAME carries the new name
    // (rathena calls the struct PACKET_CH_REQ_CHANGE_CHARNAME, header 0x8fc).
    ch_req_change_charactername = 0x08fc,
    hc_ack_change_charactername = 0x08fd,  // result.L
    ch_req_change_character_slot = 0x08d4, // slot_before.W, slot_after.W, remaining.W
    hc_ack_change_character_slot = 0x0b70, // PACKETVER_MAIN_NUM >= 20201007: len.W, reason.W, moves.W
};

// The add-on fields at the end of a CHARACTER_INFO record (175 bytes at
// 20260219; rathena/src/char/char.cpp char_mmo_char_tobuf):
//   bIsChangedCharName  offset 140, int16: 1 when `rename` is 0 (cannot rename)
//   chr_slot_changeCnt  offset 166, int32: 0 when char_move_enabled is off,
//                       1 with char_moves_unlimited, else the `moves` column
//   chr_name_changeCnt  offset 170, int32: 1 when `rename` > 0, else 0
struct CharAddons {
    std::int16_t name_changed = 1;
    std::int32_t slot_moves = 0;
    std::int32_t renames = 0;
};
inline constexpr std::size_t addon_name_changed = 140, addon_slot_moves = 166, addon_renames = 170;
[[nodiscard]] CharAddons decode_char_addons(std::span<const std::uint8_t> record);
// The add-ons of every record of HC_ACCEPT_ENTER, in list order.
[[nodiscard]] std::vector<CharAddons> decode_list_addons(std::span<const std::uint8_t> accept_enter);

// CH_REQ_CHANGE_CHARACTERNAME (0x08fc, 30 bytes): CID.L at 2, new_name[24] at 6.
[[nodiscard]] Bytes encode_rename(std::uint32_t char_id, std::string_view new_name);
// HC_ACK_CHANGE_CHARACTERNAME (0x08fd): result.L at 2. rathena
// chclif_rename_response: 0 ok, 1 renamed before, 2 user info wrong, 3 failed,
// 4 name taken, 5 in a guild, 6 in a party, 7 too long, 8 invalid characters,
// 9 prohibited, 10 unknown error.
[[nodiscard]] std::uint32_t decode_rename_result(std::span<const std::uint8_t> packet);

// CH_REQ_CHANGE_CHARACTER_SLOT (0x08d4, 8 bytes). rathena reads only
// slot_before and slot_after (chclif_parse_moveCharSlot); remaining is sent
// as the moves left (推論: roBrowserLegacy CharEngine.js calls it <unk>.W).
[[nodiscard]] Bytes encode_move_slot(std::uint16_t from, std::uint16_t to, std::uint16_t remaining);
struct MoveSlotAnswer {
    std::uint16_t reason = 1; // 0 success, 1 failed (rathena chclif_moveCharSlotReply)
    std::uint16_t moves = 0;  // moves left for the character that was in `from`
};
// HC_ACK_CHANGE_CHARACTER_SLOT (0x0b70 / 0x08d5): reason.W at 4, moves.W at 6.
[[nodiscard]] MoveSlotAnswer decode_move_slot_answer(std::span<const std::uint8_t> packet);

} // namespace ro::protocol

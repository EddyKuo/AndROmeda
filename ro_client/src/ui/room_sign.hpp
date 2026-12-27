#pragma once
#include "ro/protocol.hpp"

// Chat room signs over their owners (ZC_ROOM_NEWENTRY).
namespace room_sign {

// The arenas of the job change quests hang their waiting room on an NPC under hideonnpc (rathena
// npc/jobs/2-1/knight.txt "Windsor Benedict#knt"): the body is hidden, the sign is the only way in. A player who
// hides shows no sign. Room types 2 and 3 are the NPC rooms (clif_chat_status).
[[nodiscard]] constexpr bool shown_while_hidden(std::uint8_t type) { return type == 2 || type == 3; }
[[nodiscard]] inline bool shown_while_hidden(const ro::protocol::ChatRoom& room) { return shown_while_hidden(room.type); }

} // namespace room_sign

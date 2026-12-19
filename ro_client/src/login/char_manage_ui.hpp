#pragma once

#include <cstdint>

// Data for the character screen's Doram creation, rename and slot move
// (docs/9-archive/94-client-features/char-manage.md); the screen itself is
// login_screen.cpp.
namespace char_manage {

// roBrowserLegacy src/UI/Components/CharCreate/CharCreateCommon.js RACE:
// HUMAN 0 (Novice), DORAM 4218 (rathena src/common/mmo.hpp JOB_SUMMONER).
enum class Race { human, doram };
[[nodiscard]] constexpr std::uint32_t job_of(Race race) { return race == Race::doram ? 4218 : 0; }
[[nodiscard]] constexpr Race race_of(std::uint32_t job) { return job == 4218 ? Race::doram : Race::human; }

// Hair choices of CharCreatev4 (gridHairstyle, the version 20260219 uses):
// CharCreatev4.html lists styles 1..23 for #human_male / #human_female,
// 1..6 for #doram_male / #doram_female, and colours 0..8 (#0_color..#8_color)
// for both races. (The V3 CAP table in CharCreateCommon.js has human 1..29,
// colours 0..8 and Doram 1..6, colours 0..7; V4 does not use it.)
struct HairRange {
    int style_min, style_max, color_min, color_max;
};
[[nodiscard]] constexpr HairRange hair_range(Race race) {
    return race == Race::doram ? HairRange{1, 6, 0, 8} : HairRange{1, 23, 0, 8};
}

// msgstringtable IDs (row = ID, LoginMessages). roBrowserLegacy has no rename
// or slot move (CharEngine.js TODO), so the IDs come from the MSI_ names in
// the twRO table:
//   2165 MSI_CHANGE_CHARACTER_NAME "變更名稱"   2164 MSI_CHARACTER_SLOT_CHANGE "移動"
//   1213 MSI_CONFIRM_TO_CHANGE_NAME            1214 MSI_CHANGE_NAME_SUCCESS
//   2016 MSI_CHANGE_CHARACTER_SLOT "確定要移動嗎?"  2017 MSI_CHANGE_CHARACTER_SLOT_FAILED
//   2025 MSI_CHARSLOT_CHANGE_DUPLICATE "角色欄位可變更(%d)"
//   2026 MSI_CHARNAME_CHANGE_DUPLICATE "角色名稱可變更(%d)"
//   3016/3018 MSI_NEWMAKECHAR_HUMAN/_DORAM, 3020/3021 their descriptions
//   (CharCreateCommon.js applyRaceMessages: DB.getMessage(3017 - 1) ...).
enum Message : int {
    msg_rename_button = 2165,
    msg_move_button = 2164,
    msg_rename_confirm = 1213,
    msg_rename_ok = 1214,
    msg_move_confirm = 2016,
    msg_move_failed = 2017,
    msg_moves_left = 2025,
    msg_renames_left = 2026,
    msg_human = 3016,
    msg_doram = 3018,
    msg_human_info = 3020,
    msg_doram_info = 3021,
};

// HC_ACK_CHANGE_CHARACTERNAME result -> message ID. The result meanings are
// rathena's (char_clif.cpp chclif_rename_response); pairing them with the
// MSI_ rows is 推論 from the names:
//   1 MSI_ALREADY_CHANGED_NAME 1218, 2 MSI_NOTREGISTED_USER 1219,
//   3 MSI_CHANGE_NAME_FAILURE 1215, 4 MSI_DUPLICATED_CHAR_NAME 1220,
//   5 MSI_FAILED_RENAME_BELONGS_TO_GUILD 2022, 6 ..._PARTY 2023,
//   7 MSI_FAILED_RENAME_OVER_LENGTH 2027, 8 ..._PREVENTNAM 2028,
//   9 ..._FORBIDDEN 2029, 10 and others MSI_FAILED_RENAME_UNKOWN 2024.
[[nodiscard]] int rename_failed_message(std::uint32_t code);

} // namespace char_manage

#pragma once

#include "ro/char_select.hpp"

#include <cstdint>
#include <string>
#include <string_view>
#include <vector>

namespace ro {
class Vfs;
}

// The texts the login, server list and character screens show, from the
// client's data/msgstringtable.csv (row number = message ID, as
// roBrowserLegacy DB.getMessage reads it), with this project's own wording
// when a row is missing or still holds its MSI_ constant name.
class LoginMessages {
public:
    void load(const ro::Vfs& files);
    void set_rows(std::vector<std::string> rows) { rows_ = std::move(rows); }
    // Row id without ^RRGGBB colour codes, or fallback.
    [[nodiscard]] std::string get(int id, std::string_view fallback = {}) const;
    [[nodiscard]] bool loaded() const { return !rows_.empty(); }

private:
    std::vector<std::string> rows_;
};

// Message IDs per refusal code, as roBrowserLegacy maps them.
// AC_REFUSE_LOGIN: src/Engine/LoginEngine.js onConnectionRefused.
[[nodiscard]] int login_refused_message(std::uint32_t code);
// SC_NOTIFY_BAN: LoginEngine.js onServerClosed.
[[nodiscard]] int ban_message(std::uint32_t code);
// HC_REFUSE_ENTER on entering: src/Engine/CharEngine.js onConnectionRefused.
[[nodiscard]] int char_refused_message(std::uint32_t code);
// HC_REFUSE_ENTER after CH_SELECT_CHAR: CharEngine.js onSelectionRefused.
[[nodiscard]] int select_refused_message(std::uint32_t code);
// HC_REFUSE_MAKECHAR: CharEngine.js onCreationFail.
[[nodiscard]] int make_refused_message(std::uint32_t code);
// HC_DELETE_CHAR3 result (not 1): src/UI/Components/CharSelect/CharSelectCommon.js
// deleteAnswer (grid layout, CharSelectV4 from PACKETVER 20180124).
[[nodiscard]] int delete_failed_message(std::int32_t code);
// HC_DELETE_CHAR3_RESERVED result (not 1): CharSelectCommon.js reqdeleteAnswer;
// 0 means roBrowserLegacy shows nothing.
[[nodiscard]] int reserve_failed_message(std::int32_t code);

// A refusal from ro::net::login / CharSession::enter as one line of text.
[[nodiscard]] std::string refusal_text(const ro::net::Refusal& refusal, const LoginMessages& messages);

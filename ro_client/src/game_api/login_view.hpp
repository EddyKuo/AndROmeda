// game_api: the login, server and character screens as the "login" section (266 §13). Pure logic: the
// login screen fills the struct each frame, the reader turns it into the section. Never put the user
// name, the password, the PIN or a token in here.
#pragma once

#include "game_api/game_port.hpp"

#include <cstdint>
#include <optional>
#include <string>
#include <vector>

namespace client::game_api {

struct LoginView {
    enum class Stage { login, servers, pin_pad, chars, create, busy, entering };
    enum class PinAction { none, enter, create };
    struct Server {
        int index = 0;
        std::string name;
        int users = 0;
    };
    struct Slot { // a character; empty slots are not listed
        int slot = 0;
        std::string name;
        int job = 0, base_level = 0, job_level = 0;
        std::string map;
    };
    Stage stage = Stage::login;
    std::vector<Server> servers;
    std::vector<Slot> slots;
    std::optional<int> max_slots; // how many slots the account may use; nothing before the list came
    std::string error;            // login_error(), empty: none; cleared when a new step is accepted
    PinAction pin_action = PinAction::none;
};

// The stable codes of the "error" field, with an optional ": detail".
enum class LoginError { bad_credentials, pin_rejected, name_taken, create_denied, server_refused, disconnected };
[[nodiscard]] std::string login_error(LoginError code, const std::string& detail = {});

// ZC / HC_PINCODE state -> what the pad asks for: 1 is the PIN, 2 and 4 a new one (rathena char_clif.cpp
// chclif_pincode_sendstate; 3 and 5..8 show no pad or repeat an entry).
[[nodiscard]] LoginView::PinAction pin_action(int state);
// HC_REFUSE_MAKECHAR: 0x00 the name is taken, anything else is a refusal.
[[nodiscard]] LoginError create_refused(int code);

[[nodiscard]] Section login_section(const LoginView& view);

} // namespace client::game_api

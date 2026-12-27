// login-screens: the five steps a plugin may take on the login screens (266 §16: session.login,
// session.select_server, session.submit_pin, char.select, char.create), checked against what they show now.
// There is no step that deletes, renames or moves a character. Pure logic: the screen carries them out.
#pragma once

#include "game_api/login_view.hpp"
#include "ro/char_select.hpp"

#include <optional>
#include <set>
#include <string>

namespace login_steps {

using client::game_api::LoginError;
using client::game_api::LoginView;

struct Facts {
    const LoginView& view;
    std::set<int> being_deleted;    // slots whose character waits for its deletion: it cannot enter the game
    bool account_known = false;     // the player gave the client a user name
    bool player_took_over = false;  // the player has used these screens by hand
    bool password_refused = false;  // the server refused a password that a plugin sent
    bool pin_refused = false;       // the same for a PIN
};

struct Step {
    enum class Kind { login, server, pin, select, create };
    Kind kind = Kind::login;
    std::optional<std::string> user; // login: nothing means the account the player gave
    std::string password, pin;       // wipe() after use
    int index = 0;                   // server
    int slot = 0;                    // select, create
    std::string name;
    bool doram = false;
    int sex = 0; // 0 female, 1 male (rathena SEX_FEMALE, SEX_MALE)
    int hair_style = 1, hair_color = 0;
};

// Nothing: refused, and error says why as "Code: text" (266 §13). It never quotes a parameter.
[[nodiscard]] std::optional<Step> parse(const std::string& method, const client::control::Json& params,
                                        const Facts& facts, std::string& error);

// Overwrites the characters before it empties the text.
void wipe(std::string& secret);

// Why the login or character server ended the attempt, for LoginView::error.
[[nodiscard]] std::string refused(const ro::net::Refusal& refusal);

} // namespace login_steps

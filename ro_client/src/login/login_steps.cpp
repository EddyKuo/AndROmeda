#include "login/login_steps.hpp"

#include "login/char_manage_ui.hpp"

#include <algorithm>
#include <map>

namespace login_steps {
namespace {

using client::control::Json;
using Stage = LoginView::Stage;

constexpr std::size_t name_max = 23; // NAME_LENGTH - 1 (rathena)

bool whole(const Json& value, int low, int high) {
    if (!value.is_number()) return false;
    const double n = value.as_number();
    return n >= low && n <= high && n == double(int(n));
}

bool pin_digits(const std::string& pin) {
    return pin.size() == 4 && std::ranges::all_of(pin, [](char c) { return c >= '0' && c <= '9'; });
}

} // namespace

std::optional<Step> parse(const std::string& method, const Json& params, const Facts& facts, std::string& error) {
    static const std::map<std::string, Step::Kind> kinds{{"session.login", Step::Kind::login},
                                                         {"session.select_server", Step::Kind::server},
                                                         {"session.submit_pin", Step::Kind::pin},
                                                         {"char.select", Step::Kind::select},
                                                         {"char.create", Step::Kind::create}};
    const auto no = [&error](const char* why) {
        error = why;
        return std::nullopt;
    };
    const auto kind = kinds.find(method);
    if (kind == kinds.end()) return no("Unsupported: no such step on the login screens");
    if (facts.player_took_over) return no("ManualInput: the player is using the login screens");

    const auto& view = facts.view;
    const auto taken = [&view](int slot) {
        return std::ranges::any_of(view.slots, [slot](const LoginView::Slot& s) { return s.slot == slot; });
    };
    Step step;
    step.kind = kind->second;
    switch (step.kind) {
    case Step::Kind::login:
        if (view.stage != Stage::login) return no("StaleStep: the login form is not open");
        if (facts.password_refused) return no("BadCredentials: the server refused them; the player has to log in");
        if (params.has("user") != params.has("password")) return no("InvalidParams: user and password come together");
        if (params.has("user")) {
            if (!params["user"].is_string() || params["user"].as_string().empty()) return no("InvalidParams: user must be text");
            if (!params["password"].is_string()) return no("InvalidParams: password must be text");
            if (params["user"].as_string().size() > name_max || params["password"].as_string().size() > name_max) {
                return no("InvalidParams: user or password is too long"); // what the form takes (login_ui::Field)
            }
            step.user = params["user"].as_string();
            step.password = params["password"].as_string();
        } else if (!facts.account_known) {
            return no("InvalidParams: the player has given no account");
        }
        return step;
    case Step::Kind::server: {
        if (view.stage != Stage::servers) return no("StaleStep: the server list is not open");
        const auto known = [&](const LoginView::Server& s) { return params["index"].as_number(-1) == s.index; };
        if (!params["index"].is_number()) return no("InvalidParams: index must be a number");
        if (std::ranges::none_of(view.servers, known)) return no("InvalidTarget: no such server");
        step.index = int(params["index"].as_number());
        return step;
    }
    case Step::Kind::pin:
        if (view.stage != Stage::pin_pad) return no("StaleStep: no PIN is asked for");
        if (facts.pin_refused) return no("PinRejected: the server refused it; the player has to enter the PIN");
        if (!params["pin"].is_string() || !pin_digits(params["pin"].as_string())) return no("InvalidParams: pin must be 4 digits");
        step.pin = params["pin"].as_string();
        return step;
    case Step::Kind::select:
        if (view.stage != Stage::chars) return no("StaleStep: the character list is not open");
        if (!whole(params["slot"], 0, 255)) return no("InvalidParams: slot must be a whole number");
        step.slot = int(params["slot"].as_number());
        if (!taken(step.slot)) return no("InvalidTarget: no character in that slot");
        if (facts.being_deleted.contains(step.slot)) return no("InvalidTarget: that character waits for its deletion");
        return step;
    case Step::Kind::create: {
        // Also from the form that a refused name left open.
        if (view.stage != Stage::chars && view.stage != Stage::create) return no("StaleStep: the character list is not open");
        if (!whole(params["slot"], 0, 255)) return no("InvalidParams: slot must be a whole number");
        step.slot = int(params["slot"].as_number());
        if (!view.max_slots || step.slot >= *view.max_slots) return no("InvalidTarget: the account has no such slot");
        if (taken(step.slot)) return no("InvalidTarget: the slot is taken");
        step.name = params["name"].as_string();
        if (step.name.empty() || step.name.size() > name_max) return no("InvalidParams: name must be 1 to 23 bytes");
        const auto& race = params["race"].as_string();
        const auto& sex = params["sex"].as_string();
        if (race != "human" && race != "doram") return no("InvalidParams: race must be human or doram");
        if (sex != "male" && sex != "female") return no("InvalidParams: sex must be male or female");
        step.doram = race == "doram";
        step.sex = sex == "male" ? 1 : 0;
        const auto hair = char_manage::hair_range(step.doram ? char_manage::Race::doram : char_manage::Race::human);
        if (!whole(params["hairStyle"], hair.style_min, hair.style_max)) return no("InvalidParams: no such hairStyle for the race");
        if (!whole(params["hairColor"], hair.color_min, hair.color_max)) return no("InvalidParams: no such hairColor for the race");
        step.hair_style = int(params["hairStyle"].as_number());
        step.hair_color = int(params["hairColor"].as_number());
        return step;
    }
    }
    return no("Unsupported: no such step on the login screens");
}

void wipe(std::string& secret) {
    volatile char* at = secret.data();
    for (std::size_t i = 0; i < secret.size(); ++i) at[i] = 0;
    secret.clear();
}

std::string refused(const ro::net::Refusal& refusal) {
    using Source = ro::net::Refusal::Source;
    const auto code = "code " + std::to_string(refusal.code);
    switch (refusal.source) {
    case Source::connect: return login_error(LoginError::disconnected, "no connection");
    case Source::timeout: return login_error(LoginError::disconnected, "no answer");
    case Source::login_refused:
        // rathena loginclif.cpp logclif_auth_failed: 0 no such account, 1 wrong password.
        return login_error(refusal.code <= 1 ? LoginError::bad_credentials : LoginError::server_refused, code);
    case Source::pincode: return login_error(LoginError::pin_rejected);
    case Source::no_char_server: return login_error(LoginError::server_refused, "no character server");
    case Source::banned:
    case Source::char_refused: return login_error(LoginError::server_refused, code);
    case Source::other: break;
    }
    return login_error(LoginError::server_refused);
}

} // namespace login_steps

// The steps of a plugin on the login screens (ro_client/src/login/login_steps.hpp), and when a session or a
// map counts as a new one (game_api/scene_serials.hpp). No window, no server.
#include "game_api/scene_serials.hpp"
#include "login/login_steps.hpp"

#include <iostream>
#include <string>
#include <vector>

namespace {

using client::control::Json;
using login_steps::Facts;
using login_steps::LoginView;
using login_steps::Step;
using Stage = LoginView::Stage;

int failures = 0;
void check(bool ok, const std::string& what) {
    if (ok) return;
    std::cerr << "FAIL: " << what << '\n';
    ++failures;
}

LoginView view(Stage stage) {
    LoginView v;
    v.stage = stage;
    v.servers = {{0, "one", 3}, {1, "two", 4}};
    v.slots = {{0, "Alice", 4252, 99, 50, "prontera"}, {2, "Bob", 0, 1, 1, "new_1-1"}};
    v.max_slots = 9;
    return v;
}

std::string code(const std::string& error) { return error.substr(0, error.find(':')); }

// "" when accepted, else the code of the refusal.
std::string answer(const std::string& method, const Json& params, const Facts& facts) {
    std::string error;
    const auto step = login_steps::parse(method, params, facts, error);
    check(step.has_value() == error.empty(), method + ": refused exactly when there is an error");
    return code(error);
}

Json login(const std::string& user, const std::string& password) {
    return Json(Json::Object{{"user", user}, {"password", password}});
}
Json create() {
    return Json(Json::Object{{"slot", 1}, {"name", "Carol"}, {"race", "human"}, {"sex", "female"}, {"hairStyle", 23}, {"hairColor", 8}});
}

void stages() {
    const std::vector<std::pair<std::string, Json>> steps{
        {"session.login", login("u", "p")},
        {"session.select_server", Json(Json::Object{{"index", 1}})},
        {"session.submit_pin", Json(Json::Object{{"pin", "1234"}})},
        {"char.select", Json(Json::Object{{"slot", 2}})},
        {"char.create", create()}};
    for (const auto stage : {Stage::login, Stage::servers, Stage::pin_pad, Stage::chars, Stage::create, Stage::busy, Stage::entering}) {
        const auto v = view(stage);
        for (const auto& [method, params] : steps) {
            const bool fits = (method == "session.login" && stage == Stage::login) ||
                              (method == "session.select_server" && stage == Stage::servers) ||
                              (method == "session.submit_pin" && stage == Stage::pin_pad) ||
                              (method == "char.select" && stage == Stage::chars) ||
                              (method == "char.create" && (stage == Stage::chars || stage == Stage::create));
            check(answer(method, params, Facts{v}) == (fits ? "" : "StaleStep"), method + " at stage " + std::to_string(int(stage)));
        }
    }
    const auto v = view(Stage::chars);
    for (const auto* method : {"char.delete", "char.rename", "char.move", "session.logout", ""}) {
        check(answer(method, Json(Json::Object{{"slot", 0}}), Facts{v}) == "Unsupported", std::string("no such step: ") + method);
    }
}

void credentials() {
    const auto v = view(Stage::login);
    std::string error;
    auto step = login_steps::parse("session.login", login("alice", "secret"), Facts{v}, error);
    check(step && step->user == "alice" && step->password == "secret", "the account the plugin gives");

    check(answer("session.login", Json(Json::Object{}), Facts{v}) == "InvalidParams", "no account at all");
    Facts known{v};
    known.account_known = true;
    step = login_steps::parse("session.login", Json(Json::Object{}), known, error = {});
    check(step && !step->user && step->password.empty(), "the player's own account");
    check(answer("session.login", Json(Json::Object{{"user", "alice"}}), known) == "InvalidParams", "a user without a password");
    check(answer("session.login", Json(Json::Object{{"password", "x"}}), known) == "InvalidParams", "a password without a user");
    check(answer("session.login", login("", "x"), known) == "InvalidParams", "an empty user");
    check(answer("session.login", login(std::string(24, 'a'), "x"), known) == "InvalidParams", "a user the form cannot hold");

    known.password_refused = true;
    check(answer("session.login", login("alice", "other"), known) == "BadCredentials", "one refused password ends it, also for another one");
    check(answer("session.login", Json(Json::Object{}), known) == "BadCredentials", "and for the player's account");

    std::string secret = "secret";
    login_steps::wipe(secret);
    check(secret.empty(), "wiped");
}

void pins() {
    const auto v = view(Stage::pin_pad);
    const auto pin = [](const Json& value) { return Json(Json::Object{{"pin", value}}); };
    std::string error;
    const auto step = login_steps::parse("session.submit_pin", pin("0042"), Facts{v}, error);
    check(step && step->pin == "0042", "leading zeros stay");
    for (const Json& bad : {Json("123"), Json("12345"), Json("12a4"), Json(""), Json(1234), Json()}) {
        check(answer("session.submit_pin", pin(bad), Facts{v}) == "InvalidParams", "not a PIN");
    }
    (void)login_steps::parse("session.submit_pin", pin("98765"), Facts{v}, error = {});
    check(error.find("98765") == std::string::npos, "a refusal never quotes the PIN");
    Facts refused{v};
    refused.pin_refused = true;
    check(answer("session.submit_pin", pin("1234"), refused) == "PinRejected", "a refused PIN is not tried again");
}

void characters() {
    const auto v = view(Stage::chars);
    const auto slot = [](const Json& value) { return Json(Json::Object{{"slot", value}}); };
    check(answer("char.select", slot(0), Facts{v}).empty(), "a character");
    check(answer("char.select", slot(1), Facts{v}) == "InvalidTarget", "an empty slot");
    check(answer("char.select", slot(-1), Facts{v}) == "InvalidParams", "a negative slot");
    check(answer("char.select", slot(0.5), Facts{v}) == "InvalidParams", "half a slot");
    check(answer("char.select", slot("0"), Facts{v}) == "InvalidParams", "a slot as text");
    Facts deleting{v};
    deleting.being_deleted = {2};
    check(answer("char.select", slot(2), deleting) == "InvalidTarget", "a character that is being deleted");
    check(answer("char.select", slot(0), deleting).empty(), "another one still can");

    std::string error;
    const auto made = login_steps::parse("char.create", create(), Facts{v}, error);
    check(made && made->slot == 1 && made->name == "Carol" && !made->doram && made->sex == 0 && made->hair_style == 23 &&
              made->hair_color == 8, "a new character");
    const auto with = [](const char* key, const Json& value) {
        auto out = create();
        out.set(key, value);
        return out;
    };
    const auto doram = login_steps::parse("char.create", with("race", "doram").set("hairStyle", 6).set("sex", "male"), Facts{v}, error = {});
    check(doram && doram->doram && doram->sex == 1, "a doram");
    check(answer("char.create", with("race", "doram"), Facts{v}) == "InvalidParams", "a doram has six styles");
    check(answer("char.create", with("race", "elf"), Facts{v}) == "InvalidParams", "no such race");
    check(answer("char.create", with("sex", 1), Facts{v}) == "InvalidParams", "sex as a number");
    check(answer("char.create", with("hairStyle", 0), Facts{v}) == "InvalidParams", "style 0");
    check(answer("char.create", with("hairColor", 9), Facts{v}) == "InvalidParams", "colour 9");
    check(answer("char.create", with("name", ""), Facts{v}) == "InvalidParams", "no name");
    check(answer("char.create", with("name", std::string(24, 'x')), Facts{v}) == "InvalidParams", "a name longer than the packet's field");
    check(answer("char.create", with("slot", 2), Facts{v}) == "InvalidTarget", "a taken slot");
    check(answer("char.create", with("slot", 9), Facts{v}) == "InvalidTarget", "a slot the account does not have");
    auto unknown = view(Stage::chars);
    unknown.max_slots.reset();
    check(answer("char.create", create(), Facts{unknown}) == "InvalidTarget", "how many slots there are is not known");

    const auto servers = view(Stage::servers);
    check(answer("session.select_server", Json(Json::Object{{"index", 2}}), Facts{servers}) == "InvalidTarget", "no such server");
    check(answer("session.select_server", Json(Json::Object{}), Facts{servers}) == "InvalidParams", "no index");
}

void player() {
    for (const auto stage : {Stage::login, Stage::servers, Stage::pin_pad, Stage::chars}) {
        const auto v = view(stage);
        Facts facts{v};
        facts.player_took_over = true;
        for (const auto* method : {"session.login", "session.select_server", "session.submit_pin", "char.select", "char.create"}) {
            check(answer(method, Json(Json::Object{}), facts) == "ManualInput", "the player is at it: nothing for a plugin");
        }
    }
}

void refusals() {
    using ro::net::Refusal;
    using Source = Refusal::Source;
    const auto said = [](Source source, std::uint32_t n = 0) { return code(login_steps::refused(Refusal{source, n, {}})); };
    check(said(Source::login_refused, 0) == "BadCredentials", "no such account");
    check(said(Source::login_refused, 1) == "BadCredentials", "wrong password");
    check(said(Source::login_refused, 4) == "ServerRefused", "blocked");
    check(said(Source::pincode) == "PinRejected", "PIN");
    check(said(Source::connect) == "Disconnected" && said(Source::timeout) == "Disconnected", "no line");
    check(said(Source::banned, 2) == "ServerRefused" && said(Source::char_refused) == "ServerRefused" &&
              said(Source::no_char_server) == "ServerRefused" && said(Source::other) == "ServerRefused", "the rest");
}

void serials() {
    client::game_api::SceneSerials s;
    check(s.session() == 0 && s.map() == 0, "nothing yet");
    s.login(), s.login();
    check(s.session() == 1 && s.map() == 1, "the login screens are one session");
    s.game(0), s.game(0);
    check(s.session() == 2 && s.map() == 2, "the game is another");
    s.game(1);
    check(s.session() == 2 && s.map() == 3, "a map change, also onto the same map");
    s.leave();
    check(s.session() == 2, "leaving alone is not a new one");
    s.game(0);
    check(s.session() == 3 && s.map() == 4, "a reconnect is: the numbers never fall back");
    s.leave(), s.login();
    check(s.session() == 4 && s.map() == 5, "back to the login screens");
}

} // namespace

int main() {
    stages();
    credentials();
    pins();
    characters();
    player();
    refusals();
    serials();
    if (failures) return 1;
    std::cout << "login steps: all checks passed\n";
    return 0;
}

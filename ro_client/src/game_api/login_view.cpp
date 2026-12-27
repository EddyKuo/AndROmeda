#include "game_api/login_view.hpp"

namespace client::game_api {

std::string login_error(LoginError code, const std::string& detail) {
    const char* name = "ServerRefused";
    switch (code) {
    case LoginError::bad_credentials: name = "BadCredentials"; break;
    case LoginError::pin_rejected: name = "PinRejected"; break;
    case LoginError::name_taken: name = "NameTaken"; break;
    case LoginError::create_denied: name = "CreateDenied"; break;
    case LoginError::server_refused: name = "ServerRefused"; break;
    case LoginError::disconnected: name = "Disconnected"; break;
    }
    return detail.empty() ? name : std::string(name) + ": " + detail;
}

LoginView::PinAction pin_action(int state) {
    if (state == 1) return LoginView::PinAction::enter;
    if (state == 2 || state == 4) return LoginView::PinAction::create;
    return LoginView::PinAction::none;
}

LoginError create_refused(int code) { return code == 0 ? LoginError::name_taken : LoginError::create_denied; }

Section login_section(const LoginView& view) {
    static constexpr const char* stages[]{"login", "servers", "pin_pad", "chars", "create", "busy", "entering"};
    Json servers{Json::Array{}}, slots{Json::Array{}};
    for (const auto& server : view.servers) {
        servers.push(Json(Json::Object{{"index", server.index}, {"name", server.name}, {"users", server.users}}));
    }
    for (const auto& slot : view.slots) {
        slots.push(Json(Json::Object{{"slot", slot.slot}, {"name", slot.name}, {"jobId", slot.job},
                                     {"baseLevel", slot.base_level}, {"jobLevel", slot.job_level}, {"map", slot.map}}));
    }
    Section out;
    out.value.set("stage", stages[int(view.stage)]).set("servers", servers).set("slots", slots);
    out.value.set("maxSlots", view.max_slots ? Json(*view.max_slots) : Json());
    out.value.set("error", view.error.empty() ? Json() : Json(view.error));
    out.value.set("pinAction", view.pin_action == LoginView::PinAction::enter    ? Json("enter")
                               : view.pin_action == LoginView::PinAction::create ? Json("create")
                                                                                 : Json());
    return out;
}

} // namespace client::game_api

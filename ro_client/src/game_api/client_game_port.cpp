#include "game_api/client_game_port.hpp"

#include "game_api/action_args.hpp"

#include <utility>

namespace client::game_api {

std::vector<std::string> ClientGamePort::actions() const { return action_kinds(); }

void ClientGamePort::login(LoginDriver& driver) {
    if (serials_.scene() != SceneSerials::Scene::login) leave();
    driver_ = &driver;
    serials_.login();
}

void ClientGamePort::game(Hands* hands, std::uint64_t map_moves, std::string character) {
    if (serials_.scene() != SceneSerials::Scene::game) leave();
    hands_ = hands;
    runner_.attach(hands);
    character_ = std::move(character);
    serials_.game(map_moves);
}

void ClientGamePort::leave() {
    // The reader's tap points into the Online that is about to go.
    reader_.detach();
    runner_.attach(nullptr);
    hands_ = nullptr;
    driver_ = nullptr;
    character_.clear();
    serials_.leave();
}

Json ClientGamePort::login_call(const std::string& method, const Json& params, std::string& error) {
    if (driver_) return driver_->login_call(method, params, error);
    error = "Unsupported: the login screens are closed";
    return {};
}

} // namespace client::game_api

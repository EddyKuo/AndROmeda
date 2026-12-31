// game_api: the client behind GamePort: the reader for what is known, the runner for what is done, and the
// login screens for the steps before the game. One object for the whole run of the program, so a plugin's
// connection outlives the login screens, a reconnect and a character change; the scenes come and go.
// Main thread only.
#pragma once

#include "game_api/action_runner.hpp"
#include "game_api/game_port.hpp"
#include "game_api/scene_serials.hpp"
#include "game_api/snapshot_reader.hpp"

#include <string>
#include <vector>

namespace client::game_api {

// The login screens (login/login_screen.cpp).
class LoginDriver {
public:
    virtual ~LoginDriver() = default;
    // GamePort::login_call. Never keeps or logs a password or a PIN.
    virtual Json login_call(const std::string& method, const Json& params, std::string& error) = 0;
};

class ClientGamePort final : public GamePort {
public:
    // The scene shown now, each frame before set_context() of the reader and before the host reads anything.
    // A change of scene leaves the old one first.
    void login(LoginDriver& driver);
    // hands: null while the map connection is down. character: see character_key().
    void game(Hands* hands, std::uint64_t map_moves, std::string character);
    // Before the login screens or the Online that was shown last go away.
    void leave();

    [[nodiscard]] SnapshotReader& reader() { return reader_; }
    [[nodiscard]] const SnapshotReader& reader() const { return reader_; }
    [[nodiscard]] ActionRunner& runner() { return runner_; }

    [[nodiscard]] std::vector<std::string> sections() const override { return SnapshotReader::sections(); }
    [[nodiscard]] std::vector<std::string> actions() const override;
    [[nodiscard]] std::vector<std::string> queries() const override { return SnapshotReader::queries(); }
    [[nodiscard]] std::uint64_t session_serial() const override { return serials_.session(); }
    [[nodiscard]] std::uint64_t map_serial() const override { return serials_.map(); }
    [[nodiscard]] std::string character_key() const override { return character_; }
    [[nodiscard]] std::optional<Section> section(const std::string& name) override { return reader_.section(name); }
    [[nodiscard]] std::vector<GameEvent> take_events() override { return reader_.take_events(); }
    [[nodiscard]] Started check(const Action& action) override { return runner_.check(action); }
    [[nodiscard]] Started start(const Action& action) override { return runner_.start(action); }
    [[nodiscard]] Polled poll(const Action& action) override { return runner_.poll(action); }
    bool cancel(const Action& action) override { return runner_.cancel(action); }
    void stop_automation(bool close_windows) override { runner_.stop_automation(close_windows); }
    [[nodiscard]] Price price_of(const Action& action) override { return runner_.price_of(action); }
    [[nodiscard]] std::int64_t zeny() const override { return hands_ ? hands_->hero().zeny : 0; }
    [[nodiscard]] Json query(const std::string& method, const Json& params, std::string& error) override {
        return reader_.query(method, params, error);
    }
    [[nodiscard]] Json login_call(const std::string& method, const Json& params, std::string& error) override;

private:
    SnapshotReader reader_;
    ActionRunner runner_;
    SceneSerials serials_;
    LoginDriver* driver_ = nullptr;
    Hands* hands_ = nullptr;
    std::string character_;
};

} // namespace client::game_api

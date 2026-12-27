// game_api: when a session or a map is a new one (GamePort::session_serial, map_serial). Pure logic.
#pragma once

#include <cstdint>

namespace client::game_api {

class SceneSerials {
public:
    enum class Scene { none, login, game };

    // Each frame of the login screens.
    void login() { enter(Scene::login, 0); }
    // Each frame of the game; moves: Online::map_moves, one more for every ZC_NPCACK_MAPMOVE, also onto the
    // map the character is on already (what was in sight is gone either way).
    void game(std::uint64_t moves) { enter(Scene::game, moves); }
    // The login screens closed, or the map connection's object goes away: whatever comes next is new, also
    // when it is the same scene again (a reconnect).
    void leave() { scene_ = Scene::none; }

    [[nodiscard]] Scene scene() const { return scene_; }
    [[nodiscard]] std::uint64_t session() const { return session_; }
    [[nodiscard]] std::uint64_t map() const { return map_; }

private:
    void enter(Scene scene, std::uint64_t moves) {
        if (scene != scene_) ++session_, ++map_;
        else if (moves != moves_) ++map_;
        scene_ = scene, moves_ = moves;
    }

    Scene scene_ = Scene::none;
    std::uint64_t session_ = 0, map_ = 0, moves_ = 0; // map_ never falls back, so an old value is never right again
};

} // namespace client::game_api

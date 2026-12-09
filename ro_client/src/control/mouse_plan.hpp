#pragma once
// The control interface's mouse actions (input kinds click / down / up /
// move / wheel) as a list of steps, before they become SDL events
// (ClientApp::control_input, client_control.cpp). No SDL here so the order,
// the relative motion and the button choice are unit-tested
// (ro_client/tests/mouse_plan_test.cpp).
//
// Why each step is there:
// - motion first, with xrel/yrel from the previous control cursor: the
//   right-drag camera turn reads event.motion.xrel (client_events.cpp
//   SDL_EVENT_MOUSE_MOTION, `rotating`), so a motion without the relative
//   part would not turn the camera.
// - mods around the action: SDL_PushEvent does not change the keyboard
//   state, and the camera reads SDL_GetModState() (Shift + right drag tilts,
//   Shift + wheel tilts, Shift / Ctrl + right double click resets;
//   camera_tilt.hpp). A `mods` step sets the state while the following
//   events are handled and the closing one puts the old state back.
// Button numbers are SDL's (SDL_mouse.h: LEFT 1, MIDDLE 2, RIGHT 3).

#include <array>
#include <cstdint>
#include <optional>
#include <string_view>
#include <vector>

namespace control_mouse {

enum class Button : std::uint8_t { left = 1, middle = 2, right = 3 };

// "left", "right", "middle"; an empty string (field not given) is left.
[[nodiscard]] inline std::optional<Button> parse_button(std::string_view name) {
    if (name.empty() || name == "left") return Button::left;
    if (name == "right") return Button::right;
    if (name == "middle") return Button::middle;
    return std::nullopt;
}

enum Mod : unsigned { shift = 1, ctrl = 2, alt = 4 };

[[nodiscard]] inline std::optional<unsigned> parse_mod(std::string_view name) {
    if (name == "shift") return shift;
    if (name == "ctrl") return ctrl;
    if (name == "alt") return alt;
    return std::nullopt;
}

struct Step {
    enum class Kind { set_mods, restore_mods, motion, down, up, wheel } kind;
    float x = 0, y = 0;       // motion, down, up, wheel
    float xrel = 0, yrel = 0; // motion
    Button button = Button::left;
    int clicks = 1;   // down
    float dy = 0;     // wheel
    unsigned mods = 0; // set_mods
};

struct Action {
    std::string_view kind; // click, down, up, move, wheel
    std::array<float, 2> at{};
    Button button = Button::left;
    int clicks = 1;   // click and down: 1 or 2 (a double click)
    float dy = 1;     // wheel
    unsigned mods = 0;
};

// The steps of one action. `cursor` is where the previous control motion
// left the mouse; it moves to `at` (a wheel does not move it, as before).
[[nodiscard]] inline std::vector<Step> plan(const Action& a, std::array<float, 2>& cursor) {
    std::vector<Step> out;
    if (a.mods) out.push_back({Step::Kind::set_mods, 0, 0, 0, 0, Button::left, 1, 0, a.mods});
    if (a.kind == "wheel") {
        out.push_back({Step::Kind::wheel, a.at[0], a.at[1], 0, 0, Button::left, 1, a.dy, 0});
    } else {
        // The cursor goes there first (hover state, drag deltas).
        out.push_back({Step::Kind::motion, a.at[0], a.at[1], a.at[0] - cursor[0], a.at[1] - cursor[1]});
        cursor = a.at;
        const int clicks = a.clicks < 1 ? 1 : a.clicks > 2 ? 2 : a.clicks;
        if (a.kind == "click" || a.kind == "down") out.push_back({Step::Kind::down, a.at[0], a.at[1], 0, 0, a.button, clicks});
        // The release always says one click, as push_release (world.cpp).
        if (a.kind == "click" || a.kind == "up") out.push_back({Step::Kind::up, a.at[0], a.at[1], 0, 0, a.button, 1});
    }
    if (a.mods) out.push_back({Step::Kind::restore_mods});
    return out;
}

} // namespace control_mouse

#pragma once

#include "ro/sprite.hpp"
#include "ro/sprite_raster.hpp"

#include <SDL3/SDL_events.h>

#include <array>
#include <cstddef>
#include <cstdint>
#include <optional>
#include <string>
#include <vector>

namespace ro {
class Vfs;
}

// cursor: the game's own animated mouse cursor, after roBrowserLegacy
// src/UI/CursorManager.js (data/sprite/cursors.spr / cursors.act), switched
// where roBrowser calls Cursor.setType (EntityControl.js, MapControl.js,
// MapRenderer.js, UI/GUI/MouseMode.js, SkillTargetSelection.js). The system
// cursor is hidden over the window and this one is drawn over everything
// (docs/9-archive/94-client-features/cursor.md).
namespace game_cursor {

// CursorManager.js Cursor.ACTION: action numbers in cursors.act.
enum Type : int {
    DEFAULT = 0,
    TALK = 1,
    CLICK = 2,
    LOCK = 3,
    ROTATE = 4,
    ATTACK = 5,
    WARP = 7,
    PICK = 9,
    TARGET = 10,
    NOWALK = 13,
};

// CursorManager.js ActionInformations: where the frame is drawn on its 50 x 50
// canvas (drawX, drawY), the canvas point that sits on the mouse (startX,
// startY) and the frame delay factor. Types without a row use DEFAULT's.
struct Info {
    int draw_x, draw_y, start_x, start_y;
    double delay_mult;
};
[[nodiscard]] Info info(int type);
[[nodiscard]] bool has_info(int type); // a row of its own

// CursorManager.js bindMouseEvents: .cursor { width: 50px; height: 50px; overflow: hidden }.
inline constexpr int canvas_size = 50;

// SpriteRenderer.js RenderCanvas2D: a layer's centre on the canvas,
// (drawX + pos.x) | 0, (drawY + pos.y - 0.5 * 35) | 0 (JS "| 0" truncates).
[[nodiscard]] std::array<int, 2> layer_centre(int type, ro::Point position);

// Cursor.render: the canvas's top-left corner for a mouse at (x, y), in
// logical pixels: translate(-startX px, -startY px).
[[nodiscard]] std::array<float, 2> canvas_origin(int type, float mouse_x, float mouse_y);
// The same corner in real pixels when the interface is drawn at scale
// (dpi-scale; roBrowser has none: this project's choice, cursor.md).
[[nodiscard]] std::array<float, 2> canvas_origin_pixels(int type, float mouse_x, float mouse_y, float scale);

// Cursor.setType / Cursor.render timing.
class State {
public:
    bool freeze = false; // Cursor.freeze: setType does nothing (skill target)

    // setType(type, norepeat, animation): with an animation the frame stays
    // on it; otherwise it plays from 0 (once when norepeat, else looping).
    void set_type(int type, double now_ms, bool norepeat = false, std::optional<int> animation = std::nullopt);
    [[nodiscard]] int type() const { return type_; }
    // Cursor.render: the frame of an action with `frames` frames and the ACT
    // delay act_delay_ms (Action.js: interval * 25), times delayMult.
    [[nodiscard]] std::size_t frame(double now_ms, std::size_t frames, double act_delay_ms) const;
    [[nodiscard]] bool playing() const { return play_; }

private:
    int type_ = DEFAULT;
    double tick_ = 0;
    bool norepeat_ = false;
    int animation_ = 0;
    bool play_ = true;
};

// What is under the mouse in the world (EntityControl.js onMouseOver types).
enum class Over { none, pet, player, monster, npc, warp, item };

// One frame's view of the mouse, built after everything is drawn.
struct Scene {
    bool ui = false;           // over a drawn window (MouseMode.js STOP)
    bool ui_clickable = false; // over a button, field or link of one (CLICKABLE_SELECTOR)
    Over over = Over::none;
    std::uint32_t over_id = 0;
    bool self = false;           // the unit under the mouse is the hero (Session.Entity)
    bool shift = false;          // KEYS.SHIFT (players then take the attack cursor)
    bool attackable = false;     // clientfix D: canAttackEntity() for the player under the mouse (pvp_target.hpp)
    bool npc_dialog = false;     // NpcBox open: NPCs do not show the talk cursor
    bool rotating = false;       // Camera.action.active
    bool aiming = false;         // SkillTargetSelection open
    std::optional<bool> ground;  // the mouse ray hit a cell: walkable or not
    std::string map;             // MapRenderer.setMap resets the cursor
};

// The calls to Cursor.setType in roBrowserLegacy, driven by per-frame scenes
// and the mouse buttons.
class Controller {
public:
    void update(State& state, const Scene& scene, double now_ms);
    // Mouse buttons; scene is the last one given to update (what the button hit).
    void left_down(State& state, const Scene& scene, double now_ms);
    void left_up(State& state, const Scene& scene, double now_ms);

private:
    void over_entity(State& state, const Scene& scene, double now_ms);
    void out_entity(State& state, const Scene& scene, double now_ms);
    bool started_ = false;
    bool ui_ = false;
    bool hovering_ = false; // CursorManager.js _hasClickableHover
    int restore_ = DEFAULT; // _restoreType
    Over over_ = Over::none;
    std::uint32_t over_id_ = 0;
    bool shift_ = false;
    bool scene_self_ = false;
    bool attackable_ = false; // clientfix D
    bool rotating_ = false;
    bool aiming_ = false;
    std::string map_;
};

// The frames of cursors.act drawn the way preCompiledAnimations does: each
// on a 50 x 50 canvas, origin (startX, startY) so drawing at the mouse puts
// the hot spot on it.
class Frames {
public:
    void build(const ro::Sprite& sprite, const ro::Animation& animation);
    bool load(const ro::Vfs& files); // data/sprite/cursors.spr / .act
    [[nodiscard]] bool loaded() const { return !actions_.empty(); }
    [[nodiscard]] std::size_t actions() const { return actions_.size(); }
    [[nodiscard]] std::size_t frames(int type) const;
    [[nodiscard]] double delay_ms(int type) const; // ACT delay (interval * 25)
    // Cursor.render: an action missing from the file falls back to DEFAULT.
    [[nodiscard]] const ro::RasterImage* image(const State& state, double now_ms) const;
    [[nodiscard]] const ro::RasterImage* image_at(int type, std::size_t frame) const;

private:
    std::vector<std::vector<ro::RasterImage>> actions_;
    std::vector<double> delays_;
};

// What the mouse is over among the drawn windows, collected while they are
// drawn (MapRenderer::draw_overlay and the login screen call note()).
namespace probe {
struct Hit {
    bool ui = false;
    bool clickable = false;
};
// Starts collecting for a mouse at (x, y), logical pixels.
void begin(float x, float y);
// begin() unless collecting already.
void ensure(float x, float y);
// Stops collecting and returns what was under the mouse.
Hit end();
// An image drawn with its top-left corner at (left, top): the mouse is over
// it when it is over one of its non-transparent pixels. clickable: the mouse
// is over a button of it (when the caller knows).
void note(const ro::RasterImage& image, float left, float top, bool clickable = false);
// Set by game_cursor_ui.cpp: whether the mouse at (x, y) is over a button of
// the window whose image this is (ui::Panel hot areas).
inline bool (*panel_clickable)(const ro::RasterImage& image, float x, float y) = nullptr;
// ui-finish: panel_clickable for the collected mouse, asked when the image is
// handed out (window_stack.hpp keeps it and draws it later).
[[nodiscard]] bool clickable_now(const ro::RasterImage& image);
} // namespace probe

// Everything together for one window loop.
class Runtime {
public:
    State state;
    Controller controller;
    Frames frames;
    bool enabled = true; // GraphicsOption "cursor" (Graphics.js cursor)
    bool inside = false; // the mouse is in the window

    // Loads the sprite once; hides the system cursor while the game one is shown.
    void apply(const ro::Vfs* files);
    // Window enter / leave and the buttons (event already in logical pixels).
    void event(const SDL_Event& event, double now_ms);
    void frame(const Scene& scene, double now_ms);
    // The image to draw at the mouse, or nothing (off, outside, not loaded).
    [[nodiscard]] const ro::RasterImage* image(double now_ms) const;
    [[nodiscard]] bool shown() const { return enabled && frames.loaded(); }

private:
    Scene last_;
    bool tried_ = false;
    bool test_pointer_ = false; // the last move was pushed by a test
    int hidden_ = -1;
};

} // namespace game_cursor

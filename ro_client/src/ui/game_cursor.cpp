#include "ui/game_cursor.hpp"

#include "ro/grf.hpp"

#include <SDL3/SDL_mouse.h>

#include <algorithm>
#include <cmath>
#include <iostream>

namespace game_cursor {

namespace {

// CursorManager.js ActionInformations (drawX, drawY, startX, startY, delayMult).
struct Row {
    int type;
    Info info;
};
constexpr Row rows[] = {
    {DEFAULT, {1, 19, 0, 0, 2.0}},  {TALK, {20, 40, 20, 20, 1.0}},   {WARP, {10, 32, 0, 0, 1.0}},
    {ROTATE, {18, 26, 10, 0, 1.0}}, {PICK, {20, 40, 15, 15, 1.0}},   {TARGET, {20, 50, 20, 28, 0.5}},
    {NOWALK, {13, 25, 14, 6, 1.0}},
};

} // namespace

Info info(int type) {
    for (const auto& row : rows) {
        if (row.type == type) return row.info;
    }
    return rows[0].info; // ActionInformations[type] || ActionInformations[DEFAULT]
}

bool has_info(int type) {
    return std::ranges::any_of(rows, [type](const Row& row) { return row.type == type; });
}

std::array<int, 2> layer_centre(int type, ro::Point position) {
    const auto i = info(type);
    // SpriteRenderer.js RenderCanvas2D: _x = _pos[0] + offset[0],
    // _y = _pos[1] + offset[1] - 0.5 * 35, then translate(_x | 0, _y | 0).
    const double x = double(i.draw_x) + position.x;
    const double y = double(i.draw_y) + position.y - 0.5 * 35;
    return {int(std::trunc(x)), int(std::trunc(y))};
}

std::array<float, 2> canvas_origin(int type, float mouse_x, float mouse_y) {
    const auto i = info(type);
    return {mouse_x - float(i.start_x), mouse_y - float(i.start_y)};
}

std::array<float, 2> canvas_origin_pixels(int type, float mouse_x, float mouse_y, float scale) {
    const auto at = canvas_origin(type, mouse_x, mouse_y);
    // MapRenderer::draw_overlay rounds the corner to a whole real pixel.
    return {std::round(at[0] * scale), std::round(at[1] * scale)};
}

// --- State ---------------------------------------------------------------

void State::set_type(int type, double now_ms, bool norepeat, std::optional<int> animation) {
    if (freeze) return; // Cursor.setType: if (Cursor.freeze) return
    type_ = type;
    tick_ = now_ms;
    norepeat_ = norepeat;
    if (animation) {
        animation_ = *animation;
        play_ = false;
    } else {
        animation_ = 0;
        play_ = true;
    }
}

std::size_t State::frame(double now_ms, std::size_t frames, double act_delay_ms) const {
    if (frames == 0) return 0;
    if (!play_) return std::size_t(std::clamp(animation_, 0, int(frames) - 1));
    // Cursor.render: delay = action.delay * info.delayMult;
    // frame = floor((tick - _tick) / delay); norepeat stops on the last one.
    const double delay = act_delay_ms * info(type_).delay_mult;
    const double elapsed = std::max(0.0, now_ms - tick_);
    const auto frame = delay > 0 ? std::size_t(std::floor(elapsed / delay)) : 0;
    return norepeat_ ? std::min(frame, frames - 1) : frame % frames;
}

// --- Controller ----------------------------------------------------------

void Controller::out_entity(State& state, const Scene& scene, double now_ms) {
    // EntityControl.js onMouseOut.
    state.set_type(scene.rotating ? ROTATE : DEFAULT, now_ms);
}

void Controller::over_entity(State& state, const Scene& scene, double now_ms) {
    // EntityControl.js onMouseOver.
    switch (scene.over) {
    case Over::pet:
        if (!scene.rotating) state.set_type(DEFAULT, now_ms);
        break;
    case Over::player:
        // Shift (or /noshift) on someone else: the attack cursor; otherwise
        // canAttackEntity() (clientfix D: PvP / GvG map flags, party and
        // guild, pvp_target.hpp) picks ATTACK or DEFAULT.
        if (scene.shift && !scene_self_) {
            if (!scene.rotating) state.set_type(ATTACK, now_ms);
            break;
        }
        state.set_type(scene.attackable && !scene_self_ ? ATTACK : DEFAULT, now_ms);
        break;
    case Over::monster: state.set_type(ATTACK, now_ms); break;
    case Over::npc:
        if (!scene.npc_dialog) state.set_type(TALK, now_ms, true); // check if already talk to NPC
        break;
    case Over::warp: state.set_type(WARP, now_ms); break;
    case Over::item: state.set_type(PICK, now_ms, true, 0); break;
    case Over::none: break;
    }
}

void Controller::update(State& state, const Scene& scene, double now_ms) {
    if (!started_) {
        started_ = true;
        map_ = scene.map;
    }
    // MapRenderer.js setMap / onLoad: Cursor.setType(DEFAULT) on a new map.
    if (scene.map != map_) {
        map_ = scene.map;
        over_ = Over::none;
        over_id_ = 0;
        state.set_type(DEFAULT, now_ms);
    }
    // SkillTargetSelection.js set: setType(TARGET); freeze = true.
    // onRemove: freeze = false; setType(DEFAULT).
    if (scene.aiming != aiming_) {
        aiming_ = scene.aiming;
        if (aiming_) {
            state.set_type(TARGET, now_ms);
            state.freeze = true;
        } else {
            state.freeze = false;
            state.set_type(DEFAULT, now_ms);
        }
    }
    // MapControl.js onMouseDown (right button on the map): setType(ROTATE);
    // onMouseUp / onMouseUpCapture (right button): setType(DEFAULT).
    if (scene.rotating != rotating_) {
        rotating_ = scene.rotating;
        state.set_type(rotating_ ? ROTATE : DEFAULT, now_ms);
    }
    // MouseMode.js setupMouseMode (STOP): entering a window sets DEFAULT and
    // drops the unit under the mouse (setOverEntity(null) -> onMouseOut).
    if (scene.ui && !ui_) {
        ui_ = true;
        state.set_type(DEFAULT, now_ms);
        if (over_ != Over::none) {
            scene_self_ = false;
            out_entity(state, scene, now_ms);
        }
        over_ = Over::none;
        over_id_ = 0;
    } else if (!scene.ui && ui_) {
        ui_ = false;
    }
    // CursorManager.js bindMouseEvents / MouseMode.js setupShadowCursorEvents:
    // over a clickable the cursor is CLICK; leaving it restores the old type.
    if (scene.ui_clickable) {
        if (!hovering_) {
            restore_ = state.type();
            hovering_ = true;
        }
        if (state.type() != CLICK) state.set_type(CLICK, now_ms);
    } else if (hovering_) {
        hovering_ = false;
        state.set_type(restore_, now_ms);
    }
    if (scene.ui) return; // Mouse.intersect is false over a window: no picking
    // EntityManager.js setOverEntity: the same unit (and Shift unchanged) does nothing.
    const bool same = scene.over == over_ && scene.over_id == over_id_;
    if (!same || scene.shift != shift_ || scene.attackable != attackable_) {
        shift_ = scene.shift;
        attackable_ = scene.attackable; // clientfix D: a map flag change while over a player
        if (!same || over_ != Over::none) {
            if (over_ != Over::none) out_entity(state, scene, now_ms);
            over_ = scene.over;
            over_id_ = scene.over_id;
            scene_self_ = scene.self;
            if (over_ != Over::none) over_entity(state, scene, now_ms);
        }
    }
    // MapRenderer.js onRender (PACKETVER >= 20200101): DEFAULT <-> NOWALK on
    // the cell under the mouse.
    if (scene.ground) {
        if (state.type() == NOWALK && *scene.ground) state.set_type(DEFAULT, now_ms, false);
        if (state.type() == DEFAULT && !*scene.ground) state.set_type(NOWALK, now_ms, false);
    }
}

void Controller::left_down(State& state, const Scene& scene, double now_ms) {
    // CursorManager.js / MouseMode.js mousedown on a clickable: CLICK frame 1, held.
    if (scene.ui_clickable) {
        if (!hovering_) {
            restore_ = state.type();
            hovering_ = true;
        }
        state.set_type(CLICK, now_ms, true, 1);
        return;
    }
    if (scene.ui) return;
    // EntityControl.js onMouseDown: an item shows PICK frame 2; talking to an
    // NPC puts the cursor back to DEFAULT.
    if (scene.over == Over::item) state.set_type(PICK, now_ms, true, 2);
    else if (scene.over == Over::npc && !scene.npc_dialog) state.set_type(DEFAULT, now_ms);
}

void Controller::left_up(State& state, const Scene& scene, double now_ms) {
    // CursorManager.js mouseup: still on a clickable -> setCursorClick(false, 0)
    // (CLICK unless already CLICK); elsewhere the saved type comes back.
    if (scene.ui_clickable) {
        if (state.type() != CLICK) state.set_type(CLICK, now_ms);
        return;
    }
    if (hovering_) {
        hovering_ = false;
        state.set_type(restore_, now_ms);
    }
}

// --- Frames --------------------------------------------------------------

void Frames::build(const ro::Sprite& sprite, const ro::Animation& animation) {
    actions_.clear();
    delays_.clear();
    for (std::size_t a = 0; a < animation.actions.size(); ++a) {
        const auto& action = animation.actions[a];
        const int type = int(a);
        const auto i = info(type);
        std::vector<ro::RasterImage> images;
        for (const auto& frame : action.frames) {
            // preCompiledAnimations: bind2DContext(ctx, drawX, drawY), then
            // every layer of the frame on a cleared 50 x 50 canvas.
            std::vector<ro::DrawCommand> commands;
            for (const auto& layer : frame.layers) {
                const auto centre = layer_centre(type, layer.position);
                commands.push_back({0, layer, centre[0], centre[1]});
            }
            const auto drawn = ro::rasterize(commands, [&](std::uint32_t) { return &sprite; });
            ro::RasterImage out;
            out.image.width = out.image.height = canvas_size;
            out.image.pixels.assign(std::size_t(canvas_size) * canvas_size, ro::Rgba{0, 0, 0, 0});
            // drawn's (0, 0) is canvas (0, 0); copy what falls on the canvas.
            for (unsigned y = 0; y < drawn.image.height; ++y) {
                const int cy = int(y) - drawn.origin_y;
                if (cy < 0 || cy >= canvas_size) continue;
                for (unsigned x = 0; x < drawn.image.width; ++x) {
                    const int cx = int(x) - drawn.origin_x;
                    if (cx < 0 || cx >= canvas_size) continue;
                    out.image.pixels[std::size_t(cy) * canvas_size + std::size_t(cx)] =
                        drawn.image.pixels[std::size_t(y) * drawn.image.width + x];
                }
            }
            // Cursor.render: translate(-startX px, -startY px) from the mouse.
            out.origin_x = i.start_x;
            out.origin_y = i.start_y;
            images.push_back(std::move(out));
        }
        actions_.push_back(std::move(images));
        delays_.push_back(double(action.interval) * 25.0); // Action.js: readFloat() * 25
    }
}

bool Frames::load(const ro::Vfs& files) {
    const auto spr = files.read("data/sprite/cursors.spr");
    const auto act = files.read("data/sprite/cursors.act");
    if (!spr || !act) {
        std::cerr << "cursor: data/sprite/cursors.spr / .act not found\n";
        return false;
    }
    try {
        build(ro::read_spr(*spr), ro::read_act(*act));
    } catch (const std::exception& error) {
        std::cerr << "cursor: " << error.what() << '\n'; // Cursor::init() - message
        actions_.clear();
        return false;
    }
    return loaded();
}

std::size_t Frames::frames(int type) const {
    return type >= 0 && std::size_t(type) < actions_.size() ? actions_[std::size_t(type)].size() : 0;
}

double Frames::delay_ms(int type) const {
    return type >= 0 && std::size_t(type) < delays_.size() ? delays_[std::size_t(type)] : 0;
}

const ro::RasterImage* Frames::image_at(int type, std::size_t frame) const {
    if (type < 0 || std::size_t(type) >= actions_.size()) return nullptr;
    const auto& images = actions_[std::size_t(type)];
    return frame < images.size() ? &images[frame] : nullptr;
}

const ro::RasterImage* Frames::image(const State& state, double now_ms) const {
    // _action.actions[_type] || _action.actions[DEFAULT]
    int type = state.type();
    if (frames(type) == 0) type = DEFAULT;
    const auto count = frames(type);
    if (count == 0) return nullptr;
    return image_at(type, state.frame(now_ms, count, delay_ms(type)));
}

// --- probe ---------------------------------------------------------------

namespace probe {
namespace {
bool active = false;
float mouse_x = 0, mouse_y = 0;
Hit found;
} // namespace

void begin(float x, float y) {
    active = true;
    mouse_x = x;
    mouse_y = y;
    found = {};
}

void ensure(float x, float y) {
    if (!active) begin(x, y);
}

Hit end() {
    active = false;
    return found;
}

void note(const ro::RasterImage& image, float left, float top, bool clickable) {
    if (!active || !image.image.width || !image.image.height) return;
    const float dx = mouse_x - left, dy = mouse_y - top;
    if (dx < 0 || dy < 0 || dx >= float(image.image.width) || dy >= float(image.image.height)) return;
    const auto& pixel = image.image.pixels[std::size_t(dy) * image.image.width + std::size_t(dx)];
    if (pixel[3] == 0) return; // a transparent corner of a round window
    // Drawn later = on top: the last image under the mouse decides.
    found.ui = true;
    found.clickable = clickable || (panel_clickable && panel_clickable(image, mouse_x, mouse_y));
}

bool clickable_now(const ro::RasterImage& image) {
    return active && panel_clickable && panel_clickable(image, mouse_x, mouse_y);
}
} // namespace probe

// --- Runtime -------------------------------------------------------------

void Runtime::apply(const ro::Vfs* files) {
    if (enabled && !frames.loaded() && !tried_ && files) {
        tried_ = true;
        frames.load(*files);
    }
    // CursorManager.js: body.custom-cursor * { cursor: none } while the game
    // cursor is drawn; the system cursor otherwise (Graphics.cursor off).
    const int hide = shown() ? 1 : 0;
    if (hide != hidden_) {
        hidden_ = hide;
        if (hide) SDL_HideCursor();
        else {
            SDL_SetCursor(SDL_GetDefaultCursor());
            SDL_ShowCursor();
        }
    }
}

void Runtime::event(const SDL_Event& event, double now_ms) {
    switch (event.type) {
    case SDL_EVENT_WINDOW_MOUSE_ENTER: inside = true; break;
    case SDL_EVENT_WINDOW_MOUSE_LEAVE:
        // A test's own pointer (pushed events have no window) stays until the
        // real mouse moves over the window again.
        if (!test_pointer_) inside = false;
        break;
    case SDL_EVENT_MOUSE_MOTION:
        inside = true;
        test_pointer_ = event.motion.windowID == 0; // --ui-test / --walk-test moves
        break;
    case SDL_EVENT_MOUSE_BUTTON_DOWN:
        if (event.button.button == SDL_BUTTON_LEFT) controller.left_down(state, last_, now_ms);
        break;
    case SDL_EVENT_MOUSE_BUTTON_UP:
        if (event.button.button == SDL_BUTTON_LEFT) controller.left_up(state, last_, now_ms);
        break;
    default: break;
    }
}

void Runtime::frame(const Scene& scene, double now_ms) {
    last_ = scene;
    controller.update(state, scene, now_ms);
}

const ro::RasterImage* Runtime::image(double now_ms) const {
    if (!shown() || !inside) return nullptr;
    return frames.image(state, now_ms);
}

} // namespace game_cursor

// The hero, units, camera and map of ro_client and small helpers around them
// (moved out of main.cpp: refactor stage A).
#pragma once

#include "world/actor_motion.hpp"
#include "audio/bgm.hpp"
#include "render/map_renderer.hpp"
#include "render/math.hpp"
#include "app/mouse_walk.hpp"
#include "world/camera_matrices.hpp"
#include "world/damage_number.hpp"

#include "ro/appearance.hpp"
#include "ro/map_scene.hpp"
#include "ro/protocol.hpp"
#include "ro/sprite_raster.hpp"
#include "world/server_cells.hpp"

#include <array>
#include <cstdint>
#include <cmath>
#include <memory>
#include <numbers>
#include <optional>
#include <string>
#include <vector>

namespace client {

inline constexpr float cell_size = 5;
// roBrowserLegacy src/Renderer/SpriteRenderer.js scales sprites by size / 175 *
// 5 in a space where one GAT cell is one unit, so a sprite pixel is 1/35 cell.
inline constexpr float sprite_scale = cell_size / 35;
// docs/5-research/51-foundations/517-rebuild-with-ro-assets.md §3.4: vertical field of view 15 degrees.
inline constexpr float vertical_fov = 15;
// rathena default walk speed (DEFAULT_WALK_SPEED, ms per cell); diagonal steps
// cost MOVE_DIAGONAL_COST / MOVE_COST = 14 / 10 (rathena/src/map/path.hpp).
inline constexpr double walk_ms = 150;

// roBrowserLegacy src/Renderer/Entity/Entity.js lookTo: 0 south, then clockwise
// seen from above (1 south-west ... 7 south-east). dy is northward.
unsigned direction_of(int dx, int dy);

ro::GridPoint nearest_walkable(const ro::GatMap& map, ro::GridPoint centre);

struct Character {
    double x = 0, z = 0; // world position of the feet (cell centre when idle)
    ro::GridPoint cell{};
    std::vector<ro::GridPoint> path;
    std::size_t step = 0;
    double step_elapsed = 0, walked_cells = 0, idle_ms = 0;
    unsigned direction = 0;
    // sit-turn: the hero's head turn (rathena head_dir: 0 straight, 1 / 2
    // turned), set by look_to::toward; a walk straightens it
    // (roBrowserLegacy EntityWalk.js walkTo sets headDir = 0).
    unsigned head_direction = 0;
    double speed = walk_ms; // ms per straight cell (rathena status speed)
    // mouse-walk: the first segment of a walk taken over where the unit
    // stands (mouse_walk::lead); lead_ms < 0 when it starts at a cell centre.
    double lead_x = 0, lead_z = 0, lead_ms = -1;

    // A one-shot animation (attack, skill, hurt) and what follows it, or a
    // held one (death). Actions per body type follow roBrowserLegacy
    // src/Renderer/Entity/EntityAction.js: players attack 5, hurt 6, die 8;
    // monsters attack 2, hurt 3, die 4. The steps and their timing:
    // actor_motion.hpp (skill-motion); render_world.cpp draw_doll picks the
    // frame with each step's ACT clip.
    struct Act {
        std::vector<actor_motion::Step> steps;
        double elapsed = 0;
        bool dead = false; // the death action: kept by walk(), ends only on respawn / re-entry
    };
    std::optional<Act> act;
    void play(std::vector<actor_motion::Step> steps) {
        if (steps.empty()) return;
        act = Act{std::move(steps), 0, false};
        ++plays; // EntityAction.js setAction: sound.free() (skill-polish)
    }
    // One action played once at the ACT's own speed, holding its last frame
    // (setAction {play: true, repeat: false, next: false}).
    void play_once(std::size_t player_action, std::size_t other_action) {
        actor_motion::Step step;
        step.player_action = player_action, step.other_action = other_action;
        play({step});
    }
    // Entity.js remove(VT.DEAD): the death action once, then its last frame
    // (roBrowserLegacy repeats it for players; rustnarok and open-midgard
    // hold the last frame: 325-skill-motion.md).
    void die(std::size_t player_action, std::size_t other_action) {
        play_once(player_action, other_action);
        act->dead = true;
    }
    // skill-flow: hold an action's first frame for duration_ms (cast pose,
    // Entity.js onEntityCastSkill play: false), then stand.
    void pose(std::size_t player_action, std::size_t other_action, double duration_ms) {
        actor_motion::Step step;
        step.player_action = player_action, step.other_action = other_action;
        step.play = false;
        actor_motion::Step stand;
        stand.idle = true;
        stand.cut = duration_ms;
        play({step, stand});
    }
    // EntityAction.js setAction(IDLE / SIT): any one-shot (not death) ends.
    void stand_still() {
        if (act && !act->dead) act.reset();
    }
    unsigned plays = 0; // one-shots started; a new one may sound the same frame again
    [[nodiscard]] bool dead() const { return act && act->dead; }
    bool sitting = false; // players only (action 2, SIT)
    void face(ro::GridPoint target) {
        const int dx = int(target.x) - int(cell.x), dy = int(target.y) - int(cell.y);
        if (dx || dy) direction = direction_of(dx, dy);
    }

    void place(ro::GridPoint at) {
        cell = at;
        x = (at.x + 0.5) * cell_size;
        z = (at.y + 0.5) * cell_size;
    }
    [[nodiscard]] bool walking() const { return step + 1 < path.size(); }
    void walk(std::vector<ro::GridPoint> cells) {
        if (cells.size() < 2) return;
        stand_still();
        sitting = false;
        head_direction = 0;
        // Keep the in-between position when the new path starts at the
        // current cell; otherwise jump to the path's start. mouse-walk: the
        // first step then runs from that position (EntityWalk.js walkTo).
        const auto here = mouse_walk::cell_at(x, z, cell_size);
        if (cells.front() == here || cells.front() == cell) {
            const auto lead = mouse_walk::lead(x, z, cells[1], speed, cell_size);
            lead_x = lead.x, lead_z = lead.z, lead_ms = lead.ms;
            cell = cells.front();
        } else {
            place(cells.front());
            lead_ms = -1;
        }
        path = std::move(cells);
        step = 0;
        step_elapsed = 0;
    }
    void stop(ro::GridPoint at) {
        path.clear();
        step = 0;
        lead_ms = -1; // mouse-walk
        place(at);
    }

    // How long the step under way takes.
    [[nodiscard]] double step_ms() const {
        if (step == 0 && lead_ms >= 0) return lead_ms; // mouse-walk
        const auto from = path[step], to = path[step + 1];
        return from.x != to.x && from.y != to.y ? speed * 14 / 10 : speed;
    }
    // A hit that is not endured ends the walk, and the server says nothing of it (mouse_walk::halt_step).
    void halt() {
        if (!walking()) return;
        stop(path[mouse_walk::halt_step(step, step_elapsed, step_ms())]);
        ++halts;
    }
    unsigned halts = 0; // walks ended that way

    void update(double ms) {
        if (act) act->elapsed += ms;
        if (!walking()) {
            idle_ms += ms;
            return;
        }
        step_elapsed += ms;
        while (walking()) {
            const auto from = path[step], to = path[step + 1];
            const int dx = int(to.x) - int(from.x), dy = int(to.y) - int(from.y);
            direction = direction_of(dx, dy);
            const bool lead = step == 0 && lead_ms >= 0; // mouse-walk
            const double cost = step_ms();
            if (step_elapsed < cost) {
                const double t = step_elapsed / cost;
                const double from_x = lead ? lead_x : (from.x + 0.5) * cell_size;
                const double from_z = lead ? lead_z : (from.y + 0.5) * cell_size;
                x = from_x + ((to.x + 0.5) * cell_size - from_x) * t;
                z = from_z + ((to.y + 0.5) * cell_size - from_z) * t;
                walked_cells += ms / cost * ((dx && dy) ? std::numbers::sqrt2 : 1.0);
                return;
            }
            step_elapsed -= cost;
            lead_ms = -1;
            ++step;
            place(path[step]);
        }
        idle_ms = 0;
    }
};

struct Camera {
    float yaw, pitch, distance;
    Mat4 projection, view;

    // hd2d (camera_rig.hpp): the pitch, distance and field of view drawn
    // this frame. The user's yaw / pitch / distance above stay theirs; a
    // dialog close-up or a wider view only changes these.
    float view_pitch = 0, view_distance = 0, fov = vertical_fov;

    void update(Vec3 target, int width, int height) { update(target, width, height, pitch, distance, vertical_fov); }
    void update(Vec3 target, int width, int height, float drawn_pitch, float drawn_distance, float drawn_fov) {
        view_pitch = drawn_pitch, view_distance = drawn_distance, fov = drawn_fov;
        const auto matrices = camera_matrices(target, yaw, drawn_pitch, drawn_distance, drawn_fov, width, height);
        projection = matrices.projection, view = matrices.view;
    }
    // Direction added to the character's facing before choosing an ACT action:
    // facing the camera must give action direction 0.
    [[nodiscard]] unsigned act_direction() const {
        const int steps = int(std::lround(yaw / 45));
        return unsigned(((8 - steps) % 8 + 8) % 8);
    }
};

std::optional<ro::GridPoint> pick(const ro::GatMap& map, const Camera& camera, float mx, float my, int width, int height);

bool save_screenshot(const std::string& file, int width, int height);

// A unit in sight, from ZC_NOTIFY_STANDENTRY / NEWENTRY / MOVEENTRY.
struct Actor {
    ro::protocol::UnitEntry info;
    // The name as the server sent it (English from rathena) when info.name
    // shows twRO's Chinese name instead (twro_text.hpp).
    std::string server_name;
    // A script's own helper: its name is not written (invisible_units.hpp helper_name).
    bool helper = false;
    Character motion;
    // Players (and NPCs with a player body) get a full doll; NPCs, monsters,
    // homunculi and mercenaries a body-only doll from the actor table.
    std::shared_ptr<const ro::ResolvedAppearance> doll;
    bool player_body = false;
    double remove_in_ms = -1; // dying: removed when this runs out
    // skill-motion: the fade's length (Entity.js remove_delay; alpha
    // remove_in_ms / remove_delay_ms while it runs out), and a death waiting
    // for its killing hit (Entity.js _deathSyncTick + C_DEATH_SYNC_OFFSET).
    double remove_delay_ms = 0;
    bool dying = false;
};

// An item lying on the ground. spot holds its world position (inside the
// cell by sub_x / sub_y twelfths) so it can be drawn like a unit.
struct FloorItem {
    ro::protocol::GroundItem info;
    Character spot;
    std::shared_ptr<const ro::ResolvedAppearance> doll;
    std::string name; // filled in by the caller from the item table
};

// A damage number or "Miss" rising above a unit.
// A skill effect to play (an EffectTable ID or name) on a unit, or on a
// cell when unit is 0.
struct EffectEvent {
    std::string id;
    std::uint32_t unit = 0;
    ro::GridPoint cell{};
    std::uint32_t skill_unit = 0; // a ground skill unit: loop until it is gone
    std::uint32_t other = 0;      // EffectManager otherAID
    // Endless: loop on owner while it is in sight (and, with status, while
    // that status is on it).
    bool endless = false;
    std::uint32_t owner = 0, status = 0;
    int hits = 1; // the damage packet's hit count (BoltRain: one bolt a hit)
    double duration_ms = 0; // EF_Init_Par duration (LockOnTarget: the cast time)
    std::uint16_t skill = 0; // EF_Init_Par skillId (MagicTarget, effect 513)
    // A point in world x / z instead of unit or cell (AREA_SPAWN's drops).
    std::optional<std::array<float, 2>> spot;
    // World height of the effect instead of the ground's (RSW effect objects).
    std::optional<float> height;
    std::uint32_t map_effect = 0; // an RSW effect object: its index + 1 (map_effects.hpp)
    float scale = 1; // STR size (AREA_SPAWN scaleRange; StrEffect.js this.scale)
    // The cell an effect on a unit is thrown at, when there is no other
    // unit (rustnarok events.rs GroundSkill: Cold Slower's aim).
    std::optional<ro::GridPoint> aim;
};

struct Popup {
    std::uint32_t target;
    std::string text;
    ro::Rgba color;
    double age_ms = 0;
    double life_ms = 1200;
    // A number of the game's own pictures (damage_number.hpp), not a line of
    // text: what it is, its amount and which way it drifts.
    std::optional<damage_number::Kind> number;
    std::int64_t amount = 0;
    std::array<float, 2> drift{1, 1};
    std::optional<std::array<float, 3>> feet; // where its unit was last seen
};

// A plain coloured pillar for units whose sprite is missing from the
// appearance table (or with no table at all).
ro::RasterImage marker(ro::Rgba color);

std::string map_stem(std::string name);

ro::GridPoint grid(ro::protocol::Cell cell);

struct World {
    ServerCells cells; // loaded once, for every map entered
    std::string name;
    std::unique_ptr<ro::MapScene> map;
    std::unique_ptr<MapRenderer> renderer;
};

ro::MapScene load_scene(const ro::Vfs& files, const std::string& name);

// Needs the GL context.
void enter(World& world, const ro::Vfs& files, const std::string& name);

// Background music (bgm.hpp): the map table from the GRFs, the music from
// --bgm-dir or the installed client's BGM folder; Preferences/Audio.js
// BGM.volume defaults to 0.5.
std::unique_ptr<Bgm> make_bgm(std::string dir, const ro::Vfs& files, std::uint32_t device, bool trace);

bool is_player_body(const ro::AppearanceDb& db, std::uint32_t job);

// A synthetic left button release, to finish a drag in the --*-test options.
void push_release(std::array<float, 2> at);

// A synthetic left click at a screen point, for the --*-test options.
void push_click(std::array<float, 2> at, int clicks);

// `option` (ZC_STATE_CHANGE) and `all_riding` (status 613) pick the mounted
// or outfit body (mount_body.hpp).
std::optional<ro::ResolvedAppearance> resolve_look(const ro::AppearanceDb& db, const ro::Vfs& files,
                                                   const ro::protocol::Look& look, const std::string& who,
                                                   std::uint32_t option = 0, bool all_riding = false);

} // namespace client

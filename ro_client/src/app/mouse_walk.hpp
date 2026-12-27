#pragma once

#include "render/math.hpp"

#include "ro/gat.hpp"

#include <cstdint>
#include <deque>
#include <fstream>
#include <functional>
#include <optional>
#include <string>

// mouse-walk (docs/9-archive/94-client-features/mouse-walk.md): walking with the mouse
// the way roBrowserLegacy does it.
namespace mouse_walk {

// roBrowserLegacy src/Engine/MapEngine.js onRequestWalk / walkIntervalProcess
// / onRequestStopWalk: a left press on the map asks to walk at once, then
// again every 500 ms towards the cell under the cursor while the button is
// held (Events.setTimeout(walkIntervalProcess, 500)); the release clears the
// timer. A tick closer than 200 ms to the last one is dropped, timer included
// ("setTimeout isn't accurate, so reduce the value").
class HoldWalk {
public:
    static constexpr double interval_ms = 500, guard_ms = 200;
    // The press: true when a move request should go out now.
    bool press(double now_ms);
    void release() { next_ms_ = -1; }
    // A hit ended the walk: held, the next tick comes as soon as the guard allows, not up to 500 ms later.
    // 推論 (not in roBrowser, which walks on to where the server is not).
    void hasten(double now_ms);
    // Each frame: true when the timer ran out and a move should go out now.
    bool due(double now_ms);
    [[nodiscard]] bool held() const { return next_ms_ >= 0; }
    [[nodiscard]] int ticks() const { return ticks_; }

private:
    bool fire(double now_ms);
    double next_ms_ = -1, last_ms_ = -1e12;
    int ticks_ = 0;
};

// MapEngine.js checkFreeCell(x, y, 9, dest): the first walkable cell with
// no unit on it, searched in growing squares around the cursor's cell, from
// the side away from the hero first. occupied may be empty (no unit check).
[[nodiscard]] std::optional<ro::GridPoint> free_cell(const ro::GatMap& map, ro::GridPoint hero, ro::GridPoint at,
                                                     int range,
                                                     const std::function<bool(ro::GridPoint)>& occupied = {});

// The cell one press or timer tick asks for: nothing when the cursor is off
// the ground or on the hero's own cell (walkIntervalProcess isWalkable /
// isCurrentPos); else checkFreeCell's cell (the cursor cell itself when none),
// cut to the cell max_steps along the client path, since rathena refuses paths
// over MAX_WALKPATH (rathena/src/map/path.hpp; the click code before
// mouse-walk did the same). Nothing when no path exists.
[[nodiscard]] std::optional<ro::GridPoint> walk_goal(const ro::GatMap& map, ro::GridPoint hero,
                                                     std::optional<ro::GridPoint> cursor,
                                                     const std::function<bool(ro::GridPoint)>& occupied = {},
                                                     std::size_t max_steps = 30);

// The cell a unit stands on: roBrowser keeps positions in cells with the
// centre at whole numbers and takes Math.round(position) (EntityWalk.js
// walkTo, MapEngine.js isCurrentPos); here the cell containing the point.
[[nodiscard]] ro::GridPoint cell_at(double x, double z, float cell_size);

// EntityWalk.js walkTo: a new path starts at the cell the unit stands on and
// its first segment runs from the unit's actual position to the path's
// second cell, taking (Euclidean distance in cells) * speed ms
// (CPathFinder::GetSecondNodeArrivalTime in its comment). Before mouse-walk
// a walk taken over mid-step restarted from the cell centre (a jump back).
struct Lead {
    double x, z, ms;
};
[[nodiscard]] Lead lead(double x, double z, ro::GridPoint next, double speed_ms, float cell_size);

// Where on its path a unit stops when a hit makes it flinch: the nearest cell centre. rathena stops it there without
// a packet, as the client is to do the same (unit.cpp unit_set_walkdelay, unit_stop_walking USW_MOVE_FULL_CELL: a step
// that is half done is finished; so by default, also with a flinch time of 0 or a hit just before; conf/battle/battle.conf damage_walk_delay: "Officially, when getting hit, you just
// get stopped on the nearest cell center"). One that goes on walking is resent its walk (MOVE_REFRESH_TIME).
[[nodiscard]] constexpr std::size_t halt_step(std::size_t step, double elapsed_ms, double step_ms) {
    return step + (elapsed_ms * 2 >= step_ms ? 1 : 0);
}

// The hero's own ZC_NOTIFY_PLAYERMOVE: rathena sends it (clif_walkok) at the
// moment the walk starts (unit_walktoxy_nextcell in rathena/src/map/unit.cpp),
// so when it arrives the walk is one network trip old. The latency
// fast-forward (EntityWalk.js computeWalkStartTick) is capped at half the
// shortest round trip seen: CZ_REQUEST_TIME pings and the time from our
// CZ_REQUEST_MOVE to its answer (that one also holds the server's wait for
// the cell boundary when already walking, so the shortest is kept).
// 推論 (not in roBrowser): roBrowser trusts Session.serverTick alone, which
// drifts between pongs when the two clocks run at different rates (measured
// here: docs/9-archive/94-client-features/mouse-walk.md §2).
class RoundTrip {
public:
    void observe(double ms) {
        if (ms > 0 && (best_ < 0 || ms < best_)) best_ = ms;
    }
    // 0 before any round trip is known (no fast-forward).
    [[nodiscard]] double skip_cap() const { return best_ < 0 ? 0 : best_ / 2; }

private:
    double best_ = -1;
};

// roBrowserLegacy src/Renderer/Camera.js update with Preferences.smooth
// (src/Preferences/Camera.js, on by default): every frame the camera moves
// lerp = min(dt * 0.006, 1) of the way to its target. Snaps on the first
// frame and on jumps over snap_cells (map change, teleport; 推論: roBrowser
// resets the camera when a map loads, Camera.init).
class CameraFollow {
public:
    static constexpr float snap_cells = 20;
    void set_smooth(bool on) { smooth_ = on; }
    [[nodiscard]] bool smooth() const { return smooth_; }
    // Moves towards target by dt_ms and returns the new position.
    Vec3 update(Vec3 target, double dt_ms, float cell_size);
    // The position without moving (the target until the first update).
    [[nodiscard]] Vec3 position(Vec3 target) const { return has_ ? at_ : target; }
    void reset() { has_ = false; }

private:
    bool smooth_ = true, has_ = false;
    Vec3 at_{};
};

// --walk-trace FILE: one line per frame with the frame time, the hero's
// world position and the camera's target, and a line per walk event, for
// measuring how smooth walking is (docs/9-archive/94-client-features/mouse-walk.md §2).
class WalkTrace {
public:
    bool open(const std::string& path);
    [[nodiscard]] bool active() const { return out_.is_open(); }
    void frame(double now_ms, double dt_ms, double hero_x, double hero_z, int cell_x, int cell_y, bool walking,
               Vec3 camera);
    void note(double now_ms, const std::string& text);

private:
    std::ofstream out_;
};
// The one trace of the run (packet handlers note walk events in it).
WalkTrace& trace();

// --walk-test "STEP;STEP;...": scripted mouse input on the map once it is
// ready. Steps: "down X,Y" (left press at window pixel X,Y), "move X,Y",
// "up", "click X,Y" (press and release), "wait MS", "quit".
class WalkTest {
public:
    void set_script(const std::string& script);
    [[nodiscard]] bool active() const { return !steps_.empty(); }
    struct Step {
        enum class Kind { none, down, move, up, click, quit } kind = Kind::none;
        float x = 0, y = 0;
    };
    // The next step due at now_ms (Kind::none when waiting).
    Step next(double now_ms);

private:
    std::deque<std::string> steps_;
    double at_ms_ = -1;
};

} // namespace mouse_walk

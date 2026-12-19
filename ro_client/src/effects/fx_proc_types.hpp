#pragma once

// fx-proc: the shapes the effects drawn in code hand to the renderer, and the
// interface every group of ported rustnarok-client prims implements
// (fx_prims/*.hpp). Logic only, no GL.
//
// Units: world units, 5 to a cell, Y up, x = cell x * 5, z = cell y * 5
// (rustnarok's world frame is the same: src/world.rs CELL = 5).

#include "effects/body_glow.hpp"
#include "render/math.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <optional>
#include <random>
#include <string>
#include <vector>

namespace fx_proc {

// rustnarok-client src/fx/prims.rs TICK.
inline constexpr double tick_ms = 16;

// prims.rs passes: ticks run by now from a start, the first one included
// (0 before the start).
[[nodiscard]] std::uint32_t passes(double start_ms, double now_ms);

// One textured shape in the world, one colour (walls.rs Wall): x, y, z, u, v
// per corner, three a triangle. Depth tested, no depth writes.
struct Mesh {
    std::string texture; // "data/texture/..." path in the GRF
    std::vector<std::array<float, 5>> corners;
    std::array<float, 4> color{1, 1, 1, 1};
    bool additive = false;
    // fx-rest: drawn after the rest with no depth test (rustnarok's
    // top_meshes, src/fx/effects.rs line 6518: seen through units and ground).
    bool on_top = false;
    // fx-rest: one colour per corner (times `color`), when rustnarok tints
    // each vertex (MeshVertex tint); empty: `color` alone.
    std::vector<std::array<float, 4>> colors;
};

// A camera-facing quad at `at` (world). Without `corners` it is soul.rs's
// upright square of half-side `half` x 7 px (sprite_scale applied by the
// drawer). With `corners` they are the eye-space offsets in world units
// (x right, y up) of the texture's (0,0), (1,0), (0,1), (1,1) corners.
struct Square {
    std::string texture;
    Vec3 at{};
    float half = 0;
    std::array<float, 4> color{1, 1, 1, 1};
    bool additive = false;
    std::optional<std::array<std::array<float, 2>, 4>> corners;
    bool on_top = false; // fx-rest: over everything, no depth test (effects.rs quads' last field)
};

// One frame of an SPR/ACT effect sprite drawn at a point (rustnarok
// SpriteSet): "data/sprite/..." path without extension, action, frame.
struct SpriteDraw {
    std::string sprite;
    int action = 0;
    int frame = 0;
    Vec3 at{};
    float scale = 1;
    std::array<float, 4> color{1, 1, 1, 1};
    bool additive = false;
    // fx-rest: rustnarok's options for its sprite quads (effects.rs lines
    // 7100-7230): turned about the middle (degrees, added to each layer's
    // own turn), grown by this many sprite pixels on every side (the blasts'
    // 4 px halo, the crowds' 1 px outline), the colour in place of the ACT
    // layers' own (`plain`), mirrored left to right, and over everything.
    float angle = 0;
    float grow = 0;
    bool plain = false;
    bool mirrored = false;
    bool on_top = false;
};

// A unit's feet now (nullopt: gone).
using PositionOf = std::function<std::optional<Vec3>(std::uint32_t)>;

struct Start {
    int id = 0;
    std::uint32_t unit = 0; // the unit it plays on (0: none, at `at`)
    Vec3 at{};              // the unit's feet or the cell, world units
    double now_ms = 0;
    float facing = 0;       // the unit's facing in degrees (actor.rs rot_of: 0 south, turning west)
    std::optional<Vec3> target; // the target's feet, when the effect has one
    // fx-rest: the status (EFST) that started it (rustnarok Target::Status),
    // 0 when a skill or a packet did; status_test offline.
    std::uint32_t status = 0;
    // fx-rest: the frame count of an effect sprite's action ("data/sprite/..."
    // path without extension; 0 when it does not load), for the cards that end
    // with their animation (rustnarok world_fx.rs End::Stop).
    std::function<int(const std::string&, int)> frames;
};

// fx-rest: the status --effect-test and --effect-sweep give offline starts,
// so that the effects rustnarok plays only for a status (744 CLOAKING) show.
inline constexpr std::uint32_t status_test = 0xffff;

// What one frame of the effects drawn in code needs.
struct Frame {
    double now_ms = 0;
    const PositionOf* position_of = nullptr;
    std::array<float, 2> right{1, 0}; // the camera's right on the ground (x, z), normalised
    float yaw = 0;                    // the camera's yaw in degrees (rustnarok's self.yaw)
};

// A group of ported prims (one rustnarok prims/*.rs file or a few effects).
class Prim {
public:
    virtual ~Prim() = default;
    // Whether the group draws this effect ID.
    [[nodiscard]] virtual bool handles(int id) const = 0;
    // rand(n): 0 to n - 1, as rustnarok's pick(0, n - 1).
    virtual void start(const Start& start, const std::function<std::uint32_t(std::uint32_t)>& rand) = 0;
    // Steps to now; drops what ended or lost its unit.
    virtual void advance(double now_ms, const PositionOf& position_of) = 0;
    virtual void meshes(const Frame&, std::vector<Mesh>&) const {}
    virtual void squares(const Frame&, std::vector<Square>&) const {}
    virtual void sprites(const Frame&, std::vector<SpriteDraw>&) const {}
    // What the group does to the unit's body now (flags 0: nothing).
    [[nodiscard]] virtual body_glow::Glow glow(std::uint32_t, double) const { return {}; }
    // fx-rest: a status (EFST) of the unit went off (rustnarok effects.rs
    // forget_status, line 6361): what it kept up goes.
    virtual void forget_status(std::uint32_t, std::uint32_t, double) {}
    // fx-rest: how many degrees an effect has turned the unit by now
    // (rustnarok effects.rs turned, line 6472, counts the same turn a tick at
    // a time into the unit's facing; here it is asked whole each frame, and
    // goes back to 0 when the spin ends: Windmill's 48 x 30 is four turns).
    [[nodiscard]] virtual float turn(std::uint32_t, double) const { return 0; }
    [[nodiscard]] virtual bool idle() const = 0;
    virtual void clear() = 0;
};

} // namespace fx_proc

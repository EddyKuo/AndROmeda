#pragma once

// fx-proc: effects the client draws in code, for effect IDs that skills name
// but roBrowserLegacy EffectTable.js does not define (so that this table has
// no rows to play). Ported from rustnarok-client (MIT OR Apache-2.0)
// src/fx/effects.rs and src/fx/prims/*.rs; each piece names its source file
// and line. docs/3-features/32-skills/324-fx-procedural.md lists what is done.
//
// Logic only (no GL): effects step in rustnarok's 16 ms ticks and hand out
// world-space meshes, camera-facing squares and what they do to a unit's body
// (body_glow.hpp); render_effects_procedural.cpp draws them.
//
// Units: world units, 5 to a cell, Y up (rustnarok's world frame is the same:
// src/world.rs CELL = 5, cell_position (x, height up, y)).

#include "effects/body_glow.hpp"
#include "effects/fx_proc_types.hpp"
#include "render/math.hpp"

#include <memory>

#include <array>
#include <cstdint>
#include <functional>
#include <optional>
#include <random>
#include <string>
#include <vector>

namespace fx_proc {

// Pieces kept public for the tests.
// walls.rs RibbonLook (line 68) and the looks the ported effects use.
struct RibbonLook {
    const char* texture;
    std::array<float, 3> rgb;
    bool additive;
    float peak, height, fall, grow, lean_from, lean_floor, turn;
    std::uint32_t ticks;
};
extern const RibbonLook chi_crescents, fire_burst, wind_burst, earth_burst;
// fx-rest: rn fx/prims/sage.rs ribbons (line 130): Volcano, Deluge, Violent
// Gale and Land Protector's look at the cell (225, 236, 237, 238).
extern const RibbonLook sage_looks[4];
[[nodiscard]] float ribbon_alpha(const RibbonLook& look, std::uint32_t t);
// Band k's radius, lean and turn at age t.
[[nodiscard]] std::array<float, 3> ribbon_shape(const RibbonLook& look, int k, std::uint32_t t);
[[nodiscard]] float ribbon_top(const RibbonLook& look, int k, std::uint32_t s, std::uint32_t t);
// soul.rs: Comfort's cones and outline, Soul Link's mote.
[[nodiscard]] float cone_alpha(std::uint32_t n);
[[nodiscard]] float cone_height(float base, std::uint32_t n);
[[nodiscard]] float cone_profile(float height, std::uint32_t s, std::uint32_t n);
[[nodiscard]] std::optional<std::uint32_t> comfort_outline(std::uint32_t e);
[[nodiscard]] int mote_alpha(std::uint32_t n);
[[nodiscard]] float mote_theta(std::uint32_t n);
[[nodiscard]] std::array<float, 2> mote_offset(float theta);
// shafts.rs: Renovatio's shaft k at p.
[[nodiscard]] std::optional<float> shaft_alpha(int k, std::uint32_t p);
[[nodiscard]] float shaft_radius(int k, std::uint32_t p);
// walls.rs Grand Cross / Grand Darkness arcs and bars.
[[nodiscard]] float arc_alpha(std::uint32_t a);
[[nodiscard]] float bar_alpha(std::uint32_t a);
// guard.rs fade_back: a flash's colour drifting back to white, 8 a tick.
[[nodiscard]] std::optional<body_glow::Rgb> fade_back(std::array<int, 3> from, std::uint32_t ticks);

// fx-rest: the effects drawn here that a status (EFST) plays on its unit as
// it comes on (rustnarok-client src/fx/effects.txt `status` rows, lines
// 5455-5633, the ones whose effect ProceduralFx::handles); empty: none.
[[nodiscard]] std::vector<int> status_effects(std::uint32_t efst);

} // namespace fx_proc

class ProceduralFx {
public:
    // Whether an effect ID is drawn here.
    [[nodiscard]] static bool handles(int id);

    using Start = fx_proc::Start;
    ProceduralFx();
    ~ProceduralFx();
    ProceduralFx(ProceduralFx&&) noexcept;
    ProceduralFx& operator=(ProceduralFx&&) noexcept;
    void start(const Start& start);

    using PositionOf = fx_proc::PositionOf;
    // Steps every effect to now and drops what ended or lost its unit.
    void advance(double now_ms, const PositionOf& position_of);
    // The world shapes now.
    [[nodiscard]] std::vector<fx_proc::Mesh> meshes(double now_ms, const PositionOf& position_of) const;
    // The camera-facing squares now; right is the camera's right on the
    // ground (x, z), normalised.
    [[nodiscard]] std::vector<fx_proc::Square> squares(const PositionOf& position_of, std::array<float, 2> right,
                                                       double now_ms = 0, float yaw = 0) const;
    // The effect sprites now (fx_prims groups only).
    [[nodiscard]] std::vector<fx_proc::SpriteDraw> sprites(const PositionOf& position_of, double now_ms,
                                                           std::array<float, 2> right = {1, 0}, float yaw = 0) const;
    // fx-rest: a status (EFST) of the unit went off (rustnarok effects.rs
    // forget_status, line 6361): the effects it kept up end.
    void forget_status(std::uint32_t unit, std::uint32_t status, double now_ms);
    // fx-rest: how far effects have turned the unit now, degrees (rustnarok
    // effects.rs turned, line 6472).
    [[nodiscard]] float turn(std::uint32_t unit, double now_ms) const;
    // What effects do to the unit's body now (rustnarok effects.rs body_glow
    // and body_tint): the first effect's flags, and the tints multiplied.
    [[nodiscard]] body_glow::Glow glow(std::uint32_t unit, double now_ms) const;
    // Nothing playing (--effect-test replays when idle).
    [[nodiscard]] bool idle() const;
    // Drops everything (the effect sweep's clear).
    void clear();
    std::size_t started = 0; // for --trace

private:
    enum class Body {
        soul, stack, flash, blue_blink, red_blink, comfort, // body.rs Change
        outlined, chi, memorize, double_cast,              // guard.rs Flicker
        chemical,                                          // ground.rs Chemical
        spread,                                            // brawl.rs Spread
        drop, squash,                                      // body.rs Change::Drop, Change::Squash
        mirror,                                            // EF_BUNSINJYUTSU's colour (fx_procedural.cpp)
    };
    struct BodyPlay {
        std::uint32_t unit = 0;
        Body kind = Body::soul;
        double start_ms = 0;
        std::array<int, 3> rgb{255, 255, 255};
        std::uint32_t first = 0, last = 0, length = 0; // ticks
    };
    struct Ribbons {
        const fx_proc::RibbonLook* look = nullptr;
        std::uint32_t unit = 0;
        double start_ms = 0;
        Vec3 at{}; // fx-rest: where it stays without a unit (the Sage's looks)
    };
    struct Comfort {
        std::uint32_t unit = 0;
        double start_ms = 0;
    };
    struct Letter {
        int picture = 0;
        float sideways = 0;
        int age = 0;
        float size = 5;
        std::array<int, 10> alphas{};
        void step();
    };
    struct Link {
        std::uint32_t unit = 0;
        double start_ms = 0;
        std::uint32_t done = 0;
        int mote_alpha = 0;
        float theta = 0;
        std::vector<Letter> letters;
    };
    struct Placed {
        Vec3 at{};
        double start_ms = 0;
        bool dark = false;
    };
    std::vector<BodyPlay> bodies_;
    std::vector<Ribbons> ribbons_;
    std::vector<Comfort> comforts_;
    std::vector<Link> links_;
    std::vector<Placed> shafts_, crosses_;
    std::vector<std::unique_ptr<fx_proc::Prim>> prims_; // fx_prims/*.hpp
    std::mt19937 rng_{0x5eed};
};

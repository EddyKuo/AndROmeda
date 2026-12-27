#pragma once

#include "world/scene_clock.hpp"
#include "effects/body_effects.hpp"
#include "effects/level99_bubble.hpp"
#include "render/map_renderer.hpp"
#include "render/math.hpp"

#include "ro/appearance.hpp"

#include <SDL3/SDL_opengl.h>

#include <array>
#include <cstdint>
#include <functional>
#include <memory>
#include <optional>
#include <random>
#include <set>
#include <string>
#include <string_view>
#include <vector>

// FUNC rows of roBrowserLegacy src/DB/Effects/EffectTable.js that hand over
// to a renderer class, drawn here (tools/datagen/build_appearance.py func_rows writes
// them as {func, arg}). One file per class in roBrowserLegacy
// src/Renderer/Effects/; each draw notes the file it follows.
//
// Units: world units (5 to a cell, Y up); roBrowserLegacy's GL frame is
// cells with negative Y up, so a GL offset (x, y, z) in cells is world
// (5x, -5y, 5z) from the anchor. Times are ms; client ticks are 1000/60 ms.

// One play of a FUNC row (made by FuncEffects::spawn).
struct FuncPlay {
    std::uint32_t owner = 0;  // the unit it is on (MagicRing: ends with its cast)
    std::uint32_t caster = 0; // MagicTarget: ends when this unit's cast ends
    std::uint16_t skill = 0;  // MagicTarget: the skill
    int cells = 0;            // MagicTarget: cells across its square (0: none)
    double kept_ms = -1;      // >= 0: nothing to draw (run by FuncEffects), ends at this age
    std::uint32_t index = 0;  // a counter per play (PropertyGround ix, Tiles odd/even)
    float random = 0;         // 0..1 drawn at spawn
    std::string texture;      // HoveringTexture: the texture picked
    // GroundAura.js: two quads whose sizes change every 25 ms (kept here).
    struct AuraQuad {
        float rise = 0, direction = 1;
        std::array<float, 2> size{}, initial{};
    };
    mutable std::array<AuraQuad, 2> aura{};
    mutable double aura_ms = 0, aura_accum_ms = 0;
    // RotateLineSim.js: the four ribbons, stepped a tick at a time.
    struct LinePoint {
        float angle = 0, span = 0, alpha = 0, radius = 0;
    };
    struct Line {
        float tilt = 0, height = 0;
        std::array<LinePoint, 21> points{};
    };
    mutable std::vector<Line> lines;
    mutable int line_age = 0;
    // Level99Bubble.js: the falling (rising) squares (level99_bubble.cpp).
    std::shared_ptr<Level99Bubble> bubble;
};

class FuncEffects {
public:
    // review client#25: owns GL objects (program, vao, vbo).
    FuncEffects() = default;
    ~FuncEffects();
    FuncEffects(const FuncEffects&) = delete;
    FuncEffects& operator=(const FuncEffects&) = delete;

    // The FUNC names drawn or run here.
    [[nodiscard]] static bool handles(std::string_view func);

    struct Spawn {
        std::uint32_t unit = 0, other = 0; // EffectManager ownerAID, otherAID
        std::uint16_t skill = 0;
        double duration_ms = 0;            // EF_Init_Par duration (the cast time)
    };
    // A play to draw (nullptr: nothing to do). The rows run here instead (the
    // caster's colour: CasterStrobe, CasterMarks; the camera: Quake) return a
    // play that draws nothing and ends with them.
    std::shared_ptr<const FuncPlay> spawn(const ro::EffectRow& row, const Spawn& spawn, double now_ms);

    struct Frame {
        const Mat4& projection;
        const Mat4& view;
        MapRenderer& renderer;
        // Ground height (world Y) at world (x, z).
        std::function<float(float, float)> ground;
        // Whether a unit is still casting (MagicTarget, MagicRing).
        std::function<bool(std::uint32_t)> casting;
        double now_ms = 0;
    };
    // Draws one play at anchor (world units, on the ground); age from its
    // start, lifetime its EF_Init_Par duration, loops for a ground unit or an
    // endless effect. Returns true when it has ended.
    bool draw(const ro::EffectRow& row, const FuncPlay& play, Vec3 anchor, double age_ms, double lifetime_ms,
              bool loops, const Frame& frame);

    // The colour a unit's sprite is multiplied by, rgba (CasterStrobe.js,
    // CasterMarks.js colour, the "Body" rows of body_effects.cpp), or
    // nothing; casting: whether the unit is casting.
    [[nodiscard]] std::optional<std::array<float, 4>> body_color(std::uint32_t unit, double now_ms, bool casting = false);
    // The rest of what effects do to a unit's body (body_effects.hpp).
    [[nodiscard]] BodyEffects& body() { return body_; }
    void clear() { bodies_.clear(), quakes_.clear(), body_.clear(); } // everything at once
    // Camera.js processQuake: how far to move the camera's target sideways
    // this frame (world units along the screen's right on the ground).
    [[nodiscard]] float quake_side(double now_ms);

    // Plays started and drawn, for --trace.
    std::size_t drawn = 0;

private:
    struct Vertex {
        float x, y, z, u, v, r, g, b, a;
    };
    struct Look {
        std::string texture;    // empty: the colour alone
        std::array<float, 4> color{1, 1, 1, 1};
        bool replace_alpha = false;   // alpha = color.a (texture alpha ignored)
        float min_channel = 0;        // drop texels with any of r, g, b below
        float min_alpha = 0;          // drop texels with alpha at or below
        float black = -1;             // drop texels with all of r, g, b below
        bool additive = false;        // SRC_ALPHA, ONE (else ONE_MINUS_SRC_ALPHA)
        bool flip = false;            // texture turned 180 degrees (Tiles.js)
        std::array<float, 4> uv{1, 0, 0, 1}; // uv turn (column-major 2x2) about (0.5, 0.5)
        float bias = 0;               // clip-space depth pulled toward the camera
        bool depth_test = true;
    };
    void submit(const Frame& frame, const std::vector<Vertex>& vertices, const Look& look);
    void ensure_program();

    struct Body {
        std::uint32_t unit = 0;
        std::string func;
        int effect = 0;
        int frames = 0;
        double start_ms = 0;
    };
    std::vector<Body> bodies_;
    BodyEffects body_;
    struct Quake {
        double start_ms = 0, duration_ms = 0;
        float side = 1;
    };
    std::vector<Quake> quakes_;
    std::uint32_t counter_ = 0;
    std::mt19937 random_{client::scene_clock::seed()};

    GLuint program_ = 0, vao_ = 0, vbo_ = 0;
    GLint u_projection_ = -1, u_view_ = -1, u_uv_ = -1, u_bias_ = -1, u_color_ = -1, u_mode_ = -1,
          u_min_channel_ = -1, u_min_alpha_ = -1, u_black_ = -1, u_texture_ = -1;
    std::set<std::string> missing_;
};

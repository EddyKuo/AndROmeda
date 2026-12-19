#pragma once

// fx-proc: copies of a unit's body drawn again for an effect (rustnarok-client,
// MIT OR Apache-2.0, src/actor.rs GLOW_* flags and glow_copies, drawn by
// src/draw.rs as the "glows"): Soul Link's blue double, a flash's outline
// copies, Hovering's blue copies, the chi burst's sliding copies and so on.
// Kept apart from the effects that start them so that other effect kinds (the
// FUNC "Body" rows) can use it too.
//
// rustnarok draws these per part (body, head, gear) in screen pixels; this
// client composes the whole unit into one image first, so every copy here is
// a copy of the whole image, and grows are taken in sprite pixels (inference:
// rustnarok's grow unit 400 / camera distance is about one sprite pixel at
// this client's default camera).

#include "render/math.hpp"

#include "ro/sprite_raster.hpp"

#include <SDL3/SDL_opengl.h>

#include <array>
#include <cstdint>
#include <optional>
#include <vector>

namespace body_glow {

// actor.rs GLOW_* (only the ones ported); the top byte of rustnarok's flags
// (PARAM_SHIFT) is `param` here.
inline constexpr std::uint32_t additive = 0x1;   // GLOW_ADDITIVE: the body itself adds on
inline constexpr std::uint32_t outline = 0x8;    // GLOW_OUTLINE: grown copies round it
inline constexpr std::uint32_t swing = 0x40;     // GLOW_SWING: the body turned once round, param n 0..35 (fx-rest)
inline constexpr std::uint32_t soul = 0x80;      // GLOW_SOUL: two blue copies 1 and 2 % bigger (players)
inline constexpr std::uint32_t reflect = 0x200;  // GLOW_REFLECT: Kaite's four spreading copies, param spread x 100 (0..2000)
inline constexpr std::uint32_t stack = 0x100;    // GLOW_STACK: ten white outlines (monsters)
inline constexpr std::uint32_t drop = 0x400;     // GLOW_DROP: the landing of High Jump and Lope (players), param f 0..34
inline constexpr std::uint32_t spread = 0x1000;  // GLOW_SPREAD: four copies sliding out
inline constexpr std::uint32_t blue = 0x4000;    // GLOW_BLUE: two blue copies added on
inline constexpr std::uint32_t red = 0x40000;    // GLOW_RED: two red copies added on
inline constexpr std::uint32_t white = 0x200000; // GLOW_WHITE: one white copy added on

using Rgb = std::array<float, 3>; // 0..1

// What an effect does to a body this frame: flags, the one number they carry
// (an alpha or an age, 0..255) and the colour the body is multiplied by.
struct Glow {
    std::uint32_t flags = 0;
    std::uint32_t param = 0;
    std::optional<Rgb> tint;
    // prims/body.rs Bodies::reshape: Down Kick's squash, the share of the
    // body's height kept (the top edge comes down), when squashed.
    std::optional<float> squash;
    // fx-rest: prims/brawl.rs cloak_tint (line 717): Camouflage's (744) see-through
    // body, 0..1, when cloaked.
    std::optional<float> alpha;
    // fx-rest: prims/brawl.rs shaking (line 821): the parts' edges jump about
    // (src/draw.rs line 949: 5 pixels a player, 10 the others).
    bool shaking = false;
};

// actor.rs GlowCopy: added on or blended, the colour (alpha included), how
// many pixels it is grown by on every side, moved right and down, and how much
// bigger about the feet.
struct Copy {
    bool additive = false;
    std::array<float, 4> color{1, 1, 1, 1};
    float grow = 0;
    std::array<float, 2> offset{};
    float scale = 1;
    float angle = 0;   // turned about its middle, degrees (the landing's spin)
    float lift = 0;    // moved up, sprite pixels (the landing)
    float squash = 1;  // height kept, the bottom edge fixed
    // fx-rest: each edge moved out by this many sprite pixels (left, top,
    // right, bottom; src/draw.rs line 975, the shake), and mirrored.
    std::array<float, 4> edges{};
    bool mirrored = false;
};

struct Look {
    Copy body;               // the unit itself (additive: drawn adding light)
    std::vector<Copy> copies; // drawn after it
};

// actor.rs copies_alpha: 15 f to 10, 160 to 20, then 5 (51 - f) to 0 at 51.
[[nodiscard]] float copies_alpha(std::uint32_t f);
// actor.rs blue_alpha (Hovering): open over 25 ticks, held to 150, closed by 175.
[[nodiscard]] float blue_alpha(std::uint32_t t);

// actor.rs glow_copies for the body part: breath is the outline's angle in
// degrees (0..180, once each 1.5 s), unit the pixels a grow of 1 takes,
// player whether the unit is a player (Soul Link and the outline differ).
[[nodiscard]] Look look(const Glow& glow, float breath, float unit, bool player);

// prims/body.rs landing (446): lift in sprite pixels, alpha 0..255, spin in
// degrees at the counter f (0 to 34).
[[nodiscard]] float drop_lift(std::uint32_t f);
[[nodiscard]] float drop_alpha(std::uint32_t f);
[[nodiscard]] float drop_spin(std::uint32_t f);
// prims/body.rs squash_scale: Down Kick's height share at the counter f.
[[nodiscard]] float squash_scale(std::uint32_t f, std::uint32_t draw);

// fx-rest: actor.rs swing_spin (line 2674): the swing's turn at n (0..35).
[[nodiscard]] float swing_spin(std::uint32_t n);
// fx-rest: src/draw.rs (line 973): an edge's shake, rand(2 range + 1) - range.
[[nodiscard]] float shake_edge(std::uint32_t draw, int range);

// draw.rs: (seconds / 1.5).fract() * 180.
[[nodiscard]] float breath(double now_ms);
// draw.rs (line 912): Kaite's spread, (seconds / 1.1).fract() * 20.
[[nodiscard]] float reflect_spread(double now_ms);

// rustnarok effects.rs mix_tints: two tints multiplied.
[[nodiscard]] std::optional<Rgb> mix(std::optional<Rgb> a, std::optional<Rgb> b);

} // namespace body_glow

// Draws the copies of one composed unit image (a small program of its own,
// camera-facing quads like MapRenderer::draw_billboard).
class BodyGlowDraw {
public:
    BodyGlowDraw() = default;
    ~BodyGlowDraw();
    BodyGlowDraw(const BodyGlowDraw&) = delete;
    BodyGlowDraw& operator=(const BodyGlowDraw&) = delete;

    // The image is uploaded once per call; tint multiplies every copy.
    void draw(const ro::RasterImage& image, Vec3 feet, float scale, const std::vector<body_glow::Copy>& copies,
              std::array<float, 4> tint, const Mat4& projection, const Mat4& view);

private:
    void ensure_program();
    GLuint program_ = 0, vao_ = 0, vbo_ = 0, texture_ = 0;
    GLint u_projection_ = -1, u_color_ = -1, u_texture_ = -1;
};

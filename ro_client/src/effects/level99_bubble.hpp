#pragma once

#include "render/math.hpp"

#include <array>
#include <random>
#include <vector>

// roBrowserLegacy src/Renderer/Effects/Level99Bubble.js (EF_LEVEL99_3, effect
// 202): the level 99 aura's bubbles. Four columns of four camera-facing
// squares each fall (in its frame: rise) from a random height, jitter
// sideways once out, fade out near the top and start again.
//
// The simulation is kept in the JS file's units: game units of 0.22 cells,
// Y negative up. Level99Bubble::quads turns it into world units.
class Level99Bubble {
public:
    // flag1: 1 blue (the default), 11 or 3 ghost grey, others white
    // (Level99Bubble.js pickColor / constructor).
    Level99Bubble(int flag1, std::mt19937& seeds);

    // Steps the anchors by the time since the last call (Level99Bubble.js
    // render: dt capped at 250 ms, steps of 25 ms).
    void advance(double now_ms);

    struct Quad {
        Vec3 center;          // world units
        float alpha = 0;      // 0..1
    };
    // The squares to draw this frame around `base` (the owner's feet, world
    // units): only anchors out of the ground (y <= 0) with some alpha.
    [[nodiscard]] std::vector<Quad> quads(Vec3 base) const;

    // Half size of a square in world units, its colour, and how many times
    // each square is drawn (2 for the blue one).
    [[nodiscard]] float radius() const;
    [[nodiscard]] std::array<float, 3> color() const;
    [[nodiscard]] int passes() const { return flag1_ == 1 ? 2 : 1; }

private:
    struct Anchor {
        float x = 0, y = 0, z = 0;
    };
    struct Column {
        std::array<Anchor, 4> anchors{};
        std::array<float, 16> phases{}, targets{};
    };
    float random(float low, float high);
    void advance_phase(float& current, float& target, float scale);

    int flag1_ = 1;
    bool ghost_ = false;
    float base_radius_ = 2.4f, fall_ = 0.15f, seed_max_ = 99, reset_y_ = -30;
    std::vector<Column> columns_;
    double last_ms_ = -1;
    std::mt19937 random_;
};

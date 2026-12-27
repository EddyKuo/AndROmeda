#pragma once

// Effect rows drawn from simple geometry, ported from roBrowserLegacy:
//  - PRIM       src/Renderer/Effects/EffectPrim.js + EffectPrimSim.js
//  - WATERFALL  src/Renderer/Effects/WaterfallEffect.js (+ WaterfallParticle.vs)
//  - TRAIL      src/Renderer/Effects/Trail.js (spawns the table's QuadHorn rows)
//  - AREA_SPAWN src/Renderer/Effects/AreaSpawner.js (spams another effect ID)
// Dispatch as roBrowserLegacy src/Renderer/EffectManager.js spamEffect does.
// Nothing here touches OpenGL: the functions return world-space triangles for
// MapRenderer::draw_effect_triangles (world = anchor + (x, up, y), in world
// units; cell is the world size of one cell).

#include "render/math.hpp"
#include "ro/appearance.hpp"

#include <array>
#include <memory>
#include <optional>
#include <random>
#include <string>
#include <vector>

namespace prim_effects {

// One draw: corners {x, y, z, u, v}, color, Cylinder.js blendMode numbering
// (2 = additive, 8 = normal alpha).
struct Batch {
    std::string texture;
    std::vector<std::array<float, 5>> corners;
    std::array<float, 4> color{1, 1, 1, 1};
    int blend = 8;
};

// State of one play, shared by the copies of a playing effect.
struct State {
    std::vector<std::array<float, 4>> seeds; // WATERFALL spray: x, z offset (cells), phase, drift angle
    float area_width = 1;                    // AREA_SPAWN square width, cells
    double area_interval = 1000;             // AREA_SPAWN ms between spawns
    int area_count = 1, spawned = 0;
    // AREA_SPAWN scaleRange [min, max]: each drop's size (AreaSpawner.js
    // spawnScale); none when the row has no range.
    std::optional<std::array<float, 2>> scale_range;
};

// The state a row needs when it starts (nullptr when none): WATERFALL seeds,
// AREA_SPAWN size by skill level / unit range (0 when unknown).
[[nodiscard]] std::shared_ptr<State> start(const ro::EffectRow& row, std::mt19937& random, int skill_level,
                                           int unit_range);

// PRIM at age ms: appends its triangles; false once its frames are over.
bool prim(const ro::EffectRow& row, double age_ms, Vec3 anchor, float cell, std::vector<Batch>& out);
// How long it plays once.
[[nodiscard]] double length_ms(const ro::EffectRow& row);

// WATERFALL at age ms (it never ends): the four scrolling sheets and the
// spray, which faces the camera (view: world to eye).
void waterfall(const ro::EffectRow& row, const State& state, double age_ms, Vec3 anchor, float cell,
               const Mat4& view, std::vector<Batch>& out);

// A point an effect is started at: delay_ms after the spawner started, at
// world x, z.
struct Spawn {
    double delay_ms = 0;
    float x = 0, z = 0;
    float scale = 1; // AREA_SPAWN: the drop's STR scale (scaleRange)
};

// TRAIL: every spawn of the trail, planned when it starts. owner is the
// effect's position, other the other unit's (otherPosition), world x / z.
[[nodiscard]] std::vector<Spawn> plan_trail(const ro::EffectRow& row, std::array<float, 2> owner,
                                            std::optional<std::array<float, 2>> other, float cell,
                                            std::mt19937& random);

// AREA_SPAWN: the spawns due by age ms (advances state.spawned); center in
// world x / z.
[[nodiscard]] std::vector<Spawn> area_spawns(State& state, double age_ms, std::array<float, 2> center, float cell,
                                             std::mt19937& random);

} // namespace prim_effects

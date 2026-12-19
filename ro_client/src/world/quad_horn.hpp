#pragma once

// A QuadHorn spike's height, raise and alpha over time, after roBrowserLegacy
// src/Renderer/Effects/QuadHorn.js render: the rise animations 1-4, then,
// once the effect's end (endTick = start + duration) passes, either a sink
// back into the ground (animationOut) or removal; fadeOut fades the colour's
// alpha over the last fadeOut ms. Drawn in main.cpp (effect.row->quad_horn).
namespace quad_horn {

struct Params {
    int animation = 0;            // 1 grow, 2 move up, 3 move up (half height), 4 emerge
    double speed_ms = 100;        // animationSpeed
    bool animation_out = false;   // animationOut
    double fade_out_ms = 0;       // fadeOut
    float height = 0, offset_z = 0, rise = 0; // picked height, offsetZ, riseDistance (cells)
    double duration_ms = 0;       // <= 0: no end (endTick -1; ground units)
};

struct Pose {
    float height = 0, offset_z = 0;
    float alpha = 1;  // times the colour's alpha
    bool done = false; // needCleanUp
};

[[nodiscard]] Pose pose(const Params& params, double age_ms);

} // namespace quad_horn

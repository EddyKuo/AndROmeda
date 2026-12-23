#pragma once

// How the water layer runs: its current, from the shape of its bed, and the
// falls that come down to it from springs on higher ground. Worked out once
// when a city is read (survey.cpp); renderer.cpp draws them. No OpenGL.

#include "ro_city/city.hpp"

#include <array>
#include <cstdint>
#include <vector>

namespace ro_city {

// The ground under and round the water layer on a grid, as survey.cpp sounds it.
struct Bed {
    int width = 0, height = 0; // cells; row by row to the north
    float x = 0, z = 0;        // the corner of cell (0, 0)
    float step = 1;            // the size of a cell, world units
    float level = 0;           // the water's surface
    std::vector<float> ground; // a cell's ground height; below no_ground: none, off the map
    std::vector<std::uint8_t> solid; // something stands in the water here: a pier, a rock
    std::vector<float> bank;   // how far the nearest bank or solid thing is
    std::array<float, 4> map{-1e30f, -1e30f, 1e30f, 1e30f}; // x0, z0, x1, z1: where the ground ends
    static constexpr float no_ground = -1e5f;

    [[nodiscard]] std::size_t at(int cx, int cz) const { return std::size_t(cz) * std::size_t(width) + std::size_t(cx); }
    [[nodiscard]] bool wet(int cx, int cz) const;
};

// The current on a grid of half the bed's cells (two by two of them a cell; the
// bed's width and height must be even): velocity x and z in units a second,
// white water 0..1, and 0. Water comes in where the layer runs off the map
// between high ground and where falls land (`inflows`: x, z, width), and leaves
// where it runs off the map between the lowest ground. It runs as through a
// porous bed (potential flow), slower where it is shallow (Manning). The river
// is scaled so that the middle of its speeds is inflow_speed; a fall adds its
// own stream. Empty when nothing comes in or nothing goes out: a pond or a
// moat lies still.
[[nodiscard]] std::vector<std::array<float, 4>> current(const Bed& bed, const std::vector<Vec3>& inflows);
inline constexpr float inflow_speed = 5;       // the middle of the river's speeds, units a second
inline constexpr float fall_inflow_speed = 8;  // a fall's water as it lands
inline constexpr float max_speed = 18;

// Water from a spring at (x, z) down the ground's lowest way until it meets
// the water layer; no fall when the spring is off the bed or no way leads down.
[[nodiscard]] Fall fall_from(const Bed& bed, float x, float z, float width);

// How fast water runs down a fall: at each point of its path, units a second
// and the seconds since it left the spring.
struct FallRun {
    std::vector<float> speed, seconds, steep; // steep: the drop over the run, 0 level
};
[[nodiscard]] FallRun run_down(const Fall& fall);

} // namespace ro_city

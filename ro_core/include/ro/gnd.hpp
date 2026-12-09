#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <optional>
#include <span>
#include <string>
#include <vector>

namespace ro {

struct GroundWater {
    float level;
    std::int32_t texture;
    float wave_height, wave_speed, wave_pitch;
    std::int32_t animation_interval;
};

struct GroundSurface {
    std::array<float, 4> u, v;
    std::uint16_t texture, lightmap;
    std::array<std::uint8_t, 4> bgra;
};

struct GroundCell {
    std::array<float, 4> heights;
    std::int32_t top, north, east;
};

struct Ground {
    unsigned version;
    std::uint32_t width, height;
    float scale;
    // Texture names are retained in their original on-disk encoding.
    std::vector<std::string> textures;
    std::uint32_t lightmap_width, lightmap_height, lightmap_stride, lightmap_count;
    std::vector<std::byte> lightmaps;
    std::vector<GroundSurface> surfaces;
    std::vector<GroundCell> cells;
    std::optional<GroundWater> water;
    std::uint32_t water_columns = 0, water_rows = 0;
    std::vector<GroundWater> water_zones;
};

[[nodiscard]] Ground read_gnd(std::span<const std::byte> bytes);

} // namespace ro

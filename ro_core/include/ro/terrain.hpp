#pragma once

#include "ro/gnd.hpp"
#include "ro/texture.hpp"

namespace ro {

struct TerrainVertex {
    std::array<float, 3> position, normal;
    std::array<float, 2> texture_uv, lightmap_uv;
    std::array<std::uint8_t, 4> bgra;
    // Top faces: where this corner samples the tile colour texture
    // (build_tile_colors), from tile centre to tile centre as roBrowserLegacy
    // src/Loaders/Ground.js does ((x + 0.5) / width ... (x + 1.5) / width), so
    // the colour blends across tiles. {0, 0} for walls (no tile colour there).
    std::array<float, 2> tile_uv{};
};

struct TerrainTriangle {
    std::array<TerrainVertex, 3> vertices;
    std::uint16_t texture, lightmap;
};

// Output is Y-up, with X east and Z north. The origin is the southwest
// corner, and positions use RO world units. UVs are local to each material.
[[nodiscard]] std::vector<TerrainTriangle> build_terrain(const Ground& ground);

struct GroundLightmap {
    TextureImage image;
    // Bounds per source slice, as {left, top, right, bottom} in atlas UVs.
    std::vector<std::array<float, 4>> slices;
};

// One texel per GND cell: the top surface's colour (RGBA; 0 where the cell
// has no top). Sampled with LINEAR filtering at TerrainVertex::tile_uv
// (roBrowserLegacy Ground.js createTilesColorImage, Renderer/Map/Ground.js
// initTileColor).
[[nodiscard]] TextureImage build_tile_colors(const Ground& ground);

// The atlas stores colored light in RGB and baked shadow strength in alpha.
// Each slice has a duplicated one-pixel border for linear filtering.
[[nodiscard]] GroundLightmap build_ground_lightmap(const Ground& ground,
                                                   unsigned max_extent = 4096);

struct WaterVertex {
    std::array<float, 3> position;
    std::array<float, 2> uv;
};

struct WaterRegion {
    GroundWater settings;
    std::vector<std::array<WaterVertex, 3>> triangles;
};

// Water surfaces share the terrain coordinate system. The shader can animate
// each region using its source wave and texture cycle settings.
[[nodiscard]] std::vector<WaterRegion> build_water(const Ground& ground);

} // namespace ro

#pragma once

#include "render/math.hpp"

#include "ro/gat.hpp"
#include "ro/grf.hpp"
#include "ro/texture.hpp"

#include <array>
#include <optional>
#include <vector>

class MapRenderer;

// mouse-walk: the square drawn on the ground cell under the cursor
// (roBrowserLegacy src/Renderer/Map/GridSelector.js, GridSelector.vs/.fs,
// drawn by src/Renderer/MapRenderer.js onRender).
namespace grid_selector {

// GridSelector.js init: data/texture/grid.tga drawn at globalAlpha 0.6, then
// filled with rgb(50, 240, 160) "source-atop" — every texel becomes that
// green, its alpha 0.6 of the file's.
[[nodiscard]] ro::TextureImage tint(const ro::TextureImage& grid);

// The quad over one cell: corners SW, SE, NW, NE at the cell's four GAT
// heights (GridSelector.js render reads Altitude.getCell), uv (0,0) (1,0)
// (0,1) (1,1), lifted 0.1 cell (GridSelector.vs position.y -= 0.1 in
// roBrowser's space, where heights are file heights * 0.2 and Y points down)
// = 0.5 world units here. Two triangles (x, y, z, u, v).
[[nodiscard]] std::vector<std::array<float, 5>> quad(const ro::GatMap& map, ro::GridPoint cell, float cell_size);

// MapRenderer.js onRender: shown only when the cursor's ray hits the ground
// (Altitude.intersect) and that cell is walkable; nothing on blocked cells
// (roBrowser shows the "no walk" cursor there instead, PACKETVER >= 20200101).
[[nodiscard]] bool shown(const ro::GatMap& map, std::optional<ro::GridPoint> cell);

// Draws it on cell when shown() (grid_selector_draw.cpp): after the ground, depth tested, no depth
// writes, map fog, alpha blended (GridSelector.fs).
void draw(MapRenderer& renderer, const ro::Vfs& files, const ro::GatMap& map, const Mat4& projection,
          const Mat4& view, std::optional<ro::GridPoint> cell, float cell_size);

} // namespace grid_selector

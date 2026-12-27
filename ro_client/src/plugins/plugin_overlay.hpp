// plugins: the marks a plugin puts on the map (266 §16 ui.publish_overlay): one cell, a circle, or a
// path. This part has no GL, so the geometry is unit tested; render/plugin_overlay_draw.cpp draws it.
#pragma once

#include "control/control_json.hpp"

#include "ro/gat.hpp"

#include <array>
#include <optional>
#include <string>
#include <vector>

namespace client::plugins {

struct Mark {
    enum class Shape { cell, circle, path } shape = Shape::cell;
    int x = 0, y = 0; // the cell; a circle's centre
    float radius = 0; // circle, in cells
    std::vector<std::array<int, 2>> cells; // path
    std::string label;
    std::string tone; // normal good warn bad dim
};

// Drawn at most, whatever a plugin sends.
inline constexpr std::size_t max_marks = 256, max_path_cells = 512, max_label_bytes = 96;
inline constexpr float max_radius = 40;

// PluginHost::overlay(): an array of marks. A mark that is not understood is left out.
[[nodiscard]] std::vector<Mark> read_marks(const control::Json& overlay);

// Red, green, blue, alpha for a tone (unknown: normal).
[[nodiscard]] std::array<float, 4> tone_color(const std::string& tone, float alpha);

// Triangles (x, y, z, u, v) lying on the ground a little above it. Cells outside the map, or whose
// heights are damaged, are skipped.
[[nodiscard]] std::vector<std::array<float, 5>> mark_triangles(const ro::GatMap& map, const Mark& mark, float cell_size);
// Where the label goes, in world units: the cell's middle, or the path's last cell.
[[nodiscard]] std::optional<std::array<float, 3>> label_place(const ro::GatMap& map, const Mark& mark, float cell_size);

} // namespace client::plugins

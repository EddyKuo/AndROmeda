// plugins: draws a plugin's map marks on the ground and their labels (plugins/plugin_overlay.hpp).
#pragma once

#include "plugins/plugin_overlay.hpp"
#include "render/math.hpp"
#include "render/text.hpp"

class MapRenderer;

namespace client::plugins {

// After the ground, before the units: depth tested, alpha blended, no depth writes.
void draw_marks(MapRenderer& renderer, const ro::GatMap& map, const Mat4& projection, const Mat4& view,
                const std::vector<Mark>& marks, float cell_size);
// The labels, centred over their marks, in logical pixels of a width x height window.
void draw_mark_labels(MapRenderer& renderer, const TextRenderer& text, const ro::GatMap& map, const Mat4& projection,
                      const Mat4& view, const std::vector<Mark>& marks, float cell_size, int width, int height);

} // namespace client::plugins

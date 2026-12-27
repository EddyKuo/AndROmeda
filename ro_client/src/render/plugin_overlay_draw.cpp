#include "render/plugin_overlay_draw.hpp"

#include "render/map_renderer.hpp"

#include <algorithm>
#include <map>

namespace client::plugins {

namespace {
constexpr const char* white_key = "plugins:white";
}

void draw_marks(MapRenderer& renderer, const ro::GatMap& map, const Mat4& projection, const Mat4& view,
                const std::vector<Mark>& marks, float cell_size) {
    if (marks.empty()) return;
    if (!renderer.has_texture(white_key)) {
        renderer.add_texture(white_key, ro::TextureImage{1, 1, {ro::Rgba{255, 255, 255, 255}}});
    }
    // One draw call per look, not per mark.
    std::map<std::pair<std::string, bool>, std::vector<std::array<float, 5>>> batches;
    for (const auto& mark : marks) {
        const auto triangles = mark_triangles(map, mark, cell_size);
        auto& batch = batches[{mark.tone, mark.shape == Mark::Shape::cell}];
        batch.insert(batch.end(), triangles.begin(), triangles.end());
    }
    for (const auto& [look, triangles] : batches) {
        if (triangles.empty()) continue;
        const auto color = tone_color(look.first, look.second ? 0.38f : 0.8f);
        renderer.draw_effect_triangles(projection, view, white_key, triangles, color, 0);
    }
}

void draw_mark_labels(MapRenderer& renderer, const TextRenderer& text, const ro::GatMap& map, const Mat4& projection,
                      const Mat4& view, const std::vector<Mark>& marks, float cell_size, int width, int height) {
    for (const auto& mark : marks) {
        if (mark.label.empty()) continue;
        const auto place = label_place(map, mark, cell_size);
        if (!place) continue;
        const auto clip = transform(projection, transform(view, {(*place)[0], (*place)[1], (*place)[2], 1}));
        if (clip[3] <= 0) continue; // behind the camera
        const float x = (clip[0] / clip[3] + 1) / 2 * float(width);
        const float y = (1 - clip[1] / clip[3]) / 2 * float(height);
        if (x < -100 || y < -20 || x > float(width) + 100 || y > float(height) + 20) continue;
        const auto rgb = tone_color(mark.tone, 1);
        const auto byte = [](float v) { return std::uint8_t(std::clamp(v, 0.f, 1.f) * 255); };
        // Rendered anew each frame: labels are few and change with the plugin's plan.
        const auto image = text.render(mark.label, 12, {byte(rgb[0]), byte(rgb[1]), byte(rgb[2]), 255});
        renderer.draw_overlay(image, x, y, width, height);
    }
}

} // namespace client::plugins

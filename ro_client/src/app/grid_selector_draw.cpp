#include "app/grid_selector.hpp"

#include "render/map_renderer.hpp"

namespace grid_selector {

namespace {
constexpr const char* texture_key = "mouse-walk:data/texture/grid.tga";
}

void draw(MapRenderer& renderer, const ro::Vfs& files, const ro::GatMap& map, const Mat4& projection,
          const Mat4& view, std::optional<ro::GridPoint> cell, float cell_size) {
    if (!shown(map, cell)) return;
    if (!renderer.has_texture(texture_key)) {
        ro::TextureImage image{1, 1, {ro::Rgba{50, 240, 160, 153}}}; // no grid.tga: a plain square
        try {
            if (const auto bytes = files.read("data/texture/grid.tga")) {
                image = tint(ro::read_map_texture("data/texture/grid.tga", *bytes));
            }
        } catch (const std::exception&) {
        }
        renderer.add_texture(texture_key, image);
    }
    renderer.draw_effect_triangles(projection, view, texture_key, quad(map, *cell, cell_size), {1, 1, 1, 1}, 0);
}

} // namespace grid_selector

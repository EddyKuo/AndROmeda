#pragma once

#include "render/text.hpp"
#include "ui/ui.hpp"

#include "ro/texture.hpp"

#include <cstdint>
#include <string>
#include <vector>

// Minimap (Ctrl+Tab): the map picture from
// data/texture/유저인터페이스/map/<map>.bmp scaled into a square, with the
// hero, party members and NPC marks (ZC_COMPASS) as dots. Without a picture
// the walkable cells from the GAT are drawn instead. The look is this
// project's own.
class Minimap {
public:
    struct Dot {
        std::uint32_t x = 0, y = 0; // map cells
        ro::Rgba colour;
        int size = 3;
    };

    bool visible = true;
    static constexpr int side = 160;

    // A new map: its picture (may be empty), its size in cells, and its name.
    void set_map(ro::TextureImage picture, std::uint32_t width, std::uint32_t height, std::string name);
    // The fallback picture: walkable[y * width + x], y counted from the south.
    void set_walkable(const std::vector<bool>& walkable);
    [[nodiscard]] bool has_picture() const { return !background_.pixels.empty(); }
    [[nodiscard]] int width() const { return side + 2; }
    [[nodiscard]] int height() const { return side + 2 + 18; }
    const ro::RasterImage& image(const TextRenderer& text, const std::vector<Dot>& dots, std::uint32_t hero_x,
                                 std::uint32_t hero_y);

private:
    ro::TextureImage background_; // side x side
    ro::TextureImage source_;     // the picture before scaling (dpi-scale)
    std::uint32_t map_w_ = 1, map_h_ = 1;
    std::string name_;
    ro::RasterImage image_;
};

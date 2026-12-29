#pragma once

#include "render/text.hpp"
#include "ui/ui.hpp"

#include "ro/texture.hpp"

#include <cstdint>
#include <optional>
#include <string>
#include <vector>

// Minimap (Ctrl+Tab): the map picture from
// data/texture/유저인터페이스/map/<map>.bmp scaled into a square, with the
// hero, party members and NPC marks (ZC_COMPASS) as dots. Without a picture
// the walkable cells from the GAT are drawn instead. The look is this
// project's own. minimap-markers: NPCs, warps, MVPs and mini-bosses get
// marks too (minimap_marks.hpp), and name_at() says which named mark is
// under the mouse.
class Minimap {
public:
    struct Dot {
        std::uint32_t x = 0, y = 0; // map cells
        ro::Rgba colour;
        int size = 3;
        std::string name; // minimap-markers: shown under the mouse; empty = no tooltip
        bool cross = false; // a cross (server marks, MiniMapCommon.js) instead of a square
        // Drawn after the hero: bosses in sight stand a few cells from the
        // hero, which a 7 px hero square would cover (own choice).
        bool over_hero = false;
        // A picture drawn centred on the cell instead of the square (the
        // Towninfo.lub town icons, MiniMapCommon.js _render "Render town info
        // icons"); its larger side is the mark's size for the mouse.
        const ro::TextureImage* icon = nullptr;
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
    // minimap-markers: the name of the named mark under (x, y), in pixels of
    // the last image() (0, 0 = its top-left corner); the topmost one wins.
    [[nodiscard]] std::optional<std::string> name_at(float x, float y) const;
    // The named marks of the last image() (MCP state "minimap"): pixel
    // centres in the image and names, in drawing order.
    [[nodiscard]] const std::vector<std::pair<int, int>>& named_places() const { return places_; }
    [[nodiscard]] const std::vector<std::string>& named_names() const { return names_; }

private:
    ro::TextureImage background_; // side x side
    ro::TextureImage source_;     // the picture before scaling (dpi-scale)
    std::uint32_t map_w_ = 1, map_h_ = 1;
    std::string name_, shown_name_; // the title, and as much of it as fits beside the cell
    std::size_t name_cell_ = 0;     // the length of the cell's text shown_name_ was cut for; 0: cut it again
    ro::RasterImage image_;
    // The named marks of the last image(): where, how big, what.
    std::vector<std::pair<int, int>> places_;
    std::vector<int> sizes_;
    std::vector<std::string> names_;
};

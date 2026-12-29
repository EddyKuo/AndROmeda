#include "ui/minimap.hpp"

#include "locale/map_titles.hpp"
#include "ui/minimap_marks.hpp"

#include <algorithm>
#include <cmath>

using namespace ui;

namespace {
// Box-filtered scale of src into a side x side image.
ro::TextureImage scale_square(const ro::TextureImage& src, int side) {
    ro::TextureImage out;
    out.width = out.height = unsigned(side);
    out.pixels.resize(std::size_t(side) * std::size_t(side));
    for (int y = 0; y < side; ++y) {
        const unsigned y0 = unsigned(y) * src.height / unsigned(side);
        const unsigned y1 = std::max(y0 + 1, unsigned(y + 1) * src.height / unsigned(side));
        for (int x = 0; x < side; ++x) {
            const unsigned x0 = unsigned(x) * src.width / unsigned(side);
            const unsigned x1 = std::max(x0 + 1, unsigned(x + 1) * src.width / unsigned(side));
            unsigned r = 0, g = 0, b = 0, a = 0, n = 0;
            for (unsigned sy = y0; sy < y1 && sy < src.height; ++sy) {
                for (unsigned sx = x0; sx < x1 && sx < src.width; ++sx) {
                    const auto& p = src.pixels[std::size_t(sy) * src.width + sx];
                    r += p[0], g += p[1], b += p[2], a += p[3], ++n;
                }
            }
            if (n) {
                out.pixels[std::size_t(y) * std::size_t(side) + std::size_t(x)] =
                    ro::Rgba{std::uint8_t(r / n), std::uint8_t(g / n), std::uint8_t(b / n), std::uint8_t(a / n)};
            }
        }
    }
    return out;
}
} // namespace

void Minimap::set_map(ro::TextureImage picture, std::uint32_t width, std::uint32_t height, std::string name) {
    map_w_ = std::max<std::uint32_t>(1, width);
    map_h_ = std::max<std::uint32_t>(1, height);
    name_ = std::move(name);
    name_cell_ = 0;
    background_ = picture.pixels.empty() ? ro::TextureImage{} : scale_square(picture, side);
    source_ = std::move(picture); // dpi-scale: for the sharper copy
}

void Minimap::set_walkable(const std::vector<bool>& walkable) {
    // A square with the map centred in it, like the shipped pictures.
    const std::uint32_t edge = std::max(map_w_, map_h_);
    const std::uint32_t left = (edge - map_w_) / 2, top = (edge - map_h_) / 2;
    ro::TextureImage cells;
    cells.width = cells.height = edge;
    cells.pixels.assign(std::size_t(edge) * edge, ro::Rgba{});
    for (std::uint32_t y = 0; y < map_h_; ++y) {
        for (std::uint32_t x = 0; x < map_w_; ++x) {
            const bool open = walkable[std::size_t(y) * map_w_ + x];
            // Image rows run from the north.
            cells.pixels[std::size_t(top + map_h_ - 1 - y) * edge + left + x] =
                open ? ro::Rgba{150, 160, 150, 255} : ro::Rgba{40, 44, 52, 255};
        }
    }
    background_ = scale_square(cells, side);
    source_ = std::move(cells); // dpi-scale
}

const ro::RasterImage& Minimap::image(const TextRenderer& text, const std::vector<Dot>& dots, std::uint32_t hero_x,
                                      std::uint32_t hero_y) {
    const int w = width(), h = height();
    if (image_.image.width != unsigned(w) || image_.image.height != unsigned(h) || ui::stale(image_.image)) {
        ui::canvas(image_.image, w, h, ro::Rgba{}); // dpi-scale
    }
    // The sharper copy of the map picture comes from the full picture.
    if (ui::stale(background_) && !source_.pixels.empty()) {
        const float s = detail_scale();
        background_.detail = {};
        if (s > 0) {
            auto sharp = scale_square(source_, int(std::lround(float(side) * s)));
            background_.detail = {s, sharp.width, sharp.height, std::move(sharp.pixels)};
        }
    }
    auto& out = image_.image;
    fill(out, 0, 0, w, h, panel);
    if (!background_.pixels.empty()) blit(out, background_, 1, 1);
    // The pictures keep the map's shape: the longer side fills the square
    // and the other is centred (the padding is magenta in the files).
    const auto place = [&](std::uint32_t x, std::uint32_t y) {
        return minimap_marks::place(x, y, map_w_, map_h_, side);
    };
    places_.clear();
    sizes_.clear();
    names_.clear();
    constexpr ro::Rgba outline{0, 0, 0, 255};
    const auto draw_dot = [&](const Dot& dot) {
        const auto [px, py] = place(dot.x, dot.y);
        int size = dot.size;
        const int half = dot.size / 2;
        if (dot.icon && dot.icon->width && dot.icon->height) {
            // MiniMapCommon.js: translate(x + w / 2, y + h / 2), drawImage(-w, -h):
            // the picture's centre on the cell.
            blit(out, *dot.icon, px - int(dot.icon->width) / 2, py - int(dot.icon->height) / 2);
            size = int(std::max(dot.icon->width, dot.icon->height));
        } else if (dot.cross) {
            // MiniMapCommon.js "Render NPC mark": a 2 x 8 bar and an 8 x 2
            // bar; here dot.size long, with a black outline.
            fill(out, px - 2, py - half - 1, 4, dot.size + 2, outline);
            fill(out, px - half - 1, py - 2, dot.size + 2, 4, outline);
            fill(out, px - 1, py - half, 2, dot.size, dot.colour);
            fill(out, px - half, py - 1, dot.size, 2, dot.colour);
        } else {
            fill(out, px - half - 1, py - half - 1, dot.size + 2, dot.size + 2, outline);
            fill(out, px - half, py - half, dot.size, dot.size, dot.colour);
        }
        if (!dot.name.empty()) {
            places_.push_back({px, py});
            sizes_.push_back(size);
            names_.push_back(dot.name);
        }
    };
    for (const auto& dot : dots) {
        if (!dot.over_hero) draw_dot(dot);
    }
    const auto [hx, hy] = place(hero_x, hero_y);
    fill(out, hx - 3, hy - 3, 7, 7, ro::Rgba{0, 0, 0, 255});
    fill(out, hx - 2, hy - 2, 5, 5, ro::Rgba{255, 255, 255, 255});
    for (const auto& dot : dots) {
        if (dot.over_hero) draw_dot(dot);
    }
    frame(out, 0, 0, w, side + 2, border);
    const auto cell = std::to_string(hero_x) + ", " + std::to_string(hero_y);
    if (name_cell_ != cell.size()) { // the room beside the numbers changed
        name_cell_ = cell.size();
        const int room = w - 8 - 8 - text.measure(cell, 11);
        shown_name_ = map_titles::end_of(name_, [&](const std::string& s) { return text.measure(s, 11) <= room; });
    }
    text_left(out, text.render(shown_name_, 11, dim), 4, h - 4);
    text_right(out, text.render(cell, 11, dim), w - 4, h - 4);
    frame(out, 0, 0, w, h, border);
    return image_;
}

std::optional<std::string> Minimap::name_at(float x, float y) const {
    if (x < 0 || y < 0 || x >= float(width()) || y >= float(side + 2)) return std::nullopt;
    const auto found = minimap_marks::hit(places_, sizes_, int(x), int(y));
    if (!found) return std::nullopt;
    return names_[*found];
}

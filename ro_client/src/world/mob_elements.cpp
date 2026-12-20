#include "world/mob_elements.hpp"

#include <algorithm>
#include <array>
#include <cmath>
#include <fstream>
#include <sstream>
#include <string>
#include <vector>

namespace mob_elements {
namespace {

struct Point {
    float x, y;
};

bool circle(Point p, float cx, float cy, float r) {
    const float dx = p.x - cx, dy = p.y - cy;
    return dx * dx + dy * dy <= r * r;
}

bool box(Point p, float x0, float y0, float x1, float y1) { return p.x >= x0 && p.x <= x1 && p.y >= y0 && p.y <= y1; }

// Even-odd rule.
template <std::size_t N>
bool polygon(Point p, const std::array<Point, N>& v) {
    bool in = false;
    for (std::size_t i = 0, j = N - 1; i < N; j = i++) {
        if ((v[i].y > p.y) != (v[j].y > p.y) &&
            p.x < (v[j].x - v[i].x) * (p.y - v[i].y) / (v[j].y - v[i].y) + v[i].x) {
            in = !in;
        }
    }
    return in;
}

// The white sign inside the badge; x, y in -1..1 of the badge's radius, y down.
bool sign(int element, Point p) {
    switch (element) {
    case 0: // neutral: a ring
        return circle(p, 0, 0, 0.55f) && !circle(p, 0, 0, 0.29f);
    case 1: // water: a drop
        return circle(p, 0, 0.22f, 0.42f) ||
               polygon(p, std::array<Point, 3>{{{0, -0.75f}, {0.39f, 0.08f}, {-0.39f, 0.08f}}});
    case 2: // earth: two mountains
        return polygon(p, std::array<Point, 5>{{{-0.72f, 0.48f}, {-0.2f, -0.6f}, {0.1f, -0.02f}, {0.32f, -0.3f}, {0.72f, 0.48f}}});
    case 3: // fire: a flame with a dark heart
        return polygon(p, std::array<Point, 10>{{{0.02f, -0.8f}, {0.3f, -0.32f}, {0.4f, -0.42f}, {0.56f, 0.1f}, {0.4f, 0.52f},
                                                 {0, 0.68f}, {-0.42f, 0.5f}, {-0.56f, 0.08f}, {-0.36f, -0.28f}, {-0.2f, -0.12f}}}) &&
               !polygon(p, std::array<Point, 4>{{{0.02f, 0.02f}, {0.2f, 0.36f}, {0, 0.6f}, {-0.2f, 0.36f}}});
    case 4: // wind: a lightning bolt (the element of thunder skills)
        return polygon(p, std::array<Point, 6>{{{0.2f, -0.78f}, {-0.45f, 0.12f}, {-0.05f, 0.12f}, {-0.22f, 0.78f}, {0.45f, -0.14f},
                                                {0.05f, -0.14f}}});
    case 5: // poison: bubbles
        return circle(p, -0.2f, 0.2f, 0.4f) || circle(p, 0.38f, -0.2f, 0.25f) || circle(p, -0.12f, -0.52f, 0.17f);
    case 6: // holy: a cross
        return box(p, -0.15f, -0.72f, 0.15f, 0.72f) || box(p, -0.5f, -0.36f, 0.5f, -0.07f);
    case 7: // dark: a crescent
        return circle(p, -0.05f, 0, 0.64f) && !circle(p, 0.24f, -0.14f, 0.52f);
    case 8: // ghost: a sheet with two eyes and a wavy hem
        return (circle(p, 0, -0.12f, 0.48f) || box(p, -0.48f, -0.12f, 0.48f, 0.38f) || circle(p, -0.32f, 0.4f, 0.16f) ||
                circle(p, 0, 0.4f, 0.16f) || circle(p, 0.32f, 0.4f, 0.16f)) &&
               !circle(p, -0.19f, -0.12f, 0.12f) && !circle(p, 0.19f, -0.12f, 0.12f);
    case 9: // undead: a skull
        return (circle(p, 0, -0.14f, 0.54f) || box(p, -0.28f, 0.2f, 0.28f, 0.66f)) && !circle(p, -0.22f, -0.1f, 0.16f) &&
               !circle(p, 0.22f, -0.1f, 0.16f) && !box(p, -0.04f, 0.46f, 0.04f, 0.66f);
    default: return false;
    }
}

constexpr std::array<std::array<float, 3>, element_count> colours{{
    {128, 128, 128}, // neutral
    {38, 112, 224},  // water
    {140, 88, 36},   // earth
    {218, 52, 26},   // fire
    {28, 150, 74},   // wind
    {140, 46, 184},  // poison
    {222, 160, 16},  // holy
    {44, 34, 76},    // dark
    {70, 160, 190},  // ghost
    {88, 98, 62},    // undead
}};

// One size of the badge, in real pixels; every pixel is the mean of 4 x 4 samples.
std::vector<ro::Rgba> paint(Element e, unsigned w, unsigned h) {
    constexpr int grid = 4;
    const auto& fill = colours[std::size_t(e.element)];
    const float sx = float(icon_w) / float(w), sy = float(icon_h) / float(h);
    constexpr float r = float(icon_w) / 2, rim = 1.0f, pip_r = 1.7f, pip_step = 4.0f;
    const float pip_y = float(icon_h) - pip_r - 0.2f, pip_x0 = r - pip_step * float(e.level - 1) / 2;
    std::vector<ro::Rgba> out(std::size_t(w) * h, ro::Rgba{0, 0, 0, 0});
    for (unsigned y = 0; y < h; ++y) {
        for (unsigned x = 0; x < w; ++x) {
            float sum[3]{}, covered = 0;
            for (int s = 0; s < grid * grid; ++s) {
                const Point p{(float(x) + (float(s % grid) + 0.5f) / grid) * sx, (float(y) + (float(s / grid) + 0.5f) / grid) * sy};
                std::array<float, 3> c{};
                bool hit = false;
                if (circle(p, r, r, r)) {
                    hit = true;
                    if (circle(p, r, r, r - rim)) {
                        c = sign(e.element, {(p.x - r) / (r - rim), (p.y - r) / (r - rim)}) ? std::array<float, 3>{255, 255, 255}
                                                                                           : fill;
                    } else {
                        c = {16, 16, 16};
                    }
                }
                for (int i = 0; i < e.level; ++i) {
                    if (!circle(p, pip_x0 + pip_step * float(i), pip_y, pip_r)) continue;
                    hit = true;
                    c = circle(p, pip_x0 + pip_step * float(i), pip_y, pip_r - 0.6f) ? std::array<float, 3>{255, 236, 140}
                                                                                   : std::array<float, 3>{16, 16, 16};
                }
                if (!hit) continue;
                covered += 1;
                for (int k = 0; k < 3; ++k) sum[k] += c[std::size_t(k)];
            }
            if (covered <= 0) continue;
            auto& to = out[std::size_t(y) * w + x];
            for (std::size_t k = 0; k < 3; ++k) to[k] = std::uint8_t(std::lround(sum[k] / covered));
            to[3] = std::uint8_t(std::lround(255 * covered / (grid * grid)));
        }
    }
    return out;
}

} // namespace

std::size_t Table::load(const std::filesystem::path& path) {
    std::ifstream in(path, std::ios::binary);
    return in ? read(in) : 0;
}

std::size_t Table::read(std::istream& in) {
    by_monster_.clear();
    std::string line;
    while (std::getline(in, line)) {
        if (line.empty() || line[0] == '#') continue;
        std::istringstream row(line);
        std::uint32_t monster = 0;
        Element e;
        if (!(row >> monster >> e.element >> e.level)) continue;
        if (e.element < 0 || e.element >= element_count || e.level < 1 || e.level > 4) continue;
        by_monster_[monster] = e;
    }
    return by_monster_.size();
}

std::optional<Element> Table::find(std::uint32_t monster) const {
    const auto found = by_monster_.find(monster);
    return found == by_monster_.end() ? std::nullopt : std::optional(found->second);
}

ro::RasterImage icon(Element e, float scale) {
    e.element = std::clamp(e.element, 0, element_count - 1);
    e.level = std::clamp(e.level, 1, 4);
    ro::RasterImage out;
    out.image.width = icon_w;
    out.image.height = icon_h;
    out.image.pixels = paint(e, icon_w, icon_h);
    out.origin_x = std::int32_t(icon_w / 2);
    out.origin_y = std::int32_t(icon_h);
    if (scale > 1.001f) {
        auto& detail = out.image.detail;
        detail.scale = scale;
        detail.width = unsigned(std::lround(float(icon_w) * scale));
        detail.height = unsigned(std::lround(float(icon_h) * scale));
        detail.pixels = paint(e, unsigned(detail.width), unsigned(detail.height));
    }
    return out;
}

} // namespace mob_elements

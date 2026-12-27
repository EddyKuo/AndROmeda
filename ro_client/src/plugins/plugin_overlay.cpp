#include "plugins/plugin_overlay.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>

namespace client::plugins {

namespace {

using control::Json;
using Corner = std::array<float, 5>;

constexpr float ring_width = 0.18f, path_width = 0.24f; // cells; own choice, thin enough to see the ground
constexpr float lift = 0.12f;                           // cells above the ground (the cursor's square is at 0.1)

std::optional<int> cell_number(const Json& value) {
    const double n = value.as_number(-1);
    if (!value.is_number() || !(n >= 0) || n > 4096 || n != std::floor(n)) return std::nullopt;
    return int(n);
}

std::string short_label(const std::string& text) {
    std::string out;
    for (const char c : text) out += static_cast<unsigned char>(c) < 0x20 ? ' ' : c;
    if (out.size() > max_label_bytes) {
        std::size_t end = max_label_bytes;
        while (end > 0 && (static_cast<unsigned char>(out[end]) & 0xc0) == 0x80) --end; // not inside a character
        out.resize(end);
    }
    return out;
}

// A point on the ground, given in cells (x.5 is a cell's middle).
std::optional<Corner> on_ground(const ro::GatMap& map, float x, float y, float cell_size) {
    const auto height = map.height_at(x * cell_size, y * cell_size, cell_size);
    if (!height) return std::nullopt;
    return Corner{x * cell_size, *height + lift * cell_size, y * cell_size, 0, 0};
}

void add_quad(std::vector<Corner>& out, const std::optional<Corner>& a, const std::optional<Corner>& b,
              const std::optional<Corner>& c, const std::optional<Corner>& d) {
    if (!a || !b || !c || !d) return;
    out.insert(out.end(), {*a, *b, *c, *b, *d, *c});
}

// A flat strip between two points, cut every half cell so that it follows the ground.
void add_strip(std::vector<Corner>& out, const ro::GatMap& map, float x0, float y0, float x1, float y1,
               float cell_size) {
    const float dx = x1 - x0, dy = y1 - y0, length = std::hypot(dx, dy);
    if (length < 0.01f) return;
    const float nx = -dy / length * path_width / 2, ny = dx / length * path_width / 2;
    const int pieces = std::clamp(int(std::ceil(length * 2)), 1, 256);
    const auto at = [&](int i, float side) {
        const float t = float(i) / float(pieces);
        return on_ground(map, x0 + dx * t + nx * side, y0 + dy * t + ny * side, cell_size);
    };
    for (int i = 0; i < pieces; ++i) add_quad(out, at(i, -1), at(i, 1), at(i + 1, -1), at(i + 1, 1));
}

} // namespace

std::vector<Mark> read_marks(const Json& overlay) {
    std::vector<Mark> out;
    for (const auto& item : overlay.as_array()) {
        if (out.size() >= max_marks) break;
        Mark mark;
        const auto& shape = item["shape"].as_string();
        mark.label = short_label(item["label"].as_string());
        mark.tone = item["tone"].as_string();
        if (shape == "path") {
            mark.shape = Mark::Shape::path;
            for (const auto& cell : item["cells"].as_array()) {
                if (mark.cells.size() >= max_path_cells) break;
                if (cell.as_array().size() != 2) continue;
                const auto x = cell_number(cell.as_array()[0]), y = cell_number(cell.as_array()[1]);
                if (x && y) mark.cells.push_back({*x, *y});
            }
            if (mark.cells.empty()) continue;
            mark.x = mark.cells.back()[0], mark.y = mark.cells.back()[1];
        } else {
            const auto x = cell_number(item["x"]), y = cell_number(item["y"]);
            if (!x || !y) continue;
            mark.x = *x, mark.y = *y;
            if (shape == "circle") {
                const double radius = item["radius"].as_number();
                if (!(radius > 0)) continue;
                mark.shape = Mark::Shape::circle, mark.radius = float(std::min(radius, double(max_radius)));
            } else if (shape != "cell") {
                continue;
            }
        }
        out.push_back(std::move(mark));
    }
    return out;
}

std::array<float, 4> tone_color(const std::string& tone, float alpha) {
    if (tone == "good") return {0.35f, 0.92f, 0.45f, alpha};
    if (tone == "warn") return {1.0f, 0.78f, 0.2f, alpha};
    if (tone == "bad") return {1.0f, 0.3f, 0.3f, alpha};
    if (tone == "dim") return {0.75f, 0.78f, 0.85f, alpha * 0.6f};
    return {0.4f, 0.75f, 1.0f, alpha};
}

std::vector<Corner> mark_triangles(const ro::GatMap& map, const Mark& mark, float cell_size) {
    std::vector<Corner> out;
    const auto middle = [](int cell) { return float(cell) + 0.5f; };
    switch (mark.shape) {
    case Mark::Shape::cell: {
        // Just inside the cell: height_at on the far border would belong to the next one.
        const float x0 = float(mark.x) + 0.04f, x1 = float(mark.x) + 0.96f;
        const float y0 = float(mark.y) + 0.04f, y1 = float(mark.y) + 0.96f;
        add_quad(out, on_ground(map, x0, y0, cell_size), on_ground(map, x1, y0, cell_size),
                 on_ground(map, x0, y1, cell_size), on_ground(map, x1, y1, cell_size));
        break;
    }
    case Mark::Shape::circle: {
        const int pieces = std::clamp(int(mark.radius * 12), 24, 240);
        const auto at = [&](int i, float radius) {
            const float angle = float(i % pieces) / float(pieces) * 2 * std::numbers::pi_v<float>;
            return on_ground(map, middle(mark.x) + std::cos(angle) * radius, middle(mark.y) + std::sin(angle) * radius,
                             cell_size);
        };
        const float inner = std::max(0.f, mark.radius - ring_width);
        for (int i = 0; i < pieces; ++i) {
            add_quad(out, at(i, inner), at(i, mark.radius), at(i + 1, inner), at(i + 1, mark.radius));
        }
        break;
    }
    case Mark::Shape::path:
        for (std::size_t i = 1; i < mark.cells.size(); ++i) {
            const auto &a = mark.cells[i - 1], &b = mark.cells[i];
            add_strip(out, map, middle(a[0]), middle(a[1]), middle(b[0]), middle(b[1]), cell_size);
        }
        break;
    }
    return out;
}

std::optional<std::array<float, 3>> label_place(const ro::GatMap& map, const Mark& mark, float cell_size) {
    const auto at = on_ground(map, float(mark.x) + 0.5f, float(mark.y) + 0.5f, cell_size);
    if (!at) return std::nullopt;
    return std::array<float, 3>{(*at)[0], (*at)[1], (*at)[2]};
}

} // namespace client::plugins

#include "ui/window_chrome.hpp"

#include <algorithm>
#include <cmath>

namespace window_chrome {

std::array<float, 4> close_box(float x, float y, float w) {
    return {x + w - close_margin - close_size, y + close_margin, close_size, close_size};
}

bool on_close_box(float x, float y, float w, float px, float py) {
    const auto box = close_box(x, y, w);
    return px >= box[0] && py >= box[1] && px < box[0] + box[2] && py < box[1] + box[3];
}

std::array<float, 3> hue_rgb(float hue) {
    hue -= std::floor(hue);
    const auto channel = [&](float offset) {
        const float k = std::fmod(offset + hue * 6, 6.0f);
        return std::clamp(std::min(k, 4 - k), 0.0f, 1.0f) ;
    };
    // hsv(h, 1, 1): v - v*s*max(0, min(k, 4 - k, 1)), k = (n + h*6) mod 6.
    return {1 - channel(5), 1 - channel(3), 1 - channel(1)};
}

float perimeter_share(float x, float y, float w, float h, float px, float py) {
    const float total = 2 * (w + h);
    if (total <= 0) return 0;
    // The nearest edge: top (left to right), right (down), bottom (right to
    // left), left (up).
    const float dt = std::abs(py - y), dr = std::abs(px - (x + w)), db = std::abs(py - (y + h)), dl = std::abs(px - x);
    float along = 0;
    if (dt <= dr && dt <= db && dt <= dl) along = std::clamp(px - x, 0.0f, w);
    else if (dr <= db && dr <= dl) along = w + std::clamp(py - y, 0.0f, h);
    else if (db <= dl) along = w + h + std::clamp(x + w - px, 0.0f, w);
    else along = 2 * w + h + std::clamp(y + h - py, 0.0f, h);
    return along / total;
}

std::vector<Vertex> neon_outline(float x, float y, float w, float h, double seconds, Part part) {
    std::vector<Vertex> out;
    if (w <= 0 || h <= 0) return out;
    // Points round the outline, clockwise from the top-left corner, about
    // every 12 px, each with its outward direction (corners: diagonal).
    struct Point {
        float px, py, nx, ny;
    };
    std::vector<Point> points;
    const auto edge = [&](float ax, float ay, float bx, float by, float nx, float ny, float cnx, float cny) {
        // round-corners: the window's corner is cut (ui::corner_cut), so the
        // line goes round the cut: one point on the previous edge and one on
        // this edge, corner_cut from the corner, each leaning towards the
        // other edge's outward direction.
        const float px = cnx - nx, py = cny - ny; // the previous edge's outward direction
        const auto lean = [](float ax_, float ay_, float bx_, float by_) {
            const float lx = 0.92f * ax_ + 0.38f * bx_, ly = 0.92f * ay_ + 0.38f * by_;
            const float len = std::hypot(lx, ly);
            return std::array<float, 2>{lx / len, ly / len};
        };
        const auto on_previous = lean(px, py, nx, ny), on_this = lean(nx, ny, px, py);
        points.push_back({ax - nx * corner_cut, ay - ny * corner_cut, on_previous[0], on_previous[1]});
        points.push_back({ax - px * corner_cut, ay - py * corner_cut, on_this[0], on_this[1]});
        const float length = std::hypot(bx - ax, by - ay);
        const int steps = std::max(1, int(length / 12));
        for (int i = 1; i < steps; ++i) {
            const float t = float(i) / float(steps);
            points.push_back({ax + (bx - ax) * t, ay + (by - ay) * t, nx, ny});
        }
    };
    edge(x, y, x + w, y, 0, -1, -1, -1);             // top, from top-left
    edge(x + w, y, x + w, y + h, 1, 0, 1, -1);       // right, from top-right
    edge(x + w, y + h, x, y + h, 0, 1, 1, 1);        // bottom, from bottom-right
    edge(x, y + h, x, y, -1, 0, -1, 1);              // left, from bottom-left
    const float turn = float(std::fmod(seconds / turn_seconds, 1.0));
    const auto colour = [&](const Point& p, float alpha) {
        // The hues go round once per turn_seconds (clockwise); a brighter
        // stretch rides along with them.
        const float share = perimeter_share(x, y, w, h, p.px, p.py);
        const auto rgb = hue_rgb(share - turn);
        const float pulse = 0.65f + 0.35f * std::cos(6.2831853f * (share - turn) * 2);
        return std::array<float, 4>{rgb[0] * pulse + (1 - pulse) * 0.3f, rgb[1] * pulse + (1 - pulse) * 0.3f,
                                    rgb[2] * pulse + (1 - pulse) * 0.3f, alpha};
    };
    const auto band = [&](float from, float to, float alpha_from, float alpha_to) {
        for (std::size_t i = 0; i < points.size(); ++i) {
            const auto& a = points[i];
            const auto& b = points[(i + 1) % points.size()];
            const Vertex a0{a.px + a.nx * from, a.py + a.ny * from, colour(a, alpha_from)};
            const Vertex a1{a.px + a.nx * to, a.py + a.ny * to, colour(a, alpha_to)};
            const Vertex b0{b.px + b.nx * from, b.py + b.ny * from, colour(b, alpha_from)};
            const Vertex b1{b.px + b.nx * to, b.py + b.ny * to, colour(b, alpha_to)};
            out.insert(out.end(), {a0, a1, b0, b0, a1, b1});
        }
    };
    if (part == Part::line) band(-core_in, core_out, 1.0f, 1.0f); // the line on the edge
    else band(-core_in, core_out + glow, 0.85f, 0.0f);            // the glow, from the line outwards
    return out;
}

} // namespace window_chrome

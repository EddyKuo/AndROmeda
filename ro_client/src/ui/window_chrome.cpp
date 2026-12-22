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

namespace {

bool glow_on_ = true;
Style glow_style_ = Style::rainbow;

constexpr float tau = 6.2831853f;

float frac(double v) { return float(v - std::floor(v)); }

// Distance from a to b going round the outline backwards (0..1): how far
// behind the head `a` a point `b` is.
float behind(float head, float share) { return frac(double(head) - double(share)); }

// A small repeatable noise in 0..1 for an integer step (the neon tube flicker).
float noise(long long n) {
    unsigned long long v = static_cast<unsigned long long>(n) * 6364136223846793005ull + 1442695040888963407ull;
    v ^= v >> 33;
    v *= 0xff51afd7ed558ccdull;
    v ^= v >> 33;
    return float(v % 10000) / 10000.0f;
}

std::array<float, 3> mix(std::array<float, 3> a, std::array<float, 3> b, float t) {
    return {a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t};
}

std::array<float, 3> scaled(std::array<float, 3> c, float k) { return {c[0] * k, c[1] * k, c[2] * k}; }

std::array<float, 3> one_style(Style style, float share, double seconds) {
    switch (style) {
    case Style::rainbow:
    default: {
        // The hues go round once per turn_seconds (clockwise); a brighter
        // stretch rides along with them.
        const float turn = float(std::fmod(seconds / turn_seconds, 1.0));
        const auto rgb = hue_rgb(share - turn);
        const float pulse = 0.65f + 0.35f * std::cos(tau * (share - turn) * 2);
        return {rgb[0] * pulse + (1 - pulse) * 0.3f, rgb[1] * pulse + (1 - pulse) * 0.3f,
                rgb[2] * pulse + (1 - pulse) * 0.3f};
    }
    case Style::breathe: {
        // One colour all round, its hue drifting once a minute, the light
        // swelling and fading every 3.5 s.
        const auto rgb = hue_rgb(frac(seconds / 60.0));
        const float breath = 0.35f + 0.65f * (0.5f - 0.5f * std::cos(tau * frac(seconds / 3.5)));
        return scaled(mix(rgb, {1, 1, 1}, 0.15f), breath);
    }
    case Style::comet: {
        // Two bright heads chase each other round a dim blue line, each
        // with a fading tail; one turn every 3 s.
        const float head = frac(seconds / 3.0);
        const auto tail = [&](float h) {
            const float d = behind(h, share);
            return std::exp(-d * 14.0f);
        };
        const float k = std::max(tail(head), tail(frac(double(head) + 0.5)));
        const std::array<float, 3> base{0.05f, 0.12f, 0.3f}, bright{0.75f, 0.95f, 1.0f};
        return mix(base, bright, k);
    }
    case Style::dual: {
        // Pink and cyan, two of each round the window, sliding slowly.
        const float t = 0.5f + 0.5f * std::cos(tau * (share * 2 - float(seconds / 8.0)));
        return mix({1.0f, 0.2f, 0.75f}, {0.1f, 0.9f, 1.0f}, t);
    }
    case Style::flicker: {
        // A steady pink neon tube that now and then stutters: most 0.1 s
        // steps are fully lit, a few go dark or dim.
        const long long step = static_cast<long long>(std::floor(seconds * 10));
        const long long burst = step / 40; // a stutter at most once every 4 s
        float level = 1.0f;
        if (noise(burst) < 0.6f) {
            const long long in_burst = step % 40;
            if (in_burst < 6) level = noise(step * 7 + 3) < 0.5f ? 0.15f : 0.7f;
        }
        const float hum = 0.93f + 0.07f * std::sin(float(seconds) * 50.0f);
        return scaled({1.0f, 0.25f, 0.6f}, level * hum);
    }
    case Style::aurora: {
        // Green, teal and violet waves drifting round, like a northern sky.
        const float a = std::sin(tau * (share * 3 + float(seconds / 9.0)));
        const float b = std::sin(tau * (share * 5 - float(seconds / 13.0)) + 1.3f);
        const float t = 0.5f + 0.25f * a + 0.25f * b; // 0..1
        const std::array<float, 3> green{0.2f, 1.0f, 0.55f}, teal{0.1f, 0.65f, 0.9f}, violet{0.6f, 0.3f, 1.0f};
        const auto c = t < 0.5f ? mix(green, teal, t * 2) : mix(teal, violet, (t - 0.5f) * 2);
        return scaled(c, 0.55f + 0.45f * (0.5f + 0.5f * a));
    }
    case Style::fire: {
        // Red to yellow flames licking round, flickering.
        const float wave = 0.5f + 0.5f * std::sin(tau * (share * 6 - float(seconds * 0.9)));
        const float lick = 0.5f + 0.5f * std::sin(tau * (share * 17 + float(seconds * 2.3)) + 0.7f);
        const float heat = std::clamp(0.25f + 0.55f * wave + 0.3f * lick - 0.15f, 0.0f, 1.0f);
        const std::array<float, 3> ember{0.55f, 0.04f, 0.0f}, flame{1.0f, 0.45f, 0.0f}, tip{1.0f, 0.9f, 0.35f};
        return heat < 0.6f ? mix(ember, flame, heat / 0.6f) : mix(flame, tip, (heat - 0.6f) / 0.4f);
    }
    }
}

} // namespace

const char* style_name(int style) {
    static const char* const names[style_count]{"彩虹旋轉", "呼吸", "流星", "雙色", "霓虹燈管", "極光", "火焰", "輪替"};
    return names[int(style_from(style))];
}

Style style_from(int style) { return style >= 0 && style < style_count ? Style(style) : Style::rainbow; }

std::array<float, 3> style_rgb(Style style, float share, double seconds) {
    if (style != Style::cycle) return one_style(style, share, seconds);
    // cycle: every style but cycle itself, cycle_seconds each, the next one
    // fading in over the last cycle_fade_seconds.
    constexpr int shown = style_count - 1;
    const double at = seconds / cycle_seconds;
    const long long index = static_cast<long long>(std::floor(at));
    const auto now = Style(int(((index % shown) + shown) % shown));
    const auto next = Style(int((((index + 1) % shown) + shown) % shown));
    const double into = (at - double(index)) * cycle_seconds;
    const float fade = float(std::clamp((into - (cycle_seconds - cycle_fade_seconds)) / cycle_fade_seconds, 0.0, 1.0));
    const auto a = one_style(now, share, seconds);
    return fade > 0 ? mix(a, one_style(next, share, seconds), fade) : a;
}

void set_glow(bool on, int style) {
    glow_on_ = on;
    glow_style_ = style_from(style);
}

bool glow_on() { return glow_on_; }

Style glow_style() { return glow_style_; }

std::vector<Vertex> neon_outline(float x, float y, float w, float h, double seconds, Part part, Style style) {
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
    const auto colour = [&](const Point& p, float alpha) {
        const auto rgb = style_rgb(style, perimeter_share(x, y, w, h, p.px, p.py), seconds);
        return std::array<float, 4>{rgb[0], rgb[1], rgb[2], alpha};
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

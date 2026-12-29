#include "ui/ui.hpp"

#include "ui/ui_scale.hpp"

#include <algorithm>
#include <cmath>
#include <iterator>
#include <utility>

namespace ui {

namespace {

// dpi-scale: an image's sharper copy (ro::TextureDetail), when it has one.
bool has_detail(const ro::TextureImage& image) {
    return image.detail.scale > 0 && image.detail.pixels.size() == std::size_t(image.detail.width) * image.detail.height;
}

void fill_pixels(std::vector<ro::Rgba>& pixels, int width, int height, int x0, int x1, int y0, int y1,
                 ro::Rgba color) {
    for (int row = std::max(y0, 0); row < std::min(y1, height); ++row) {
        for (int col = std::max(x0, 0); col < std::min(x1, width); ++col) {
            pixels[std::size_t(row) * std::size_t(width) + std::size_t(col)] = color;
        }
    }
}

void blend(ro::Rgba& d, const ro::Rgba& s) {
    const unsigned a = s[3], inv = 255 - a;
    for (int c = 0; c < 3; ++c) d[c] = std::uint8_t((s[c] * a + d[c] * inv) / 255);
    d[3] = std::uint8_t(std::min(255u, a + d[3] * inv / 255));
}

void blend_pixels(std::vector<ro::Rgba>& dst, int dst_w, int dst_h, const std::vector<ro::Rgba>& src, int src_w,
                  int src_h, int x, int y) {
    for (int row = 0; row < src_h; ++row) {
        const int ty = y + row;
        if (ty < 0 || ty >= dst_h) continue;
        for (int col = 0; col < src_w; ++col) {
            const int tx = x + col;
            if (tx < 0 || tx >= dst_w) continue;
            const auto& s = src[std::size_t(row) * std::size_t(src_w) + std::size_t(col)];
            if (!s[3]) continue;
            blend(dst[std::size_t(ty) * std::size_t(dst_w) + std::size_t(tx)], s);
        }
    }
}

// src scaled to w x h (nearest for whole-number scales, which keeps pixel art
// crisp; bilinear on premultiplied colour otherwise).
std::vector<ro::Rgba> resample(const ro::TextureImage& src, int w, int h) {
    std::vector<ro::Rgba> out(std::size_t(std::max(w, 0)) * std::size_t(std::max(h, 0)));
    if (!src.width || !src.height || w <= 0 || h <= 0) return out;
    const float kx = float(src.width) / float(w), ky = float(src.height) / float(h);
    const bool whole = w % int(src.width) == 0 && h % int(src.height) == 0;
    const auto at = [&](int x, int y) -> const ro::Rgba& {
        x = std::clamp(x, 0, int(src.width) - 1);
        y = std::clamp(y, 0, int(src.height) - 1);
        return src.pixels[std::size_t(y) * src.width + std::size_t(x)];
    };
    for (int y = 0; y < h; ++y) {
        for (int x = 0; x < w; ++x) {
            auto& d = out[std::size_t(y) * std::size_t(w) + std::size_t(x)];
            if (whole) {
                d = at(int(float(x) * kx), int(float(y) * ky));
                continue;
            }
            const float fx = (float(x) + 0.5f) * kx - 0.5f, fy = (float(y) + 0.5f) * ky - 0.5f;
            const int x0 = int(std::floor(fx)), y0 = int(std::floor(fy));
            const float ax = fx - float(x0), ay = fy - float(y0);
            const ro::Rgba* p[4]{&at(x0, y0), &at(x0 + 1, y0), &at(x0, y0 + 1), &at(x0 + 1, y0 + 1)};
            const float wgt[4]{(1 - ax) * (1 - ay), ax * (1 - ay), (1 - ax) * ay, ax * ay};
            float alpha = 0, rgb[3]{};
            for (int k = 0; k < 4; ++k) {
                const float a = float((*p[k])[3]) * wgt[k];
                alpha += a;
                for (int c = 0; c < 3; ++c) rgb[c] += float((*p[k])[c]) * a;
            }
            if (alpha <= 0) continue;
            for (int c = 0; c < 3; ++c) d[c] = std::uint8_t(std::clamp(rgb[c] / alpha + 0.5f, 0.f, 255.f));
            d[3] = std::uint8_t(std::clamp(alpha + 0.5f, 0.f, 255.f));
        }
    }
    return out;
}

} // namespace

std::pair<int, int> detail_span(int start, int length, float scale) {
    const int a = int(std::lround(float(start) * scale));
    // Lines and frames (1-2 pixels) keep one thickness wherever they are.
    if (length <= 2) return {a, a + std::max(1, int(std::lround(float(length) * scale)))};
    return {a, int(std::lround(float(start + length) * scale))};
}

float detail_scale() {
    const float s = ui_scale::current();
    return std::abs(s - 1) < 0.01f ? 0.f : s;
}

namespace {
int opacity_percent = default_opacity;
int solid = 0; // Opaque objects alive

// A window image's fill colour with its alpha times the image's opacity.
ro::Rgba see_through(const ro::TextureImage& image, ro::Rgba color) {
    const int percent = image.detail.opacity;
    if (percent > 0 && percent < 100) color[3] = std::uint8_t(color[3] * percent / 100);
    return color;
}

void paint(ro::TextureImage& image, int x, int y, int w, int h, ro::Rgba color);
} // namespace

void set_window_opacity(int percent) { opacity_percent = std::clamp(percent, 10, 100); }

int window_opacity() { return opacity_percent; }

Opaque::Opaque() { ++solid; }
Opaque::~Opaque() { --solid; }

int next_opacity(int percent) {
    const auto* at = std::find(std::begin(opacity_choices), std::end(opacity_choices), percent);
    if (at == std::end(opacity_choices) || ++at == std::end(opacity_choices)) return opacity_choices[0];
    return *at;
}

void canvas(ro::TextureImage& image, int width, int height, ro::Rgba color) {
    image.width = unsigned(std::max(width, 0));
    image.height = unsigned(std::max(height, 0));
    image.detail = {};
    image.detail.opacity = solid ? 0 : opacity_percent; // window-alpha; 0: not see-through
    color = see_through(image, color);
    image.pixels.assign(std::size_t(image.width) * image.height, color);
    if (const float s = detail_scale(); s > 0) {
        image.detail.scale = s;
        image.detail.width = unsigned(std::lround(float(image.width) * s));
        image.detail.height = unsigned(std::lround(float(image.height) * s));
        image.detail.pixels.assign(std::size_t(image.detail.width) * image.detail.height, color);
    }
}

bool stale(const ro::TextureImage& image) {
    if (!image.width) return false;
    if (image.detail.opacity && image.detail.opacity != opacity_percent) return true; // window-alpha
    return std::abs(image.detail.scale - detail_scale()) > 0.001f;
}

void add_detail(ro::TextureImage& image) {
    const int opacity = image.detail.opacity; // window-alpha: still the same window image
    image.detail = {};
    image.detail.opacity = opacity;
    const float s = detail_scale();
    if (s <= 0 || !image.width || !image.height) return;
    image.detail.scale = s;
    image.detail.width = unsigned(std::lround(float(image.width) * s));
    image.detail.height = unsigned(std::lround(float(image.height) * s));
    image.detail.pixels = resample(image, int(image.detail.width), int(image.detail.height));
}

void fill(ro::TextureImage& image, int x, int y, int w, int h, ro::Rgba color) {
    paint(image, x, y, w, h, see_through(image, color));
}

namespace {
void paint(ro::TextureImage& image, int x, int y, int w, int h, ro::Rgba color) {
    for (int row = std::max(y, 0); row < std::min(y + h, int(image.height)); ++row) {
        for (int col = std::max(x, 0); col < std::min(x + w, int(image.width)); ++col) {
            image.pixels[std::size_t(row) * image.width + std::size_t(col)] = color;
        }
    }
    if (has_detail(image) && w > 0 && h > 0) {
        const auto [x0, x1] = detail_span(x, w, image.detail.scale);
        const auto [y0, y1] = detail_span(y, h, image.detail.scale);
        fill_pixels(image.detail.pixels, int(image.detail.width), int(image.detail.height), x0, x1, y0, y1, color);
    }
}
} // namespace

namespace {
// round-corners: cut one corner of a pixel buffer the way twRO's window
// pieces are cut (data/texture/유저인터페이스/basic_interface/titlebar_left.bmp,
// titlebar_right.bmp, btnbar_left.bmp, btnbar_right.bmp: magenta, i.e.
// transparent, on 2 pixels of the outer row and 1 of the next), and draw
// the outline along the cut. `scale` is pixels per logical pixel (the
// sharper copy): the test is on pixel centres in logical units, so the cut
// keeps its shape at every scale.
void cut_corner(std::vector<ro::Rgba>& pixels, int width, int height, float scale, bool right, bool bottom,
                ro::Rgba color) {
    const int reach = int(std::ceil(float(corner_cut + 1) * scale));
    for (int dy = 0; dy < std::min(reach, height); ++dy) {
        for (int dx = 0; dx < std::min(reach, width); ++dx) {
            const float sum = (float(dx) + 0.5f) / scale + (float(dy) + 0.5f) / scale;
            if (sum >= float(corner_cut) + 1.5f) continue;
            const int px = right ? width - 1 - dx : dx;
            const int py = bottom ? height - 1 - dy : dy;
            auto& pixel = pixels[std::size_t(py) * std::size_t(width) + std::size_t(px)];
            pixel = sum < float(corner_cut) + 0.5f ? ro::Rgba{0, 0, 0, 0} : color;
        }
    }
}

void round_corners(ro::TextureImage& image, ro::Rgba color) {
    for (const bool right : {false, true}) {
        for (const bool bottom : {false, true}) {
            cut_corner(image.pixels, int(image.width), int(image.height), 1.f, right, bottom, color);
            if (has_detail(image)) {
                cut_corner(image.detail.pixels, int(image.detail.width), int(image.detail.height),
                           image.detail.scale, right, bottom, color);
            }
        }
    }
}
} // namespace

// window-alpha: frames stay opaque, so a see-through window keeps its outline.
// round-corners: a frame round the whole image is a window's outline, so its
// corners are cut like the original client's windows.
void frame(ro::TextureImage& image, int x, int y, int w, int h, ro::Rgba color) {
    paint(image, x, y, w, 1, color);
    paint(image, x, y + h - 1, w, 1, color);
    paint(image, x, y, 1, h, color);
    paint(image, x + w - 1, y, 1, h, color);
    if (x == 0 && y == 0 && w == int(image.width) && h == int(image.height) && w > 2 * (corner_cut + 1) &&
        h > 2 * (corner_cut + 1)) {
        round_corners(image, color);
    }
}

void blit(ro::TextureImage& image, const ro::TextureImage& src, int x, int y) {
    for (unsigned row = 0; row < src.height; ++row) {
        const int ty = y + int(row);
        if (ty < 0 || ty >= int(image.height)) continue;
        for (unsigned col = 0; col < src.width; ++col) {
            const int tx = x + int(col);
            if (tx < 0 || tx >= int(image.width)) continue;
            const auto& s = src.pixels[std::size_t(row) * src.width + col];
            if (!s[3]) continue;
            blend(image.pixels[std::size_t(ty) * image.width + std::size_t(tx)], s);
        }
    }
    if (!has_detail(image) || !src.width || !src.height) return;
    // dpi-scale: the sharper copy gets the source's own sharper copy when it
    // has one at this scale (text), else the source enlarged (icons, sprites).
    const float s = image.detail.scale;
    const int dx = int(std::lround(float(x) * s)), dy = int(std::lround(float(y) * s));
    auto& d = image.detail;
    if (has_detail(src) && std::abs(src.detail.scale - s) < 0.001f) {
        blend_pixels(d.pixels, int(d.width), int(d.height), src.detail.pixels, int(src.detail.width),
                     int(src.detail.height), dx, dy);
        return;
    }
    const int w = int(std::lround(float(src.width) * s)), h = int(std::lround(float(src.height) * s));
    if (dx >= int(d.width) || dy >= int(d.height) || dx + w <= 0 || dy + h <= 0) return;
    blend_pixels(d.pixels, int(d.width), int(d.height), resample(src, w, h), w, h, dx, dy);
}

void blit_part(ro::TextureImage& image, const ro::TextureImage& src, int x, int y, int sx, int sy, int sw, int sh) {
    sx = std::max(sx, 0);
    sy = std::max(sy, 0);
    sw = std::min(sw, int(src.width) - sx);
    sh = std::min(sh, int(src.height) - sy);
    if (sw <= 0 || sh <= 0) return;
    ro::TextureImage part;
    part.width = unsigned(sw);
    part.height = unsigned(sh);
    part.pixels.resize(std::size_t(sw) * std::size_t(sh));
    for (int row = 0; row < sh; ++row) {
        std::copy_n(src.pixels.begin() + std::ptrdiff_t(std::size_t(sy + row) * src.width + std::size_t(sx)), sw,
                    part.pixels.begin() + std::ptrdiff_t(std::size_t(row) * std::size_t(sw)));
    }
    // dpi-scale: the same part of the source's sharper copy.
    if (has_detail(src)) {
        const float s = src.detail.scale;
        const auto [x0, x1] = detail_span(sx, sw, s);
        const auto [y0, y1] = detail_span(sy, sh, s);
        const int dx0 = std::max(x0, 0), dy0 = std::max(y0, 0);
        const int dx1 = std::min(x1, int(src.detail.width)), dy1 = std::min(y1, int(src.detail.height));
        if (dx1 > dx0 && dy1 > dy0) {
            part.detail.scale = s;
            part.detail.width = unsigned(dx1 - dx0);
            part.detail.height = unsigned(dy1 - dy0);
            part.detail.pixels.resize(std::size_t(part.detail.width) * part.detail.height);
            for (int row = dy0; row < dy1; ++row) {
                std::copy_n(src.detail.pixels.begin() +
                                std::ptrdiff_t(std::size_t(row) * src.detail.width + std::size_t(dx0)),
                            dx1 - dx0,
                            part.detail.pixels.begin() + std::ptrdiff_t(std::size_t(row - dy0) * part.detail.width));
            }
        }
    }
    blit(image, part, x, y);
}

void shade(ro::TextureImage& image, int x, int y, int w, int h, int numerator, int denominator) {
    if (denominator <= 0) return;
    const auto apply = [&](std::vector<ro::Rgba>& pixels, int width, int height, int x0, int x1, int y0, int y1) {
        for (int row = std::max(y0, 0); row < std::min(y1, height); ++row) {
            for (int col = std::max(x0, 0); col < std::min(x1, width); ++col) {
                auto& c = pixels[std::size_t(row) * std::size_t(width) + std::size_t(col)];
                for (int k = 0; k < 3; ++k) c[std::size_t(k)] = std::uint8_t(c[std::size_t(k)] * numerator / denominator);
            }
        }
    };
    apply(image.pixels, int(image.width), int(image.height), x, x + w, y, y + h);
    if (has_detail(image) && w > 0 && h > 0) {
        const auto [x0, x1] = detail_span(x, w, image.detail.scale);
        const auto [y0, y1] = detail_span(y, h, image.detail.scale);
        apply(image.detail.pixels, int(image.detail.width), int(image.detail.height), x0, x1, y0, y1);
    }
}

void cooldown_fan(ro::TextureImage& image, int x, int y, int w, int h, float passed) {
    // rustnarok-client src/main.rs cooldown_fan (MIT): black at alpha 170
    // from `passed` of a turn clockwise round to 12 o'clock.
    const auto apply = [&](std::vector<ro::Rgba>& pixels, int width, int height, int x0, int x1, int y0, int y1) {
        const float cx = float(x0 + x1) / 2, cy = float(y0 + y1) / 2;
        constexpr float tau = 6.28318530718f;
        for (int row = std::max(y0, 0); row < std::min(y1, height); ++row) {
            for (int col = std::max(x0, 0); col < std::min(x1, width); ++col) {
                const float dx = float(col) + 0.5f - cx, dy = float(row) + 0.5f - cy;
                float turned = std::atan2(dx, -dy) / tau;
                if (turned < 0) turned += 1;
                if (turned < passed) continue;
                blend(pixels[std::size_t(row) * std::size_t(width) + std::size_t(col)], ro::Rgba{0, 0, 0, 170});
            }
        }
    };
    apply(image.pixels, int(image.width), int(image.height), x, x + w, y, y + h);
    if (has_detail(image) && w > 0 && h > 0) {
        const auto [x0, x1] = detail_span(x, w, image.detail.scale);
        const auto [y0, y1] = detail_span(y, h, image.detail.scale);
        apply(image.detail.pixels, int(image.detail.width), int(image.detail.height), x0, x1, y0, y1);
    }
}

void fade(ro::TextureImage& image, int numerator, int denominator) {
    if (denominator <= 0) return;
    for (auto& p : image.pixels) p[3] = std::uint8_t(p[3] * numerator / denominator);
    for (auto& p : image.detail.pixels) p[3] = std::uint8_t(p[3] * numerator / denominator);
}

void text_at(ro::TextureImage& image, const ro::RasterImage& text, int cx, int bottom) {
    blit(image, text.image, cx - text.origin_x, bottom - text.origin_y);
}
void text_left(ro::TextureImage& image, const ro::RasterImage& text, int x, int bottom) {
    blit(image, text.image, x, bottom - text.origin_y);
}
void text_right(ro::TextureImage& image, const ro::RasterImage& text, int x, int bottom) {
    blit(image, text.image, x - int(text.image.width), bottom - text.origin_y);
}

void bar(ro::TextureImage& image, int x, int y, int w, int h, double ratio, ro::Rgba color) {
    fill(image, x, y, w, h, bar_bg);
    const int filled = int(std::clamp(ratio, 0.0, 1.0) * double(w - 2) + 0.5);
    paint(image, x + 1, y + 1, filled, h - 2, color); // window-alpha: the value stays opaque
    frame(image, x, y, w, h, slot_edge);
}

namespace {
std::function<std::string(const std::string&)>& hint_filter() {
    static std::function<std::string(const std::string&)> filter;
    return filter;
}
} // namespace

void set_hint_filter(std::function<std::string(const std::string&)> filter) { hint_filter() = std::move(filter); }

std::string filter_hint(const std::string& hint) {
    return hint.empty() || !hint_filter() ? hint : hint_filter()(hint);
}

ro::RasterImage window(const TextRenderer& text, int width, int height, const std::string& title,
                       const std::string& raw_hint) {
    const std::string hint = filter_hint(raw_hint); // ui-polish
    ro::RasterImage result;
    auto& out = result.image;
    canvas(out, width, height, panel); // dpi-scale
    fill(out, 0, 0, width, title_h, title_bar);
    text_left(out, text.render(title, 14, white), pad, title_h - 5);
    // window-chrome: left of the close box drawn over the corner (client_chrome.cpp).
    if (!hint.empty()) text_right(out, text.render(hint, 12, dim), width - pad - 20, title_h - 6);
    frame(out, 0, 0, width, height, border);
    return result;
}

ro::RasterImage tooltip(const TextRenderer& text, const std::vector<std::string>& lines) {
    std::vector<ro::RasterImage> rendered;
    int w = 0, h = 6;
    for (std::size_t i = 0; i < lines.size(); ++i) {
        rendered.push_back(text.render(lines[i], 13, i == 0 ? white : dim));
        w = std::max(w, int(rendered.back().image.width));
        h += int(rendered.back().image.height);
    }
    ro::RasterImage box;
    canvas(box.image, w + 12, h, ro::Rgba{16, 18, 26, 235}); // dpi-scale
    // Not see-through like the windows (window-alpha): a box full of small
    // text has to stay readable over bright ground.
    box.image.detail.opacity = 0;
    fill(box.image, 0, 0, int(box.image.width), int(box.image.height), ro::Rgba{16, 18, 26, 235});
    frame(box.image, 0, 0, int(box.image.width), int(box.image.height), border);
    int y = 3;
    for (const auto& line : rendered) {
        y += int(line.image.height);
        text_left(box.image, line, 6, y);
    }
    return box;
}

bool Placement::start_drag(float mx, float my, int width) {
    if (!visible || mx < x || my < y || mx >= x + float(width) || my >= y + float(title_h)) return false;
    dragging = true;
    drag_dx = mx - x;
    drag_dy = my - y;
    return true;
}

void Placement::drag_to(float mx, float my, int width, int height, int screen_w, int screen_h) {
    if (!dragging) return;
    x = std::clamp(mx - drag_dx, 0.f, float(std::max(0, screen_w - width)));
    y = std::clamp(my - drag_dy, 0.f, float(std::max(0, screen_h - height)));
}

void Placement::keep_inside(int width, int height, int screen_w, int screen_h) {
    x = std::clamp(x, 0.f, float(std::max(0, screen_w - width)));
    y = std::clamp(y, 0.f, float(std::max(0, screen_h - height)));
}

std::string fitted(const TextRenderer& text, const std::string& label, int size, int room) {
    if (text.measure(label, size) <= room) return label;
    std::string shown = label;
    while (!shown.empty()) {
        while (shown.size() > 1 && (static_cast<unsigned char>(shown.back()) & 0xc0) == 0x80) shown.pop_back();
        shown.pop_back();
        if (text.measure(shown + "…", size) <= room) break;
    }
    return shown + "…";
}

} // namespace ui

#include "render/text.hpp"

#include "ui/ui.hpp"

#define STB_TRUETYPE_IMPLEMENTATION
#include <stb_truetype.h>

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <fstream>
#include <iterator>
#include <stdexcept>

struct TextRenderer::Font {
    std::vector<unsigned char> data;
    stbtt_fontinfo info{};
};

namespace {

std::vector<char32_t> codepoints(std::string_view text) {
    std::vector<char32_t> result;
    for (std::size_t i = 0; i < text.size();) {
        const auto c = static_cast<unsigned char>(text[i]);
        std::size_t extra = c < 0x80 ? 0 : (c & 0xe0) == 0xc0 ? 1 : (c & 0xf0) == 0xe0 ? 2 : (c & 0xf8) == 0xf0 ? 3 : 4;
        char32_t value = extra == 0 ? c : extra == 1 ? c & 0x1f : extra == 2 ? c & 0x0f : c & 0x07;
        bool ok = extra < 4;
        for (std::size_t k = 1; ok && k <= extra; ++k) {
            if (i + k >= text.size()) {
                ok = false;
                break;
            }
            const auto next = static_cast<unsigned char>(text[i + k]);
            ok = (next & 0xc0) == 0x80;
            value = (value << 6) | (next & 0x3f);
        }
        result.push_back(ok ? value : U'?');
        i += ok ? extra + 1 : 1;
    }
    return result;
}

// review client#6: stb_truetype reads the headers without a length. The first
// 16 bytes (a .ttc header for face 0), the face's table directory and every
// table it lists must lie inside the file; an empty or cut-off file fails here.
bool tables_fit(const std::vector<unsigned char>& data, int offset) {
    const auto at = [&](std::uint64_t i, int bytes) {
        std::uint64_t value = 0;
        for (int k = 0; k < bytes; ++k) value = value << 8 | data[std::size_t(i) + k];
        return value;
    };
    const std::uint64_t size = data.size();
    if (offset < 0 || std::uint64_t(offset) + 12 > size) return false;
    const auto tables = at(std::uint64_t(offset) + 4, 2);
    const auto directory = std::uint64_t(offset) + 12;
    if (directory + 16 * tables > size) return false;
    for (std::uint64_t i = 0; i < tables; ++i) {
        const auto entry = directory + 16 * i;
        if (at(entry + 8, 4) + at(entry + 12, 4) > size) return false;
    }
    return true;
}

} // namespace

TextRenderer::TextRenderer(const std::filesystem::path& font) : font_(std::make_unique<Font>()) {
    std::ifstream file(font, std::ios::binary);
    if (!file) throw std::runtime_error("cannot read font " + font.string());
    font_->data.assign(std::istreambuf_iterator<char>(file), {});
    const int offset = font_->data.size() >= 16 ? stbtt_GetFontOffsetForIndex(font_->data.data(), 0) : -1;
    if (!tables_fit(font_->data, offset) || !stbtt_InitFont(&font_->info, font_->data.data(), offset)) {
        throw std::runtime_error("not a TrueType/OpenType font: " + font.string());
    }
}

TextRenderer::~TextRenderer() = default;

std::optional<std::filesystem::path> TextRenderer::find_system_font() {
    std::vector<std::filesystem::path> candidates;
#ifdef _WIN32
    std::filesystem::path fonts = "C:/Windows/Fonts";
    if (const char* windows = std::getenv("WINDIR")) fonts = std::filesystem::path(windows) / "Fonts";
    for (const char* name : {"msjh.ttc", "mingliu.ttc", "malgun.ttf", "arial.ttf"}) candidates.push_back(fonts / name);
#elif defined(__APPLE__)
    candidates = {"/System/Library/Fonts/PingFang.ttc", "/Library/Fonts/Arial Unicode.ttf",
                  "/System/Library/Fonts/Supplemental/Arial Unicode.ttf"};
#else
    candidates = {"/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc",
                  "/usr/share/fonts/noto-cjk/NotoSansCJK-Regular.ttc",
                  "/usr/share/fonts/truetype/wqy/wqy-microhei.ttc",
                  "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"};
#endif
    std::error_code error;
    for (const auto& candidate : candidates) {
        if (std::filesystem::is_regular_file(candidate, error)) return candidate;
    }
    return std::nullopt;
}

namespace {

// One line of text; the outline reaches outline_reach pixels around the glyphs.
ro::RasterImage raster(const stbtt_fontinfo& info, std::string_view utf8, float pixel_height, ro::Rgba color,
                       int outline_reach, int pad) {
    const float scale = stbtt_ScaleForPixelHeight(&info, pixel_height);
    int ascent = 0, descent = 0, gap = 0;
    stbtt_GetFontVMetrics(&info, &ascent, &descent, &gap);
    const int baseline = int(std::ceil(ascent * scale));
    const int line = baseline + int(std::ceil(-descent * scale));

    const auto text = codepoints(utf8);
    float width = 0;
    for (std::size_t i = 0; i < text.size(); ++i) {
        int advance = 0, bearing = 0;
        stbtt_GetCodepointHMetrics(&info, int(text[i]), &advance, &bearing);
        width += advance * scale;
        if (i + 1 < text.size()) width += scale * stbtt_GetCodepointKernAdvance(&info, int(text[i]), int(text[i + 1]));
    }
    // pad: room for the outline (2 at 100%; scaled with the sharper copy so
    // the text sits where the 100% image puts it).
    // review client#6: at least one pixel each way (kerning can pull the
    // advance sum below zero).
    const int w = std::max(1, int(std::ceil(width)) + pad * 2), h = std::max(1, line + pad * 2);
    std::vector<unsigned char> alpha(std::size_t(w) * h, 0);
    float pen = pad;
    for (std::size_t i = 0; i < text.size(); ++i) {
        const int cp = int(text[i]);
        int advance = 0, bearing = 0;
        stbtt_GetCodepointHMetrics(&info, cp, &advance, &bearing);
        int x0 = 0, y0 = 0, x1 = 0, y1 = 0;
        const float shift = pen - std::floor(pen);
        stbtt_GetCodepointBitmapBoxSubpixel(&info, cp, scale, scale, shift, 0, &x0, &y0, &x1, &y1);
        const int gw = x1 - x0, gh = y1 - y0;
        if (gw > 0 && gh > 0) {
            std::vector<unsigned char> glyph(std::size_t(gw) * gh);
            stbtt_MakeCodepointBitmapSubpixel(&info, glyph.data(), gw, gh, gw, scale, scale, shift, 0, cp);
            const int ox = int(std::floor(pen)) + x0, oy = pad + baseline + y0;
            for (int y = 0; y < gh; ++y) {
                for (int x = 0; x < gw; ++x) {
                    const int tx = ox + x, ty = oy + y;
                    if (tx < 0 || ty < 0 || tx >= w || ty >= h) continue;
                    auto& target = alpha[std::size_t(ty) * w + tx];
                    target = std::max(target, glyph[std::size_t(y) * gw + x]);
                }
            }
        }
        pen += advance * scale;
        if (i + 1 < text.size()) pen += scale * stbtt_GetCodepointKernAdvance(&info, cp, int(text[i + 1]));
    }

    ro::RasterImage image;
    image.image.width = unsigned(w);
    image.image.height = unsigned(h);
    image.image.pixels.assign(std::size_t(w) * h, ro::Rgba{0, 0, 0, 0});
    for (int y = 0; y < h; ++y) {
        for (int x = 0; x < w; ++x) {
            const int fill = alpha[std::size_t(y) * w + x];
            int outline = 0;
            for (int dy = -outline_reach; dy <= outline_reach; ++dy) {
                for (int dx = -outline_reach; dx <= outline_reach; ++dx) {
                    const int sx = x + dx, sy = y + dy;
                    if (sx >= 0 && sy >= 0 && sx < w && sy < h) outline = std::max<int>(outline, alpha[std::size_t(sy) * w + sx]);
                }
            }
            const int a = std::max(fill, outline);
            if (!a) continue;
            // Text colour over a black outline.
            auto& pixel = image.image.pixels[std::size_t(y) * w + x];
            for (int c = 0; c < 3; ++c) pixel[c] = std::uint8_t(color[c] * fill / a);
            pixel[3] = std::uint8_t(a * color[3] / 255);
        }
    }
    image.origin_x = w / 2;
    // The bottom of the line box, not of the image: the pad under it is only
    // room for the outline. Anchoring on h put every label pad pixels too high
    // (button text 2 px from the top, 5 px from the bottom).
    image.origin_y = h - pad;
    return image;
}

} // namespace

ro::RasterImage TextRenderer::render(std::string_view utf8, float pixel_height, ro::Rgba color) const {
    // review client#6: no size (0, negative or NaN) is an empty image, not a
    // negative line height whose size_t product asks for terabytes.
    if (!(pixel_height > 0) || !std::isfinite(pixel_height)) return {};
    auto image = raster(font_->info, utf8, pixel_height, color, 1, 2);
    // dpi-scale: the same text rasterized at the scaled size (sharp glyphs,
    // not enlarged pixels); the outline grows with it from 175%.
    if (const float s = ui::detail_scale(); s > 0) {
        auto sharp = raster(font_->info, utf8, pixel_height * s, color, s >= 1.75f ? 2 : 1,
                            int(std::lround(2 * s)));
        image.image.detail = {s, sharp.image.width, sharp.image.height, std::move(sharp.image.pixels)};
    }
    return image;
}

// review client#38: draw_coloured (misc_windows.cpp) measured every prefix of
// a line by drawing it; this is the same advance and kerning sum as raster().
int TextRenderer::measure(std::string_view utf8, float pixel_height) const {
    const auto& info = font_->info;
    const float scale = stbtt_ScaleForPixelHeight(&info, pixel_height);
    const auto text = codepoints(utf8);
    float width = 0;
    for (std::size_t i = 0; i < text.size(); ++i) {
        int advance = 0, bearing = 0;
        stbtt_GetCodepointHMetrics(&info, int(text[i]), &advance, &bearing);
        width += advance * scale;
        if (i + 1 < text.size()) width += scale * stbtt_GetCodepointKernAdvance(&info, int(text[i]), int(text[i + 1]));
    }
    return int(std::ceil(width));
}

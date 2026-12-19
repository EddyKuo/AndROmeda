#pragma once

#include "ro/sprite_raster.hpp"

#include <filesystem>
#include <memory>
#include <optional>
#include <string_view>
#include <vector>

// Rasterizes UTF-8 text with a TrueType/OpenType font through stb_truetype
// into an RGBA image with a one-pixel dark outline, for screen-space labels.
class TextRenderer {
public:
    // Reads the font file (a .ttc uses its first face). Throws when the file
    // cannot be read or is not a font.
    explicit TextRenderer(const std::filesystem::path& font);
    ~TextRenderer();
    TextRenderer(const TextRenderer&) = delete;
    TextRenderer& operator=(const TextRenderer&) = delete;

    // A system font with CJK glyphs, or nothing. Windows: Microsoft JhengHei,
    // MingLiU, Malgun Gothic, Arial; Linux: Noto Sans CJK, WenQuanYi, DejaVu;
    // macOS: PingFang, Arial Unicode.
    [[nodiscard]] static std::optional<std::filesystem::path> find_system_font();

    // The text in color; origin_x is the horizontal centre and origin_y the
    // bottom edge, so the image is drawn centred above the anchor.
    [[nodiscard]] ro::RasterImage render(std::string_view utf8, float pixel_height, ro::Rgba color) const;
    // The width render() gives the text, less its outline padding
    // (render(utf8).image.width - render("").image.width), without drawing it.
    [[nodiscard]] int measure(std::string_view utf8, float pixel_height) const;

private:
    struct Font;
    std::unique_ptr<Font> font_;
};

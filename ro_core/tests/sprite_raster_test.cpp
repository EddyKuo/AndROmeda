#include "ro/sprite_raster.hpp"

#include <cstdlib>
#include <exception>
#include <iostream>
#include <stdexcept>

namespace {

int failures = 0;

void check(bool condition, int line) {
    if (!condition) {
        std::cerr << "sprite_raster_test.cpp:" << line << ": check failed\n";
        ++failures;
    }
}
#define require(...) check((__VA_ARGS__), __LINE__)

ro::Layer layer(std::int32_t image, bool mirrored = false) {
    return {{0, 0}, image, mirrored, {255, 255, 255, 255}, 1.0f, 1.0f, 0, false};
}

ro::Sprite sprite() {
    ro::Sprite result;
    // 2x1 indexed image: transparent, red.
    result.indexed.push_back({2, 1, {0, 1}});
    // 1x1 true-color image: semi-transparent blue.
    result.true_color.push_back({1, 1, {0, 0, 255, 128}});
    result.palette[1] = {255, 0, 0, 0};
    return result;
}

void texture_checks() {
    const auto art = sprite();
    const auto indexed = ro::sprite_texture(art, false, 0);
    require(indexed.width == 2 && indexed.height == 1);
    require(indexed.pixels[0][3] == 0);
    // Palette alpha is ignored: nonzero indices are opaque.
    require(indexed.pixels[1] == ro::Rgba{255, 0, 0, 255});
    const auto rgba = ro::sprite_texture(art, true, 0);
    require(rgba.pixels[0] == ro::Rgba{0, 0, 255, 128});
    bool threw = false;
    try {
        (void)ro::sprite_texture(art, false, 1);
    } catch (const std::out_of_range&) {
        threw = true;
    }
    require(threw);
}

void raster_checks() {
    const auto art = sprite();
    const ro::SpriteLookup lookup = [&](std::uint32_t asset) { return asset == 7 ? &art : nullptr; };

    require(ro::rasterize({}, lookup).image.width == 0);

    // Centre pixel (1, 0) sits at (10, 5): occupies x 9..10, row 5.
    ro::DrawCommand plain{7, layer(0), 10, 5};
    auto out = ro::rasterize(std::span(&plain, 1), lookup);
    require(out.image.width == 2 && out.image.height == 1);
    require(out.origin_x == -9 && out.origin_y == -5);
    const auto row = [&](unsigned y) { return std::size_t(y) * out.image.width; };
    bool red_right = false;
    for (unsigned y = 0; y < out.image.height; ++y) {
        if (out.image.pixels[row(y) + 1] == ro::Rgba{255, 0, 0, 255}) red_right = true;
        require(out.image.pixels[row(y)][3] == 0);
    }
    require(red_right);

    // Mirroring swaps the transparent and red halves.
    ro::DrawCommand mirrored{7, layer(0, true), 10, 5};
    out = ro::rasterize(std::span(&mirrored, 1), lookup);
    bool red_left = false;
    for (unsigned y = 0; y < out.image.height; ++y) {
        if (out.image.pixels[row(y)] == ro::Rgba{255, 0, 0, 255}) red_left = true;
        require(out.image.pixels[row(y) + 1][3] == 0);
    }
    require(red_left);

    // A layer that starts with opaque texels and has a half transparent one, over another layer and mirrored too:
    // the opaque ones replace what is there, a clear one leaves it, the half transparent one mixes once.
    ro::Sprite mixed;
    mixed.true_color.push_back({3, 1, {10, 20, 30, 255, 1, 2, 3, 0, 0, 0, 255, 128}});
    mixed.true_color.push_back({3, 1, {200, 0, 0, 255, 200, 0, 0, 255, 200, 0, 0, 255}});
    for (const bool turned : {false, true}) {
        // Turned over its middle, an odd image lands one pixel to the left.
        ro::DrawCommand below{0, layer(1), 0, 0}, above{0, layer(0, turned), turned ? 1 : 0, 0};
        below.layer.true_color = above.layer.true_color = true;
        const ro::DrawCommand both[]{below, above};
        out = ro::rasterize(both, [&](std::uint32_t) { return &mixed; });
        std::vector<ro::Rgba> seen;
        for (const auto& pixel : out.image.pixels) {
            if (pixel[3]) seen.push_back(pixel);
        }
        std::vector<ro::Rgba> wanted{{10, 20, 30, 255}, {200, 0, 0, 255}, {100, 0, 128, 255}};
        if (turned) std::swap(wanted.front(), wanted.back());
        require(seen == wanted);
    }

    // Tint multiplies colour and alpha; unknown assets are skipped.
    ro::DrawCommand tinted{7, layer(0), 0, 0};
    tinted.layer.tint = {128, 255, 255, 255};
    ro::DrawCommand unknown{8, layer(0), 50, 50};
    const ro::DrawCommand pair[]{tinted, unknown};
    out = ro::rasterize(pair, lookup);
    require(out.image.width == 2);
    bool dark_red = false;
    for (const auto& pixel : out.image.pixels) dark_red |= pixel[0] == 128 && pixel[3] == 255;
    require(dark_red);

    // Scale 2 doubles the bounds; 90 degrees swaps width and height.
    ro::DrawCommand scaled{7, layer(0), 0, 0};
    scaled.layer.scale_x = scaled.layer.scale_y = 2;
    out = ro::rasterize(std::span(&scaled, 1), lookup);
    require(out.image.width == 4 && out.image.height == 2);
    ro::DrawCommand rotated{7, layer(0), 0, 0};
    rotated.layer.angle = 90;
    out = ro::rasterize(std::span(&rotated, 1), lookup);
    require(out.image.width == 1 && out.image.height == 2);

    // Alpha blending of a half-transparent blue pixel over red.
    ro::DrawCommand under{7, layer(0), 0, 0};
    under.layer.scale_x = under.layer.scale_y = 4;
    ro::DrawCommand over{7, layer(0), 2, 0};
    over.layer.true_color = true;
    const ro::DrawCommand stack[]{under, over};
    out = ro::rasterize(stack, lookup);
    bool blended = false;
    for (const auto& pixel : out.image.pixels) {
        blended |= pixel[3] == 255 && pixel[0] > 100 && pixel[0] < 150 && pixel[2] > 100 && pixel[2] < 150;
    }
    require(blended);
}

// review ro_core#2 / #3: values from broken files.
void hostile_checks() {
    auto art = sprite();
    const ro::SpriteLookup lookup = [&](std::uint32_t) { return &art; };

    // A huge scale (3.4e38f) or a far position is skipped, not converted to int.
    ro::DrawCommand huge{7, layer(0), 0, 0};
    huge.layer.scale_x = huge.layer.scale_y = 3.4e38f;
    require(ro::rasterize(std::span(&huge, 1), lookup).image.width == 0);
    ro::DrawCommand far{7, layer(0), std::int64_t(1) << 40, 0};
    ro::DrawCommand near{7, layer(0), 0, 0};
    const ro::DrawCommand far_and_near[]{far, near};
    const auto kept = ro::rasterize(far_and_near, lookup);
    require(kept.image.width == 2 && kept.image.height == 1); // only the near layer
    // Two allowed layers far apart would need a canvas over the budget: empty.
    ro::DrawCommand left{7, layer(0), -8000, -8000}, right{7, layer(0), 8000, 8000};
    const ro::DrawCommand apart[]{left, right};
    const auto too_big = ro::rasterize(apart, lookup);
    require(too_big.image.width == 0 && too_big.image.pixels.empty());
    // A scale that stays in range still works: 1000 x 1 image.
    ro::DrawCommand wide{7, layer(0), 0, 0};
    wide.layer.scale_x = 500;
    require(ro::rasterize(std::span(&wide, 1), lookup).image.width == 1000);

    // An image whose buffer is smaller than width * height is refused.
    art.indexed.push_back({4, 4, {1, 1}});
    art.true_color.push_back({0x10000, 0x10000, {}});
    bool short_indexed = false, short_rgba = false;
    try {
        (void)ro::sprite_texture(art, false, 1);
    } catch (const std::invalid_argument&) {
        short_indexed = true;
    }
    try {
        (void)ro::sprite_texture(art, true, 1);
    } catch (const std::invalid_argument&) {
        short_rgba = true;
    }
    require(short_indexed && short_rgba);
}

// smooth58: the smooth sampling of scaled / turned layers and the colour
// bleed into transparent pixels (for GL_LINEAR filtering).
void smooth_checks() {
    const auto art = sprite();
    const ro::SpriteLookup lookup = [&](std::uint32_t) { return &art; };
    // An unscaled, unturned layer looks the same either way (no blur).
    ro::DrawCommand plain{7, layer(0), 10, 5};
    const auto nearest = ro::rasterize(std::span(&plain, 1), lookup);
    const auto smooth = ro::rasterize(std::span(&plain, 1), lookup, ro::RasterSampling::smooth);
    require(nearest.image.pixels == smooth.image.pixels && nearest.origin_x == smooth.origin_x);
    // A mirrored one too.
    ro::DrawCommand flipped{7, layer(0, true), 10, 5};
    require(ro::rasterize(std::span(&flipped, 1), lookup).image.pixels ==
            ro::rasterize(std::span(&flipped, 1), lookup, ro::RasterSampling::smooth).image.pixels);
    // Turned 30 degrees and scaled 3: nearest gives only 0 / 255 alpha,
    // smooth gives an in-between edge whose colour stays pure red (the
    // transparent neighbour's black is weighted by its zero alpha).
    ro::DrawCommand turned{7, layer(0), 0, 0};
    turned.layer.angle = 30;
    turned.layer.scale_x = turned.layer.scale_y = 3;
    const auto hard = ro::rasterize(std::span(&turned, 1), lookup);
    bool hard_partial = false;
    for (const auto& pixel : hard.image.pixels) hard_partial |= pixel[3] > 0 && pixel[3] < 255;
    require(!hard_partial);
    const auto soft = ro::rasterize(std::span(&turned, 1), lookup, ro::RasterSampling::smooth);
    bool soft_partial = false, dark = false;
    for (const auto& pixel : soft.image.pixels) {
        if (pixel[3] > 0 && pixel[3] < 255) soft_partial = true;
        if (pixel[3] > 0 && (pixel[0] < 250 || pixel[1] > 5 || pixel[2] > 5)) dark = true;
    }
    require(soft_partial);
    require(!dark);

    // Bleed: the transparent neighbours of a visible pixel take its colour,
    // their alpha stays 0; visible pixels are left alone.
    ro::TextureImage image{3, 3, std::vector<ro::Rgba>(9, ro::Rgba{0, 0, 0, 0})};
    image.pixels[4] = {200, 40, 60, 255};
    ro::bleed_transparent(image);
    for (std::size_t i = 0; i < 9; ++i) require(image.pixels[i] == (i == 4 ? ro::Rgba{200, 40, 60, 255} : ro::Rgba{200, 40, 60, 0}));
    // Two visible neighbours: their average (a magenta key colour in a
    // transparent pixel is replaced too).
    ro::TextureImage pair{3, 1, {{255, 0, 0, 255}, {255, 0, 255, 0}, {0, 0, 255, 128}}};
    ro::bleed_transparent(pair);
    require(pair.pixels[1] == ro::Rgba{128, 0, 128, 0});
    require(pair.pixels[2] == ro::Rgba{0, 0, 255, 128});
    // One ring by default; more rings reach further out.
    ro::TextureImage wide{5, 1, {{0, 0, 0, 0}, {0, 0, 0, 0}, {0, 0, 0, 0}, {0, 0, 0, 0}, {10, 20, 30, 255}}};
    auto once = wide;
    ro::bleed_transparent(once);
    require(once.pixels[3] == ro::Rgba{10, 20, 30, 0} && once.pixels[2] == ro::Rgba{0, 0, 0, 0});
    ro::bleed_transparent(wide, 3);
    require(wide.pixels[1] == ro::Rgba{10, 20, 30, 0} && wide.pixels[0] == ro::Rgba{0, 0, 0, 0});
    // Nothing visible: unchanged.
    ro::TextureImage empty{2, 2, std::vector<ro::Rgba>(4, ro::Rgba{255, 0, 255, 0})};
    ro::bleed_transparent(empty);
    require(empty.pixels[0] == ro::Rgba{255, 0, 255, 0});
}

} // namespace

int main() {
    try {
        texture_checks();
        raster_checks();
        hostile_checks();
        smooth_checks();
    } catch (const std::exception& error) {
        std::cerr << "sprite_raster_test: " << error.what() << '\n';
        return EXIT_FAILURE;
    }
    if (failures) return EXIT_FAILURE;
    std::cout << "sprite_raster_test passed\n";
    return EXIT_SUCCESS;
}

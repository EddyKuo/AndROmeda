// HD texture packs (docs/3-features/31-render/313-hd-texture-pack.md): WebP magic and
// decoding, the magenta rule for images without alpha, fit_texture.
#include <ro/texture.hpp>
#include <ro/texture_hd.hpp>

#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <iostream>
#include <stdexcept>
#include <string>
#include <vector>

namespace {

void check(bool condition, int line) {
    if (!condition) throw std::runtime_error("HD texture regression at line " + std::to_string(line));
}
#define require(...) check((__VA_ARGS__), __LINE__)

std::vector<std::byte> bytes(std::initializer_list<unsigned> values) {
    std::vector<std::byte> out;
    for (auto v : values) out.push_back(std::byte(v));
    return out;
}

// Our own 4 x 2 test images, written by Pillow 12.3.0 (libwebp 1.6.0) as
// lossless WebP (VP8L) with exact=True:
//   a = Image.new("RGBA", (4, 2)); a.putdata([(255,0,0,255), (0,255,0,128),
//       (0,0,255,0), (10,20,30,255), (255,255,255,255), (0,0,0,255),
//       (200,100,50,64), (1,2,3,255)]); a.save(f, "WEBP", lossless=True, exact=True)
const auto webp_alpha = bytes({
    0x52, 0x49, 0x46, 0x46, 0x52, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50, 0x56, 0x50, 0x38, 0x4c, 0x46, 0x00,
    0x00, 0x00, 0x2f, 0x03, 0x40, 0x00, 0x10, 0x3f, 0x40, 0xa0, 0x61, 0x71, 0x3a, 0xe8, 0xa5, 0x7f, 0x17, 0x53,
    0x83, 0x4c, 0xda, 0xa6, 0x7d, 0xe7, 0x5f, 0xcf, 0xac, 0x55, 0x51, 0xdb, 0x36, 0x50, 0x2f, 0x08, 0x7d, 0x97,
    0x3f, 0xc9, 0x69, 0x04, 0x92, 0x36, 0x7b, 0xb4, 0x27, 0x3b, 0x4f, 0xbe, 0x00, 0x48, 0xe0, 0x3c, 0x12, 0xb1,
    0x71, 0xdd, 0xb3, 0xad, 0x6f, 0x21, 0xa6, 0x21, 0x73, 0x9b, 0x72, 0x6e, 0x19, 0x44, 0xf4, 0x3f, 0x1a, 0x01});
//   r = Image.new("RGB", (4, 2)); r.putdata([(40,120,30), (255,0,255),
//       (255,0,255), (40,120,30), (40,120,30), (40,120,30), (255,0,255),
//       (90,90,90)]); r.save(f, "WEBP", lossless=True, exact=True)
const auto webp_rgb = bytes({
    0x52, 0x49, 0x46, 0x46, 0x32, 0x00, 0x00, 0x00, 0x57, 0x45, 0x42, 0x50, 0x56, 0x50, 0x38, 0x4c, 0x26, 0x00,
    0x00, 0x00, 0x2f, 0x03, 0x40, 0x00, 0x00, 0x17, 0x20, 0x10, 0x48, 0xc2, 0x9e, 0x77, 0x2a, 0xb1, 0x60, 0xc2,
    0xb3, 0x37, 0x7f, 0xb7, 0x04, 0x02, 0x09, 0x4a, 0x22, 0xfb, 0x6b, 0x3d, 0xff, 0xe1, 0x87, 0x0b, 0x1e, 0x54,
    0x18, 0xd1, 0xff, 0x10});

void magic() {
    require(ro::is_webp(webp_alpha));
    require(ro::is_webp(webp_rgb));
    // "RIFF" with another form type (WAVE), BMP, TGA and short input.
    auto wave = webp_rgb;
    wave[8] = std::byte{'W'}; wave[9] = std::byte{'A'}; wave[10] = std::byte{'V'}; wave[11] = std::byte{'E'};
    require(!ro::is_webp(wave));
    require(!ro::is_webp(bytes({'B', 'M', 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0})));
    require(!ro::is_webp(bytes({'R', 'I', 'F', 'F', 0, 0, 0, 0, 'W', 'E', 'B'})));
    require(!ro::is_webp({}));
}

bool throws(auto&& f) {
    try {
        f();
    } catch (const std::exception&) {
        return true;
    }
    return false;
}

void decode() {
    if (!ro::webp_supported()) {
        // RO_WITH_WEBP=OFF: a clear error instead of a wrong picture.
        require(throws([] { static_cast<void>(ro::read_webp(webp_rgb)); }));
        require(throws([] { static_cast<void>(ro::read_map_texture("a.bmp", webp_rgb)); }));
        std::cout << "WebP not built in: decode checks skipped\n";
        return;
    }
    const auto alpha = ro::read_webp(webp_alpha);
    require(alpha.has_alpha && alpha.image.width == 4 && alpha.image.height == 2);
    require(alpha.image.pixels == std::vector<ro::Rgba>{{255, 0, 0, 255}, {0, 255, 0, 128}, {0, 0, 255, 0},
                                                        {10, 20, 30, 255}, {255, 255, 255, 255}, {0, 0, 0, 255},
                                                        {200, 100, 50, 64}, {1, 2, 3, 255}});
    const auto rgb = ro::read_webp(webp_rgb);
    require(!rgb.has_alpha && rgb.image.width == 4 && rgb.image.height == 2);
    require(rgb.image.pixels[1] == ro::Rgba{255, 0, 255, 255} && rgb.image.pixels[7] == ro::Rgba{90, 90, 90, 255});

    // Through read_map_texture, by the bytes whatever the extension says.
    // With alpha: alpha kept; the alpha-0 texel is cleared to black (as read_bmp).
    const auto keyed_alpha = ro::read_map_texture("data/texture/x.bmp", webp_alpha);
    require(keyed_alpha.pixels[1] == ro::Rgba{0, 255, 0, 128});
    require(keyed_alpha.pixels[2] == ro::Rgba{0, 0, 0, 0});
    require(keyed_alpha.pixels[6] == ro::Rgba{200, 100, 50, 64});
    // Without alpha: magenta keyed, the rest opaque and unchanged.
    const auto keyed_rgb = ro::read_map_texture("data/texture/x.tga", webp_rgb);
    require(keyed_rgb.pixels[0] == ro::Rgba{40, 120, 30, 255});
    require(keyed_rgb.pixels[1][3] == 0 && keyed_rgb.pixels[2][3] == 0 && keyed_rgb.pixels[6][3] == 0);
    require(keyed_rgb.pixels[1] == ro::Rgba{0, 0, 0, 0}); // cleared after keying
    require(keyed_rgb.pixels[7] == ro::Rgba{90, 90, 90, 255});

    // Broken files throw.
    auto cut = webp_rgb;
    cut.resize(30);
    require(throws([&] { static_cast<void>(ro::read_webp(cut)); }));
}

ro::TextureImage row(std::initializer_list<ro::Rgba> pixels) {
    return {unsigned(pixels.size()), 1, std::vector<ro::Rgba>(pixels)};
}

void magenta_rule() {
    const ro::Rgba M{255, 0, 255, 255}, green{40, 160, 40, 255};
    // No core texel: untouched, even purple.
    auto plain = row({green, {150, 50, 200, 255}, {200, 60, 140, 255}});
    const auto before = plain.pixels;
    const auto none = ro::key_magenta_hd(plain);
    require(none.core == 0 && plain.pixels == before);

    // Purple inside the core band, but nothing read_bmp's key (R > 230,
    // G < 20, B > 230) would cut: the source was opaque, so nothing is keyed.
    auto purple = row({green, {210, 40, 220, 255}, {240, 30, 236, 255}, green});
    const auto purple_before = purple.pixels;
    const auto kept = ro::key_magenta_hd(purple);
    require(kept.core == 0 && kept.cut == 0 && kept.unmixed == 0 && purple.pixels == purple_before);
    // The same purple next to real magenta is keyed with it.
    auto with_key = row({green, {210, 40, 220, 255}, M, green});
    require(ro::key_magenta_hd(with_key).core == 2 && with_key.pixels[1][3] == 0);

    // Exact and lossy-shifted magenta are core: transparent, RGB from the green.
    auto lossy = row({green, {230, 40, 210, 255}, M, green});
    const auto r = ro::key_magenta_hd(lossy);
    require(r.core == 2 && lossy.pixels[1] == ro::Rgba{40, 160, 40, 0} && lossy.pixels[2] == ro::Rgba{40, 160, 40, 0});
    require(lossy.pixels[0] == green && lossy.pixels[3] == green);

    // Fringe between green and magenta: t = 0.6 is cut, t = 0.4 is un-mixed
    // back to green. A faint mix (t = 0.25 over green is (94, 120, 94), no
    // pink: min(R, B) - G < fringe_min_excess) is not fringe and stays.
    const auto mix = [&](float t) {
        return ro::Rgba{std::uint8_t(t * 255 + (1 - t) * 40 + 0.5f), std::uint8_t((1 - t) * 160 + 0.5f),
                        std::uint8_t(t * 255 + (1 - t) * 40 + 0.5f), 255};
    };
    auto edge = row({mix(0.25f), green, mix(0.4f), mix(0.6f), M, M});
    const auto e = ro::key_magenta_hd(edge);
    require(e.core == 2 && e.cut == 1 && e.unmixed == 1);
    require(edge.pixels[3] == ro::Rgba{40, 160, 40, 0});
    require(edge.pixels[0] == mix(0.25f));
    const auto& un = edge.pixels[2];
    require(un[3] == 255 && std::abs(un[0] - 40) <= 2 && std::abs(un[1] - 160) <= 2 && std::abs(un[2] - 40) <= 2);

    // A tinted texel further than fringe_px from the core stays as it is.
    ro::MagentaKey near_only;
    near_only.fringe_px = 1;
    auto far = row({M, mix(0.6f), mix(0.6f), green});
    ro::key_magenta_hd(far, near_only);
    require(far.pixels[2] == mix(0.6f));

    // All magenta: all transparent black.
    auto all = row({M, M});
    ro::key_magenta_hd(all);
    require(all.pixels == std::vector<ro::Rgba>{{0, 0, 0, 0}, {0, 0, 0, 0}});

    // Clearing: visible texels keep everything, alpha-0 ones turn black.
    auto holes = row({{255, 0, 255, 0}, {10, 20, 30, 200}, {90, 80, 70, 255}});
    ro::clear_transparent(holes);
    require(holes.pixels == std::vector<ro::Rgba>{{0, 0, 0, 0}, {10, 20, 30, 200}, {90, 80, 70, 255}});
}

void fit() {
    ro::TextureImage big{8, 4, std::vector<ro::Rgba>(32, ro::Rgba{100, 100, 100, 255})};
    big.pixels[0] = {200, 0, 0, 255};
    require(ro::fit_texture(big, 0).width == 8);
    require(ro::fit_texture(big, 8).width == 8);
    const auto half = ro::fit_texture(big, 4);
    require(half.width == 4 && half.height == 2 && half.pixels[0] == ro::Rgba{125, 75, 75, 255});
    const auto quarter = ro::fit_texture(big, 3);
    require(quarter.width == 2 && quarter.height == 1);
    // Odd sizes: the last column is reused.
    const auto odd = ro::fit_texture(ro::TextureImage{3, 1, std::vector<ro::Rgba>(3, ro::Rgba{9, 9, 9, 9})}, 2);
    require(odd.width == 1 && odd.height == 1 && odd.pixels[0] == ro::Rgba{9, 9, 9, 9});
}

ro::TextureImage alphas(std::vector<std::uint8_t> values) {
    ro::TextureImage image{unsigned(values.size()), 1, {}};
    for (auto a : values) image.pixels.push_back({10, 20, 30, a});
    return image;
}

void mipmaps() {
    // Sizes: floor(w / 2) x floor(h / 2), at least 1 (OpenGL 3.3 3.8.14).
    const ro::TextureImage odd{5, 3, std::vector<ro::Rgba>(15, ro::Rgba{1, 2, 3, 4})};
    const auto h = ro::half_texture(odd);
    require(h.width == 2 && h.height == 1 && h.pixels[0] == ro::Rgba{1, 2, 3, 4});
    const auto tall = ro::half_texture(ro::TextureImage{1, 4, std::vector<ro::Rgba>(4, ro::Rgba{8, 8, 8, 8})});
    require(tall.width == 1 && tall.height == 2);
    ro::TextureImage opaque{8, 4, std::vector<ro::Rgba>(32, ro::Rgba{100, 100, 100, 255})};
    opaque.pixels[0] = {200, 0, 0, 255};
    const auto chain = ro::build_mipmaps(opaque, 0.5f);
    require(chain.size() == 4 && chain[1].width == 4 && chain[1].height == 2 && chain[3].width == 1 &&
            chain[3].height == 1);
    require(chain[1].pixels[0] == ro::Rgba{125, 75, 75, 255}); // the same box filter as fit_texture
    require(!ro::has_transparency(opaque) && chain[0].pixels == opaque.pixels);
    require(ro::build_mipmaps(opaque, std::nullopt).size() == 4);

    // Coverage from the histogram: exactly the texels with alpha >= v pass.
    require(ro::alpha_coverage(alphas({0, 127, 128, 255}), 0.5f) == 0.5f);
    auto six = alphas({0, 50, 100, 150, 200, 250});
    // Already at the target: of the equal choices the scale nearest 1 (here 1).
    require(ro::scale_alpha_to_coverage(six, 0.5f, 0.5f) == 1.0f && six.pixels[3] == ro::Rgba{10, 20, 30, 150});
    auto third = alphas({0, 50, 100, 150, 200, 250});
    require(ro::scale_alpha_to_coverage(third, 2.0f / 6.0f, 0.5f) < 1.0f);
    require(std::abs(ro::alpha_coverage(third, 0.5f) - 2.0f / 6.0f) < 1e-6f);
    require(third.pixels[3][3] < 128 && third.pixels[4][3] >= 128 && third.pixels[4][0] == 10); // RGB kept
    auto faint = alphas({60, 60, 0, 0});
    require(ro::scale_alpha_to_coverage(faint, 0.5f, 0.5f) > 2.0f && ro::alpha_coverage(faint, 0.5f) == 0.5f);
    // Beyond NVTT's 4x the level is left as it is.
    auto lost = alphas({20, 0});
    require(ro::scale_alpha_to_coverage(lost, 0.5f, 0.5f) == 1.0f && lost.pixels[0][3] == 20);

    // Foliage: scattered opaque texels (1 in 5) over transparent ones.
    // Box filtering alone pulls the levels toward the mean alpha (about 51),
    // under the 0.5 cutoff, so they fade out; the scaled chain keeps about
    // a fifth passing on every level with texels to spare.
    ro::TextureImage leaves{128, 128, std::vector<ro::Rgba>(128 * 128, ro::Rgba{50, 90, 30, 0})};
    std::uint32_t seed = 12345;
    for (auto& p : leaves.pixels) {
        seed = seed * 1664525u + 1013904223u; // Numerical Recipes LCG
        if ((seed >> 8) % 5 == 0) p[3] = 255;
    }
    const float base = ro::alpha_coverage(leaves, 0.5f);
    require(base > 0.18f && base < 0.22f);
    const auto plain = ro::build_mipmaps(leaves, std::nullopt);
    const auto kept = ro::build_mipmaps(leaves, 0.5f);
    require(plain.size() == 8 && kept.size() == 8);
    require(ro::alpha_coverage(plain[3], 0.5f) < 0.05f); // 16 x 16: mostly gone
    for (std::size_t level = 1; level <= 4; ++level) {
        require(std::abs(ro::alpha_coverage(kept[level], 0.5f) - base) < 0.03f);
        require(kept[level].width == plain[level].width);
    }
    require(kept[0].pixels == leaves.pixels);
}

} // namespace

int main() {
    try {
        magic();
        decode();
        magenta_rule();
        fit();
        mipmaps();
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
    std::cout << "HD texture checks passed\n";
    return 0;
}

#include <ro/texture.hpp>

#include <iostream>
#include <stdexcept>
#include <string>

namespace {

void check(bool condition, int line) {
    if (!condition) throw std::runtime_error("Texture regression at line " + std::to_string(line));
}
#define require(...) check((__VA_ARGS__), __LINE__)

void le(std::vector<std::byte>& bytes, std::size_t offset, unsigned value, unsigned size) {
    for (unsigned i = 0; i < size; ++i) bytes[offset + i] = std::byte((value >> (8 * i)) & 255);
}

// BMP with `header` bytes of info header, optional BI_BITFIELDS masks and the
// given pixel rows (already padded to 4 bytes) in file order.
std::vector<std::byte> bmp_file(unsigned bits, unsigned compression, unsigned header, int width, int height,
                                std::initializer_list<unsigned> masks, std::initializer_list<unsigned> pixels) {
    const unsigned mask_bytes = header == 40 && compression == 3 ? 12 : 0;
    const unsigned offset = 14 + header + mask_bytes;
    std::vector<std::byte> bmp(offset);
    bmp[0] = std::byte{'B'}; bmp[1] = std::byte{'M'};
    le(bmp, 10, offset, 4); le(bmp, 14, header, 4);
    le(bmp, 18, static_cast<unsigned>(width), 4); le(bmp, 22, static_cast<unsigned>(height), 4);
    le(bmp, 26, 1, 2); le(bmp, 28, bits, 2); le(bmp, 30, compression, 4);
    unsigned at = 54;
    for (auto mask : masks) { le(bmp, at, mask, 4); at += 4; }
    for (auto value : pixels) bmp.push_back(std::byte(value));
    return bmp;
}

void more_formats() {
    // 24-bit, bottom-up: the first file row is the bottom row.
    auto image = ro::read_bmp(bmp_file(24, 0, 40, 1, 2, {}, {0,0,255,0, 255,0,0,0}));
    require(image.pixels == std::vector<ro::Rgba>{{0,0,255,255}, {255,0,0,255}});
    // Negative height means top-down.
    image = ro::read_bmp(bmp_file(24, 0, 40, 1, -2, {}, {0,0,255,0, 255,0,0,0}));
    require(image.pixels == std::vector<ro::Rgba>{{255,0,0,255}, {0,0,255,255}});
    // 16-bit BI_RGB uses 5-5-5.
    image = ro::read_bmp(bmp_file(16, 0, 40, 1, 1, {}, {0x00, 0x7c, 0, 0}));
    require(image.pixels == std::vector<ro::Rgba>{{255,0,0,255}});
    // 32-bit BI_BITFIELDS with an alpha mask (56-byte header).
    image = ro::read_bmp(bmp_file(32, 3, 56, 1, 1, {0x0000ff00, 0x00ff0000, 0xff000000, 0x000000ff},
                                  {0x80, 0x11, 0x22, 0x33}));
    require(image.pixels == std::vector<ro::Rgba>{{0x11, 0x22, 0x33, 0x80}});
    // 16-bit BI_BITFIELDS 5-6-5 after a 40-byte header.
    image = ro::read_bmp(bmp_file(16, 3, 40, 1, 1, {0xf800, 0x07e0, 0x001f}, {0xe0, 0x07, 0, 0}));
    require(image.pixels == std::vector<ro::Rgba>{{0,255,0,255}});

    // True-color TGA that still carries a color map: the palette is skipped.
    std::vector<std::byte> tga(18);
    tga[1] = std::byte{1};
    tga[2] = std::byte{2};
    le(tga, 5, 2, 2);          // two palette entries
    tga[7] = std::byte{24};    // 24-bit palette entries
    tga[12] = std::byte{1}; tga[14] = std::byte{1}; tga[16] = std::byte{24};
    tga[17] = std::byte{0x20}; // top-left origin
    for (auto value : {9,9,9, 8,8,8, 0x30,0x20,0x10}) tga.push_back(std::byte(value));
    require(ro::read_tga(tga).pixels == std::vector<ro::Rgba>{{0x10,0x20,0x30,255}});
}

} // namespace

void run() {
    more_formats();
    std::vector<std::byte> bmp(66);
    const auto put = [&bmp](std::size_t offset, unsigned value) { bmp[offset] = std::byte(value); };
    put(0, 'B'); put(1, 'M'); put(2, 66); put(10, 62); put(14, 40);
    put(18, 2); put(22, 1); put(26, 1); put(28, 8); put(46, 2);
    put(54, 255); put(56, 255);  // index 0, magenta
    put(59, 255);               // index 1, green
    put(63, 1);
    const auto keyed = ro::read_map_texture("fixture.BMP", bmp);
    require(keyed.width == 2 && keyed.height == 1);
    require(keyed.pixels == std::vector<ro::Rgba>{{0,0,0,0}, {0,255,0,255}});
    // Near-magenta texels are keyed too (roBrowserLegacy removeMagenta).
    put(54, 240); put(55, 10); put(56, 235); // index 0 (B, G, R)
    require(ro::read_bmp(bmp, ro::BmpTransparency::magenta_key).pixels[0][3] == 0);
    require(ro::read_bmp(bmp).pixels[0][3] == 255);
    // biClrUsed 1, but the second texel uses index 1: opaque black instead
    // of rejecting the file (25 twRO map textures do this). The green entry
    // still in the file after the declared palette is not read (Chromium,
    // Firefox, the image crate and open-midgard all stop at biClrUsed), and
    // black is not keyed away.
    put(46, 1);
    for (const auto mode : {ro::BmpTransparency::opaque, ro::BmpTransparency::magenta_key}) {
        const auto image = ro::read_bmp(bmp, mode);
        require(image.pixels.size() == 2 && image.pixels[1] == ro::Rgba{0, 0, 0, 255});
    }
    put(46, 2);
    // 4-bit: two declared colours, texels 0, 1, 2, 15 -> red, green, black, black.
    {
        std::vector<std::byte> bmp4(54 + 8 + 4);
        const auto at = [&bmp4](std::size_t offset, unsigned value) { bmp4[offset] = std::byte(value); };
        at(0, 'B'); at(1, 'M'); at(2, unsigned(bmp4.size())); at(10, 62); at(14, 40);
        at(18, 4); at(22, 1); at(26, 1); at(28, 4); at(46, 2);
        at(56, 255);               // index 0, red (B, G, R, 0)
        at(59, 255);               // index 1, green
        at(62, 0x01); at(63, 0x2f); // texels 0, 1 | 2, 15
        const auto image = ro::read_bmp(bmp4);
        require(image.pixels == std::vector<ro::Rgba>{{255, 0, 0, 255}, {0, 255, 0, 255}, {0, 0, 0, 255}, {0, 0, 0, 255}});
    }

    std::vector<std::byte> tga(18);
    tga[2] = std::byte{10};  // RLE true color
    tga[12] = std::byte{2};
    tga[14] = std::byte{1};
    tga[16] = std::byte{32};
    tga[17] = std::byte{0x38}; // top-right origin, 8 alpha bits
    for (auto value : {1, 255,0,0,17, 0,0,255,229}) tga.push_back(std::byte(value));
    require(ro::read_tga(tga).pixels == std::vector<ro::Rgba>{{255,0,0,229}, {0,0,255,17}});
    tga.resize(23);
    tga[18] = std::byte{0x81};
    require(ro::read_tga(tga).pixels == std::vector<ro::Rgba>{{0,0,255,17}, {0,0,255,17}});
    tga[18] = std::byte{0x82};
    bool rejected = false;
    try {
        static_cast<void>(ro::read_tga(tga));
    } catch (const std::runtime_error&) {
        rejected = true;
    }
    require(rejected);
}

int main() try {
    run();
} catch (const std::exception& error) {
    std::cerr << error.what() << '\n';
    return 1;
}

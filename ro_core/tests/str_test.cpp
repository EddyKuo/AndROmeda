#include <ro/str.hpp>

#include <cmath>
#include <cstring>
#include <iostream>
#include <stdexcept>
#include <string>
#include <vector>

namespace {

void check(bool condition, int line) {
    if (!condition) throw std::runtime_error("STR regression at line " + std::to_string(line));
}
#define require(...) check((__VA_ARGS__), __LINE__)

struct Writer {
    std::vector<std::byte> bytes;
    void u32(std::uint32_t value) {
        for (int i = 0; i < 4; ++i) bytes.push_back(std::byte((value >> (8 * i)) & 255));
    }
    void f32(float value) {
        std::uint32_t bits;
        std::memcpy(&bits, &value, 4);
        u32(bits);
    }
    void text(const std::string& value, std::size_t size) {
        for (std::size_t i = 0; i < size; ++i) bytes.push_back(std::byte(i < value.size() ? value[i] : '\0'));
    }
    // One key: frame, type, pos, uv (8), xy (8), aniframe, anitype, delay,
    // angle (1024 a turn), colour (0..255), blends, mtpreset.
    void key(int frame, unsigned type, float x, float corner, float aniframe, unsigned anitype, float delay,
             float alpha) {
        u32(std::uint32_t(frame));
        u32(type);
        f32(x);
        f32(0);
        for (int i = 0; i < 8; ++i) f32(0);
        for (int i = 0; i < 8; ++i) f32(i < 4 ? corner : -corner);
        f32(aniframe);
        u32(anitype);
        f32(delay);
        f32(256); // a quarter turn
        f32(255);
        f32(255);
        f32(255);
        f32(alpha);
        u32(5);
        u32(2);
        u32(0);
    }
};

} // namespace

int main() {
    try {
        Writer w;
        w.text("STRM", 4);
        w.u32(0x94);
        w.u32(60); // fps
        w.u32(20); // max key
        w.u32(1);  // layers
        w.text("", 16);
        w.u32(2);
        w.text("a.bmp", 128);
        w.text("b.bmp", 128);
        w.u32(3);
        w.key(0, 0, 320, 10, 0, 0, 0, 255);  // source at 0
        w.key(0, 1, 2, 1, 0, 3, 0.25f, -10); // per frame: x +2, corners +1, alpha -10, texture +0.25 (repeat)
        w.key(10, 0, 400, 5, 1, 0, 0, 100);  // a still source at 10
        const auto file = ro::read_str(w.bytes);
        require(file.fps == 60 && file.max_key == 20 && file.layers.size() == 1);
        const auto& layer = file.layers[0];
        require(layer.textures.size() == 2 && layer.textures[1] == "b.bmp" && layer.keys.size() == 3);
        require(std::abs(layer.keys[0].angle - 90) < 1e-4 && std::abs(layer.keys[0].color[3] - 1) < 1e-6);

        const auto start = ro::str_pose(layer, 0);
        require(start && start->texture == 0 && start->pos[0] == 320 && start->src_blend == 5 && start->dst_blend == 2);
        const auto moving = ro::str_pose(layer, 4);
        require(moving && moving->pos[0] == 328 && moving->xy[0] == 14 && moving->xy[4] == -14 && moving->texture == 1);
        require(std::abs(moving->color[3] - (1 - 40.0f / 255)) < 1e-5);
        // The last source with no source after it shows nothing (roBrowserLegacy
        // calculateAnimation, "No other source").
        require(!ro::str_pose(layer, 12));
        require(!ro::str_pose(layer, -1));

        bool rejected = false;
        try {
            auto broken = w.bytes;
            broken.resize(40);
            (void)ro::read_str(broken);
        } catch (const std::exception&) {
            rejected = true;
        }
        require(rejected);
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
    std::cout << "STR checks passed\n";
    return 0;
}

// read_rsw on RSW 2.6 files whose build sits between the two builds the format
// references give for the model editor_flag byte (162 and 186): review
// ro_core#7, a wrong guess used to parse without error, one byte off.
#include "ro/rsw.hpp"

#include <cstdint>
#include <cstring>
#include <iostream>
#include <stdexcept>
#include <string>
#include <vector>

namespace {

void require(bool condition, const char* message) {
    if (!condition) throw std::runtime_error(message);
}

class Builder {
public:
    void u8(std::uint8_t v) { bytes_.push_back(std::byte{v}); }
    void u32(std::uint32_t v) {
        for (int i = 0; i < 4; ++i) u8(std::uint8_t(v >> (8 * i)));
    }
    void real(float v) {
        std::uint32_t bits;
        std::memcpy(&bits, &v, 4);
        u32(bits);
    }
    void name(const std::string& text, std::size_t width) {
        for (std::size_t i = 0; i < width; ++i) u8(i < text.size() ? std::uint8_t(text[i]) : 0);
    }
    std::vector<std::byte> take() { return std::move(bytes_); }

private:
    std::vector<std::byte> bytes_;
};

// RSW 2.6 with one model; with_flag writes the editor_flag byte.
std::vector<std::byte> rsw(std::uint32_t build, bool with_flag) {
    Builder b;
    b.name("GRSW", 4);
    b.u8(2);
    b.u8(6);
    b.u32(build);
    b.u8(0);                                                  // header flag
    for (const char* text : {"a.ini", "a.gnd", "a.gat", "a.src"}) b.name(text, 40);
    b.u32(45);                                                // longitude
    b.u32(45);                                                // latitude
    for (int i = 0; i < 6; ++i) b.real(1);                    // diffuse, ambient
    b.real(0.5f);                                             // opacity
    for (int i = 0; i < 4; ++i) b.u32(0);                     // bounds
    b.u32(1);                                                 // one object
    b.u32(1);                                                 // a model
    b.name("tree", 40);
    b.u32(0);                                                 // animation
    b.real(1);                                                // speed
    b.u32(0);                                                 // collision
    if (with_flag) b.u8(7);
    b.name("model\\tree.rsm", 80);
    b.name("", 80);
    for (int i = 0; i < 9; ++i) b.real(float(i + 1));         // position, rotation, scale
    return b.take();
}

} // namespace

int main() {
    try {
        // Build 170 without the byte: the 186 rule reads it right away.
        auto scene = ro::read_rsw(rsw(170, false));
        require(scene.models.size() == 1 && !scene.models[0].editor_flag && scene.models[0].file == "model\\tree.rsm" &&
                    scene.models[0].scale[0] == 7,
                "build 170 without editor_flag");
        // Build 170 with the byte: the 186 rule parses one byte off and leaves
        // a stray byte; the 162 rule is used instead.
        scene = ro::read_rsw(rsw(170, true));
        require(scene.models.size() == 1 && scene.models[0].editor_flag == 7 &&
                    scene.models[0].file == "model\\tree.rsm" && scene.models[0].scale[0] == 7,
                "build 170 with editor_flag");
        // Outside the unsure range nothing changes.
        scene = ro::read_rsw(rsw(200, true));
        require(scene.models[0].editor_flag == 7 && scene.models[0].position[0] == 1, "build 200");
        scene = ro::read_rsw(rsw(150, false));
        require(!scene.models[0].editor_flag && scene.models[0].position[0] == 1, "build 150");
    } catch (const std::exception& error) {
        std::cerr << "FAIL: " << error.what() << '\n';
        return 1;
    }
    std::cout << "rsw: ok\n";
    return 0;
}

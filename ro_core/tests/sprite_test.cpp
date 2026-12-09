#include <ro/sprite.hpp>

#include <bit>
#include <stdexcept>

namespace {

using Bytes = std::vector<std::byte>;

void require(bool passed, const char* message) {
    if (!passed) throw std::runtime_error(message);
}

void put(Bytes& bytes, unsigned number, unsigned size = 4) {
    for (unsigned i = 0; i < size; ++i) {
        bytes.push_back(std::byte((number >> (8 * i)) & 255));
    }
}

void real(Bytes& bytes, float value) { put(bytes, std::bit_cast<unsigned>(value)); }

Bytes action(unsigned minor) {
    Bytes bytes;
    for (auto value : {'A', 'C', static_cast<char>(minor), char{2}}) put(bytes, value, 1);
    put(bytes, 1, 2); bytes.resize(16);
    put(bytes, 1); bytes.resize(bytes.size() + 32); put(bytes, 1);
    put(bytes, 3); put(bytes, 4); put(bytes, 0); put(bytes, 1);
    put(bytes, 0x80402010); real(bytes, 2);
    if (minor >= 4) real(bytes, 3);
    put(bytes, 45); put(bytes, 1);
    if (minor >= 5) { put(bytes, 18); put(bytes, 26); }
    put(bytes, 0xffffffff);
    if (minor >= 3) {
        put(bytes, 1);
        put(bytes, 0); put(bytes, 8); put(bytes, 9); put(bytes, 0);
    }
    if (minor >= 1) put(bytes, 0);
    if (minor >= 2) real(bytes, 2);
    return bytes;
}

// SPR 2.1: one RLE indexed frame, one true-color frame, palette at the end.
Bytes sprite(const Bytes& rle, unsigned width, unsigned height, bool trailing_junk = false) {
    Bytes bytes;
    for (auto value : {'S', 'P', char{1}, char{2}}) put(bytes, value, 1);
    put(bytes, 1, 2); put(bytes, 1, 2);
    put(bytes, width, 2); put(bytes, height, 2); put(bytes, static_cast<unsigned>(rle.size()), 2);
    bytes.insert(bytes.end(), rle.begin(), rle.end());
    // 1x2 true-color frame stored bottom-up as ABGR: file row 0 is the bottom.
    put(bytes, 1, 2); put(bytes, 2, 2);
    for (unsigned v : {0xff0000ffu /*A=ff B=00 G=00 R=ff: red*/, 0xffff0000u /*blue*/}) {
        put(bytes, v >> 24, 1); put(bytes, (v >> 16) & 255, 1); put(bytes, (v >> 8) & 255, 1); put(bytes, v & 255, 1);
    }
    if (trailing_junk) put(bytes, 0xdeadbeef);
    for (unsigned i = 0; i < 256; ++i) { put(bytes, i, 1); put(bytes, 0, 1); put(bytes, 0, 1); put(bytes, 0, 1); }
    return bytes;
}

Bytes rle(std::initializer_list<unsigned> values) {
    Bytes bytes;
    for (auto v : values) put(bytes, v, 1);
    return bytes;
}

void sprite_checks() {
    // "00 00" decodes to two zeros, "00 03" to three (roBrowserLegacy readIndexedImageRLE).
    auto spr = ro::read_spr(sprite(rle({5, 0, 0, 7, 0, 3, 9}), 7, 1));
    require(spr.indexed.at(0).pixels == std::vector<std::uint8_t>{5, 0, 0, 7, 0, 0, 0},
            "Incorrect SPR RLE expansion");
    // A short stream leaves the rest transparent; an overlong run is clipped.
    spr = ro::read_spr(sprite(rle({4}), 3, 1));
    require(spr.indexed.at(0).pixels == std::vector<std::uint8_t>{4, 0, 0}, "Short SPR frame not zero-filled");
    spr = ro::read_spr(sprite(rle({4, 0, 200, 6}), 3, 1));
    require(spr.indexed.at(0).pixels == std::vector<std::uint8_t>{4, 0, 0}, "Overlong SPR run not clipped");
    // True-color rows are flipped to top-down RGBA.
    const auto& rgba = spr.true_color.at(0).pixels;
    require(rgba == std::vector<std::uint8_t>{0, 0, 255, 255, 255, 0, 0, 255}, "True-color SPR not flipped");
    // The palette is the last 1024 bytes, also with bytes before it.
    spr = ro::read_spr(sprite(rle({1}), 1, 1, true));
    require(spr.palette[7] == ro::Rgba{7, 0, 0, 255} && spr.palette[0][3] == 0, "SPR palette not read from the end");
}

void act_version_checks() {
    for (unsigned minor = 0; minor <= 5; ++minor) {
        const auto act = ro::read_act(action(minor));
        const auto& frame = act.actions.at(0).frames.at(0);
        const auto& layer = frame.layers.at(0);
        require(layer.scale_y == (minor >= 4 ? 3.0f : 2.0f), "ACT scale gated at the wrong version");
        require(frame.anchors.size() == (minor >= 3 ? 1u : 0u), "ACT anchors gated at the wrong version");
        require(act.actions[0].interval * 24 == (minor >= 2 ? 48.0f : 150.0f), "ACT delay gated at the wrong version");
        require(layer.width == (minor >= 5 ? 18 : 0), "ACT bounds gated at the wrong version");
    }
}

} // namespace

int main() {
    sprite_checks();
    act_version_checks();
    const auto legacy = ro::read_act(action(0));
    require(legacy.actions.at(0).interval * 24 == 150, "Incorrect default ACT delay");
    const auto& legacy_layer = legacy.actions.at(0).frames.at(0).layers.at(0);
    require(legacy_layer.scale_x == 2 && legacy_layer.scale_y == 2 && legacy_layer.width == 0,
            "Incorrect legacy ACT layer");

    auto modern_bytes = action(5);
    const auto modern = ro::read_act(modern_bytes);
    const auto& frame = modern.actions.at(0).frames.at(0);
    const auto& layer = frame.layers.at(0);
    require(modern.actions[0].interval == 2 && frame.sound == -1, "Incorrect ACT timing or sound");
    require(layer.true_color && layer.mirrored && layer.tint == ro::Rgba{16,32,64,128},
            "Incorrect ACT image or tint");
    require(layer.width == 18 && layer.height == 26 && layer.scale_y == 3,
            "Incorrect ACT 2.5 bounds or scale");
    require(frame.anchors.at(0).x == 8 && frame.anchors.at(0).y == 9, "Incorrect ACT anchor");

    modern_bytes.pop_back();
    bool rejected = false;
    try {
        static_cast<void>(ro::read_act(modern_bytes));
    } catch (const std::runtime_error&) {
        rejected = true;
    }
    require(rejected, "Truncated ACT delay accepted");
}

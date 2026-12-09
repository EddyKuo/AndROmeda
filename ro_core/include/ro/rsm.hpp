#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <span>
#include <string>
#include <vector>

namespace ro {

struct RsmTexcoord {
    std::uint32_t color = 0xffffffff;
    float u, v;
};

struct RsmFace {
    std::array<std::uint16_t, 3> vertices, texcoords;
    std::uint16_t material, reserved;
    std::int32_t two_sided;
    std::vector<std::int32_t> smoothing;
};

template<std::size_t N>
struct RsmKey {
    std::int32_t frame;
    std::array<float, N> value;
};

struct RsmUvTrack {
    std::int32_t material, type;
    std::vector<RsmKey<1>> keys;
};

struct RsmNode {
    std::string name, parent;
    std::vector<std::uint32_t> materials;
    std::array<float, 9> basis;
    std::array<float, 3> offset, position{}, axis{}, scale{1, 1, 1};
    float angle = 0;
    std::vector<std::array<float, 3>> vertices;
    std::vector<RsmTexcoord> texcoords;
    std::vector<RsmFace> faces;
    std::vector<RsmKey<4>> scales, rotations, translations;
    std::vector<RsmUvTrack> uv_tracks;
};

struct RsmModel {
    unsigned version;
    std::int32_t duration, shading;
    std::uint8_t alpha = 255;
    float frames_per_second = 0;
    std::vector<std::string> textures, roots;
    std::vector<RsmNode> nodes;
    std::vector<RsmKey<4>> legacy_translations;
    std::uint32_t volume_count = 0;
    std::vector<std::byte> volume_data;
    // Bytes after the last parsed volume box; nonzero values flag files that
    // carry data this reader does not understand.
    std::size_t unparsed_bytes = 0;
};

// Strings are preserved in the file encoding. Transforms remain in RSM space.
[[nodiscard]] RsmModel read_rsm(std::span<const std::byte> bytes);

} // namespace ro

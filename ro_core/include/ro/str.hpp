#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <optional>
#include <span>
#include <string>
#include <vector>

namespace ro {

// STR effect files (data/texture/effect/*.str): layers of textured quads
// animated by key frames. Layout from roBrowserLegacy src/Loaders/Str.js:
// "STRM", version 0x94, fps, max key, layer count, 16 unknown bytes; each
// layer has a texture count, 128-byte texture names (relative to the file's
// texture folder) and 124-byte keys.
struct StrKey {
    std::int32_t frame = 0;
    std::uint32_t type = 0; // 0 a source key, 1 a per-frame change for the source before it
    std::array<float, 2> pos{};
    std::array<float, 8> uv{}, xy{}; // xy: corner x at 0-3, y at 4-7, pixels round pos
    float aniframe = 0;
    std::uint32_t anitype = 0;
    float delay = 0, angle = 0;        // angle in degrees (stored as 1024 per turn)
    std::array<float, 4> color{};      // 0..1
    std::uint32_t src_blend = 0, dst_blend = 0, mtpreset = 0; // D3DBLEND values
};
struct StrLayer {
    std::vector<std::string> textures; // as stored (CP949 bytes)
    std::vector<StrKey> keys;
};
struct StrFile {
    std::uint32_t fps = 0, max_key = 0;
    std::vector<StrLayer> layers;
};
[[nodiscard]] StrFile read_str(std::span<const std::byte> bytes);

// One layer at a key index (fractional): which texture and where, or nothing
// when the layer shows nothing then. Port of roBrowserLegacy
// src/Renderer/Effects/StrEffect.js calculateAnimation: the last source key
// at or before the index, moved by the change key right after it.
struct StrPose {
    std::size_t texture = 0;
    std::array<float, 2> pos{};
    std::array<float, 8> xy{};
    float angle = 0;
    std::array<float, 4> color{};
    std::uint32_t src_blend = 0, dst_blend = 0;
};
[[nodiscard]] std::optional<StrPose> str_pose(const StrLayer& layer, double key);

} // namespace ro

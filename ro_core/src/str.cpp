#include "ro/str.hpp"

#include <algorithm>
#include <cmath>
#include <cstring>
#include <stdexcept>

namespace ro {
namespace {

class Reader {
public:
    explicit Reader(std::span<const std::byte> bytes) : bytes_(bytes) {}
    void need(std::size_t size) const {
        if (at_ + size > bytes_.size()) throw std::runtime_error("STR file is truncated");
    }
    std::uint32_t u32() {
        need(4);
        std::uint32_t value = 0;
        for (int i = 3; i >= 0; --i) value = value << 8 | std::uint32_t(bytes_[at_ + std::size_t(i)]);
        at_ += 4;
        return value;
    }
    std::int32_t i32() { return std::int32_t(u32()); }
    float f32() {
        const auto bits = u32();
        float value;
        std::memcpy(&value, &bits, 4);
        return value;
    }
    std::string text(std::size_t size) {
        need(size);
        const auto* begin = reinterpret_cast<const char*>(bytes_.data() + at_);
        at_ += size;
        return std::string(begin, std::find(begin, begin + size, '\0'));
    }
    void skip(std::size_t size) {
        need(size);
        at_ += size;
    }

private:
    std::span<const std::byte> bytes_;
    std::size_t at_ = 0;
};

} // namespace

StrFile read_str(std::span<const std::byte> bytes) {
    Reader in(bytes);
    if (in.text(4) != "STRM") throw std::runtime_error("Not an STR file");
    if (const auto version = in.u32(); version != 0x94) {
        throw std::runtime_error("Unsupported STR version " + std::to_string(version));
    }
    StrFile file;
    file.fps = in.u32();
    file.max_key = in.u32();
    const auto layers = in.u32();
    in.skip(16);
    if (layers > 4096) throw std::runtime_error("STR layer count is not plausible");
    file.layers.resize(layers);
    for (auto& layer : file.layers) {
        const auto textures = in.i32();
        if (textures < 0 || textures > 4096) throw std::runtime_error("STR texture count is not plausible");
        for (std::int32_t i = 0; i < textures; ++i) layer.textures.push_back(in.text(128));
        const auto keys = in.i32();
        if (keys < 0 || keys > 1 << 20) throw std::runtime_error("STR key count is not plausible");
        in.need(std::size_t(keys) * 124);
        layer.keys.resize(std::size_t(keys));
        for (auto& key : layer.keys) {
            key.frame = in.i32();
            key.type = in.u32();
            for (auto& v : key.pos) v = in.f32();
            for (auto& v : key.uv) v = in.f32();
            for (auto& v : key.xy) v = in.f32();
            key.aniframe = in.f32();
            key.anitype = in.u32();
            key.delay = in.f32();
            key.angle = in.f32() / (1024.0f / 360.0f);
            for (auto& v : key.color) v = in.f32() / 255.0f;
            key.src_blend = in.u32();
            key.dst_blend = in.u32();
            key.mtpreset = in.u32();
        }
    }
    return file;
}

std::optional<StrPose> str_pose(const StrLayer& layer, double key) {
    const auto& keys = layer.keys;
    std::int32_t last_frame = 0, last_source = 0;
    std::ptrdiff_t from_id = -1, to_id = -1;
    for (std::size_t i = 0; i < keys.size(); ++i) {
        if (keys[i].frame <= key) {
            if (keys[i].type == 0) from_id = std::ptrdiff_t(i);
            if (keys[i].type == 1) to_id = std::ptrdiff_t(i);
        }
        last_frame = std::max(last_frame, keys[i].frame);
        if (keys[i].type == 0) last_source = std::max(last_source, keys[i].frame);
    }
    if (from_id < 0 || (to_id < 0 && last_frame < key)) return std::nullopt;
    const auto& from = keys[std::size_t(from_id)];
    const float delta = float(key - from.frame);
    StrPose pose;
    pose.src_blend = from.src_blend;
    pose.dst_blend = from.dst_blend;
    float aniframe = from.aniframe;
    if (to_id != from_id + 1 || keys[std::size_t(to_id)].frame != from.frame) {
        // A still frame: nothing when a later source is still to come.
        if (to_id >= 0 && last_source <= from.frame) return std::nullopt;
        pose.pos = from.pos;
        pose.xy = from.xy;
        pose.angle = from.angle;
        pose.color = from.color;
    } else {
        const auto& to = keys[std::size_t(to_id)];
        for (std::size_t i = 0; i < 4; ++i) pose.color[i] = from.color[i] + to.color[i] * delta;
        for (std::size_t i = 0; i < 8; ++i) pose.xy[i] = from.xy[i] + to.xy[i] * delta;
        for (std::size_t i = 0; i < 2; ++i) pose.pos[i] = from.pos[i] + to.pos[i] * delta;
        pose.angle = from.angle + to.angle * delta;
        const float count = float(layer.textures.size());
        switch (to.anitype) {
        case 1: aniframe = from.aniframe + to.aniframe * delta; break;
        case 2: aniframe = std::min(from.aniframe + to.delay * delta, count - 1); break;
        case 3: aniframe = count > 0 ? std::fmod(from.aniframe + to.delay * delta, count) : 0; break;
        case 4: aniframe = count > 0 ? std::fmod(from.aniframe - to.delay * delta, count) : 0; break;
        default: aniframe = 0; break;
        }
    }
    if (aniframe < 0 || std::size_t(aniframe) >= layer.textures.size()) return std::nullopt;
    pose.texture = std::size_t(aniframe);
    return pose;
}

} // namespace ro

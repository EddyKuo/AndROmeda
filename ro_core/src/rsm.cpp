#include "ro/rsm.hpp"

#include <algorithm>
#include <bit>
#include <stdexcept>
#include <string_view>
#include <unordered_map>
#include <utility>

namespace ro {
namespace {

class Reader {
public:
    explicit Reader(std::span<const std::byte> bytes) : bytes_(bytes) {}
    std::span<const std::byte> take(std::size_t size) {
        if (size > bytes_.size()) throw std::runtime_error("Truncated RSM data");
        const auto data = bytes_.first(size);
        bytes_ = bytes_.subspan(size);
        return data;
    }
    std::uint32_t number(unsigned size) {
        const auto data = take(size);
        std::uint32_t result = 0;
        for (unsigned i = 0; i < size; ++i) {
            result |= std::to_integer<std::uint32_t>(data[i]) << (8 * i);
        }
        return result;
    }
    std::int32_t i32() { return std::bit_cast<std::int32_t>(number(4)); }
    float real() { return std::bit_cast<float>(number(4)); }
    std::string name(std::size_t width) {
        const auto data = take(width);
        if (data.empty()) return {};
        const std::string_view field(reinterpret_cast<const char*>(data.data()), data.size());
        return std::string(field.substr(0, field.find('\0')));
    }
    std::string sized_name() { return name(number(4)); }
    std::uint32_t count(std::size_t width) {
        const auto size = number(4);
        if (size > bytes_.size() / width) throw std::runtime_error("Invalid RSM record count");
        return size;
    }
    template<std::size_t N>
    std::array<float, N> floats() {
        std::array<float, N> result;
        for (auto& field : result) field = real();
        return result;
    }
    template<std::size_t N>
    std::vector<RsmKey<N>> keys() {
        const auto size = count(4 + 4 * N);
        std::vector<RsmKey<N>> result;
        result.reserve(size);
        for (std::uint32_t i = 0; i < size; ++i) result.push_back({i32(), floats<N>()});
        return result;
    }
    std::size_t remaining() const { return bytes_.size(); }

private:
    std::span<const std::byte> bytes_;
};

RsmFace read_face(Reader& reader, unsigned version) {
    const auto minimum = version >= 12 ? 24u : 20u;
    const auto length = version >= 22 ? reader.number(4) : minimum;
    if (length < minimum || length % 4) throw std::runtime_error("Invalid RSM face size");
    Reader record(reader.take(length));
    RsmFace face{};
    for (auto& index : face.vertices) index = static_cast<std::uint16_t>(record.number(2));
    for (auto& index : face.texcoords) index = static_cast<std::uint16_t>(record.number(2));
    face.material = static_cast<std::uint16_t>(record.number(2));
    face.reserved = static_cast<std::uint16_t>(record.number(2));
    face.two_sided = record.i32();
    while (record.remaining()) face.smoothing.push_back(record.i32());
    return face;
}

using TextureIndex = std::unordered_map<std::string, std::uint32_t>;

RsmNode read_node(Reader& reader, RsmModel& model, TextureIndex& index) {
    const auto version = model.version;
    const bool modern = version >= 22;
    RsmNode node{};
    node.name = modern ? reader.sized_name() : reader.name(40);
    node.parent = modern ? reader.sized_name() : reader.name(40);
    const auto materials = reader.count(4);
    for (std::uint32_t i = 0; i < materials; ++i) {
        if (version >= 23) {
            auto name = reader.sized_name();
            auto [entry, inserted] = index.try_emplace(name, static_cast<std::uint32_t>(model.textures.size()));
            if (inserted) model.textures.push_back(std::move(name));
            node.materials.push_back(entry->second);
        } else {
            const auto material = reader.number(4);
            if (material >= model.textures.size()) throw std::runtime_error("Invalid RSM texture reference");
            node.materials.push_back(material);
        }
    }
    node.basis = reader.floats<9>();
    node.offset = reader.floats<3>();
    if (!modern) {
        node.position = reader.floats<3>();
        node.angle = reader.real();
        node.axis = reader.floats<3>();
        node.scale = reader.floats<3>();
    }
    const auto vertices = reader.count(12);
    node.vertices.reserve(vertices);
    for (std::uint32_t i = 0; i < vertices; ++i) node.vertices.push_back(reader.floats<3>());
    const auto texcoords = reader.count(version >= 12 ? 12 : 8);
    node.texcoords.reserve(texcoords);
    for (std::uint32_t i = 0; i < texcoords; ++i) {
        const auto color = version >= 12 ? reader.number(4) : 0xffffffff;
        node.texcoords.push_back({color, reader.real(), reader.real()});
    }
    const auto faces = reader.count(modern ? 28 : version >= 12 ? 24 : 20);
    node.faces.reserve(faces);
    for (std::uint32_t i = 0; i < faces; ++i) {
        auto face = read_face(reader, version);
        if (face.material >= materials) throw std::runtime_error("Invalid RSM face material");
        for (auto vertex : face.vertices) {
            if (vertex >= vertices) throw std::runtime_error("Invalid RSM face vertex");
        }
        for (auto texcoord : face.texcoords) {
            if (texcoord >= texcoords) throw std::runtime_error("Invalid RSM face texcoord");
        }
        node.faces.push_back(std::move(face));
    }
    if (version >= 16) node.scales = reader.keys<4>();
    node.rotations = reader.keys<4>();
    if (modern) node.translations = reader.keys<4>();
    if (version >= 23) {
        const auto groups = reader.count(8);
        for (std::uint32_t i = 0; i < groups; ++i) {
            const auto material = reader.i32();
            const auto tracks = reader.count(8);
            for (std::uint32_t j = 0; j < tracks; ++j) {
                node.uv_tracks.push_back({material, reader.i32(), reader.keys<1>()});
            }
        }
    }
    return node;
}

} // namespace

RsmModel read_rsm(std::span<const std::byte> bytes) {
    Reader reader(bytes);
    const auto signature = reader.name(4);
    if (signature != "GRSM" && signature != "GRSX") throw std::runtime_error("Invalid RSM signature");
    const auto major = reader.number(1);
    const auto minor = reader.number(1);
    if (!((major == 1 && minor <= 6) || (major == 2 && minor <= 3))) {
        throw std::runtime_error("Unsupported RSM version");
    }
    RsmModel result{};
    const auto version = result.version = major * 10 + minor;
    const bool modern = version >= 22;
    result.duration = reader.i32();
    result.shading = reader.i32();
    if (version >= 14) result.alpha = static_cast<std::uint8_t>(reader.number(1));
    if (modern) result.frames_per_second = reader.real();
    else reader.take(16);
    if (version <= 22) {
        const auto textures = reader.count(modern ? 4 : 40);
        for (std::uint32_t i = 0; i < textures; ++i) {
            result.textures.push_back(modern ? reader.sized_name() : reader.name(40));
        }
    }

    const auto roots = modern ? reader.count(4) : 1;
    for (std::uint32_t i = 0; i < roots; ++i) {
        result.roots.push_back(modern ? reader.sized_name() : reader.name(40));
    }
    const auto nodes = reader.count(64);
    if (!nodes) throw std::runtime_error("RSM model has no nodes");
    TextureIndex index;
    for (std::uint32_t i = 0; i < nodes; ++i) result.nodes.push_back(read_node(reader, result, index));
    if (version < 16) result.legacy_translations = reader.keys<4>();
    // Volume boxes are optional and unused by rendering. Like roBrowserLegacy
    // Model.js, read the declared boxes that fit and ignore trailing bytes
    // instead of rejecting the model (RSM1: 36 bytes, 40 from 1.3; RSM2 files use
    // 40 or 232 bytes per box). In the 2026-10-02 twRO data every RSM 1.5 file
    // (490 of 490) ends with one more int32 after the volume box count,
    // independent of the node count, and it is 0 in all of them (as are the
    // key and box counts before it). roBrowserLegacy, BrowEdit3 and Korangar
    // do not read that far and RRL has no RSM page, so its meaning is unknown;
    // it is left in unparsed_bytes.
    if (reader.remaining() >= 4) {
        const auto declared = reader.number(4);
        const auto rest = reader.remaining();
        std::uint64_t width = version < 13 ? 36u : 40u;
        if (modern && rest != std::uint64_t(declared) * 40 && rest >= std::uint64_t(declared) * 232) width = 232;
        const auto fitting = std::min<std::uint64_t>(declared, rest / width);
        result.volume_count = static_cast<std::uint32_t>(fitting);
        const auto volume = reader.take(static_cast<std::size_t>(fitting * width));
        result.volume_data.assign(volume.begin(), volume.end());
    }
    result.unparsed_bytes = reader.remaining();
    return result;
}

} // namespace ro

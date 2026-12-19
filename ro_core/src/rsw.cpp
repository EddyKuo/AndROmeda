#include "ro/rsw.hpp"

#include <bit>
#include <exception>
#include <optional>
#include <stdexcept>
#include <string_view>
#include <utility>

namespace ro {
namespace {

class Reader {
public:
    explicit Reader(std::span<const std::byte> bytes) : bytes_(bytes) {}
    std::span<const std::byte> take(std::size_t count) {
        if (count > bytes_.size()) throw std::runtime_error("Truncated RSW data");
        const auto result = bytes_.first(count);
        bytes_ = bytes_.subspan(count);
        return result;
    }
    std::uint8_t byte() { return std::to_integer<std::uint8_t>(take(1).front()); }
    std::uint32_t u32() {
        const auto data = take(4);
        std::uint32_t value = 0;
        for (unsigned i = 0; i < 4; ++i) value |= std::to_integer<std::uint32_t>(data[i]) << (8 * i);
        return value;
    }
    std::int32_t i32() { return std::bit_cast<std::int32_t>(u32()); }
    float real() { return std::bit_cast<float>(u32()); }
    SceneVector vector() { return {real(), real(), real()}; }
    std::string name(std::size_t width) {
        const auto data = take(width);
        const std::string_view field(reinterpret_cast<const char*>(data.data()), data.size());
        return std::string(field.substr(0, field.find('\0')));
    }
    std::size_t count(std::size_t min_size) {
        const auto items = u32();
        if (items > bytes_.size() / min_size) throw std::runtime_error("Invalid RSW record count");
        return items;
    }
    std::span<const std::byte> remaining() const { return bytes_; }

private:
    std::span<const std::byte> bytes_;
};

SceneModel read_model(Reader& reader, unsigned version, std::uint32_t build, unsigned flag_build) {
    SceneModel model;
    if (version >= 13) {
        model.name = reader.name(40);
        model.animation = reader.i32();
        model.animation_speed = reader.real();
        model.collision = reader.i32();
    }
    if (version >= 26 && build >= flag_build) model.editor_flag = reader.byte();
    if (version >= 27) model.editor_value = reader.i32();
    model.file = reader.name(80);
    model.node = reader.name(80);
    model.position = reader.vector();
    model.rotation = reader.vector();
    model.scale = reader.vector();
    return model;
}

// clean_tail, when set, says whether the bytes after the objects were nothing
// or exactly a quadtree; anything else hints at a wrong object layout.
Scene parse(std::span<const std::byte> bytes, unsigned flag_build, bool* clean_tail = nullptr) {
    Reader reader(bytes);
    if (reader.name(4) != "GRSW") throw std::runtime_error("Invalid RSW signature");
    const auto major = reader.byte();
    const auto minor = reader.byte();
    if (minor > 9 || major < 1 || major > 2 || (major == 2 && minor > 7)) {
        throw std::runtime_error("Unsupported RSW version");
    }

    Scene scene;
    const auto version = scene.version = major * 10 + minor;
    if (version >= 25) {
        scene.build = reader.u32();
        scene.header_flag = reader.byte();
    } else if (version >= 22) {
        scene.build = reader.byte();
    }
    scene.ini = reader.name(40);
    scene.gnd = reader.name(40);
    scene.gat = reader.name(40);
    if (version >= 14) scene.source = reader.name(40);
    if (version < 26) {
        GroundWater water{0, 0, 5, 2, 50, 3};
        if (version >= 13) water.level = reader.real();
        if (version >= 18) {
            water.texture = reader.i32();
            water.wave_height = reader.real();
            water.wave_speed = reader.real();
            water.wave_pitch = reader.real();
        }
        if (version >= 19) water.animation_interval = reader.i32();
        // Before 1.3 the file has no water fields; default values would flood
        // every cell above -5, so such scenes carry no water.
        if (version >= 13) scene.water = water;
    }
    if (version >= 15) {
        auto& lighting = scene.lighting;
        lighting.longitude = reader.i32();
        lighting.latitude = reader.i32();
        lighting.diffuse = reader.vector();
        lighting.ambient = reader.vector();
        if (version >= 17) lighting.opacity = reader.real();
    }
    if (version >= 16) {
        scene.bounds = std::array{reader.i32(), reader.i32(), reader.i32(), reader.i32()};
    }
    if (version >= 27 && scene.build >= 221) {
        const auto count = reader.count(4);
        for (std::size_t i = 0; i < count; ++i) scene.editor_data.push_back(reader.u32());
    }

    const auto count = reader.count(4);
    for (std::size_t i = 0; i < count; ++i) {
        switch (reader.u32()) {
        case 1:
            scene.models.push_back(read_model(reader, version, scene.build, flag_build));
            break;
        case 2:
            scene.lights.push_back({reader.name(80), reader.vector(),
                                   {reader.u32(), reader.u32(), reader.u32()}, reader.real()});
            break;
        case 3: {
            SceneSound sound{reader.name(80), reader.name(80), reader.vector(), reader.real(),
                             reader.i32(), reader.i32(), reader.real(), std::nullopt};
            if (version >= 20) sound.cycle = reader.real();
            scene.sounds.push_back(std::move(sound));
            break;
        }
        case 4:
            scene.effects.push_back({reader.name(80), reader.vector(), reader.i32(), reader.real(),
                                    {reader.real(), reader.real(), reader.real(), reader.real()}});
            break;
        default:
            throw std::runtime_error("Unknown RSW object type");
        }
    }
    constexpr std::size_t tree_nodes = 1 + 4 + 16 + 64 + 256 + 1024;
    constexpr std::size_t node_bytes = 12 * 4;
    // The quadtree only serves culling. A block of any other size is ignored
    // rather than rejecting the scene.
    if (clean_tail) {
        const auto rest = reader.remaining().size();
        *clean_tail = rest == 0 || rest == tree_nodes * node_bytes;
    }
    if (reader.remaining().size() == tree_nodes * node_bytes) {
        scene.spatial_index.reserve(tree_nodes);
        for (std::size_t i = 0; i < tree_nodes; ++i) {
            scene.spatial_index.push_back({reader.vector(), reader.vector(),
                                           reader.vector(), reader.vector()});
        }
    }
    return scene;
}

} // namespace

Scene read_rsw(std::span<const std::byte> bytes) {
    // Format references disagree on the exact build that added the model
    // editor_flag byte: 162 or 186.
    bool unsure = false;
    if (bytes.size() >= 10 && bytes[4] == std::byte{2} && bytes[5] == std::byte{6}) {
        Reader header(bytes.subspan(6));
        const auto build = header.u32();
        unsure = build >= 162 && build < 186;
    }
    if (!unsure) return parse(bytes, 186);
    // review ro_core#7: with the wrong layout the objects can still parse
    // (one byte off each model) and only the tail shows it, so a parse that
    // leaves stray bytes is tried the other way too.
    bool clean = false;
    std::optional<Scene> first;
    std::exception_ptr first_error;
    try {
        first = parse(bytes, 186, &clean);
        if (clean) return std::move(*first);
    } catch (const std::runtime_error&) {
        first_error = std::current_exception();
    }
    try {
        auto second = parse(bytes, 162, &clean);
        if (clean || !first) return second;
    } catch (const std::runtime_error&) {
        if (!first) std::rethrow_exception(first_error);
    }
    return std::move(*first);
}

} // namespace ro

#include "ro/gnd.hpp"

#include <bit>
#include <limits>
#include <stdexcept>
#include <string_view>

namespace ro {
namespace {

class Input {
public:
    explicit Input(std::span<const std::byte> bytes) : bytes_(bytes) {}

    std::span<const std::byte> take(std::size_t size) {
        if (size > bytes_.size()) throw std::runtime_error("Truncated GND data");
        const auto data = bytes_.first(size);
        bytes_ = bytes_.subspan(size);
        return data;
    }

    std::uint32_t number(unsigned width) {
        const auto data = take(width);
        std::uint32_t result = 0;
        for (unsigned i = 0; i < width; ++i) {
            result |= std::to_integer<std::uint32_t>(data[i]) << (8 * i);
        }
        return result;
    }

    std::int32_t signed32() { return std::bit_cast<std::int32_t>(number(4)); }
    float real() { return std::bit_cast<float>(number(4)); }

    void require_records(std::uint64_t count, std::uint64_t width) const {
        if (width && count > bytes_.size() / width) {
            throw std::runtime_error("GND record count exceeds input");
        }
    }

private:
    std::span<const std::byte> bytes_;
};

GroundWater read_water(Input& input) {
    return {input.real(), input.signed32(), input.real(), input.real(),
            input.real(), input.signed32()};
}

bool valid_surface(std::int32_t index, std::size_t count) {
    return index == -1 || (index >= 0 && static_cast<std::size_t>(index) < count);
}

} // namespace

Ground read_gnd(std::span<const std::byte> bytes) {
    Input input(bytes);
    const auto signature = input.take(4);
    if (std::string_view(reinterpret_cast<const char*>(signature.data()), 4) != "GRGN") {
        throw std::runtime_error("Invalid GND signature");
    }

    Ground result{};
    const auto major = input.number(1);
    const auto minor = input.number(1);
    if (major != 1 || minor < 7 || minor > 9) throw std::runtime_error("Unsupported GND version");
    result.version = major * 10 + minor;
    result.width = input.number(4);
    result.height = input.number(4);
    result.scale = input.real();
    if (!result.width || !result.height) throw std::runtime_error("Invalid GND dimensions");

    const auto textures = input.number(4);
    const auto name_width = input.number(4);
    if (textures && !name_width) throw std::runtime_error("Invalid GND texture name size");
    input.require_records(textures, name_width);
    result.textures.reserve(textures);
    for (std::uint32_t i = 0; i < textures; ++i) {
        const auto name = input.take(name_width);
        const std::string_view field(reinterpret_cast<const char*>(name.data()), name.size());
        result.textures.emplace_back(field.substr(0, field.find('\0')));
    }

    result.lightmap_count = input.number(4);
    result.lightmap_width = input.number(4);
    result.lightmap_height = input.number(4);
    result.lightmap_stride = input.number(4);
    const auto pixels = std::uint64_t(result.lightmap_width) * result.lightmap_height;
    const auto stride = std::uint64_t(result.lightmap_stride) * 4;
    if (result.lightmap_count && (!pixels || !stride ||
        pixels > std::numeric_limits<std::uint64_t>::max() / stride)) {
        throw std::runtime_error("Invalid GND lightmap dimensions");
    }
    if (result.lightmap_count) {
        const auto lightmap_size = pixels * stride;
        input.require_records(result.lightmap_count, lightmap_size);
        const auto data = input.take(static_cast<std::size_t>(result.lightmap_count * lightmap_size));
        result.lightmaps.assign(data.begin(), data.end());
    }

    const auto surfaces = input.number(4);
    input.require_records(surfaces, 40);
    result.surfaces.reserve(surfaces);
    for (std::uint32_t i = 0; i < surfaces; ++i) {
        GroundSurface surface{};
        for (auto& u : surface.u) u = input.real();
        for (auto& v : surface.v) v = input.real();
        surface.texture = static_cast<std::uint16_t>(input.number(2));
        surface.lightmap = static_cast<std::uint16_t>(input.number(2));
        for (auto& component : surface.bgra) component = static_cast<std::uint8_t>(input.number(1));
        if ((surface.texture != 0xffff && surface.texture >= textures) ||
            (surface.lightmap != 0xffff && result.lightmap_count && surface.lightmap >= result.lightmap_count)) {
            throw std::runtime_error("Invalid GND surface reference");
        }
        // Without lightmaps there is nothing to index; mark the surface as unlit so
        // consumers never index the empty lightmap slices.
        if (!result.lightmap_count) surface.lightmap = 0xffff;
        result.surfaces.push_back(surface);
    }

    const auto cells = std::uint64_t(result.width) * result.height;
    input.require_records(cells, 28);
    result.cells.reserve(static_cast<std::size_t>(cells));
    for (std::uint64_t i = 0; i < cells; ++i) {
        GroundCell cell{};
        for (auto& height : cell.heights) height = input.real();
        cell.top = input.signed32();
        cell.north = input.signed32();
        cell.east = input.signed32();
        if (!valid_surface(cell.top, surfaces) || !valid_surface(cell.north, surfaces) ||
            !valid_surface(cell.east, surfaces)) throw std::runtime_error("Invalid GND cell surface");
        result.cells.push_back(cell);
    }

    if (result.version >= 18) {
        result.water = read_water(input);
        result.water_columns = input.number(4);
        result.water_rows = input.number(4);
        const auto zones = std::uint64_t(result.water_columns) * result.water_rows;
        input.require_records(zones, result.version == 18 ? 4 : 24);
        result.water_zones.reserve(static_cast<std::size_t>(zones));
        for (std::uint64_t i = 0; i < zones; ++i) {
            if (result.version == 19) {
                result.water_zones.push_back(read_water(input));
            } else {
                auto water = *result.water;
                water.level = input.real();
                result.water_zones.push_back(water);
            }
        }
    }
    return result;
}

} // namespace ro

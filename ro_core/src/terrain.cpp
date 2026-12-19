#include "ro/terrain.hpp"

#include <algorithm>
#include <cmath>
#include <limits>
#include <stdexcept>

namespace ro {
namespace {

using Vec3 = std::array<float, 3>;

Vec3 normal(const Vec3& a, const Vec3& b, const Vec3& c) {
    const Vec3 u{b[0] - a[0], b[1] - a[1], b[2] - a[2]};
    const Vec3 v{c[0] - a[0], c[1] - a[1], c[2] - a[2]};
    const Vec3 cross{u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2],
                     u[0] * v[1] - u[1] * v[0]};
    const auto length = std::hypot(cross[0], cross[1], cross[2]);
    // Degenerate faces and faces with non-finite heights are skipped instead of
    // failing the whole map (the caller drops triangles with a zero normal).
    if (length == 0 || !std::isfinite(length)) return {};
    return {cross[0] / length, cross[1] / length, cross[2] / length};
}

void append_surface(const Ground& ground, std::vector<TerrainTriangle>& mesh,
                    std::int32_t index, const std::array<Vec3, 4>& corners,
                    const std::array<std::array<float, 2>, 4>& tile_uv = {},
                    const std::array<Vec3, 4>* corner_normals = nullptr) {
    if (index == -1) return;
    if (index < 0 || static_cast<std::size_t>(index) >= ground.surfaces.size()) {
        throw std::out_of_range("GND mesh surface index");
    }
    const auto& surface = ground.surfaces[index];
    if (surface.texture == 0xffff) return;
    constexpr std::array<std::array<unsigned, 3>, 2> triangles{{{0, 2, 1}, {1, 2, 3}}};
    constexpr std::array<std::array<float, 2>, 4> light_uv{{{0, 0}, {1, 0}, {0, 1}, {1, 1}}};
    for (const auto& indices : triangles) {
        const auto n = normal(corners[indices[0]], corners[indices[1]], corners[indices[2]]);
        if (n == Vec3{}) continue;
        TerrainTriangle triangle{};
        triangle.texture = surface.texture;
        triangle.lightmap = surface.lightmap;
        for (unsigned i = 0; i < indices.size(); ++i) {
            const auto p = indices[i];
            // Top faces: the smoothed corner normal (a zero one, from a corner
            // with no lit top around it, falls back to the face's own).
            const auto vn = corner_normals && (*corner_normals)[p] != Vec3{} ? (*corner_normals)[p] : n;
            triangle.vertices[i] = {corners[p], vn, {surface.u[p], surface.v[p]}, light_uv[p], surface.bgra, tile_uv[p]};
        }
        mesh.push_back(triangle);
    }
}

} // namespace

std::vector<TerrainTriangle> build_terrain(const Ground& ground) {
    if (!ground.width || !ground.height ||
        std::uint64_t(ground.width) * ground.height != ground.cells.size() ||
        !std::isfinite(ground.scale) || ground.scale <= 0) {
        throw std::invalid_argument("Invalid GND dimensions or scale");
    }
    std::vector<TerrainTriangle> mesh;
    if (ground.cells.size() <= mesh.max_size() / 2) mesh.reserve(2 * ground.cells.size());

    // Smooth top normals, as roBrowserLegacy src/Loaders/Ground.js
    // getSmoothNormal: one normal per cell with a top (its two triangles'
    // normals added), then each corner takes the normalized sum of the up to
    // four cells around it. Per-triangle normals made the light jump along
    // every tile's diagonal and edge (docs/9-archive/92-reviews/929-terrain-flat-shading.md).
    const auto corner_of = [&](std::uint32_t x, std::uint32_t y, unsigned corner) {
        const auto& cell = ground.cells[std::size_t(y) * ground.width + x];
        const float px = ground.scale * (x + (corner & 1)), pz = ground.scale * (y + (corner >> 1));
        return Vec3{px, -cell.heights[corner], pz};
    };
    std::vector<Vec3> cell_normals(ground.cells.size());
    for (std::uint32_t y = 0; y < ground.height; ++y) {
        for (std::uint32_t x = 0; x < ground.width; ++x) {
            const auto& cell = ground.cells[std::size_t(y) * ground.width + x];
            if (cell.top < 0) continue;
            const auto a = normal(corner_of(x, y, 0), corner_of(x, y, 2), corner_of(x, y, 1));
            const auto b = normal(corner_of(x, y, 1), corner_of(x, y, 2), corner_of(x, y, 3));
            const Vec3 sum{a[0] + b[0], a[1] + b[1], a[2] + b[2]};
            const auto length = std::hypot(sum[0], sum[1], sum[2]);
            if (length > 0 && std::isfinite(length))
                cell_normals[std::size_t(y) * ground.width + x] = {sum[0] / length, sum[1] / length, sum[2] / length};
        }
    }
    // Grid point (gx, gy) is shared by cells (gx - 1 .. gx, gy - 1 .. gy).
    const auto smooth = [&](std::uint32_t gx, std::uint32_t gy) {
        Vec3 sum{};
        for (int dy = -1; dy <= 0; ++dy) {
            for (int dx = -1; dx <= 0; ++dx) {
                const auto cx = std::int64_t(gx) + dx, cy = std::int64_t(gy) + dy;
                if (cx < 0 || cy < 0 || cx >= ground.width || cy >= ground.height) continue;
                const auto& n = cell_normals[std::size_t(cy) * ground.width + std::size_t(cx)];
                for (int i = 0; i < 3; ++i) sum[i] += n[i];
            }
        }
        const auto length = std::hypot(sum[0], sum[1], sum[2]);
        return length > 0 && std::isfinite(length) ? Vec3{sum[0] / length, sum[1] / length, sum[2] / length} : Vec3{};
    };

    for (std::uint32_t y = 0; y < ground.height; ++y) {
        for (std::uint32_t x = 0; x < ground.width; ++x) {
            const auto cell_index = std::size_t(y) * ground.width + x;
            const auto& cell = ground.cells[cell_index];
            const float west = ground.scale * x, east = ground.scale * (x + 1);
            const float south = ground.scale * y, north = ground.scale * (y + 1);
            const Vec3 sw{west, -cell.heights[0], south};
            const Vec3 se{east, -cell.heights[1], south};
            const Vec3 nw{west, -cell.heights[2], north};
            const Vec3 ne{east, -cell.heights[3], north};
            // roBrowserLegacy Ground.js: sw (x + 0.5, y + 0.5) ... ne (x + 1.5, y + 1.5).
            const float u0 = (x + 0.5f) / ground.width, u1 = (x + 1.5f) / ground.width;
            const float v0 = (y + 0.5f) / ground.height, v1 = (y + 1.5f) / ground.height;
            const std::array<Vec3, 4> corner_normals{smooth(x, y), smooth(x + 1, y), smooth(x, y + 1), smooth(x + 1, y + 1)};
            append_surface(ground, mesh, cell.top, {sw, se, nw, ne}, {{{u0, v0}, {u1, v0}, {u0, v1}, {u1, v1}}},
                           &corner_normals);

            if (cell.north != -1 && y + 1 < ground.height) {
                const auto& next = ground.cells[cell_index + ground.width];
                const Vec3 next_west{west, -next.heights[0], north};
                const Vec3 next_east{east, -next.heights[1], north};
                append_surface(ground, mesh, cell.north, {nw, ne, next_west, next_east});
            }
            if (cell.east != -1 && x + 1 < ground.width) {
                const auto& next = ground.cells[cell_index + 1];
                const Vec3 next_south{east, -next.heights[0], south};
                const Vec3 next_north{east, -next.heights[2], north};
                append_surface(ground, mesh, cell.east, {ne, se, next_north, next_south});
            }
        }
    }
    return mesh;
}

TextureImage build_tile_colors(const Ground& ground) {
    if (!ground.width || !ground.height || std::uint64_t(ground.width) * ground.height != ground.cells.size()) {
        throw std::invalid_argument("Invalid GND dimensions");
    }
    TextureImage out;
    out.width = ground.width;
    out.height = ground.height;
    out.pixels.resize(ground.cells.size());
    for (std::size_t i = 0; i < ground.cells.size(); ++i) {
        const auto top = ground.cells[i].top;
        if (top < 0 || static_cast<std::size_t>(top) >= ground.surfaces.size()) continue;
        const auto& c = ground.surfaces[top].bgra;
        out.pixels[i] = {c[2], c[1], c[0], c[3]};
    }
    return out;
}

GroundLightmap build_ground_lightmap(const Ground& ground, unsigned max_extent) {
    if (!ground.lightmap_count) return {};
    const auto width = ground.lightmap_width;
    const auto height = ground.lightmap_height;
    if (!width || !height || max_extent < 3 || width > max_extent - 2 || height > max_extent - 2 ||
        ground.lightmap_stride != 1) {
        throw std::invalid_argument("Unsupported ground lightmap dimensions or format");
    }
    const auto pixels = std::uint64_t(width) * height;
    if (pixels > ground.lightmaps.size() / 4 / ground.lightmap_count ||
        pixels * 4 * ground.lightmap_count != ground.lightmaps.size()) {
        throw std::invalid_argument("Invalid ground lightmap data length");
    }
    const auto tile_width = width + 2, tile_height = height + 2;
    const auto max_columns = max_extent / tile_width, max_rows = max_extent / tile_height;
    const auto count = std::uint64_t(ground.lightmap_count);
    const auto minimum_columns = (count + max_rows - 1) / max_rows;
    if (minimum_columns > max_columns) throw std::length_error("Ground lightmap atlas exceeds extent");
    const auto balanced = static_cast<std::uint64_t>(std::ceil(std::sqrt(double(count) * tile_height / tile_width)));
    const auto columns = std::clamp(balanced, minimum_columns, std::min(count, std::uint64_t(max_columns)));
    const auto rows = (count + columns - 1) / columns;
    GroundLightmap result;
    auto& output = result.image;
    output.width = static_cast<unsigned>(columns * tile_width);
    output.height = static_cast<unsigned>(rows * tile_height);
    const auto output_pixels = std::uint64_t(output.width) * output.height;
    if (output_pixels > output.pixels.max_size()) throw std::length_error("Ground lightmap atlas is too large");
    output.pixels.resize(static_cast<std::size_t>(output_pixels));
    result.slices.reserve(ground.lightmap_count);
    for (std::uint64_t i = 0; i < count; ++i) {
        const auto x = static_cast<unsigned>(i % columns) * tile_width;
        const auto y = static_cast<unsigned>(i / columns) * tile_height;
        const auto data = std::span(ground.lightmaps).subspan(static_cast<std::size_t>(i * pixels * 4));
        for (unsigned row = 0; row < tile_height; ++row) {
            for (unsigned col = 0; col < tile_width; ++col) {
                const auto source = std::size_t(std::clamp(row, 1u, height) - 1) * width +
                                    std::clamp(col, 1u, width) - 1;
                const auto rgb = static_cast<std::size_t>(pixels) + source * 3;
                output.pixels[std::size_t(y + row) * output.width + x + col] = {
                    std::to_integer<std::uint8_t>(data[rgb]),
                    std::to_integer<std::uint8_t>(data[rgb + 1]),
                    std::to_integer<std::uint8_t>(data[rgb + 2]),
                    std::to_integer<std::uint8_t>(data[source])
                };
            }
        }
        // The GND slice's outer ring repeats its neighbours' texels: sample
        // from texel edge 1 to width - 1, as roBrowserLegacy Ground.js
        // lightmap_atlas does (cell + 0.125 .. cell + 0.875 of 8), so the
        // light meets the next tile's without a seam. (+1: the atlas border.)
        result.slices.push_back({(x + 2.0f) / output.width, (y + 2.0f) / output.height,
                                 float(x + width) / output.width, float(y + height) / output.height});
    }
    return result;
}

std::vector<WaterRegion> build_water(const Ground& ground) {
    if (!ground.water) return {};
    if (!ground.width || !ground.height ||
        std::uint64_t(ground.width) * ground.height != ground.cells.size() ||
        !std::isfinite(ground.scale) || ground.scale <= 0) {
        throw std::invalid_argument("Invalid GND water grid");
    }
    std::vector<WaterRegion> regions;
    if (ground.water_zones.empty()) {
        regions.push_back({*ground.water, {}});
    } else {
        if (std::uint64_t(ground.water_columns) * ground.water_rows != ground.water_zones.size()) {
            throw std::invalid_argument("Invalid GND water zones");
        }
        regions.reserve(ground.water_zones.size());
        for (const auto& zone : ground.water_zones) regions.push_back({zone, {}});
    }

    constexpr unsigned repeat_cells = 5;
    for (std::uint32_t y = 0; y < ground.height; ++y) {
        for (std::uint32_t x = 0; x < ground.width; ++x) {
            const auto& cell = ground.cells[std::size_t(y) * ground.width + x];
            if (cell.top < 0 || ground.surfaces.at(cell.top).texture == 0xffff) continue;
            std::size_t index = 0;
            if (!ground.water_zones.empty()) {
                const auto column = std::uint64_t(x) * ground.water_columns / ground.width;
                const auto row = std::uint64_t(y) * ground.water_rows / ground.height;
                index = static_cast<std::size_t>(row * ground.water_columns + column);
            }
            auto& region = regions[index];
            const auto& water = region.settings;
            if (water.texture < 0 || !std::isfinite(water.level) || !std::isfinite(water.wave_height)) continue;
            const auto crest = water.level - std::abs(water.wave_height);
            if (std::ranges::none_of(cell.heights, [crest](float height) { return height > crest; })) continue;

            const float west = ground.scale * x, east = ground.scale * (x + 1);
            const float south = ground.scale * y, north = ground.scale * (y + 1);
            const float u = float(x % repeat_cells) / repeat_cells;
            const float v = float(y % repeat_cells) / repeat_cells;
            const float next_u = float(x % repeat_cells + 1) / repeat_cells;
            const float next_v = float(y % repeat_cells + 1) / repeat_cells;
            const float elevation = -water.level;
            const WaterVertex sw{{west, elevation, south}, {u, v}};
            const WaterVertex se{{east, elevation, south}, {next_u, v}};
            const WaterVertex nw{{west, elevation, north}, {u, next_v}};
            const WaterVertex ne{{east, elevation, north}, {next_u, next_v}};
            region.triangles.push_back({sw, nw, se});
            region.triangles.push_back({se, nw, ne});
        }
    }
    return regions;
}

} // namespace ro

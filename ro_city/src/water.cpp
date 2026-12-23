#include "ro_city/water.hpp"

#include <algorithm>
#include <cmath>
#include <map>
#include <numbers>
#include <numeric>

namespace ro_city {
namespace {

Vec3 place(const Mat4& m, const float* p) {
    Vec3 out{};
    for (std::size_t r = 0; r < 3; ++r) out[r] = m[r] * p[0] + m[4 + r] * p[1] + m[8 + r] * p[2] + m[12 + r];
    return out;
}
float across(const Vec3& a, const Vec3& b) { return std::hypot(a[0] - b[0], a[2] - b[2]); }

// Two numbers 0..1 of a drop and of its throw; the spray shader has the same.
float own(double n, double k) {
    const double v = std::sin(n * 12.9898 + k * 78.233) * 43758.5453;
    return float(v - std::floor(v));
}

// Where a line straight down through (x, z) meets the triangle, if it does.
std::optional<float> height_in(const Vec3& a, const Vec3& b, const Vec3& c, float x, float z) {
    const float d = (b[0] - a[0]) * (c[2] - a[2]) - (c[0] - a[0]) * (b[2] - a[2]);
    if (std::abs(d) < 1e-9f) return std::nullopt;
    const float u = ((x - a[0]) * (c[2] - a[2]) - (c[0] - a[0]) * (z - a[2])) / d;
    const float v = ((b[0] - a[0]) * (z - a[2]) - (x - a[0]) * (b[2] - a[2])) / d;
    if (u < 0 || v < 0 || u + v > 1) return std::nullopt;
    return a[1] + u * (b[1] - a[1]) + v * (c[1] - a[1]);
}

} // namespace

bool is_basin_water(std::string_view material) {
    return material == "pron_water" || material == "water_still" || material.ends_with(":water");
}

float Spill::seconds() const { return std::sqrt(2 * std::max(drop, 0.f) / water_gravity); }

std::vector<Basin> find_basins(const City& city) {
    std::vector<Basin> basins;
    for (const auto& instance : city.instances) {
        if (instance.layer == Layer::water || instance.mesh < 0 || std::size_t(instance.mesh) >= city.meshes.size()) continue;
        const auto& mesh = city.meshes[std::size_t(instance.mesh)];
        std::vector<Vec3> world;
        std::vector<bool> wet; // the triangle is water
        bool any = false;
        for (const auto& primitive : mesh.primitives)
            any = any || (primitive.material >= 0 && std::size_t(primitive.material) < city.materials.size() &&
                          is_basin_water(city.materials[std::size_t(primitive.material)].name));
        if (!any) continue;
        world.reserve(mesh.vertices.size());
        for (const auto& v : mesh.vertices) world.push_back(place(instance.matrix, v.position));
        wet.assign(mesh.indices.size() / 3, false);
        for (const auto& primitive : mesh.primitives)
            if (primitive.material >= 0 && std::size_t(primitive.material) < city.materials.size() &&
                is_basin_water(city.materials[std::size_t(primitive.material)].name))
                for (std::uint32_t i = primitive.first; i + 2 < primitive.first + primitive.count; i += 3) wet[i / 3] = true;

        // The water faces in pieces that touch: one piece, one basin.
        std::vector<std::size_t> parent(wet.size());
        std::iota(parent.begin(), parent.end(), std::size_t{0});
        const auto root = [&](std::size_t i) {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        };
        std::map<std::array<long long, 3>, std::size_t> seen;
        for (std::size_t t = 0; t < wet.size(); ++t) {
            if (!wet[t]) continue;
            for (std::size_t k = 0; k < 3; ++k) {
                const auto& p = world[mesh.indices[t * 3 + k]];
                const std::array<long long, 3> key{std::llround(p[0] * 100), std::llround(p[1] * 100), std::llround(p[2] * 100)};
                const auto [at, added] = seen.try_emplace(key, t);
                if (!added) parent[root(t)] = root(at->second);
            }
        }
        std::map<std::size_t, std::vector<std::size_t>> pieces;
        for (std::size_t t = 0; t < wet.size(); ++t)
            if (wet[t]) pieces[root(t)].push_back(t);

        for (const auto& [_, triangles] : pieces) {
            Vec3 low{1e30f, 1e30f, 1e30f}, high{-1e30f, -1e30f, -1e30f};
            for (const auto t : triangles)
                for (std::size_t k = 0; k < 3; ++k) {
                    const auto& p = world[mesh.indices[t * 3 + k]];
                    for (std::size_t c = 0; c < 3; ++c) low[c] = std::min(low[c], p[c]), high[c] = std::max(high[c], p[c]);
                }
            Basin basin;
            basin.center = {(low[0] + high[0]) / 2, (low[1] + high[1]) / 2, (low[2] + high[2]) / 2};
            for (const auto t : triangles)
                for (std::size_t k = 0; k < 3; ++k) basin.radius = std::max(basin.radius, across(world[mesh.indices[t * 3 + k]], basin.center));
            // Not level, or too small to see: leave it to the plain shader.
            if (basin.radius < 0.5f || high[1] - low[1] > 0.1f * basin.radius) continue;
            const float y = basin.center[1];

            // The bed: straight down from a few places of the surface to the first thing under it.
            float sum = 0;
            int hits = 0;
            for (int i = 0; i < 9; ++i) {
                const float a = float(i) * std::numbers::pi_v<float> / 4, r = i < 8 ? basin.radius * 0.5f : 0.f;
                const float x = basin.center[0] + r * std::cos(a), z = basin.center[2] + r * std::sin(a);
                std::optional<float> top;
                for (std::size_t t = 0; t < wet.size(); ++t) {
                    if (wet[t]) continue;
                    const auto h = height_in(world[mesh.indices[t * 3]], world[mesh.indices[t * 3 + 1]], world[mesh.indices[t * 3 + 2]], x, z);
                    if (h && *h < y - 0.01f && (!top || *h > *top)) top = h;
                }
                if (top) sum += y - *top, ++hits;
            }
            const float base = y - instance.matrix[13]; // nothing under it in the model: the ground it stands on
            basin.closed = hits > 4;
            basin.depth = std::max(hits ? sum / float(hits) : (base > 0.3f ? base : basin.radius * 0.3f), 0.3f);

            // The edge that holds it: the farthest part of the model about as high as the water.
            basin.rim = basin.radius;
            const float band = std::max(0.12f * basin.radius, 0.3f);
            for (const auto& p : world)
                if (std::abs(p[1] - y) < band) {
                    const float r = across(p, basin.center);
                    if (r < 1.4f * basin.radius) basin.rim = std::max(basin.rim, r);
                }
            basins.push_back(basin);
        }
    }
    return basins;
}

std::vector<Spill> find_spills(const std::vector<Basin>& basins) {
    std::vector<Spill> spills;
    for (const auto& upper : basins) {
        // The highest wide basin under it catches the water.
        const Basin* below = nullptr;
        for (const auto& lower : basins) {
            if (&lower == &upper || lower.center[1] > upper.center[1] - 0.5f) continue;
            if (across(lower.center, upper.center) + upper.rim * 1.05f > lower.radius) continue;
            if (!below || lower.center[1] > below->center[1]) below = &lower;
        }
        if (!below) continue;
        Spill spill;
        spill.center = upper.center;
        spill.lip = upper.rim;
        spill.drop = upper.center[1] - below->center[1];
        // Water slides over the edge slowly; it must still land in the basin.
        const float room = below->radius - across(below->center, upper.center) - spill.lip;
        spill.speed = std::min(3.5f, 0.85f * room / spill.seconds());
        spill.lands = spill.lip + spill.speed * spill.seconds();
        spills.push_back(spill);
    }
    return spills;
}

float drop_period(int drop) { return 0.42f + 0.30f * own(drop, 1); }

Drop drop_at(int drop, double seconds) {
    const double period = drop_period(drop), phase = seconds / period + own(drop, 2);
    const double loop = std::floor(phase);
    const float age = float(phase - loop), high = 0.12f + 0.40f * own(drop, loop + 5) * own(drop, loop + 6);
    Drop d;
    d.angle = 2 * std::numbers::pi_v<float> * own(drop + 0.5, loop);
    d.out = (own(drop, loop + 3) - 0.4f) * 1.6f + age * (0.6f + 1.4f * own(drop, loop + 4));
    d.up = 0.5f * water_gravity * float(period * period) * age * (1 - age) * high;
    d.alpha = std::sin(std::numbers::pi_v<float> * age);
    return d;
}

float ring_distance(int ring, double seconds) {
    const double phase = seconds / ring_period + ring / 3.0;
    return ring_speed * ring_period * float(phase - std::floor(phase));
}

float ring_strength(int ring, double seconds) {
    const double phase = seconds / ring_period + ring / 3.0;
    const float age = float(phase - std::floor(phase));
    return (1 - age) * (1 - age) * std::min(age / 0.08f, 1.f);
}

Mat4 mirrored_view(const Mat4& view, float y) {
    // view × (the mirror: y to 2y - y)
    Mat4 out = view;
    for (std::size_t r = 0; r < 4; ++r) {
        out[12 + r] = view[12 + r] + 2 * y * view[4 + r];
        out[4 + r] = -view[4 + r];
    }
    return out;
}

Mat4 inverse(const Mat4& m) {
    // Cofactors, as in the MESA GLU code.
    Mat4 inv{};
    inv[0] = m[5] * m[10] * m[15] - m[5] * m[11] * m[14] - m[9] * m[6] * m[15] + m[9] * m[7] * m[14] + m[13] * m[6] * m[11] - m[13] * m[7] * m[10];
    inv[4] = -m[4] * m[10] * m[15] + m[4] * m[11] * m[14] + m[8] * m[6] * m[15] - m[8] * m[7] * m[14] - m[12] * m[6] * m[11] + m[12] * m[7] * m[10];
    inv[8] = m[4] * m[9] * m[15] - m[4] * m[11] * m[13] - m[8] * m[5] * m[15] + m[8] * m[7] * m[13] + m[12] * m[5] * m[11] - m[12] * m[7] * m[9];
    inv[12] = -m[4] * m[9] * m[14] + m[4] * m[10] * m[13] + m[8] * m[5] * m[14] - m[8] * m[6] * m[13] - m[12] * m[5] * m[10] + m[12] * m[6] * m[9];
    inv[1] = -m[1] * m[10] * m[15] + m[1] * m[11] * m[14] + m[9] * m[2] * m[15] - m[9] * m[3] * m[14] - m[13] * m[2] * m[11] + m[13] * m[3] * m[10];
    inv[5] = m[0] * m[10] * m[15] - m[0] * m[11] * m[14] - m[8] * m[2] * m[15] + m[8] * m[3] * m[14] + m[12] * m[2] * m[11] - m[12] * m[3] * m[10];
    inv[9] = -m[0] * m[9] * m[15] + m[0] * m[11] * m[13] + m[8] * m[1] * m[15] - m[8] * m[3] * m[13] - m[12] * m[1] * m[11] + m[12] * m[3] * m[9];
    inv[13] = m[0] * m[9] * m[14] - m[0] * m[10] * m[13] - m[8] * m[1] * m[14] + m[8] * m[2] * m[13] + m[12] * m[1] * m[10] - m[12] * m[2] * m[9];
    inv[2] = m[1] * m[6] * m[15] - m[1] * m[7] * m[14] - m[5] * m[2] * m[15] + m[5] * m[3] * m[14] + m[13] * m[2] * m[7] - m[13] * m[3] * m[6];
    inv[6] = -m[0] * m[6] * m[15] + m[0] * m[7] * m[14] + m[4] * m[2] * m[15] - m[4] * m[3] * m[14] - m[12] * m[2] * m[7] + m[12] * m[3] * m[6];
    inv[10] = m[0] * m[5] * m[15] - m[0] * m[7] * m[13] - m[4] * m[1] * m[15] + m[4] * m[3] * m[13] + m[12] * m[1] * m[7] - m[12] * m[3] * m[5];
    inv[14] = -m[0] * m[5] * m[14] + m[0] * m[6] * m[13] + m[4] * m[1] * m[14] - m[4] * m[2] * m[13] - m[12] * m[1] * m[6] + m[12] * m[2] * m[5];
    inv[3] = -m[1] * m[6] * m[11] + m[1] * m[7] * m[10] + m[5] * m[2] * m[11] - m[5] * m[3] * m[10] - m[9] * m[2] * m[7] + m[9] * m[3] * m[6];
    inv[7] = m[0] * m[6] * m[11] - m[0] * m[7] * m[10] - m[4] * m[2] * m[11] + m[4] * m[3] * m[10] + m[8] * m[2] * m[7] - m[8] * m[3] * m[6];
    inv[11] = -m[0] * m[5] * m[11] + m[0] * m[7] * m[9] + m[4] * m[1] * m[11] - m[4] * m[3] * m[9] - m[8] * m[1] * m[7] + m[8] * m[3] * m[5];
    inv[15] = m[0] * m[5] * m[10] - m[0] * m[6] * m[9] - m[4] * m[1] * m[10] + m[4] * m[2] * m[9] + m[8] * m[1] * m[6] - m[8] * m[2] * m[5];
    const float det = m[0] * inv[0] + m[1] * inv[4] + m[2] * inv[8] + m[3] * inv[12];
    if (std::abs(det) < 1e-20f) return Mat4{1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1};
    for (auto& v : inv) v /= det;
    return inv;
}

Mat4 clipped_projection(const Mat4& projection, const Mat4& view, float y) {
    // The plane y = h, kept side up, in eye space: a plane goes by the inverse transpose.
    const auto back = inverse(view);
    std::array<float, 4> plane{};
    const std::array<float, 4> world{0, 1, 0, -y};
    for (std::size_t c = 0; c < 4; ++c)
        for (std::size_t k = 0; k < 4; ++k) plane[c] += back[c * 4 + k] * world[k]; // (V^-1)^T p
    // The far corner of the clip box on the plane's side, back in eye space.
    const auto sign = [](float v) { return v > 0 ? 1.f : v < 0 ? -1.f : 0.f; };
    const auto unproject = inverse(projection);
    const std::array<float, 4> corner{sign(plane[0]), sign(plane[1]), 1, 1};
    std::array<float, 4> q{};
    for (std::size_t r = 0; r < 4; ++r)
        for (std::size_t k = 0; k < 4; ++k) q[r] += unproject[k * 4 + r] * corner[k];
    const float d = plane[0] * q[0] + plane[1] * q[1] + plane[2] * q[2] + plane[3] * q[3];
    if (std::abs(d) < 1e-12f) return projection;
    Mat4 out = projection;
    for (std::size_t k = 0; k < 4; ++k) out[k * 4 + 2] = plane[k] * (2 / d) - projection[k * 4 + 3]; // the third row
    return out;
}

} // namespace ro_city

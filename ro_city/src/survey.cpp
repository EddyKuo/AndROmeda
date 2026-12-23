#include "survey.hpp"

#include "ro_city/lamp_light.hpp"
#include "ro_city/river.hpp"

#include <algorithm>
#include <cmath>
#include <map>
#include <tuple>

namespace ro_city {
namespace {

Vec3 placed(const Mat4& m, const Vec3& p) {
    Vec3 r{};
    for (std::size_t row = 0; row < 3; ++row) r[row] = m[row] * p[0] + m[4 + row] * p[1] + m[8 + row] * p[2] + m[12 + row];
    return r;
}

// One light for each fire, and one for each few steps of lit windows,
// however many kinds of glass a house has. What burns, and what a window is
// made of, decide the kind (lamp_light.hpp kind_of).
void find_lamps(City& city) {
    struct Spot {
        Vec3 middle{}, normal{};
        float area = 0, paper = 0; // paper: how much of it is lattice over paper
        bool flame = false;
    };
    for (const auto& instance : city.instances) {
        if (instance.layer != Layer::building) continue;
        const auto& mesh = city.meshes[std::size_t(instance.mesh)];
        std::map<std::array<int, 4>, Spot> spots; // a fire looks no way: 0 comes first in its key
        std::vector<Vec3> glass; // the middles of the panes round a lantern's flame
        for (const auto& primitive : mesh.primitives) {
            if (primitive.material < 0) continue;
            const auto& name = city.materials[std::size_t(primitive.material)].name;
            const bool fire = name == "ember" || name == "flame", window = name.starts_with("lattice_");
            if (!fire && !window) continue;
            // A lantern's panes: the flame inside gives its light.
            const bool pane = window && (name.find("lamp") != name.npos || name == "lattice_glass");
            const float size = fire ? 14.f : 30.f;
            for (std::uint32_t i = primitive.first; i + 2 < primitive.first + primitive.count; i += 3) {
                Vec3 p[3], middle{};
                for (std::size_t c = 0; c < 3; ++c) {
                    const auto& v = mesh.vertices[mesh.indices[i + c]];
                    p[c] = placed(instance.matrix, {v.position[0], v.position[1], v.position[2]});
                    for (std::size_t k = 0; k < 3; ++k) middle[k] += p[c][k] / 3;
                }
                const Vec3 a{p[1][0] - p[0][0], p[1][1] - p[0][1], p[1][2] - p[0][2]};
                const Vec3 b{p[2][0] - p[0][0], p[2][1] - p[0][1], p[2][2] - p[0][2]};
                Vec3 n{a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]};
                const float area = std::sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]) / 2;
                if (area < 1e-4f) continue;
                if (pane) glass.push_back(middle);
                if (pane && name != "lattice_glass") continue;
                // Walls that look different ways do not share a light.
                const int way = fire ? 0 : std::abs(n[0]) > std::abs(n[2]) ? (n[0] > 0 ? 1 : 2) : (n[2] > 0 ? 3 : 4);
                auto& spot = spots[{way, int(std::floor(middle[0] / size)), int(std::floor(middle[1] / size)),
                                    int(std::floor(middle[2] / size))}];
                for (std::size_t k = 0; k < 3; ++k) spot.middle[k] += middle[k] * area, spot.normal[k] += n[k] / 2;
                spot.area += area;
                spot.flame = spot.flame || name == "flame";
                if (window && paper_lattice(name)) spot.paper += area;
            }
        }
        const auto first = city.lamps.size();
        struct Burning {
            Vec3 normal{};
            float area = 0;
            bool flame = false;
        };
        std::vector<Burning> burning; // for each fire of this model, from first on
        for (const auto& [key, spot] : spots) {
            const bool fire = key[0] == 0;
            if (!fire && spot.area < 12) continue;
            Lamp lamp;
            const auto& n = spot.normal;
            const float length = std::max(std::sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]), 1e-6f);
            for (std::size_t k = 0; k < 3; ++k) lamp.position[k] = spot.middle[k] / spot.area + (fire ? 0.f : 5 * n[k] / length);
            // A flame behind glass burns steady and a little lower; an open one flickers.
            const bool glazed = fire && std::ranges::any_of(glass, [&](const Vec3& g) {
                return std::hypot(g[0] - lamp.position[0], g[1] - lamp.position[1], g[2] - lamp.position[2]) < 9;
            });
            if (fire) lamp.position[1] += glazed ? 2 : 4;
            lamp.fire = fire;
            lamp.flame = fire && !glazed;
            // A wall's windows share a light: paper if most of them are paper.
            lamp.source = !fire && spot.paper * 2 > spot.area ? Lamp::Source::paper : Lamp::Source::usual;
            lamp.radius = !fire ? reach_of(kind_of(lamp)) : glazed ? Lamp::glass_reach : Lamp::fire_reach;
            if (!fire) lamp.facing = {n[0] / length, n[1] / length, n[2] / length};
            // The heads of one lamp post shine as one.
            const auto same = std::find_if(city.lamps.begin() + std::ptrdiff_t(first), city.lamps.end(), [&](const Lamp& o) {
                return fire && o.fire && std::hypot(o.position[0] - lamp.position[0], o.position[1] - lamp.position[1], o.position[2] - lamp.position[2]) < 16;
            });
            const auto index = std::size_t(same - city.lamps.begin());
            if (same == city.lamps.end()) {
                city.lamps.push_back(lamp);
            } else {
                for (std::size_t k = 0; k < 3; ++k) same->position[k] = (same->position[k] + lamp.position[k]) / 2;
            }
            if (!fire) continue;
            if (burning.size() <= index - first) burning.resize(index - first + 1);
            auto& burns = burning[index - first];
            for (std::size_t k = 0; k < 3; ++k) burns.normal[k] += n[k];
            burns.area += spot.area;
            burns.flame = burns.flame || spot.flame;
        }
        // What burns there: a fire behind glass stays a glass lamp.
        for (std::size_t i = 0; i < burning.size(); ++i) {
            auto& lamp = city.lamps[first + i];
            const auto& burns = burning[i];
            if (!lamp.fire || !lamp.flame || burns.area <= 0) continue;
            const float facing = std::hypot(burns.normal[0], burns.normal[1], burns.normal[2]) / burns.area;
            lamp.source = fire_source(burns.flame, burns.area, facing);
            if (lamp.source == Lamp::Source::usual) continue;
            lamp.flame = lamp.source == Lamp::Source::candle;
            lamp.radius = reach_of(kind_of(lamp));
        }
    }
}
// Candles stand in groups, each its own model: a group gives one light, or
// the few lamps that throw shadows would all be spent on one table.
void gather_candles(City& city) {
    auto& lamps = city.lamps;
    for (std::size_t i = 0; i < lamps.size(); ++i) {
        if (lamps[i].source != Lamp::Source::candle || !lamps[i].fire) continue;
        for (std::size_t j = i + 1; j < lamps.size();) {
            const auto& o = lamps[j];
            if (o.fire && o.source == Lamp::Source::candle &&
                std::hypot(o.position[0] - lamps[i].position[0], o.position[1] - lamps[i].position[1], o.position[2] - lamps[i].position[2]) < 10) {
                lamps.erase(lamps.begin() + std::ptrdiff_t(j));
                continue;
            }
            ++j;
        }
    }
}

// How high the ground lies under the water and how far the bank is; then how
// the water runs (river.hpp).
void sound_water(City& city) {
    auto& shore = city.shore;
    Vec3 low{1e30f, 1e30f, 1e30f}, high{-1e30f, -1e30f, -1e30f};
    for (const auto& instance : city.instances) {
        if (instance.layer != Layer::water) continue;
        const auto& mesh = city.meshes[std::size_t(instance.mesh)];
        for (const auto& corner : {mesh.low, mesh.high}) {
            const auto p = placed(instance.matrix, corner);
            for (std::size_t k = 0; k < 3; ++k) low[k] = std::min(low[k], p[k]), high[k] = std::max(high[k], p[k]);
        }
    }
    if (low[0] > high[0]) return;
    const float level = high[1];
    // Springs feed the water from higher ground: the grid reaches them too.
    for (const auto& s : city.springs) {
        low[0] = std::min(low[0], s[0] - 20), high[0] = std::max(high[0], s[0] + 20);
        low[2] = std::min(low[2], s[1] - 20), high[2] = std::max(high[2], s[1] + 20);
    }
    constexpr float step = 2.5f;
    // Even, so that the current's cells are two of these each way.
    const auto even = [](int v) { return v + (v & 1); };
    shore.width = even(std::clamp(int((high[0] - low[0]) / step) + 1, 2, 2048));
    shore.height = even(std::clamp(int((high[2] - low[2]) / step) + 1, 2, 2048));
    shore.x = low[0], shore.z = low[2];
    shore.size_x = float(shore.width) * step, shore.size_z = float(shore.height) * step;
    const auto at = [&](int x, int z) { return std::size_t(z) * std::size_t(shore.width) + std::size_t(x); };
    Bed bed;
    bed.width = shore.width, bed.height = shore.height, bed.x = shore.x, bed.z = shore.z, bed.step = step, bed.level = level;
    auto& ground = bed.ground;
    ground.assign(at(0, shore.height), -1e6f);
    bed.solid.assign(ground.size(), 0);
    bed.map = {1e30f, 1e30f, -1e30f, -1e30f};
    // Lays each triangle over the cells under it; `seen` gets the cell and the height there.
    const auto lay = [&](const Instance& instance, const auto& seen) {
        const auto& mesh = city.meshes[std::size_t(instance.mesh)];
        for (std::size_t i = 0; i + 2 < mesh.indices.size(); i += 3) {
            Vec3 p[3];
            for (std::size_t c = 0; c < 3; ++c) {
                const auto& v = mesh.vertices[mesh.indices[i + c]].position;
                p[c] = placed(instance.matrix, {v[0], v[1], v[2]});
            }
            if (!seen(p, std::size_t(-1), 0.f)) continue; // asked once a triangle: is it wanted?
            const float d = (p[1][2] - p[2][2]) * (p[0][0] - p[2][0]) + (p[2][0] - p[1][0]) * (p[0][2] - p[2][2]);
            if (std::abs(d) < 1e-5f) continue;
            const auto span = [&](std::size_t k, float from, int count) {
                const auto [a, b] = std::minmax({p[0][k], p[1][k], p[2][k]});
                return std::pair{std::max(int(std::ceil((a - from) / step - 0.5f)), 0),
                                 std::min(int(std::floor((b - from) / step - 0.5f)), count - 1)};
            };
            const auto [x0, x1] = span(0, shore.x, shore.width);
            const auto [z0, z1] = span(2, shore.z, shore.height);
            for (int z = z0; z <= z1; ++z)
                for (int x = x0; x <= x1; ++x) {
                    const float px = shore.x + (float(x) + 0.5f) * step, pz = shore.z + (float(z) + 0.5f) * step;
                    const float s = ((p[1][2] - p[2][2]) * (px - p[2][0]) + (p[2][0] - p[1][0]) * (pz - p[2][2])) / d;
                    const float t = ((p[2][2] - p[0][2]) * (px - p[2][0]) + (p[0][0] - p[2][0]) * (pz - p[2][2])) / d;
                    if (s < -1e-3f || t < -1e-3f || s + t > 1.001f) continue;
                    seen(p, at(x, z), s * p[0][1] + t * p[1][1] + (1 - s - t) * p[2][1]);
                }
        }
    };
    for (const auto& instance : city.instances) {
        if (instance.layer != Layer::terrain) continue;
        lay(instance, [&](const Vec3* p, std::size_t cell, float y) {
            if (cell == std::size_t(-1)) {
                for (std::size_t c = 0; c < 3; ++c)
                    bed.map = {std::min(bed.map[0], p[c][0]), std::min(bed.map[1], p[c][2]), std::max(bed.map[2], p[c][0]), std::max(bed.map[3], p[c][2])};
                return true;
            }
            ground[cell] = std::max(ground[cell], y);
            return true;
        });
    }
    // Piers and rocks: what stands in the water at its surface. Walls stand on edge, so
    // points are spread over each triangle rather than the triangle laid flat.
    for (const auto& instance : city.instances) {
        if (instance.layer != Layer::building) continue;
        const auto& mesh = city.meshes[std::size_t(instance.mesh)];
        const auto top = placed(instance.matrix, mesh.high), bottom = placed(instance.matrix, mesh.low);
        if (std::min(top[1], bottom[1]) > level + 1.5f) continue;
        for (std::size_t i = 0; i + 2 < mesh.indices.size(); i += 3) {
            Vec3 p[3];
            for (std::size_t c = 0; c < 3; ++c) {
                const auto& v = mesh.vertices[mesh.indices[i + c]].position;
                p[c] = placed(instance.matrix, {v[0], v[1], v[2]});
            }
            const auto [a, b] = std::minmax({p[0][1], p[1][1], p[2][1]});
            if (a > level + 1.5f || b < level - 1.f) continue;
            float longest = 0;
            for (std::size_t c = 0; c < 3; ++c)
                longest = std::max(longest, std::hypot(p[c][0] - p[(c + 1) % 3][0], p[c][2] - p[(c + 1) % 3][2]));
            const int count = std::clamp(int(longest / (step * 0.5f)) + 1, 1, 400);
            for (int u = 0; u <= count; ++u)
                for (int v = 0; u + v <= count; ++v) {
                    const float s = float(u) / float(count), t = float(v) / float(count);
                    const float px = p[0][0] * (1 - s - t) + p[1][0] * s + p[2][0] * t, pz = p[0][2] * (1 - s - t) + p[1][2] * s + p[2][2] * t;
                    const float py = p[0][1] * (1 - s - t) + p[1][1] * s + p[2][1] * t;
                    const int x = int(std::floor((px - shore.x) / step)), z = int(std::floor((pz - shore.z) / step));
                    if (x < 0 || z < 0 || x >= shore.width || z >= shore.height || py < level - 3.f || py > level + 3.f) continue;
                    if (ground[at(x, z)] < level) bed.solid[at(x, z)] = 1;
                }
        }
    }
    // Distance to the bank, good to a few percent: two sweeps with a small mask.
    std::vector<float> far(ground.size());
    for (std::size_t i = 0; i < ground.size(); ++i) far[i] = ground[i] > level || bed.solid[i] ? 0.f : 1e6f;
    const auto sweep = [&](int x, int z, int way) {
        auto& here = far[at(x, z)];
        for (const auto& [dx, dz, cost] : {std::tuple{-way, 0, 1.f}, std::tuple{0, -way, 1.f}, std::tuple{-way, -way, 1.414f}, std::tuple{way, -way, 1.414f}}) {
            const int nx = x + dx, nz = z + dz;
            if (nx >= 0 && nz >= 0 && nx < shore.width && nz < shore.height) here = std::min(here, far[at(nx, nz)] + cost * step);
        }
    };
    for (int z = 0; z < shore.height; ++z)
        for (int x = 0; x < shore.width; ++x) sweep(x, z, 1);
    for (int z = shore.height - 1; z >= 0; --z)
        for (int x = shore.width - 1; x >= 0; --x) sweep(x, z, -1);
    shore.values.resize(ground.size() * 2);
    for (std::size_t i = 0; i < ground.size(); ++i) {
        shore.values[i * 2] = std::clamp(level - ground[i], -20.f, 60.f);
        shore.values[i * 2 + 1] = std::min(far[i], 200.f);
    }
    bed.bank = std::move(far);

    std::vector<Vec3> landings;
    for (const auto& s : city.springs) {
        auto fall = fall_from(bed, s[0], s[1], s[2]);
        if (fall.path.empty()) continue;
        landings.push_back({fall.path.back()[0], fall.path.back()[2], fall.width});
        city.falls.push_back(std::move(fall));
    }
    const auto flow = current(bed, landings);
    if (flow.empty()) return;
    shore.flow_width = shore.width / 2, shore.flow_height = shore.height / 2;
    shore.flow.reserve(flow.size() * 4);
    for (const auto& f : flow) shore.flow.insert(shore.flow.end(), f.begin(), f.end());
}

} // namespace

LampGrid spread(const std::vector<Lamp>& lamps) {
    LampGrid grid;
    if (lamps.empty()) return grid;
    float x0 = 1e30f, z0 = 1e30f, x1 = -1e30f, z1 = -1e30f;
    for (const auto& lamp : lamps) {
        x0 = std::min(x0, lamp.position[0] - lamp.radius), x1 = std::max(x1, lamp.position[0] + lamp.radius);
        z0 = std::min(z0, lamp.position[2] - lamp.radius), z1 = std::max(z1, lamp.position[2] + lamp.radius);
    }
    grid.x = x0, grid.z = z0;
    grid.width = int((x1 - x0) / LampGrid::step) + 1, grid.height = int((z1 - z0) / LampGrid::step) + 1;
    grid.lamps.assign(std::size_t(grid.width) * std::size_t(grid.height) * LampGrid::slots, -1);
    std::vector<std::pair<float, int>> near;
    for (int z = 0; z < grid.height; ++z)
        for (int x = 0; x < grid.width; ++x) {
            near.clear();
            const float left = x0 + float(x) * LampGrid::step, south = z0 + float(z) * LampGrid::step;
            for (std::size_t i = 0; i < lamps.size(); ++i) {
                const auto& p = lamps[i].position;
                const float away = std::hypot(p[0] - std::clamp(p[0], left, left + LampGrid::step), p[2] - std::clamp(p[2], south, south + LampGrid::step));
                if (away < lamps[i].radius) near.emplace_back(away / lamps[i].radius - (lamps[i].fire ? 1 : 0), int(i)); // fires first
            }
            std::ranges::sort(near);
            for (std::size_t s = 0; s < std::min(near.size(), std::size_t(LampGrid::slots)); ++s)
                grid.lamps[(s * std::size_t(grid.height) + std::size_t(z)) * std::size_t(grid.width) + std::size_t(x)] = near[s].second;
        }
    return grid;
}

void survey(City& city) {
    find_lamps(city);
    gather_candles(city);
    sound_water(city);
}

} // namespace ro_city

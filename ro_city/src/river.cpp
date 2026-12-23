#include "ro_city/river.hpp"
#include "ro_city/water.hpp"

#include <algorithm>
#include <cmath>
#include <queue>
#include <tuple>

namespace ro_city {
namespace {

// A field of a grid at a point given in cells (centres at whole numbers), clamped at the edges.
float sample(const std::vector<float>& field, int width, int height, float fx, float fz) {
    fx = std::clamp(fx, 0.f, float(width - 1)), fz = std::clamp(fz, 0.f, float(height - 1));
    const int x0 = std::min(int(fx), width - 2 < 0 ? 0 : width - 2), z0 = std::min(int(fz), height - 2 < 0 ? 0 : height - 2);
    const int x1 = std::min(x0 + 1, width - 1), z1 = std::min(z0 + 1, height - 1);
    const float tx = fx - float(x0), tz = fz - float(z0);
    const auto at = [&](int x, int z) { return field[std::size_t(z) * std::size_t(width) + std::size_t(x)]; };
    return (at(x0, z0) * (1 - tx) + at(x1, z0) * tx) * (1 - tz) + (at(x0, z1) * (1 - tx) + at(x1, z1) * tx) * tz;
}

} // namespace

bool Bed::wet(int cx, int cz) const {
    if (cx < 0 || cz < 0 || cx >= width || cz >= height) return false;
    const auto i = at(cx, cz);
    return ground[i] > no_ground && ground[i] < level && !solid[i];
}

std::vector<std::array<float, 4>> current(const Bed& bed, const std::vector<Vec3>& inflows) {
    const int cw = bed.width / 2, ch = bed.height / 2;
    const float cs = bed.step * 2;
    const std::size_t n = std::size_t(cw) * std::size_t(ch);
    if (cw < 2 || ch < 2) return {};
    const auto at = [&](int x, int z) { return std::size_t(z) * std::size_t(cw) + std::size_t(x); };
    const auto middle = [&](int x, int z) { return std::array{bed.x + (float(x) + 0.5f) * cs, bed.z + (float(z) + 0.5f) * cs}; };

    // Half the cells: water where two of the four fine ones are.
    std::vector<float> depth(n, 0), bank(n, 0);
    std::vector<std::uint8_t> water(n, 0), open(n, 0);
    for (int z = 0; z < ch; ++z)
        for (int x = 0; x < cw; ++x) {
            int count = 0, off = 0;
            float sum = 0, near = 1e30f;
            for (int k = 0; k < 4; ++k) {
                const int fx = x * 2 + (k & 1), fz = z * 2 + (k >> 1);
                const auto i = bed.at(fx, fz);
                if (bed.ground[i] <= Bed::no_ground) ++off;
                if (!bed.wet(fx, fz)) continue;
                ++count, sum += bed.level - bed.ground[i], near = std::min(near, bed.bank[i]);
            }
            if (count < 2) continue;
            const auto i = at(x, z);
            water[i] = 1, depth[i] = std::max(sum / float(count), 0.3f), bank[i] = near;
            const auto [px, pz] = middle(x, z);
            const bool edge = px - bed.map[0] < cs || pz - bed.map[1] < cs || bed.map[2] - px < cs || bed.map[3] - pz < cs;
            open[i] = edge || off > 0;
        }

    // Where the water runs off the map, in runs; the ground round each tells which way it goes.
    std::vector<int> run(n, -1);
    std::vector<float> run_height;
    for (int z = 0; z < ch; ++z)
        for (int x = 0; x < cw; ++x) {
            if (!open[at(x, z)] || run[at(x, z)] >= 0) continue;
            const int id = int(run_height.size());
            std::vector<std::pair<int, int>> todo{{x, z}}, cells;
            run[at(x, z)] = id;
            while (!todo.empty()) {
                const auto [cx, cz] = todo.back();
                todo.pop_back();
                cells.emplace_back(cx, cz);
                for (int dz = -1; dz <= 1; ++dz)
                    for (int dx = -1; dx <= 1; ++dx) {
                        const int nx = cx + dx, nz = cz + dz;
                        if (nx < 0 || nz < 0 || nx >= cw || nz >= ch || !open[at(nx, nz)] || run[at(nx, nz)] >= 0) continue;
                        run[at(nx, nz)] = id;
                        todo.emplace_back(nx, nz);
                    }
            }
            // The mean height of the land within 200 units.
            double total = 0;
            std::size_t count = 0;
            const int reach = int(200 / bed.step), stride = 4;
            for (std::size_t c = 0; c < cells.size(); c += 3) {
                const auto [cx, cz] = cells[c];
                for (int dz = -reach; dz <= reach; dz += stride)
                    for (int dx = -reach; dx <= reach; dx += stride) {
                        const int fx = cx * 2 + dx, fz = cz * 2 + dz;
                        if (dx * dx + dz * dz > reach * reach || fx < 0 || fz < 0 || fx >= bed.width || fz >= bed.height) continue;
                        const float g = bed.ground[bed.at(fx, fz)];
                        if (g >= bed.level) total += g, ++count;
                    }
            }
            run_height.push_back(count ? float(total / double(count)) : bed.level);
        }
    if (run_height.empty()) return {};
    const float lowest = *std::ranges::min_element(run_height), highest = *std::ranges::max_element(run_height);
    const float sink_below = lowest + std::max(3.f, 0.2f * (highest - lowest));

    // Sinks hold the potential at 0; every other cell takes in what comes to it: the river
    // where it comes onto the map, falls where they land, each worked out apart.
    std::vector<std::uint8_t> sink(n, 0);
    std::vector<double> river(n, 0), fed(n, 0);
    for (std::size_t i = 0; i < n; ++i) {
        if (run[i] < 0) continue;
        if (run_height[std::size_t(run[i])] <= sink_below) sink[i] = 1;
        else river[i] = double(depth[i] * cs);
    }
    for (const auto& f : inflows) {
        std::vector<std::size_t> under;
        for (float reach = std::max(f[2] / 2, cs); under.empty() && reach < cs * 4; reach += cs)
            for (std::size_t i = 0; i < n; ++i) {
                const auto [px, pz] = middle(int(i % std::size_t(cw)), int(i / std::size_t(cw)));
                if (water[i] && !sink[i] && std::hypot(px - f[0], pz - f[1]) < reach) under.push_back(i);
            }
        // A fall brings a stream of its width a little over a unit deep, running fast.
        for (const auto i : under) fed[i] += double(f[2] * 1.2f * fall_inflow_speed) / double(under.size());
    }
    const auto any = [](const auto& v) { return std::ranges::any_of(v, [](auto q) { return q > 0; }); };
    if (!any(sink) || (!any(river) && !any(fed))) return {};

    // Only water that reaches a sink moves.
    std::vector<std::uint8_t> live(n, 0);
    std::vector<std::size_t> todo;
    for (std::size_t i = 0; i < n; ++i)
        if (sink[i]) live[i] = 1, todo.push_back(i);
    constexpr int dxs[4]{1, -1, 0, 0}, dzs[4]{0, 0, 1, -1};
    while (!todo.empty()) {
        const auto i = todo.back();
        todo.pop_back();
        const int x = int(i % std::size_t(cw)), z = int(i / std::size_t(cw));
        for (int k = 0; k < 4; ++k) {
            const int nx = x + dxs[k], nz = z + dzs[k];
            if (nx < 0 || nz < 0 || nx >= cw || nz >= ch || !water[at(nx, nz)] || live[at(nx, nz)]) continue;
            live[at(nx, nz)] = 1;
            todo.push_back(at(nx, nz));
        }
    }
    // How easily water passes between two cells: as the depth to the 5/3.
    const auto conduct = [&](std::size_t a, std::size_t b) {
        return double(std::pow(std::clamp(0.5f * (depth[a] + depth[b]), 0.3f, 40.f), 5.f / 3.f));
    };
    const auto neighbour = [&](std::size_t i, int k) -> std::ptrdiff_t {
        const int x = int(i % std::size_t(cw)) + dxs[k], z = int(i / std::size_t(cw)) + dzs[k];
        if (x < 0 || z < 0 || x >= cw || z >= ch || !live[at(x, z)]) return -1;
        return std::ptrdiff_t(at(x, z));
    };
    const auto dot = [&](const std::vector<double>& a, const std::vector<double>& b) {
        double s = 0;
        for (std::size_t i = 0; i < n; ++i) s += a[i] * b[i];
        return s;
    };
    // Conjugate gradients on sum_j k_ij (phi_i - phi_j) = inflow_i, phi = 0 in sinks; then the
    // velocity: what passes the cell's faces over the water's cross-section.
    const auto velocity = [&](const std::vector<double>& inflow) {
        std::vector<double> phi(n, 0), r(n, 0), p(n, 0), ap(n, 0), diag(n, 1), zr(n, 0);
        const auto apply = [&](const std::vector<double>& v, std::vector<double>& out) {
            for (std::size_t i = 0; i < n; ++i) {
                out[i] = 0;
                if (!live[i] || sink[i]) continue;
                for (int k = 0; k < 4; ++k)
                    if (const auto j = neighbour(i, k); j >= 0)
                        out[i] += conduct(i, std::size_t(j)) * (v[i] - (sink[std::size_t(j)] ? 0.0 : v[std::size_t(j)]));
            }
        };
        double norm_b = 0;
        for (std::size_t i = 0; i < n; ++i) {
            if (!live[i] || sink[i]) continue;
            double d = 0;
            for (int k = 0; k < 4; ++k)
                if (const auto j = neighbour(i, k); j >= 0) d += conduct(i, std::size_t(j));
            diag[i] = d > 0 ? d : 1;
            r[i] = inflow[i];
            norm_b += inflow[i] * inflow[i];
        }
        for (std::size_t i = 0; i < n; ++i) zr[i] = r[i] / diag[i];
        p = zr;
        double rz = dot(r, zr);
        for (int iteration = 0; iteration < 4000 && norm_b > 0 && dot(r, r) > norm_b * 1e-12; ++iteration) {
            apply(p, ap);
            const double alpha = rz / std::max(dot(p, ap), 1e-300);
            for (std::size_t i = 0; i < n; ++i) phi[i] += alpha * p[i], r[i] -= alpha * ap[i];
            for (std::size_t i = 0; i < n; ++i) zr[i] = r[i] / diag[i];
            const double next = dot(r, zr);
            for (std::size_t i = 0; i < n; ++i) p[i] = zr[i] + next / rz * p[i];
            rz = next;
        }
        std::vector<std::array<float, 2>> v(n, {0, 0});
        for (std::size_t i = 0; i < n; ++i) {
            if (!live[i]) continue;
            for (int k = 0; k < 4; ++k) {
                const auto j = neighbour(i, k);
                if (j < 0) continue;
                const float passes = float(conduct(i, std::size_t(j)) * (phi[i] - phi[std::size_t(j)])); // out of i
                v[i][std::size_t(k / 2)] += (k % 2 == 0 ? passes : -passes) * 0.5f / (std::max(depth[i], 0.5f) * cs);
            }
        }
        return v;
    };
    // The river at its usual pace: the middle of its speeds is inflow_speed.
    auto flowing = velocity(river);
    std::vector<float> speeds;
    for (std::size_t i = 0; i < n; ++i)
        if (live[i]) speeds.push_back(std::hypot(flowing[i][0], flowing[i][1]));
    if (const float top = speeds.empty() ? 0 : *std::ranges::max_element(speeds); top > 0) {
        std::erase_if(speeds, [&](float s) { return s < top * 0.02f; });
        std::ranges::nth_element(speeds, speeds.begin() + std::ptrdiff_t(speeds.size() / 2));
        const float scale = inflow_speed / std::max(speeds[speeds.size() / 2], 1e-6f);
        for (auto& v : flowing) v[0] *= scale, v[1] *= scale;
    }
    if (any(fed)) {
        const auto falling = velocity(fed);
        for (std::size_t i = 0; i < n; ++i) flowing[i][0] += falling[i][0], flowing[i][1] += falling[i][1];
    }
    std::vector<float> vx(n, 0), vz(n, 0), speed(n, 0);
    for (std::size_t i = 0; i < n; ++i) {
        const float s = std::hypot(flowing[i][0], flowing[i][1]), keep = s > max_speed ? max_speed / s : 1;
        vx[i] = flowing[i][0] * keep, vz[i] = flowing[i][1] * keep, speed[i] = std::min(s, max_speed);
    }

    // White water where fast water meets a bank, a pier or the shallows, or a fall lands; carried down the current.
    std::vector<float> source(n, 0), white(n, 0), next(n, 0);
    for (std::size_t i = 0; i < n; ++i) {
        if (!live[i]) continue;
        const float fast = std::clamp((speed[i] - 1.5f) / 8, 0.f, 1.f);
        const float edge = std::exp(-bank[i] / 8), shallow = 1 - std::clamp((depth[i] - 0.8f) / 3.2f, 0.f, 1.f);
        source[i] = std::min(fast * (0.9f * edge + 0.6f * shallow), 1.f);
        const auto [px, pz] = middle(int(i % std::size_t(cw)), int(i / std::size_t(cw)));
        for (const auto& f : inflows) {
            const float d = std::hypot(px - f[0], pz - f[1]) / std::max(f[2], 4.f);
            source[i] = std::max(source[i], std::exp(-d * d * 0.8f));
        }
    }
    white = source;
    for (int pass = 0; pass < 32; ++pass) {
        for (std::size_t i = 0; i < n; ++i) {
            next[i] = source[i];
            if (!live[i] || speed[i] < 0.3f) continue;
            const float x = float(i % std::size_t(cw)) - vx[i] / speed[i], z = float(i / std::size_t(cw)) - vz[i] / speed[i];
            next[i] = std::max(source[i], 0.9f * sample(white, cw, ch, x, z));
        }
        std::swap(white, next);
    }
    std::vector<std::array<float, 4>> out(n);
    for (std::size_t i = 0; i < n; ++i) out[i] = {vx[i], vz[i], live[i] ? std::clamp(white[i], 0.f, 1.f) : 0.f, 0};
    return out;
}

Fall fall_from(const Bed& bed, float x, float z, float width) {
    const int sx = int(std::floor((x - bed.x) / bed.step)), sz = int(std::floor((z - bed.z) / bed.step));
    if (sx < 0 || sz < 0 || sx >= bed.width || sz >= bed.height || bed.ground[bed.at(sx, sz)] <= Bed::no_ground) return {};
    // Out from the water over the land, lowest first (a priority flood): each cell keeps the way back down.
    const std::size_t n = bed.ground.size();
    std::vector<float> filled(n, 1e30f);
    std::vector<std::int32_t> down(n, -1);
    using Item = std::tuple<float, std::int32_t>;
    std::priority_queue<Item, std::vector<Item>, std::greater<>> queue;
    for (std::size_t i = 0; i < n; ++i)
        if (bed.ground[i] > Bed::no_ground && bed.ground[i] < bed.level) filled[i] = bed.ground[i], queue.emplace(bed.ground[i], std::int32_t(i));
    const auto spring = bed.at(sx, sz);
    while (!queue.empty()) {
        const auto [h, i] = queue.top();
        queue.pop();
        if (h > filled[std::size_t(i)]) continue;
        if (std::size_t(i) == spring) break;
        const int cx = i % bed.width, cz = i / bed.width;
        for (int dz = -1; dz <= 1; ++dz)
            for (int dx = -1; dx <= 1; ++dx) {
                const int nx = cx + dx, nz = cz + dz;
                if ((dx == 0 && dz == 0) || nx < 0 || nz < 0 || nx >= bed.width || nz >= bed.height) continue;
                const auto j = bed.at(nx, nz);
                if (bed.ground[j] <= Bed::no_ground) continue;
                const float hj = std::max(bed.ground[j], h + 1e-3f * (dx && dz ? 1.414f : 1.f));
                if (hj >= filled[j]) continue;
                filled[j] = hj, down[j] = i;
                queue.emplace(hj, std::int32_t(j));
            }
    }
    if (down[spring] < 0) return {};
    // The way down, cell by cell; the water never runs uphill.
    std::vector<Vec3> cells;
    float high = 1e30f;
    for (std::int32_t i = std::int32_t(spring); i >= 0; i = down[std::size_t(i)]) {
        const int cx = i % bed.width, cz = i / bed.width;
        high = std::min(high, std::max(bed.ground[std::size_t(i)], bed.level));
        cells.push_back({bed.x + (float(cx) + 0.5f) * bed.step, high, bed.z + (float(cz) + 0.5f) * bed.step});
        if (bed.ground[std::size_t(i)] < bed.level) break;
    }
    if (cells.size() < 3) return {};
    // Smoothed sideways, the ends where they are.
    for (int pass = 0; pass < 3; ++pass) {
        auto smooth = cells;
        for (std::size_t i = 1; i + 1 < cells.size(); ++i)
            for (const std::size_t k : {0u, 2u}) smooth[i][k] = (cells[i - 1][k] + 2 * cells[i][k] + cells[i + 1][k]) / 4;
        cells = smooth;
    }
    // On into the water a little, so it meets it.
    const auto& a = cells[cells.size() - 2];
    const auto& b = cells.back();
    const float ax = b[0] - a[0], az = b[2] - a[2], length = std::max(std::hypot(ax, az), 1e-3f);
    cells.push_back({b[0] + ax / length * 3, bed.level, b[2] + az / length * 3});
    // Every 1.5 units along the ground.
    Fall fall;
    fall.width = width;
    fall.path.push_back(cells.front());
    float carried = 0;
    for (std::size_t i = 1; i < cells.size(); ++i) {
        const auto& p = cells[i - 1];
        const auto& q = cells[i];
        const float d = std::hypot(q[0] - p[0], q[1] - p[1], q[2] - p[2]);
        for (carried += d; carried >= 1.5f; carried -= 1.5f) {
            const float t = std::clamp(1 - (carried - 1.5f) / std::max(d, 1e-4f), 0.f, 1.f);
            fall.path.push_back({p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t, p[2] + (q[2] - p[2]) * t});
        }
    }
    if (carried > 0.3f) fall.path.push_back(cells.back());
    return fall;
}

FallRun run_down(const Fall& fall) {
    FallRun run;
    const auto count = fall.path.size();
    run.speed.assign(count, 0), run.seconds.assign(count, 0), run.steep.assign(count, 0);
    float v = 1.5f;
    for (std::size_t i = 0; i < count; ++i) {
        if (i > 0) {
            const auto& p = fall.path[i - 1];
            const auto& q = fall.path[i];
            const float drop = std::max(p[1] - q[1], 0.f), flat = std::hypot(q[0] - p[0], q[2] - p[2]);
            const float along = std::hypot(drop, flat);
            run.steep[i] = drop / std::max(flat, 0.05f);
            // Half of what it gains falling stays with it against the rock; the bed slows it where it is level.
            const float before = v;
            v = std::sqrt(v * v + 2 * water_gravity * drop * 0.5f) * std::exp(-along * 0.02f);
            v = std::clamp(v, 1.5f + 2.5f * std::min(run.steep[i], 1.f), 40.f);
            run.seconds[i] = run.seconds[i - 1] + along / ((v + before) / 2);
        }
        run.speed[i] = v;
    }
    if (count > 1) run.steep[0] = run.steep[1];
    return run;
}

} // namespace ro_city

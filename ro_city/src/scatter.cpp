#include "scatter.hpp"

#include <algorithm>
#include <cmath>
#include <map>
#include <random>

namespace ro_city {
namespace {

// Linear light from an 8-bit sRGB value.
float linear(float v) { return std::pow(v / 255, 2.2f); }

std::array<float, 3> sample(const Image& image, float u, float v) {
    const auto wrap = [](float t, int size) { return std::clamp(int((t - std::floor(t)) * float(size)), 0, size - 1); };
    const auto at = (std::size_t(wrap(v, image.height)) * std::size_t(image.width) + std::size_t(wrap(u, image.width))) * 4;
    return {float(image.rgba[at]), float(image.rgba[at + 1]), float(image.rgba[at + 2])};
}

std::uint8_t byte(float v) { return std::uint8_t(std::clamp(v, 0.f, 1.f) * 255 + 0.5f); }

} // namespace

// Grass where the ground's weights say grass, thinner towards its edges, and
// stones on bare earth. The same city always gets the same ones.
void scatter(City& city) {
    constexpr float cell = units_per_cell * units_per_cell;
    constexpr float grass_per_cell = 7.5f, stones_per_cell = 0.5f;
    constexpr float chunk_size = 12 * units_per_cell;
    float water = -1e30f;
    for (const auto& instance : city.instances)
        if (instance.layer == Layer::water)
            water = std::max(water, instance.matrix[13] + city.meshes[std::size_t(instance.mesh)].high[1]);
    std::mt19937 random(7);
    const auto next = [&] { return float(random() >> 8) / 16777216.f; };
    std::map<std::array<int, 3>, std::vector<Tuft>> chunks; // kind, east, north
    for (const auto& instance : city.instances) {
        if (instance.layer != Layer::terrain) continue;
        const auto& m = instance.matrix;
        const auto& mesh = city.meshes[std::size_t(instance.mesh)];
        for (const auto& primitive : mesh.primitives) {
            if (primitive.material < 0) continue;
            const auto& material = city.materials[std::size_t(primitive.material)];
            if (!material.splat || material.roughness_image < 0) continue;
            const auto& weights = city.images[std::size_t(material.roughness_image)];
            for (std::uint32_t i = primitive.first; i + 2 < primitive.first + primitive.count; i += 3) {
                const Vertex* v[3];
                Vec3 p[3];
                for (std::size_t c = 0; c < 3; ++c) {
                    v[c] = &mesh.vertices[mesh.indices[i + c]];
                    for (std::size_t row = 0; row < 3; ++row)
                        p[c][row] = m[row] * v[c]->position[0] + m[4 + row] * v[c]->position[1] +
                                    m[8 + row] * v[c]->position[2] + m[12 + row];
                }
                const Vec3 a{p[1][0] - p[0][0], p[1][1] - p[0][1], p[1][2] - p[0][2]};
                const Vec3 b{p[2][0] - p[0][0], p[2][1] - p[0][1], p[2][2] - p[0][2]};
                const Vec3 n{a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]};
                const float twice = std::sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
                if (twice <= 0 || std::abs(n[1]) / twice < 0.72f) continue; // too steep to grow
                const float wanted = twice / 2 / cell * (grass_per_cell + stones_per_cell);
                for (int k = int(wanted + next()); k > 0; --k) {
                    float s = next(), t = next();
                    if (s + t > 1) s = 1 - s, t = 1 - t;
                    const float r = 1 - s - t;
                    const auto mix = [&](auto get) {
                        return r * get(std::size_t(0)) + s * get(std::size_t(1)) + t * get(std::size_t(2));
                    };
                    const float open = mix([&](std::size_t c) { return float(v[c]->color[3]); }) / 255;
                    if (open < 0.55f) continue; // under a floor or close to a wall
                    const auto w = sample(weights, mix([&](std::size_t c) { return v[c]->uv[0]; }),
                                          mix([&](std::size_t c) { return v[c]->uv[1]; }));
                    const bool stone = next() * (grass_per_cell + stones_per_cell) < stones_per_cell;
                    const float grass = w[0] / 255;
                    if (next() > (stone ? (w[1] * 0.8f + w[2] * 0.4f) / 255 : grass * grass * 1.15f)) continue;
                    Tuft tuft;
                    for (std::size_t row = 0; row < 3; ++row)
                        tuft.position[row] = mix([&](std::size_t c) { return p[c][row]; });
                    if (tuft.position[1] < water + 0.5f) continue;
                    tuft.angle = next() * 6.2831853f;
                    // Broad waves in how high it stands, so that it grows in patches.
                    const float x = tuft.position[0], z = tuft.position[2];
                    const float patch = 0.5f + 0.25f * (std::sin(x * 0.051f + 1.7f * std::sin(z * 0.023f)) +
                                                        std::sin(z * 0.067f + 1.3f * std::sin(x * 0.031f)));
                    const float small = next();
                    tuft.size = stone ? 0.22f + 0.65f * small * small * small
                                      : (0.50f + 0.65f * patch) * (0.6f + 0.6f * small);
                    const float tone = (0.75f + 0.5f * next()) * (0.4f + 0.6f * open);
                    const float dry = stone ? 0.f : next() * next() * 0.8f + (1 - patch) * 0.30f;
                    const std::array<float, 3> green{linear(70), linear(100), linear(40)},
                        hay{linear(136), linear(124), linear(66)}, grey{linear(128), linear(122), linear(100)};
                    for (std::size_t c = 0; c < 3; ++c) {
                        const float own = stone ? grey[c] : green[c] + (hay[c] - green[c]) * std::min(dry, 0.8f);
                        tuft.color[c] = byte(std::sqrt(own * tone)); // squared again in the shader: finer steps in the dark
                    }
                    tuft.color[3] = 255;
                    chunks[{stone, int(std::floor(x / chunk_size)), int(std::floor(z / chunk_size))}].push_back(tuft);
                }
            }
        }
    }
    for (const auto& [key, tufts] : chunks) {
        TuftChunk chunk{key[0] == 1, std::uint32_t(city.tufts.size()), std::uint32_t(tufts.size()), {}, 0};
        Vec3 low = tufts.front().position, high = low;
        for (const auto& tuft : tufts)
            for (std::size_t k = 0; k < 3; ++k) {
                low[k] = std::min(low[k], tuft.position[k]);
                high[k] = std::max(high[k], tuft.position[k]);
            }
        float square = 0;
        for (std::size_t k = 0; k < 3; ++k) {
            chunk.middle[k] = (low[k] + high[k]) / 2;
            square += (high[k] - low[k]) * (high[k] - low[k]) / 4;
        }
        chunk.radius = std::sqrt(square) + 4;
        city.tufts.insert(city.tufts.end(), tufts.begin(), tufts.end());
        city.tuft_chunks.push_back(chunk);
    }
}

} // namespace ro_city

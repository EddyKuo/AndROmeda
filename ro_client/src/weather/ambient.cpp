#include "weather/ambient.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>
#include <string>

namespace ambient {

namespace {
float uniform(std::mt19937& r, float lo, float hi) { return std::uniform_real_distribution<float>(lo, hi)(r); }
float smoothstep(float a, float b, float x) {
    const float t = std::clamp((x - a) / (b - a), 0.0f, 1.0f);
    return t * t * (3 - 2 * t);
}
} // namespace

float wrap(float v, float centre, float half) {
    const float size = 2 * half, low = centre - half;
    float t = std::fmod(v - low, size);
    if (t < 0) t += size;
    return low + t;
}

void Dust::start(std::uint32_t seed, Vec3 hero) {
    random_.seed(seed);
    motes_.clear();
    for (int i = 0; i < dust_count; ++i) {
        Mote m;
        m.pos = {hero[0] + uniform(random_, -dust_half, dust_half), uniform(random_, dust_low, dust_high),
                 hero[2] + uniform(random_, -dust_half, dust_half)};
        // A slow drift (0.5..2 units a second sideways, a little up or
        // down), different for each mote.
        const float a = uniform(random_, 0, 2 * std::numbers::pi_v<float>), s = uniform(random_, 0.5f, 2.0f);
        m.drift = {std::cos(a) * s, uniform(random_, -0.4f, 0.6f), std::sin(a) * s};
        m.size = uniform(random_, 0.5f, 1.1f);
        m.phase = uniform(random_, 0, 1000);
        motes_.push_back(m);
    }
}

void Dust::update(double dt_ms, Vec3 hero, double now_ms) {
    const float dt = float(std::clamp(dt_ms, 0.0, 250.0) / 1000); // no jump after a stall
    for (auto& m : motes_) {
        // Sway: a slow circle of about 1.5 units on top of the drift.
        const float t = float(now_ms / 1000) + m.phase;
        m.pos[0] += (m.drift[0] + std::cos(t * 0.7f) * 1.0f) * dt;
        m.pos[1] += (m.drift[1] + std::sin(t * 0.9f) * 0.6f) * dt;
        m.pos[2] += (m.drift[2] + std::sin(t * 0.6f) * 1.0f) * dt;
        m.pos[0] = wrap(m.pos[0], hero[0], dust_half);
        m.pos[2] = wrap(m.pos[2], hero[2], dust_half);
        m.pos[1] = wrap(m.pos[1], (dust_low + dust_high) / 2, (dust_high - dust_low) / 2);
    }
}

float Dust::twinkle(const Mote& m, double now_ms) {
    return 0.35f + 0.65f * (0.5f + 0.5f * std::sin(float(now_ms / 1000) * 1.3f + m.phase * 7.0f));
}

void Sunbeams::start(std::uint32_t seed, Vec3 hero) {
    random_.seed(seed);
    beams_.clear();
    for (int i = 0; i < beam_count; ++i) {
        Beam b;
        // Spread over the box in strips, so they do not bunch up.
        const float strip = (float(i) + uniform(random_, 0.2f, 0.8f)) / float(beam_count);
        b.foot = {hero[0] - beam_half + strip * 2 * beam_half, 0, hero[2] + uniform(random_, -beam_half, beam_half)};
        b.width = uniform(random_, 12, 24);
        b.height = uniform(random_, 80, 130);
        b.phase = uniform(random_, 0, 1000);
        beams_.push_back(b);
    }
}

void Sunbeams::update(double dt_ms, Vec3 hero) {
    const float dt = float(std::clamp(dt_ms, 0.0, 250.0) / 1000);
    for (auto& b : beams_) {
        // 6 units (just over a cell) a second: 1.2 was too slow to see.
        b.foot[0] = wrap(b.foot[0] + 6.0f * dt, hero[0], beam_half);
        b.foot[2] = wrap(b.foot[2] + 2.0f * dt, hero[2], beam_half);
    }
}

float Sunbeams::shimmer(const Beam& b, double now_ms) {
    const float t = float(now_ms / 1000);
    // Two slow waves (about 5 s and 2.3 s) so the beams do not pulse in step.
    const float w = 0.6f * std::sin(t * 1.25f + b.phase) + 0.4f * std::sin(t * 2.7f + b.phase * 3.1f);
    return 0.725f + 0.275f * w;
}

float Sunbeams::sway(const Beam& b, double now_ms) {
    return 1.0f + 0.2f * std::sin(float(now_ms / 1000) * 0.9f + b.phase * 1.7f);
}

std::array<Vec3, 4> beam_corners(const Beam& b, Vec3 light, Vec3 toward) {
    const Vec3 axis = normalize(light);
    // The top: height units up, along the light (a slant from its angle).
    const float up = std::max(axis[1], 0.2f);
    const Vec3 top{b.foot[0] + axis[0] / up * b.height, b.foot[1] + b.height, b.foot[2] + axis[2] / up * b.height};
    Vec3 side = cross(normalize(sub(top, b.foot)), normalize(toward));
    if (dot(side, side) < 1e-6f) side = {1, 0, 0};
    side = normalize(side);
    const float h = b.width / 2;
    const auto at = [&](Vec3 p, float s) { return Vec3{p[0] + side[0] * h * s, p[1] + side[1] * h * s, p[2] + side[2] * h * s}; };
    return {at(b.foot, -1), at(b.foot, 1), at(top, -1), at(top, 1)};
}

float beam_fade(float eye_depth, float hero_distance) {
    return smoothstep(20, 80, eye_depth) * (0.25f + 0.75f * smoothstep(6, 18, hero_distance));
}

std::array<float, 4> dust_color(bool night) {
    return night ? std::array<float, 4>{0.75f, 1.0f, 0.45f, 0.85f} : std::array<float, 4>{1.0f, 0.95f, 0.82f, 0.85f};
}

std::array<float, 4> beam_color(bool night) {
    return night ? std::array<float, 4>{0.7f, 0.8f, 1.0f, 0.05f} : std::array<float, 4>{1.0f, 0.9f, 0.7f, 0.2f};
}

ro::TextureImage dot_texture() {
    ro::TextureImage image;
    image.width = image.height = 32;
    image.pixels.resize(32 * 32);
    for (unsigned y = 0; y < 32; ++y) {
        for (unsigned x = 0; x < 32; ++x) {
            const float dx = (float(x) + 0.5f - 16) / 16, dy = (float(y) + 0.5f - 16) / 16;
            const float r2 = dx * dx + dy * dy;
            const float a = r2 >= 1 ? 0 : std::exp(-r2 * 5.0f) * (1 - r2);
            image.pixels[y * 32 + x] = {255, 255, 255, std::uint8_t(std::lround(a * 255))};
        }
    }
    return image;
}

ro::TextureImage beam_texture() {
    ro::TextureImage image;
    image.width = 16;
    image.height = 64;
    image.pixels.resize(16 * 64);
    for (unsigned y = 0; y < 64; ++y) {
        // v 0 at the beam's top, 1 at its foot (ambient_draw.cpp); both ends fade.
        const float v = (float(y) + 0.5f) / 64;
        const float along = smoothstep(0, 0.35f, v) * smoothstep(1, 0.6f, v);
        for (unsigned x = 0; x < 16; ++x) {
            const float u = (float(x) + 0.5f) / 16 * 2 - 1;
            const float across = std::max(0.0f, 1 - u * u) * std::max(0.0f, 1 - u * u);
            image.pixels[y * 16 + x] = {255, 255, 255, std::uint8_t(std::lround(along * across * 255))};
        }
    }
    return image;
}

MapAmbient for_map(const std::string& map) {
    // 推論 (311-hd2d.md §4.11): payon's forest town and its fields get both;
    // indoor maps (twRO names with "_in", the churches) get dust.
    if (map == "payon" || map == "pay_arche" || map.starts_with("pay_fild")) return {true, true};
    if (map.find("_in") != std::string::npos || map.find("church") != std::string::npos) return {true, false};
    return {};
}

} // namespace ambient

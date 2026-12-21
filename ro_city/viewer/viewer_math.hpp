#pragma once

#include "ro_city/city.hpp"

#include <cmath>
#include <numbers>

// ro_client's camera (world.hpp Camera, render/math.hpp), so the picture
// matches the game's.
namespace viewer {

using ro_city::Mat4;
using ro_city::Vec3;

inline float radians(float degrees) { return degrees * std::numbers::pi_v<float> / 180; }

inline Mat4 multiply(const Mat4& a, const Mat4& b) {
    Mat4 r{};
    for (std::size_t c = 0; c < 4; ++c)
        for (std::size_t row = 0; row < 4; ++row)
            for (std::size_t k = 0; k < 4; ++k) r[c * 4 + row] += a[k * 4 + row] * b[c * 4 + k];
    return r;
}

// Where a camera looks: yaw 0 is north, pitch is down.
inline Vec3 direction(float yaw, float pitch) {
    const float y = radians(yaw), p = radians(pitch);
    return {std::sin(y) * std::cos(p), -std::sin(p), std::cos(y) * std::cos(p)};
}

// World (Z north) to eye space; its determinant is -1, as in ro_client.
inline Mat4 look(Vec3 eye, Vec3 forward) {
    // Straight up or down has no side of its own: north is up then.
    const float flat = std::sqrt(forward[0] * forward[0] + forward[2] * forward[2]);
    const Vec3 right = flat > 1e-5f ? Vec3{forward[2] / flat, 0, -forward[0] / flat} : Vec3{1, 0, 0};
    const Vec3 u{forward[1] * right[2] - forward[2] * right[1], forward[2] * right[0] - forward[0] * right[2],
                 forward[0] * right[1] - forward[1] * right[0]};
    const auto dot = [&](Vec3 a) { return a[0] * eye[0] + a[1] * eye[1] + a[2] * eye[2]; };
    return {right[0], u[0], -forward[0], 0, right[1], u[1], -forward[1], 0,
            right[2], u[2], -forward[2], 0, -dot(right), -dot(u), dot(forward), 1};
}

inline Mat4 perspective(float fov, float aspect, float near_plane, float far_plane) {
    const float f = 1 / std::tan(radians(fov) / 2);
    Mat4 m{};
    m[0] = f / aspect;
    m[5] = f;
    m[10] = (far_plane + near_plane) / (near_plane - far_plane);
    m[11] = -1;
    m[14] = 2 * far_plane * near_plane / (near_plane - far_plane);
    return m;
}

inline Mat4 orthographic(float half_width, float half_height, float near_plane, float far_plane) {
    Mat4 m{};
    m[0] = 1 / half_width;
    m[5] = 1 / half_height;
    m[10] = 2 / (near_plane - far_plane);
    m[14] = (far_plane + near_plane) / (near_plane - far_plane);
    m[15] = 1;
    return m;
}

} // namespace viewer

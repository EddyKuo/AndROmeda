// The camera's matrices for a pose (moved out of Camera::update).
#pragma once

#include "render/math.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>

struct CameraMatrices {
    Mat4 projection, view;
};

[[nodiscard]] inline CameraMatrices camera_matrices(Vec3 target, float yaw, float pitch, float distance, float fov,
                                                    int width, int height) {
    CameraMatrices out;
    const float y = yaw * std::numbers::pi_v<float> / 180, p = pitch * std::numbers::pi_v<float> / 180;
    const Vec3 forward{std::sin(y) * std::cos(p), -std::sin(p), std::cos(y) * std::cos(p)};
    const Vec3 eye{target[0] - forward[0] * distance, target[1] - forward[1] * distance,
                   target[2] - forward[2] * distance};
    // ro_core's terrain space has Z pointing north, which is left-handed for
    // a viewer looking north with Y up. Mirror Z so east is on the right.
    const Mat4 mirror{1, 0, 0, 0, 0, 1, 0, 0, 0, 0, -1, 0, 0, 0, 0, 1};
    out.view = look_at({eye[0], eye[1], -eye[2]}, {target[0], target[1], -target[2]}, {0, 1, 0}) * mirror;
    // review client#5: a 0-wide window would make aspect 0 (m[0] = inf).
    out.projection = perspective(fov * std::numbers::pi_v<float> / 180,
                                 float(std::max(width, 1)) / float(std::max(height, 1)), 10, 5000);
    return out;
}

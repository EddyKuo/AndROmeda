// Posing and skinning a Granny model (ro/gr2.hpp evaluate, pose, skin).
// The curves are B-splines evaluated with de Boor's algorithm (written here
// from the textbook algorithm, not ported). The knot array holds one knot per
// key; it is read as the B-spline knot vector shifted by one (u[j + 1] =
// knots[j], indices clamped to the array), so the value between knots[k - 1]
// and knots[k] blends keys k - degree .. k. This is the convention the MIT
// granny-ro-js reader uses (seen in open-midgard src/res/Gr2Pose.cpp
// Evaluate, behaviour only; GPL-3.0, no code taken). A bone's local
// transform is translation x rotation x scale/shear, its world the parent's
// world times that, and its skinning matrix the world times its
// InverseWorldTransform (Granny's documented composition; the bind pose then gives
// identity matrices, checked by ro_gr2_test on the twRO files).
#include "ro/gr2.hpp"

#include <algorithm>
#include <cmath>
#include <unordered_map>

namespace ro::gr2 {
namespace {

using Matrix = std::array<float, 16>; // column-major

Matrix multiply(const Matrix& a, const Matrix& b) {
    Matrix r{};
    for (int c = 0; c < 4; ++c)
        for (int row = 0; row < 4; ++row) {
            float sum = 0;
            for (int k = 0; k < 4; ++k) sum += a[std::size_t(k * 4 + row)] * b[std::size_t(c * 4 + k)];
            r[std::size_t(c * 4 + row)] = sum;
        }
    return r;
}

Matrix local_matrix(const Transform& t) {
    const float x = t.orientation[0], y = t.orientation[1], z = t.orientation[2], w = t.orientation[3];
    // The rotation of the unit quaternion (x, y, z, w), rows.
    const float r[9]{1 - 2 * (y * y + z * z), 2 * (x * y - w * z),     2 * (x * z + w * y),
                     2 * (x * y + w * z),     1 - 2 * (x * x + z * z), 2 * (y * z - w * x),
                     2 * (x * z - w * y),     2 * (y * z + w * x),     1 - 2 * (x * x + y * y)};
    Matrix m{};
    for (int row = 0; row < 3; ++row)
        for (int col = 0; col < 3; ++col) {
            float sum = 0;
            for (int k = 0; k < 3; ++k) sum += r[row * 3 + k] * t.scale_shear[std::size_t(k * 3 + col)];
            m[std::size_t(col * 4 + row)] = sum;
        }
    m[12] = t.position[0], m[13] = t.position[1], m[14] = t.position[2], m[15] = 1;
    return m;
}

} // namespace

std::vector<float> evaluate(const Curve& curve, float t, std::size_t dimension) {
    const auto n = curve.knots.size();
    if (n == 0 || dimension == 0 || curve.controls.size() < n * dimension) return {};
    const int p = std::clamp(curve.degree, 0, 3);
    // Past the last key the value holds instead of extrapolating (inference).
    t = std::clamp(t, curve.knots.front(), std::max(curve.knots.front(), curve.knots.back()));
    const auto last = std::ptrdiff_t(n) - 1;
    const auto knot = [&](std::ptrdiff_t m) { return curve.knots[std::size_t(std::clamp<std::ptrdiff_t>(m - 1, 0, last))]; };
    const auto k = std::min<std::ptrdiff_t>(std::upper_bound(curve.knots.begin(), curve.knots.end(), t) - curve.knots.begin(), last);
    std::vector<float> d(std::size_t(p + 1) * dimension);
    for (int j = 0; j <= p; ++j) {
        const auto control = std::size_t(std::clamp<std::ptrdiff_t>(j + k - p, 0, last));
        std::copy_n(curve.controls.begin() + std::ptrdiff_t(control * dimension), dimension, d.begin() + std::ptrdiff_t(j * dimension));
    }
    for (int r = 1; r <= p; ++r) {
        for (int j = p; j >= r; --j) {
            const float from = knot(j + k - p), to = knot(j + 1 + k - r);
            const float alpha = std::abs(to - from) < 1e-12f ? 0.0f : (t - from) / (to - from);
            for (std::size_t a = 0; a < dimension; ++a) {
                auto& value = d[std::size_t(j) * dimension + a];
                value = (1 - alpha) * d[std::size_t(j - 1) * dimension + a] + alpha * value;
            }
        }
    }
    std::vector<float> out(d.begin() + std::ptrdiff_t(std::size_t(p) * dimension), d.end());
    if (dimension == 4 && p > 0) { // a blended quaternion is not of unit length
        float length = 0;
        for (const auto v : out) length += v * v;
        if (length > 0) {
            length = std::sqrt(length);
            for (auto& v : out) v /= length;
        }
    }
    return out;
}

std::vector<std::array<float, 16>> pose(const std::vector<Bone>& bones, const Animation* animation, float t) {
    if (animation && animation->duration > 0) t = std::fmod(std::max(t, 0.0f), animation->duration);
    std::unordered_map<std::string_view, const Track*> tracks;
    if (animation) {
        for (const auto& track : animation->tracks) tracks.emplace(track.name, &track);
    }
    std::vector<Matrix> worlds(bones.size());
    std::vector<std::array<float, 16>> skins(bones.size());
    for (std::size_t i = 0; i < bones.size(); ++i) {
        auto transform = bones[i].local;
        if (const auto found = tracks.find(bones[i].name); found != tracks.end()) {
            // A tracked bone starts from the identity, so a curve without
            // keys means identity, not the rest value (what the SDK's poses
            // in open-midgard tools/tests/gr2_pose_reference.json show for
            // guildflag90_1's Spine, whose orientation curve is empty).
            transform = Transform{};
            const auto& track = *found->second;
            if (const auto v = evaluate(track.position, t, 3); v.size() == 3) std::copy_n(v.begin(), 3, transform.position.begin());
            if (const auto v = evaluate(track.orientation, t, 4); v.size() == 4) std::copy_n(v.begin(), 4, transform.orientation.begin());
            if (const auto v = evaluate(track.scale_shear, t, 9); v.size() == 9) std::copy_n(v.begin(), 9, transform.scale_shear.begin());
        }
        const auto local = local_matrix(transform);
        const auto parent = bones[i].parent;
        // A parent comes before its children; anything else is taken as a root.
        worlds[i] = parent >= 0 && std::size_t(parent) < i ? multiply(worlds[std::size_t(parent)], local) : local;
        skins[i] = multiply(worlds[i], bones[i].inverse_world);
    }
    return skins;
}

void skin(const Mesh& mesh, const std::vector<Bone>& bones, const std::vector<std::array<float, 16>>& matrices,
          std::vector<std::array<float, 3>>& positions, std::vector<std::array<float, 3>>& normals) {
    std::vector<std::ptrdiff_t> bone_of(mesh.bone_bindings.size(), -1);
    for (std::size_t b = 0; b < mesh.bone_bindings.size(); ++b) {
        for (std::size_t i = 0; i < bones.size() && i < matrices.size(); ++i) {
            if (bones[i].name == mesh.bone_bindings[b]) {
                bone_of[b] = std::ptrdiff_t(i);
                break;
            }
        }
    }
    positions.resize(mesh.vertices.size());
    normals.resize(mesh.vertices.size());
    for (std::size_t v = 0; v < mesh.vertices.size(); ++v) {
        const auto& vertex = mesh.vertices[v];
        std::array<float, 3> position{}, normal{};
        float total = 0;
        for (std::size_t w = 0; w < 4; ++w) {
            const float weight = vertex.weights[w];
            if (weight <= 0) continue;
            total += weight;
            const auto binding = vertex.bones[w];
            if (binding >= bone_of.size() || bone_of[binding] < 0) {
                for (std::size_t a = 0; a < 3; ++a) {
                    position[a] += weight * vertex.position[a];
                    normal[a] += weight * vertex.normal[a];
                }
                continue;
            }
            const auto& m = matrices[std::size_t(bone_of[binding])];
            for (std::size_t a = 0; a < 3; ++a) {
                position[a] += weight * (m[a] * vertex.position[0] + m[4 + a] * vertex.position[1] +
                                         m[8 + a] * vertex.position[2] + m[12 + a]);
                normal[a] += weight * (m[a] * vertex.normal[0] + m[4 + a] * vertex.normal[1] + m[8 + a] * vertex.normal[2]);
            }
        }
        if (total <= 0) position = vertex.position, normal = vertex.normal;
        positions[v] = position;
        normals[v] = normal;
    }
}

} // namespace ro::gr2

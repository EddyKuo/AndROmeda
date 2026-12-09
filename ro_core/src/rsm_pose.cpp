#include "ro/rsm_pose.hpp"

#include <algorithm>
#include <cmath>
#include <optional>
#include <stdexcept>
#include <string_view>
#include <unordered_map>

namespace ro {
namespace {

using Vector = std::array<float, 3>;
using Rotation = std::array<float, 4>;

constexpr ModelMatrix identity{
    1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1
};

ModelMatrix multiply(const ModelMatrix& left, const ModelMatrix& right) {
    ModelMatrix result{};
    for (unsigned column = 0; column < 4; ++column) {
        for (unsigned row = 0; row < 4; ++row) {
            for (unsigned k = 0; k < 4; ++k) {
                result[column * 4 + row] += left[k * 4 + row] * right[column * 4 + k];
            }
        }
    }
    return result;
}

ModelMatrix translate(const Vector& value) {
    auto result = identity;
    for (unsigned i = 0; i < 3; ++i) result[12 + i] = value[i];
    return result;
}

ModelMatrix basis(const RsmNode& node, const Vector& offset) {
    auto result = translate(offset);
    for (unsigned column = 0; column < 3; ++column) {
        for (unsigned row = 0; row < 3; ++row) {
            result[column * 4 + row] = node.basis[column * 3 + row];
        }
    }
    return result;
}

// Upper 3x3 of the node basis (no translation).
ModelMatrix linear(const RsmNode& node) { return basis(node, Vector{}); }

// Inverse of a matrix whose last row/column is the identity (3x3 part only).
ModelMatrix inverse_linear(const ModelMatrix& m) {
    const auto a = m[0], b = m[4], c = m[8], d = m[1], e = m[5], f = m[9], g = m[2], h = m[6], k = m[10];
    const auto det = a * (e * k - f * h) - b * (d * k - f * g) + c * (d * h - e * g);
    if (!std::isfinite(det) || std::abs(det) < 1e-12f) return identity;
    auto result = identity;
    result[0] = (e * k - f * h) / det;  result[4] = (c * h - b * k) / det;  result[8] = (b * f - c * e) / det;
    result[1] = (f * g - d * k) / det;  result[5] = (a * k - c * g) / det;  result[9] = (c * d - a * f) / det;
    result[2] = (d * h - e * g) / det;  result[6] = (b * g - a * h) / det;  result[10] = (a * e - b * d) / det;
    return result;
}

Vector apply_linear(const ModelMatrix& m, const Vector& v) {
    return {m[0] * v[0] + m[4] * v[1] + m[8] * v[2],
            m[1] * v[0] + m[5] * v[1] + m[9] * v[2],
            m[2] * v[0] + m[6] * v[1] + m[10] * v[2]};
}

Rotation normalize(Rotation q) {
    const auto length = std::hypot(std::hypot(q[0], q[1]), std::hypot(q[2], q[3]));
    if (!std::isfinite(length) || length == 0) return {0, 0, 0, 1};
    for (auto& value : q) value /= length;
    return q;
}

Rotation interpolate(Rotation left, Rotation right, float fraction) {
    left = normalize(left);
    right = normalize(right);
    float dot = 0;
    for (unsigned i = 0; i < 4; ++i) dot += left[i] * right[i];
    if (dot < 0) {
        for (auto& component : right) component = -component;
        dot = -dot;
    }
    float a = 1 - fraction, b = fraction;
    if (dot < 0.9995f) {
        const auto angle = std::acos(dot);
        const auto denominator = std::sin(angle);
        a = std::sin(a * angle) / denominator;
        b = std::sin(b * angle) / denominator;
    }
    Rotation q{};
    for (unsigned i = 0; i < 4; ++i) q[i] = a * left[i] + b * right[i];
    return normalize(q);
}

Rotation axis_angle(const Vector& axis, float angle) {
    const auto length = std::hypot(axis[0], axis[1], axis[2]);
    if (!std::isfinite(length) || length == 0) return {0, 0, 0, 1};
    const auto sine = std::sin(angle * 0.5f) / length;
    return {axis[0] * sine, axis[1] * sine, axis[2] * sine, std::cos(angle * 0.5f)};
}

ModelMatrix trs(const Vector& offset, const Rotation& rotation, const Vector& scale) {
    const auto [x, y, z, w] = normalize(rotation);
    return {
        (1 - 2 * (y * y + z * z)) * scale[0], 2 * (x * y + z * w) * scale[0],
        2 * (x * z - y * w) * scale[0], 0,
        2 * (x * y - z * w) * scale[1], (1 - 2 * (x * x + z * z)) * scale[1],
        2 * (y * z + x * w) * scale[1], 0,
        2 * (x * z + y * w) * scale[2], 2 * (y * z - x * w) * scale[2],
        (1 - 2 * (x * x + y * y)) * scale[2], 0,
        offset[0], offset[1], offset[2], 1
    };
}

template<std::size_t N>
struct Segment {
    const RsmKey<N>* left;
    const RsmKey<N>* right;
    float fraction;
};

template<std::size_t N>
std::optional<Segment<N>> segment(const std::vector<RsmKey<N>>& keys, double time) {
    if (keys.empty()) return std::nullopt;
    const RsmKey<N>* left = nullptr;
    const RsmKey<N>* right = nullptr;
    for (const auto& key : keys) {
        if (key.frame <= time) {
            if (!left || left->frame <= key.frame) left = &key;
        } else if (!right || right->frame > key.frame) {
            right = &key;
        }
    }
    if (!left) return Segment<N>{right, right, 0};
    if (!right) return Segment<N>{left, left, 0};
    const auto width = static_cast<double>(right->frame) - left->frame;
    return Segment<N>{left, right, static_cast<float>((time - left->frame) / width)};
}

Vector vector_at(const std::vector<RsmKey<4>>& keys, double time, Vector fallback) {
    const auto sample = segment(keys, time);
    if (!sample) return fallback;
    for (unsigned i = 0; i < 3; ++i) {
        fallback[i] = std::lerp(sample->left->value[i], sample->right->value[i], sample->fraction);
    }
    return fallback;
}

} // namespace

double rsm_time_from_ms(const RsmModel& model, double milliseconds) {
    // RSM2 keys and duration count frames at frames_per_second (Korangar
    // loaders/model/mod.rs converts them with frame * 1000 / fps); legacy
    // RSM keys are already in milliseconds.
    if (model.version >= 22 && std::isfinite(model.frames_per_second) && model.frames_per_second > 0) {
        return milliseconds * model.frames_per_second / 1000.0;
    }
    return milliseconds;
}

std::vector<ModelNodePose> sample_rsm(const RsmModel& model, double time, bool loop) {
    if (!std::isfinite(time)) throw std::invalid_argument("Invalid RSM animation time");
    time = std::max(time, 0.0);
    if (model.duration > 0) {
        time = loop ? std::fmod(time, model.duration) : std::min(time, double(model.duration));
    }

    const auto count = model.nodes.size();
    const bool absolute = model.version >= 22;
    std::unordered_map<std::string_view, std::size_t> indices;
    for (std::size_t i = 0; i < count; ++i) indices.try_emplace(model.nodes[i].name, i);
    std::vector<std::optional<std::size_t>> parents(count);
    std::vector<ModelMatrix> node_to_model(count);
    std::vector<ModelNodePose> poses(count);
    for (std::size_t i = 0; i < count; ++i) {
        const auto& node = model.nodes[i];
        const auto parent = indices.find(node.parent);
        const bool explicit_root = std::ranges::find(model.roots, node.name) != model.roots.end();
        if (!explicit_root && !node.parent.empty() && parent != indices.end() && parent->second != i) {
            parents[i] = parent->second;
        }
        const auto angle = segment(node.rotations, time);
        const auto scale = vector_at(node.scales, time, node.scale);
        if (absolute) {
            // RSM2 stores each node's absolute 3x4 transform (basis + offset).
            // Animated nodes form a hierarchy: a rotation key replaces the
            // basis relative to the parent, a translation key replaces the
            // position relative to the parent (BrowEdit3 Rsm.cpp calcMatrix1,
            // Korangar world/model/node.rs world_matrix). With no keys this
            // reduces to T(offset) * basis, the absolute transform.
            // roBrowserLegacy Model.js loadRsm2 instead ignores parents and
            // applies the keys after the absolute transform.
            const auto parent_inverse = parents[i] ? inverse_linear(linear(model.nodes[*parents[i]])) : identity;
            const auto rotation = angle ?
                trs({}, interpolate(angle->left->value, angle->right->value, angle->fraction), {1, 1, 1}) :
                multiply(parent_inverse, linear(node));
            Vector position = node.offset;
            if (parents[i]) {
                const auto& above = model.nodes[*parents[i]].offset;
                position = apply_linear(parent_inverse,
                    {position[0] - above[0], position[1] - above[1], position[2] - above[2]});
            }
            position = vector_at(node.translations, time, position);
            node_to_model[i] = multiply(multiply(translate(position), rotation), trs({}, {0, 0, 0, 1}, scale));
        } else {
            auto position = vector_at(node.translations, time, node.position);
            if (!parents[i] && node.translations.empty()) {
                position = vector_at(model.legacy_translations, time, position);
            }
            const auto rotation = angle ? interpolate(angle->left->value, angle->right->value, angle->fraction)
                                        : axis_angle(node.axis, node.angle);
            node_to_model[i] = trs(position, rotation, scale);
        }

        for (const auto& track : node.uv_tracks) {
            if (const auto key = segment(track.keys, time)) {
                poses[i].uv.push_back({track.material, track.type,
                    std::lerp(key->left->value[0], key->right->value[0], key->fraction)});
            }
        }
    }

    enum class State { unseen, visiting, done };
    std::vector<State> states(count);
    std::vector<std::size_t> chain;
    for (std::size_t i = 0; i < count; ++i) {
        auto cursor = std::optional{i};
        while (cursor && states[*cursor] == State::unseen) {
            states[*cursor] = State::visiting;
            chain.push_back(*cursor);
            cursor = parents[*cursor];
        }
        if (cursor && states[*cursor] == State::visiting) {
            throw std::runtime_error("Cycle in RSM node hierarchy");
        }
        while (!chain.empty()) {
            const auto current = chain.back();
            chain.pop_back();
            auto& matrix = node_to_model[current];
            if (parents[current]) matrix = multiply(node_to_model[*parents[current]], matrix);
            const auto& node = model.nodes[current];
            poses[current].matrix = absolute ? matrix :
                multiply(matrix, basis(node, count == 1 ? Vector{} : node.offset));
            states[current] = State::done;
        }
    }
    return poses;
}

} // namespace ro

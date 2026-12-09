#include "ro/rsm_mesh.hpp"

#include <cmath>
#include <stdexcept>
#include <unordered_map>

namespace ro {
namespace {

using Vec3 = std::array<float, 3>;

Vec3 transform(const ModelMatrix& matrix, const Vec3& point) {
    Vec3 result{};
    for (unsigned axis = 0; axis < 3; ++axis) {
        result[axis] = matrix[axis] * point[0] + matrix[axis + 4] * point[1] +
                       matrix[axis + 8] * point[2] + matrix[axis + 12];
        if (!std::isfinite(result[axis])) throw std::runtime_error("Invalid RSM vertex position");
    }
    return result;
}

Vec3 cross(const Vec3& a, const Vec3& b, const Vec3& c) {
    const Vec3 u{b[0] - a[0], b[1] - a[1], b[2] - a[2]};
    const Vec3 v{c[0] - a[0], c[1] - a[1], c[2] - a[2]};
    return {u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2],
            u[0] * v[1] - u[1] * v[0]};
}

Vec3 normalized(const Vec3& vector) {
    const auto length = std::hypot(vector[0], vector[1], vector[2]);
    if (!std::isfinite(length)) throw std::runtime_error("Invalid RSM normal");
    if (!length) return {};
    return {vector[0] / length, vector[1] / length, vector[2] / length};
}

std::uint64_t group_key(std::uint16_t vertex, std::int32_t group) {
    return (std::uint64_t(static_cast<std::uint32_t>(group)) << 16) | vertex;
}

std::int32_t smoothing_group(const RsmFace& face, unsigned corner) {
    if (face.smoothing.size() >= 3) return face.smoothing[corner];
    if (!face.smoothing.empty()) return face.smoothing.front();
    return 0;
}

ModelNodeMesh make_node_mesh(const RsmModel& model, const RsmNode& node, const ModelNodePose& pose) {
    std::vector<Vec3> positions;
    positions.reserve(node.vertices.size());
    for (const auto& point : node.vertices) positions.push_back(transform(pose.matrix, point));

    const bool smooth = model.shading == 2;
    std::vector<Vec3> face_normals;
    face_normals.reserve(node.faces.size());
    std::unordered_map<std::uint64_t, Vec3> normal_sums;
    for (const auto& face : node.faces) {
        const auto area_normal = cross(positions.at(face.vertices[0]), positions.at(face.vertices[1]),
                                       positions.at(face.vertices[2]));
        face_normals.push_back(normalized(area_normal));
        if (!smooth || face_normals.back() == Vec3{}) continue;
        for (unsigned i = 0; i < 3; ++i) {
            const auto group = smoothing_group(face, i);
            if (!group) continue;
            auto& sum = normal_sums[group_key(face.vertices[i], group)];
            for (unsigned axis = 0; axis < 3; ++axis) sum[axis] += area_normal[axis];
        }
    }

    ModelNodeMesh result;
    result.uv = pose.uv;
    result.triangles.reserve(node.faces.size());
    for (std::size_t i = 0; i < node.faces.size(); ++i) {
        const auto& face_normal = face_normals[i];
        if (face_normal == Vec3{}) continue;
        const auto& face = node.faces[i];
        ModelTriangle triangle{};
        triangle.texture = node.materials.at(face.material);
        if (triangle.texture >= model.textures.size()) throw std::out_of_range("Invalid RSM mesh texture");
        triangle.two_sided = face.two_sided != 0;
        triangle.material = face.material;
        for (unsigned corner = 0; corner < 3; ++corner) {
            const auto vertex = face.vertices[corner];
            auto normal = face_normal;
            const auto group = smoothing_group(face, corner);
            if (smooth && group) {
                const auto combined = normalized(normal_sums.at(group_key(vertex, group)));
                if (combined != Vec3{}) normal = combined;
            }
            triangle.vertices[corner] = {positions[vertex], normal, node.texcoords.at(face.texcoords[corner])};
        }
        result.triangles.push_back(triangle);
    }
    return result;
}

} // namespace

RsmTexcoord apply_uv_tracks(RsmTexcoord texcoord, std::uint32_t material, std::span<const ModelUvSample> uv) {
    // Ported from rustnarok-client src/model.rs moved_uv (MIT OR Apache-2.0).
    // There the type meanings are read from how the twRO/kRO data uses them
    // (type 1, scrolling v, is the most common). korangar ragnarok-formats
    // src/model.rs TextureOperation names the same five but turns about
    // (0, 0); the centre here follows rustnarok (inference: which one the
    // original client uses is not documented).
    for (const auto& sample : uv) {
        if (sample.material < 0 || std::uint32_t(sample.material) != material) continue;
        const float u = texcoord.u, v = texcoord.v, value = sample.value;
        switch (sample.type) {
        case 0: texcoord.u = u + value; break;
        case 1: texcoord.v = v + value; break;
        case 2: texcoord.u = u * value; break;
        case 3: texcoord.v = v * value; break;
        case 4: {
            constexpr float centre = 0.5f; // the texture's middle in UV space
            const float s = std::sin(value), c = std::cos(value), x = u - centre, y = v - centre;
            texcoord.u = x * c - y * s + centre;
            texcoord.v = x * s + y * c + centre;
            break;
        }
        default: break;
        }
    }
    return texcoord;
}

std::vector<ModelNodeMesh> build_rsm_mesh(const RsmModel& model, std::span<const ModelNodePose> poses) {
    if (model.nodes.size() != poses.size()) throw std::invalid_argument("RSM mesh pose count mismatch");
    std::vector<ModelNodeMesh> result;
    result.reserve(model.nodes.size());
    for (std::size_t i = 0; i < model.nodes.size(); ++i) {
        result.push_back(make_node_mesh(model, model.nodes[i], poses[i]));
    }
    return result;
}

} // namespace ro

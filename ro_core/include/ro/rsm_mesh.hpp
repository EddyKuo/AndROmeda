#pragma once

#include "ro/rsm_pose.hpp"

namespace ro {

struct ModelVertex {
    std::array<float, 3> position, normal;
    RsmTexcoord texcoord;
};

struct ModelTriangle {
    std::array<ModelVertex, 3> vertices;
    std::uint32_t texture;
    bool two_sided;
    // The face's node-local material (RsmFace::material), which RSM 2.3 UV
    // tracks select (ModelUvSample::material).
    std::uint32_t material = 0;
};

struct ModelNodeMesh {
    std::vector<ModelTriangle> triangles;
    // Values are listed by node-local material and RSM channel.
    std::vector<ModelUvSample> uv;
};

// Uses the sampled matrices to bake coordinates in model space.
// Textures index RsmModel::textures. Degenerate faces are omitted.
// A texture coordinate moved by every sampled UV track of its node that
// names `material` (rustnarok-client src/model.rs collect, ~623): each one in
// file order, by its type (moved_uv: 0 shifts u, 1 shifts v, 2 scales u,
// 3 scales v, 4 turns about the texture's centre by the value in radians;
// any other type leaves it). The colour is kept.
[[nodiscard]] RsmTexcoord apply_uv_tracks(RsmTexcoord texcoord, std::uint32_t material,
                                          std::span<const ModelUvSample> uv);

[[nodiscard]] std::vector<ModelNodeMesh> build_rsm_mesh(const RsmModel& model,
                                                      std::span<const ModelNodePose> poses);

} // namespace ro

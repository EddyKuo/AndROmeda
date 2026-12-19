// RSM model meshes and their animation, after roBrowserLegacy
// src/Renderer/Map/AnimatedModels.js (models with key frames are re-posed on
// the map clock) and src/Loaders/MapLoader.js compileModels (the others are
// compiled once). Posing itself is ro_core's sample_rsm / build_rsm_mesh.
#include "render/map_renderer.hpp"

#include "render/gl.hpp"

#include "ro/rsm_mesh.hpp"

#include <algorithm>
#include <cmath>

namespace {

// Same vertex layout as map_renderer.cpp: position 3, uv 2, colour 4,
// normal 3, lightmap uv 2, tile colour uv 2.
constexpr int stride = 16;

} // namespace

void MapRenderer::build_model(std::size_t asset, double time_ms, std::vector<float>& vertices,
                              std::vector<Batch>& batches) {
    const auto& source = map_.model_assets.at(asset);
    // AnimatedModels.js updateModelBuffer loops tick % animLen. ro_core's
    // rsm_time_from_ms turns milliseconds into RSM2 frames (frames_per_second)
    // and keeps legacy RSM keys in milliseconds; roBrowserLegacy feeds the
    // tick to both unchanged (see docs/handoff/map-render.md).
    const auto poses = ro::sample_rsm(source.model, ro::rsm_time_from_ms(source.model, time_ms), true);
    const auto nodes = ro::build_rsm_mesh(source.model, poses);
    // Each triangle with its node's sampled UV tracks (RSM 2.3).
    struct Placed {
        const ro::ModelTriangle* triangle;
        const ro::ModelNodeMesh* node;
    };
    std::vector<Placed> triangles;
    for (const auto& node : nodes)
        for (const auto& triangle : node.triangles) triangles.push_back({&triangle, &node});
    std::ranges::sort(triangles, {}, [](const Placed& placed) { return placed.triangle->texture; });
    for (const auto& [triangle, node] : triangles) {
        const auto id = triangle->texture < source.textures.size() ? texture(source.textures[triangle->texture])
                                                                     : white_;
        if (batches.empty() || batches.back().texture != id) {
            batches.push_back({id, GLint(vertices.size() / stride), 0});
        }
        for (const auto& vertex : triangle->vertices) {
            // Texture-scrolling models (RSM 2.3 UV tracks): the sampled
            // transform of the face's material, as rustnarok-client
            // src/model.rs collect (~623) applies it per frame.
            const auto uv = node->uv.empty() ? vertex.texcoord
                                             : ro::apply_uv_tracks(vertex.texcoord, triangle->material, node->uv);
            const float values[stride]{vertex.position[0], vertex.position[1], vertex.position[2],
                                       uv.u,               uv.v,               1,
                                       1,                  1,                  1,
                                       vertex.normal[0],   vertex.normal[1],   vertex.normal[2],
                                       0,                  0,                  0,
                                       0};
            vertices.insert(vertices.end(), std::begin(values), std::end(values));
        }
        batches.back().count += 3;
    }
}

void MapRenderer::update_animated_models() {
    std::vector<float> vertices;
    std::vector<Batch> batches;
    for (auto& animated : animated_) {
        // updateModelBuffer: only re-pose when the animation step changes.
        const auto step = static_cast<long long>(std::floor(time_ms_ / animated.frame_ms));
        if (step == animated.step) continue;
        animated.step = step;
        vertices.clear();
        batches.clear();
        try {
            build_model(animated.asset, time_ms_, vertices, batches);
        } catch (const std::exception&) {
            continue;
        }
        auto& mesh = models_[animated.mesh];
        mesh.batches = std::move(batches);
        batches = {};
        gl::glBindBuffer(GL_ARRAY_BUFFER, mesh.vbo);
        gl::glBufferData(GL_ARRAY_BUFFER, GLsizeiptr(vertices.size() * sizeof(float)), vertices.data(),
                         GL_DYNAMIC_DRAW);
    }
}

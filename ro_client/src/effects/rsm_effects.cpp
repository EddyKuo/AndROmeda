// RSM effect rows, after roBrowserLegacy src/Renderer/Effects/RsmEffect.js
// and RsmEffect.vs (see rsm_effects.hpp).
#include "effects/rsm_effects.hpp"

#include "ro/rsm_mesh.hpp"

#include <algorithm>
#include <cmath>
#include <iostream>

std::string RsmEffects::path(const ro::EffectRow& row) {
    auto file = row.file;
    std::ranges::replace(file, '\\', '/');
    return "data/model/" + file + ".rsm";
}

const ro::MapModelAsset* RsmEffects::asset(const std::string& path) {
    auto [found, inserted] = assets_.try_emplace(path);
    if (inserted) {
        try {
            if (auto loaded = ro::load_model_asset(files_, path)) {
                found->second = std::make_unique<const ro::MapModelAsset>(std::move(*loaded));
                if (trace_) {
                    const auto& model = found->second->model;
                    std::size_t keyed = 0, faces = 0;
                    for (const auto& node : model.nodes) {
                        keyed += !node.rotations.empty() || !node.translations.empty() || !node.scales.empty();
                        faces += node.faces.size();
                    }
                    std::cerr << "effect model " << path << ": version " << model.version << ", " << model.nodes.size()
                              << " nodes (" << keyed << " key-framed), " << faces << " faces, length "
                              << model.duration << ", fps " << model.frames_per_second << '\n';
                    for (const auto& node : model.nodes) {
                        for (const auto* keys : {&node.rotations, &node.translations, &node.scales}) {
                            if (keys->empty()) continue;
                            std::cerr << "  " << node.name << ": " << keys->size() << " keys, frames";
                            for (const auto& key : *keys) std::cerr << ' ' << key.frame;
                            std::cerr << '\n';
                        }
                    }
                }
            } else {
                std::cerr << "effect model " << path << " not found\n";
            }
        } catch (const std::exception& error) {
            std::cerr << "effect model " << path << ": " << error.what() << '\n';
        }
    }
    return found->second.get();
}

void RsmEffects::draw(MapRenderer& renderer, const Mat4& projection, const Mat4& view, const ro::EffectRow& row,
                      Vec3 anchor, double age_ms, float cell_size) {
    const auto* model = asset(path(row));
    if (!model) return;
    const auto& rsm = model->model;

    // Key frame time as the map models read it (map_model_animation.cpp,
    // ro_core rsm_time_from_ms): legacy RSM keys are milliseconds, RSM2 keys
    // frames at frames_per_second; looped over the animation length.
    // RsmEffect.js reads it differently: fps = frameRatePerSecond || 30 and
    // frame = floor((elapsed * fps / 1000) % animLen), legacy keys too, which
    // makes ef_trap_01 close after about 48 s. 2026-12-05 the user chose the
    // map-model reading (ef_trap_01 closes in about 1.44 s).
    double frame = 0;
    if (rsm.duration > 0 && age_ms > 0) frame = ro::rsm_time_from_ms(rsm, age_ms);
    std::vector<ro::ModelNodeMesh> nodes;
    ro::ModelMatrix m{};
    try {
        nodes = ro::build_rsm_mesh(rsm, ro::sample_rsm(rsm, frame, true));
        // createInstance(position 0, rotation 0, scale [-0.075, -0.075, 0.075])
        // in cells per RSM unit, then RsmEffect.vs flips y once more
        // (wp.y * -uSize) and multiplies by size (effect.size || 1). Net: a
        // map model scaled (-0.075, 0.075, 0.075) * size cells, x mirrored.
        const auto found = row.numbers.find("size");
        const float size = found != row.numbers.end() && found->second != 0 ? float(found->second) : 1.0f;
        const float scale = 0.075f * cell_size * size;
        ro::SceneModel placement;
        placement.scale = {-scale, scale, scale};
        const ro::Ground origin{}; // no map centring: the anchor places the model
        m = ro::map_model_transform(origin, placement, *model);
    } catch (const std::exception&) {
        return;
    }
    // RsmEffect.vs: (x + 0.55, -height - 0.5, y) in cells from the unit's
    // integer cell, GL y down. The anchor is the cell centre on the ground,
    // so the model stands 0.05 cell east, 0.5 cell up and 0.5 cell south.
    const Vec3 base{anchor[0] + 0.05f * cell_size, anchor[1] + 0.5f * cell_size, anchor[2] - 0.5f * cell_size};
    std::map<std::uint32_t, std::vector<std::array<float, 5>>> by_texture;
    for (const auto& node : nodes) {
        for (const auto& triangle : node.triangles) {
            auto& corners = by_texture[triangle.texture];
            for (const auto& vertex : triangle.vertices) {
                const auto& p = vertex.position;
                corners.push_back({base[0] + m[0] * p[0] + m[4] * p[1] + m[8] * p[2] + m[12],
                                   base[1] + m[1] * p[0] + m[5] * p[1] + m[9] * p[2] + m[13],
                                   base[2] + m[2] * p[0] + m[6] * p[1] + m[10] * p[2] + m[14], vertex.texcoord.u,
                                   vertex.texcoord.v});
            }
        }
    }
    // Model.js: alpha = the file's alpha byte / 255 (1.4 and later).
    const float alpha = float(rsm.alpha) / 255.0f;
    for (const auto& [texture, corners] : by_texture) {
        if (texture >= model->textures.size()) continue;
        renderer.draw_effect_model(projection, view, model->textures[texture], corners, alpha);
    }
}

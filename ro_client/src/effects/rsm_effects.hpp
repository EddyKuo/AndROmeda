#pragma once

#include "render/map_renderer.hpp"
#include "render/math.hpp"

#include "ro/appearance.hpp"
#include "ro/map_scene.hpp"

#include <map>
#include <memory>
#include <string>

// RSM / RSM2 effect rows (the ef_trap_* trap models), after roBrowserLegacy
// src/Renderer/Effects/RsmEffect.js: data/model/{file}.rsm, posed at its key
// frames with ro_core's sample_rsm / build_rsm_mesh (as map_model_animation.cpp
// does for map models) and drawn by MapRenderer::draw_effect_model. The
// effect never ends by itself (RsmEffect has no end): its owner removes it
// (a ground skill unit going away).
class RsmEffects {
public:
    // trace: print each model's version, length and key-framed nodes once.
    explicit RsmEffects(const ro::Vfs& files, bool trace = false) : files_(files), trace_(trace) {}

    // RsmEffect constructor: 'data\\model\\' + file + '.rsm'.
    [[nodiscard]] static std::string path(const ro::EffectRow& row);

    // Draws row age_ms after it started; anchor is the effect's place
    // (world units: the unit's or cell's centre at ground height).
    void draw(MapRenderer& renderer, const Mat4& projection, const Mat4& view, const ro::EffectRow& row,
              Vec3 anchor, double age_ms, float cell_size);

private:
    const ro::MapModelAsset* asset(const std::string& path);

    const ro::Vfs& files_;
    // null: the model is missing or could not be read.
    std::map<std::string, std::unique_ptr<const ro::MapModelAsset>> assets_;
    bool trace_ = false;
};

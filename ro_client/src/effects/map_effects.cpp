// RSW effect objects, after roBrowserLegacy src/Renderer/Map/Effects.js
// (see map_effects.hpp).
#include "effects/map_effects.hpp"

#include <cmath>

MapEffects::Changes MapEffects::update(const ro::MapScene& map, const std::string& name, Vec3 hero,
                                       float cell_size) {
    Changes changes;
    if (map_ != &map || name_ != name) {
        map_ = &map;
        name_ = name;
        changes.reset = true;
        entries_.clear();
        // World.js reads pos / 5 (cells), id, delay * 10 and four params (the
        // last two unused). MapRenderer.js onGroundComplete: x += width - 0.5,
        // y = z + height - 0.5, height = -y + 1 (the "WTF" +1), where width and
        // height are the GND's (half the map in cells) and the -0.5 undoes the
        // +0.5 every effect adds. In this project's world units (X east, Y up,
        // Z north, the map centred as map_model_transform does): x + half
        // width, z + half height, and the height one cell over -y.
        const auto& ground = map.ground;
        const float half_x = 0.5f * float(ground.width) * ground.scale;
        const float half_z = 0.5f * float(ground.height) * ground.scale;
        for (const auto& effect : map.scene.effects) {
            entries_.push_back({std::to_string(effect.id),
                                {effect.position[0] + half_x, -effect.position[1] + cell_size,
                                 effect.position[2] + half_z}});
        }
    }
    // Effects.spam: vec3.dist(mapEffect.pos, Session.Entity.position) < 25,
    // in cells, height included.
    for (std::size_t i = 0; i < entries_.size(); ++i) {
        auto& entry = entries_[i];
        const auto d = sub(entry.anchor, hero);
        const bool near = std::sqrt(dot(d, d)) / cell_size < 25.0f;
        if (near && !entry.visible) {
            entry.visible = true;
            changes.start.push_back({i, entry.id, entry.anchor});
        } else if (!near && entry.visible) {
            entry.visible = false;
            changes.stop.push_back(i);
        }
    }
    return changes;
}

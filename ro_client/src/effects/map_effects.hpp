#pragma once

#include "render/math.hpp"

#include "ro/map_scene.hpp"

#include <cstddef>
#include <string>
#include <vector>

// The RSW's effect objects (waterfalls, chimney smoke, ...), after
// roBrowserLegacy src/Renderer/Map/Effects.js and MapRenderer.js
// onGroundComplete: each is the EffectTable entry of its id, started
// (persistent, so it loops) once the hero comes within 25 cells and removed
// again when the hero is 25 cells or more away.
class MapEffects {
public:
    struct Start {
        std::size_t index; // into MapScene::scene.effects
        std::string id;    // EffectTable key
        Vec3 anchor;       // world units: the effect's place and height
    };
    struct Changes {
        bool reset = false; // a new map: every effect of the old one goes
        std::vector<Start> start;
        std::vector<std::size_t> stop;
    };
    // name is the map's (a new name or scene starts over); hero is the
    // hero's feet in world units.
    Changes update(const ro::MapScene& map, const std::string& name, Vec3 hero, float cell_size);
    [[nodiscard]] std::size_t count() const { return entries_.size(); }

private:
    struct Entry {
        std::string id;
        Vec3 anchor;
        bool visible = false;
    };
    const ro::MapScene* map_ = nullptr;
    std::string name_;
    std::vector<Entry> entries_;
};

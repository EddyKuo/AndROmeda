#pragma once

#include "render/map_renderer.hpp"
#include "render/math.hpp"

#include <string>

// The night tint of roBrowserLegacy src/Renderer/ScreenEffectManager.js
// setNight, called by src/Engine/MapEngine/Entity.js onEntityStatusChange
// when the hero's own EFST_SOULLINK (149) or EFST_SKE (160) turns on or off
// ("the same as SC_SKE"). Every 8 ms the red and green of a copy of the map's
// diffuse light step 0.005 towards 0.5 (night) or back to the map's value
// (day), and the light environment the terrain and models are multiplied by
// becomes 1 - (1 - diffuse) * (1 - ambient). Blue is left alone, so the map
// turns bluish. roBrowserLegacy has no other day/night cycle.
class Night {
public:
    // Every frame: the map shown, whether the hero has 149 or 160 now.
    // Returns true while the tint is moving.
    bool update(MapRenderer& renderer, const std::string& map, bool night, double now_ms);
    [[nodiscard]] bool night() const { return night_; }
    // The current diffuse copy (MapRenderer.diffuse), for --trace.
    [[nodiscard]] Vec3 diffuse() const { return diffuse_; }

private:
    std::string map_;
    bool night_ = false, running_ = false;
    double last_ms_ = 0;
    Vec3 diffuse_{};
};

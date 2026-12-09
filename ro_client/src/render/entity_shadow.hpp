#pragma once

#include "ro/grf.hpp"
#include "ro/sprite.hpp"
#include "ro/sprite_raster.hpp"

#include <cstdint>
#include <map>
#include <optional>
#include <utility>

// Ground shadows under units, after roBrowserLegacy
// src/Renderer/Entity/EntityRender.js renderEntity: data/sprite/shadow.spr /
// .act, frame 0 of action (action * 8 + direction) % count, scaled by
// src/DB/Monsters/ShadowTable.js (1.0 for jobs not listed), skipped for units
// sitting or dead and for job 45 (warp portals).
class EntityShadow {
public:
    explicit EntityShadow(const ro::Vfs& files);

    // ShadowTable.js size for a job or monster id.
    [[nodiscard]] static float size(std::uint32_t job);
    [[nodiscard]] static bool shown(std::uint32_t job, bool sitting, bool dead) {
        return !sitting && !dead && job != 45 && size(job) > 0;
    }
    // The shadow picture for a job (its size applied); nullptr when the
    // sprite files are missing. act_index is action * 8 + direction.
    [[nodiscard]] const ro::RasterImage* image(std::uint32_t job, std::size_t act_index = 0);

private:
    std::optional<ro::Sprite> sprite_;
    std::optional<ro::Animation> animation_;
    std::map<std::pair<float, std::size_t>, ro::RasterImage> images_;
};

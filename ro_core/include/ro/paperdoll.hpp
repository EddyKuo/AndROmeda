#pragma once

#include "ro/sprite.hpp"

#include <cstddef>
#include <optional>

namespace ro {

enum class DollSlot : std::size_t {
    body, head, hat_middle, hat_top, hat_bottom, robe, shield,
    weapon, weapon_effect, weapon_trail, count
};

struct DollAsset {
    std::uint32_t id;
    const Animation* animation;
    // Equal nonzero IDs identify a single accessory occupying several slots.
    std::uint32_t accessory = 0;
};

using DollLayers = std::array<std::optional<DollAsset>, static_cast<std::size_t>(DollSlot::count)>;

struct DollPose {
    std::size_t base_action = 0;
    unsigned character_direction = 0;
    unsigned camera_direction = 0;
    unsigned head_direction = 0; // 0, 1, 2
    double elapsed_ms = 0;
    std::optional<double> walk_distance_cells;
    std::optional<double> frame_duration_ms;
    std::optional<std::size_t> fixed_frame;
    bool repeat = true;
    bool idle_head_pose = false;
};

// Player stand (0) and sit (2): their three frames are head directions
// (straight, right, left), not an animation (roBrowserLegacy
// src/Renderer/Entity/EntityRender.js calcAnimation, ACTION.IDLE / SIT).
[[nodiscard]] constexpr bool is_head_pose_action(std::size_t base_action) {
    return base_action == 0 || base_action == 2;
}

// Assets are resolved by the caller. Time and walk phase originate from the
// body ACT. Attachments retain their own frame counts and layer transforms.
[[nodiscard]] std::vector<DrawCommand> compose_character(const DollLayers& layers,
                                                         const DollPose& pose);

// The body frame compose_character draws: its action and frame indexes and
// the frame's sound (an index into the body ACT's sounds, -1 for none).
struct BodyFrame {
    std::size_t action = 0, frame = 0;
    std::int32_t sound = -1;
};
[[nodiscard]] std::optional<BodyFrame> body_frame(const DollLayers& layers, const DollPose& pose);

} // namespace ro

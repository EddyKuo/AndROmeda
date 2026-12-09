#include "ro/paperdoll.hpp"

#include <algorithm>
#include <cmath>
#include <limits>
#include <stdexcept>

namespace ro {
namespace {

const auto& at(const DollLayers& assets, DollSlot slot) {
    return assets[static_cast<std::size_t>(slot)];
}

// Wraps around the ACT's action count, as roBrowserLegacy EntityRender.js does
// ("Avoid overflow on action (ex: if there is just one action)").
const Action* action_at(const std::optional<DollAsset>& asset, std::size_t action) {
    if (!asset || !asset->animation || asset->animation->actions.empty()) return nullptr;
    const auto& actions = asset->animation->actions;
    const auto& clip = actions[action % actions.size()];
    return clip.frames.empty() ? nullptr : &clip;
}

bool is_head(DollSlot slot) {
    return slot == DollSlot::head || slot == DollSlot::hat_middle ||
           slot == DollSlot::hat_top || slot == DollSlot::hat_bottom;
}

std::uint32_t accessory(const DollLayers& layers, DollSlot slot) {
    const auto& asset = at(layers, slot);
    return asset ? asset->accessory : 0;
}

double duration(const Action& body, const DollPose& pose) {
    if (pose.frame_duration_ms) return *pose.frame_duration_ms;
    if (std::isfinite(body.interval) && body.interval > 0) return body.interval * 24.0;
    return 150.0;
}

std::size_t frame_index(const Action& action, DollSlot slot, const DollPose& pose, double phase) {
    const auto size = action.frames.size();
    const auto head = std::min(pose.head_direction, 2u);
    // Idle body and robe frames encode the head direction, even when playback is
    // paused (roBrowserLegacy EntityRender.js calcAnimation).
    if (pose.idle_head_pose && (slot == DollSlot::body || slot == DollSlot::robe)) {
        return std::min<std::size_t>(head, size - 1);
    }
    // Idle head and headgear clips hold three direction groups; roBrowser uses
    // floor(size / 3) frames per group.
    const bool grouped = pose.idle_head_pose && is_head(slot) && size >= 3;
    const auto count = grouped ? size / 3 : size;
    const auto offset = grouped ? head * count : 0;
    if (pose.fixed_frame) return offset + (*pose.fixed_frame % count);
    const auto frame = pose.repeat ? std::fmod(phase, static_cast<double>(count)) :
                       std::min(phase, static_cast<double>(count - 1));
    return offset + std::min(static_cast<std::size_t>(frame), count - 1);
}

} // namespace

std::optional<BodyFrame> body_frame(const DollLayers& layers, const DollPose& pose) {
    const unsigned direction = (pose.character_direction % 8 + pose.camera_direction % 8) % 8;
    if (pose.base_action > (std::numeric_limits<std::size_t>::max() - direction) / 8) return std::nullopt;
    const auto index = pose.base_action * 8 + direction;
    const auto* body = action_at(at(layers, DollSlot::body), index);
    if (!body || body->frames.empty()) return std::nullopt;
    const auto interval = duration(*body, pose);
    constexpr double walk_ms_per_cell = 4.6 * 0.37 * 4 * 24;
    const auto time = pose.walk_distance_cells ? *pose.walk_distance_cells * walk_ms_per_cell : pose.elapsed_ms;
    if (!std::isfinite(time) || time < 0 || !std::isfinite(interval) || interval <= 0) return std::nullopt;
    const auto phase = std::floor(time / interval);
    if (!std::isfinite(phase)) return std::nullopt;
    const auto frame = frame_index(*body, DollSlot::body, pose, phase);
    return BodyFrame{index, frame, body->frames[frame].sound};
}

std::vector<DrawCommand> compose_character(const DollLayers& layers, const DollPose& pose) {
    const unsigned direction = (pose.character_direction % 8 + pose.camera_direction % 8) % 8;
    if (pose.base_action > (std::numeric_limits<std::size_t>::max() - direction) / 8) {
        throw std::out_of_range("Paperdoll action out of range");
    }
    const auto index = pose.base_action * 8 + direction;
    const auto* body = action_at(at(layers, DollSlot::body), index);
    if (!body) return {};

    const auto interval = duration(*body, pose);
    // Official walk cadence: floor(dist * step * 0.37 * 4 / delay_ticks). Step 4.6
    // converts cells to client move units (roBrowserLegacy EntityRender.js
    // WALK_STEP_SIZE); x24 matches the interval-to-ms factor used above.
    // roBrowserLegacy uses x25 in both places (Action.js delay * 25 and
    // WALK_DIST_TO_MOTION), so the walk phase is the same; only time-driven
    // animations differ (24 vs 25 ms per interval unit).
    constexpr double walk_ms_per_cell = 4.6 * 0.37 * 4 * 24;
    const auto time = pose.walk_distance_cells ? *pose.walk_distance_cells * walk_ms_per_cell :
                      pose.elapsed_ms;
    if (!std::isfinite(time) || time < 0 || !std::isfinite(interval) || interval <= 0) {
        throw std::invalid_argument("Invalid paperdoll animation timing");
    }
    const auto phase = std::floor(time / interval);
    if (!std::isfinite(phase)) throw std::invalid_argument("Paperdoll animation phase overflow");
    const auto& body_frame = body->frames[frame_index(*body, DollSlot::body, pose, phase)];

    std::vector<PaperdollPart> parts;
    parts.reserve(layers.size());
    const auto add = [&](DollSlot slot) {
        const auto& asset = at(layers, slot);
        const auto* clip = action_at(asset, index);
        // Only head and headgear follow the body anchor. roBrowserLegacy draws
        // shield, robe and weapon layers at their own positions (is_main = true),
        // although RRL describes weapons and shields as anchored too.
        if (clip) parts.push_back({asset->id, &clip->frames[frame_index(*clip, slot, pose, phase)],
                                   is_head(slot)});
    };
    const bool shield_behind = direction >= 2 && direction <= 5;
    const bool robe_behind = direction < 3 || direction > 5;
    if (shield_behind) add(DollSlot::shield);
    if (robe_behind) add(DollSlot::robe);
    add(DollSlot::body);
    add(DollSlot::head);
    const auto bottom = accessory(layers, DollSlot::hat_bottom);
    const auto middle = accessory(layers, DollSlot::hat_middle);
    const auto top = accessory(layers, DollSlot::hat_top);
    if (!middle || middle != bottom) add(DollSlot::hat_middle);
    if (!top || (top != bottom && top != middle)) add(DollSlot::hat_top);
    add(DollSlot::hat_bottom);
    if (!robe_behind) add(DollSlot::robe);
    add(DollSlot::weapon);
    add(DollSlot::weapon_effect);
    add(DollSlot::weapon_trail);
    if (!shield_behind) add(DollSlot::shield);

    return compose_paperdoll(body_frame, parts);
}

} // namespace ro

// target-snap (world/target_snap.hpp): the standing frame behind each click
// box, the aim's kind and the unit a click takes with the magnet.
#include "app/client_app.hpp"

#include "ro/sprite_raster.hpp"

namespace client {

auto ClientApp::idle_frame(const ro::ResolvedAppearance& art, const Character& who, bool player_body,
                           std::uint32_t unit, const DollPictures::Doll* shared) -> Drawn {
    // The stand pose draw_doll uses (action 0, first frame, the unit's facing
    // to the camera), drawn once per unit, look and facing.
    const auto& clips = art.assets.front().animation.actions;
    unsigned character = who.direction % 8, view = camera.act_direction();
    if (clips.size() < 8) character = view = 0;
    const auto frame = idle_frames.get(unit, &art, (character + view) % 8, [&] {
        ro::DollPose pose;
        pose.base_action = 0;
        pose.idle_head_pose = player_body && ro::is_head_pose_action(0);
        pose.character_direction = character;
        pose.camera_direction = view;
        pose.head_direction = 0;
        pose.elapsed_ms = 0;
        const auto commands = art.compose(pose);
        if (shared && *shared) { // hundreds of things that drop at once are a few pictures
            const auto& image = doll_pictures.get(*shared, commands, ro::RasterSampling::nearest);
            return target_snap::Frame{image.origin_x, image.origin_y, image.image.width, image.image.height};
        }
        const auto image = ro::rasterize(commands, [&](std::uint32_t asset) -> const ro::Sprite* {
            return asset < art.assets.size() ? &art.assets[asset].sprite : nullptr;
        });
        return target_snap::Frame{image.origin_x, image.origin_y, image.image.width, image.image.height};
    });
    return Drawn{frame.origin_x, frame.origin_y, frame.width, frame.height};
}

target_snap::Aim ClientApp::aim_kind(const std::optional<CompanionAim>& companion) const {
    using ro::protocol::inf_attack;
    using ro::protocol::inf_support;
    // SkillTargetSelection.js: FRIEND skills (inf_support) take players;
    // the rest are ENEMY skills. Companion orders (attack, capture) are enemy aims.
    const auto kind = [](std::uint32_t inf) {
        return (inf & inf_support) && !(inf & inf_attack) ? target_snap::Aim::support : target_snap::Aim::enemy;
    };
    if (aiming) {
        if (!online) return target_snap::Aim::enemy;
        const auto found = online->skills().find(aiming->skill);
        return kind(found == online->skills().end() ? 0u : std::uint32_t(found->second.target));
    }
    if (companion) return companion->kind == CompanionAim::Kind::skill ? kind(companion->inf) : target_snap::Aim::enemy;
    return target_snap::Aim::none;
}

std::optional<target_snap::Choice> ClientApp::snap_choice(float x, float y, bool shift, target_snap::Aim aim) {
    if (!online) return std::nullopt;
    std::vector<Hit> boxes = hits;
    for (auto& box : boxes) {
        box.self = box.id == online->self();
        box.attackable = box.player && online->click_attacks_player(box.id, shift);
    }
    std::optional<target_snap::Cell> cell;
    if (world.map) {
        if (const auto at = pick(world.map->altitude, camera, x, y, width, height)) cell = target_snap::Cell{int(at->x), int(at->y)};
    }
    const auto& s = game_windows.settings;
    return target_snap::choose(boxes, x, y, cell, {aim, s.snap, s.item_snap});
}

} // namespace client

#include <ro/paperdoll.hpp>
#include <stdexcept>
#include <iostream>
using namespace ro;

void require(bool passed) {
    if (!passed) throw std::runtime_error("Paperdoll regression");
}

int main() {
    Animation body, head;
    body.actions.resize(8);
    head.actions.resize(8);
    for (int direction = 0; direction < 8; ++direction) {
        body.actions[direction].interval = 1;
        head.actions[direction].interval = 1;
        for (int frame = 0; frame < 3; ++frame) {
            Layer layer{{2,3}, 10 * direction + frame, false, {255,255,255,255}, 1,1,0,false};
            body.actions[direction].frames.push_back({{layer}, {{10,15}}});
            head.actions[direction].frames.push_back({{layer}, {{5,7}}});
        }
    }
    DollLayers parts;
    parts[static_cast<std::size_t>(DollSlot::body)] = DollAsset{1, &body};
    parts[static_cast<std::size_t>(DollSlot::head)] = DollAsset{2, &head};
    parts[static_cast<std::size_t>(DollSlot::shield)] = DollAsset{3, &body};
    parts[static_cast<std::size_t>(DollSlot::robe)] = DollAsset{4, &body};
    parts[static_cast<std::size_t>(DollSlot::hat_middle)] = DollAsset{5, &head, 55};
    parts[static_cast<std::size_t>(DollSlot::hat_top)] = DollAsset{6, &head, 55};
    for (unsigned direction = 0; direction < 8; ++direction) {
        DollPose pose;
        pose.camera_direction = direction;
        pose.elapsed_ms = 24;
        auto draw = compose_character(parts, pose);
        require(draw.size() == 5);
        require(draw.front().asset == (direction >= 2 && direction <= 5 ? 3u : 4u));
        for (const auto& item : draw) {
            require(item.asset != 6);
            require(item.layer.image == static_cast<int>(10 * direction + 1));
            if (item.asset == 2) require(item.x == 7 && item.y == 11);
        }
    }
    DollPose pose;
    pose.elapsed_ms = 2400;
    pose.repeat = false;
    require(compose_character(parts, pose).front().layer.image == 2);
    pose.fixed_frame = 4;
    require(compose_character(parts, pose).front().layer.image == 1);
    pose.fixed_frame.reset();
    // Walk cadence uses roBrowserLegacy's step size 4.6: one cell is
    // 4.6 * 0.37 * 4 = 6.8 intervals, two cells 13.6 intervals.
    pose.walk_distance_cells = 1;
    pose.repeat = true;
    require(compose_character(parts, pose).front().layer.image == 0);
    pose.walk_distance_cells = 2;
    require(compose_character(parts, pose).front().layer.image == 1);
    pose.walk_distance_cells.reset();
    pose.idle_head_pose = true;
    pose.head_direction = 2;
    require(compose_character(parts, pose).at(2).layer.image == 2);
    // Body and robe stay on the head-direction frame even with a fixed frame.
    pose.fixed_frame = 0;
    require(compose_character(parts, pose).at(1).layer.image == 2);
    pose = {};
    require(is_head_pose_action(0) && is_head_pose_action(2) && !is_head_pose_action(1) && !is_head_pose_action(3));

    // An ACT with fewer actions than requested wraps around (roBrowserLegacy
    // EntityRender.js), and weapons are drawn at their own layer positions while
    // the head follows the body anchor.
    Animation weapon;
    weapon.actions.resize(1);
    Layer blade{{2,3}, 77, false, {255,255,255,255}, 1,1,0,false};
    weapon.actions[0].frames.push_back({{blade}, {{50,50}}});
    DollLayers armed;
    armed[static_cast<std::size_t>(DollSlot::body)] = DollAsset{1, &body};
    armed[static_cast<std::size_t>(DollSlot::head)] = DollAsset{2, &head};
    armed[static_cast<std::size_t>(DollSlot::weapon)] = DollAsset{7, &weapon};
    pose.camera_direction = 5;
    pose.base_action = 3; // action 29: the body wraps to 29 % 8, the weapon to 0
    const auto drawn = compose_character(armed, pose);
    require(drawn.size() == 3);
    bool saw_weapon = false;
    for (const auto& item : drawn) {
        if (item.asset == 7) {
            saw_weapon = true;
            require(item.layer.image == 77 && item.x == 2 && item.y == 3);
        }
        if (item.asset == 2) require(item.x == 7 && item.y == 11);
    }
    require(saw_weapon);
    std::cout << "paperdoll directions, timing, deduplication and anchor checks passed\n";
}

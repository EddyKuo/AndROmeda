// hd2d (docs/3-features/31-render/311-hd2d.md): the camera pose of a
// frame. Without any HD-2D camera option the camera is set exactly as before
// (the classic follow's aim, the user's pitch and distance, 15 degrees).
#include "app/client_app.hpp"

#include <algorithm>

namespace client {

void ClientApp::aim_camera(Vec3 classic_aim, double dt_ms) {
    const auto& g = game_windows.graphics.options;
    const camera_rig::Settings settings{g.smooth_camera, g.dialog_camera, g.camera_shake, g.fov};
    if (world.name != camera_map_name) camera_map_name = world.name, ++camera_map_serial;
    if (online) {
        // Hits since the last frame (online_units.cpp on_zc_notify_act).
        if (settings.shake && dt_ms >= 0) camera_rig.add_trauma(online->camera_trauma);
        if (dt_ms >= 0) online->camera_trauma = 0;
    }
    if (camera_rig::classic(settings) && !camera_rig.close_up()) {
        camera_rig.snap(); // an option switched on later starts from here
        close_up_targets.clear();
        camera_target = classic_aim;
        camera.update(camera_target, width, height);
        return;
    }
    camera_rig::Input in;
    in.hero = {float(hero.x), world.map->altitude.height_at(hero.x, hero.z).value_or(0), float(hero.z)};
    in.classic_aim = classic_aim;
    in.map = camera_map_serial;
    in.pitch = camera.pitch;
    in.distance = camera.distance;
    in.cell = cell_size;
    in.yaw = camera.yaw;
    std::uint32_t npc_id = 0;
    if (online && npc_window.place.visible) {
        if (const auto it = online->actors().find(npc_window.npc()); it != online->actors().end()) {
            const auto& npc = it->second.motion;
            in.dialog_npc = Vec3{float(npc.x), world.map->altitude.height_at(npc.x, npc.z).value_or(0), float(npc.z)};
            npc_id = it->first;
        }
    }
    std::vector<Vec3> targets;
    if (settings.dialog && in.dialog_npc) {
        // The dialog window sits over the middle of the screen: frame the
        // pair in the band between its bottom and the hotbar instead (60
        // logical px at the bottom, 推論: the hotbar's height), at most
        // camera_rig::max_screen_drop below the centre.
        const float h = float(std::max(height, 1));
        const float top = npc_window.place.y, bottom = top + float(npc_window.height());
        const bool over_middle = top < h * 0.55f && bottom > h * 0.4f;
        const float band_top = 1 - 2 * (bottom + 8) / h, band_bottom = 1 - 2 * (h - 60) / h;
        // Worked out again only when the pose or the window changes.
        const std::array<float, 10> key{float(npc_id), in.hero[0], in.hero[2], (*in.dialog_npc)[0],
                                        (*in.dialog_npc)[2], in.yaw, in.pitch, in.distance, settings.fov,
                                        over_middle ? bottom : -1};
        if (!close_up_sight.valid || close_up_sight.key != key) {
            // A first drop at doc 27's pitch, the pitch from which both stay
            // in sight (line_of_sight.hpp), then the drop again at that pitch.
            const auto& sight = world.renderer->line_of_sight();
            if (over_middle) in.screen_drop = camera_rig::fit_drop(settings, in, std::min(in.pitch, camera_rig::dialog_pitch), band_top, band_bottom);
            const float pitch = camera_rig::clear_close_up_pitch(settings, in, [&](Vec3 a, Vec3 b) { return sight.blocked(a, b); });
            const float drop = over_middle ? camera_rig::fit_drop(settings, in, pitch, band_top, band_bottom) : 0;
            close_up_sight = {key, true, pitch, drop};
        }
        in.screen_drop = close_up_sight.drop;
        in.dialog_pitch = close_up_sight.pitch;
        targets = camera_rig::sight_targets(settings, in);
    } else {
        close_up_sight.valid = false;
    }
    const double now = double(SDL_GetTicks());
    const auto pose = dt_ms < 0 ? camera_rig.pose(settings, in, now) : camera_rig.step(settings, in, dt_ms, now);
    camera_target = pose.aim;
    // The fade keeps the last pair while the close-up eases back.
    if (!targets.empty()) close_up_targets = std::move(targets);
    else if (!camera_rig.close_up()) close_up_targets.clear();
    if (settings.smooth) {
        // Camera.js processQuake as in begin_frame (the classic aim has it already).
        camera_target[0] += quake * camera.view[0];
        camera_target[2] += quake * camera.view[8];
    }
    camera.update(camera_target, width, height, pose.pitch, pose.distance, pose.fov);
}

Vec3 ClientApp::view_focus() const {
    return {float(hero.x), world.map->altitude.height_at(hero.x, hero.z).value_or(0), float(hero.z)};
}

} // namespace client

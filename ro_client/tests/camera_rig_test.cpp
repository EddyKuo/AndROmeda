// hd2d: the HD-2D camera (world/camera_rig.hpp) without GL: damping that
// does not depend on the frame rate, snapping on a map change and a warp,
// the dialog close-up and its hand-back, hit shake and the field of view.

#include "world/camera_rig.hpp"

#include <algorithm>
#include <cmath>
#include <cstdio>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        ++failures;
        std::fprintf(stderr, "FAIL: %s\n", what);
    }
}

bool near(float a, float b, float eps = 1e-3f) { return std::fabs(a - b) <= eps; }

using namespace camera_rig;

Input at(float x, float z, std::uint32_t map = 1) {
    Input in;
    in.hero = {x, 0, z};
    in.classic_aim = {x, 0, z};
    in.map = map;
    return in;
}

} // namespace

int main() {
    check(approach(0, 85) == 0, "no time, no movement");
    check(approach(10, 0) == 1, "tau 0 is an instant lock");
    check(near(approach(85, 85), 1 - std::exp(-1.0f)), "one tau covers 1 - 1/e");

    Settings smooth;
    smooth.smooth = true;
    {
        // The same 100 ms in one step or in ten steps ends at the same place.
        Rig one, ten;
        one.step(smooth, at(0, 0), 16, 0);
        ten.step(smooth, at(0, 0), 16, 0);
        const auto a = one.step(smooth, at(30, 0), 100, 100);
        Pose b;
        for (int i = 0; i < 10; ++i) b = ten.step(smooth, at(30, 0), 10, 10.0 * i);
        check(near(a.aim[0], b.aim[0], 1e-3f), "damping does not depend on the frame rate");
        check(a.aim[0] > 0 && a.aim[0] < 30, "the aim is between where it was and the hero");
        check(near(a.aim[0], 30 * approach(100, tau_follow_ms), 1e-3f), "the aim covers 1 - exp(-dt / tau)");
        for (int i = 0; i < 200; ++i) b = ten.step(smooth, at(30, 0), 10, 0);
        check(near(b.aim[0], 30, 1e-2f), "the aim reaches the hero");
    }
    {
        Rig rig;
        const auto first = rig.step(smooth, at(100, 100), 16, 0);
        check(near(first.aim[0], 100) && near(first.aim[2], 100), "the first frame snaps (no flight from 0, 0)");
        const auto other_map = rig.step(smooth, at(10, 10, 2), 16, 16);
        check(near(other_map.aim[0], 10) && near(other_map.aim[2], 10), "a new map snaps");
        const auto warp = rig.step(smooth, at(10 + 9 * 5, 10, 2), 16, 32);
        check(near(warp.aim[0], 55), "a jump over 8 cells snaps (a warp on the same map)");
        const auto walk = rig.step(smooth, at(55 + 5, 10, 2), 16, 48);
        check(walk.aim[0] > 55 && walk.aim[0] < 60, "a one-cell step is followed smoothly");
    }
    {
        // Classic settings: the classic aim, the user's lens, 15 degrees.
        Rig rig;
        Settings classic_settings;
        check(classic(classic_settings), "the defaults are the classic camera");
        auto in = at(30, 40);
        in.classic_aim = {29, 0, 41};
        const auto p = rig.step(classic_settings, in, 16, 0);
        check(near(p.aim[0], 29) && near(p.aim[2], 41), "without smooth the classic follow's aim is used");
        check(p.distance == in.distance && p.pitch == in.pitch && p.fov == classic_fov, "the user's lens unchanged");
    }
    {
        // Field of view: eased, clamped, framing kept.
        check(framed_distance(400, classic_fov) == 400, "15 degrees keeps the distance");
        const float d = framed_distance(400, 24);
        check(near(d * std::tan(12.0f * 3.14159265f / 180), 400 * std::tan(7.5f * 3.14159265f / 180), 1e-2f),
              "a wider view comes closer so the hero keeps its size");
        Settings wide;
        wide.fov = 60;
        Rig rig;
        const auto p = rig.step(wide, at(0, 0), 16, 0);
        check(p.fov == max_fov, "the view is clamped to 30 degrees");
        wide.fov = 24;
        const auto q = rig.step(wide, at(0, 0), 16, 16);
        check(q.fov < max_fov && q.fov > 24, "a change of view is eased");
    }
    {
        // Dialog close-up and hand-back.
        Settings dialog;
        dialog.dialog = true;
        Rig rig;
        auto in = at(0, 0);
        in.pitch = 55, in.distance = 500;
        rig.step(dialog, in, 16, 0);
        auto talking = in;
        talking.dialog_npc = Vec3{20, 0, 0};
        Pose p;
        for (int i = 0; i < 200; ++i) p = rig.step(dialog, talking, 10, 0);
        check(near(p.aim[0], 10, 1e-2f) && near(p.aim[1], dialog_lift, 1e-2f), "the aim moves between hero and NPC");
        check(near(p.distance, dialog_distance, 0.1f) && near(p.pitch, dialog_pitch, 0.05f), "the lens closes in");
        check(rig.close_up(), "close-up reported");
        for (int i = 0; i < 300; ++i) p = rig.step(dialog, in, 10, 0);
        check(near(p.distance, 500, 0.1f) && near(p.pitch, 55, 0.05f) && near(p.aim[0], 0, 1e-2f),
              "after the dialog the user's distance and pitch come back");
        check(!rig.close_up(), "close-up over");

        // A user already closer and lower is not pulled out.
        auto close_user = talking;
        close_user.distance = 200, close_user.pitch = 30;
        Rig near_rig;
        near_rig.step(dialog, close_user, 16, 0);
        for (int i = 0; i < 100; ++i) p = near_rig.step(dialog, close_user, 10, 0);
        check(near(p.distance, 200) && near(p.pitch, 30), "never further or steeper than the user's own");

        // The user zooms during the dialog: the lens is theirs.
        Rig user_rig;
        user_rig.step(dialog, in, 16, 0);
        for (int i = 0; i < 50; ++i) p = user_rig.step(dialog, talking, 10, 0);
        auto zoomed = talking;
        zoomed.distance = 600;
        for (int i = 0; i < 300; ++i) p = user_rig.step(dialog, zoomed, 10, 0);
        check(near(p.distance, 600, 0.1f) && near(p.pitch, 55, 0.05f), "a wheel or tilt during the dialog wins");
        check(near(p.aim[0], 10, 1e-2f), "the aim still frames both");

        // An NPC far away is not framed.
        auto far_npc = in;
        far_npc.dialog_npc = Vec3{dialog_max_cells * 5 + 10, 0, 0};
        Rig far_rig;
        far_rig.step(dialog, in, 16, 0);
        for (int i = 0; i < 50; ++i) p = far_rig.step(dialog, far_npc, 10, 0);
        check(near(p.distance, 500) && near(p.aim[0], 0), "no close-up for an NPC out of range");

        // Dialog option off: nothing.
        Rig off_rig;
        off_rig.step(Settings{}, in, 16, 0);
        p = off_rig.step(Settings{}, talking, 1000, 0);
        check(near(p.distance, 500) && near(p.aim[0], 0), "dialog option off: no close-up");
    }
    {
        // hd2d phase 2: the pair framed below the dialog window.
        check(drop_shift(0, 34, 160, 24) == 0, "no drop, no shift");
        for (float drop : {0.1f, 0.3f, 0.5f}) {
            const float p = 34, d = 160, fov = 24;
            const float s = drop_shift(drop, p, d, fov);
            // The old aim, s behind the new one along the ground, seen from
            // the eye d from the new aim: its NDC height.
            const float pr = p * 3.14159265f / 180, t = std::tan(fov / 2 * 3.14159265f / 180);
            const float up = -s * std::sin(pr), depth = d - s * std::cos(pr);
            check(near(up / (depth * t), -drop, 1e-4f), "drop_shift puts the old aim drop NDC below the centre");
        }
        check(drop_shift(2, 34, 160, 24) == drop_shift(max_screen_drop, 34, 160, 24), "the drop is capped");
        Settings dialog;
        dialog.dialog = true;
        auto in = at(0, 0);
        in.pitch = 50, in.distance = 400, in.yaw = 0;
        in.dialog_npc = Vec3{0, 0, 25}; // 5 cells north, the camera looks north (yaw 0)
        Rig rig;
        rig.step(dialog, in, 16, 0);
        auto dropped = in;
        dropped.screen_drop = 0.3f;
        Pose a, b;
        Rig plain, low;
        for (int i = 0; i < 300; ++i) a = plain.step(dialog, in, 10, 0), b = low.step(dialog, dropped, 10, 0);
        check(near(b.aim[0], a.aim[0], 1e-3f) && b.aim[2] > a.aim[2] + 1, "the drop moves the aim forward (north at yaw 0)");
        check(near(b.aim[2] - a.aim[2], drop_shift(0.3f, dialog_pitch, dialog_distance, classic_fov), 1e-2f),
              "by drop_shift at the close-up lens");

        // screen_y: the old aim (middle of the pair, lifted) shows drop below the centre.
        const Vec3 middle{0, dialog_lift, 12.5f};
        check(near(screen_y(dialog, in, 40, middle), 0, 1e-4f), "without a drop the aim is the screen centre");
        auto low_in = in;
        low_in.screen_drop = 0.3f;
        check(near(screen_y(dialog, low_in, 40, middle), -0.3f, 1e-3f), "with a drop it is that far below");
        check(screen_y(dialog, in, 40, {0, 0, 25}) > screen_y(dialog, in, 40, {0, 0, 0}), "the NPC further north is higher");
        // fit_drop centres the pair's span in the band.
        const float band_top = -0.05f, band_bottom = -0.65f;
        auto fitted = in;
        fitted.screen_drop = fit_drop(dialog, in, 40, band_top, band_bottom);
        float top = -9, bottom = 9;
        for (const auto& t : sight_targets(dialog, in)) {
            const float v = screen_y(dialog, fitted, 40, t);
            top = std::max(top, v), bottom = std::min(bottom, v);
        }
        check(fitted.screen_drop > 0 && near((top + bottom) / 2, (band_top + band_bottom) / 2, 0.02f),
              "fit_drop centres the pair in the band");
        check(fit_drop(dialog, in, 40, 1.2f, -0.6f) == 0, "a band above the pair needs no drop (never raised)");
        check(fit_drop(dialog, in, 40, -0.5f, -1.5f) == max_screen_drop, "the drop is capped");

        // Sight targets: shins and heads of both.
        const auto targets = sight_targets(dialog, in);
        check(targets.size() == 4 && near(targets[1][1], sight_high) && near(targets[2][2], 25),
              "hero and NPC, low and high");
        check(sight_targets(Settings{}, in).empty(), "no targets with the option off");

        // The eye of the settled close-up matches the pose's aim and lens.
        const Vec3 eye = close_up_eye(dialog, in, 40);
        const float dx = a.aim[0] - eye[0], dy = a.aim[1] - eye[1], dz = a.aim[2] - eye[2];
        check(near(std::sqrt(dx * dx + dy * dy + dz * dz), dialog_distance, 1e-2f), "the eye is the close-up distance away");
        check(near(std::atan2(dy, std::sqrt(dx * dx + dz * dz)) * 180 / 3.14159265f, -40, 1e-2f), "at the pitch asked");

        // clear_close_up_pitch: nothing in the way keeps doc 27's 34.
        const auto never = [](Vec3, Vec3) { return false; };
        check(clear_close_up_pitch(dialog, in, never) == dialog_pitch, "a clear view takes the lowest pitch");
        // A wall south of the hero, 0..h high: blocks the eye below some pitch.
        const auto wall = [](float h) {
            return [h](Vec3 a2, Vec3 b2) {
                // the plane z = -20 between x -50..50, y 0..h
                if ((a2[2] + 20) * (b2[2] + 20) > 0) return false;
                const float t = (-20 - a2[2]) / (b2[2] - a2[2]);
                const float y = a2[1] + (b2[1] - a2[1]) * t;
                return y >= 0 && y <= h;
            };
        };
        const float lifted = clear_close_up_pitch(dialog, in, wall(20));
        check(lifted > dialog_pitch && lifted < in.pitch, "a wall in the way raises the pitch until both are seen");
        const Vec3 e = close_up_eye(dialog, in, lifted);
        check(!wall(20)(e, {0, sight_low, 0}), "from the picked pitch the hero's shins are seen");
        const auto always = [](Vec3, Vec3) { return true; };
        check(clear_close_up_pitch(dialog, in, always) == in.pitch, "blocked at every lower pitch: the user's own");
        auto steep_user = in;
        steep_user.pitch = 30;
        check(clear_close_up_pitch(dialog, steep_user, always) == 30, "a user lower than 34 keeps theirs");
        // The picked pitch is what the pose eases to.
        auto picked = in;
        picked.dialog_pitch = 42.0f;
        Rig pick_rig;
        for (int i = 0; i < 300; ++i) a = pick_rig.step(dialog, picked, 10, 0);
        check(near(a.pitch, 42, 0.05f), "the close-up eases to the picked pitch");
    }
    {
        // Shake: trauma decays at 3 a second, amplitude trauma^2.
        Settings shake;
        shake.shake = true;
        Rig rig;
        rig.step(shake, at(0, 0), 16, 0);
        rig.add_trauma(0.6f);
        check(near(rig.trauma(), 0.6f), "trauma added");
        rig.step(shake, at(0, 0), 100, 100);
        check(near(rig.trauma(), 0.3f), "trauma decays 3 a second");
        float biggest = 0;
        for (int i = 0; i < 100; ++i) {
            const auto p = rig.pose(shake, at(0, 0), 1000.0 + i * 3.7);
            biggest = std::max(biggest, std::fabs(p.aim[0]));
        }
        check(biggest > 0 && biggest <= shake_units * 0.09f + 1e-4f, "the shake is at most shake_units * trauma^2");
        rig.step(shake, at(0, 0), 1000, 2000);
        check(rig.trauma() == 0, "trauma runs out");
        rig.add_trauma(5);
        check(rig.trauma() == 1, "trauma at most 1");
        Rig quiet;
        quiet.step(Settings{}, at(0, 0), 16, 0);
        quiet.add_trauma(1);
        quiet.step(Settings{}, at(0, 0), 16, 16);
        check(quiet.trauma() == 0, "shake option off: no trauma kept");
    }
    if (failures) {
        std::fprintf(stderr, "%d failure(s)\n", failures);
        return 1;
    }
    std::puts("camera_rig ok");
    return 0;
}

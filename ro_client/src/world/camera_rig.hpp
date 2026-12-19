#pragma once
// hd2d (docs/9-archive/91-plans/916-hd2d-camera-and-postprocess.md §2.6): the optional
// HD-2D camera on top of the classic one. Without GL so it can be tested
// (ro_client/tests/camera_rig_test.cpp).
//
// - Smooth follow: the aim moves towards the hero by 1 - exp(-dt / tau)
//   each frame, the same total for any frame rate (the classic follow,
//   mouse_walk.hpp CameraFollow, moves min(dt * 0.006, 1), Camera.js, which
//   depends on the frame rate). It snaps on a map change and on a jump of
//   more than snap_cells in one frame (a warp on the same map).
// - Dialog close-up: while an NPC dialog is open the aim moves to the middle
//   of the hero and the NPC, the distance and the pitch ease down to
//   dialog_distance / dialog_pitch (never further than the user's own), and
//   back when it closes. The user's yaw, pitch and distance are never
//   written: the close-up is only the pose drawn. When the user zooms or
//   tilts while the dialog is open the close-up lets go of distance and
//   pitch until the next dialog.
//   The close-up also moves the pair below the dialog window (screen_drop)
//   and, when lowering the pitch would put a map model between the eye and
//   the hero or the NPC, takes the lowest pitch from which both are in
//   sight, or the user's own (clear_close_up_pitch; 311-hd2d.md §3.2).
// - Hit shake: trauma 0..1 added on a hit, decaying trauma_decay a second;
//   the aim moves up to shake_units * trauma^2 (doc 27 §2.6 item 3).
// - Field of view: eased to the set value; the distance is scaled by
//   tan(15/2) / tan(fov/2) so the hero keeps the same size on screen and
//   only the perspective changes (this client's own choice, 推論: without
//   it a wider view shows far past the server's view range).
//
// Every number not from doc 27 is marked 推論 where it is set.

#include "render/math.hpp"

#include <cstdint>
#include <functional>
#include <vector>
#include <optional>

namespace camera_rig {

inline constexpr float classic_fov = 15;   // world.hpp vertical_fov
inline constexpr float min_fov = 15, max_fov = 30;
inline constexpr double tau_follow_ms = 85;  // doc 27 §2.6 item 1
inline constexpr double tau_lens_ms = 130;   // doc 27 §2.6 item 1
inline constexpr float dialog_distance = 260; // doc 27 §2.6 item 2
inline constexpr float dialog_pitch = 34;     // doc 27 §2.6 item 2
inline constexpr float dialog_lift = 3.5f;    // doc 27 §2.6 item 2: + (0, 3.5, 0)
inline constexpr float trauma_decay = 3.0f;   // doc 27 §2.6 item 3: per second
inline constexpr float shake_units = 1.2f;    // doc 27 §2.6 item 3
// Trauma added by a hit on the hero and by the hero's own critical (doc 27
// §2.6 item 3 said 0.35 for a critical). The shake is shake_units * t^2:
// at the preset's framing one world unit is about 7.6 px of 800, so doc
// 27's 0.35 moved 1.1 px and phase one's 0.25 for a hit 0.6 px, too small
// to see (推論 from that arithmetic, 311-hd2d.md §4.9).
inline constexpr float hit_trauma = 0.4f, critical_trauma = 0.55f;
inline constexpr float snap_cells = 8;        // 推論: a 250 ms hitch at the fastest walk is about 6 cells
// 推論: a NPC further than this from the hero is not framed (a dialog
// opened by a script far away, or an NPC that left the view).
inline constexpr float dialog_max_cells = 15;
// 推論: the heights kept in sight above a unit's feet in the close-up: the
// shins and the head of a standing sprite (about 90 to 110 px tall at
// world.hpp sprite_scale, 1/7 unit a pixel, so 13 to 16 units).
inline constexpr float sight_low = 4, sight_high = 12;
// 推論: the line of sight stops this short of each point, so a model the
// unit stands on or against does not count.
inline constexpr float sight_margin = 1.5f;
// 推論: each point is also tried this far to either side (across the view),
// about half a standing sprite's width (40 px at 1/7 unit a pixel), so a
// thin post right in front of a unit counts.
inline constexpr float sight_side = 3;
inline constexpr float pitch_step = 2; // degrees between the pitches tried
inline constexpr float max_screen_drop = 0.5f; // NDC

struct Settings {
    bool smooth = false; // exponential follow instead of the classic one
    bool dialog = false; // NPC dialog close-up
    bool shake = false;  // hit shake
    float fov = classic_fov;
};

struct Input {
    Vec3 hero{};          // the hero's feet
    Vec3 classic_aim{};   // what the classic follow (CameraFollow) gives this frame
    std::uint32_t map = 0; // changes when the map does
    float pitch = 50, distance = 400; // the user's camera (Camera::pitch / distance)
    std::optional<Vec3> dialog_npc;   // the NPC's feet while a dialog with it is open
    float cell = 5;                   // world units per cell
    float yaw = 0;                    // the user's yaw (Camera::yaw), degrees
    // How far below the screen centre (NDC, 0..max_screen_drop) the middle
    // of the pair goes, to keep it under the dialog window.
    float screen_drop = 0;
    // The close-up pitch picked by clear_close_up_pitch (none: dialog_pitch).
    std::optional<float> dialog_pitch;
};

struct Pose {
    Vec3 aim{};
    float pitch = 50, distance = 400, fov = classic_fov;
};

// 1 - exp(-dt / tau): the share of the way covered in dt (1 when tau <= 0).
[[nodiscard]] float approach(double dt_ms, double tau_ms);
// The distance that keeps the hero's size at `fov` what `distance` gives at
// classic_fov.
[[nodiscard]] float framed_distance(float distance, float fov);
// How far to move the aim forward (along the ground, away from the eye) so
// the old aim shows `drop` NDC below the centre, for a camera at `pitch`
// degrees, `distance` from the aim, `fov` degrees high. Moving the aim by s
// puts the old aim s*sin(p) below it and s*cos(p) nearer the eye:
// drop = s sin p / ((d - s cos p) tan(fov/2)).
[[nodiscard]] float drop_shift(float drop, float pitch, float distance, float fov);
// The eye of the settled close-up at `pitch` (world.hpp Camera::update).
[[nodiscard]] Vec3 close_up_eye(const Settings& s, const Input& in, float pitch);
// Where `point` shows on screen (NDC y, +1 the top) in the settled
// close-up at `pitch` with in.screen_drop.
[[nodiscard]] float screen_y(const Settings& s, const Input& in, float pitch, Vec3 point);
// The drop (0..max_screen_drop) that puts the middle of the sight targets'
// screen span at the middle of the band from NDC `band_top` down to
// `band_bottom`, at `pitch` (in.screen_drop is ignored).
[[nodiscard]] float fit_drop(const Settings& s, const Input& in, float pitch, float band_top, float band_bottom);
// The points the close-up keeps in sight: the hero's and the NPC's shins
// and heads (none without a dialog NPC in range).
[[nodiscard]] std::vector<Vec3> sight_targets(const Settings& s, const Input& in);
// The lowest pitch from dialog_pitch up to the user's, in pitch_step steps,
// from which no target is blocked (blocked(eye, point) is a line of sight
// test, line_of_sight.hpp); the user's pitch when every lower one is.
using Blocked = std::function<bool(Vec3 from, Vec3 to)>;
[[nodiscard]] float clear_close_up_pitch(const Settings& s, const Input& in, const Blocked& blocked);
[[nodiscard]] inline bool classic(const Settings& s) {
    return !s.smooth && !s.dialog && !s.shake && s.fov == classic_fov;
}

class Rig {
public:
    // Moves by dt_ms and returns the pose to draw.
    Pose step(const Settings& s, const Input& in, double dt_ms, double now_ms);
    // The pose without moving (before the first step: snapped to the input).
    [[nodiscard]] Pose pose(const Settings& s, const Input& in, double now_ms) const;
    void snap() { has_ = false; }
    void add_trauma(float amount);
    [[nodiscard]] float trauma() const { return trauma_; }
    [[nodiscard]] bool close_up() const { return dialog_weight_ > 0.001f; }

private:
    [[nodiscard]] Vec3 shake(const Settings& s, double now_ms) const;
    bool has_ = false;
    std::uint32_t map_ = 0;
    Vec3 follow_{}, last_hero_{};
    Vec3 dialog_offset_{};      // eased offset of the aim towards the dialog middle
    float dialog_weight_ = 0;   // eased 0..1: how much of the close-up lens is on
    float fov_ = classic_fov;
    // The user's pitch and distance when the dialog opened; a change while it
    // is open hands the lens back.
    bool in_dialog_ = false, user_moved_ = false;
    float dialog_user_pitch_ = 0, dialog_user_distance_ = 0;
    float trauma_ = 0;
};

} // namespace camera_rig

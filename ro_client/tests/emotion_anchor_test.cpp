// Emotion bubble anchor (world/emotion_anchor.hpp): 100 sprite px over the
// feet along camera up, scaling with the zoom like the body sprite.

#include "world/emotion_anchor.hpp"

#include <cmath>
#include <cstdio>
#include <numbers>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        ++failures;
        std::fprintf(stderr, "FAIL: %s\n", what);
    }
}

bool near(float a, float b, float tolerance = 0.01f) { return std::fabs(a - b) <= tolerance; }

constexpr float sprite_scale = 5.0f / 35; // world/world.hpp: cell_size / 35
constexpr int width = 1024, height = 768;

// The same matrices as client::Camera::update (world/world.hpp), without its GL headers.
struct View {
    Mat4 view, projection;
};
View camera(Vec3 target, float yaw_deg, float pitch_deg, float distance) {
    const float y = yaw_deg * std::numbers::pi_v<float> / 180, p = pitch_deg * std::numbers::pi_v<float> / 180;
    const Vec3 forward{std::sin(y) * std::cos(p), -std::sin(p), std::cos(y) * std::cos(p)};
    const Vec3 eye{target[0] - forward[0] * distance, target[1] - forward[1] * distance, target[2] - forward[2] * distance};
    const Mat4 mirror{1, 0, 0, 0, 0, 1, 0, 0, 0, 0, -1, 0, 0, 0, 0, 1};
    return {look_at({eye[0], eye[1], -eye[2]}, {target[0], target[1], -target[2]}, {0, 1, 0}) * mirror,
            perspective(15 * std::numbers::pi_v<float> / 180, float(width) / float(height), 10, 5000)};
}

} // namespace

int main() {
    using client::emotion_anchor::lift_px;
    using client::emotion_anchor::screen_over_feet;
    const Vec3 feet{500, 0, 500};

    // EntityAttachments.js head: true -> 100 px.
    check(lift_px == 100, "the anchor is 100 sprite px over the feet");

    // Names over the head: the bubble clears them, a higher one stays.
    using client::emotion_anchor::above_labels;
    using client::emotion_anchor::below_anchor;
    check(above_labels(300, 280) == 280 - below_anchor, "a bubble over the name moves above it");
    check(above_labels(200, 280) == 200, "a bubble already above the name stays");
    check(above_labels(272, 280) == 272, "a bubble just clearing the name stays");

    for (const float pitch : {30.f, 45.f, 60.f}) {
        const auto cam = camera(feet, 0, pitch, 300);
        const auto at_feet = screen_over_feet(cam.view, cam.projection, feet, 0, width, height);
        const auto spot = screen_over_feet(cam.view, cam.projection, feet, lift_px * sprite_scale, width, height);
        check(at_feet && spot, "both points are in front of the camera");
        if (!at_feet || !spot) continue;
        // The camera looks at the feet: they are the middle of the screen.
        check(near((*at_feet)[0], width / 2.f) && near((*at_feet)[1], height / 2.f), "feet in the middle");
        // Straight up the screen, whatever the pitch (the lift is along camera up).
        check(near((*spot)[0], (*at_feet)[0]), "the bubble is not pushed left or right");
        check((*spot)[1] < (*at_feet)[1], "the bubble is over the feet");
        // A body sprite whose top is 80 px over the feet (render_labels lifts
        // the name the same way by origin_y): the bubble is 20 px higher.
        const auto top = screen_over_feet(cam.view, cam.projection, feet, 80 * sprite_scale, width, height);
        const float body = (*at_feet)[1] - (*top)[1], lifted = (*at_feet)[1] - (*spot)[1];
        check(near(lifted / body, 100.f / 80.f, 0.001f), "bubble height keeps the sprite's proportions");
    }

    // Twice as far: half as many screen pixels, like the sprites.
    {
        const auto close = camera(feet, 0, 45, 200), far = camera(feet, 0, 45, 400);
        const auto a0 = screen_over_feet(close.view, close.projection, feet, 0, width, height);
        const auto a1 = screen_over_feet(close.view, close.projection, feet, lift_px * sprite_scale, width, height);
        const auto b0 = screen_over_feet(far.view, far.projection, feet, 0, width, height);
        const auto b1 = screen_over_feet(far.view, far.projection, feet, lift_px * sprite_scale, width, height);
        const float near_px = (*a0)[1] - (*a1)[1], far_px = (*b0)[1] - (*b1)[1];
        check(near(near_px / far_px, 2.f, 0.01f), "the lift follows the zoom");
    }

    // A unit off to the side keeps its own x.
    {
        const auto cam = camera(feet, 30, 45, 300);
        const Vec3 side{530, 0, 490};
        const auto f = screen_over_feet(cam.view, cam.projection, side, 0, width, height);
        const auto s = screen_over_feet(cam.view, cam.projection, side, lift_px * sprite_scale, width, height);
        check(f && s && std::fabs((*s)[0] - (*f)[0]) < 1.5f, "off-centre unit: bubble over its own feet");
    }

    // Behind the camera: nothing to draw.
    {
        const auto cam = camera(feet, 0, 45, 300);
        check(!screen_over_feet(cam.view, cam.projection, {500, 0, -2000}, 0, width, height), "behind the camera");
    }

    if (failures) return 1;
    std::puts("emotion_anchor_test: ok");
    return 0;
}

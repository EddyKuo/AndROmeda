// effect_row_fields: EffectTable row fields checked against roBrowserLegacy
// src/Renderer/Effects/TwoDEffect.js (twoDAlpha, twoDPulse),
// src/Renderer/Effects/Cylinder.js and src/Renderer/Entity/EntityAttachments.js.
#include "effects/effect_row_fields.hpp"

#include <cmath>
#include <cstdio>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
bool near(double a, double b) { return std::abs(a - b) < 1e-4; }
} // namespace

int main() {
    std::mt19937 random{1};
    // EF_FIRSTAID (309): alpha 0 -> 80/255 over 20 ticks, held to tick 100,
    // 0 at tick 180; size pulses +-5 %, 3 degrees a tick.
    ro::EffectRow aid;
    aid.two_d = aid.three_d = true;
    aid.numbers = {{"fadeInMs", 20 * 1000.0 / 60}, {"fadeOutStartMs", 100 * 1000.0 / 60},
                   {"sizePulseAmount", 0.05}, {"sizePulseDegPerTick", 3}};
    const float top = 80.0f / 255;
    const double whole = 3000;
    check(near(*effect_fields::two_d_alpha(aid, 0, whole, top), 0), "fade in starts at 0");
    check(near(*effect_fields::two_d_alpha(aid, 10 * 1000.0 / 60, whole, top), top / 2), "half way in");
    check(near(*effect_fields::two_d_alpha(aid, 50 * 1000.0 / 60, whole, top), top), "held");
    check(near(*effect_fields::two_d_alpha(aid, 140 * 1000.0 / 60, whole, top), top / 2), "half way out");
    effect_fields::Instance instance;
    effect_fields::start(instance, aid, std::nullopt, random);
    check(instance.pulse_phase >= 0 && instance.pulse_phase <= 359, "pulse phase 0..359");
    instance.pulse_phase = 0;
    check(near(effect_fields::two_d_pulse(aid, instance, 30 * 1000.0 / 60), 1.05), "pulse top at 90 degrees");
    ro::EffectRow plain;
    check(!effect_fields::two_d_alpha(plain, 0, whole, 1), "no ms fades: caller's quarters");
    check(effect_fields::two_d_pulse(plain, instance, 500) == 1, "no pulse");

    // Kyrie Eleison (336): rotateWithSource, angleY 112.5 + 180 + direction * -45.
    ro::EffectRow kyrie;
    kyrie.cylinder = kyrie.attached = true;
    kyrie.cylinder_shape.angle = {0, 112.5f, 0};
    kyrie.numbers = {{"rotateWithSource", 1}};
    effect_fields::Instance facing;
    effect_fields::start(facing, kyrie, 2, random);
    check(near(effect_fields::cylinder_angles(kyrie, facing)[1], 112.5 + 180 - 90), "rotateWithSource");

    // Bash (16): angleZRandom 360 -> a whole degree 0..359; fixedPerspective.
    ro::EffectRow bash;
    bash.cylinder = true;
    bash.cylinder_shape.angle = {-90, 0, 0};
    bash.cylinder_shape.pos = {0, 0, 1.5f};
    bash.numbers = {{"angleZRandom", 360}, {"fixedPerspective", 1}};
    effect_fields::Instance spin;
    effect_fields::start(spin, bash, std::nullopt, random);
    const float z = effect_fields::cylinder_angles(bash, spin)[2];
    check(z >= 0 && z < 360 && z == std::floor(z), "angleZRandom whole degrees");
    const auto turn = effect_fields::cylinder_camera(bash, 50, 0);
    check(turn.active && turn.pitch && near(*turn.pitch, 50), "fixedPerspective pitch");
    // posZ 1.5 * cos(50 deg); posX / posY 0 so no turn on the ground.
    check(near(turn.offset[2], 1.5 * std::cos(50 * 3.14159265358979 / 180)), "posZ with the pitch");
    check(near(turn.offset[0], 0) && near(turn.offset[1], 0), "no ground offset");
    check(!effect_fields::cylinder_camera(kyrie, 50, 0).active, "no camera turn");

    // Blessing (42): frame 0, delayFrame 30.
    ro::EffectRow blessing;
    blessing.sprite = true;
    blessing.numbers = {{"frame", 0}, {"delayFrame", 30}, {"stackable", 1}};
    const auto play = effect_fields::sprite_play(blessing, 96);
    check(play.action == 0 && near(play.frame_ms, 30) && !play.stop_at_end, "delayFrame");
    ro::EffectRow confine;
    confine.sprite = true;
    confine.numbers = {{"stopAtEnd", 1}};
    const auto hold = effect_fields::sprite_play(confine, 72);
    check(near(hold.frame_ms, 72) && hold.stop_at_end, "stopAtEnd, action delay");
    check(near(effect_fields::sprite_play(confine, 0).frame_ms, 100), "no delay -> 100 ms");

    if (failures == 0) std::puts("effect_row_fields: all passed");
    return failures == 0 ? 0 : 1;
}

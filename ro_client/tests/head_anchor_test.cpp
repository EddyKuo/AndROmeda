// float57: a dying unit's labels, damage numbers and emotion keep the height
// it had alive (world/head_anchor.hpp), and a normal attack's number and the
// death it causes wait for the hit (world/hit_timing.hpp).

#include "world/emotion_anchor.hpp"
#include "world/head_anchor.hpp"
#include "world/hit_timing.hpp"

#include <cstdio>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        ++failures;
        std::fprintf(stderr, "FAIL: %s\n", what);
    }
}

// poring.act action 4 (die), direction 0: the top of each frame over the
// feet in sprite px (twRO data.grf, the top of each frame's layers); stand frames are 30 px.
constexpr int poring_die[] = {29, 40, 42, 44, 47, 53, 64, 76, 87, 99, 111, 122, 134, 145, 157, 168, 180};

// The screen y a label hangs from, as render_labels() turns heights[i]
// into heads[id] (feet_y on screen minus the height, at 1 screen px a
// sprite px for this check), and the emotion's anchor pushed over it
// (emotion_anchor::above_labels with the name and HP bar 20 px tall).
float head_y(float feet_y, int height) { return feet_y - float(height); }
float emotion_y(float feet_y, int height) {
    return client::emotion_anchor::above_labels(feet_y - client::emotion_anchor::lift_px, head_y(feet_y, height) - 20);
}

} // namespace

int main() {
    using client::head_anchor::Held;
    constexpr std::uint32_t poring = 110000123;
    constexpr float feet = 500;

    {
        // Alive: the anchor follows the frame drawn (as before).
        Held held;
        check(held.height(poring, 30, false) == 30, "alive: frame top");
        check(held.height(poring, 28, false) == 28, "alive: next frame top");
        // Dies: every DIE frame keeps the last height drawn alive.
        const float number_before = head_y(feet, 28), emotion_before = emotion_y(feet, 28);
        for (const int top : poring_die) {
            const int h = held.height(poring, top, true);
            check(h == 28, "dead: held height");
            check(head_y(feet, h) == number_before, "dead: damage number does not rise with the DIE frames");
            check(emotion_y(feet, h) == emotion_before, "dead: emotion does not rise with the DIE frames");
        }
        // What the old anchor did: the last DIE frame put both 152 px higher.
        check(head_y(feet, poring_die[16]) < number_before - 150, "old anchor climbed with the death");
        // Revived / respawned under the same ID: follows the frame again.
        check(held.height(poring, 31, false) == 31, "alive again: frame top");
    }
    {
        // A unit first seen dead (a player entering lying down) has nothing
        // held: its own frame. Unit 0 (items, offline) is never held.
        Held held;
        check(held.height(7, 12, true) == 12, "first seen dead: own frame");
        check(held.height(0, 40, false) == 40 && held.height(0, 90, true) == 90, "unit 0 not held");
    }
    {
        // sweep forgets units not drawn since the last sweep.
        Held held;
        held.height(1, 30, false);
        held.height(2, 30, false);
        held.sweep();
        held.height(1, 30, true);
        held.sweep();
        check(held.size() == 1, "sweep drops unit 2");
        held.sweep();
        check(held.size() == 0, "sweep drops unit 1");
    }
    {
        using namespace client::hit_timing;
        // attackMT: the packet's, 432 without one, at most 864.
        check(attack_mt(500) == 500 && attack_mt(0) == 432 && attack_mt(2000) == 864, "attackMT cap and default");
        // A melee number waits for the hit frame (was: at once).
        check(number_delay_ms(500, 0) == 500, "melee number at attackMT");
        check(number_delay_ms(0, 0) == 432, "melee number at the default attackMT");
        check(number_delay_ms(500, 780) == 780, "bow number as the arrow lands");
        // Death: a vanish before the killing hit lands waits for it + 200;
        // after it, at once; players never wait.
        check(death_delay_ms(1000, 1300, false) == 500, "early vanish: hit + 200");
        check(death_delay_ms(1300, 1300, false) == 0, "vanish at the hit: now");
        check(death_delay_ms(1550, 1300, false) == 0, "late vanish (rathena +250): now");
        check(death_delay_ms(1000, 1300, true) == 0, "player: now");
        // The fall never starts before the hit's number does.
        const double packet = 1000, mt = 600;
        const double number_at = packet + number_delay_ms(int(mt), 0);
        for (const double vanish : {1000.0, 1200.0, 1599.0, 1600.0, 1850.0}) {
            const double fall_at = vanish + death_delay_ms(vanish, packet + mt, false);
            check(fall_at >= number_at, "death not before the hit");
        }
    }
    if (failures) {
        std::fprintf(stderr, "%d failure(s)\n", failures);
        return 1;
    }
    std::puts("head_anchor_test: ok");
    return 0;
}

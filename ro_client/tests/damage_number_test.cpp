#include "world/damage_number.hpp"

#include "ro/protocol.hpp"

#include <cmath>
#include <iostream>

using namespace damage_number;

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (ok) return;
    ++failures;
    std::cerr << "FAILED: " << what << '\n';
}
bool near(double a, double b) { return std::abs(a - b) < 0.01; }
double at(double ticks) { return ticks * tick_ms; }
} // namespace

int main() {
    // The values rustnarok-client checks (actor.rs moves_hit_numbers_as_the_game_does).
    const auto start = motion(Kind::hit, 0), top = motion(Kind::hit, at(30)), end = motion(Kind::hit, at(70));
    check(near(start.height, 2.67) && near(top.height, 32.67) && near(end.height, -20.67), "a hit goes up and falls below the feet");
    check(near(start.drift, 2.4) && near(end.drift, 21.07), "it drifts away");
    check(near(start.scale, 5) && near(top.scale, 1.2) && near(motion(Kind::critical, at(30)).scale, 1.3), "five times its size at first");
    check(near(start.alpha, 250.0 / 255) && near(end.alpha, 12.0 / 255), "it fades");
    check(near(life_ms(Kind::hit), 1680), "70 ticks");
    const auto miss = motion(Kind::miss, at(40));
    check(near(miss.height, 33.6) && near(miss.scale, 1) && near(miss.alpha, 130.0 / 255), "a miss rises");
    check(near(motion(Kind::heal, 0).scale, 5) && near(motion(Kind::heal, at(100)).height, 30), "a heal rises slowly");
    check(near(motion(Kind::total, 0).scale, 0.5) && near(motion(Kind::total, at(5)).scale, 3), "a total grows");
    check(near(motion(Kind::total, at(100)).alpha, 170.0 / 255), "and fades late");
    const auto behind = burst(at(10));
    check(near(behind.scale, 1.56) && near(burst(at(20)).scale, 1), "the burst shrinks to its own size");
    check(near(behind.height, motion(Kind::critical, at(10)).height), "on the way of its number");
    check(burst_frame(0, 5) == 0 && burst_frame(at(4), 5) == 2 && burst_frame(at(60), 5) == 4, "its pictures, the last one stays");

    check(drift(0) == std::array<float, 2>{-1, 1} && drift(4) == std::array<float, 2>{1, -1}, "away from where it faces");
    check(digits(1204) == std::vector<int>{1, 2, 0, 4} && digits(1234567).size() == 7, "all digits");
    check(near(digit_middle(0, 1), 0) && near(digit_middle(0, 2), -4.775) && near(digit_middle(1, 2), 4.775), "round the middle");

    namespace p = ro::protocol;
    using List = std::vector<Shown>;
    check(of_swing({p::dmg_normal, 250}) == List{{0, 250, Kind::hit}}, "one hit");
    check(of_swing({p::dmg_critical, 900}) == List{{0, 900, Kind::critical}}, "a critical");
    check(of_swing({p::dmg_multi_hit, 500, 0, 2}) ==
              List{{0, 250, Kind::hit}, {0, 250, Kind::total}, {200, 250, Kind::hit}, {200, 500, Kind::total}},
          "a double attack: each blow and the total");
    check(of_swing({p::dmg_multi_hit, 501, 0, 2}).back().amount == 501, "nothing of the total is lost");
    check(of_swing({p::dmg_multi_hit, 500, 0, 2, 0, true}).size() == 2, "no total over a player");
    check(of_swing({p::dmg_multi_hit_critical, 600, 0, 2})[2].kind == Kind::critical, "every blow of it is critical");
    check(of_swing({p::dmg_normal, 0}) == List{{0, 0, Kind::miss}} && of_swing({p::dmg_critical, 0})[0].kind == Kind::miss, "a miss");
    check(of_swing({p::dmg_lucky_dodge, 0}) == List{{0, 0, Kind::lucky}}, "a lucky dodge");
    check(of_swing({p::dmg_normal, -30000}).empty(), "a hit without a number");
    check(of_swing({p::dmg_normal, 100, 40, 1, 4013}) == List{{0, 100, Kind::hit}, {350, 40, Kind::hit}}, "the left hand's own");
    check(of_swing({p::dmg_normal, 100, 40, 1, 1}).size() == 1, "which a swordman does not show");
    if (failures) return 1;
    std::cout << "damage_number_test passed\n";
    return 0;
}

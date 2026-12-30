// The falcon and the warg beside their owner (world/companion_follow.hpp).
#include "world/companion_follow.hpp"

#include <cmath>
#include <cstdio>

using namespace companion_follow;

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
bool approx(double a, double b, double e = 1e-6) { return std::abs(a - b) < e; }
double apart(const Place& at, const Owner& owner) { return std::hypot(at.x - owner.x, at.z - owner.z); }

constexpr double frame = 1000.0 / 60;

// So many frames, the owner standing still; the last place.
Place run(Follower& all, Kind kind, const Owner& owner, double& now, int frames) {
    Place at;
    for (int i = 0; i < frames; ++i) at = all.update(1, kind, owner, now += frame);
    return at;
}
} // namespace

int main() {
    // Option bits (rathena status.hpp): FALCON 0x10, WUG 0x100000, WUGRIDER 0x200000.
    check(out(Kind::falcon, 0x10) && !out(Kind::falcon, 0x100000), "falcon bit");
    check(out(Kind::warg, 0x100000) && !out(Kind::warg, 0x300000), "a ridden warg is no unit of its own");

    // Pictures by job; the plain ones follow in case the special ones are missing.
    check(pictures(Kind::falcon, 11).front() == Art{"data/sprite/이팩트/매.spr", "data/sprite/이팩트/매.act"}, "hunter");
    check(pictures(Kind::falcon, 4012).front().spr == "data/sprite/이팩트/매2.spr", "sniper");
    check(pictures(Kind::falcon, 4062).front().spr == "data/sprite/이팩트/owl.spr", "ranger");
    check(pictures(Kind::falcon, 4257).front().act == "data/sprite/이팩트/windhawk_hawk.act", "windhawk's hawk");
    check(pictures(Kind::falcon, 4034).front() == Art{"data/sprite/이팩트/매.spr", "data/sprite/이팩트/베이비매.act"},
          "baby hunter: the same picture, a smaller ACT");
    check(pictures(Kind::warg, 4257).front().spr == "data/sprite/이팩트/windhawk_wolf.spr", "windhawk's wolf");
    check(pictures(Kind::warg, 4062).back().spr == "data/sprite/몬스터/워그.spr", "ranger's warg");
    check(shadow(Kind::falcon, 4062) == 0 && shadow(Kind::warg, 4062) == 2 && shadow(Kind::warg, 4098) == 1, "shadows");

    // A falcon starts two cells behind its owner, flies in and stays within 3, facing them, 25 above the ground.
    Follower all;
    double now = 1000;
    Owner owner{100, 100, 6, false}; // facing east
    auto at = all.update(1, Kind::falcon, owner, now);
    check(approx(at.x, 90) && approx(at.z, 100, 1e-9) && at.lift == falcon_height, "starts behind");
    at = run(all, Kind::falcon, owner, now, 120);
    check(apart(at, owner) <= 3 && at.direction == 6 && at.action == idle, "hovers near its owner");
    const auto hover = at;
    at = run(all, Kind::falcon, owner, now, 60);
    check(at.x == hover.x && at.z == hover.z, "and stays there");
    // Farther than 12: one unit a tick.
    owner.x += 50;
    at = run(all, Kind::falcon, owner, now, 10);
    check(approx(at.x - hover.x, 10, 1e-6), "follows by a unit a tick");
    // The way does not depend on the frame rate.
    Follower slow, fast;
    double a = 0, b = 0;
    (void)slow.update(1, Kind::falcon, {0, 0, 0, false}, a);
    (void)fast.update(1, Kind::falcon, {0, 0, 0, false}, b);
    Place s, f;
    for (int i = 0; i < 5; ++i) s = slow.update(1, Kind::falcon, {60, 0, 0, false}, a += 100);
    for (int i = 0; i < 50; ++i) f = fast.update(1, Kind::falcon, {60, 0, 0, false}, b += 10);
    check(approx(s.x, f.x, 1.5) && approx(s.z, f.z, 1.5), "the same at 10 and at 100 pictures a second");
    // The owner warped on the same map.
    owner.x += 500;
    at = all.update(1, Kind::falcon, owner, now += frame);
    check(approx(apart(at, owner), 10, 1e-6), "starts anew behind an owner who warped");

    // Blitz Beat: ten steps of 16 ms to the target's feet, on past them, and back to the owner's side.
    at = run(all, Kind::falcon, owner, now, 120);
    const Place from = at;
    all.dive(1, from.x + 40, from.z, 0);
    now += 160;
    at = all.update(1, Kind::falcon, owner, now);
    check(approx(at.x, from.x + 40, 4.01) && at.lift < 3 && at.still && at.action == walk, "at the target's feet");
    now += 400;
    at = all.update(1, Kind::falcon, owner, now);
    check(!at.still && at.lift >= 0 && at.lift <= falcon_height, "the dive ends above the ground");
    at = run(all, Kind::falcon, owner, now, 600);
    check(apart(at, owner) <= 3 && at.lift == falcon_height && at.action == idle, "and it is back");
    all.dive(99, 0, 0, 0); // someone out of sight: nothing

    // Raised above the name and health bar that hang over the head: it goes there bit by bit.
    check(raise_above(300, 310, 4) == 0 && approx(raise_above(300, 250, 4), 13) && raise_above(300, 0, 0) == 0, "raise");
    owner.raise = 12;
    at = all.update(1, Kind::falcon, owner, now += frame);
    check(at.lift > falcon_height && at.lift < falcon_height + 1, "rises");
    at = run(all, Kind::falcon, owner, now, 600);
    check(at.lift == falcon_height + 12, "and hangs above the labels");

    // A warg waits until its owner is farther than 15, then runs up to just under that.
    Follower dogs;
    owner = {0, 0, 0, false};
    at = dogs.update(1, Kind::warg, owner, now);
    check(approx(apart(at, owner), 15) && at.lift == 0 && at.action == idle, "a warg starts three cells behind");
    owner.x = 30;
    at = dogs.update(1, Kind::warg, owner, now += frame);
    check(at.action == walk, "runs after its owner");
    at = run(dogs, Kind::warg, owner, now, 120);
    check(at.action == idle && approx(apart(at, owner), 14.9, 1e-6), "and waits beside them");
    owner.dead = true;
    check(dogs.update(1, Kind::warg, owner, now += frame).action == dead, "lies down when they die");

    // Forgotten with their owner.
    dogs.sweep();
    dogs.sweep();
    check(dogs.size() == 0, "sweep");
    if (failures == 0) std::puts("companion_follow_test: ok");
    return failures == 0 ? 0 : 1;
}

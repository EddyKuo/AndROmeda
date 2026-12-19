// The body a player is drawn with (mount_body.hpp). Cases from
// rustnarok-client src/actor.rs the_all_jobs_mount_rides_on_the_class_body.

#include "world/mount_body.hpp"

#include <cstdlib>
#include <iostream>
#include <set>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        std::cerr << "FAIL: " << what << '\n';
        ++failures;
    }
}

} // namespace

int main() {
    using namespace client::mount_body;
    // The all-jobs mount: Novice, Knight, Royal Guard; Cardinal (the user's
    // case: 4256 -> 4269 CARDINAL_RIDING).
    check(drawn_job(0, 0, true) == 4124, "novice rides 4124");
    check(drawn_job(7, 0, true) == 4199, "knight rides 4199");
    check(drawn_job(4061, 0, true) == 4133, "baby? 4061 rides 4133");
    check(drawn_job(4256, 0, true) == 4269, "cardinal rides 4269");
    check(drawn_job(4252, 0, true) == 4265, "dragon knight rides 4265");
    check(drawn_job(4316, 0, true) == 4309, "sky emperor union rides 4309");
    // Without the mount nothing changes.
    check(drawn_job(4256, 0, false) == 4256, "cardinal on foot");
    // A class mount or an outfit comes first; neither body is in the table.
    check(drawn_job(7, option_riding, true) == 13, "peco knight stays");
    check(drawn_job(7, option_wedding, true) == 22, "wedding stays");
    check(drawn_job(7, option_riding, false) == 13, "peco knight");
    check(drawn_job(4054, option_dragon3, false) == 4090, "rune knight third dragon");
    check(drawn_job(4058, option_madogear, false) == 4086, "mechanic madogear");
    check(drawn_job(4056, option_wugrider, false) == 4084, "ranger wolf");
    check(drawn_job(4047, option_union, false) == 4048, "star gladiator union");
    // Union keeps the outfit bits from applying.
    check(drawn_job(4047, option_union | option_xmas, false) == 4048, "union over xmas");
    check(drawn_job(1, option_summer2, false) == 30, "summer2 outfit");
    // No weapon on outfits or the all-jobs mount.
    check(!shows_weapon(4269, true), "no weapon riding");
    check(!shows_weapon(22, false), "no weapon wedding");
    check(shows_weapon(13, false), "peco knight holds the spear");
    // The table maps each class once and never onto itself.
    std::set<std::uint16_t> seen;
    for (const auto& [from, to] : all_riding_bodies()) {
        check(seen.insert(from).second, "class listed twice");
        check(from != to, "maps onto itself");
    }
    check(all_riding_bodies().size() == 157, "157 rows as in rustnarok-client");
    if (failures) return EXIT_FAILURE;
    std::cout << "mount_body: ok\n";
    return EXIT_SUCCESS;
}

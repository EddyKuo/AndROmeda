// clientfix D: pvp_target.hpp, who a click attacks (roBrowserLegacy
// EntityControl.js canAttackEntity / onFocus, MapState.js MapFlag).
#include "world/pvp_target.hpp"

#include <cstdio>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
} // namespace

int main() {
    using namespace pvp_target;
    const Player stranger{false, false, 0};
    const Player member{false, true, 0};
    const Player hero{true, false, 7};
    const Player same_guild{false, false, 7};
    const Player other_guild{false, false, 9};

    // No flag (a town, a field): never without Shift.
    check(!can_attack(0, stranger, 0), "no PvP: stranger not attackable");
    check(click_attacks(0, stranger, 0, true), "no PvP: Shift attacks");
    check(!click_attacks(0, hero, 0, true), "Shift on the hero: no");

    // PvP: anyone but the hero and its party.
    check(can_attack(flag_pvp, stranger, 0), "PvP: stranger");
    check(!can_attack(flag_pvp, member, 0), "PvP: party member");
    check(click_attacks(flag_pvp, member, 0, true), "PvP: Shift on a party member still attacks");
    check(!can_attack(flag_pvp, hero, 0), "PvP: never the hero");
    check(can_attack(flag_pvp, same_guild, 7), "PvP: guild does not matter");

    // GvG: another guild or no guild.
    check(can_attack(flag_gvg, other_guild, 7), "GvG: other guild");
    check(!can_attack(flag_gvg, same_guild, 7), "GvG: own guild");
    check(can_attack(flag_gvg, stranger, 7), "GvG: no guild");
    check(can_attack(flag_gvg, stranger, 0), "GvG: no guild, hero without guild");
    check(!can_attack(flag_gvg, other_guild, 0), "GvG: hero without guild, other guild (EntityControl.js)");
    check(can_attack(flag_gvg, member, 7), "GvG: party does not matter");

    // Other flag bits alone do nothing.
    check(!can_attack(1u << 2, stranger, 0), "other flags");

    if (failures) return 1;
    std::puts("pvp_target_test: ok");
    return 0;
}

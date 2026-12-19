// Item use effects (effects/item_use_effects.hpp) and the labels of a dead
// unit (world/unit_labels.hpp), the two fixes of the 2026-12-14 ro_server
// play report: no effect when drinking a potion, and a killed Poring's HP
// bar climbing up the screen while it faded.

#include "effects/item_use_effects.hpp"
#include "world/unit_labels.hpp"

#include <cstdio>
#include <iterator>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        ++failures;
        std::fprintf(stderr, "FAIL: %s\n", what);
    }
}

void effect_is(std::uint32_t item, int effect, const char* what) {
    const auto got = client::item_use_effects::effect_for(item);
    check(got.has_value() && *got == effect, what);
}

} // namespace

int main() {
    using namespace client;
    // EffectConst.js / rathena script.hpp e_effect: EF_POTION1..5 204..208,
    // EF_POTION7 210 (food), EF_POTION_ 219 (Awakening), EF_POTION_CON 218.
    effect_is(501, 204, "Red Potion -> EF_POTION1");
    effect_is(502, 205, "Orange Potion -> EF_POTION2");
    effect_is(503, 206, "Yellow Potion -> EF_POTION3");
    effect_is(504, 207, "White Potion -> EF_POTION4");
    effect_is(505, 208, "Blue Potion -> EF_POTION5");
    effect_is(645, 218, "Concentration Potion -> EF_POTION_CON");
    effect_is(656, 219, "Awakening Potion -> EF_POTION_");
    effect_is(12016, 519, "Speed Potion -> 519");
    effect_is(12043, 593, "STR food (Fried Grasshopper Legs) -> food_str");
    check(!item_use_effects::effect_for(601).has_value(), "Fly Wing shows nothing");
    check(!item_use_effects::effect_for(0).has_value(), "item 0 shows nothing");
    check(!item_use_effects::effect_for(4294967295u).has_value(), "unknown item shows nothing");
    // The lookup is a binary search: the table must be sorted without repeats.
    bool sorted = true;
    for (auto it = std::begin(item_use_effects::table) + 1; it != std::end(item_use_effects::table); ++it) {
        sorted = sorted && (it - 1)->item < it->item;
    }
    check(sorted, "table sorted by item id");
    check(std::size(item_use_effects::table) > 400, "table holds the rustnarok item lines");

    check(unit_labels::shown(false, false), "a live monster keeps its name and bar");
    check(!unit_labels::shown(false, true), "a dead, fading monster has none");
    check(unit_labels::shown(true, false), "a player keeps them");
    check(unit_labels::shown(true, true), "a dead player keeps them (no clean for TYPE_PC)");

    if (failures == 0) std::puts("item_use_effect_test: ok");
    return failures == 0 ? 0 : 1;
}

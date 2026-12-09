// Checks of BodyEffects that need no window (review client#39): the level
// 99 aura follows a /aura change between 1 and 2 the way
// roBrowserLegacy src/Renderer/Entity/EntityAura.js load does
// (lastAuraState: remove, then load again).

#include "effects/body_effects.hpp"

#include <algorithm>
#include <cstdio>
#include <string>
#include <utility>
#include <vector>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        ++failures;
        std::fprintf(stderr, "FAIL: %s\n", what);
    }
}

std::vector<std::string> keys(const std::vector<std::pair<std::uint32_t, std::string>>& start) {
    std::vector<std::string> out;
    for (const auto& [unit, key] : start) out.push_back(key);
    std::ranges::sort(out);
    return out;
}

} // namespace

int main() {
    BodyEffects body;
    const std::vector<BodyEffects::Unit> units{{7, 99, true, false, 0}};
    check(keys(body.track(units, 1)) == std::vector<std::string>{"202"}, "/aura 1 starts EF_LEVEL99_3 only");
    check(body.tracked(7, BodyEffects::aura_status), "aura tracked");
    check(body.track(units, 1).empty(), "same preference starts nothing again");

    // 1 -> 2: this call drops the aura (the effect loop ends its effects),
    // the next one loads all three.
    check(body.track(units, 2).empty() && !body.tracked(7, BodyEffects::aura_status), "/aura 2 removes the old aura");
    check((keys(body.track(units, 2)) == std::vector<std::string>{"200", "201", "202"}) &&
              body.tracked(7, BodyEffects::aura_status),
          "/aura 2 then loads all three");

    // 2 -> 1: the same, back to one effect.
    check(body.track(units, 1).empty() && !body.tracked(7, BodyEffects::aura_status), "/aura 1 removes the old aura");
    check(keys(body.track(units, 1)) == std::vector<std::string>{"202"}, "/aura 1 loads EF_LEVEL99_3 again");

    // 0 removes it; under level 99 there is none.
    check(body.track(units, 0).empty() && !body.tracked(7, BodyEffects::aura_status), "/aura 0 removes it");
    check(body.track({{8, 98, true, false, 0}}, 2).empty(), "under level 99 no aura");

    if (failures) {
        std::fprintf(stderr, "%d failures\n", failures);
        return 1;
    }
    std::puts("body_effects_test ok");
    return 0;
}

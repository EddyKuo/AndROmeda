// Units drawn without a body (roBrowserLegacy ActorResourcePaths.js
// getBodyPath, EntityView.js, EntityRender.js default picking).
#include "world/invisible_units.hpp"

#include <cstdio>
#include <initializer_list>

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
    using invisible_units::Draw;
    using invisible_units::draw_of;
    for (const std::uint32_t job : {45u, 111u, 139u, 2337u}) {
        check(invisible_units::no_body(job), "listed job has no body");
        check(draw_of(job, false, false) == Draw::nothing, "listed job draws no pillar");
        check(draw_of(job, true, true) == Draw::nothing, "listed job draws nothing even with a sprite");
    }
    check(!invisible_units::no_body(46) && !invisible_units::no_body(1002), "ordinary NPC and monster have a body");
    check(draw_of(46, true, false) == Draw::sprite, "sprite first");
    check(draw_of(46, false, true) == Draw::model, "then the Granny model");
    check(draw_of(9999, false, false) == Draw::marker, "unknown sprite keeps the pillar");
    check(!invisible_units::shows_name(45) && invisible_units::shows_name(139) && invisible_units::shows_name(111),
          "a warp shows no name");
    check(invisible_units::helper_name(139, "trap_n8#a1") && invisible_units::helper_name(111, "LF-01#x"),
          "a script's helper has no name to read");
    check(!invisible_units::helper_name(111, "\xe9\x80\x9a\xe7\xb7\x9d#edq") && invisible_units::helper_name(111, "Hit#\xe5\x82\xb3"),
          "only the part before # counts");
    check(!invisible_units::helper_name(844, "Wanted Notice#edq") && !invisible_units::helper_name(46, "Guard"),
          "an NPC with a body, or CLEAR_NPC, keeps its English name");
    constexpr auto box = invisible_units::default_pick;
    check(box.origin_x == 25 && box.width == 50 && box.origin_y == 45 && box.height == 45,
          "default picking -25..+25 by 0..45");
    if (failures) std::fprintf(stderr, "%d failure(s)\n", failures);
    return failures ? 1 : 0;
}

// skill-flow: status icon layout and pie (roBrowserLegacy
// src/UI/Components/StatusIcons/StatusIcons.js / .css), skill damage and heal
// numbers (src/Engine/MapEngine/Entity.js, src/Renderer/Effects/Damage.js) and
// the failure message rows (src/Engine/MapEngine/Skill.js onSkillResult).
#include "skills/skill_flow.hpp"
#include "skills/status_icons.hpp"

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
bool near(double a, double b) { return std::abs(a - b) < 1e-6; }
} // namespace

int main() {
    using namespace status_icons;
    // 1280x800 logical: right 20, top 166, 36 px rows, max (800-166)/36 = 17.
    auto s = slot(0, 1280, 800);
    check(near(s.x, 1280 - 20 - 32) && near(s.y, 166), "first icon at right 20, top 166");
    s = slot(1, 1280, 800);
    check(near(s.y, 166 + 36) && near(s.x, 1228), "second icon one row down");
    s = slot(17, 1280, 800);
    check(near(s.y, 166) && near(s.x, 1228 - 45), "row 18 starts the next column, 45 px left");
    // The same logical layout whatever the UI scale (width/height are logical).
    s = slot(2, 1280, 800);
    check(near(s.y, 166 + 72), "third icon");
    // A tiny window still gets one row per column.
    s = slot(3, 300, 100);
    check(near(s.y, 166) && near(s.x, 300 - 20 - 32 - 3 * 45), "max at least 1");

    // Under our 180 px tall minimap at y 8: 194; without it 166.
    check(near(column_top(true, 188), 194) && near(column_top(false, 188), 166), "column under the minimap");
    s = slot(1, 1280, 800, 194);
    check(near(s.y, 194 + 36), "second icon under the minimap");
    check(std::isinf(end_of(1000, 9999)), "9999 ms is no end");
    check(near(end_of(1000, 5000), 6000), "end = now + life");

    // Long status: white pie of the time gone, before the last minute.
    auto p = pie(0, 120000, 30000);
    check(p.color[0] == 255 && p.color[1] == 255 && p.color[2] == 255, "white pie before the last minute");
    check(near(p.fraction, 0.5), "half of the first 60 s gone");
    // Last minute: orange, filling as time runs out.
    p = pie(0, 120000, 90000);
    check(p.color[1] == 150 && near(p.fraction, 0.5), "orange in the last minute");
    p = pie(0, no_end, 50000);
    check(near(p.fraction, 0), "no pie without an end");
    p = pie(0, 10000, 20000);
    check(near(p.fraction, 0), "a full turn draws nothing (arc start == end)");

    ro::TextureImage picture;
    picture.width = picture.height = 24;
    picture.pixels.assign(24 * 24, ro::Rgba{0, 0, 255, 255});
    auto icon = compose(picture, {ro::Rgba{255, 255, 255, 166}, 0.25});
    check(icon.width == 32 && icon.height == 32, "32x32 icon");
    check(icon.pixels[2 * 32 + 20][0] > 100, "top-right quarter covered (clockwise from 12)");
    check(icon.pixels[2 * 32 + 10][0] == 0 && icon.pixels[2 * 32 + 10][2] == 255, "top-left quarter left alone");
    check(icon.pixels[28 * 32 + 28][3] == 0, "outside the picture and the pie stays clear");

    check(time_left(65500, 0, "分", "秒") == "1 分 5 秒", "minutes and seconds");
    check(time_left(5500, 0, "分", "秒") == "5 秒", "seconds only");
    check(time_left(no_end, 0, "分", "秒").empty(), "no time for no end");

    using namespace skill_flow;
    // Bowling Bash-like: 3 hits on a monster, 300 damage, attackMT 500.
    auto numbers = damage_numbers({62, 300, 3, 500, 8, true, false, false});
    check(numbers.size() == 6, "three hits and three running totals");
    check(near(numbers[0].delay_ms, 500) && numbers[0].amount == 100 && numbers[0].kind == Kind::damage, "hit 1");
    check(numbers[1].amount == 100 && numbers[1].kind == Kind::combo, "total after hit 1");
    check(near(numbers[4].delay_ms, 900) && numbers[5].amount == 300 && numbers[5].kind == Kind::combo_final,
          "last total at attackMT + 400");
    // On a player: no totals, red.
    numbers = damage_numbers({62, 300, 3, 500, 8, true, true, false});
    check(numbers.size() == 3, "no combo on a player");
    check(color(Kind::damage, true)[1] == 0, "a player's damage is red");
    // No damage (a miss) or not in sight: nothing; a SKILL on oneself: nothing.
    check(damage_numbers({5, 0, 1, 500, 6, true, false, false}).empty(), "no number without damage");
    check(damage_numbers({5, 100, 1, 500, 6, false, false, false}).empty(), "no number out of sight");
    check(damage_numbers({5, 100, 1, 500, 6, true, true, true}).empty(), "SKILL on oneself");
    // Blue combo (TK_STORMKICK) on a player: COMBO_B final.
    numbers = damage_numbers({413, 50, 1, 300, 8, true, true, false});
    check(numbers.size() == 1 && numbers[0].blue && numbers[0].kind == Kind::combo_final, "blue combo");
    check(near(life_ms(Kind::combo), 3000) && near(life_ms(Kind::damage), 1500), "Damage.js delays");
    check(color(Kind::heal, false)[1] == 255 && color(Kind::heal, false)[0] == 0, "heal green");

    check(heal_in_level(28) && heal_in_level(2043) && heal_in_level(2051) && !heal_in_level(34), "heal skills");

    check(failure_message(28, 0, 1) == 202, "SP short");
    check(failure_message(28, 0, 2) == 203, "HP short");
    check(failure_message(1, 2, 0) == 161, "NV_BASIC NUM 2");
    check(failure_message(1, 7, 0) == 383, "NV_BASIC NUM 7");
    check(failure_message(27, 1, 0) == 214, "AL_WARP");
    check(failure_message(489, 0, 1) == 204, "Tarot card");
    check(failure_message(28, 0, 83) == 661, "NPC too close");
    check(failure_message(28, 0, 50) == 0, "no row");

    // Entity.js SkillNameDisplayExclude and the unit types that shout.
    check(shows_skill_name(28, 0) && shows_skill_name(28, 8), "a player's / homunculus' Heal shows its name");
    check(!shows_skill_name(28, 5), "a monster's skill does not");
    check(!shows_skill_name(51, 0) && !shows_skill_name(2218, 0), "hiding and Tetra Vortex hits do not");

    if (failures) return 1;
    std::puts("skill_flow_test: ok");
    return 0;
}

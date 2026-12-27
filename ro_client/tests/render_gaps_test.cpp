// render-gaps: weapon looks (EquipmentRules.js / EntityView.js), the cart's
// follow step (Entity.js setCart, EntityWalk.js) and effect row order
// fields (EffectManager.js repeatEffect, EntityAttachments.js).
#include "world/cart_follow.hpp"
#include "effects/effect_order.hpp"
#include "world/weapon_look.hpp"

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
bool approx(double a, double b, double e = 1e-6) { return std::abs(a - b) < e; }

const char* table = R"({"version": 1,
 "parts": [
  {"slot": "body", "variant": "female", "id": 3, "spr": "b.spr", "act": "b.act"},
  {"slot": "weapon", "variant": "female", "id": 11, "spr": "bow.spr", "act": "bow.act", "context": 3},
  {"slot": "weapon", "variant": "female", "id": 1, "spr": "dagger.spr", "act": "dagger.act", "context": 3},
  {"slot": "weapon", "variant": "female", "id": 1207, "spr": "k.spr", "act": "k.act", "context": 3}],
 "items": [
  {"id": 1701, "view": 11, "name": "Bow", "slots": ["weapon"]},
  {"id": 1207, "view": 1207, "name": "Knife", "slots": ["weapon"]},
  {"id": 1208, "view": 31, "name": "Main Gauche", "slots": ["weapon"]}],
 "sound_tables": {"weapon_type": {"31": ["1"]}}
})";
} // namespace

int main() {
    const auto db = ro::AppearanceDb::from_json(table);
    using ro::BodyVariant;
    // 1701 (bow, ClassNum 11) -> view 11.
    check(weapon_look::view_for(db, 1701, BodyVariant::female, 3) == 11u, "bow item -> view 11");
    check(weapon_look::sound_type(db, 1701) == 11, "bow item sound type 11");
    // A view below WeaponType.MAX is used as it is.
    check(weapon_look::view_for(db, 11, BodyVariant::female, 3) == 11u, "view 11 kept");
    // ClassNum past 30 with no expansion: getWeaponType gives the ClassNum (its own sprite).
    check(weapon_look::view_for(db, 1207, BodyVariant::female, 3) == 1207u, "ClassNum 1207 sprite");
    // Main Gauche (ClassNum 31 -> WeaponTypeExpansion SHORTSWORD 1): getWeaponType first -> 1.
    const auto mg = weapon_look::candidates(db, 1208);
    check(mg.size() == 2 && mg[0] == 1 && mg[1] == 31, "Main Gauche candidates 1, 31");
    // Not in the item table: JS ranges (1700-1749 bow).
    check(weapon_look::view_for(db, 1720, BodyVariant::female, 3) == 11u, "unknown bow by range");
    check(!weapon_look::view_for(db, 1701, BodyVariant::male, 3), "no male sprite");
    check(weapon_look::doll_id(db, 1701, BodyVariant::male, 3) == 1701, "doll id falls back to the look");
    check(weapon_look::candidates(db, 0).empty(), "bare hands");
    // WeaponAction.js: Archer (3) BOW -> 1 (ATTACK2, action 10); Novice by sex.
    check(weapon_look::attack_action(3, 1, 11) == 10 && weapon_look::attack_action(3, 0, 0) == 5, "archer bow ATTACK2");
    check(weapon_look::attack_motion(0, 0, 1) == 2 && weapon_look::attack_motion(0, 1, 1) == 1, "novice dagger by sex");
    check(weapon_look::attack_action(11, 1, 11) == 11, "hunter bow ATTACK3");

    // Cart pictures and option bits.
    check(cart_follow::cart_from_option(0x8) == 1 && cart_follow::cart_from_option(0x400) == 5, "CART1 / CART5");
    check(cart_follow::cart_from_option(0x20) == 0, "riding is not a cart");
    check(cart_follow::picture(23, 5) == 0 && cart_follow::picture(5, 0) == 1 && cart_follow::picture(5, 11) == 11,
          "Super Novice cart 0, default 1");
    check(cart_follow::mounted(0x20) && !cart_follow::mounted(0x8), "riding mounts");
    // Facing south (0): the cart one cell north; facing east (6): one cell west.
    auto c = cart_follow::behind({10, 10, 0, false, false});
    check(approx(c.x, 10, 1e-9) && approx(c.y, 11), "behind south-facing owner");
    c = cart_follow::behind({10, 10, 6, false, true});
    check(approx(c.x, 8.4) && approx(c.y, 10, 1e-9), "behind east-facing mounted owner");
    // Owner walks 1 cell east: the cart is pulled to 1 cell away, facing east.
    cart_follow::Cart cart{9, 10, 6, false};
    cart = cart_follow::follow(cart, {11, 10, 6, true, false});
    check(approx(cart.x, 10) && approx(cart.y, 10) && cart.direction == 6 && cart.walking, "pulled along, walking");
    cart = cart_follow::follow(cart, {11, 10, 6, false, false});
    check(!cart.walking && approx(cart.x, 10), "idle within range");
    cart = cart_follow::follow(cart, {20, 20, 4, false, false});
    check(approx(cart.x, 20, 1e-9) && approx(cart.y, 19), "snaps behind past 5 cells");
    check(cart_follow::direction_from(0, -1) == 0 && cart_follow::direction_from(-1, 0) == 2 &&
              cart_follow::direction_from(0, 1) == 4 && cart_follow::direction_from(1, 1) == 5,
          "offsetToFloatDir");
    cart_follow::Follower follower;
    (void)follower.update(7, {5, 5, 0, false, false});
    follower.sweep();
    follower.sweep();
    check(follower.size() == 0, "sweep forgets owners not seen");

    // Effect rows.
    ro::EffectRow spr;
    spr.sprite = true;
    spr.attached = true;
    check(effect_order::replaces(spr), "SPR attached replaces by default");
    spr.numbers["stackable"] = 1;
    check(!effect_order::replaces(spr), "stackable SPR stacks");
    spr.numbers.erase("stackable");
    // SPR: 500 vs 1 (renderBefore): (5.00 - 0.01) / zoom * d / 2 with zoom 2d.
    check(approx(effect_order::depth_pull_cells(spr, 80), 4.99 / 4, 1e-5), "SPR in front of the body");
    spr.numbers["renderBeforeEntities"] = 1;
    check(approx(effect_order::depth_pull_cells(spr, 80), 0, 1e-6), "SPR renderBefore at body depth");
    ro::EffectRow cyl;
    cyl.cylinder = true;
    cyl.numbers["zIndex"] = 1.2;
    check(effect_order::depth_pull_cells(cyl, 80) > 40, "cylinder zIndex is a large pull");
    ro::EffectRow str;
    // StrEffect.vs: 0.1 - 0.01 / 160, times 80 / 2.
    check(approx(effect_order::depth_pull_cells(str, 80), (0.1 - 0.01 / 160) * 40, 1e-4), "STR pulled 0.1");
    str.numbers["castLoop"] = 1;
    effect_order::Tag tag;
    check(effect_order::cast_loop_state(str, tag, 100) == effect_order::CastLoop::none, "no cast time: once");
    tag.cast_end_ms = 1000;
    check(effect_order::cast_loop_state(str, tag, 999) == effect_order::CastLoop::looping &&
              effect_order::cast_loop_state(str, tag, 1000) == effect_order::CastLoop::ended,
          "cast loop until the cast ends");

    // repeatEffect: effect 316 (repeat, repeatDelay -300, duration 500).
    ro::EffectRow rep;
    rep.cylinder = true;
    rep.numbers = {{"repeat", 1}, {"repeatDelay", -300}};
    effect_order::Tag t316;
    effect_order::RepeatInput in{false, 1000, 1150, 500, 0, false};
    check(!effect_order::next_repeat(rep, t316, in), "not yet");
    in.now_ms = 1201;
    const auto again = effect_order::next_repeat(rep, t316, in);
    check(again && approx(*again, 1200) && t316.repeated, "restart 300 ms before the end");
    check(!effect_order::next_repeat(rep, t316, in), "only once per copy");
    // On a unit or a cell that nothing ends it on: 20 s, not until the map changes.
    const auto played_ms = [&](bool persistent, double repeat_end) {
        effect_order::Tag tag;
        double start = 1000;
        for (int copies = 0; copies < 1000; ++copies) {
            const auto next = effect_order::next_repeat(rep, tag, {persistent, start, start + 501, 500, repeat_end, false});
            if (!next) break;
            start = *next, tag.repeated = false;
        }
        return start - 1000;
    };
    check(played_ms(false, 0) < effect_order::unended_repeat_ms && played_ms(false, 0) > 19000, "a hit's repeating row ends");
    check(played_ms(true, 0) > 190000, "a ground unit's goes on");
    check(played_ms(false, 60000) > 50000, "a cast's until the cast ends");
    // Effect 138 (delayOffset 1000, duration 5000), persistent through its
    // owner: the repeat copy starts 1000 late and ends 1000 after that +5000.
    ro::EffectRow r138;
    r138.cylinder = true;
    r138.numbers = {{"delayOffset", 1000}};
    effect_order::Tag first;
    effect_order::RepeatInput p138{true, 0, 5000, 5000, 0, true};
    const auto next = effect_order::next_repeat(r138, first, p138);
    check(next && approx(*next, 6000), "first repeat: finished at 5000 + delayOffset");
    effect_order::Tag second;
    second.no_delay = true;
    effect_order::RepeatInput p2{true, 6000, 11500, 5000, 0, false};
    check(!effect_order::next_repeat(r138, second, p2), "repeat copy: endTick includes delayOffset");
    p2.now_ms = 12001;
    const auto third = effect_order::next_repeat(r138, second, p2);
    check(third && approx(*third, 13000), "repeat copy restarts at endTick then + delayOffset");
    // repeat: false on the row overrides a persistent owner.
    ro::EffectRow once;
    once.cylinder = true;
    once.numbers = {{"repeat", 0}};
    effect_order::Tag t;
    check(!effect_order::next_repeat(once, t, {true, 0, 600, 500, 0, true}), "repeat false plays once");

    if (failures) return 1;
    std::puts("render_gaps_test: ok");
    return 0;
}

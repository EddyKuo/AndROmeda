// skill-polish: skill hit actions (SkillAction.js / EntityAction.js), cast
// cancel (Entity.js onEntityCastCancel) and the homunculus AI (homun_ai.hpp).
#include "skills/cast_cancel.hpp"
#include "skills/homun_ai.hpp"
#include "skills/skill_action.hpp"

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
    using namespace skill_action;
    using What = Play::What;
    // SM_BASH (5): ATTACK -> the player's weapon motion (here 10), a monster's 2.
    auto p = choose(5, Kind::pc, 1, 10);
    check(p.what == What::play && p.action == 10, "bash: player ATTACK by weapon");
    p = choose(5, Kind::mob, 1002, 5);
    check(p.what == What::play && p.action == 2, "bash: monster ATTACK 2");
    // MG_COLDBOLT (14) is not listed: DEFAULT (SKILL) -> 12 for a player, IDLE for a monster.
    p = choose(14, Kind::pc, 2, 5);
    check(p.what == What::play && p.action == 12, "cold bolt: player SKILL 12");
    p = choose(14, Kind::mob, 1002, 5);
    check(p.what == What::idle, "cold bolt: monster has no SKILL -> IDLE");
    // Monk line: DEFAULT_MONK (IDLE); Doram: DEFAULT_DORAM (ATTACK2 10).
    check(choose(14, Kind::pc, 15, 5).what == What::idle, "monk default IDLE");
    p = choose(14, Kind::pc, 4218, 5);
    check(p.what == What::play && p.action == 10, "doram default ATTACK2");
    // NV_BASIC (1): false -> keep.
    check(choose(1, Kind::pc, 0, 5).what == What::keep, "NV_BASIC keeps the action");
    // MC_MAMMONITE (42): ATTACK2 -> 10 for a player.
    p = choose(42, Kind::pc, 5, 5);
    check(p.what == What::play && p.action == 10, "mammonite ATTACK2");
    // HT_LANDMINE (116): PICKUP 3.
    p = choose(116, Kind::pc, 11, 5);
    check(p.what == What::play && p.action == 3, "landmine PICKUP");
    // Homunculus DEFAULT (SKILL): none for TYPE_HOM -> IDLE; ATTACK -> 2.
    check(choose(8009, Kind::hom, 6001, 5).what == What::idle, "homunculus skill IDLE");
    // Mercenary bowman (6017): ATTACK -> -2 -> ATTACK1 5.
    p = choose(5, Kind::merc, 6017, 10);
    check(p.what == What::play && p.action == 5, "mercenary bowman ATTACK1");
    // AS_SONICBLOW (136): 8 ATTACK steps.
    check(row_for(136, 12).chain == 8, "sonic blow chain 8");
    // MO_TRIPLEATTACK (263): slice 5, 4.
    check(row_for(263, 15).frame == 5 && row_for(263, 15).length == 4, "triple attack slice");

    // Cast cancel.
    ro::EffectRow loop;
    loop.numbers["castLoop"] = 1;
    ro::EffectRow plain;
    effect_order::Tag tag;
    tag.effect_id = "1774";
    tag.owner = 7;
    check(cast_cancel::removes(loop, tag, 7), "castLoop row of the caster goes");
    check(!cast_cancel::removes(loop, tag, 8), "another caster's stays");
    check(!cast_cancel::removes(plain, tag, 7), "a plain row not in the list stays");
    tag.effect_id = "12";
    check(cast_cancel::removes(plain, tag, 7), "EF_BEGINSPELL (12) goes");
    tag.effect_id = "60";
    tag.owner = 9; // EF_LOCKON is owned by the target
    check(!cast_cancel::removes(plain, tag, 7), "lock-on on the target stays");

    // Homunculus AI.
    HomunAi ai;
    HomunAi::View v;
    v.owner = 1;
    v.homun = 2;
    v.owner_cell = {100, 100};
    v.homun_cell = ro::GridPoint{101, 100};
    v.hp = v.max_hp = 100;
    v.monsters = {{10, {105, 100}, false}, {11, {103, 100}, false}};
    check(ai.update(0, HomunAi::Mode::off, v).what == HomunAi::Decision::What::none, "off: nothing");
    check(ai.update(1000, HomunAi::Mode::assist, v).what == HomunAi::Decision::What::none, "assist: no fight, nothing");
    auto d = ai.update(2000, HomunAi::Mode::aggressive, v);
    check(d.what == HomunAi::Decision::What::attack && d.target == 11, "aggressive: nearest monster");
    {
        // AIDriver.js GetActors: < 32 from the companion, no owner limit.
        HomunAi far_ai;
        HomunAi::View f = v;
        f.monsters = {{20, {126, 100}, false}}; // 25 cells from the homunculus, 26 from the owner
        auto fd = far_ai.update(0, HomunAi::Mode::aggressive, f);
        check(fd.what == HomunAi::Decision::What::attack && fd.target == 20, "aggressive: 25 cells away");
        f.monsters = {{21, {133, 100}, false}}; // 32 cells: not < 32
        check(far_ai.update(1000, HomunAi::Mode::aggressive, f).what == HomunAi::Decision::What::none,
              "aggressive: 32 cells is too far");
    }
    ai.on_hit(10, 1, 3000); // monster 10 hits the owner
    d = ai.update(3100, HomunAi::Mode::assist, v);
    check(d.what == HomunAi::Decision::What::attack && d.target == 10, "assist: the owner's attacker");
    v.attacking = 10;
    check(ai.update(3400, HomunAi::Mode::assist, v).what == HomunAi::Decision::What::none, "keeps its target");
    v.attacking = 0;
    check(ai.update(9000, HomunAi::Mode::assist, v).what == HomunAi::Decision::What::none, "the hit is forgotten after 5 s");
    ai.on_hit(1, 11, 9100); // the owner attacks 11
    d = ai.update(9300, HomunAi::Mode::assist, v);
    check(d.what == HomunAi::Decision::What::attack && d.target == 11, "assist: the owner's target");
    // Low HP: back to the owner; again only from 50 %.
    v.attacking = 11;
    v.hp = 20;
    d = ai.update(9600, HomunAi::Mode::assist, v);
    check(d.what == HomunAi::Decision::What::retreat && ai.retreating(), "low hp: back to the owner");
    v.attacking = 0;
    v.hp = 40;
    ai.on_hit(10, 1, 9700);
    check(ai.update(9900, HomunAi::Mode::assist, v).what != HomunAi::Decision::What::attack, "40 %: still back");
    v.hp = 60;
    d = ai.update(10200, HomunAi::Mode::assist, v);
    check(d.what == HomunAi::Decision::What::attack && !ai.retreating(), "60 %: fights again");
    // Out of sight (over 20 cells) is not picked.
    HomunAi far_ai;
    v.monsters = {{12, {130, 100}, false}};
    far_ai.on_hit(12, 1, 0);
    check(far_ai.update(100, HomunAi::Mode::assist, v).what == HomunAi::Decision::What::none, "out of sight");

    // fx-rest: only the cast skill's own packet ends its bar.
    static_assert(cast_cancel::ends_cast(2551, 2551) && !cast_cancel::ends_cast(2551, 2552));
    check(!cast_cancel::ends_cast(0, 5), "another skill keeps the bar");

    if (failures) return 1;
    std::puts("skill_polish_test: ok");
    return 0;
}

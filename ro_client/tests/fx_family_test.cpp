// fx-family: track_effects (values from roBrowserLegacy
// src/Renderer/Effects/EndureSim.js and SoulStrikeSim.js, run under node),
// TableLoader.js loadTable, and the marriage / adoption packets
// (family_data.hpp; layouts from rathena src/map/clif.cpp and packets.hpp).
#include "windows/family_data.hpp"
#include "effects/track_effects.hpp"

#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
bool near(double a, double b, double eps = 1e-3) { return std::abs(a - b) < eps; }

std::vector<std::uint8_t> packet(std::uint16_t id, std::initializer_list<std::uint32_t> longs, const char* name = nullptr,
                                 std::size_t name_size = 24) {
    std::vector<std::uint8_t> p{std::uint8_t(id), std::uint8_t(id >> 8)};
    for (const auto v : longs) {
        for (int i = 0; i < 4; ++i) p.push_back(std::uint8_t(v >> (8 * i)));
    }
    if (name) {
        std::size_t i = 0;
        for (; name[i] && i < name_size; ++i) p.push_back(std::uint8_t(name[i]));
        for (; i < name_size; ++i) p.push_back(0);
    }
    return p;
}
} // namespace

int main() {
    using namespace track_fx;
    // EndureSim.js ringHalfSize / primAlpha / streakSlide / streakAt / planStreaks.
    check(near(ring_half_size(0), 150) && near(ring_half_size(1), 145.1111) && near(ring_half_size(10), 106.1111) &&
              near(ring_half_size(45), 40) && near(ring_half_size(60), 40),
          "ring half size");
    check(near(prim_alpha(0, 80), 0) && near(prim_alpha(10, 80), 127) && near(prim_alpha(20, 80), 254) &&
              near(prim_alpha(54, 80), 254) && near(prim_alpha(60, 80), 195.3846) && near(prim_alpha(79, 80), 9.76923),
          "prim alpha 80");
    check(near(prim_alpha(30, 40), 195.3846) && near(prim_alpha(39, 40), 19.53846), "prim alpha 40");
    check(near(streak_slide(1), 3.9) && near(streak_slide(10), 34.5) && near(streak_slide(39), 78), "streak slide");
    const auto streak = streak_at({0, 90, 120, 40, 1}, 5);
    check(streak && near(streak->offset_x, 101.5) && near(streak->offset_y, -20) && near(streak->size_x, 2) &&
              near(streak->size_y, 80) && near(streak->alpha, 63.5) && near(streak->angle, 90),
          "streak at 5");
    check(!streak_at({0, 90, 120, 40, 1}, 40) && !ring_at(80) && ring_at(79), "lives");
    check(plan_streaks([] { return 0.5; }).size() == 42, "42 streaks show");
    const auto ring = ring_at(0);
    check(ring && near(ring->size_x, 300) && near(ring->offset_y, -20), "ring at 0");

    // SoulStrikeSim.js planSouls / soulAt / trailLook.
    check(plan_souls(0).empty() && plan_souls(8).empty(), "souls out of range");
    const auto one = plan_souls(1);
    check(one.size() == 1 && one[0].spawn == 6 && near(one[0].bow, 1), "one soul");
    const auto three = plan_souls(3);
    check(three.size() == 3 && three[2].spawn == 28 && near(three[1].bow, 90) && near(three[2].bow, 180), "three souls");
    const auto seven = plan_souls(7);
    check(seven.size() == 7 && near(seven[0].bow, -65) && seven[6].spawn == 72 && near(seven[6].bow, 85), "seven souls");
    const auto a = soul_at(three[0], {1, 0}, 50, 10);
    check(near(a[0], -12.875) && near(a[1], 0) && near(a[2], 25.5), "soul at 10");
    const auto b = soul_at(three[2], {0.6f, 0.8f}, 35, 40);
    check(near(b[0], 23.1) && near(b[1], 30.8) && near(b[2], 8), "soul at 40");
    check(near(trail_look(5)[0], 148.16667) && near(trail_look(5)[1], 2.1770833) && near(trail_look(11)[0], 21.16667),
          "trail look");

    // TableLoader.js: "//" lines dropped, split on tabs, trimmed, the last piece dropped.
    const auto lines = talk_table("HEAD\r\n\tone\r\n//comment\r\n\ttwo \r\n\tthree\r\n");
    check(lines.size() == 3 && lines[0] == "HEAD" && lines[1] == "one" && lines[2] == "two", "talk table");

    // Effect rows.
    ro::EffectRow talk;
    talk.func = "Talk";
    talk.func_arg = "data/x.txt";
    TrackEffects effects;
    effects.read_file = [](const std::string&) { return std::optional<std::string>("A\tB\tC\t"); };
    check(TrackEffects::handles("Talk") && TrackEffects::handles("Endure") && !TrackEffects::handles("Quake"), "handles");
    (void)effects.start(talk, {1, false, {}, {}, 1, 0});
    check(effects.take_lines().empty(), "talk only for the hero");
    (void)effects.start(talk, {1, true, {}, {}, 1, 0});
    const auto said = effects.take_lines();
    check(said.size() == 1 && (said[0] == "A" || said[0] == "B" || said[0] == "C"), "talk line");
    check(!effects.idle(100) && effects.idle(2100), "talk quiet time");
    ro::EffectRow soul;
    soul.func = "SoulStrike";
    soul.func_arg = "particle1|effect/ef_soulstrike";
    (void)effects.start(soul, {1, false, {0, 0, 0}, Vec3{50, 0, 0}, 2, 1000});
    const auto sounds = effects.take_sounds();
    check(sounds.size() == 2 && sounds[0].name == "effect/ef_soulstrike.wav" && near(sounds[1].at_ms, 1000 + 17 * tick_ms),
          "soul sounds");
    int quads = 0;
    effects.draw(1000 + 20 * tick_ms, [](std::uint32_t) { return std::optional<Vec3>(Vec3{}); },
                 [&](const TrackEffects::Quad& q) {
                     ++quads;
                     check(q.sprite == "data/sprite/이팩트/particle1", "soul sprite");
                 });
    // Soul 1 (spawn 6): k = 14, trail steps i with 15 - i >= 1: all 12.
    // Soul 2 (spawn 17): k = 3, i = 0..3.
    check(quads == 16, "soul quads");
    const auto box = TrackEffects::corners({{}, "t", {}, 0, -20, 70, 35, 0, 1}, 1.0f / 7);
    check(near(box[0][0], -5) && near(box[0][1], 2.5 + 20.0 / 7) && near(box[3][0], 5) && near(box[3][1], -2.5 + 20.0 / 7),
          "corners");

    // Marriage and adoption packets.
    FamilyData family;
    std::vector<std::string> messages(3000);
    messages[836] = "%s先生和 %s小姐已離婚了";
    messages[900] = "level 70";
    family.messages = &messages;
    family.self_name = "Tester";
    const auto baby = packet(family::zc_req_baby, {2000000, 2000001}, "Tester");
    check(family.handle(baby) && family.invite && family.invite->baby && family.invite->aid == 2000000 &&
              family.invite->gid == 2000001 && family.invite->name == "Tester",
          "ZC_REQ_BABY");
    family.answer(true);
    auto out = family.take_outbox();
    check(out.size() == 1 && out[0] == packet(family::cz_join_baby, {2000000, 2000001, 1}) && out[0].size() == 14,
          "CZ_JOIN_BABY");
    check(family.handle(packet(family::zc_req_couple, {7, 8}, "Bob")) && family.invite && !family.invite->baby, "ZC_REQ_COUPLE");
    family.answer(false);
    out = family.take_outbox();
    check(out.size() == 1 && out[0] == packet(family::cz_join_couple, {7, 8, 0}), "CZ_JOIN_COUPLE");
    family.adopt(2000001, "Tester2");
    out = family.take_outbox();
    check(out.size() == 1 && out[0] == packet(family::cz_req_join_baby, {2000001}) && out[0].size() == 6, "CZ_REQ_JOIN_BABY");
    check(family.handle(packet(family::zc_divorce, {}, "Tester2")), "ZC_DIVORCE");
    auto notices = family.take_notices();
    check(notices.size() == 1 && notices[0].text == "Tester先生和 Tester2小姐已離婚了", "divorce text");
    check(family.handle(packet(family::zc_babymsg, {1})), "ZC_BABYMSG");
    notices = family.take_notices();
    check(notices.size() == 1 && notices[0].text == "level 70", "baby message");
    check(family.handle(packet(family::zc_couplename, {}, "Tester2")) && family.partner == "Tester2", "ZC_COUPLENAME");
    // the called partner gets its own name, and an empty name (no partner online) keeps the last one
    check(family.handle(packet(family::zc_couplename, {}, "Tester")) && family.partner == "Tester2", "ZC_COUPLENAME own name");
    check(family.handle(packet(family::zc_couplename, {}, "")) && family.partner == "Tester2", "ZC_COUPLENAME empty");
    check(family::shout_text(family::we_callpartner, "Call Partner", "Tester2", "words") == "Tester2 !!  Call Partner ♡",
          "Call Partner shout");
    check(family::shout_text(family::we_male, "I Will Protect You", "Tester2", "words") == "Tester2 !!  words", "WE_MALE shout");
    check(family::shout_text(family::we_callpartner, "Call Partner", "", "words") == "Call Partner !!", "no partner shout");
    check(family::shout_text(5, "Bash", "Tester2", "words") == "Bash !!", "other skill shout");
    check(family.handle(packet(family::zc_congratulation, {150000})) && family.take_weddings() == std::vector<std::uint32_t>{150000},
          "ZC_CONGRATULATION");
    check(!family.handle(packet(0x0064, {})), "other packets");

    if (failures) return EXIT_FAILURE;
    std::puts("fx_family: ok");
    return EXIT_SUCCESS;
}

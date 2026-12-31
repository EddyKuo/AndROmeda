// final-polish: pet talk (pet_talk.hpp), the server clock (server_clock.hpp)
// and HC_ACK_CHARINFO_PER_PAGE (ro_core char_list_pages.cpp).
#include "windows/pet_talk.hpp"
#include "net/server_clock.hpp"
#include "ui/window_data.hpp"
#include "ro/char_select.hpp"

#include <cstdio>
#include <string>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
using Bytes = ro::protocol::Bytes;
void put16(Bytes& b, std::size_t at, std::uint16_t v) {
    b[at] = std::uint8_t(v);
    b[at + 1] = std::uint8_t(v >> 8);
}
void put32(Bytes& b, std::size_t at, std::uint32_t v) {
    put16(b, at, std::uint16_t(v));
    put16(b, at + 2, std::uint16_t(v >> 16));
}
std::uint32_t get32(const Bytes& b, std::size_t at) {
    return std::uint32_t(b[at]) | std::uint32_t(b[at + 1]) << 8 | std::uint32_t(b[at + 2]) << 16 |
           std::uint32_t(b[at + 3]) << 24;
}
Bytes attack(std::uint32_t source, std::uint8_t type) {
    Bytes b(34, 0);
    put16(b, 0, 0x08c8);
    put32(b, 2, source);
    put32(b, 6, 99);
    b[29] = type;
    return b;
}
Bytes skill_hit(std::uint32_t source) {
    Bytes b(33, 0);
    put16(b, 0, 0x01de);
    put16(b, 2, 5);
    put32(b, 4, source);
    return b;
}
Bytes par(std::uint16_t id, std::uint32_t value) {
    Bytes b(8, 0);
    put16(b, 0, 0x00b0);
    put16(b, 2, id);
    put32(b, 4, value);
    return b;
}
Bytes property_pet(std::uint16_t fullness) {
    Bytes b(37, 0);
    put16(b, 0, 0x01a2);
    put16(b, 29, fullness);
    return b;
}
Bytes pet_act(std::uint32_t gid, std::uint32_t data) {
    Bytes b(10, 0);
    put16(b, 0, 0x01aa);
    put32(b, 2, gid);
    put32(b, 6, data);
    return b;
}
} // namespace

int main() {
    using namespace pet_talk;
    // PetDatabase.js getPetTalkNumber / getPetTalk.
    check(talk_number(1002, feeding, 3) == 1002030, "talk number feeding");
    check(talk_number(1002, hunting, 0) == 1002001, "talk number hunting");
    check(talk_number(1002, levelup, 4) == 1002046, "talk number levelup");
    const auto key = split(1002031);
    check(key.mob == 1002 && key.hunger == 3 && key.act == 1, "split");
    check(std::string(hunger_text(2)) == "noting" && std::string(act_text(normal)) == "stand" &&
              std::string(act_text(performance_s)) == "perfor_s",
          "tag names");

    // pettalktable.xml shape (UTF-8 here; the GRF file is Big5).
    TalkTable table;
    table.load("<?xml version=\"1.0\" encoding=\"BIG5\" ?>\n<monster_talk_table>\n<poring>\n<full>\n"
               "<hunting>a&#9829;b</hunting>\n<hunting>c &amp; d</hunting>\n</full>\n</poring>\n"
               "-<poring>\n<full>\n<hunting>e</hunting>\n</full>\n</poring>\n</monster_talk_table>\n",
               false);
    const auto* lines = table.lines("poring", "full", "hunting");
    check(lines && lines->size() == 3, "lines merged");
    check(lines && (*lines)[0] == "a\xe2\x99\xa5" "b" && (*lines)[1] == "c & d", "entities");
    check(table.monsters() == 1 && !table.lines("poring", "full", "dead"), "missing act");

    PetState pet;
    pet.known = true;
    pet.intimacy = 950;
    pet.job = 1002;
    PetTalk talk;
    talk.pet = &pet;
    talk.self_aid = 7;
    talk.table = table;
    talk.mob_name = [](std::uint32_t job) { return job == 1002 ? std::string("poring") : std::string{}; };
    int next = 0;
    talk.pick = [&](int n) { return next % n; };

    // oldHungry: the first ZC_PROPERTY_PET gives it the new value (hungry || nFullness).
    talk.observe(property_pet(80), 0);
    // Entity.js onEntityAction: the hero's attack, 3 in 10, 10 s apart.
    talk.observe(attack(8, 0), 1000); // someone else
    check(talk.take_outbox().empty(), "other attacker");
    next = 5;
    talk.observe(attack(7, 0), 1000);
    check(talk.take_outbox().empty(), "roll 5 of 10: quiet");
    next = 2;
    talk.observe(attack(7, 2), 1000); // sitting down is not an attack
    check(talk.take_outbox().empty(), "sit is not an attack");
    talk.observe(attack(7, 10), 1000);
    auto out = talk.take_outbox();
    check(out.size() == 1 && out[0].size() == 6 && out[0][0] == 0xa9 && out[0][1] == 0x01 && get32(out[0], 2) == 1002031,
          "hunting: CZ_PET_ACT 1002 03 1");
    talk.observe(attack(7, 0), 5000);
    check(talk.take_outbox().empty(), "10 s between talks");
    talk.observe(skill_hit(7), 11001);
    out = talk.take_outbox();
    check(out.size() == 1 && get32(out[0], 2) == 1002031, "skill attack");
    talk.hero_down = true;
    talk.observe(skill_hit(7), 30000);
    check(talk.take_outbox().empty(), "dead or sitting: no skill talk");
    talk.hero_down = false;

    // Main.js onParameterChange: danger (<= 25 %, 10 s apart), death (<= 1), level up.
    talk.observe(par(6, 40), 40000); // MAXHP
    talk.observe(par(5, 20), 40000);
    check(talk.take_outbox().empty(), "50 % is not danger");
    talk.observe(par(5, 10), 40000);
    out = talk.take_outbox();
    check(out.size() == 1 && get32(out[0], 2) == 1002032, "danger");
    talk.observe(par(5, 1), 41000);
    out = talk.take_outbox();
    check(out.size() == 1 && get32(out[0], 2) == 1002033, "dead without the wait");
    talk.observe(par(11, 2), 41500);
    out = talk.take_outbox();
    check(out.size() == 1 && get32(out[0], 2) == 1002036, "level up");
    pet.intimacy = 900;
    talk.observe(par(11, 3), 90000);
    talk.observe(attack(7, 0), 90000);
    check(talk.take_outbox().empty(), "intimacy 900: quiet");

    // Pet.js onPetAction: 5000 and up is a talk number.
    next = 1;
    talk.observe(pet_act(55, 1002031), 0);
    auto said = talk.take_talks();
    check(said.size() == 1 && said[0].gid == 55 && said[0].text == "c & d", "talk line");
    talk.observe(pet_act(55, 32), 0);
    talk.observe(pet_act(55, 1002061), 0); // no levelup lines
    check(talk.take_talks().empty(), "emotion / no line");
    talk.mob_name = [](std::uint32_t job) { return job == 1001 ? std::string("poring") : std::string{}; };
    check(talk.line_for(1063031).has_value(), "MonsterTable[1001] fallback");
    check(!talk.line_for(1002051).has_value() && !talk.line_for(9999031).has_value(), "bad hunger / mob");

    // MapEngine.js onPong and EntityWalk.js computeWalkStartTick.
    ServerClock clock;
    check(!clock.known() && clock.now(5) == 0, "clock unknown");
    clock.sent(1000);
    check(clock.asked() == 1 && clock.answered() == 0, "asked, not answered");
    clock.pong(50000, 1040);
    check(clock.asked() == 1 && clock.answered() == 1, "answered");
    ServerClock moved;
    moved.sent(0), moved.sent(10000);
    moved.map_changed();
    check(moved.answered() == 2, "two that the server dropped between two maps are not waited for");
    moved.sent(20000);
    check(moved.asked() == 3 && moved.answered() == 2, "the next one is");
    check(clock.ping() == 40 && clock.now(1040) == 50020 && clock.now(1100) == 50080, "server tick");
    check(walk_skip_ms(50080, 50000, 600, 600) == 80, "skip 80 ms");
    check(walk_skip_ms(50080, 50000, 600, 50) == 50, "clamped");
    check(walk_skip_ms(50080, 50100, 600, 600) == 0, "start in the future");
    check(walk_skip_ms(50080, 40000, 600, 600) == 0, "more than 4 walks: not lined up");
    check(walk_skip_ms(0, 40000, 600, 600) == 0 && walk_skip_ms(50080, 0, 600, 600) == 0, "unknown");

    // HC_CHARLIST_NOTIFY / HC_ACK_CHARINFO_PER_PAGE.
    Bytes notify(6, 0);
    put16(notify, 0, 0x09a0);
    put32(notify, 2, 5);
    check(ro::protocol::decode_charlist_notify(notify) == 5, "charlist notify");
    Bytes page(4 + ro::protocol::character_info_size, 0);
    put16(page, 0, 0x0b72);
    put16(page, 2, std::uint16_t(page.size()));
    put32(page, 4, 150003);
    for (int i = 0; i < 3; ++i) page[4 + 108 + i] = std::uint8_t("abc"[i]);
    page[4 + 138] = 2; // CharNum
    const auto list = ro::protocol::decode_character_list(ro::protocol::charinfo_page_as_list(page));
    check(list.size() == 1 && list[0].char_id == 150003 && list[0].name == "abc" && list[0].slot == 2, "page as list");
    Bytes empty(4, 0);
    put16(empty, 0, 0x0b72);
    put16(empty, 2, 4);
    check(ro::protocol::decode_character_list(ro::protocol::charinfo_page_as_list(empty)).empty(), "empty page");
    check(ro::protocol::encode_charlist_request() == Bytes({0xa1, 0x09}), "CH_CHARLIST_REQ");

    if (failures) return 1;
    std::puts("final_polish_test: all passed");
    return 0;
}

// Review fixes in the gameplay windows and data modules (docs/4-status/
// 925-ro-client-review.md #29 #30 #38 #39, 921-full-review-2026-12-06.md U1 U3):
// the companion AI's memory and attack orders, pet_db.tsv lines, the
// captcha inflate limit, a short macro detector answer, world map sections
// and the text width used for wrapping.
#include "windows/companion_data.hpp"
#include "skills/homun_ai.hpp"
#include "render/text.hpp"
#include "windows/achievement_date.hpp"
#include "windows/world_info_data.hpp"
#include "windows/world_info_db.hpp"
#include "windows/world_info_ui.hpp"

#include <cstdio>
#include <filesystem>
#include <fstream>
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

std::filesystem::path temp_file(const char* name, const std::string& bytes) {
    const auto path = std::filesystem::temp_directory_path() / name;
    std::ofstream(path, std::ios::binary) << bytes;
    return path;
}

// U3: hits recorded while the AI is off (or there is no companion) go away
// after remember_ms like any other.
void homun_hits() {
    HomunAi ai;
    for (std::uint32_t i = 1; i <= 100; ++i) ai.on_hit(1000 + i, 1, 0);
    HomunAi::View none; // no companion
    ai.update(1000, HomunAi::Mode::off, none);
    check(ai.remembered_hits() == 100, "hits younger than 5 s stay");
    ai.update(HomunAi::remember_ms + 1, HomunAi::Mode::off, none);
    check(ai.remembered_hits() == 0, "U3: old hits go while off");
    ai.on_hit(7, 1, 10000);
    ai.update(10000 + HomunAi::remember_ms + 1, HomunAi::Mode::assist, none);
    check(ai.remembered_hits() == 0, "U3: old hits go without a companion");
}

// U1: the same attack target again keeps the running order (no request
// before the 500 ms are up).
void companion_attack() {
    CompanionData data;
    CompanionData::View view;
    view.gid[CompanionData::homun] = 500;
    view.range[CompanionData::homun] = 1;
    view.owner = {10, 10}; // beside it: follow mode stays quiet
    view.cell_of = [](std::uint32_t id) -> std::optional<ro::GridPoint> {
        if (id == 500) return ro::GridPoint{10, 10};
        if (id == 77) return ro::GridPoint{11, 10};
        return std::nullopt;
    };
    data.update(0, view);
    data.attack(CompanionData::homun, 77);
    data.update(0, view);
    check(data.take_outbox().size() == 1, "first attack request");
    data.attack(CompanionData::homun, 77);
    data.update(200, view);
    check(data.take_outbox().empty(), "U1: the same target 200 ms later sends nothing");
    data.update(500, view);
    check(data.take_outbox().size() == 1, "the next request after 500 ms");
    data.attack(CompanionData::homun, 78);
    check(data.attack_target(CompanionData::homun) == 78, "another target replaces the order");
    data.update(600, view); // 78 is nowhere (gone or in its death pose): dropped
    check(data.attack_target(CompanionData::homun) == 0, "a target without a cell is dropped");
}

// client#38: CRLF and a field that is not a number skip their line.
void pet_db() {
    const auto path = temp_file("ro_gameplay_fix_pet_db.tsv",
                                "egg\t9001\t1002\r\negg\t\t1031\r\negg\t99999999999999999999\t1\r\nautofeed\t9001\r\n"
                                "accessory\t10016\tSOHEE_x.act\r\naccessory\tbad\ty.act\r\naccessory\t10017\r\n");
    PetDb db;
    db.load(path);
    check(db.job_of_egg.size() == 1 && db.job_of_egg[9001] == 1002, "client#38: the good egg line");
    check(db.autofeed_eggs.contains(9001), "client#38: the line after bad ones");
    check(db.accessory_acts.size() == 1 && db.accessory_acts[10016].ends_with("/SOHEE_x.act"), "pet accessory act");
    std::filesystem::remove(path);
}

// client#29: a stream that inflates past the limit gives nothing.
void inflate_limit() {
    const std::vector<std::uint8_t> small(1000, 7);
    const auto back = wi::inflate(wi::deflate(small));
    check(back && *back == small, "small round trip");
    const std::vector<std::uint8_t> big(5u << 20, 0);
    const auto packed = wi::deflate(big);
    check(packed.size() < 65536, "a 5 MiB stream fits in one captcha upload");
    check(!wi::inflate(packed), "client#29: over 4 MiB is refused");
    check(wi::inflate(packed, big.size()).has_value(), "a larger limit lets it through");
}

// client#30: ZC_ACK_UPLOAD_MACRO_DETECTOR shorter than its 10 bytes does
// not send the image (its flag and key are missing).
void short_upload_answer() {
    using namespace world_info;
    WorldInfoData data;
    data.captcha_register("abc", std::vector<std::uint8_t>(600, 1));
    (void)data.take_outbox();
    const std::vector<std::uint8_t> shorter{0x53, 0x0a, 1, 2};
    check(data.handle(shorter), "the answer is this module's");
    check(data.take_outbox().empty(), "client#30: a short answer sends no chunk");
    data.captcha_register("abc", std::vector<std::uint8_t>(600, 1));
    (void)data.take_outbox();
    const std::vector<std::uint8_t> full{0x53, 0x0a, 1, 2, 3, 4, 0, 0, 0, 0};
    check(data.handle(full), "full answer");
    // One chunk a call: 504 + 96 bytes, each with the key from the answer.
    const auto first = data.take_outbox(), second = data.take_outbox();
    check(first.size() == 1 && first[0].size() == 8 + 504 && first[0][4] == 1 && first[0][7] == 4, "first chunk");
    check(second.size() == 1 && second[0].size() == 8 + 96, "second chunk");
}

// 2026-12-12: ZC_ACH_UPDATE (0x0a24, 66 bytes; rathena packets_struct.hpp
// packet_achievement_update, ach_list_info at 16) with completed_at
// 1797015152 (2026-12-11 18:52:32 UTC) reads back as that epoch, and the
// window's date is in 2026.
void achievement_time() {
    using namespace world_info;
    WorldInfoData data;
    std::vector<std::uint8_t> p(66, 0);
    p[0] = 0x24, p[1] = 0x0a;
    const auto u32 = [&](std::size_t at, std::uint32_t v) {
        for (int i = 0; i < 4; ++i) p[at + std::size_t(i)] = std::uint8_t(v >> (8 * i));
    };
    u32(16, 120001);               // ach_id
    p[20] = 1;                     // completed
    u32(16 + 45, 1797015152);      // completed_at
    check(data.handle(p), "0x0a24 is this module's");
    const auto found = data.achievements.find(120001);
    check(found != data.achievements.end() && found->second.completed_at == 1797015152, "completed_at as sent");
    check(found != data.achievements.end() && achievement_date::format(found->second.completed_at, 8 * 3600) == "2026/12/12",
          "Taipei date 2026/12/12");
}

// client#39: two world maps with one picture both get its sections.
void world_sections() {
    const auto path = temp_file("ro_gameplay_fix_world.tsv",
                                "world\tsame.bmp\tA\t0\t99\nworld\tsame.bmp\tB\t0\t99\n"
                                "sect\tsame.bmp\tprontera\tProntera\t1\t2\t3\t4\t0\t99\t0\t0\n");
    WorldInfoDb db;
    db.load(path);
    check(db.world_maps.size() == 2 && db.world_maps[0].sections.size() == 1 && db.world_maps[1].sections.size() == 1,
          "two worlds, one section each");
    check(db.world_maps.size() == 2 && !db.world_maps[1].sections.empty() &&
              db.world_maps[1].sections[0].map == "prontera" && db.world_maps[1].sections[0].name == "Prontera",
          "client#39: the second copy is not a moved-from section");
    std::filesystem::remove(path);
}

// client#38: TextRenderer::measure is the width render() gives, less its padding.
void text_measure() {
    const auto font = TextRenderer::find_system_font();
    if (!font) {
        std::puts("no system font: measure skipped");
        return;
    }
    const TextRenderer text(*font);
    for (const float size : {11.f, 12.f, 13.f}) {
        const int pad = int(text.render("", size, {255, 255, 255, 255}).image.width);
        for (const char* s : {"", "a", "AV To", "Prontera 普隆德拉", "^ff0000紅字^000000", "使用期限：2026-12-06 12:00"}) {
            const int drawn = int(text.render(s, size, {255, 255, 255, 255}).image.width) - pad;
            if (text.measure(s, size) != drawn) {
                std::fprintf(stderr, "measure(\"%s\", %g) = %d, drawn %d\n", s, size, text.measure(s, size), drawn);
                check(false, "client#38: measure equals the drawn width");
            }
        }
    }
}

} // namespace

int main() {
    homun_hits();
    companion_attack();
    pet_db();
    inflate_limit();
    short_upload_answer();
    achievement_time();
    world_sections();
    text_measure();
    if (failures) return 1;
    std::puts("gameplay_fix: all checks passed");
    return 0;
}

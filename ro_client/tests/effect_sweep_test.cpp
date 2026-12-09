// skill-fx: --effect-sweep (src/effect_sweep.hpp): the pixel count and the
// order of pictures and starts.
#include "sweep/effect_sweep.hpp"
#include "app/offline_hero.hpp"

#include <cstdio>
#include <filesystem>
#include <fstream>
#include <string>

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
    // fx-func: the unit a test play is on (offline_hero.hpp).
    check(effect_test_unit(std::nullopt, false) == offline_hero_unit, "offline: the hero stand-in");
    check(effect_test_unit(std::uint32_t(150001), false) == 150001, "online: the hero's own ID");
    check(effect_test_unit(std::uint32_t(150001), true) == 0 && effect_test_unit(std::nullopt, true) == 0,
          "--effect-cell: no unit");
    check(is_hero_unit(offline_hero_unit, std::nullopt) && !is_hero_unit(0, std::nullopt), "offline hero");
    check(is_hero_unit(150001, std::uint32_t(150001)) && !is_hero_unit(offline_hero_unit, std::uint32_t(150001)),
          "online hero");
    // 4x2 RGBA: one pixel moved by 30 (over the threshold 24), one by 10.
    std::vector<std::uint8_t> a(4 * 2 * 4, 100), b = a;
    b[(1 * 4 + 2) * 4 + 1] = 130; // x 2, row 1
    b[(0 * 4 + 0) * 4 + 0] = 110; // under the threshold
    const auto diff = client::pixel_diff(a, b, 4, 2);
    check(diff.changed == 1, "one pixel over the threshold");
    check(diff.left == 2 && diff.right == 2 && diff.top == 1 && diff.bottom == 1, "its bounds");
    check(diff.darker == 0, "brighter, not darker");
    auto dark = a;
    for (int c = 0; c < 3; ++c) dark[std::size_t(c)] = 50;
    check(client::pixel_diff(a, dark, 4, 2).darker == 1, "darker in all three channels");
    check(client::pixel_diff(a, a, 4, 2).changed == 0, "the same picture");
    check(client::pixel_diff(a, std::vector<std::uint8_t>(8, 0), 4, 2).changed == 0, "sizes differ: nothing");

    const auto dir = std::filesystem::temp_directory_path() / "ro_effect_sweep_test";
    std::filesystem::remove_all(dir);
    std::filesystem::create_directories(dir);
    const auto list = dir / "list.txt";
    std::ofstream(list) << "# comment\n12\n\nef_x\r\n";
    client::EffectSweep sweep;
    sweep.open(list.string(), dir.string(), {200, 100}, 1000);
    check(sweep.active() && !sweep.finished(), "two effects to play");
    bool force = false;
    // Waits 300 ms of nothing playing, then wants the picture without it.
    check(!sweep.take_start(0, true, force) && !sweep.wants_pixels(0), "settling");
    check(!sweep.take_start(350, true, force) && !force && sweep.wants_pixels(350), "base picture due");
    sweep.give_pixels(350, a, 4, 2);
    const auto first = sweep.take_start(360, true, force);
    check(first && *first == "12", "the first ID starts");
    check(!sweep.wants_pixels(400), "not before 100 ms (times sorted)");
    check(sweep.wants_pixels(460), "the 100 ms picture");
    sweep.give_pixels(460, b, 4, 2);
    check(sweep.wants_pixels(560), "the 200 ms picture");
    sweep.give_pixels(560, a, 4, 2);
    // Still playing after the settle limit: dropped, then the next one.
    check(!sweep.take_start(600, false, force), "waits while it plays");
    check(!sweep.take_start(1700, false, force) && force && sweep.wants_pixels(1700), "forced after the limit");
    sweep.give_pixels(1700, a, 4, 2);
    const auto second = sweep.take_start(1710, true, force);
    check(second && *second == "ef_x", "the second ID (CR dropped)");
    sweep.give_pixels(1810, a, 4, 2);
    sweep.give_pixels(1910, a, 4, 2);
    check(sweep.finished(), "all played");
    std::string line1, line2;
    {
        std::ifstream tsv(dir / "sweep.tsv");
        std::getline(tsv, line1);
        std::getline(tsv, line2);
    }
    check(line1 == "12\t1,0\t1\t100\t2,0,2,0\tfx_12.png\t0", "row of the first (bounds top-down)");
    check(line2.rfind("ef_x\t0,0\t0\t", 0) == 0 && line2.ends_with("\t-\t0"), "row of the second, no picture");
    check(std::filesystem::exists(dir / "fx_12.png"), "picture of the first");
    std::error_code ignored;
    std::filesystem::remove_all(dir, ignored); // the sweep still holds sweep.tsv open
    if (failures) return 1;
    std::puts("effect_sweep_test: ok");
    return 0;
}

// clientfix C: effect_path_fallback.hpp, where twRO keeps effect files that
// EffectTable.js names elsewhere.
#include "effects/effect_path_fallback.hpp"

#include <algorithm>
#include <cstdio>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
bool has(const std::vector<std::string>& list, const std::string& value) {
    return std::ranges::find(list, value) != list.end();
}
} // namespace

int main() {
    using namespace effect_path_fallback;
    // Effect 145 (HT_SHOCKWAVE): 이팩트/shockwave -> 아이템/shockwave.
    const auto shock = candidates("data/sprite/\xec\x9d\xb4\xed\x8c\xa9\xed\x8a\xb8/shockwave");
    check(shock.size() == 1 && shock[0] == "data/sprite/\xec\x95\x84\xec\x9d\xb4\xed\x85\x9c/shockwave",
          "shockwave: item sprite folder");
    // Monster projectiles: npc -> 몬스터.
    check(has(candidates("data/sprite/npc/canon_bullet"), "data/sprite/\xeb\xaa\xac\xec\x8a\xa4\xed\x84\xb0/canon_bullet"),
          "npc bullet: monster folder");
    // Renamed files.
    check(has(candidates("data/texture/effect/S_STORM.str"), "data/texture/effect/rl_storm/s_storm.str"), "S_STORM");
    check(has(candidates("data/texture/effect/effect/safetywall.str"), "data/texture/effect/safetywall.str"),
          "safety wall one folder up");
    check(candidates("data/texture/effect/firewall.str").empty(), "nothing for an unknown STR");
    // The fallback STR's textures: its own folder under data/texture/effect/.
    check(str_texture_folder("data/texture/effect/rl_storm/s_storm.str") == "rl_storm/", "texture folder");
    check(str_texture_folder("data/texture/effect/safetywall.str").empty(), "texture folder at the root");
    check(str_texture_folder("data/sprite/x.spr").empty(), "not an effect texture");
    // Client batch 11: STR textures in the STR's own folder (RL_C_MARKER's ome.bmp) or
    // a moved folder (AG_STORM_CANNON's cast circle).
    check(texture_folders("data/texture/effect/RL_C_MAKER/deffender.str", "") == std::vector<std::string>{"RL_C_MAKER/"},
          "ome.bmp beside its STR");
    check(texture_folders("data/texture/effect/stormcannon/stormcannon_cast_bottom/stormcannon_cast_bottom.str",
                          "stormcannon/stormcannon_cast_bottom/") == std::vector<std::string>{"stormcannon/stormcannon_bottom/"},
          "storm cannon cast circle");
    check(texture_folders("data/texture/effect/firewall.str", "").empty(), "nothing for a root STR");
    if (failures) return 1;
    std::puts("effect_path_fallback_test: ok");
    return 0;
}

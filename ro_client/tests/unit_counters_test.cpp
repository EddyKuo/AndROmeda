// world/unit_counters.hpp (ZC_SUMMON_HP_INIT / ZC_SUMMON_HP_UPDATE summon HP
// bars, ZC_TARGET_SPIRITS Shadow Scars) and windows/standing_resurrection.hpp
// (when the death menu offers CZ_STANDING_RESURRECTION), with the generated
// packets decoded from byte vectors laid out as rathena packets.hpp:234-248,
// 278-284 (Python struct.pack '<HIII', '<HIHI', '<HIIH').
#include "world/unit_counters.hpp"
#include "windows/standing_resurrection.hpp"
#include "ro/packets_gen.hpp"

#include <cstdint>
#include <cstdio>
#include <vector>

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
    namespace gen = ro::protocol::gen;

    // struct.pack('<HIII', 0x0b6b, 2000123, 4500, 9000)
    const std::vector<std::uint8_t> init_bytes{0x6b, 0x0b, 0xfb, 0x84, 0x1e, 0x00, 0x94, 0x11,
                                               0x00, 0x00, 0x28, 0x23, 0x00, 0x00};
    const auto init = gen::decode_as<gen::ZcSummonHpInit>(init_bytes);
    check(init.summon_aid == 2000123 && init.current_hp == 4500 && init.max_hp == 9000, "ZC_SUMMON_HP_INIT fields");

    std::map<std::uint32_t, summon_bars::Bar> bars;
    // An update before the init has no bar to change.
    check(!summon_bars::update(bars, 2000123, summon_bars::var_hp, 100), "update before init ignored");
    summon_bars::init(bars, init.summon_aid, init.current_hp, init.max_hp);
    check(bars[2000123].hp == 4500 && bars[2000123].max_hp == 9000, "init keeps HP and max HP");

    // struct.pack('<HIHI', 0x0b6c, 2000123, 5, 3100)
    const std::vector<std::uint8_t> update_bytes{0x6c, 0x0b, 0xfb, 0x84, 0x1e, 0x00,
                                                 0x05, 0x00, 0x1c, 0x0c, 0x00, 0x00};
    const auto update = gen::decode_as<gen::ZcSummonHpUpdate>(update_bytes);
    check(update.summon_aid == 2000123 && update.var_id == 5 && update.value == 3100, "ZC_SUMMON_HP_UPDATE fields");
    check(summon_bars::update(bars, update.summon_aid, update.var_id, update.value), "SP_HP update applies");
    check(bars[2000123].hp == 3100 && bars[2000123].max_hp == 9000, "update changes HP only");
    check(!summon_bars::update(bars, 2000123, 6, 1), "another VarId ignored");
    check(bars[2000123].hp == 3100, "another VarId leaves HP");

    // struct.pack('<HIIH', 0x0b68, 2000555, 0, 3)
    const std::vector<std::uint8_t> scar_bytes{0x68, 0x0b, 0xab, 0x86, 0x1e, 0x00, 0x00, 0x00, 0x00, 0x00, 0x03, 0x00};
    const auto scars_in = gen::decode_as<gen::ZcTargetSpirits>(scar_bytes);
    check(scars_in.gid == 2000555 && scars_in.amount == 3, "ZC_TARGET_SPIRITS fields");

    std::map<std::uint32_t, std::uint16_t> scars;
    check(shadow_scars::set(scars, scars_in.gid, 1), "first scar rises");
    check(shadow_scars::set(scars, scars_in.gid, scars_in.amount), "1 -> 3 rises");
    check(!shadow_scars::set(scars, scars_in.gid, 3), "same amount: no effect");
    check(!shadow_scars::set(scars, scars_in.gid, 2), "fewer: no effect");
    check(scars[2000555] == 2, "amount kept");
    check(!shadow_scars::set(scars, scars_in.gid, 0) && !scars.contains(2000555), "0 forgets the unit");

    // CZ_STANDING_RESURRECTION: struct.pack('<H', 0x0292).
    const auto revive = gen::encode(gen::CzStandingResurrection{});
    check(revive == std::vector<std::uint8_t>{0x92, 0x02}, "CZ_STANDING_RESURRECTION bytes");

    using standing_resurrection::offered;
    using standing_resurrection::State;
    check(standing_resurrection::token(7621) && standing_resurrection::token(6293) &&
              standing_resurrection::token(6316) && standing_resurrection::token(25310),
          "IG_TOKEN_OF_SIEGFRIED items");
    check(!standing_resurrection::token(6833) && !standing_resurrection::token(607), "other items are not tokens");
    check(offered({.dead = true, .has_token = true}), "dead with a token");
    check(!offered({.dead = false, .has_token = true}), "alive: no button");
    check(!offered({.dead = true}), "dead without a token");
    check(offered({.dead = true, .light_of_regene = true}), "dead under SC_LIGHT_OF_REGENE");
    check(!offered({.dead = true, .has_token = true, .hell_power = true}), "SC_HELLPOWER refuses");
    for (const std::uint16_t zone : {1, 2, 3, 5}) {
        check(!offered({.dead = true, .has_token = true, .map_property = zone}), "PK / event PvP / siege zone");
    }
    check(offered({.dead = true, .has_token = true, .map_property = 4}), "PK server zone message only");

    if (failures == 0) std::puts("unit_counters_test: all passed");
    return failures == 0 ? 0 : 1;
}

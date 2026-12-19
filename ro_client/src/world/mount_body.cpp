#include "world/mount_body.hpp"

#include <algorithm>
#include <array>

namespace client::mount_body {
namespace {

using Pair = std::pair<std::uint16_t, std::uint16_t>;

constexpr Pair all_riding_table[] = {
#include "world/all_riding_bodies.inc"
};

// rustnarok-client src/actor.rs sprite_job: class -> mounted body per
// option bit (rathena e_job: JOB_KNIGHT2 13, JOB_RUNE_KNIGHT2 4080, ...).
constexpr Pair riding[]{{7, 13},       {14, 21},     {4008, 4014}, {4015, 4022}, {4030, 4036},
                        {4037, 4044},  {4066, 4082}, {4073, 4083}, {4102, 4110}, {4258, 4281}};
constexpr Pair dragon1[]{{4054, 4080}, {4060, 4081}, {4096, 4109}, {4252, 4280}};
constexpr Pair dragon2[]{{4054, 4088}, {4060, 4089}};
constexpr Pair dragon3[]{{4054, 4090}, {4060, 4091}};
constexpr Pair dragon4[]{{4054, 4092}, {4060, 4093}};
constexpr Pair dragon5[]{{4054, 4094}, {4060, 4095}};
constexpr Pair wolf[]{{4056, 4084}, {4062, 4085}, {4098, 4111}, {4257, 4278}};
constexpr Pair madogear[]{{4058, 4086}, {4064, 4087}, {4100, 4112}, {4253, 4279}};
constexpr Pair fusion[]{{4047, 4048}, {4226, 4238}, {4239, 4243}, {4241, 4244}, {4302, 4316}};

struct Bodies {
    std::uint32_t bit;
    std::span<const Pair> pairs;
};
constexpr Bodies bodies[]{{option_riding, riding},     {option_dragon1, dragon1}, {option_dragon2, dragon2},
                          {option_dragon3, dragon3},   {option_dragon4, dragon4}, {option_dragon5, dragon5},
                          {option_wugrider, wolf},     {option_madogear, madogear}, {option_union, fusion}};

std::uint16_t find(std::span<const Pair> pairs, std::uint16_t job) {
    const auto it = std::ranges::find(pairs, job, &Pair::first);
    return it == pairs.end() ? job : it->second;
}

} // namespace

std::uint16_t drawn_job(std::uint16_t job, std::uint32_t option, bool all_riding) {
    if (option & option_wedding) return 22; // JOB_WEDDING
    if (!(option & option_union)) {
        // JOB_XMAS 26, JOB_SUMMER 27, JOB_HANBOK 28, JOB_OKTOBERFEST 29,
        // JOB_SUMMER2 30 (rathena mmo.hpp; OPTION_SUMMER2 inference: same
        // pattern as the other OPTION_COSTUME bits).
        constexpr std::array<std::pair<std::uint32_t, std::uint16_t>, 5> outfits{
            {{option_xmas, 26}, {option_summer, 27}, {option_hanbok, 28}, {option_oktoberfest, 29}, {option_summer2, 30}}};
        for (const auto& [bit, outfit] : outfits) {
            if (option & bit) return outfit;
        }
    }
    for (const auto& [bit, pairs] : bodies) {
        if (!(option & bit)) continue;
        if (const auto mounted = find(pairs, job); mounted != job) {
            job = mounted;
            break;
        }
    }
    return all_riding ? find(all_riding_table, job) : job;
}

bool shows_weapon(std::uint16_t drawn, bool all_riding) {
    if (all_riding) return false;
    return !(drawn == 22 || (drawn >= 26 && drawn <= 30));
}

std::span<const Pair> all_riding_bodies() {
    return all_riding_table;
}

} // namespace client::mount_body

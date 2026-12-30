#include "world/damage_number.hpp"

#include "ro/protocol.hpp"

#include <algorithm>
#include <cmath>
#include <string>

namespace damage_number {

namespace {
constexpr double hit_gap_ms = 200;   // main.rs MULTI_HIT_DELAY
constexpr double left_hand_ms = 350; // game.rs LEFT_HAND_DELAY

float faded(double alpha) {
    return float(std::clamp(alpha / 255.0, 0.0, 1.0));
}

// game.rs left_hand_number: the Assassin, every job past 4000 and NPCs show the
// left hand's damage; of the others it is not shown.
bool shows_left_hand(std::uint32_t job) {
    return job == 12 || job > 4000 || (job >= 45 && job < 1000);
}
} // namespace

double life_ms(Kind kind) {
    switch (kind) {
    case Kind::hit:
    case Kind::critical: return 70 * tick_ms;
    case Kind::miss: return 80 * tick_ms;
    case Kind::lucky: return 28 * tick_ms;
    case Kind::heal:
    case Kind::total: return 120 * tick_ms;
    }
    return 0;
}

Motion motion(Kind kind, double age_ms) {
    const double t = std::max(age_ms, 0.0) / tick_ms;
    switch (kind) {
    case Kind::hit:
    case Kind::critical:
        return {float(8.0 / 3 + 2 * t - t * t / 30), float(0.8 * (t / 3 + 3)),
                float(std::max(5 - 0.24 * t, kind == Kind::critical ? 1.3 : 1.2)), faded(250 - 3.4 * t)};
    case Kind::miss: return {float(12 + 0.54 * t), 0, 1, faded(250 - 3 * t)};
    case Kind::lucky: return {20, 0, 1, 1};
    case Kind::heal: return {float(12 + 0.18 * t), 0, float(std::max(5 - 0.24 * t, 1.0)), faded(250 - 2 * t)};
    case Kind::total: {
        const double whole = std::floor(t);
        return {float(27 + 0.1 * t), 0, float(std::min(0.5 + 0.09 * whole * (whole + 1), 3.0)),
                faded(250 - 8 * std::max(t - 90, 0.0))};
    }
    }
    return {};
}

Motion burst(double age_ms) {
    const double t = std::max(age_ms, 0.0) / tick_ms;
    auto way = motion(Kind::critical, age_ms);
    way.scale = float(std::max(3 - 0.144 * t, 1.0));
    way.alpha = faded(255 - 3.45 * t);
    return way;
}

std::size_t burst_frame(double age_ms, std::size_t frames) {
    // A picture every two ticks; the last one stays.
    return frames ? std::min(std::size_t(std::max(age_ms, 0.0) / tick_ms / 2), frames - 1) : 0;
}

std::array<float, 2> drift(unsigned direction) {
    static constexpr std::array<std::array<float, 2>, 8> ways{
        {{-1, 1}, {1, 1}, {1, 1}, {1, 1}, {1, -1}, {-1, -1}, {-1, -1}, {-1, 1}}};
    return ways[direction % 8];
}

std::vector<int> digits(std::int64_t amount) {
    // The game stops at 999,999, or goes on in K and M with a setting. Here all
    // digits show: the hits of the fourth jobs are in the millions.
    std::vector<int> out;
    for (const char digit : std::to_string(std::max<std::int64_t>(amount, 0))) out.push_back(digit - '0');
    return out;
}

float digit_middle(std::size_t index, std::size_t count) {
    return (float(index) - (float(count) - 1) / 2) * 9.55f; // actor.rs DIGIT_STEP
}

std::vector<Shown> of_swing(const Swing& swing) {
    using namespace ro::protocol;
    // -30000 marks a hit without a number (game.rs NO_NUMBER).
    if (swing.damage == -30000) return {};
    if (swing.type == dmg_lucky_dodge) return {{0, 0, Kind::lucky}};
    const auto left = swing.left_damage > 0 && shows_left_hand(swing.attacker_job) ? swing.left_damage : 0;
    if (swing.damage + left <= 0) return {{0, 0, Kind::miss}};
    const bool critical = swing.type == dmg_critical || swing.type == dmg_multi_hit_critical;
    const auto kind = critical ? Kind::critical : Kind::hit;
    std::vector<Shown> out;
    if (swing.damage > 0) {
        const int hits = std::max(swing.hits, 1);
        const auto each = swing.damage / hits;
        for (int i = 0; i < hits; ++i) {
            out.push_back({hit_gap_ms * i, each, kind});
            // The last total is what was really dealt, also where it does not divide evenly.
            if (hits > 1 && !swing.on_player) out.push_back({hit_gap_ms * i, i + 1 == hits ? swing.damage : each * (i + 1), Kind::total});
        }
    }
    if (left > 0) out.push_back({swing.damage > 0 ? left_hand_ms : 0, left, kind});
    return out;
}

} // namespace damage_number

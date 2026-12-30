#pragma once

// The numbers over a unit that is hit or healed: how the game moves them, what
// one swing shows, and which pictures a number is made of
// (docs/3-features/32-skills/329-damage-numbers.md).
//
// Ported from rustnarok-client (MIT OR Apache-2.0): src/actor.rs hit_number,
// heal_number, total_number, miss_number, burst, number_drift, digit_slot;
// src/game.rs show_hit, left_hand_number, red_number; src/main.rs DamageKind.
// open-midgard's src/world/MsgEffect.cpp, read for behaviour only, has the same
// numbers for the hit, the burst and the miss.

#include <array>
#include <cstdint>
#include <vector>

namespace damage_number {

enum class Kind : std::uint8_t {
    hit,      // pops up large, shrinks and falls away in an arc
    critical, // the same, yellow, on the red burst
    miss,     // the word, rising over who missed
    lucky,    // the word, over who dodged
    heal,     // rises slowly
    total,    // the running total of several hits, high over the target
};

inline constexpr double tick_ms = 24;

struct Motion {
    float height = 0; // world units over the feet
    float drift = 0;  // world units along each ground axis; drift() has the signs
    float scale = 1, alpha = 1;
};

[[nodiscard]] double life_ms(Kind kind);
[[nodiscard]] Motion motion(Kind kind, double age_ms);

// The red burst behind a critical's number, and which of its pictures shows.
[[nodiscard]] Motion burst(double age_ms);
[[nodiscard]] std::size_t burst_frame(double age_ms, std::size_t frames);

// Signs of a number's way over the ground (east, north), from a unit that faces
// direction (0 south, clockwise as direction_of): diagonally away from there.
[[nodiscard]] std::array<float, 2> drift(unsigned direction);

// The pictures of 숫자.spr for a number, left to right, and the middle of each
// in sprite pixels from the middle of the number.
[[nodiscard]] std::vector<int> digits(std::int64_t amount);
[[nodiscard]] float digit_middle(std::size_t index, std::size_t count);

// One swing (ZC_NOTIFY_ACT) as it is shown.
struct Swing {
    int type = 0; // dmg_normal, ... (ro/protocol.hpp)
    std::int64_t damage = 0, left_damage = 0;
    int hits = 1;
    std::uint32_t attacker_job = 0;
    bool on_player = false;
};
struct Shown {
    double delay_ms = 0; // after the swing lands
    std::int64_t amount = 0;
    Kind kind = Kind::hit;
    bool operator==(const Shown&) const = default;
};
[[nodiscard]] std::vector<Shown> of_swing(const Swing& swing);

} // namespace damage_number

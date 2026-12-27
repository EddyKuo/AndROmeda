// game_api: who fights whom, from the hits and casts seen (263 §6.1). The server never tells a monster's
// target, so this is evidence with a time limit, after HomunAi::on_hit. Pure logic.
#pragma once

#include <cstdint>
#include <optional>
#include <string>
#include <unordered_map>

namespace client::game_api {

class AttackEvidence {
public:
    // us: the character, its companions and its party. unknown: a source that cannot be told apart.
    enum class Side { us, other, unknown };

    void seen(const std::string& monster, double now_ms);
    // Somebody hurt the monster, or aimed a cast at it.
    void hit_by(const std::string& monster, Side by, double now_ms);
    // The monster hit somebody or aimed a cast at them. An area skill's hits do not say whom it is after:
    // do not report them here.
    void aimed_at(const std::string& monster, Side at, double now_ms);
    void lost(const std::string& monster) { monsters_.erase(monster); }
    void clear() { monsters_.clear(); }

    [[nodiscard]] std::optional<bool> attacking_us(const std::string& monster, double now_ms) const;
    // hurt: its HP is known to be below the maximum. Somebody did that; when it was not seen, it is unknown.
    // strangers: a player outside the party is in sight. Without one, a fresh monster that is not hurt is free at once.
    [[nodiscard]] std::optional<bool> engaged_by_others(const std::string& monster, bool hurt, bool strangers, double now_ms) const;

    // inference: long enough for a slow attacker or a kiting player, short enough that a dropped monster is
    // free again soon.
    static constexpr double window_ms = 10000;
    // A unit that has just come into sight may already be in a fight nobody could have seen yet.
    static constexpr double settle_ms = 1500;

private:
    static constexpr double never = -1e18;
    struct Seen {
        double since = 0;
        double by_us = never, by_other = never, by_unknown = never;
        double at_us = never, at_other = never;
    };
    std::unordered_map<std::string, Seen> monsters_;
};

} // namespace client::game_api

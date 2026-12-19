#pragma once

// A small client-side homunculus AI (skill-polish,
// docs/9-archive/94-client-features/skill-polish.md §1). The official client and
// roBrowserLegacy (src/Core/AIDriver.js) run the Lua scripts in AI/; the
// twRO GRF has none, so this decides on its own when the homunculus attacks,
// and CompanionData (companion_data.hpp) walks it there and repeats the
// attack request. Off by default.
//
// Rules, after the default AI (AI/AI.lua, AI/Util.lua; public copy in
// github.com/Shaktohh/AzzyAI DEFAULT/, commit a079deab):
//  - OnIDLE_ST: GetOwnerEnemy first (units whose target is the owner, the
//    nearest to the homunculus), then GetMyEnemy: GetMyEnemyA (units whose
//    target is the homunculus) for Lif / Amistr, GetMyEnemyB (any monster,
//    the nearest) for Filir / Vanilmirth;
//  - CHASE_ST / ATTACK_ST: keep the target until it is out of sight
//    (IsOutOfSight: more than 20 cells) or dead.
// The client sees no V_TARGET; a unit counts as targeting someone when it hit
// (or missed) them in the last few seconds (ZC_NOTIFY_ACT / ZC_NOTIFY_SKILL;
// 推論 of the closest thing the packets give).
// Helping when the owner attacks follows openkore src/AI/Slave.pm
// processAutoAttack (homunculus_attackAuto_party: monsters with dmgFromYou /
// missedFromYou join the party list). Auto-attacking every monster nearby is
// optional (mode aggressive): the closest monster less than 32 cells from the
// companion itself, as roBrowserLegacy src/Core/AIDriver.js GetActors does
// (user decision 2026-12-06; it used to be openkore's 10 cells around the owner,
// control/config.txt homunculus_followDistanceMax).
// Going back to the owner at low HP is this project's choice (the default AI
// has none; openkore only teleports, homunculus_teleportAuto_hp 10): below
// 25 % of its max HP it drops the target and walks to the owner, and starts
// fighting again from 50 %.

#include "ro/gat.hpp"

#include <cstdint>
#include <map>
#include <optional>
#include <string>
#include <vector>

class HomunAi {
public:
    // Settings: Client.homunAI (preferences.hpp), /homai, --homun-ai N.
    enum class Mode { off = 0, assist = 1, aggressive = 2 };
    static constexpr double remember_ms = 5000; // a hit counts as "targeting" this long (推論)
    static constexpr int sight_cells = 20;      // Util.lua IsOutOfSight
    static constexpr double aggressive_reach = 32; // AIDriver.js GetActors lastDist (from the companion)
    static constexpr int retreat_percent = 25, resume_percent = 50; // this project's choice
    static constexpr double think_ms = 200;     // openkore timeouts.txt ai_homunculus_check_monster_auto 0.2

    // A hit (or miss) from source on target, from ZC_NOTIFY_ACT / ZC_NOTIFY_SKILL.
    void on_hit(std::uint32_t source, std::uint32_t target, double now_ms);

    struct Monster {
        std::uint32_t id = 0;
        ro::GridPoint cell{};
        bool dead = false;
    };
    struct View {
        std::uint32_t owner = 0, homun = 0; // homun 0: none, resting or dead
        ro::GridPoint owner_cell{};
        std::optional<ro::GridPoint> homun_cell;
        std::uint32_t hp = 0, max_hp = 0;
        std::uint32_t homun_type = 0; // ZC_PROPERTY_HOMUN class (6001 Lif ...); not needed by the modes here
        std::uint32_t attacking = 0;  // CompanionData's current attack target (0: none)
        std::vector<Monster> monsters; // monsters in sight
    };
    struct Decision {
        enum class What { none, attack, retreat } what = What::none;
        std::uint32_t target = 0;
        std::string why; // for --trace
    };
    Decision update(double now_ms, Mode mode, const View& view);

    [[nodiscard]] bool retreating() const { return retreating_; }
    // Hits still remembered (gameplay_fix_test, review U3).
    [[nodiscard]] std::size_t remembered_hits() const { return hits_.size(); }

private:
    // (source, target) -> last hit time.
    std::map<std::pair<std::uint32_t, std::uint32_t>, double> hits_;
    double next_think_ = 0, next_retreat_ = 0;
    bool retreating_ = false;
};
